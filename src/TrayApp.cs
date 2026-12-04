using System.Diagnostics;

namespace PokerStreamSlots;

/// <summary>
/// Tray приложението: държи кой прозорец е в кой слот и го показва в прозореца за стрийма
/// (StreamCanvasForm). Масите НЕ се местят. Стрийминг програмата прихваща само нашия прозорец.
/// </summary>
internal sealed class TrayApp : ApplicationContext
{
    private const int MaxSlots = 4;
    private const int HotkeyPicker = 10;
    private const int HotkeyRemove = 11;

    private readonly NotifyIcon _tray;
    private readonly MouseHook _hook;
    private readonly HotkeyWindow _hotkeys;
    private readonly StreamCanvasForm _canvas;
    private readonly System.Windows.Forms.Timer _tracker;
    private readonly Control _invoker; // за BeginInvoke към UI нишката

    private AppSettings _settings;
    private readonly WindowInfo?[] _slots = new WindowInfo?[MaxSlots];
    private SlotPickerForm? _picker;
    private readonly LiveOverlayForm?[] _overlays = new LiveOverlayForm?[MaxSlots];
    private readonly System.Windows.Forms.Timer _overlayTimer;
    private readonly Native.WinEventProc _foregroundProc; // държим референция, иначе GC го събира
    private readonly IntPtr _foregroundHook;

    public TrayApp()
    {
        _settings = AppSettings.Load();

        _invoker = new Control();
        _ = _invoker.Handle;

        _tray = new NotifyIcon
        {
            Icon = AppIcon.Get(),
            Text = $"PokerStreamSlots {Updater.CurrentText}",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip(),
        };
        _tray.ContextMenuStrip.Opening += (_, _) => BuildMenu();
        _tray.DoubleClick += (_, _) => ShowCanvas();

        _canvas = new StreamCanvasForm(_settings);
        _canvas.Warning += msg => Balloon("PokerStreamSlots", msg, ToolTipIcon.Warning);
        _canvas.CanvasResized += size =>
        {
            _settings.CanvasWidth = size.Width;
            _settings.CanvasHeight = size.Height;
            _settings.Save();
        };
        _canvas.SlotRightClicked += ShowCanvasMenu;
        _canvas.Show();

        _hook = new MouseHook { MiddleDown = OnMiddleDown, OtherButtonDown = OnOtherButtonDown };

        _hotkeys = new HotkeyWindow();
        _hotkeys.Pressed += OnHotkey;
        var failed = new List<string>();
        const uint ctrlAlt = Native.MOD_CONTROL | Native.MOD_ALT;
        for (int i = 0; i < MaxSlots; i++)
            if (!_hotkeys.Register(i + 1, ctrlAlt, Keys.D1 + i)) failed.Add($"Ctrl+Alt+{i + 1}");
        if (!_hotkeys.Register(HotkeyPicker, ctrlAlt, Keys.S)) failed.Add("Ctrl+Alt+S");
        if (!_hotkeys.Register(HotkeyRemove, ctrlAlt, Keys.D0)) failed.Add("Ctrl+Alt+0");

        _tracker = new System.Windows.Forms.Timer { Interval = 1000 };
        _tracker.Tick += (_, _) => TrackWindows();
        _tracker.Start();

        // Овърлеят „НА СТРИЙМА“ трябва да следи масата плавно → по-често от _tracker.
        _overlayTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _overlayTimer.Tick += (_, _) => UpdateOverlays();
        _overlayTimer.Start();

        // При клик върху маса тя излиза най-отгоре → връщаме рамката над нея веднага, без да чакаме таймера.
        _foregroundProc = (_, _, _, _, _, _, _) => UpdateOverlays();
        _foregroundHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _foregroundProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);

        if (failed.Count > 0)
            Balloon("PokerStreamSlots", $"Тези клавиши са заети от друга програма: {string.Join(", ", failed)}", ToolTipIcon.Warning);

