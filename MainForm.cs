using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.RegularExpressions;

namespace ArmDeviceAgent;

public sealed record ThemePalette(
    bool IsDark,
    Color BgWindow,
    Color BgSurface,
    Color BgBar,
    Color BgSelect,
    Color GridLine,
    Color BorderSub,
    Color FgPrimary,
    Color FgSecondary,
    Color FgMuted,
    Color WarnFg,
    Color RiskFg,
    Color OkFg,
    Color NeutralBar,
    Color AllowBg,
    Color AllowBorder,
    Color AllowFg,
    Color BlockBg,
    Color BlockBorder,
    Color BlockFg,
    Color PrimaryBtnBg,
    Color PrimaryBtnBorder,
    Color DisabledBtnBg,
    Color DisabledBtnFg,
    Color DisabledBtnBorder,
    Color ToggleOffBg,
    Color ToggleOffBorder,
    Color ToggleOnBg,
    Color ToggleOnBorder,
    Color ToggleCheck
)
{
    public static readonly ThemePalette Dark = new(
        IsDark: true,
        BgWindow: Color.FromArgb(18, 18, 20),
        BgSurface: Color.FromArgb(24, 24, 28),
        BgBar: Color.FromArgb(14, 14, 16),
        BgSelect: Color.FromArgb(36, 38, 44),
        GridLine: Color.FromArgb(28, 28, 32),
        BorderSub: Color.FromArgb(42, 42, 48),
        FgPrimary: Color.FromArgb(238, 238, 242),
        FgSecondary: Color.FromArgb(182, 182, 192),
        FgMuted: Color.FromArgb(128, 128, 138),
        WarnFg: Color.FromArgb(224, 188, 118),
        RiskFg: Color.FromArgb(222, 136, 136),
        OkFg: Color.FromArgb(136, 198, 158),
        NeutralBar: Color.FromArgb(63, 63, 70),
        AllowBg: Color.FromArgb(36, 70, 52),
        AllowBorder: Color.FromArgb(64, 112, 86),
        AllowFg: Color.FromArgb(238, 238, 242),
        BlockBg: Color.FromArgb(84, 38, 40),
        BlockBorder: Color.FromArgb(124, 62, 66),
        BlockFg: Color.FromArgb(238, 238, 242),
        PrimaryBtnBg: Color.FromArgb(42, 46, 54),
        PrimaryBtnBorder: Color.FromArgb(72, 78, 90),
        DisabledBtnBg: Color.FromArgb(20, 20, 24),
        DisabledBtnFg: Color.FromArgb(85, 85, 92),
        DisabledBtnBorder: Color.FromArgb(36, 36, 40),
        ToggleOffBg: Color.FromArgb(24, 24, 28),
        ToggleOffBorder: Color.FromArgb(63, 63, 70),
        ToggleOnBg: Color.FromArgb(62, 102, 79),
        ToggleOnBorder: Color.FromArgb(108, 164, 130),
        ToggleCheck: Color.FromArgb(238, 238, 242)
    );

    public static readonly ThemePalette Light = new(
        IsDark: false,
        BgWindow: Color.FromArgb(244, 245, 247),
        BgSurface: Color.FromArgb(255, 255, 255),
        BgBar: Color.FromArgb(234, 236, 240),
        BgSelect: Color.FromArgb(224, 229, 238),
        GridLine: Color.FromArgb(228, 231, 236),
        BorderSub: Color.FromArgb(208, 213, 221),
        FgPrimary: Color.FromArgb(24, 26, 32),
        FgSecondary: Color.FromArgb(71, 78, 92),
        FgMuted: Color.FromArgb(112, 119, 136),
        WarnFg: Color.FromArgb(154, 103, 0),
        RiskFg: Color.FromArgb(180, 35, 24),
        OkFg: Color.FromArgb(22, 118, 66),
        NeutralBar: Color.FromArgb(152, 160, 174),
        AllowBg: Color.FromArgb(22, 118, 66),
        AllowBorder: Color.FromArgb(18, 96, 54),
        AllowFg: Color.FromArgb(255, 255, 255),
        BlockBg: Color.FromArgb(180, 35, 24),
        BlockBorder: Color.FromArgb(148, 28, 19),
        BlockFg: Color.FromArgb(255, 255, 255),
        PrimaryBtnBg: Color.FromArgb(218, 224, 233),
        PrimaryBtnBorder: Color.FromArgb(184, 192, 206),
        DisabledBtnBg: Color.FromArgb(226, 229, 234),
        DisabledBtnFg: Color.FromArgb(150, 156, 168),
        DisabledBtnBorder: Color.FromArgb(208, 213, 221),
        ToggleOffBg: Color.FromArgb(255, 255, 255),
        ToggleOffBorder: Color.FromArgb(152, 160, 174),
        ToggleOnBg: Color.FromArgb(22, 118, 66),
        ToggleOnBorder: Color.FromArgb(18, 96, 54),
        ToggleCheck: Color.FromArgb(255, 255, 255)
    );
}

public sealed class RoundedButton : Button
{
    public int Radius { get; set; } = 8;
    public Color BorderColor { get; set; } = Color.Transparent;
    public Color BaseBackColor { get; set; } = Color.FromArgb(24, 24, 28);
    public Color DisabledBackColor { get; set; } = Color.FromArgb(20, 20, 24);
    public Color DisabledForeColor { get; set; } = Color.FromArgb(85, 85, 92);
    public Color DisabledBorderColor { get; set; } = Color.FromArgb(36, 36, 40);
    public bool IsDarkHover { get; set; } = true;
    public string IconKind { get; set; } = string.Empty;

