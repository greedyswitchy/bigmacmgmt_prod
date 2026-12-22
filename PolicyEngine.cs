using System.Text.Encodings.Web;
using System.Collections.Concurrent;
using System.Text.Json;
namespace ArmDeviceAgent;

public sealed class PolicyEngine
{
    private readonly string _baselinePath;
    private readonly object _sync = new();
    private readonly Dictionary<string, BaselineEntry> _baseline = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (string Signature, DateTimeOffset SeenAt)> _portHistory = new(StringComparer.OrdinalIgnoreCase);

    public AgentMode Mode { get; set; } = AgentMode.Enforce;
    public TimeSpan ReenumWindow { get; set; } = TimeSpan.FromSeconds(5);

    public PolicyEngine(string? baselinePath = null)
    {
        _baselinePath = baselinePath ?? ResolveDefaultBaselinePath();
        LoadBaseline();
    }

    public string BaselinePath => _baselinePath;

    public int BaselineCount
    {
        get { lock (_sync) return _baseline.Count; }
    }

    private static string ResolveDefaultBaselinePath()
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "ArmDeviceAgent");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "baseline.json");
        }
        catch
        {
            return Path.Combine(AppContext.BaseDirectory, "baseline.json");
        }
    }

    public PolicyDecision Evaluate(DeviceDescriptor device, PnpAction trigger)
    {
        if (device.InstanceId.Contains("ROOT_HUB", StringComparison.OrdinalIgnoreCase)
            || (device.Vid == "0000" && device.Pid == "0000" && device.LocationPath.Contains("USBROOT", StringComparison.OrdinalIgnoreCase)))
        {
            return new PolicyDecision(
                RiskLevel.Safe,
                PolicyAction.Allow,
                "SYSTEM_ROOT_HUB",
                "Системный корневой USB-концентратор",
                true);
        }
        bool hasBaseline;
        bool inBaseline;
        lock (_sync)
        {
            hasBaseline = _baseline.Count > 0;
            inBaseline = hasBaseline && (
                _baseline.ContainsKey(device.IdentityKey) ||
                _baseline.Values.Any(b =>
                    b.Vid.Equals(device.Vid, StringComparison.OrdinalIgnoreCase) &&
                    b.Pid.Equals(device.Pid, StringComparison.OrdinalIgnoreCase) &&
                    (
                        (!device.HasHardwareSerial && b.IdentityKey.Contains($"|{DeviceDescriptor.NormalizePortKey(device.LocationPath)}|", StringComparison.OrdinalIgnoreCase))
                        || b.IdentityKey.StartsWith($"HW|{device.Vid}:{device.Pid}|", StringComparison.OrdinalIgnoreCase)
                    ))
            );
        }

        bool isReenum = false;
        if (trigger == PnpAction.Arrival && !string.IsNullOrWhiteSpace(device.LocationPath))
        {
            string currentSig = $"{device.Vid}:{device.Pid}[{device.ClassSignature}]";
            if (_portHistory.TryGetValue(device.LocationPath, out var prev))
            {
                if (!prev.Signature.Equals(currentSig, StringComparison.OrdinalIgnoreCase)
                    && (device.SeenAtUtc - prev.SeenAt) <= ReenumWindow)
                {
                    isReenum = true;
                }
            }
            _portHistory[device.LocationPath] = (currentSig, device.SeenAtUtc);
        }

        if (inBaseline && !isReenum)
        {
            return new PolicyDecision(
                RiskLevel.Safe,
                PolicyAction.Allow,
                "BASELINE_ALLOW",
                "Устройство в эталонном списке",
                true);
        }

        bool hasHid = device.UsbClasses.Any(c => c.Equals("HID", StringComparison.OrdinalIgnoreCase));
        bool hasStorage = device.UsbClasses.Any(c => c.Equals("MassStorage", StringComparison.OrdinalIgnoreCase));
        bool hasNet = device.UsbClasses.Any(c => c.Equals("Network", StringComparison.OrdinalIgnoreCase));

        if (isReenum)
        {
            return new PolicyDecision(
                RiskLevel.High,
                Mode == AgentMode.Enforce ? PolicyAction.Block : PolicyAction.Alert,
                "BADUSB_REENUM",
                "Смена класса/VID:PID на одном порту за короткое окно (признак BadUSB)",
                inBaseline);
        }

        if (hasHid && hasStorage)
        {
            return new PolicyDecision(
                RiskLevel.High,
                Mode == AgentMode.Enforce ? PolicyAction.Block : PolicyAction.Alert,
                "BADUSB_HID_STORAGE",
                "Подозрительное составное устройство: клавиатура/HID + накопитель",
                false);
        }

        if (hasNet)
        {
            return new PolicyDecision(
                RiskLevel.High,
                Mode == AgentMode.Enforce ? PolicyAction.Block : PolicyAction.Alert,
                "USB_NETWORK_ADAPTER",
                "Подключён неизвестный USB сетевой адаптер (RNDIS/Ethernet)",
                false);
        }

        if (hasBaseline)
        {
            string reason = hasStorage && !device.HasHardwareSerial
                ? "Неизвестный накопитель без аппаратного серийного номера"
                : "Устройство отсутствует в эталонном списке";

            return new PolicyDecision(
                RiskLevel.Unknown,
                Mode == AgentMode.Enforce ? PolicyAction.Block : PolicyAction.Alert,
                "NOT_IN_BASELINE",
                reason,
                false);
        }

        return new PolicyDecision(
            RiskLevel.Safe,
            PolicyAction.Allow,
            "INITIAL_OBSERVE",
            "Эталон не зафиксирован — режим наблюдения",
            false);
    }

    public void AddToBaseline(DeviceDescriptor device, string note = "")
    {
        lock (_sync)
        {
            _baseline[device.IdentityKey] = new BaselineEntry
            {
                IdentityKey = device.IdentityKey,
                DisplayName = device.DisplayName,
                Vid = device.Vid,
                Pid = device.Pid,
                Note = note,
                AddedAtUtc = DateTimeOffset.UtcNow
            };
            SaveBaselineLocked();
        }
    }

    public void ReplaceBaseline(IEnumerable<DeviceDescriptor> devices)
    {
        lock (_sync)
        {
            _baseline.Clear();
            foreach (var d in devices)
            {
                _baseline[d.IdentityKey] = new BaselineEntry
                {
                    IdentityKey = d.IdentityKey,
                    DisplayName = d.DisplayName,
                    Vid = d.Vid,
                    Pid = d.Pid,
                    AddedAtUtc = DateTimeOffset.UtcNow
                };
            }
            SaveBaselineLocked();
        }
    }

    public BaselineEntry[] GetBaselineSnapshot()
    {
        lock (_sync) return _baseline.Values.ToArray();
    }

    private void LoadBaseline()
    {
        if (!File.Exists(_baselinePath)) return;
        try
        {
            var json = File.ReadAllText(_baselinePath);
            var entries = JsonSerializer.Deserialize(json, BaselineJsonContext.Default.BaselineEntryArray);
            if (entries == null) return;
            lock (_sync)
            {
                _baseline.Clear();
                foreach (var e in entries)
                    _baseline[e.IdentityKey] = e;
            }
        }
        catch { }
    }

    private void SaveBaselineLocked()
    {
        try
        {
            var tmp = _baselinePath + ".tmp";
            var json = JsonSerializer.Serialize(_baseline.Values.ToArray(), new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            File.WriteAllText(tmp, json);
            File.Move(tmp, _baselinePath, overwrite: true);
        }
        catch { }
    }
}



