using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace ArmDeviceAgent;

public sealed class RoundedButton : Button {
    public int Radius { get; set; } = 8;
    public Color BorderColor { get; set; } = Color.Transparent;
    public Color DisabledBackColor { get; set; } = Color.FromArgb(20, 20, 24);
    public Color DisabledForeColor { get; set; } = Color.FromArgb(85, 85, 92);

    private Color GetEffectiveParentColor() {
        Control? p = Parent;
        while (p != null && (p.BackColor == Color.Transparent || p.BackColor.A < 255)) p = p.Parent;
        return p?.BackColor ?? Color.FromArgb(18, 18, 20);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(GetEffectiveParentColor());
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = GetPath(rect, Radius);
        var bg = Enabled ? BackColor : DisabledBackColor;
        var fg = Enabled ? ForeColor : DisabledForeColor;
        using var brush = new SolidBrush(bg);
        g.FillPath(brush, path);
        if (BorderColor != Color.Transparent) {
            using var pen = new Pen(Enabled ? BorderColor : Color.FromArgb(36, 36, 40), 1f);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Text, Font, rect, fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static GraphicsPath GetPath(Rectangle r, int rad) {
        int d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

public sealed class DarkToggle : Control {
    private bool _checked;
    public event EventHandler? CheckedChanged;
    public bool Checked {
        get => _checked;
        set { if (_checked == value) return; _checked = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); }
    }

    public DarkToggle() {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Height = 36;
        Width = 200;
        Click += (_, _) => Checked = !Checked;
    }

    private Color GetEffectiveParentColor() {
        Control? p = Parent;
        while (p != null && (p.BackColor == Color.Transparent || p.BackColor.A < 255)) p = p.Parent;
        return p?.BackColor ?? Color.FromArgb(14, 14, 16);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(GetEffectiveParentColor());

        int boxSize = 16;
        int boxY = (Height - boxSize) / 2;
        var boxRect = new Rectangle(0, boxY, boxSize, boxSize);
        using var path = new GraphicsPath();
        int r = 4, d = r * 2;
        path.AddArc(boxRect.X, boxRect.Y, d, d, 180, 90);
        path.AddArc(boxRect.Right - d, boxRect.Y, d, d, 270, 90);
        path.AddArc(boxRect.Right - d, boxRect.Bottom - d, d, d, 0, 90);
        path.AddArc(boxRect.X, boxRect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();

        using var bg = new SolidBrush(_checked ? Color.FromArgb(62, 102, 79) : Color.FromArgb(24, 24, 28));
        g.FillPath(bg, path);
        using var pen = new Pen(_checked ? Color.FromArgb(108, 164, 130) : Color.FromArgb(63, 63, 70), 1.2f);
        g.DrawPath(pen, path);

        if (_checked) {
            using var checkPen = new Pen(Color.FromArgb(238, 238, 242), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(checkPen, new Point[] { new(4, boxY + 8), new(7, boxY + 11), new(12, boxY + 5) });
        }

        var textRect = new Rectangle(boxSize + 10, 0, Width - boxSize - 10, Height);
        TextRenderer.DrawText(g, Text, Font, textRect, ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

public sealed class MainForm : Form {
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string? pszSubIdList);

    private readonly Label _lblHeroTitle, _lblHeroDetails, _lblServerStatus, _lblScanStatus;
    private readonly Panel _heroPanel;
    private readonly DataGridView _grid;
    private readonly RoundedButton _btnInstall, _btnUninstall, _btnBaseline, _btnAllow, _btnBlock;
    private readonly DarkToggle _chkIncidentsOnly;
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _scanTimer;
    private readonly HashSet<string> _baseline = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seenCurrentKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<UiDeviceRow> _history = new();
    private readonly string _baselinePath = Path.Combine(AppContext.BaseDirectory, "baseline_devices.json");
    private UiDeviceRow? _selectedRow;
    private Color _heroAccent = Color.FromArgb(63, 63, 70);
    private bool _allowClose, _initialScanDone;
    private int _scanStep;
    private const string Svc = "ArmDeviceMonitorAgent";

    // Calm graphite palette
    private static readonly Color BgWindow    = Color.FromArgb(18, 18, 20);
    private static readonly Color BgSurface   = Color.FromArgb(24, 24, 28);
    private static readonly Color BgBar       = Color.FromArgb(14, 14, 16);
    private static readonly Color BgSelect    = Color.FromArgb(36, 38, 44);
    private static readonly Color BorderSub   = Color.FromArgb(42, 42, 48);

    private static readonly Color FgPrimary   = Color.FromArgb(238, 238, 242);
    private static readonly Color FgSecondary = Color.FromArgb(182, 182, 192);
    private static readonly Color FgMuted     = Color.FromArgb(128, 128, 138);

    // Muted semantic accents
    private static readonly Color WarnFg      = Color.FromArgb(224, 188, 118);
    private static readonly Color RiskFg      = Color.FromArgb(222, 136, 136);
    private static readonly Color OkFg        = Color.FromArgb(136, 198, 158);
    private static readonly Color NeutralBar  = Color.FromArgb(63, 63, 70);

    // Unified font family
    private static readonly Font FntHero      = new("Segoe UI Semibold", 13.5f, FontStyle.Regular);
    private static readonly Font FntHeader    = new("Segoe UI Semibold", 9.5f, FontStyle.Regular);
    private static readonly Font FntBody      = new("Segoe UI Semibold", 9.5f, FontStyle.Regular);
    private static readonly Font FntSub       = new("Segoe UI", 9.25f, FontStyle.Regular);
    private static readonly Font FntBtn       = new("Segoe UI Semibold", 9.25f, FontStyle.Regular);

    public MainForm() {
        Text = "ARM Security Agent";
        Width = 980; Height = 640; MinimumSize = new Size(840, 520); StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgWindow; ForeColor = FgPrimary; Font = FntBody;
        DoubleBuffered = true;

        var top = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = BgBar, Padding = new Padding(22, 0, 22, 1) };
        top.Paint += (_, e) => { using var pen = new Pen(BorderSub); e.Graphics.DrawLine(pen, 0, top.Height - 1, top.Width, top.Height - 1); };

        var lblMachine = new Label {
            Text = $"{Environment.MachineName}   \u00b7   \u041a\u043e\u043d\u0442\u0440\u043e\u043b\u044c USB",
            ForeColor = FgSecondary, Dock = DockStyle.Left, Width = 360,
            TextAlign = ContentAlignment.MiddleLeft, Font = FntBody
        };
        _lblServerStatus = new Label {
            Text = "\u041e\u0444\u043b\u0430\u0439\u043d", ForeColor = FgMuted, Dock = DockStyle.Right, Width = 110,
            TextAlign = ContentAlignment.MiddleRight, Font = FntBody
        };
        _lblScanStatus = new Label {
            Text = "\u041f\u043e\u0438\u0441\u043a \u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432...", ForeColor = WarnFg, Dock = DockStyle.Right, Width = 190,
            TextAlign = ContentAlignment.MiddleRight, Font = FntBody
        };
        top.Controls.Add(lblMachine);
        top.Controls.Add(_lblScanStatus);
        top.Controls.Add(_lblServerStatus);

        _heroPanel = new Panel { Dock = DockStyle.Top, Height = 118, BackColor = BgSurface, Padding = new Padding(26, 18, 22, 18) };
        _heroPanel.Paint += (_, e) => {
            using var barBrush = new SolidBrush(_heroAccent);
            e.Graphics.FillRectangle(barBrush, 0, 0, 4, _heroPanel.Height);
            using var pen = new Pen(BorderSub);
            e.Graphics.DrawLine(pen, 0, _heroPanel.Height - 1, _heroPanel.Width, _heroPanel.Height - 1);
        };

        var heroTextPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        _lblHeroTitle = new Label {
            Text = "\u0421\u043a\u0430\u043d\u0438\u0440\u043e\u0432\u0430\u043d\u0438\u0435 \u043f\u043e\u0440\u0442\u043e\u0432...", Font = FntHero, ForeColor = FgPrimary,
            Dock = DockStyle.Top, Height = 34, AutoEllipsis = true
        };
        _lblHeroDetails = new Label {
            Text = "\u0410\u0433\u0435\u043d\u0442 \u043f\u0440\u043e\u0432\u0435\u0440\u044f\u0435\u0442 \u043f\u043e\u0434\u043a\u043b\u044e\u0447\u0451\u043d\u043d\u0443\u044e USB-\u043f\u0435\u0440\u0438\u0444\u0435\u0440\u0438\u044e.",
            Font = FntSub, ForeColor = FgSecondary, Dock = DockStyle.Fill
        };
        heroTextPanel.Controls.Add(_lblHeroDetails); heroTextPanel.Controls.Add(_lblHeroTitle);

        var heroBtns = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 280, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 22, 0, 0), BackColor = Color.Transparent };
        _btnBlock = MakeBtn("\u0417\u0430\u0431\u043b\u043e\u043a\u0438\u0440\u043e\u0432\u0430\u0442\u044c", Color.FromArgb(84, 38, 40), FgPrimary, Color.FromArgb(124, 62, 66));
        _btnBlock.Visible = false; _btnBlock.Click += (_, _) => BlockSelectedDevice();
        _btnAllow = MakeBtn("\u0411\u0435\u0437\u043e\u043f\u0430\u0441\u043d\u043e", Color.FromArgb(36, 70, 52), FgPrimary, Color.FromArgb(64, 112, 86));
        _btnAllow.Visible = false; _btnAllow.Click += (_, _) => AllowSelectedDevice();
        heroBtns.Controls.AddRange([_btnBlock, _btnAllow]);

        _heroPanel.Controls.Add(heroTextPanel); _heroPanel.Controls.Add(heroBtns);

        var scanBar = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = BgWindow };
        scanBar.Paint += (_, e) => {
            if (_initialScanDone) return;
            int w = Math.Max(90, scanBar.Width / 5);
            int maxX = scanBar.Width + w;
            int x = (_scanStep * 18) % maxX - w;
            using var brush = new SolidBrush(WarnFg);
            e.Graphics.FillRectangle(brush, x, 0, w, scanBar.Height);
        };

        _grid = new DataGridView {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = BgWindow, BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, GridColor = Color.FromArgb(28, 28, 32),
            EnableHeadersVisualStyles = false, MultiSelect = false, Font = FntBody,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None
        };
        _grid.ColumnHeadersDefaultCellStyle.BackColor = BgBar;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = FgSecondary;
        _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = BgBar;
        _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = FgSecondary;
        _grid.ColumnHeadersDefaultCellStyle.Font = FntHeader;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(18, 0, 0, 0);
        _grid.ColumnHeadersHeight = 40;
        _grid.RowTemplate.Height = 40;
        _grid.DefaultCellStyle.BackColor = BgWindow;
        _grid.DefaultCellStyle.ForeColor = FgPrimary;
        _grid.DefaultCellStyle.SelectionBackColor = BgSelect;
        _grid.DefaultCellStyle.SelectionForeColor = FgPrimary;
        _grid.DefaultCellStyle.Padding = new Padding(18, 0, 0, 0);
        _grid.Paint += (_, e) => { using var pen = new Pen(BorderSub); e.Graphics.DrawLine(pen, 0, _grid.ColumnHeadersHeight - 1, _grid.Width, _grid.ColumnHeadersHeight - 1); };

        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u0412\u0440\u0435\u043c\u044f", FillWeight = 15, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u0421\u0442\u0430\u0442\u0443\u0441", FillWeight = 23, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u0423\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e", FillWeight = 44, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u041f\u043e\u0440\u0442", FillWeight = 18, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.SelectionChanged += (_, _) => OnGridSelectionChanged();

        var bot = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = BgBar, Padding = new Padding(20, 14, 20, 14) };
        bot.Paint += (_, e) => { using var pen = new Pen(BorderSub); e.Graphics.DrawLine(pen, 0, 0, bot.Width, 0); };

        var flowLeft = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = BgBar };
        _btnBaseline = MakeBtn("\u0417\u0430\u0444\u0438\u043a\u0441\u0438\u0440\u043e\u0432\u0430\u0442\u044c \u044d\u0442\u0430\u043b\u043e\u043d", Color.FromArgb(42, 46, 54), FgPrimary, Color.FromArgb(72, 78, 90));
        _btnBaseline.Width = 178;
        _btnBaseline.Click += (_, _) => SaveBaseline();

        _chkIncidentsOnly = new DarkToggle {
            Text = "\u0422\u043e\u043b\u044c\u043a\u043e \u043d\u0435\u0438\u0437\u0432\u0435\u0441\u0442\u043d\u044b\u0435", ForeColor = FgSecondary, Font = FntBody, Margin = new Padding(12, 0, 0, 0)
        };
        _chkIncidentsOnly.CheckedChanged += (_, _) => RedrawGrid();
        flowLeft.Controls.AddRange([_btnBaseline, _chkIncidentsOnly]);

        var flowRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = BgBar };
        _btnInstall = MakeBtn("\u0412 \u0441\u043b\u0443\u0436\u0431\u0443", BgSurface, FgSecondary, BorderSub); _btnInstall.Width = 104; _btnInstall.Click += (_, _) => InstallSvc();
        _btnUninstall = MakeBtn("\u0423\u0431\u0440\u0430\u0442\u044c", BgSurface, FgSecondary, BorderSub); _btnUninstall.Width = 88; _btnUninstall.Click += (_, _) => UninstallSvc();
        var btnLogs = MakeBtn("\u041b\u043e\u0433\u0438", BgSurface, FgSecondary, BorderSub); btnLogs.Width = 76; btnLogs.Click += (_, _) => Process.Start("explorer.exe", AppContext.BaseDirectory);
        var btnClr = MakeBtn("\u041e\u0447\u0438\u0441\u0442\u0438\u0442\u044c", BgSurface, FgSecondary, BorderSub); btnClr.Width = 98; btnClr.Margin = new Padding(0);
        btnClr.Click += (_, _) => { _history.Clear(); _grid.Rows.Clear(); _selectedRow = null; SetHeroState(NeutralBar, FgPrimary, "\u0416\u0443\u0440\u043d\u0430\u043b \u043e\u0447\u0438\u0449\u0435\u043d", "\u041e\u0436\u0438\u0434\u0430\u043d\u0438\u0435 \u043d\u043e\u0432\u044b\u0445 \u0441\u043e\u0431\u044b\u0442\u0438\u0439."); };
        flowRight.Controls.AddRange([_btnInstall, _btnUninstall, btnLogs, btnClr]);

        bot.Controls.Add(flowLeft); bot.Controls.Add(flowRight);

        Controls.Add(_grid); Controls.Add(scanBar); Controls.Add(_heroPanel); Controls.Add(top); Controls.Add(bot);

        var menu = new ContextMenuStrip();
        menu.Items.Add("\u041e\u0442\u043a\u0440\u044b\u0442\u044c", null, (_, _) => PopUpWindow());
        menu.Items.Add("\u0412\u044b\u0445\u043e\u0434", null, (_, _) => { _allowClose = true; Close(); });
        _trayIcon = new NotifyIcon { Icon = SystemIcons.Shield, Text = "ARM Security Agent", ContextMenuStrip = menu, Visible = true };

        _scanTimer = new System.Windows.Forms.Timer { Interval = 45 };
        _scanTimer.Tick += (_, _) => {
            _scanStep++;
            int dots = (_scanStep / 8) % 4;
            _lblScanStatus.Text = "\u041f\u043e\u0438\u0441\u043a \u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432" + new string('.', dots);
            scanBar.Invalidate();
        };
        _scanTimer.Start();

        LoadBaseline();
        UiEventBus.OnNewDeviceRow += r => {
            if (InvokeRequired) { BeginInvoke(() => { FinishInitialScan(scanBar); OnRow(r); }); return; }
            FinishInitialScan(scanBar);
            OnRow(r);
        };
        UiEventBus.OnBackendStatusChanged += (_, ok) => {
            void upd() { _lblServerStatus.Text = ok ? "\u0421\u0435\u0440\u0432\u0435\u0440 \u043e\u043d\u043b\u0430\u0439\u043d" : "\u041e\u0444\u043b\u0430\u0439\u043d"; _lblServerStatus.ForeColor = ok ? OkFg : FgMuted; }
            if (InvokeRequired) BeginInvoke(upd); else upd();
        };
        RefreshBtns();
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        try {
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            SetWindowTheme(_grid.Handle, "DarkMode_Explorer", null);
            foreach (Control c in _grid.Controls) {
                if (c is ScrollBar) SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
            }
        } catch { }
    }

