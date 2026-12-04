namespace PokerStreamSlots;

/// <summary>Мини модалче до курсора: мрежа 1 / 2 / 4 слота, клик или цифра 1–4, Esc за отказ.</summary>
internal sealed class SlotPickerForm : Form
{
    private static readonly Color Bg = Color.FromArgb(28, 28, 34);
    private static readonly Color SlotBg = Color.FromArgb(46, 46, 56);
    private static readonly Color SlotHere = Color.FromArgb(32, 110, 72);

    private readonly int _layout;
    private bool _closing;

    private readonly bool _canAdd;
    private readonly bool _onStream;

    /// <summary>„− Махни от стрийма“ (само ако масата в момента е в някой слот).</summary>
    public event Action? RemoveChosen;

    public event Action<int>? SlotChosen;

    /// <summary>„+ Добави маса“: следващ свободен слот, а ако няма — по-голямо оформление (1→2→4).</summary>
    public event Action? AddChosen;

    public SlotPickerForm(WindowInfo target, int layout, IReadOnlyList<WindowInfo?> slots, Point cursor, bool canAdd)
    {
        _layout = layout;
        _canAdd = canAdd;
        _onStream = slots.Any(s => s?.Handle == target.Handle);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        BackColor = Bg;
        Padding = new Padding(LogicalToDeviceUnits(8));
        Font = new Font("Segoe UI", 9f);

        var header = new Label
        {
            Text = string.IsNullOrWhiteSpace(target.Title) ? "(без заглавие)" : target.Title,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Dock = DockStyle.Top,
            AutoEllipsis = true,
            Height = LogicalToDeviceUnits(22),
        };
        var sub = new Label
        {
            Text = layout == 1
                ? $"{target.ExeName}  ·  1 = замени, + = добави, Esc = отказ"
                : $"{target.ExeName}  ·  слот 1–{layout}{(canAdd ? ", + = добави" : "")}, Esc = отказ",
            ForeColor = Color.FromArgb(150, 150, 165),
            Dock = DockStyle.Top,
            Height = LogicalToDeviceUnits(20),
        };

        var (cols, rows) = layout switch { 1 => (1, 1), 2 => (2, 1), _ => (2, 2) };
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = cols,
            RowCount = rows,
            Padding = new Padding(0, LogicalToDeviceUnits(4), 0, 0),
        };
        for (int c = 0; c < cols; c++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cols));
        for (int r = 0; r < rows; r++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / rows));

        for (int i = 0; i < layout; i++)
        {
            var occupant = slots[i];
            bool here = occupant?.Handle == target.Handle;
            var b = new Button
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(LogicalToDeviceUnits(3)),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = here ? SlotHere : SlotBg,
                TabStop = false,
                Text = $"{i + 1}\n{(occupant == null ? "празен" : occupant.ShortTitle(24))}",
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 100);
            int idx = i;
            b.Click += (_, _) => Choose(idx);
            grid.Controls.Add(b, i % cols, i / cols);
        }

        // Dock-ът се подрежда в обратен ред на добавяне: header най-горе, sub под него,
        // бутонът „+“ най-долу, grid запълва останалото.
        Controls.Add(grid);
        if (_onStream)
        {
            var remove = new Button
            {
                Dock = DockStyle.Bottom,
                Height = LogicalToDeviceUnits(30),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = Color.FromArgb(140, 45, 45),
                TabStop = false,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Text = "−  Махни от стрийма",
            };
            remove.FlatAppearance.BorderColor = Color.FromArgb(190, 80, 80);
            remove.Click += (_, _) => ChooseRemove();
            Controls.Add(remove);
        }
        if (canAdd)
        {
            var add = new Button
            {
                Dock = DockStyle.Bottom,
                Height = LogicalToDeviceUnits(34),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = Color.FromArgb(40, 80, 140),
                TabStop = false,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Text = layout switch
                {
                    1 => "+  Добави маса (стават 2)",
                    2 when slots.Take(2).All(s => s != null) => "+  Добави маса (стават 4)",
                    _ => "+  Добави маса",
                },
            };
            add.FlatAppearance.BorderColor = Color.FromArgb(70, 120, 190);
            add.Click += (_, _) => ChooseAdd();
            Controls.Add(add);
        }
        Controls.Add(sub);
        Controls.Add(header);

        var logical = layout switch { 1 => new Size(280, 150), 2 => new Size(340, 150), _ => new Size(320, 220) };
        if (canAdd) logical.Height += 38;
        if (_onStream) logical.Height += 34;
        Size = new Size(LogicalToDeviceUnits(logical.Width), LogicalToDeviceUnits(logical.Height));

        var area = Screen.FromPoint(cursor).WorkingArea;
        int x = Math.Clamp(cursor.X - Width / 2, area.Left, area.Right - Width);
        int y = Math.Clamp(cursor.Y - LogicalToDeviceUnits(30), area.Top, area.Bottom - Height);
        Location = new Point(x, y);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_TOOLWINDOW; // не се показва в Alt+Tab
            return cp;
        }
    }

    public void ShowAndFocus()
    {
        Show();
        Activate();
        Native.SetForegroundWindow(Handle);
    }

    private void Choose(int slot)
    {
        if (_closing) return;
        SlotChosen?.Invoke(slot);
        SafeClose();
    }

    private void ChooseAdd()
    {
        if (_closing || !_canAdd) return;
        AddChosen?.Invoke();
        SafeClose();
    }

    private void ChooseRemove()
    {
        if (_closing || !_onStream) return;
        RemoveChosen?.Invoke();
        SafeClose();
    }

    public void SafeClose()
    {
        if (_closing || IsDisposed) return;
        _closing = true;
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) { SafeClose(); return; }
        if (e.KeyCode is Keys.Add or Keys.Oemplus) { ChooseAdd(); return; }
        if (e.KeyCode is Keys.Subtract or Keys.OemMinus or Keys.Delete) { ChooseRemove(); return; }

        int n = e.KeyCode switch
        {
            >= Keys.D1 and <= Keys.D4 => e.KeyCode - Keys.D1,
            >= Keys.NumPad1 and <= Keys.NumPad4 => e.KeyCode - Keys.NumPad1,
            _ => -1,
        };
        if (n >= 0 && n < _layout) Choose(n);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        SafeClose();
    }
}
