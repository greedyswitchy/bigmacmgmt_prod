using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.RegularExpressions;

namespace ArmDeviceAgent;

public sealed class RoundedButton : Button
{
    public int Radius { get; set; } = 8;
    public Color BorderColor { get; set; } = Color.Transparent;
    public Color DisabledBackColor { get; set; } = Color.FromArgb(20, 20, 24);
    public Color DisabledForeColor { get; set; } = Color.FromArgb(85, 85, 92);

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
            using var pen = new Pen(Enabled ? BorderColor : Color.FromArgb(36, 36, 40), 1f);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Text, Font, rect, fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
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

        using var bg = new SolidBrush(_checked ? Color.FromArgb(62, 102, 79) : Color.FromArgb(24, 24, 28));
        g.FillPath(bg, path);
        using var pen = new Pen(_checked ? Color.FromArgb(108, 164, 130) : Color.FromArgb(63, 63, 70), 1.2f);
        g.DrawPath(pen, path);

        if (_checked)
        {
            using var checkPen = new Pen(Color.FromArgb(238, 238, 242), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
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

    private readonly Label _lblHeroTitle, _lblHeroDetails, _lblServerStatus, _lblScanStatus;
    private readonly Panel _heroPanel;
    private readonly DataGridView _grid;
    private readonly RoundedButton _btnInstall, _btnUninstall, _btnBaseline, _btnAllow, _btnBlock;
    private readonly DarkToggle _chkIncidentsOnly;
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _scanTimer;
    private readonly System.Windows.Forms.Timer _logWatchTimer;

    private readonly PolicyEngine _policy = new();
    private readonly AuditLogService _auditLog = AuditLogService.Shared;
    private readonly AgentIpcClient _ipc = new();

    // В таблице храним ТОЛЬКО подключённые сейчас устройства
    private readonly Dictionary<string, RowViewModel> _activeDevices = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset _lastLogCheckUtc = DateTimeOffset.UtcNow;
    private RowViewModel? _selectedRow;
    private Color _heroAccent = NeutralBar;
    private bool _allowClose, _initialScanDone;
    private int _scanStep;

    private const string Svc = "ArmDeviceMonitorAgent";

    private static readonly Color BgWindow    = Color.FromArgb(18, 18, 20);
    private static readonly Color BgSurface   = Color.FromArgb(24, 24, 28);
    private static readonly Color BgBar       = Color.FromArgb(14, 14, 16);
    private static readonly Color BgSelect    = Color.FromArgb(36, 38, 44);
    private static readonly Color BorderSub   = Color.FromArgb(42, 42, 48);

    private static readonly Color FgPrimary   = Color.FromArgb(238, 238, 242);
    private static readonly Color FgSecondary = Color.FromArgb(182, 182, 192);
    private static readonly Color FgMuted     = Color.FromArgb(128, 128, 138);

    private static readonly Color WarnFg      = Color.FromArgb(224, 188, 118);
    private static readonly Color RiskFg      = Color.FromArgb(222, 136, 136);
    private static readonly Color OkFg        = Color.FromArgb(136, 198, 158);
    private static readonly Color NeutralBar  = Color.FromArgb(63, 63, 70);

    private static readonly Font FntHero      = new("Segoe UI Semibold", 13.5f, FontStyle.Regular);
    private static readonly Font FntHeader    = new("Segoe UI Semibold", 9.5f, FontStyle.Regular);
    private static readonly Font FntBody      = new("Segoe UI Semibold", 9.5f, FontStyle.Regular);
    private static readonly Font FntSub       = new("Segoe UI", 9.25f, FontStyle.Regular);
    private static readonly Font FntBtn       = new("Segoe UI Semibold", 9.25f, FontStyle.Regular);

    public MainForm()
    {
        Text = "ARM Security Agent";
        Width = 980;
        Height = 640;
        MinimumSize = new Size(840, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgWindow;
        ForeColor = FgPrimary;
        Font = FntBody;
        DoubleBuffered = true;

        var top = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = BgBar, Padding = new Padding(22, 0, 22, 1) };
        top.Paint += (_, e) => { using var pen = new Pen(BorderSub); e.Graphics.DrawLine(pen, 0, top.Height - 1, top.Width, top.Height - 1); };

        var lblMachine = new Label
        {
            Text = $"{Environment.MachineName}   ·   Подключённые USB",
            ForeColor = FgSecondary,
            Dock = DockStyle.Left,
            Width = 360,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = FntBody
        };
        _lblServerStatus = new Label
        {
            Text = "Офлайн",
            ForeColor = FgMuted,
            Dock = DockStyle.Right,
            Width = 120,
            TextAlign = ContentAlignment.MiddleRight,
            Font = FntBody
        };
        _lblScanStatus = new Label
        {
            Text = "Поиск устройств...",
            ForeColor = WarnFg,
            Dock = DockStyle.Right,
            Width = 190,
            TextAlign = ContentAlignment.MiddleRight,
            Font = FntBody
        };
        top.Controls.Add(lblMachine);
        top.Controls.Add(_lblScanStatus);
        top.Controls.Add(_lblServerStatus);

        _heroPanel = new Panel { Dock = DockStyle.Top, Height = 118, BackColor = BgSurface, Padding = new Padding(26, 18, 22, 18) };
        _heroPanel.Paint += (_, e) =>
        {
            using var barBrush = new SolidBrush(_heroAccent);
            e.Graphics.FillRectangle(barBrush, 0, 0, 4, _heroPanel.Height);
            using var pen = new Pen(BorderSub);
            e.Graphics.DrawLine(pen, 0, _heroPanel.Height - 1, _heroPanel.Width, _heroPanel.Height - 1);
        };

        var heroTextPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        _lblHeroTitle = new Label
        {
            Text = "Сканирование портов...",
            Font = FntHero,
            ForeColor = FgPrimary,
            Dock = DockStyle.Top,
            Height = 34,
            AutoEllipsis = true
        };
        _lblHeroDetails = new Label
        {
            Text = "Агент проверяет подключённую USB-периферию и журнал событий.",
            Font = FntSub,
            ForeColor = FgSecondary,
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
        _btnBlock = MakeBtn("Заблокировать", Color.FromArgb(84, 38, 40), FgPrimary, Color.FromArgb(124, 62, 66));
        _btnBlock.Visible = false;
        _btnBlock.Click += (_, _) => BlockSelectedDevice();
        _btnAllow = MakeBtn("Безопасно", Color.FromArgb(36, 70, 52), FgPrimary, Color.FromArgb(64, 112, 86));
        _btnAllow.Visible = false;
        _btnAllow.Click += (_, _) => AllowSelectedDevice();
        heroBtns.Controls.AddRange([_btnBlock, _btnAllow]);

        _heroPanel.Controls.Add(heroTextPanel);
        _heroPanel.Controls.Add(heroBtns);

        var scanBar = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = BgWindow };
        scanBar.Paint += (_, e) =>
        {
            if (_initialScanDone) return;
            int w = Math.Max(90, scanBar.Width / 5);
            int maxX = scanBar.Width + w;
            int x = (_scanStep * 18) % maxX - w;
            using var brush = new SolidBrush(WarnFg);
            e.Graphics.FillRectangle(brush, x, 0, w, scanBar.Height);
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
            BackgroundColor = BgWindow,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Color.FromArgb(28, 28, 32),
            EnableHeadersVisualStyles = false,
            MultiSelect = false,
            Font = FntBody,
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

        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Время", FillWeight = 15, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Статус", FillWeight = 23, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Устройство", FillWeight = 44, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Порт", FillWeight = 18, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.SelectionChanged += (_, _) => OnGridSelectionChanged();

        var bot = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = BgBar, Padding = new Padding(20, 14, 20, 14) };
        bot.Paint += (_, e) => { using var pen = new Pen(BorderSub); e.Graphics.DrawLine(pen, 0, 0, bot.Width, 0); };

        var flowLeft = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = BgBar };
        _btnBaseline = MakeBtn("Зафиксировать эталон", Color.FromArgb(42, 46, 54), FgPrimary, Color.FromArgb(72, 78, 90));
        _btnBaseline.Width = 178;
        _btnBaseline.Click += (_, _) => SaveBaseline();

        _chkIncidentsOnly = new DarkToggle
        {
            Text = "Только неизвестные",
            ForeColor = FgSecondary,
            Font = FntBody,
            Margin = new Padding(12, 0, 0, 0)
        };
        _chkIncidentsOnly.CheckedChanged += (_, _) => RedrawGrid();
        flowLeft.Controls.AddRange([_btnBaseline, _chkIncidentsOnly]);

        var flowRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = BgBar };
        _btnInstall = MakeBtn("В службу", BgSurface, FgSecondary, BorderSub);
        _btnInstall.Width = 104;
        _btnInstall.Click += (_, _) => InstallSvc();

        _btnUninstall = MakeBtn("Убрать", BgSurface, FgSecondary, BorderSub);
        _btnUninstall.Width = 88;
        _btnUninstall.Click += (_, _) => UninstallSvc();

        var btnLogs = MakeBtn("Логи", BgSurface, FgSecondary, BorderSub);
        btnLogs.Width = 76;
        btnLogs.Click += (_, _) => Process.Start("explorer.exe", _auditLog.LogDirectory);

        var btnClr = MakeBtn("Очистить", BgSurface, FgSecondary, BorderSub);
        btnClr.Width = 98;
        btnClr.Margin = new Padding(0);
        btnClr.Click += (_, _) =>
        {
            _activeDevices.Clear();
            _lastLogCheckUtc = DateTimeOffset.UtcNow;
            _grid.Rows.Clear();
            _selectedRow = null;
            SetHeroState(NeutralBar, FgPrimary, "Список сброшен", "История сохранена в папке логов.");
        };
        flowRight.Controls.AddRange([_btnInstall, _btnUninstall, btnLogs, btnClr]);

        bot.Controls.Add(flowLeft);
        bot.Controls.Add(flowRight);

        Controls.Add(_grid);
        Controls.Add(scanBar);
        Controls.Add(_heroPanel);
        Controls.Add(top);
        Controls.Add(bot);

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
            scanBar.Invalidate();
        };
        _scanTimer.Start();