    private static string ShortTitle(string raw) {
        string s = raw;
        s = s.Replace("\u0423\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e \u0432\u0432\u043e\u0434\u0430 (\u043a\u043b\u0430\u0432\u0438\u0430\u0442\u0443\u0440\u0430/\u043c\u044b\u0448\u044c)", "HID (\u043a\u043b\u0430\u0432/\u043c\u044b\u0448\u044c)");
        s = s.Replace("\u0410\u0443\u0434\u0438\u043e\u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e (\u0433\u0430\u0440\u043d\u0438\u0442\u0443\u0440\u0430/\u0437\u0432\u0443\u043a\u043e\u0432\u0430\u044f \u043a\u0430\u0440\u0442\u0430)", "\u0410\u0443\u0434\u0438\u043e / \u0413\u0430\u0440\u043d\u0438\u0442\u0443\u0440\u0430");
        s = s.Replace("\u0424\u043b\u0435\u0448\u043a\u0430 / \u0412\u043d\u0435\u0448\u043d\u0438\u0439 \u0434\u0438\u0441\u043a", "\u0424\u043b\u0435\u0448\u043a\u0430 / \u0414\u0438\u0441\u043a");
        s = s.Replace("\u0421\u043f\u0435\u0446\u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e (Vendor-Specific)", "\u0421\u043f\u0435\u0446\u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e");
        return s.Length > 42 ? s[..39] + "..." : s;
    }