    private Color GetEffectiveParentColor()
    {
        Control? p = Parent;
        while (p != null && (p.BackColor == Color.Transparent || p.BackColor.A < 255)) p = p.Parent;
        return p?.BackColor ?? Color.FromArgb(18, 18, 20);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(GetEffectiveParentColor());
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = GetPath(rect, Radius);
        var bg = Enabled ? BackColor : DisabledBackColor;
        var fg = Enabled ? ForeColor : DisabledForeColor;
        using var brush = new SolidBrush(bg);
        g.FillPath(brush, path);
        if (BorderColor != Color.Transparent)
        {
            using var pen = new Pen(Enabled ? BorderColor : DisabledBorderColor, 1f);
            g.DrawPath(pen, path);
        }
        if (IconKind == "sun")
        {
            float cx = Width / 2f, cy = Height / 2f, cr = 4.5f;
            using var p = new Pen(fg, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawEllipse(p, cx - cr, cy - cr, cr * 2, cr * 2);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4.0;
                g.DrawLine(p,
                    cx + (float)Math.Cos(a) * 7.2f, cy + (float)Math.Sin(a) * 7.2f,
                    cx + (float)Math.Cos(a) * 9.5f, cy + (float)Math.Sin(a) * 9.5f);
            }
        }
        else if (IconKind == "moon")
        {
            float cx = Width / 2f, cy = Height / 2f;
            using var moon = new SolidBrush(fg);
            g.FillEllipse(moon, cx - 6.5f, cy - 6.5f, 13f, 13f);
            using var cut = new SolidBrush(bg);
            g.FillEllipse(cut, cx - 2.2f, cy - 8.2f, 12f, 12f);
        }
        else
        {
            TextRenderer.DrawText(g, Text, Font, rect, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    private static GraphicsPath GetPath(Rectangle r, int rad)
    {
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

public sealed class DarkToggle : Control
{
    private bool _checked;
    public event EventHandler? CheckedChanged;
    public Color OffBg { get; set; } = Color.FromArgb(24, 24, 28);
    public Color OffBorder { get; set; } = Color.FromArgb(63, 63, 70);
    public Color OnBg { get; set; } = Color.FromArgb(62, 102, 79);
    public Color OnBorder { get; set; } = Color.FromArgb(108, 164, 130);
    public Color CheckColor { get; set; } = Color.FromArgb(238, 238, 242);

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public DarkToggle()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Height = 36;
        Width = 200;
        Click += (_, _) => Checked = !Checked;
    }

    private Color GetEffectiveParentColor()
    {
        Control? p = Parent;
        while (p != null && (p.BackColor == Color.Transparent || p.BackColor.A < 255)) p = p.Parent;
        return p?.BackColor ?? Color.FromArgb(14, 14, 16);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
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

        using var bg = new SolidBrush(_checked ? OnBg : OffBg);
        g.FillPath(bg, path);
        using var pen = new Pen(_checked ? OnBorder : OffBorder, 1.2f);
        g.DrawPath(pen, path);

        if (_checked)
        {
            using var checkPen = new Pen(CheckColor, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(checkPen, new Point[] { new(4, boxY + 8), new(7, boxY + 11), new(12, boxY + 5) });
        }

        var textRect = new Rectangle(boxSize + 10, 0, Width - boxSize - 10, Height);
        TextRenderer.DrawText(g, Text, Font, textRect, ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

public sealed class MainForm : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);
    private const int WM_SETREDRAW = 0x000B;
    private const uint RDW_INVALIDATE = 0x0001, RDW_ERASE = 0x0004, RDW_ALLCHILDREN = 0x0080, RDW_UPDATENOW = 0x0100, RDW_FRAME = 0x0400;
    private long _lastThemeToggleTick;
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string? pszSubIdList);

    private sealed record RowViewModel(
        string RowKey,
        string Time,
        string StatusText,
        string DisplayName,
        string Port,
        string Details,
        string User,
        RiskLevel Risk,
        bool IsInBaseline,
        DeviceDescriptor Descriptor
    );

    private readonly Panel _topPanel, _heroPanel, _botPanel, _scanBar;
    private readonly FlowLayoutPanel _flowLeft, _flowRight;
    private readonly Label _lblMachine, _lblHeroTitle, _lblHeroDetails, _lblServerStatus, _lblScanStatus;
    private readonly Button _btnWinMin, _btnWinMax, _btnWinClose;
    private readonly DataGridView _grid;
    private readonly RoundedButton _btnInstall, _btnUninstall, _btnBaseline, _btnAllow, _btnBlock, _btnLogs, _btnClr, _btnTheme;
    private readonly DarkToggle _chkIncidentsOnly;
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _scanTimer;
    private readonly System.Windows.Forms.Timer _logWatchTimer;

    private readonly PolicyEngine _policy = new();
    private readonly AuditLogService _auditLog = AuditLogService.Shared;
    private readonly AgentIpcClient _ipc = new();

    private readonly Dictionary<string, RowViewModel> _activeDevices = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset _lastLogCheckUtc = DateTimeOffset.UtcNow;
    private RowViewModel? _selectedRow;
    private ThemePalette _theme;
    private string _heroAccentKind = "neutral";
    private bool _backendOnline;
    private bool _allowClose, _initialScanDone;
    private int _scanStep;

    private const string Svc = "ArmDeviceMonitorAgent";

    private static readonly Font FntHero   = new("Segoe UI Semibold", 13.5f, FontStyle.Regular);
    private static readonly Font FntHeader = new("Segoe UI Semibold", 9.5f, FontStyle.Regular);
    private static readonly Font FntBody   = new("Segoe UI Semibold", 9.5f, FontStyle.Regular);
    private static readonly Font FntSub    = new("Segoe UI", 9.25f, FontStyle.Regular);
    private static readonly Font FntBtn    = new("Segoe UI Semibold", 9.25f, FontStyle.Regular);

    private string ThemeFilePath => Path.Combine(_auditLog.LogDirectory, "ui_theme.txt");

    public MainForm()
    {
        _theme = LoadSavedTheme();

        Text = "ARM Security Agent";
        Width = 1040;
        Height = 640;
        MinimumSize = new Size(880, 520);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        BackColor = _theme.BgWindow;
        ForeColor = _theme.FgPrimary;
        Font = FntBody;
        DoubleBuffered = true;

        _topPanel = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = _theme.BgBar, Padding = new Padding(22, 0, 0, 1) };
        _topPanel.Paint += (_, e) => { using var pen = new Pen(_theme.BorderSub); e.Graphics.DrawLine(pen, 0, _topPanel.Height - 1, _topPanel.Width, _topPanel.Height - 1); };
        Paint += (_, e) => { using var pen = new Pen(_theme.BorderSub); e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); };

        _lblMachine = new Label
        {
            Text = $"{Environment.MachineName}   ·   Подключённые USB",
            ForeColor = _theme.FgSecondary,
            Dock = DockStyle.Left,
            Width = 360,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = FntBody
        };
        _lblServerStatus = new Label
        {
            Text = "Офлайн",
            ForeColor = _theme.FgMuted,
            Dock = DockStyle.Right,
            Width = 120,
            TextAlign = ContentAlignment.MiddleRight,
            Font = FntBody
        };
        _lblScanStatus = new Label
        {
            Text = "Поиск устройств...",
            ForeColor = _theme.WarnFg,
            Dock = DockStyle.Right,
            Width = 190,
            TextAlign = ContentAlignment.MiddleRight,
            Font = FntBody
        };
        _btnWinMin = new Button { Text = "", Width = 44, Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, TabStop = false };
        _btnWinMin.FlatAppearance.BorderSize = 0;
        _btnWinMin.Paint += (_, e) =>
        {
            using var p = new Pen(_btnWinMin.ForeColor, 1.3f);
            int cx = _btnWinMin.Width / 2, cy = _btnWinMin.Height / 2;
            e.Graphics.DrawLine(p, cx - 5, cy, cx + 5, cy);
        };
        _btnWinMin.Click += (_, _) => WindowState = FormWindowState.Minimized;

        _btnWinMax = new Button { Text = "", Width = 44, Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, TabStop = false };
        _btnWinMax.FlatAppearance.BorderSize = 0;
        _btnWinMax.Paint += (_, e) =>
        {
            using var p = new Pen(_btnWinMax.ForeColor, 1.2f);
            int cx = _btnWinMax.Width / 2, cy = _btnWinMax.Height / 2;
            if (WindowState == FormWindowState.Maximized)
            {
                e.Graphics.DrawRectangle(p, cx - 3, cy - 5, 8, 8);
                using var bg = new SolidBrush(_btnWinMax.BackColor);
                e.Graphics.FillRectangle(bg, cx - 5, cy - 3, 8, 8);
                e.Graphics.DrawRectangle(p, cx - 5, cy - 3, 8, 8);
            }
            else
            {
                e.Graphics.DrawRectangle(p, cx - 5, cy - 5, 10, 10);
            }
        };
        _btnWinMax.Click += (_, _) =>
        {
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            _btnWinMax.Invalidate();
        };

        _btnWinClose = new Button { Text = "", Width = 46, Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, TabStop = false };
        _btnWinClose.FlatAppearance.BorderSize = 0;
        _btnWinClose.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var p = new Pen(_btnWinClose.ForeColor, 1.3f);
            int cx = _btnWinClose.Width / 2, cy = _btnWinClose.Height / 2;
            e.Graphics.DrawLine(p, cx - 5, cy - 5, cx + 5, cy + 5);
            e.Graphics.DrawLine(p, cx + 5, cy - 5, cx - 5, cy + 5);
        };
        _btnWinClose.Click += (_, _) => Close();

        void DragWindow(object? s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks == 2) { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; return; }
            ReleaseCapture();
            SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
        }
        _topPanel.MouseDown += DragWindow;
        _lblMachine.MouseDown += DragWindow;
        _lblScanStatus.MouseDown += DragWindow;
        _lblServerStatus.MouseDown += DragWindow;

        _lblMachine.Text = $"ARM Security Agent   ·   {Environment.MachineName}";
        _lblMachine.Width = 420;

        _topPanel.Controls.Add(_lblMachine);
        _topPanel.Controls.Add(_lblScanStatus);
        _topPanel.Controls.Add(_lblServerStatus);
        _topPanel.Controls.Add(_btnWinMin);
        _topPanel.Controls.Add(_btnWinMax);
        _topPanel.Controls.Add(_btnWinClose);

        _heroPanel = new Panel { Dock = DockStyle.Top, Height = 118, BackColor = _theme.BgSurface, Padding = new Padding(26, 18, 22, 18) };
        _heroPanel.Paint += (_, e) =>
        {
            using var barBrush = new SolidBrush(GetAccentColor(_heroAccentKind));
            e.Graphics.FillRectangle(barBrush, 0, 0, 4, _heroPanel.Height);
            using var pen = new Pen(_theme.BorderSub);
            e.Graphics.DrawLine(pen, 0, _heroPanel.Height - 1, _heroPanel.Width, _heroPanel.Height - 1);
        };

        var heroTextPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        _lblHeroTitle = new Label
        {
            Text = "Сканирование портов...",
            Font = FntHero,
            ForeColor = _theme.FgPrimary,
            Dock = DockStyle.Top,
            Height = 34,
            AutoEllipsis = true
        };
        _lblHeroDetails = new Label
        {
            Text = "Агент проверяет подключённую USB-периферию и журнал событий.",
            Font = FntSub,
            ForeColor = _theme.FgSecondary,
            Dock = DockStyle.Fill
        };
        heroTextPanel.Controls.Add(_lblHeroDetails);
        heroTextPanel.Controls.Add(_lblHeroTitle);

        var heroBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 280,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 22, 0, 0),
            BackColor = Color.Transparent
        };
        _btnBlock = MakeBtn("Заблокировать", _theme.BlockBg, _theme.BlockFg, _theme.BlockBorder);
        _btnBlock.Visible = false;
        _btnBlock.Click += (_, _) => BlockSelectedDevice();
        _btnAllow = MakeBtn("Безопасно", _theme.AllowBg, _theme.AllowFg, _theme.AllowBorder);
        _btnAllow.Visible = false;
        _btnAllow.Click += (_, _) => AllowSelectedDevice();
        heroBtns.Controls.AddRange([_btnBlock, _btnAllow]);

