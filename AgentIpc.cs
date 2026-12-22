using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArmDeviceAgent;

public static class IpcConstants
{
    public const string PipeName = "ArmDeviceAgent.Ipc.v1";
}

public enum IpcMessageType
{
    // Server -> Client
    Hello,
    Snapshot,
    DeviceEvent,
    CommandResult,

    // Client -> Server
    GetSnapshot,
    AllowDevice,
    BlockDevice,
    CaptureBaseline,
    SetMode,
    Ping
}

public sealed record IpcSnapshotPayload(
    AgentMode Mode,
    int BaselineCount,
    DeviceDescriptor[] PresentDevices,
    BaselineEntry[] Baseline
);

public sealed record IpcCommandResult(
    string RequestId,
    bool Ok,
    string Message
);

public sealed record IpcEnvelope
{
    public required IpcMessageType Type { get; init; }
    public string RequestId { get; init; } = string.Empty;
    public string InstanceId { get; init; } = string.Empty;
    public string Note { get; init; } = string.Empty;
    public AgentMode? Mode { get; init; }
    public DeviceEventRecord? EventRecord { get; init; }
    public IpcSnapshotPayload? Snapshot { get; init; }
    public IpcCommandResult? Result { get; init; }
}

[JsonSerializable(typeof(IpcEnvelope))]
internal partial class IpcJsonContext : JsonSerializerContext { }

public sealed class AgentIpcServer : IAsyncDisposable
{
    private readonly FastPathEngine _engine;
    private readonly ConcurrentDictionary<Guid, StreamWriter> _clients = new();
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoop;
    private bool _disposed;

    public AgentIpcServer(FastPathEngine engine)
    {
        _engine = engine;
        _engine.DeviceEvaluated += OnDeviceEvaluated;
    }

    public void Start()
    {
        if (_acceptLoop != null) return;
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    private static NamedPipeServerStream CreateServerPipe()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            IpcConstants.PipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            0,
            0,
            security);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = CreateServerPipe();
                await pipe.WaitForConnectionAsync(ct);
                _ = Task.Run(() => HandleClientAsync(pipe, ct), ct);
                pipe = null; // владение передано в HandleClientAsync
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                break;
            }
            catch
            {
                pipe?.Dispose();
                await Task.Delay(300, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        var clientId = Guid.NewGuid();
        using var ownedPipe = pipe;
        using var reader = new StreamReader(ownedPipe, new UTF8Encoding(false), leaveOpen: true);
        using var writer = new StreamWriter(ownedPipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = false };

        _clients[clientId] = writer;
        try
        {
            await SendAsync(writer, BuildSnapshotEnvelope(IpcMessageType.Hello), ct);

            while (ownedPipe.IsConnected && !ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line == null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                IpcEnvelope? req;
                try
                {
                    req = JsonSerializer.Deserialize(line, IpcJsonContext.Default.IpcEnvelope);
                }
                catch
                {
                    continue;
                }

                if (req == null) continue;
                var resp = HandleRequest(req);
                if (resp != null)
                    await SendAsync(writer, resp, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally
        {
            _clients.TryRemove(clientId, out _);
        }
    }

    private IpcEnvelope? HandleRequest(IpcEnvelope req)
    {
        switch (req.Type)
        {
            case IpcMessageType.Ping:
                return Result(req.RequestId, true, "pong");

            case IpcMessageType.GetSnapshot:
                return BuildSnapshotEnvelope(IpcMessageType.Snapshot, req.RequestId);

            case IpcMessageType.AllowDevice:
            {
                var dev = _engine.GetPresentDevices()
                    .FirstOrDefault(d => d.InstanceId.Equals(req.InstanceId, StringComparison.OrdinalIgnoreCase));
                if (dev == null)
                    return Result(req.RequestId, false, "Устройство не найдено среди подключённых");

                var (ok, err) = _engine.AllowDevice(dev, req.Note);
                return Result(req.RequestId, ok, ok ? "Устройство добавлено в эталон и включено" : err);
            }

            case IpcMessageType.BlockDevice:
            {
                var dev = _engine.GetPresentDevices()
                    .FirstOrDefault(d => d.InstanceId.Equals(req.InstanceId, StringComparison.OrdinalIgnoreCase));
                if (dev == null)
                    return Result(req.RequestId, false, "Устройство не найдено среди подключённых");

                var (ok, err) = _engine.BlockDevice(dev);
                return Result(req.RequestId, ok, ok ? "Устройство отключено" : err);
            }

            case IpcMessageType.CaptureBaseline:
                _engine.CaptureBaselineFromPresent();
                return Result(req.RequestId, true, $"Эталон обновлён ({_engine.Policy.BaselineCount})");

            case IpcMessageType.SetMode:
                if (req.Mode == null)
                    return Result(req.RequestId, false, "Не передан режим");
                _engine.Policy.Mode = req.Mode.Value;
                return Result(req.RequestId, true, $"Режим переключён на {req.Mode.Value}");

            default:
                return Result(req.RequestId, false, $"Неизвестная команда: {req.Type}");
        }
    }

    private IpcEnvelope BuildSnapshotEnvelope(IpcMessageType type, string requestId = "") => new()
    {
        Type = type,
        RequestId = requestId,
        Snapshot = new IpcSnapshotPayload(
            Mode: _engine.Policy.Mode,
            BaselineCount: _engine.Policy.BaselineCount,
            PresentDevices: _engine.GetPresentDevices(),
            Baseline: _engine.Policy.GetBaselineSnapshot()
        )
    };

    private static IpcEnvelope Result(string reqId, bool ok, string msg) => new()
    {
        Type = IpcMessageType.CommandResult,
        RequestId = reqId,
        Result = new IpcCommandResult(reqId, ok, msg)
    };

    private void OnDeviceEvaluated(DeviceEventRecord record)
    {
        var env = new IpcEnvelope
        {
            Type = IpcMessageType.DeviceEvent,
            EventRecord = record
        };
        string json = JsonSerializer.Serialize(env, IpcJsonContext.Default.IpcEnvelope);

        foreach (var (id, writer) in _clients)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    byte[] b = Encoding.UTF8.GetBytes(json + "\n");
                    await writer.BaseStream.WriteAsync(b).ConfigureAwait(false);
                    await writer.BaseStream.FlushAsync().ConfigureAwait(false);
                }
                catch
                {
                    _clients.TryRemove(id, out _);
                }
                await Task.CompletedTask;
            });
        }
    }

    private static async Task SendAsync(StreamWriter writer, IpcEnvelope envelope, CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(envelope, IpcJsonContext.Default.IpcEnvelope);
        byte[] bytes = Encoding.UTF8.GetBytes(json + "\n");
        await writer.BaseStream.WriteAsync(bytes, ct).ConfigureAwait(false);
        await writer.BaseStream.FlushAsync(ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _engine.DeviceEvaluated -= OnDeviceEvaluated;
        _cts.Cancel();
        if (_acceptLoop != null)
        {
            try { await _acceptLoop; } catch { }
        }
        _clients.Clear();
        _cts.Dispose();
    }
}