    private void SetHeroState(Color accent, Color titleFg, string title, string details, bool showActions = false) {
        _heroAccent = accent;
        _lblHeroTitle.ForeColor = titleFg;
        _lblHeroTitle.Text = title;
        _lblHeroDetails.Text = details;
        _btnAllow.Visible = showActions;
        _btnBlock.Visible = showActions;
        _heroPanel.Invalidate();
    }

    private void FinishInitialScan(Panel scanBar) {
        if (_initialScanDone) return;
        _initialScanDone = true;
        _scanTimer.Stop();
        scanBar.Visible = false;
        _lblScanStatus.Text = "\u041c\u043e\u043d\u0438\u0442\u043e\u0440\u0438\u043d\u0433 \u0430\u043a\u0442\u0438\u0432\u0435\u043d";
        _lblScanStatus.ForeColor = OkFg;
        if (_selectedRow == null) {
            SetHeroState(OkFg, FgPrimary, "\u0412\u0441\u0451 \u0441\u043f\u043e\u043a\u043e\u0439\u043d\u043e", "\u041d\u0430\u0436\u043c\u0438\u0442\u0435 \u043d\u0430 \u0441\u0442\u0440\u043e\u043a\u0443 \u0432 \u0442\u0430\u0431\u043b\u0438\u0446\u0435, \u0447\u0442\u043e\u0431\u044b \u043f\u043e\u0441\u043c\u043e\u0442\u0440\u0435\u0442\u044c \u0434\u0435\u0442\u0430\u043b\u0438 \u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u0430.");
        }
    }

