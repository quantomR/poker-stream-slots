using System.Drawing.Drawing2D;

namespace PokerStreamSlots;

/// <summary>
/// Червена рамка + надпис „● НА СТРИЙМА · N“ върху покер маса, която в момента е на стрийма (като HUD).
/// - кликовете минават през него (WS_EX_TRANSPARENT), не взима фокус;
/// - стои точно над масата в реда на прозорците (не над всички прозорци) и се крие, когато тя е минимизирана.
///   Не ползваме „собственик“ (GWLP_HWNDPARENT) към прозорец на друг процес — не пази реда надеждно
///   (при клик масата излизаше отгоре и закриваше рамката). Вместо това EnsureAboveTarget го връща над нея;
/// - зрителите НЕ го виждат: DWM thumbnail-ът в прозореца за стрийма копира само масата, не и този прозорец.
/// </summary>
internal sealed class LiveOverlayForm : Form
{
    private static readonly Color Red = Color.FromArgb(229, 57, 53);

    private IntPtr _target;
    private int _slot = -1;
    private Rectangle _lastBounds;
    private Rectangle _badge;
    private readonly int _border;
    private readonly Font _badgeFont = new("Segoe UI", 9f, FontStyle.Bold);

    public IntPtr Target => _target;

    public LiveOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Red;
        DoubleBuffered = true;
        _border = LogicalToDeviceUnits(3);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetLayeredWindowAttributes(Handle, 0, 235, Native.LWA_ALPHA);
    }

    /// <summary>Вика се често (~10 пъти/сек): следи позицията на масата и номера на слота.</summary>
    public void Track(IntPtr target, int slot)
    {
        if (target != _target)
        {
            _target = target;
            _lastBounds = Rectangle.Empty;
        }
        if (slot != _slot)
        {
            _slot = slot;
            _lastBounds = Rectangle.Empty; // текстът се сменя → преизчисляваме
        }

        if (!Native.IsWindow(target) || Native.IsIconic(target) || !Native.IsWindowVisible(target)
            || !Native.GetVisibleBounds(target, out var b))
        {
            if (Visible) Hide();
            return;
        }

        if (b != _lastBounds)
        {
            _lastBounds = b;
            Bounds = b;
            UpdateShape(b.Size);
            Invalidate();
        }
        if (!Visible) Show();
        EnsureAboveTarget();
    }

    /// <summary>Слага овърлея точно над масата (под всичко, което е над нея).</summary>
    private void EnsureAboveTarget()
    {
        var prev = Native.GetWindow(_target, Native.GW_HWNDPREV);
        if (prev == Handle) return; // вече е точно над масата

        // Ако над масата е „винаги отгоре“ прозорец, масата е най-горната обикновена → HWND_TOP е точно над нея.
        // (Вмъкване след topmost прозорец би направило и нас topmost.)
        bool prevTopmost = prev != IntPtr.Zero && (Native.GetWindowLong(prev, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0;
        var insertAfter = prev == IntPtr.Zero || prevTopmost ? Native.HWND_TOP : prev;
        Native.SetWindowPos(Handle, insertAfter, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
    }

    private string BadgeText => $"●  НА СТРИЙМА · {_slot + 1}";

    /// <summary>Формата на прозореца = рамката + надписът (вътрешността е „дупка“ и масата се вижда).</summary>
    private void UpdateShape(Size size)
    {
        var text = TextRenderer.MeasureText(BadgeText, _badgeFont);
        int padX = LogicalToDeviceUnits(8), h = text.Height + LogicalToDeviceUnits(4);
        int w = text.Width + padX * 2;
        _badge = new Rectangle((size.Width - w) / 2, 0, w, h);

        var region = new Region(new Rectangle(Point.Empty, size));
        region.Exclude(Rectangle.Inflate(new Rectangle(Point.Empty, size), -_border, -_border));
        region.Union(_badge);
        var old = Region;
        Region = region;
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Red)) g.FillRectangle(bg, _badge);
        TextRenderer.DrawText(g, BadgeText, _badgeFont, _badge, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _badgeFont.Dispose();
        base.Dispose(disposing);
    }
}
