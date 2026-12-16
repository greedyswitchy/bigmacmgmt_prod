using System.Diagnostics;
using System.ServiceProcess;
namespace ArmDeviceAgent;
public sealed class MainForm : Form {
    private readonly Label _lblHeroTitle, _lblHeroDetails, _lblServerStatus;
    private readonly Panel _heroPanel;
    private readonly DataGridView _grid;
    private readonly Button _btnInstall, _btnUninstall;
    private readonly NotifyIcon _trayIcon;
    private bool _allowClose;
    private const string Svc = "ArmDeviceMonitorAgent";
    public MainForm() {
        Text = "\u0410\u0433\u0435\u043d\u0442 \u043c\u043e\u043d\u0438\u0442\u043e\u0440\u0438\u043d\u0433\u0430 USB-\u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432 (\u0410\u0420\u041c)";
        Width = 960; Height = 600; MinimumSize = new Size(820, 480); StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(245, 247, 250); Font = new Font("Segoe UI", 9.5f);
        var top = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.FromArgb(30, 41, 59), Padding = new Padding(12, 0, 12, 0) };
        top.Controls.Add(new Label { Text = $"\u041f\u041a: {Environment.MachineName}   |   \u041c\u043e\u043d\u0438\u0442\u043e\u0440\u0438\u043d\u0433 \u0432 \u0440\u0435\u0430\u043b\u044c\u043d\u043e\u043c \u0432\u0440\u0435\u043c\u0435\u043d\u0438 \u0430\u043a\u0442\u0438\u0432\u0435\u043d", ForeColor = Color.White, Dock = DockStyle.Left, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft });
        _lblServerStatus = new Label { Text = "\u0421\u0435\u0440\u0432\u0435\u0440: \u043e\u0436\u0438\u0434\u0430\u043d\u0438\u0435...", ForeColor = Color.FromArgb(250, 204, 21), Dock = DockStyle.Right, AutoSize = true, TextAlign = ContentAlignment.MiddleRight };
        top.Controls.Add(_lblServerStatus);
        _heroPanel = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = Color.White, Padding = new Padding(16, 12, 16, 12) };
        _lblHeroTitle = new Label { Text = "\u041e\u0436\u0438\u0434\u0430\u043d\u0438\u0435 \u043f\u043e\u0434\u043a\u043b\u044e\u0447\u0435\u043d\u0438\u044f USB-\u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432...", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42), Dock = DockStyle.Top, Height = 32 };
        _lblHeroDetails = new Label { Text = "\u0412\u043e\u0442\u043a\u043d\u0438\u0442\u0435 \u0444\u043b\u0435\u0448\u043a\u0443 \u0438\u043b\u0438 \u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e \u2014 \u0437\u0434\u0435\u0441\u044c \u043f\u043e\u044f\u0432\u0438\u0442\u0441\u044f \u043f\u043e\u0434\u0440\u043e\u0431\u043d\u0430\u044f \u043a\u0430\u0440\u0442\u043e\u0447\u043a\u0430.", Font = new Font("Segoe UI", 10f), ForeColor = Color.FromArgb(71, 85, 105), Dock = DockStyle.Fill };
        _heroPanel.Controls.Add(_lblHeroDetails); _heroPanel.Controls.Add(_lblHeroTitle);
        _grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None };
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u0412\u0440\u0435\u043c\u044f", FillWeight = 14 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u0421\u043e\u0431\u044b\u0442\u0438\u0435", FillWeight = 18 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u0423\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e", FillWeight = 26 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u0425\u0430\u0440\u0430\u043a\u0442\u0435\u0440\u0438\u0441\u0442\u0438\u043a\u0438 / \u0414\u0438\u0441\u043a", FillWeight = 28 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "\u041f\u043e\u0440\u0442", FillWeight = 14 });
        var bot = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Color.FromArgb(241, 245, 249), Padding = new Padding(12, 9, 12, 9) };
        _btnInstall = Btn("\u0412 \u0430\u0432\u0442\u043e\u0437\u0430\u043f\u0443\u0441\u043a (\u0441\u043b\u0443\u0436\u0431\u0430)", Color.FromArgb(37, 99, 235), Color.White); _btnInstall.Click += (_, _) => InstallSvc();
        _btnUninstall = Btn("\u0423\u0431\u0440\u0430\u0442\u044c \u0438\u0437 \u0430\u0432\u0442\u043e\u0437\u0430\u043f\u0443\u0441\u043a\u0430", Color.FromArgb(226, 232, 240), Color.FromArgb(30, 41, 59)); _btnUninstall.Click += (_, _) => UninstallSvc();
        var btnLogs = Btn("\u041f\u0430\u043f\u043a\u0430 \u0441 \u043b\u043e\u0433\u0430\u043c\u0438", Color.FromArgb(226, 232, 240), Color.FromArgb(30, 41, 59)); btnLogs.Click += (_, _) => Process.Start("explorer.exe", AppContext.BaseDirectory);
        var btnClr = Btn("\u041e\u0447\u0438\u0441\u0442\u0438\u0442\u044c", Color.FromArgb(226, 232, 240), Color.FromArgb(30, 41, 59)); btnClr.Click += (_, _) => _grid.Rows.Clear();
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false }; flow.Controls.AddRange([_btnInstall, _btnUninstall, btnLogs, btnClr]); bot.Controls.Add(flow);
        Controls.Add(_grid); Controls.Add(_heroPanel); Controls.Add(top); Controls.Add(bot);
        var menu = new ContextMenuStrip(); menu.Items.Add("\u041e\u0442\u043a\u0440\u044b\u0442\u044c", null, (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); }); menu.Items.Add("\u0412\u044b\u0445\u043e\u0434", null, (_, _) => { _allowClose = true; Close(); });
        _trayIcon = new NotifyIcon { Icon = SystemIcons.Shield, Text = "ARM USB Agent", ContextMenuStrip = menu, Visible = true };
        UiEventBus.OnNewDeviceRow += OnRow; UiEventBus.OnBackendStatusChanged += (t, ok) => { if (InvokeRequired) BeginInvoke(() => { _lblServerStatus.Text = t; _lblServerStatus.ForeColor = ok ? Color.LightGreen : Color.Gold; }); else { _lblServerStatus.Text = t; _lblServerStatus.ForeColor = ok ? Color.LightGreen : Color.Gold; } };
        RefreshBtns();
    }
    private static Button Btn(string t, Color bg, Color fg) => new() { Text = t, AutoSize = true, Height = 32, FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = fg, Margin = new Padding(0, 0, 8, 0), Padding = new Padding(8, 0, 8, 0) };
    private void OnRow(UiDeviceRow r) {
        if (InvokeRequired) { BeginInvoke(() => OnRow(r)); return; }
        _grid.Rows.Insert(0, r.Time, r.StatusBadge, r.DeviceTitle, r.Details, r.Port);
        var row = _grid.Rows[0];
        if (r.IsAlert) row.DefaultCellStyle.BackColor = Color.FromArgb(254, 226, 226);
        else if (r.IsConnection) row.DefaultCellStyle.BackColor = Color.FromArgb(220, 252, 231);
        if (!r.StatusBadge.Contains("\u0411\u042b\u041b\u041e")) {
            _lblHeroTitle.Text = $"{r.StatusBadge} \u0432 {r.Time}: {r.DeviceTitle}";
            _lblHeroDetails.Text = $"{r.Details}   |   \u041f\u043e\u0440\u0442: {r.Port}   |   \u041f\u043e\u043b\u044c\u0437\u043e\u0432\u0430\u0442\u0435\u043b\u044c: {r.User}";
            _heroPanel.BackColor = r.IsAlert ? Color.FromArgb(254, 226, 226) : (r.IsConnection ? Color.FromArgb(240, 253, 244) : Color.FromArgb(248, 250, 252));
        }
    }
    private void InstallSvc() { string p = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ArmDeviceAgent.exe"); Sc($"create {Svc} binPath= \"\\\"{p}\\\" --service\" start= auto"); Sc($"start {Svc}"); RefreshBtns(); }
    private void UninstallSvc() { Sc($"stop {Svc}"); Sc($"delete {Svc}"); RefreshBtns(); }
    private void RefreshBtns() { bool on = ServiceController.GetServices().Any(s => s.ServiceName.Equals(Svc, StringComparison.OrdinalIgnoreCase)); _btnInstall.Enabled = !on; _btnUninstall.Enabled = on; }
    private static void Sc(string a) { using var p = Process.Start(new ProcessStartInfo("sc.exe", a) { CreateNoWindow = true, UseShellExecute = false }); p?.WaitForExit(5000); }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (!_allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; } _trayIcon.Visible = false; _trayIcon.Dispose(); base.OnFormClosing(e); }
}