    private static RoundedButton MakeBtn(string text, Color bg, Color fg, Color border) {
        var b = new RoundedButton {
            Text = text, Width = 116, Height = 36, FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = fg,
            BorderColor = border, Radius = 8, Margin = new Padding(0, 0, 8, 0), Cursor = Cursors.Hand, Font = FntBtn
        };
        b.FlatAppearance.BorderSize = 0;
        b.MouseEnter += (_, _) => { if (b.Enabled) { b.BackColor = Color.FromArgb(Math.Min(255, bg.R + 12), Math.Min(255, bg.G + 12), Math.Min(255, bg.B + 12)); b.Invalidate(); } };
        b.MouseLeave += (_, _) => { b.BackColor = bg; b.Invalidate(); };
        return b;
    }

    private static string DeviceKey(UiDeviceRow r) => $"{r.DeviceTitle}|{r.Details}|{r.Port}".Trim();

    private (int level, string status, string reason) EvaluateThreat(UiDeviceRow r) {
        if (r.StatusBadge.Contains("\u041e\u0422\u041a\u041b\u042e\u0427\u0415\u041d\u041e"))
            return (0, "\u041e\u0442\u043a\u043b\u044e\u0447\u0435\u043d\u043e", r.Details);

        string key = DeviceKey(r);
        string t = r.DeviceTitle.ToLowerInvariant();
        string d = r.Details.ToLowerInvariant();
        bool inBase = _baseline.Count > 0 && _baseline.Contains(key);
        bool isNet = t.Contains("\u0441\u0435\u0442") || t.Contains("rndis") || t.Contains("ethernet");
        bool isStore = t.Contains("\u0444\u043b\u0435\u0448\u043a") || t.Contains("\u0434\u0438\u0441\u043a");
        bool noSerial = d.Contains("\u0431\u0435\u0437 \u0441\u0435\u0440\u0438\u0439\u043d\u0438\u043a\u0430");
        bool badUsb = d.Contains("\u0441\u043e\u0441\u0442\u0430\u0432\u043d\u043e\u0435") && (t.Contains("\u043a\u043b\u0430\u0432\u0438\u0430\u0442\u0443\u0440") || t.Contains("\u0444\u043b\u0435\u0448\u043a"));

        if (inBase) return (0, "\u042d\u0442\u0430\u043b\u043e\u043d", $"\u0414\u043e\u0432\u0435\u0440\u0435\u043d\u043d\u043e\u0435  \u00b7  {r.Details}");
        if (isNet) return (2, "\u0412\u044b\u0441\u043e\u043a\u0438\u0439 \u0440\u0438\u0441\u043a", $"USB-\u0441\u0435\u0442\u044c  \u00b7  {r.Details}");
        if (badUsb) return (2, "\u0412\u044b\u0441\u043e\u043a\u0438\u0439 \u0440\u0438\u0441\u043a", $"\u0421\u043e\u0441\u0442\u0430\u0432\u043d\u043e\u0435 BadUSB  \u00b7  {r.Details}");
        if (isStore && noSerial && _baseline.Count > 0) return (1, "\u041d\u0435\u0438\u0437\u0432\u0435\u0441\u0442\u043d\u043e\u0435", $"\u041d\u0430\u043a\u043e\u043f\u0438\u0442\u0435\u043b\u044c \u0431\u0435\u0437 \u0441\u0435\u0440\u0438\u0439\u043d\u0438\u043a\u0430  \u00b7  {r.Details}");
        if (_baseline.Count > 0) return (1, "\u041d\u0435\u0438\u0437\u0432\u0435\u0441\u0442\u043d\u043e\u0435", $"\u041d\u0435\u0442 \u0432 \u044d\u0442\u0430\u043b\u043e\u043d\u0435  \u00b7  {r.Details}");
        return (0, "\u041e\u0431\u043d\u0430\u0440\u0443\u0436\u0435\u043d\u043e", r.Details);
    }