        // Параллельный фоновый мониторинг файла логов на появление неизвестных устройств
        _logWatchTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _logWatchTimer.Tick += (_, _) => CheckAuditLogInBackground();
        _logWatchTimer.Start();

        UiEventBus.OnNewDeviceRow += r =>
        {
            if (InvokeRequired) { BeginInvoke(() => { FinishInitialScan(scanBar); OnLegacyRow(r); }); return; }
            FinishInitialScan(scanBar);
            OnLegacyRow(r);
        };
        UiEventBus.OnBackendStatusChanged += (_, ok) =>
        {
            void Upd()
            {
                _lblServerStatus.Text = ok ? "Сервер онлайн" : "Офлайн";
                _lblServerStatus.ForeColor = ok ? OkFg : FgMuted;
            }
            if (InvokeRequired) BeginInvoke(Upd); else Upd();
        };

        _ipc.DeviceEventReceived += rec =>
        {
            if (InvokeRequired) { BeginInvoke(() => { FinishInitialScan(scanBar); OnTypedEvent(rec); }); return; }
            FinishInitialScan(scanBar);
            OnTypedEvent(rec);
        };
        _ipc.CommandResultReceived += res =>
        {
            void ShowRes()
            {
                var c = res.Ok ? OkFg : RiskFg;
                SetHeroState(c, c, res.Ok ? "Готово" : "Ошибка команды", res.Message);
            }
            if (InvokeRequired) BeginInvoke(ShowRes); else ShowRes();
        };
        _ = Task.Run(() => _ipc.TryConnectAsync(400));

