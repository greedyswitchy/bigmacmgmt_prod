using System.Text.Json.Serialization;

namespace ArmDeviceAgent;

public enum AgentMode
{
    Audit,
    Enforce
}

public enum PnpAction
{
    Arrival,
    Removal,
    InitialInventory
}

public enum RiskLevel
{
    Safe = 0,
    Unknown = 1,
    High = 2
}

public enum PolicyAction
{
    Allow,
    Alert,
    Block
}

public sealed record DeviceDescriptor
{
    public required string InstanceId { get; init; }
    public string Vid { get; init; } = string.Empty;
    public string Pid { get; init; } = string.Empty;
    public string SerialNumber { get; init; } = string.Empty;
    public bool HasHardwareSerial { get; init; }
    public string ContainerId { get; init; } = string.Empty;
    public string LocationPath { get; init; } = string.Empty;
    public string FriendlyName { get; init; } = string.Empty;
    public string BusReportedDescription { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public string ClassGuid { get; init; } = string.Empty;
    public string[] CompatibleIds { get; init; } = [];
    public string[] UsbClasses { get; init; } = [];
    public bool IsComposite { get; init; }
    public int InterfaceCount { get; init; }
    public string IdentityKey { get; init; } = string.Empty;
    public string ClassSignature { get; init; } = string.Empty;
    public DateTimeOffset SeenAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(FriendlyName)) return FriendlyName.Trim();
            if (!string.IsNullOrWhiteSpace(BusReportedDescription)) return BusReportedDescription.Trim();
            if (!string.IsNullOrWhiteSpace(Manufacturer)) return $"{Manufacturer.Trim()} ({Vid}:{Pid})";
            return $"USB Device ({Vid}:{Pid})";
        }
    }

    public static string BuildIdentityKey(string vid, string pid, string serial, bool hasHwSerial, string locationPath, string classSig)
    {
        var v = vid.ToUpperInvariant();
        var p = pid.ToUpperInvariant();
        if (hasHwSerial && !string.IsNullOrWhiteSpace(serial))
            return $"HW|{v}:{p}|{serial.Trim().ToUpperInvariant()}";

        var loc = NormalizePortKey(locationPath);
        return $"PORT|{v}:{p}|{loc}|{classSig}";
    }

    public static string NormalizePortKey(string? locationPath)
    {
        if (string.IsNullOrWhiteSpace(locationPath)) return "UNKNOWN_LOC";
        string s = locationPath.Trim().ToUpperInvariant();
        var usbMatches = System.Text.RegularExpressions.Regex.Matches(s, @"USB\((\d+)\)");
        if (usbMatches.Count > 0)
            return "USB " + string.Join(" -> ", usbMatches.Select(m => m.Groups[1].Value));
        return s;
    }
}

public sealed record BaselineEntry
{
    public required string IdentityKey { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string Vid { get; init; } = string.Empty;
    public string Pid { get; init; } = string.Empty;
    public string Note { get; init; } = string.Empty;
    public DateTimeOffset AddedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record PolicyDecision(
    RiskLevel Risk,
    PolicyAction Action,
    string RuleCode,
    string Reason,
    bool IsInBaseline
);

public sealed record DeviceEventRecord
{
    public required DeviceDescriptor Device { get; init; }
    public required PolicyDecision Decision { get; init; }
    public required PnpAction Trigger { get; init; }
    public bool WasBlockedByAgent { get; init; }
    public string BlockError { get; init; } = string.Empty;
    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;
}

[JsonSerializable(typeof(BaselineEntry[]))]
internal partial class BaselineJsonContext : JsonSerializerContext { }