    private void OnRow(UiDeviceRow r) {
        _seenCurrentKeys.Add(DeviceKey(r));
        _history.Insert(0, r);
        var eval = EvaluateThreat(r);

        if (!_chkIncidentsOnly.Checked || eval.level > 0) AddRowToGrid(r, eval);

        if (eval.level > 0 && !r.StatusBadge.Contains("\u0411\u042b\u041b\u041e")) {
            SetDeviceEnabled(r, false);
            ShowHeroForRow(r, eval);
            PopUpWindow();
        }
    }

    private void AddRowToGrid(UiDeviceRow r, (int level, string status, string reason) eval) {
        _grid.Rows.Insert(0, r.Time, eval.status, ShortTitle(r.DeviceTitle), r.Port);
        var row = _grid.Rows[0];
        row.Tag = r;
        row.DefaultCellStyle.BackColor = BgWindow;
        row.DefaultCellStyle.ForeColor = FgPrimary;
        row.DefaultCellStyle.SelectionForeColor = FgPrimary;

        // Highlight Status & Device cells (keeps Time & Port clean/neutral, and preserves color when selected)
        Color c = eval.level == 2 ? RiskFg : eval.level == 1 ? WarnFg : (eval.status == "\u042d\u0442\u0430\u043b\u043e\u043d" ? OkFg : FgSecondary);
        row.Cells[1].Style.ForeColor = c;
        row.Cells[1].Style.SelectionForeColor = c;
        if (eval.level > 0) {
            row.Cells[2].Style.ForeColor = c;
            row.Cells[2].Style.SelectionForeColor = c;
        }
    }