        RefreshBtns();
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
                // Если этого события ещё нет на экране (например, пришло от службы), выводим на главный интерфейс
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            SetWindowTheme(_grid.Handle, "DarkMode_Explorer", null);
            foreach (Control c in _grid.Controls)
            {
                if (c is ScrollBar) SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
            }
        }
        catch { }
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

    private void SetHeroState(Color accent, Color titleFg, string title, string details, bool showActions = false)
    {
        _heroAccent = accent;
        _lblHeroTitle.ForeColor = titleFg;
        _lblHeroTitle.Text = title;
        _lblHeroDetails.Text = details;
        _btnAllow.Visible = showActions;
        _btnBlock.Visible = showActions;
        _heroPanel.Invalidate();
    }

    private void FinishInitialScan(Panel scanBar)
    {
        if (_initialScanDone) return;
        _initialScanDone = true;
        _scanTimer.Stop();
        scanBar.Visible = false;
        _lblScanStatus.Text = "Мониторинг активен";
        _lblScanStatus.ForeColor = OkFg;
        if (_selectedRow == null)
            SetHeroState(OkFg, FgPrimary, "Всё спокойно", "В таблице показаны только подключённые сейчас устройства.");
    }

    private static RoundedButton MakeBtn(string text, Color bg, Color fg, Color border)
    {
        var b = new RoundedButton
        {
            Text = text,
            Width = 116,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = bg,
            ForeColor = fg,
            BorderColor = border,
            Radius = 8,
            Margin = new Padding(0, 0, 8, 0),
            Cursor = Cursors.Hand,
            Font = FntBtn
        };
        b.FlatAppearance.BorderSize = 0;
        b.MouseEnter += (_, _) => { if (b.Enabled) { b.BackColor = Color.FromArgb(Math.Min(255, bg.R + 12), Math.Min(255, bg.G + 12), Math.Min(255, bg.B + 12)); b.Invalidate(); } };
        b.MouseLeave += (_, _) => { b.BackColor = bg; b.Invalidate(); };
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
        row.DefaultCellStyle.BackColor = BgWindow;
        row.DefaultCellStyle.ForeColor = FgPrimary;
        row.DefaultCellStyle.SelectionForeColor = FgPrimary;

        Color c = vm.Risk == RiskLevel.High ? RiskFg
            : vm.Risk == RiskLevel.Unknown ? WarnFg
            : vm.IsInBaseline ? OkFg
            : FgSecondary;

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
        Color accent = vm.Risk == RiskLevel.High ? RiskFg
            : vm.Risk == RiskLevel.Unknown ? WarnFg
            : vm.IsInBaseline ? OkFg
            : NeutralBar;
        Color titleFg = vm.Risk == RiskLevel.High ? RiskFg
            : vm.Risk == RiskLevel.Unknown ? WarnFg
            : FgPrimary;

        SetHeroState(
            accent,
            titleFg,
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
        SetHeroState(OkFg, OkFg, $"Добавлено в эталон  ·  {vm.DisplayName}", "Устройство разрешено и включено.");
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
            SetHeroState(WarnFg, WarnFg, "Устройство не найдено", $"Не удалось найти живой InstanceId для VID:{vm.Descriptor.Vid} PID:{vm.Descriptor.Pid}.");
            return;
        }

        if (_ipc.IsConnected)
        {
            foreach (var id in ids)
                _ = Task.Run(() => _ipc.SendAsync(new IpcEnvelope { Type = IpcMessageType.BlockDevice, InstanceId = id }));
            SetHeroState(RiskFg, RiskFg, $"Команда отправлена  ·  {vm.DisplayName}", $"Отключение через службу ({ids.Length} узел/узла).");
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
            SetHeroState(RiskFg, RiskFg, $"Заблокировано  ·  {vm.DisplayName}", $"Мгновенно отключено через cfgmgr32 ({disabled}/{ids.Length}).");
        else
            SetHeroState(RiskFg, RiskFg, "Не удалось заблокировать", string.IsNullOrWhiteSpace(lastErr) ? "Нужны права Администратора." : lastErr);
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
        SetHeroState(OkFg, OkFg, $"Эталон обновлён ({_policy.BaselineCount})", "Текущие подключённые устройства сохранены.");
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
            SetHeroState(OkFg, OkFg, "Служба установлена", $"Статус: {sc.Status}   ·   Автозапуск включён.");
        else
            SetHeroState(RiskFg, RiskFg, "Не удалось установить службу", "Запустите приложение от имени Администратора.");
    }

    private void UninstallSvc()
    {
        Sc($"stop {Svc}");
        Sc($"delete {Svc}");
        RefreshBtns();
        bool exists = ServiceController.GetServices().Any(s => s.ServiceName.Equals(Svc, StringComparison.OrdinalIgnoreCase));
        if (!exists)
            SetHeroState(NeutralBar, FgPrimary, "Служба удалена", "Агент работает только пока открыто окно.");
        else
            SetHeroState(RiskFg, RiskFg, "Не удалось удалить службу", "Проверьте права Администратора.");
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


