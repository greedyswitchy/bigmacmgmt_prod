using System.Runtime.InteropServices;
using System.Text;

namespace ArmDeviceAgent;

public static class PnpController
{
    private const uint CR_SUCCESS = 0;
    private const uint CR_NO_SUCH_DEVNODE = 0x0000000D;
    private const uint CM_LOCATE_DEVNODE_NORMAL = 0x00000000;
    private const uint CM_LOCATE_DEVNODE_PHANTOM = 0x00000001;
    private const uint CM_DISABLE_POLITE = 0x00000000;
    private const uint CM_DISABLE_ABSOLUTE = 0x00000001;

    private const uint DEVPROP_TYPE_STRING = 0x00000012;
    private const uint DEVPROP_TYPE_STRING_LIST = 0x00002012;
    private const uint DEVPROP_TYPE_GUID = 0x0000000D;

    [StructLayout(LayoutKind.Sequential)]
    public struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    private static readonly DEVPROPKEY DEVPKEY_Device_FriendlyName =
        new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
    private static readonly DEVPROPKEY DEVPKEY_Device_DeviceDesc =
        new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 2 };
    private static readonly DEVPROPKEY DEVPKEY_Device_Manufacturer =
        new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 13 };
    private static readonly DEVPROPKEY DEVPKEY_Device_CompatibleIds =
        new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 4 };
    private static readonly DEVPROPKEY DEVPKEY_Device_ClassGuid =
        new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 10 };
    private static readonly DEVPROPKEY DEVPKEY_Device_LocationPaths =
        new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 37 };
    private static readonly DEVPROPKEY DEVPKEY_Device_ContainerId =
        new() { fmtid = new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), pid = 2 };
    private static readonly DEVPROPKEY DEVPKEY_Device_BusReportedDeviceDesc =
        new() { fmtid = new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), pid = 4 };

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Disable_DevNode(uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Enable_DevNode(uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_DevNode_PropertyW(
        uint dnDevInst,
        ref DEVPROPKEY propertyKey,
        out uint propertyType,
        byte[]? propertyBuffer,
        ref uint propertyBufferSize,
        uint ulFlags);

    public static (bool ok, uint code, string error) DisableByInstanceId(string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId))
            return (false, 0, "Empty InstanceId");

        uint rc = CM_Locate_DevNodeW(out uint devInst, instanceId, CM_LOCATE_DEVNODE_NORMAL);
        if (rc != CR_SUCCESS)
            return (false, rc, $"CM_Locate_DevNodeW failed: 0x{rc:X}");

        rc = CM_Disable_DevNode(devInst, CM_DISABLE_ABSOLUTE);
        if (rc != CR_SUCCESS)
            rc = CM_Disable_DevNode(devInst, CM_DISABLE_POLITE);

        return rc == CR_SUCCESS
            ? (true, rc, string.Empty)
            : (false, rc, $"CM_Disable_DevNode failed: 0x{rc:X}");
    }

    public static (bool ok, uint code, string error) EnableByInstanceId(string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId))
            return (false, 0, "Empty InstanceId");

        uint rc = CM_Locate_DevNodeW(out uint devInst, instanceId, CM_LOCATE_DEVNODE_PHANTOM);
        if (rc != CR_SUCCESS)
            rc = CM_Locate_DevNodeW(out devInst, instanceId, CM_LOCATE_DEVNODE_NORMAL);
        if (rc != CR_SUCCESS)
            return (false, rc, $"CM_Locate_DevNodeW failed: 0x{rc:X}");

        rc = CM_Enable_DevNode(devInst, 0);
        return rc == CR_SUCCESS
            ? (true, rc, string.Empty)
            : (false, rc, $"CM_Enable_DevNode failed: 0x{rc:X}");
    }

    public static bool TryReadDeviceProperties(
        string instanceId,
        out string friendlyName,
        out string busDesc,
        out string manufacturer,
        out string classGuid,
        out string containerId,
        out string locationPath,
        out string[] compatibleIds)
    {
        friendlyName = string.Empty;
        busDesc = string.Empty;
        manufacturer = string.Empty;
        classGuid = string.Empty;
        containerId = string.Empty;
        locationPath = string.Empty;
        compatibleIds = [];

        uint rc = CM_Locate_DevNodeW(out uint devInst, instanceId, CM_LOCATE_DEVNODE_NORMAL);
        if (rc != CR_SUCCESS)
            return false;

        friendlyName = GetStringProperty(devInst, DEVPKEY_Device_FriendlyName);
        if (string.IsNullOrWhiteSpace(friendlyName))
            friendlyName = GetStringProperty(devInst, DEVPKEY_Device_DeviceDesc);

        busDesc = GetStringProperty(devInst, DEVPKEY_Device_BusReportedDeviceDesc);
        manufacturer = GetStringProperty(devInst, DEVPKEY_Device_Manufacturer);
        classGuid = GetGuidProperty(devInst, DEVPKEY_Device_ClassGuid);
        containerId = GetGuidProperty(devInst, DEVPKEY_Device_ContainerId);

        var locs = GetStringListProperty(devInst, DEVPKEY_Device_LocationPaths);
        locationPath = locs.Length > 0 ? locs[0] : string.Empty;
        compatibleIds = GetStringListProperty(devInst, DEVPKEY_Device_CompatibleIds);
        return true;
    }

    private static string GetStringProperty(uint devInst, DEVPROPKEY key)
    {
        uint size = 0;
        CM_Get_DevNode_PropertyW(devInst, ref key, out uint type, null, ref size, 0);
        if (size == 0 || type != DEVPROP_TYPE_STRING) return string.Empty;

        var buf = new byte[size];
        uint rc = CM_Get_DevNode_PropertyW(devInst, ref key, out type, buf, ref size, 0);
        if (rc != CR_SUCCESS) return string.Empty;

        return Encoding.Unicode.GetString(buf).TrimEnd('\0');
    }

    private static string GetGuidProperty(uint devInst, DEVPROPKEY key)
    {
        uint size = 16;
        var buf = new byte[size];
        uint rc = CM_Get_DevNode_PropertyW(devInst, ref key, out uint type, buf, ref size, 0);
        if (rc != CR_SUCCESS || type != DEVPROP_TYPE_GUID || size < 16) return string.Empty;

        return new Guid(buf.AsSpan(0, 16)).ToString("D");
    }

    private static string[] GetStringListProperty(uint devInst, DEVPROPKEY key)
    {
        uint size = 0;
        CM_Get_DevNode_PropertyW(devInst, ref key, out uint type, null, ref size, 0);
        if (size == 0 || type != DEVPROP_TYPE_STRING_LIST) return [];

        var buf = new byte[size];
        uint rc = CM_Get_DevNode_PropertyW(devInst, ref key, out type, buf, ref size, 0);
        if (rc != CR_SUCCESS) return [];

        return Encoding.Unicode.GetString(buf)
            .Split('\0', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static bool IsDevicePresent(string instanceId) =>
        CM_Locate_DevNodeW(out _, instanceId, CM_LOCATE_DEVNODE_NORMAL) == CR_SUCCESS;

    public static bool IsNoSuchDevNode(uint code) => code == CR_NO_SUCH_DEVNODE;

    public static string[] FindInstanceIdsByVidPid(string vid, string pid)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(vid) || string.IsNullOrWhiteSpace(pid) || vid == "0000")
            return [];

        string target = $"VID_{vid.ToUpperInvariant()}&PID_{pid.ToUpperInvariant()}";
        IntPtr devInfoSet = PnpNative.SetupDiGetClassDevsW(IntPtr.Zero, "USB", IntPtr.Zero, PnpNative.DIGCF_PRESENT | PnpNative.DIGCF_ALLCLASSES);
        if (devInfoSet == new IntPtr(-1))
            return [];

        try
        {
            var data = new PnpNative.SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<PnpNative.SP_DEVINFO_DATA>() };
            var sb = new StringBuilder(512);
            for (uint i = 0; PnpNative.SetupDiEnumDeviceInfo(devInfoSet, i, ref data); i++)
            {
                sb.Clear();
                if (PnpNative.SetupDiGetDeviceInstanceIdW(devInfoSet, ref data, sb, sb.Capacity, out _))
                {
                    string id = sb.ToString();
                    if (id.Contains(target, StringComparison.OrdinalIgnoreCase))
                        result.Add(id);
                }
            }
        }
        finally
        {
            PnpNative.SetupDiDestroyDeviceInfoList(devInfoSet);
        }

        return result.ToArray();
    }
}