    private void OnGridSelectionChanged() {
        if (_grid.SelectedRows.Count == 0) return;
        if (_grid.SelectedRows[0].Tag is not UiDeviceRow r) return;
        ShowHeroForRow(r, EvaluateThreat(r));
    }

    private void ShowHeroForRow(UiDeviceRow r, (int level, string status, string reason) eval) {
        _selectedRow = r;
        Color accent = eval.level == 2 ? RiskFg : eval.level == 1 ? WarnFg : (eval.status == "\u042d\u0442\u0430\u043b\u043e\u043d" ? OkFg : NeutralBar);
        Color titleFg = eval.level == 2 ? RiskFg : eval.level == 1 ? WarnFg : FgPrimary;
        SetHeroState(accent, titleFg, $"{eval.status}  \u00b7  {ShortTitle(r.DeviceTitle)}", $"{eval.reason}\n\u041f\u043e\u0440\u0442: {r.Port}   \u00b7   {r.Time}   \u00b7   {r.User}", eval.level > 0);
    }

    private void AllowSelectedDevice() {
        if (_selectedRow == null) return;
        _baseline.Add(DeviceKey(_selectedRow));
        File.WriteAllText(_baselinePath, JsonSerializer.Serialize(_baseline.ToArray()));
        SetDeviceEnabled(_selectedRow, true);
        RedrawGrid();
        ShowHeroForRow(_selectedRow, EvaluateThreat(_selectedRow));
    }