        _heroPanel.Controls.Add(heroTextPanel);
        _heroPanel.Controls.Add(heroBtns);

        _scanBar = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = _theme.BgWindow };
        _scanBar.Paint += (_, e) =>
        {
            if (_initialScanDone) return;
            int w = Math.Max(90, _scanBar.Width / 5);
            int maxX = _scanBar.Width + w;
            int x = (_scanStep * 18) % maxX - w;
            using var brush = new SolidBrush(_theme.WarnFg);
            e.Graphics.FillRectangle(brush, x, 0, w, _scanBar.Height);
        };

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = _theme.BgWindow,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = _theme.GridLine,
            EnableHeadersVisualStyles = false,
            MultiSelect = false,
            Font = FntBody,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None
        };
        _grid.ColumnHeadersDefaultCellStyle.Font = FntHeader;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(18, 0, 0, 0);
        _grid.ColumnHeadersHeight = 40;
        _grid.RowTemplate.Height = 40;
        _grid.DefaultCellStyle.Padding = new Padding(18, 0, 0, 0);
        _grid.Paint += (_, e) => { using var pen = new Pen(_theme.BorderSub); e.Graphics.DrawLine(pen, 0, _grid.ColumnHeadersHeight - 1, _grid.Width, _grid.ColumnHeadersHeight - 1); };

        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Время", FillWeight = 15, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Статус", FillWeight = 23, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Устройство", FillWeight = 44, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Порт", FillWeight = 18, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.SelectionChanged += (_, _) => OnGridSelectionChanged();
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(_grid, true, null);

        _botPanel = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = _theme.BgBar, Padding = new Padding(20, 14, 20, 14) };
        _botPanel.Paint += (_, e) => { using var pen = new Pen(_theme.BorderSub); e.Graphics.DrawLine(pen, 0, 0, _botPanel.Width, 0); };

        _flowLeft = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = _theme.BgBar };
        _btnBaseline = MakeBtn("Зафиксировать эталон", _theme.PrimaryBtnBg, _theme.FgPrimary, _theme.PrimaryBtnBorder);
        _btnBaseline.Width = 178;
        _btnBaseline.Click += (_, _) => SaveBaseline();

        _chkIncidentsOnly = new DarkToggle
        {
            Text = "Только неизвестные",
            ForeColor = _theme.FgSecondary,
            Font = FntBody,
            Margin = new Padding(12, 0, 0, 0)
        };
        _chkIncidentsOnly.CheckedChanged += (_, _) => RedrawGrid();
        _flowLeft.Controls.AddRange([_btnBaseline, _chkIncidentsOnly]);

        _flowRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = _theme.BgBar };
        _btnTheme = MakeBtn("", _theme.BgSurface, _theme.FgSecondary, _theme.BorderSub);
        _btnTheme.Width = 36;
        _btnTheme.IconKind = _theme.IsDark ? "sun" : "moon";
        _btnTheme.Click += (_, _) => ToggleTheme();

        _btnInstall = MakeBtn("В службу", _theme.BgSurface, _theme.FgSecondary, _theme.BorderSub);
        _btnInstall.Width = 100;
        _btnInstall.Click += (_, _) => InstallSvc();

        _btnUninstall = MakeBtn("Убрать", _theme.BgSurface, _theme.FgSecondary, _theme.BorderSub);
        _btnUninstall.Width = 82;
        _btnUninstall.Click += (_, _) => UninstallSvc();

        _btnLogs = MakeBtn("Логи", _theme.BgSurface, _theme.FgSecondary, _theme.BorderSub);
        _btnLogs.Width = 70;
        _btnLogs.Click += (_, _) => Process.Start("explorer.exe", _auditLog.LogDirectory);

        _btnClr = MakeBtn("Очистить", _theme.BgSurface, _theme.FgSecondary, _theme.BorderSub);
        _btnClr.Width = 94;
        _btnClr.Margin = new Padding(0);
        _btnClr.Click += (_, _) =>
        {
            _activeDevices.Clear();
            _lastLogCheckUtc = DateTimeOffset.UtcNow;
            _grid.Rows.Clear();
            _selectedRow = null;
            SetHeroState("neutral", "Список сброшен", "История сохранена в папке логов.");
        };
        _flowRight.Controls.AddRange([_btnTheme, _btnInstall, _btnUninstall, _btnLogs, _btnClr]);

        _botPanel.Controls.Add(_flowLeft);
        _botPanel.Controls.Add(_flowRight);

        Controls.Add(_grid);
        Controls.Add(_scanBar);
        Controls.Add(_heroPanel);
        Controls.Add(_topPanel);
        Controls.Add(_botPanel);

        ApplyTheme();

        var menu = new ContextMenuStrip();
        menu.Items.Add("Открыть", null, (_, _) => PopUpWindow());
        menu.Items.Add("Выход", null, (_, _) => { _allowClose = true; Close(); });
        _trayIcon = new NotifyIcon { Icon = SystemIcons.Shield, Text = "ARM Security Agent", ContextMenuStrip = menu, Visible = true };

        _scanTimer = new System.Windows.Forms.Timer { Interval = 45 };
        _scanTimer.Tick += (_, _) =>
        {
            _scanStep++;
            int dots = (_scanStep / 8) % 4;
            _lblScanStatus.Text = "Поиск устройств" + new string('.', dots);
            _scanBar.Invalidate();
        };
        _scanTimer.Start();

        _logWatchTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _logWatchTimer.Tick += (_, _) => CheckAuditLogInBackground();
        _logWatchTimer.Start();

        UiEventBus.OnNewDeviceRow += r =>
        {
            if (InvokeRequired) { BeginInvoke(() => { FinishInitialScan(); OnLegacyRow(r); }); return; }
            FinishInitialScan();
            OnLegacyRow(r);
        };
        UiEventBus.OnBackendStatusChanged += (_, ok) =>
        {
            void Upd()
            {
                _backendOnline = ok;
                _lblServerStatus.Text = ok ? "Сервер онлайн" : "Офлайн";
                _lblServerStatus.ForeColor = ok ? _theme.OkFg : _theme.FgMuted;
            }
            if (InvokeRequired) BeginInvoke(Upd); else Upd();
        };

        _ipc.DeviceEventReceived += rec =>
        {
            if (InvokeRequired) { BeginInvoke(() => { FinishInitialScan(); OnTypedEvent(rec); }); return; }
            FinishInitialScan();
            OnTypedEvent(rec);
        };
        _ipc.CommandResultReceived += res =>
        {
            void ShowRes()
            {
                SetHeroState(res.Ok ? "ok" : "risk", res.Ok ? "Готово" : "Ошибка команды", res.Message);
            }
            if (InvokeRequired) BeginInvoke(ShowRes); else ShowRes();
        };
        _ = Task.Run(() => _ipc.TryConnectAsync(400));

        RefreshBtns();
    }

    private ThemePalette LoadSavedTheme()
    {
        try
        {
            if (File.Exists(ThemeFilePath))
            {
                string val = File.ReadAllText(ThemeFilePath).Trim();
                if (val.Equals("light", StringComparison.OrdinalIgnoreCase))
                    return ThemePalette.Light;
            }
        }
        catch { }
        return ThemePalette.Dark;
    }

    private void ToggleTheme()
    {
        long now = Environment.TickCount64;
        if (now - _lastThemeToggleTick < 180) return;
        _lastThemeToggleTick = now;

        _theme = _theme.IsDark ? ThemePalette.Light : ThemePalette.Dark;
        try { File.WriteAllText(ThemeFilePath, _theme.IsDark ? "dark" : "light"); } catch { }
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        if (IsHandleCreated) SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        SuspendLayout();
        var t = _theme;
        BackColor = t.BgWindow;
        ForeColor = t.FgPrimary;

        _topPanel.BackColor = t.BgBar;
        _lblMachine.ForeColor = t.FgSecondary;
        foreach (var wb in new[] { _btnWinMin, _btnWinMax, _btnWinClose })
        {
            wb.BackColor = t.BgBar;
            wb.ForeColor = t.FgSecondary;
            wb.FlatAppearance.MouseOverBackColor = wb == _btnWinClose ? Color.FromArgb(196, 43, 28) : t.BgSelect;
        }
        _lblServerStatus.ForeColor = _backendOnline ? t.OkFg : t.FgMuted;
        _lblScanStatus.ForeColor = _initialScanDone ? t.OkFg : t.WarnFg;

        _heroPanel.BackColor = t.BgSurface;
        _lblHeroTitle.ForeColor = GetHeroTitleColor(_heroAccentKind);
        _lblHeroDetails.ForeColor = t.FgSecondary;
        _scanBar.BackColor = t.BgWindow;

        _grid.BackgroundColor = t.BgWindow;
        _grid.GridColor = t.GridLine;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = t.BgBar;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = t.FgSecondary;
        _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = t.BgBar;
        _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = t.FgSecondary;
        _grid.DefaultCellStyle.BackColor = t.BgWindow;
        _grid.DefaultCellStyle.ForeColor = t.FgPrimary;
        _grid.DefaultCellStyle.SelectionBackColor = t.BgSelect;
        _grid.DefaultCellStyle.SelectionForeColor = t.FgPrimary;

        _botPanel.BackColor = t.BgBar;
        _flowLeft.BackColor = t.BgBar;
        _flowRight.BackColor = t.BgBar;

        _chkIncidentsOnly.ForeColor = t.FgSecondary;
        _chkIncidentsOnly.OffBg = t.ToggleOffBg;
        _chkIncidentsOnly.OffBorder = t.ToggleOffBorder;
        _chkIncidentsOnly.OnBg = t.ToggleOnBg;
        _chkIncidentsOnly.OnBorder = t.ToggleOnBorder;
        _chkIncidentsOnly.CheckColor = t.ToggleCheck;
        _chkIncidentsOnly.Invalidate();

        StyleBtn(_btnBaseline, t.PrimaryBtnBg, t.FgPrimary, t.PrimaryBtnBorder);
        StyleBtn(_btnAllow, t.AllowBg, t.AllowFg, t.AllowBorder);
        StyleBtn(_btnBlock, t.BlockBg, t.BlockFg, t.BlockBorder);

        _btnTheme.Text = "";
        _btnTheme.IconKind = t.IsDark ? "sun" : "moon";
        StyleBtn(_btnTheme, t.BgSurface, t.FgSecondary, t.BorderSub);
        StyleBtn(_btnInstall, t.BgSurface, t.FgSecondary, t.BorderSub);
        StyleBtn(_btnUninstall, t.BgSurface, t.FgSecondary, t.BorderSub);
        StyleBtn(_btnLogs, t.BgSurface, t.FgSecondary, t.BorderSub);
        StyleBtn(_btnClr, t.BgSurface, t.FgSecondary, t.BorderSub);

        ApplyNativeWindowTheme();
        RecolorGridRows();
        ResumeLayout(true);
        if (IsHandleCreated)
        {
            SendMessage(Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero,
                RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN | RDW_UPDATENOW | RDW_FRAME);
        }
    }

    private void RecolorGridRows()
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not RowViewModel vm) continue;
            row.DefaultCellStyle.BackColor = _theme.BgWindow;
            row.DefaultCellStyle.ForeColor = _theme.FgPrimary;
            row.DefaultCellStyle.SelectionBackColor = _theme.BgSelect;
            row.DefaultCellStyle.SelectionForeColor = _theme.FgPrimary;

            Color c = vm.Risk == RiskLevel.High ? _theme.RiskFg
                : vm.Risk == RiskLevel.Unknown ? _theme.WarnFg
                : vm.IsInBaseline ? _theme.OkFg
                : _theme.FgSecondary;

            row.Cells[1].Style.ForeColor = c;
            row.Cells[1].Style.SelectionForeColor = c;
            row.Cells[2].Style.ForeColor = vm.Risk > RiskLevel.Safe ? c : _theme.FgPrimary;
            row.Cells[2].Style.SelectionForeColor = vm.Risk > RiskLevel.Safe ? c : _theme.FgPrimary;
        }
    }

    private void StyleBtn(RoundedButton b, Color bg, Color fg, Color border)
    {
        b.BaseBackColor = bg;
        b.BackColor = bg;
        b.ForeColor = fg;
        b.BorderColor = border;
        b.DisabledBackColor = _theme.DisabledBtnBg;
        b.DisabledForeColor = _theme.DisabledBtnFg;
        b.DisabledBorderColor = _theme.DisabledBtnBorder;
        b.IsDarkHover = _theme.IsDark;
        b.Invalidate();
    }

    private void ApplyNativeWindowTheme()
    {
        if (!IsHandleCreated) return;
        try
        {


            string themeName = _theme.IsDark ? "DarkMode_Explorer" : "Explorer";
            SetWindowTheme(_grid.Handle, themeName, null);
            foreach (Control c in _grid.Controls)
            {
                if (c is ScrollBar) SetWindowTheme(c.Handle, themeName, null);
            }


        }
        catch { }
    }

    private Color GetAccentColor(string kind) => kind switch
    {
        "risk" => _theme.RiskFg,
        "warn" => _theme.WarnFg,
        "ok" => _theme.OkFg,
        _ => _theme.NeutralBar
    };

    private Color GetHeroTitleColor(string kind) => kind switch
    {
        "risk" => _theme.RiskFg,
        "warn" => _theme.WarnFg,
        "ok" => _theme.OkFg,
        _ => _theme.FgPrimary
    };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyNativeWindowTheme();
    }

    private void CheckAuditLogInBackground()
    {
        var since = _lastLogCheckUtc;
        _lastLogCheckUtc = DateTimeOffset.UtcNow;

        Task.Run(() =>
        {
            var suspicious = _auditLog.ReadRecentSuspicious(since);
            if (suspicious.Length == 0) return;

            var latest = suspicious[^1];
            BeginInvoke(() =>
            {
                if (IsDisposed) return;
                var desc = new DeviceDescriptor
                {
                    InstanceId = latest.InstanceId,
                    Vid = latest.Vid,
                    Pid = latest.Pid,
                    SerialNumber = latest.SerialNumber,
                    HasHardwareSerial = latest.HasHardwareSerial,
                    LocationPath = latest.Port,
                    FriendlyName = latest.DisplayName,
                    UsbClasses = latest.UsbClasses,
                    IsComposite = latest.IsComposite,
                    IdentityKey = latest.IdentityKey,
                    SeenAtUtc = DateTimeOffset.UtcNow
                };

                var vm = new RowViewModel(
                    RowKey: string.IsNullOrWhiteSpace(desc.InstanceId) ? desc.IdentityKey : desc.InstanceId,
                    Time: latest.LocalTime.Length >= 8 ? latest.LocalTime[..8] : latest.LocalTime,
                    StatusText: latest.Risk == RiskLevel.High ? "Высокий риск" : "Неизвестное",
                    DisplayName: ShortTitle(desc.DisplayName),
                    Port: string.IsNullOrWhiteSpace(desc.LocationPath) ? "USB" : desc.LocationPath,
                    Details: $"{latest.Reason}  ·  VID:{desc.Vid} PID:{desc.Pid}",
                    User: latest.UserName,
                    Risk: latest.Risk,
                    IsInBaseline: false,
                    Descriptor: desc
                );

                ShowHeroForRow(vm);
                PopUpWindow();
            });
        });
    }

    private static string ShortTitle(string raw)
    {
        string s = raw
            .Replace("Устройство ввода (клавиатура/мышь)", "HID (клав/мышь)")
            .Replace("Аудиоустройство (гарнитура/звуковая карта)", "Аудио / Гарнитура")
            .Replace("Флешка / Внешний диск", "Флешка / Диск")
            .Replace("Спецустройство (Vendor-Specific)", "Спецустройство");
        return s.Length > 42 ? s[..39] + "..." : s;
    }

    private void SetHeroState(string accentKind, string title, string details, bool showActions = false)
    {
        _heroAccentKind = accentKind;
        _lblHeroTitle.ForeColor = GetHeroTitleColor(accentKind);
        _lblHeroTitle.Text = title;
        _lblHeroDetails.Text = details;
        _btnAllow.Visible = showActions;
        _btnBlock.Visible = showActions;
        _heroPanel.Invalidate();
    }

    private void FinishInitialScan()
    {
        if (_initialScanDone) return;
        _initialScanDone = true;
        _scanTimer.Stop();
        _scanBar.Visible = false;
        _lblScanStatus.Text = "Мониторинг активен";
        _lblScanStatus.ForeColor = _theme.OkFg;
        if (_selectedRow == null)
            SetHeroState("neutral", "Всё спокойно", "В таблице показаны только подключённые сейчас устройства.");
    }

    private RoundedButton MakeBtn(string text, Color bg, Color fg, Color border)
    {
        var b = new RoundedButton
        {
            Text = text,
            Width = 116,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BaseBackColor = bg,
            BackColor = bg,
            ForeColor = fg,
            BorderColor = border,
            Radius = 8,
            Margin = new Padding(0, 0, 8, 0),
            Cursor = Cursors.Hand,
            Font = FntBtn
        };
        b.FlatAppearance.BorderSize = 0;
        b.MouseEnter += (_, _) =>
        {
            if (!b.Enabled) return;
            var c = b.BaseBackColor;
            int delta = b.IsDarkHover ? 12 : -12;
            b.BackColor = Color.FromArgb(
                Math.Clamp(c.R + delta, 0, 255),
                Math.Clamp(c.G + delta, 0, 255),
                Math.Clamp(c.B + delta, 0, 255));
            b.Invalidate();
        };
        b.MouseLeave += (_, _) => { b.BackColor = b.BaseBackColor; b.Invalidate(); };
        return b;
    }

    private static DeviceDescriptor BuildDescriptorFromLegacy(UiDeviceRow r)
    {
        var m = Regex.Match(r.Details, @"VID:([0-9A-Fa-f]{4}).*?PID:([0-9A-Fa-f]{4})", RegexOptions.IgnoreCase);
        string vid = m.Success ? m.Groups[1].Value.ToUpperInvariant() : "0000";
        string pid = m.Success ? m.Groups[2].Value.ToUpperInvariant() : "0000";

        var classes = new List<string>();
        string t = r.DeviceTitle.ToLowerInvariant();
        if (t.Contains("клавиатур") || t.Contains("мышь") || t.Contains("hid")) classes.Add("HID");
        if (t.Contains("флешк") || t.Contains("диск") || t.Contains("storage")) classes.Add("MassStorage");
        if (t.Contains("сет") || t.Contains("rndis") || t.Contains("ethernet")) classes.Add("Network");
        if (t.Contains("аудио") || t.Contains("audio") || t.Contains("гарнитур")) classes.Add("Audio");
        string classSig = classes.Count > 0 ? string.Join("+", classes) : "OTHER";

        bool hasSerial = !r.Details.Contains("без серийника", StringComparison.OrdinalIgnoreCase);
        string serial = string.Empty;
        var sm = Regex.Match(r.Details, @"Серийник:\s*([^\s,)]+)", RegexOptions.IgnoreCase);
        if (sm.Success) serial = sm.Groups[1].Value;

        string idKey = DeviceDescriptor.BuildIdentityKey(vid, pid, serial, hasSerial && !string.IsNullOrWhiteSpace(serial), r.Port, classSig);

        return new DeviceDescriptor
        {
            InstanceId = string.Empty,
            Vid = vid,
            Pid = pid,
            SerialNumber = serial,
            HasHardwareSerial = hasSerial && !string.IsNullOrWhiteSpace(serial),
            LocationPath = r.Port,
            FriendlyName = ShortTitle(r.DeviceTitle),
            UsbClasses = classes.ToArray(),
            ClassSignature = classSig,
            IdentityKey = idKey,
            IsComposite = r.Details.Contains("составное", StringComparison.OrdinalIgnoreCase),
            SeenAtUtc = DateTimeOffset.UtcNow
        };
    }

    private void OnLegacyRow(UiDeviceRow r)
    {
        var desc = BuildDescriptorFromLegacy(r);
        string rowKey = desc.IdentityKey;
        bool isRemoval = r.StatusBadge.Contains("ОТКЛЮЧЕНО", StringComparison.OrdinalIgnoreCase);

        if (isRemoval)
        {
            _activeDevices.Remove(rowKey);
            if (_selectedRow?.RowKey == rowKey) _selectedRow = null;
            RedrawGrid();
            return;
        }

        var decision = _policy.Evaluate(desc, PnpAction.Arrival);
        string statusText = decision.IsInBaseline ? "Эталон"
            : decision.Risk == RiskLevel.High ? "Высокий риск"
            : decision.Risk == RiskLevel.Unknown ? "Неизвестное"
            : "Подключено";

        var vm = new RowViewModel(
            RowKey: rowKey,
            Time: r.Time,
            StatusText: statusText,
            DisplayName: desc.DisplayName,
            Port: r.Port,
            Details: $"{decision.Reason}  ·  {r.Details}",
            User: r.User,
            Risk: decision.Risk,
            IsInBaseline: decision.IsInBaseline,
            Descriptor: desc
        );

        _activeDevices[rowKey] = vm;
        RedrawGrid();

        if (vm.Risk > RiskLevel.Safe && !r.StatusBadge.Contains("БЫЛО", StringComparison.OrdinalIgnoreCase))
        {
            ShowHeroForRow(vm);
            PopUpWindow();
        }
    }

    private void OnTypedEvent(DeviceEventRecord rec)
    {
        string rowKey = string.IsNullOrWhiteSpace(rec.Device.InstanceId) ? rec.Device.IdentityKey : rec.Device.InstanceId;

        if (rec.Trigger == PnpAction.Removal)
        {
            _activeDevices.Remove(rowKey);
            if (_selectedRow?.RowKey == rowKey) _selectedRow = null;
            RedrawGrid();
            return;
        }

        string statusText = rec.Decision.IsInBaseline ? "Эталон"
            : rec.Decision.Risk == RiskLevel.High ? "Высокий риск"
            : rec.Decision.Risk == RiskLevel.Unknown ? "Неизвестное"
            : "Подключено";

        var vm = new RowViewModel(
            RowKey: rowKey,
            Time: rec.TimestampUtc.ToLocalTime().ToString("HH:mm:ss"),
            StatusText: statusText,
            DisplayName: ShortTitle(rec.Device.DisplayName),
            Port: string.IsNullOrWhiteSpace(rec.Device.LocationPath) ? "USB" : rec.Device.LocationPath,
            Details: $"{rec.Decision.Reason}  ·  VID:{rec.Device.Vid} PID:{rec.Device.Pid}",
            User: Environment.UserName,
            Risk: rec.Decision.Risk,
            IsInBaseline: rec.Decision.IsInBaseline,
            Descriptor: rec.Device
        );

        _activeDevices[rowKey] = vm;
        RedrawGrid();

        if (vm.Risk > RiskLevel.Safe && rec.Trigger == PnpAction.Arrival)
        {
            ShowHeroForRow(vm);
            PopUpWindow();
        }
    }

    private void AddRowToGrid(RowViewModel vm)
    {
        _grid.Rows.Add(vm.Time, vm.StatusText, vm.DisplayName, vm.Port);
        var row = _grid.Rows[^1];
        row.Tag = vm;
        row.DefaultCellStyle.BackColor = _theme.BgWindow;
        row.DefaultCellStyle.ForeColor = _theme.FgPrimary;
        row.DefaultCellStyle.SelectionBackColor = _theme.BgSelect;
        row.DefaultCellStyle.SelectionForeColor = _theme.FgPrimary;

        Color c = vm.Risk == RiskLevel.High ? _theme.RiskFg
            : vm.Risk == RiskLevel.Unknown ? _theme.WarnFg
            : vm.IsInBaseline ? _theme.OkFg
            : _theme.FgSecondary;

        row.Cells[1].Style.ForeColor = c;
        row.Cells[1].Style.SelectionForeColor = c;
        if (vm.Risk > RiskLevel.Safe)
        {
            row.Cells[2].Style.ForeColor = c;
            row.Cells[2].Style.SelectionForeColor = c;
        }
    }

    private void OnGridSelectionChanged()
    {
        if (_grid.SelectedRows.Count == 0) return;
        if (_grid.SelectedRows[0].Tag is not RowViewModel vm) return;
        ShowHeroForRow(vm);
    }

    private void ShowHeroForRow(RowViewModel vm)
    {
        _selectedRow = vm;
        string kind = vm.Risk == RiskLevel.High ? "risk"
            : vm.Risk == RiskLevel.Unknown ? "warn"
            : vm.IsInBaseline ? "ok"
            : "neutral";

        SetHeroState(
            kind,
            $"{vm.StatusText}  ·  {vm.DisplayName}",
            $"{vm.Details}\nПорт: {vm.Port}   ·   {vm.Time}   ·   {vm.User}",
            showActions: vm.Risk > RiskLevel.Safe
        );
    }

    private void AllowSelectedDevice()
    {
        if (_selectedRow == null) return;
        var vm = _selectedRow;

        _policy.AddToBaseline(vm.Descriptor, "Добавлено из GUI");
        _auditLog.WriteDeviceEvent(vm.Descriptor, new PolicyDecision(RiskLevel.Safe, PolicyAction.Allow, "GUI_ALLOW", "Добавлено в эталон из интерфейса", true), "ALLOWED");

        string[] ids = !string.IsNullOrWhiteSpace(vm.Descriptor.InstanceId)
            ? [vm.Descriptor.InstanceId]
            : PnpController.FindInstanceIdsByVidPid(vm.Descriptor.Vid, vm.Descriptor.Pid);

        foreach (var id in ids)
        {
            if (_ipc.IsConnected)
                _ = Task.Run(() => _ipc.SendAsync(new IpcEnvelope { Type = IpcMessageType.AllowDevice, InstanceId = id, Note = "GUI" }));
            else
                PnpController.EnableByInstanceId(id);
        }

        ReevaluateActive();
        RedrawGrid();
        SetHeroState("ok", $"Добавлено в эталон  ·  {vm.DisplayName}", "Устройство разрешено и включено.");
    }

    private void BlockSelectedDevice()
    {
        if (_selectedRow == null) return;
        var vm = _selectedRow;

        string[] ids = !string.IsNullOrWhiteSpace(vm.Descriptor.InstanceId)
            ? [vm.Descriptor.InstanceId]
            : PnpController.FindInstanceIdsByVidPid(vm.Descriptor.Vid, vm.Descriptor.Pid);

        if (ids.Length == 0)
        {
            SetHeroState("warn", "Устройство не найдено", $"Не удалось найти живой InstanceId для VID:{vm.Descriptor.Vid} PID:{vm.Descriptor.Pid}.");
            return;
        }

        if (_ipc.IsConnected)
        {
            foreach (var id in ids)
                _ = Task.Run(() => _ipc.SendAsync(new IpcEnvelope { Type = IpcMessageType.BlockDevice, InstanceId = id }));
            SetHeroState("risk", $"Команда отправлена  ·  {vm.DisplayName}", $"Отключение через службу ({ids.Length} узел/узла).");
            return;
        }

        int disabled = 0;
        string lastErr = string.Empty;
        foreach (var id in ids)
        {
            var (ok, _, err) = PnpController.DisableByInstanceId(id);
            if (ok) disabled++;
            else lastErr = err;
        }

        _auditLog.WriteDeviceEvent(
            vm.Descriptor,
            new PolicyDecision(RiskLevel.High, PolicyAction.Block, "GUI_BLOCK", "Заблокировано вручную", false),
            "BLOCKED",
            disabled > 0,
            lastErr);

        if (disabled > 0)
            SetHeroState("risk", $"Заблокировано  ·  {vm.DisplayName}", $"Мгновенно отключено через cfgmgr32 ({disabled}/{ids.Length}).");
        else
            SetHeroState("risk", "Не удалось заблокировать", string.IsNullOrWhiteSpace(lastErr) ? "Нужны права Администратора." : lastErr);
    }

    private void ReevaluateActive()
    {
        foreach (var key in _activeDevices.Keys.ToList())
        {
            var old = _activeDevices[key];
            var dec = _policy.Evaluate(old.Descriptor, PnpAction.InitialInventory);
            string status = dec.IsInBaseline ? "Эталон"
                : dec.Risk == RiskLevel.High ? "Высокий риск"
                : dec.Risk == RiskLevel.Unknown ? "Неизвестное"
                : "Подключено";
            _activeDevices[key] = old with { Risk = dec.Risk, IsInBaseline = dec.IsInBaseline, StatusText = status };
        }
    }

    private void RedrawGrid()
    {
        _grid.Rows.Clear();
        foreach (var vm in _activeDevices.Values)
        {
            if (!_chkIncidentsOnly.Checked || vm.Risk > RiskLevel.Safe) AddRowToGrid(vm);
        }
    }

    private void SaveBaseline()
    {
        _policy.ReplaceBaseline(_activeDevices.Values.Select(h => h.Descriptor));
        _auditLog.WriteSystemEvent("BASELINE_UPDATED", $"Эталон обновлён из GUI ({_policy.BaselineCount} устройств)");
        if (_ipc.IsConnected)
            _ = Task.Run(() => _ipc.SendAsync(new IpcEnvelope { Type = IpcMessageType.CaptureBaseline }));

        ReevaluateActive();
        RedrawGrid();
        SetHeroState("ok", $"Эталон обновлён ({_policy.BaselineCount})", "Текущие подключённые устройства сохранены.");
    }

    private void PopUpWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        TopMost = true;
        Activate();
        TopMost = false;
    }

    private void InstallSvc()
    {
        string p = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ArmDeviceAgent.exe");
        Sc($"create {Svc} binPath= \"\\\"{p}\\\" --service\" start= auto");
        Sc($"start {Svc}");
        RefreshBtns();
        var sc = ServiceController.GetServices().FirstOrDefault(s => s.ServiceName.Equals(Svc, StringComparison.OrdinalIgnoreCase));
        if (sc != null)
            SetHeroState("ok", "Служба установлена", $"Статус: {sc.Status}   ·   Автозапуск включён.");
        else
            SetHeroState("risk", "Не удалось установить службу", "Запустите приложение от имени Администратора.");
    }

    private void UninstallSvc()
    {
        Sc($"stop {Svc}");
        Sc($"delete {Svc}");
        RefreshBtns();
        bool exists = ServiceController.GetServices().Any(s => s.ServiceName.Equals(Svc, StringComparison.OrdinalIgnoreCase));
        if (!exists)
            SetHeroState("neutral", "Служба удалена", "Агент работает только пока открыто окно.");
        else
            SetHeroState("risk", "Не удалось удалить службу", "Проверьте права Администратора.");
    }

    private void RefreshBtns()
    {
        bool on = ServiceController.GetServices().Any(s => s.ServiceName.Equals(Svc, StringComparison.OrdinalIgnoreCase));
        _btnInstall.Enabled = !on;
        _btnUninstall.Enabled = on;
        _btnInstall.Invalidate();
        _btnUninstall.Invalidate();
    }

    private static void Sc(string a)
    {
        using var p = Process.Start(new ProcessStartInfo("sc.exe", a) { CreateNoWindow = true, UseShellExecute = false });
        p?.WaitForExit(5000);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _logWatchTimer.Dispose();
        _scanTimer.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _ = _ipc.DisposeAsync();
        base.OnFormClosing(e);
    }
}