        Updater.Start(msg => Balloon("PokerStreamSlots", msg, ToolTipIcon.Info));
    }

    /// <summary>Отваря демото (инсталаторът го слага до exe-то) в браузъра.</summary>
    private void OpenDemo()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "PokerStreamSlots-demo.html");
        if (!File.Exists(file))
        {
            Balloon("PokerStreamSlots", "Не намирам демото до програмата. Има го в GitHub страницата на проекта.", ToolTipIcon.Warning);
            return;
        }
        Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
    }

    // ───────────────────────── вход ─────────────────────────

    private bool OnMiddleDown(Native.POINT pt)
    {
        if (!_settings.MiddleClickEnabled) return false;
        var win = WindowInfo.FromPoint(pt);
        if (win == null || !IsPokerWindow(win)) return false;

        _invoker.BeginInvoke(() => Pick(win, new Point(pt.X, pt.Y)));
        return true; // поглъщаме средния клик, за да не стига до клиента
    }

    private void OnOtherButtonDown(Native.POINT pt)
    {
        var p = _picker;
        if (p != null && !p.Bounds.Contains(pt.X, pt.Y))
            _invoker.BeginInvoke(p.SafeClose);
    }

    private void OnHotkey(int id)
    {
        var win = WindowInfo.UnderCursor();
        if (win == null) return;

        if (id is >= 1 and <= MaxSlots)
        {
            int slot = id - 1;
            if (slot >= _settings.Layout)
            {
                Balloon("PokerStreamSlots", $"Слот {id} не е в текущото оформление ({_settings.Layout} маси).", ToolTipIcon.Warning);
                return;
            }
            Safe(() => Assign(slot, win));
        }
        else if (id == HotkeyPicker)
        {
            Native.GetCursorPos(out var pt);
            Pick(win, new Point(pt.X, pt.Y));
        }
        else if (id == HotkeyRemove)
        {
            Safe(() => Remove(win.Handle));
        }
    }

    private bool IsPokerWindow(WindowInfo w)
        => _settings.PokerProcesses.Count == 0
        || _settings.PokerProcesses.Any(p => string.Equals(p, w.ExeName, StringComparison.OrdinalIgnoreCase));

    /// <summary>При 1 маса и празен слот слага направо; иначе показва модалчето (слотове + „Добави маса“).</summary>
    private void Pick(WindowInfo win, Point cursor)
    {
        if (_settings.Layout == 1 && _slots[0] == null)
        {
            Safe(() => Assign(0, win));
            return;
        }

        _picker?.SafeClose();
        var picker = new SlotPickerForm(win, _settings.Layout, _slots, cursor, CanAdd());
        picker.SlotChosen += slot => Safe(() => Assign(slot, win));
        picker.AddChosen += () => Safe(() => AddTable(win));
        picker.RemoveChosen += () => Safe(() => Remove(win.Handle));
        picker.FormClosed += (_, _) => { if (_picker == picker) _picker = null; picker.Dispose(); };
        _picker = picker;
        picker.ShowAndFocus();
    }

    // ───────────────────────── слотове ─────────────────────────

    /// <summary>Слага масата в слот. Ако вече е в друг слот, двата слота си разменят масите.</summary>
    private void Assign(int slot, WindowInfo win)
    {
        int existing = Array.FindIndex(_slots, s => s?.Handle == win.Handle);
        if (existing == slot) return;

        var previous = _slots[slot];
        if (existing >= 0)
        {
            // размяна: първо освобождаваме и двата слота, после слагаме наново
            _canvas.SetSource(existing, IntPtr.Zero);
            _slots[existing] = previous;
        }
        _canvas.SetSource(slot, IntPtr.Zero);
        _slots[slot] = win;

        _canvas.SetSource(slot, win.Handle);
        if (existing >= 0) _canvas.SetSource(existing, previous?.Handle ?? IntPtr.Zero);
    }

    private int FirstFreeSlot(int layout) => Array.FindIndex(_slots, 0, layout, s => s == null);

    /// <summary>Има ли къде да се добави маса: свободен слот или възможност за по-голямо оформление.</summary>
    private bool CanAdd() => _settings.Layout < 4 || FirstFreeSlot(4) >= 0;

    /// <summary>
    /// „+ Добави маса“: слага масата в първия свободен слот. Ако няма, оформлението расте
    /// 1 → 2 (новата маса до първата) или 2 → 4 (първите две остават горе, новата отива долу).
    /// </summary>
    private void AddTable(WindowInfo win)
    {
        int free = FirstFreeSlot(_settings.Layout);
        if (free < 0)
        {
            if (_settings.Layout >= 4)
            {
                Balloon("PokerStreamSlots", "И четирите слота са заети.", ToolTipIcon.Warning);
                return;
            }
            int oldLayout = _settings.Layout;
            SetLayout(oldLayout == 1 ? 2 : 4);
            free = FirstFreeSlot(_settings.Layout);
            if (free < 0) free = oldLayout; // в новите слотове има стари маси (от по-рано) → заменяме първата
        }
        Assign(free, win);
    }

    private void Remove(IntPtr hwnd)
    {
        int i = Array.FindIndex(_slots, s => s?.Handle == hwnd);
        if (i >= 0) RemoveSlot(i);
    }

    private void RemoveSlot(int i)
    {
        if (_slots[i] == null) return;
        _slots[i] = null;
        _canvas.SetSource(i, IntPtr.Zero);
        if (_settings.AutoCompact) Compact();
    }

    /// <summary>
    /// Свиване след махане/затваряне на маса: 4 слота с ≤2 маси → 2 на един ред; 2 слота с 1 маса → 1.
    /// Масите се преподреждат отпред, в същия ред. При 3 от 4 нищо не се мести (без скачане по стрийма).
    /// </summary>
    private void Compact()
    {
        var tables = _slots.Take(_settings.Layout).Where(w => w != null).Cast<WindowInfo>().ToList();
        if (tables.Count == 0) return; // празно — оставяме оформлението, за да се вижда къде да се сложи маса

        int target = tables.Count switch { 1 => 1, 2 => 2, _ => 4 };
        if (target >= _settings.Layout) return;

        for (int i = 0; i < MaxSlots; i++)
        {
            _slots[i] = null;
            _canvas.SetSource(i, IntPtr.Zero);
        }
        SetLayout(target);
        for (int i = 0; i < tables.Count; i++)
        {
            _slots[i] = tables[i];
            _canvas.SetSource(i, tables[i].Handle);
        }
    }

    /// <summary>Десен клик в прозореца за стрийма.</summary>
    private void ShowCanvasMenu(int slot, Point screen)
    {
        var menu = new ContextMenuStrip();
        if (slot >= 0 && _slots[slot] is { } w)
        {
            menu.Items.Add(new ToolStripMenuItem(w.ShortTitle(50)) { Enabled = false });
            menu.Items.Add("−  Махни от стрийма", null, (_, _) => Safe(() => RemoveSlot(slot)));
            menu.Items.Add(new ToolStripSeparator());
        }
        AddLayoutItems(menu.Items);
        menu.Items.Add("Изчисти слотовете", null, (_, _) => ClearAll());
        menu.Closed += (_, _) => _invoker.BeginInvoke(menu.Dispose);
        menu.Show(screen);
    }

    private void AddLayoutItems(ToolStripItemCollection items)
    {
        foreach (var n in new[] { 1, 2, 4 })
        {
            int layout = n;
            items.Add(new ToolStripMenuItem($"{n} {(n == 1 ? "маса" : "маси")}", null,
                (_, _) => SetLayout(layout)) { Checked = _settings.Layout == n });
        }
    }

    private void ClearAll()
    {
        for (int i = 0; i < MaxSlots; i++)
        {
            _slots[i] = null;
            _canvas.SetSource(i, IntPtr.Zero);
        }
    }

    /// <summary>
    /// Всяка секунда: затворена маса → празен слот; иначе обновяваме заглавието (за менюто) и
    /// размерите (ако масата е ресайзната). Масата се следи по прозорец (HWND), не по заглавие.
    /// </summary>
    private void TrackWindows()
    {
        for (int i = 0; i < MaxSlots; i++)
        {
            var w = _slots[i];
            if (w == null) continue;

            if (!Native.IsWindow(w.Handle))
            {
                RemoveSlot(i); // вкл. автоматично свиване
                continue;
            }

            var title = Native.GetTitle(w.Handle);
            if (title.Length > 0 && title != w.Title) _slots[i] = w with { Title = title };
        }
        _canvas.RefreshThumbnails();
    }

    /// <summary>Рамка „НА СТРИЙМА · N“ върху всяка маса, която е в слот от текущото оформление.</summary>
    private void UpdateOverlays()
    {
        for (int i = 0; i < MaxSlots; i++)
        {
            var target = _settings.ShowLiveIndicator && i < _settings.Layout ? _slots[i]?.Handle ?? IntPtr.Zero : IntPtr.Zero;
            var ov = _overlays[i];
            if (target == IntPtr.Zero)
            {
                if (ov != null) { ov.Dispose(); _overlays[i] = null; }
                continue;
            }
            if (ov == null || ov.IsDisposed) _overlays[i] = ov = new LiveOverlayForm();
            try { ov.Track(target, i); }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
    }

    private void SetLayout(int layout)
    {
        _settings.Layout = layout;
        _settings.Save();
        _canvas.SetLayout(layout);
    }

    private void ShowCanvas()
    {
        if (_canvas.WindowState == FormWindowState.Minimized) _canvas.WindowState = FormWindowState.Normal;
        _canvas.Show();
        _canvas.Activate();
    }

    // ───────────────────────── tray меню ─────────────────────────

    private void BuildMenu()
    {
        var m = _tray.ContextMenuStrip!;
        m.Items.Clear();

        m.Items.Add(new ToolStripMenuItem($"PokerStreamSlots {Updater.CurrentText}") { Enabled = false });
        m.Items.Add("Покажи прозореца за стрийма", null, (_, _) => ShowCanvas());
        m.Items.Add(new ToolStripSeparator());

        var layoutMenu = new ToolStripMenuItem("Оформление");
        AddLayoutItems(layoutMenu.DropDownItems);
        m.Items.Add(layoutMenu);

        for (int i = 0; i < _settings.Layout; i++)
        {
            var w = _slots[i];
            int slot = i;
            m.Items.Add(w == null
                ? new ToolStripMenuItem($"Слот {i + 1}: —") { Enabled = false }
                : new ToolStripMenuItem($"Слот {i + 1}: {w.ShortTitle(40)}   (клик = махни)", null,
                    (_, _) => Safe(() => RemoveSlot(slot))));
        }
        m.Items.Add("Изчисти слотовете", null, (_, _) => ClearAll());
        m.Items.Add(new ToolStripSeparator());

        m.Items.Add(new ToolStripMenuItem("Автоматично свиване (4→2→1) при махане на маса", null, (_, _) =>
        {
            _settings.AutoCompact = !_settings.AutoCompact;
            _settings.Save();
        }) { Checked = _settings.AutoCompact });

        m.Items.Add(new ToolStripMenuItem("Рамка „НА СТРИЙМА“ върху масите (само за теб)", null, (_, _) =>
        {
            _settings.ShowLiveIndicator = !_settings.ShowLiveIndicator;
            _settings.Save();
            UpdateOverlays();
        }) { Checked = _settings.ShowLiveIndicator });
        m.Items.Add(new ToolStripMenuItem("Среден бутон върху маса", null, (_, _) =>
        {
            _settings.MiddleClickEnabled = !_settings.MiddleClickEnabled;
            _settings.Save();
        }) { Checked = _settings.MiddleClickEnabled });
        m.Items.Add("Отвори настройките (settings.json)", null, (_, _) =>
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{AppSettings.FilePath}\"")));
        m.Items.Add("Презареди настройките", null, (_, _) =>
        {
            _settings = AppSettings.Load();
            _canvas.ApplySettings(_settings);
            Balloon("PokerStreamSlots", "Настройките са презаредени.", ToolTipIcon.Info);
        });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Как се ползва (демо)", null, (_, _) => OpenDemo());
        m.Items.Add("Провери за нова версия", null, (_, _) =>
            _ = Updater.CheckNowAsync(msg => Balloon("PokerStreamSlots", msg, ToolTipIcon.Info)));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Изход", null, (_, _) => ExitThread());
    }

    // ───────────────────────── помощни ─────────────────────────

    private void Safe(Action action)
    {
        try { action(); }
        catch (Exception ex) { Balloon("PokerStreamSlots: грешка", ex.Message, ToolTipIcon.Error); }
    }

    private void Balloon(string title, string text, ToolTipIcon icon)
        => _tray.ShowBalloonTip(3000, title, text, icon);

    protected override void ExitThreadCore()
    {
        _tracker.Stop();
        _overlayTimer.Stop();
        if (_foregroundHook != IntPtr.Zero) Native.UnhookWinEvent(_foregroundHook);
        foreach (var ov in _overlays) ov?.Dispose();
        _hook.Dispose();
        _hotkeys.Dispose();
        _picker?.SafeClose();
        _canvas.AllowClose = true;
        _canvas.Close();
        _tray.Visible = false;
        _tray.Dispose();
        _invoker.Dispose();
        base.ExitThreadCore();
    }
}
