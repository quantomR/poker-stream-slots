using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PokerStreamSlots;

/// <summary>
/// Прозорецът, който стрийминг програмата (OBS, Streamlabs, ...) прихваща.
/// Вътре в мрежа 1 / 2 / 4 слота се рисуват живи DWM thumbnails на избраните маси.
/// Масите не се местят — DWM копира образа им през видеокартата.
/// </summary>
internal sealed class StreamCanvasForm : Form
{
    /// <summary>Постоянно заглавие, за да го намира стрийминг програмата винаги.</summary>
    public const string WindowTitle = "PokerStreamSlots - Stream";

    private const int MaxSlots = 4;
    private readonly IntPtr[] _thumbs = new IntPtr[MaxSlots];
    private readonly IntPtr[] _sources = new IntPtr[MaxSlots];
    private readonly Rectangle[] _dest = new Rectangle[MaxSlots]; // къде DWM рисува всяка маса
    private int _layout;
    private int _gap;
    private bool _clientOnly;

    public bool AllowClose { get; set; }

    /// <summary>Потребителят опита да затвори или минимизира прозореца (тогава стриймът става черен).</summary>
    public event Action<string>? Warning;

    /// <summary>Десен клик в прозореца: (слот под курсора или -1, екранна точка).</summary>
    public event Action<int, Point>? SlotRightClicked;

    /// <summary>Потребителят приключи ресайз → новият размер на вътрешността.</summary>
    public event Action<Size>? CanvasResized;

    public StreamCanvasForm(AppSettings s)
    {
        Text = WindowTitle;
        Icon = AppIcon.Get();
        DoubleBuffered = true;
        StartPosition = FormStartPosition.WindowsDefaultLocation;
        Font = new Font("Segoe UI", 14f);
        ApplySettings(s);
        ClientSize = new Size(Math.Max(320, s.CanvasWidth), Math.Max(180, s.CanvasHeight));
    }

    public void ApplySettings(AppSettings s)
    {
        BackColor = s.GetBackgroundColor();
        _gap = Math.Max(0, s.Gap);
        _clientOnly = s.CropToClientArea;
        _layout = s.Layout is 1 or 2 or 4 ? s.Layout : 2;
        RefreshThumbnails();
        Invalidate();
    }

    public void SetLayout(int layout)
    {
        _layout = layout;
        RefreshThumbnails();
        Invalidate();
    }

    /// <summary>Слага прозорец (или IntPtr.Zero за празно) в слот.</summary>
    public void SetSource(int slot, IntPtr hwnd)
    {
        if (_sources[slot] == hwnd) return;
        Unregister(slot);
        if (hwnd != IntPtr.Zero)
        {
            int hr = Native.DwmRegisterThumbnail(Handle, hwnd, out var thumb);
            if (hr != 0) throw new Win32Exception(hr, $"Не мога да покажа този прозорец (DWM 0x{hr:X8}).");
            _thumbs[slot] = thumb;
            _sources[slot] = hwnd;
            UpdateThumbnail(slot);
        }
        Invalidate();
    }

    /// <summary>Преизчислява позициите (при ресайз на нашия прозорец или на някоя маса).</summary>
    public void RefreshThumbnails()
    {
        if (!IsHandleCreated) return;
        for (int i = 0; i < MaxSlots; i++) UpdateThumbnail(i);
    }

    private Rectangle SlotRect(int i)
    {
        var (cols, rows) = _layout switch { 1 => (1, 1), 2 => (2, 1), _ => (2, 2) };
        var cs = ClientSize;
        int w = Math.Max(1, (cs.Width - _gap * (cols + 1)) / cols);
        int h = Math.Max(1, (cs.Height - _gap * (rows + 1)) / rows);
        int col = i % cols, row = i / cols;
        return new Rectangle(_gap + col * (w + _gap), _gap + row * (h + _gap), w, h);
    }

    private void UpdateThumbnail(int i)
    {
        var thumb = _thumbs[i];
        if (thumb == IntPtr.Zero) return;

        bool visible = i < _layout;
        var dest = Rectangle.Empty;
        var source = Rectangle.Empty;
        if (visible)
        {
            var cell = SlotRect(i);
            source = SourceRect(i);
            dest = source.Width > 0 && source.Height > 0 ? FitInto(source.Size, cell) : cell;
        }

        // ВАЖНО: изходната област се подава изрично (RECTSOURCE), а не с fSourceClientAreaOnly.
        // С fSourceClientAreaOnly DWM реже thumbnail-а при голямо увеличение (видяно с Inbet/Qt маси:
        // дясната част на слот 2 изчезваше след x≈1760 в 1920px прозорец).
        int flags = Native.DWM_TNP_RECTDESTINATION | Native.DWM_TNP_VISIBLE | Native.DWM_TNP_OPACITY;
        if (source.Width > 0 && source.Height > 0) flags |= Native.DWM_TNP_RECTSOURCE;

        var props = new Native.DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = flags,
            rcDestination = new Native.RECT(dest),
            rcSource = new Native.RECT(source),
            opacity = 255,
            fVisible = visible,
            fSourceClientAreaOnly = false,
        };
        Native.DwmUpdateThumbnailProperties(thumb, ref props);