public sealed class AgentIpcClient : IAsyncDisposable
{
    private NamedPipeClientStream? _pipe;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private readonly CancellationTokenSource _cts = new();
    private Task? _readLoop;

    public bool IsConnected => _pipe?.IsConnected == true;

    public event Action<IpcSnapshotPayload>? SnapshotReceived;
    public event Action<DeviceEventRecord>? DeviceEventReceived;
    public event Action<IpcCommandResult>? CommandResultReceived;
    public event Action<bool>? ConnectionChanged;

    public async Task<bool> TryConnectAsync(int timeoutMs = 600, CancellationToken ct = default)
    {
        if (IsConnected) return true;
        try
        {
            var pipe = new NamedPipeClientStream(".", IpcConstants.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(timeoutMs, ct);

            _pipe = pipe;
            _reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
            _writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = false };
            ConnectionChanged?.Invoke(true);

            _readLoop = Task.Run(() => ReadLoopAsync(_cts.Token));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (_pipe?.IsConnected == true && _reader != null && !ct.IsCancellationRequested)
            {
                string? line = await _reader.ReadLineAsync(ct);
                if (line == null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                IpcEnvelope? env;
                try
                {
                    env = JsonSerializer.Deserialize(line, IpcJsonContext.Default.IpcEnvelope);
                }
                catch
                {
                    continue;
                }

                if (env == null) continue;
                switch (env.Type)
                {
                    case IpcMessageType.Hello:
                    case IpcMessageType.Snapshot:
                        if (env.Snapshot != null) SnapshotReceived?.Invoke(env.Snapshot);
                        break;
                    case IpcMessageType.DeviceEvent:
                        if (env.EventRecord != null) DeviceEventReceived?.Invoke(env.EventRecord);
                        break;
                    case IpcMessageType.CommandResult:
                        if (env.Result != null) CommandResultReceived?.Invoke(env.Result);
                        break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally
        {
            ConnectionChanged?.Invoke(false);
        }
    }

    public async Task SendAsync(IpcEnvelope envelope, CancellationToken ct = default)
    {
        var pipe = _pipe;
        if (pipe == null || !pipe.IsConnected) return;
        string json = JsonSerializer.Serialize(envelope, IpcJsonContext.Default.IpcEnvelope);
        byte[] bytes = Encoding.UTF8.GetBytes(json + "\n");
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(1500);
        try
        {
            await pipe.WriteAsync(bytes, timeoutCts.Token).ConfigureAwait(false);
            await pipe.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch { }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_readLoop != null)
        {
            try { await _readLoop; } catch { }
        }
        _writer?.Dispose();
        _reader?.Dispose();
        _pipe?.Dispose();
        _cts.Dispose();
    }
}

