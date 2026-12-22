using System.Threading.Channels;
using ArmDeviceAgent;
using Microsoft.Extensions.Options;

bool isServiceMode = args.Contains("--service", StringComparer.OrdinalIgnoreCase);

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
    Application.Run(new MainForm());
    await host.StopAsync();
}
