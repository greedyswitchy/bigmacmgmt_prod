using System.Text.Encodings.Web;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArmDeviceAgent;

public sealed record AuditLogEntry
{
    public required string TimestampUtc { get; init; }
    public required string LocalDate { get; init; }
    public required string LocalTime { get; init; }
    public required string EventType { get; init; }
    public required string MachineName { get; init; }
    public required string UserName { get; init; }
    public required string OsVersion { get; init; }
    public required string InstanceId { get; init; }
    public required string DisplayName { get; init; }
    public required string Vid { get; init; }
    public required string Pid { get; init; }
    public required string SerialNumber { get; init; }
    public required bool HasHardwareSerial { get; init; }
    public required string Port { get; init; }
    public required string[] UsbClasses { get; init; }
    public required bool IsComposite { get; init; }
    public required string IdentityKey { get; init; }
    public required RiskLevel Risk { get; init; }
    public required PolicyAction Action { get; init; }
    public required string RuleCode { get; init; }
    public required string Reason { get; init; }
    public required bool IsInBaseline { get; init; }
    public bool WasBlockedByAgent { get; init; }
    public string BlockError { get; init; } = string.Empty;
}

[JsonSerializable(typeof(AuditLogEntry))]
internal partial class AuditLogJsonContext : JsonSerializerContext { }

public sealed class AuditLogService
{
    public static AuditLogService Shared { get; } = new();

    private readonly object _writeLock = new();
    private readonly string _logDir;

    public AuditLogService(string? logDir = null)
    {
        _logDir = logDir ?? ResolveDefaultLogDir();
    }

    public string LogDirectory => _logDir;

    private static string ResolveDefaultLogDir()
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "ArmDeviceAgent");
            Directory.CreateDirectory(dir);
            return dir;
        }
        catch
        {
            string fallback = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    public string GetTodayLogPath() =>
        Path.Combine(_logDir, $"audit_{DateTime.Now:yyyy-MM-dd}.jsonl");

    public void WriteDeviceEvent(DeviceDescriptor device, PolicyDecision decision, string eventType, bool blocked = false, string blockError = "")
    {
        var now = DateTimeOffset.Now;
        var entry = new AuditLogEntry
        {
            TimestampUtc = DateTimeOffset.UtcNow.ToString("O"),
            LocalDate = now.ToString("yyyy-MM-dd"),
            LocalTime = now.ToString("HH:mm:ss.fff"),
            EventType = eventType,
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            OsVersion = Environment.OSVersion.VersionString,
            InstanceId = device.InstanceId,
            DisplayName = device.DisplayName,
            Vid = device.Vid,
            Pid = device.Pid,
            SerialNumber = device.SerialNumber,
            HasHardwareSerial = device.HasHardwareSerial,
            Port = device.LocationPath,
            UsbClasses = device.UsbClasses,
            IsComposite = device.IsComposite,
            IdentityKey = device.IdentityKey,
            Risk = decision.Risk,
            Action = decision.Action,
            RuleCode = decision.RuleCode,
            Reason = decision.Reason,
            IsInBaseline = decision.IsInBaseline,
            WasBlockedByAgent = blocked,
            BlockError = blockError
        };

        WriteRaw(entry);
    }

    public void WriteSystemEvent(string eventType, string reason)
    {
        var now = DateTimeOffset.Now;
        var entry = new AuditLogEntry
        {
            TimestampUtc = DateTimeOffset.UtcNow.ToString("O"),
            LocalDate = now.ToString("yyyy-MM-dd"),
            LocalTime = now.ToString("HH:mm:ss.fff"),
            EventType = eventType,
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            OsVersion = Environment.OSVersion.VersionString,
            InstanceId = string.Empty,
            DisplayName = "System",
            Vid = string.Empty,
            Pid = string.Empty,
            SerialNumber = string.Empty,
            HasHardwareSerial = false,
            Port = string.Empty,
            UsbClasses = [],
            IsComposite = false,
            IdentityKey = "SYSTEM",
            Risk = RiskLevel.Safe,
            Action = PolicyAction.Allow,
            RuleCode = eventType,
            Reason = reason,
            IsInBaseline = true
        };

        WriteRaw(entry);
    }

    private void WriteRaw(AuditLogEntry entry)
    {
        try
        {
            string line = JsonSerializer.Serialize(entry, new JsonSerializerOptions
            {
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }) + Environment.NewLine;
            lock (_writeLock)
            {
                File.AppendAllText(GetTodayLogPath(), line, Encoding.UTF8);
            }
        }
        catch { }
    }

    public AuditLogEntry[] ReadRecentSuspicious(DateTimeOffset sinceUtc, int maxLines = 150)
    {
        string path = GetTodayLogPath();
        if (!File.Exists(path)) return [];

        try
        {
            string[] lines;
            lock (_writeLock)
            {
                lines = File.ReadAllLines(path, Encoding.UTF8);
            }

            var result = new List<AuditLogEntry>();
            int start = Math.Max(0, lines.Length - maxLines);
            for (int i = start; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var entry = JsonSerializer.Deserialize(lines[i], AuditLogJsonContext.Default.AuditLogEntry);
                if (entry == null) continue;
                if (entry.Risk <= RiskLevel.Safe) continue;
                if (DateTimeOffset.TryParse(entry.TimestampUtc, out var ts) && ts <= sinceUtc) continue;
                result.Add(entry);
            }
            return result.ToArray();
        }
        catch
        {
            return [];
        }
    }
}