    private void BlockSelectedDevice() {
        if (_selectedRow == null) return;
        SetDeviceEnabled(_selectedRow, false);
        SetHeroState(RiskFg, RiskFg, $"\u0417\u0430\u0431\u043b\u043e\u043a\u0438\u0440\u043e\u0432\u0430\u043d\u043e  \u00b7  {ShortTitle(_selectedRow.DeviceTitle)}", "\u0423\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e \u043e\u0442\u043a\u043b\u044e\u0447\u0435\u043d\u043e \u0432 Windows.");
    }

    private static void SetDeviceEnabled(UiDeviceRow r, bool enable) {
        var m = Regex.Match(r.Details, @"VID:([0-9A-Fa-f]{4}).*?PID:([0-9A-Fa-f]{4})");
        if (!m.Success) return;
        string vid = m.Groups[1].Value.ToUpperInvariant();
        string pid = m.Groups[2].Value.ToUpperInvariant();
        string action = enable ? "Enable-PnpDevice" : "Disable-PnpDevice";
        string cmd = $"-NoProfile -Command \"Get-PnpDevice -PresentOnly | Where-Object {{ $_.InstanceId -match 'VID_{vid}&PID_{pid}' }} | {action} -Confirm:$false -ErrorAction SilentlyContinue\"";
        Task.Run(() => {
            try { using var p = Process.Start(new ProcessStartInfo("powershell.exe", cmd) { CreateNoWindow = true, UseShellExecute = false }); p?.WaitForExit(4000); }
            catch { }
        });
    }

    private void RedrawGrid() {
        _grid.Rows.Clear();
        for (int i = _history.Count - 1; i >= 0; i--) {
            var r = _history[i];
            var eval = EvaluateThreat(r);
            if (!_chkIncidentsOnly.Checked || eval.level > 0) AddRowToGrid(r, eval);
        }
    }

    private void SaveBaseline() {
        _baseline.Clear();
        foreach (var k in _seenCurrentKeys) _baseline.Add(k);
        File.WriteAllText(_baselinePath, JsonSerializer.Serialize(_baseline.ToArray()));
        SetHeroState(OkFg, OkFg, $"\u042d\u0442\u0430\u043b\u043e\u043d \u043e\u0431\u043d\u043e\u0432\u043b\u0451\u043d ({_baseline.Count})", "\u041d\u043e\u0432\u044b\u0435 \u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u0430 \u0431\u0443\u0434\u0443\u0442 \u043f\u0440\u0438\u043e\u0441\u0442\u0430\u043d\u0430\u0432\u043b\u0438\u0432\u0430\u0442\u044c\u0441\u044f \u0434\u043e \u043f\u0440\u043e\u0432\u0435\u0440\u043a\u0438.");
        RedrawGrid();
    }

