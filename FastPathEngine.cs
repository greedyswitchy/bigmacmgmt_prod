using System.Collections.Concurrent;

namespace ArmDeviceAgent;

public sealed class FastPathEngine
{
    private readonly PolicyEngine _policy;
    private readonly AuditLogService _auditLog;
    private readonly ConcurrentDictionary<string, DeviceDescriptor> _presentDevices = new(StringComparer.OrdinalIgnoreCase);

    public event Action<DeviceEventRecord>? DeviceEvaluated;

    public FastPathEngine(PolicyEngine policy, AuditLogService? auditLog = null)
    {
        _policy = policy;
        _auditLog = auditLog ?? AuditLogService.Shared;
    }

    public PolicyEngine Policy => _policy;
    public AuditLogService AuditLog => _auditLog;

    public DeviceDescriptor[] GetPresentDevices() => _presentDevices.Values.ToArray();

    public DeviceEventRecord ProcessEvent(DeviceDescriptor device, PnpAction trigger)
    {
        if (trigger == PnpAction.Removal)
        {
            _presentDevices.TryRemove(device.InstanceId, out _);
            var safeDecision = new PolicyDecision(
                RiskLevel.Safe,
                PolicyAction.Allow,
                "DEVICE_REMOVED",
                "Устройство отключено",
                false);

            _auditLog.WriteDeviceEvent(device, safeDecision, "DISCONNECTED");

            var removed = new DeviceEventRecord
            {
                Device = device,
                Decision = safeDecision,
                Trigger = trigger,
                TimestampUtc = DateTimeOffset.UtcNow
            };
            DeviceEvaluated?.Invoke(removed);
            return removed;
        }

        _presentDevices[device.InstanceId] = device;
        var decision = _policy.Evaluate(device, trigger);

        bool blocked = false;
        string blockError = string.Empty;

        if (decision.Action == PolicyAction.Block && trigger != PnpAction.InitialInventory)
        {
            var (ok, _, err) = PnpController.DisableByInstanceId(device.InstanceId);
            blocked = ok;
            blockError = err;
        }

        string evtType = blocked ? "BLOCKED"
            : trigger == PnpAction.InitialInventory ? "PRESENT_ON_START"
            : "CONNECTED";

        _auditLog.WriteDeviceEvent(device, decision, evtType, blocked, blockError);

        var record = new DeviceEventRecord
        {
            Device = device,
            Decision = decision,
            Trigger = trigger,
            WasBlockedByAgent = blocked,
            BlockError = blockError,
            TimestampUtc = DateTimeOffset.UtcNow
        };

        DeviceEvaluated?.Invoke(record);
        return record;
    }

    public (bool ok, string error) AllowDevice(DeviceDescriptor device, string note = "")
    {
        _policy.AddToBaseline(device, note);
        var (ok, _, err) = PnpController.EnableByInstanceId(device.InstanceId);
        _auditLog.WriteDeviceEvent(
            device,
            new PolicyDecision(RiskLevel.Safe, PolicyAction.Allow, "MANUAL_ALLOW", string.IsNullOrWhiteSpace(note) ? "Разрешено вручную" : note, true),
            "ALLOWED",
            false,
            err);
        return (ok, err);
    }

    public (bool ok, string error) BlockDevice(DeviceDescriptor device)
    {
        var (ok, _, err) = PnpController.DisableByInstanceId(device.InstanceId);
        _auditLog.WriteDeviceEvent(
            device,
            new PolicyDecision(RiskLevel.High, PolicyAction.Block, "MANUAL_BLOCK", "Заблокировано вручную", false),
            "BLOCKED",
            ok,
            err);
        return (ok, err);
    }

    public void CaptureBaselineFromPresent()
    {
        _policy.ReplaceBaseline(_presentDevices.Values);
        _auditLog.WriteSystemEvent("BASELINE_UPDATED", $"Зафиксирован эталон: {_policy.BaselineCount} устройств");
    }
}
