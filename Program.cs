using System.Threading.Channels;
using ArmDeviceAgent;
using Microsoft.Extensions.Options;

bool isServiceMode = args.Contains("--service", StringComparer.OrdinalIgnoreCase);

Mutex? singleInstanceMutex = null;
EventWaitHandle? showGuiEvent = null;

if (!isServiceMode)
{
    singleInstanceMutex = new Mutex(true, @"Local\ArmDeviceAgent.SingleInstance.v1", out bool isFirstInstance);
    showGuiEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ArmDeviceAgent.ShowGui.v1");

    if (!isFirstInstance)
    {
        // Уже есть запущенный GUI — просто просим его всплыть и выходим
        showGuiEvent.Set();
        showGuiEvent.Dispose();
        singleInstanceMutex.Dispose();
        return;
    }
}

var builder = Host.CreateApplicationBuilder(args);

if (isServiceMode)
{
    builder.Services.AddWindowsService(options =>
    {
        options.ServiceName = "ArmDeviceMonitorAgent";
    });
}

builder.Services.Configure<AgentOptions>(builder.Configuration.GetSection("AgentConfig"));

builder.Services.AddSingleton(_ => Channel.CreateUnbounded<RawPnpEvent>(new UnboundedChannelOptions
{
    SingleReader = true,
    SingleWriter = false
}));

builder.Services.AddSingleton<PolicyEngine>();
builder.Services.AddSingleton<FastPathEngine>();
builder.Services.AddSingleton<AgentIpcServer>();
builder.Services.AddSingleton<SqliteBatchQueue>();

builder.Services.AddHttpClient("BackendClient", (sp, client) =>
{
    var opts = sp.GetRequiredService<IOptions<AgentOptions>>().Value;
    client.Timeout = TimeSpan.FromSeconds(10);
    if (!string.IsNullOrWhiteSpace(opts.ApiKey))
    {
        client.DefaultRequestHeaders.Add("X-Api-Key", opts.ApiKey);
    }
});

builder.Services.AddHostedService<PnpMonitorService>();
builder.Services.AddHostedService<BatchDispatcherWorker>();

var host = builder.Build();

if (isServiceMode)
{
    var ipcServer = host.Services.GetRequiredService<AgentIpcServer>();
    ipcServer.Start();
    try
    {
        host.Run();
    }
    finally
    {
        await ipcServer.DisposeAsync();
    }
}
else
{
    ApplicationConfiguration.Initialize();
    await host.StartAsync();

    var form = new MainForm();
    using var wakeCts = new CancellationTokenSource();

    // Фоново слушаем сигнал от повторного запуска exe и поднимаем уже открытое окно
    _ = Task.Run(() =>
    {
        var handles = new[] { showGuiEvent!.SafeWaitHandle, wakeCts.Token.WaitHandle.SafeWaitHandle };
        while (!wakeCts.IsCancellationRequested)
        {
            if (showGuiEvent.WaitOne(300))
            {
                if (!form.IsDisposed && form.IsHandleCreated)
                {
                    form.BeginInvoke(() =>
                    {
                        form.Show();
                        form.WindowState = FormWindowState.Normal;
                        form.TopMost = true;
                        form.Activate();
                        form.TopMost = false;
                    });
                }
            }
        }
    });

    try
    {
        Application.Run(form);
    }
    finally
    {
        wakeCts.Cancel();
        await host.StopAsync();
        showGuiEvent?.Dispose();
        singleInstanceMutex?.ReleaseMutex();
        singleInstanceMutex?.Dispose();
    }
}