        var shown = visible ? dest : Rectangle.Empty;
        if (_dest[i] != shown)
        {
            _dest[i] = shown;
            Invalidate(); // подсказката зад масата трябва да е на същото място
        }
    }

    /// <summary>
    /// Коя част от масата да се показва, в координати спрямо горния ляв ъгъл на прозореца ѝ.
    /// CropToClientArea → само вътрешността (без рамката/заглавната лента на Windows).
    /// </summary>
    private Rectangle SourceRect(int i)
    {
        var h = _sources[i];
        if (!Native.GetWindowRect(h, out var wr)) return Rectangle.Empty;
        var full = new Rectangle(0, 0, wr.Width, wr.Height);
        if (!_clientOnly) return full;

        var origin = new Native.POINT();
        if (!Native.GetClientRect(h, out var cr) || !Native.ClientToScreen(h, ref origin)) return full;
        var client = new Rectangle(origin.X - wr.Left, origin.Y - wr.Top, cr.Width, cr.Height);
        client.Intersect(full);
        return client.Width > 0 && client.Height > 0 ? client : full;
    }

    /// <summary>Вписва масата в клетката, като запазва пропорциите ѝ (центрирано).</summary>
    private static Rectangle FitInto(Size src, Rectangle cell)
    {
        double scale = Math.Min((double)cell.Width / src.Width, (double)cell.Height / src.Height);
        int w = (int)(src.Width * scale), h = (int)(src.Height * scale);
        return new Rectangle(cell.X + (cell.Width - w) / 2, cell.Y + (cell.Height - h) / 2, w, h);
    }

    private void Unregister(int slot)
    {
        if (_thumbs[slot] != IntPtr.Zero) Native.DwmUnregisterThumbnail(_thumbs[slot]);
        _thumbs[slot] = IntPtr.Zero;
        _sources[slot] = IntPtr.Zero;
        _dest[slot] = Rectangle.Empty;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(70, 128, 128, 140), 2) { DashStyle = DashStyle.Dash };
        using var brush = new SolidBrush(Color.FromArgb(110, 150, 150, 165));
        var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // Празните слотове се виждат като пунктирана рамка; масите DWM рисува отгоре.
        for (int i = 0; i < _layout; i++)
        {
            if (_sources[i] != IntPtr.Zero) continue;
            var r = SlotRect(i);
            r.Inflate(-2, -2);
            g.DrawRectangle(pen, r);
            g.DrawString($"Слот {i + 1}", Font, brush, r, fmt);
        }

        // Подсказка ЗАД всяка маса. Нормално масата (DWM thumbnail) я закрива изцяло. Ако OBS прихваща
        // с BitBlt, той не вижда thumbnail-ите и показва точно този текст.
        using var hintBg = new SolidBrush(Color.FromArgb(60, 20, 20));
        using var hintFg = new SolidBrush(Color.FromArgb(255, 210, 63));
        using var hintFont = new Font("Segoe UI", 12f, FontStyle.Bold);
        for (int i = 0; i < _layout; i++)
        {
            var r = _dest[i];
            if (_sources[i] == IntPtr.Zero || r.IsEmpty) continue;
            g.FillRectangle(hintBg, r);
            var tr = Rectangle.Inflate(r, -12, -12);
            g.DrawString("Масата е тук, но OBS не я вижда.\n\nВ OBS: Properties на този източник →\nCapture Method: „Windows 10 (1903 and up)“",
                hintFont, hintFg, tr, fmt);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized)
        {
            Warning?.Invoke("Минимизиран прозорец = черен стрийм. Може да е зад други прозорци, но не минимизиран.");
            return;
        }
        RefreshThumbnails();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Right) return;
        int slot = -1;
        for (int i = 0; i < _layout; i++)
            if (_sources[i] != IntPtr.Zero && SlotRect(i).Contains(e.Location)) { slot = i; break; }
        SlotRightClicked?.Invoke(slot, PointToScreen(e.Location));
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        CanvasResized?.Invoke(ClientSize);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Warning?.Invoke("Прозорецът за стрийма трябва да е отворен. Изход: десен клик на иконата до часовника → Изход.");
            return;
        }
        for (int i = 0; i < MaxSlots; i++) Unregister(i);
        base.OnFormClosing(e);
    }
}
