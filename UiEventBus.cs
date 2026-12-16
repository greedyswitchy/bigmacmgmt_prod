namespace ArmDeviceAgent;

public sealed record UiDeviceRow(
    string Time,
    string StatusBadge,
    string DeviceTitle,
    string Details,
    string Port,
    string User,
    bool IsAlert,
    bool IsConnection
);

public static class UiEventBus
{
    public static event Action<UiDeviceRow>? OnNewDeviceRow;
    public static event Action<string, bool>? OnBackendStatusChanged;

    public static void PublishRow(UiDeviceRow row) => OnNewDeviceRow?.Invoke(row);
    public static void PublishBackendStatus(string text, bool isOnline) => OnBackendStatusChanged?.Invoke(text, isOnline);
}