    private void LoadBaseline() {
        if (!File.Exists(_baselinePath)) return;
        try {
            var arr = JsonSerializer.Deserialize<string[]>(File.ReadAllText(_baselinePath));
            if (arr != null) foreach (var k in arr) _baseline.Add(k);
        } catch { }
    }

    private void PopUpWindow() {
        Show();
        WindowState = FormWindowState.Normal;
        TopMost = true;
        Activate();
        TopMost = false;
    }

    private void InstallSvc() {
        string p = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ArmDeviceAgent.exe");
        Sc($"create {Svc} binPath= \"\\\"{p}\\\" --service\" start= auto");
        Sc($"start {Svc}");
        RefreshBtns();
        var sc = ServiceController.GetServices().FirstOrDefault(s => s.ServiceName.Equals(Svc, StringComparison.OrdinalIgnoreCase));
        if (sc != null) {
            SetHeroState(OkFg, OkFg, "\u0421\u043b\u0443\u0436\u0431\u0430 \u0443\u0441\u0442\u0430\u043d\u043e\u0432\u043b\u0435\u043d\u0430", $"\u0421\u0442\u0430\u0442\u0443\u0441: {sc.Status}   \u00b7   \u0410\u0432\u0442\u043e\u0437\u0430\u043f\u0443\u0441\u043a \u0432\u043a\u043b\u044e\u0447\u0451\u043d.");
        } else {
            SetHeroState(RiskFg, RiskFg, "\u041d\u0435 \u0443\u0434\u0430\u043b\u043e\u0441\u044c \u0443\u0441\u0442\u0430\u043d\u043e\u0432\u0438\u0442\u044c \u0441\u043b\u0443\u0436\u0431\u0443", "\u0417\u0430\u043f\u0443\u0441\u0442\u0438\u0442\u0435 \u043f\u0440\u0438\u043b\u043e\u0436\u0435\u043d\u0438\u0435 \u043e\u0442 \u0438\u043c\u0435\u043d\u0438 \u0410\u0434\u043c\u0438\u043d\u0438\u0441\u0442\u0440\u0430\u0442\u043e\u0440\u0430.");
        }
    }

    private void UninstallSvc() {
        Sc($"stop {Svc}");
        Sc($"delete {Svc}");
        RefreshBtns();
        bool exists = ServiceController.GetServices().Any(s => s.ServiceName.Equals(Svc, StringComparison.OrdinalIgnoreCase));
        if (!exists) {
            SetHeroState(NeutralBar, FgPrimary, "\u0421\u043b\u0443\u0436\u0431\u0430 \u0443\u0434\u0430\u043b\u0435\u043d\u0430", "\u0410\u0433\u0435\u043d\u0442 \u0440\u0430\u0431\u043e\u0442\u0430\u0435\u0442 \u0442\u043e\u043b\u044c\u043a\u043e \u043f\u043e\u043a\u0430 \u043e\u0442\u043a\u0440\u044b\u0442\u043e \u043e\u043a\u043d\u043e.");
        } else {
            SetHeroState(RiskFg, RiskFg, "\u041d\u0435 \u0443\u0434\u0430\u043b\u043e\u0441\u044c \u0443\u0434\u0430\u043b\u0438\u0442\u044c \u0441\u043b\u0443\u0436\u0431\u0443", "\u041f\u0440\u043e\u0432\u0435\u0440\u044c\u0442\u0435 \u043f\u0440\u0430\u0432\u0430 \u0410\u0434\u043c\u0438\u043d\u0438\u0441\u0442\u0440\u0430\u0442\u043e\u0440\u0430.");
        }
    }

    private void RefreshBtns() {
        bool on = ServiceController.GetServices().Any(s => s.ServiceName.Equals(Svc, StringComparison.OrdinalIgnoreCase));
        _btnInstall.Enabled = !on;
        _btnUninstall.Enabled = on;
        _btnInstall.Invalidate();
        _btnUninstall.Invalidate();
    }

    private static void Sc(string a) { using var p = Process.Start(new ProcessStartInfo("sc.exe", a) { CreateNoWindow = true, UseShellExecute = false }); p?.WaitForExit(5000); }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (!_allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; } _scanTimer.Dispose(); _trayIcon.Visible = false; _trayIcon.Dispose(); base.OnFormClosing(e); }
}
