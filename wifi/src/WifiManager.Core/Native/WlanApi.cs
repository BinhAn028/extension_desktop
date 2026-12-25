using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Chỉ nạp DLL từ System32, không nạp wlanapi.dll giả đặt cạnh file exe (quan trọng khi chạy bằng quyền admin).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace WifiManager.Core.Native;

/// <summary>
/// P/Invoke tới wlanapi.dll. Tên hàm, struct và trường giữ nguyên như Windows SDK để dễ tra cứu;
/// kích thước struct được kiểm tra trong NativeLayoutTests.
/// </summary>
internal static unsafe partial class WlanApi
{
    public const uint WLAN_NOTIFICATION_SOURCE_ACM = 8;
    public const uint WLAN_PROFILE_GROUP_POLICY = 1;
    public const uint WLAN_PROFILE_USER = 2;
    public const uint WLAN_PROFILE_GET_PLAINTEXT_KEY = 4;
    public const uint WLAN_AVAILABLE_NETWORK_CONNECTED = 1;
    public const int DOT11_BSS_TYPE_INFRASTRUCTURE = 1;
    public const int DOT11_BSS_TYPE_ANY = 3;
    public const int WLAN_INTERFACE_STATE_CONNECTED = 1;
    public const int WLAN_CONNECTION_MODE_PROFILE = 0;
    public const int WLAN_INTF_OPCODE_CURRENT_CONNECTION = 7;
    public const int WLAN_INTF_OPCODE_RSSI = 0x10000102;

    private const string Dll = "wlanapi.dll";

    [LibraryImport(Dll)]
    public static partial uint WlanOpenHandle(uint dwClientVersion, nint pReserved, out uint pdwNegotiatedVersion, out SafeWlanHandle phClientHandle);

    [LibraryImport(Dll)]
    public static partial uint WlanCloseHandle(nint hClientHandle, nint pReserved);

    [LibraryImport(Dll)]
    public static partial void WlanFreeMemory(void* pMemory);

    [LibraryImport(Dll)]
    public static partial uint WlanEnumInterfaces(SafeWlanHandle hClientHandle, nint pReserved, WLAN_INTERFACE_INFO_LIST** ppInterfaceList);

    [LibraryImport(Dll)]
    public static partial uint WlanScan(SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, nint pDot11Ssid, nint pIeData, nint pReserved);

    [LibraryImport(Dll)]
    public static partial uint WlanGetNetworkBssList(
        SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, nint pDot11Ssid, int dot11BssType, int bSecurityEnabled, nint pReserved, WLAN_BSS_LIST** ppWlanBssList);

    [LibraryImport(Dll)]
    public static partial uint WlanGetAvailableNetworkList(
        SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, uint dwFlags, nint pReserved, WLAN_AVAILABLE_NETWORK_LIST** ppAvailableNetworkList);

    [LibraryImport(Dll)]
    public static partial uint WlanQueryInterface(
        SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, int OpCode, nint pReserved, out uint pdwDataSize, void** ppData, nint pWlanOpcodeValueType);

    [LibraryImport(Dll)]
    public static partial uint WlanGetProfileList(SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, nint pReserved, WLAN_PROFILE_INFO_LIST** ppProfileList);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint WlanGetProfile(
        SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, string strProfileName, nint pReserved, char** pstrProfileXml, ref uint pdwFlags, nint pdwGrantedAccess);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint WlanSetProfile(
        SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, uint dwFlags, string strProfileXml, string? strAllUserProfileSecurity,
        [MarshalAs(UnmanagedType.Bool)] bool bOverwrite, nint pReserved, out uint pdwReasonCode);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint WlanDeleteProfile(SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, string strProfileName, nint pReserved);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint WlanSetProfilePosition(SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, string strProfileName, uint dwPosition, nint pReserved);

    [LibraryImport(Dll)]
    public static partial uint WlanConnect(SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, WLAN_CONNECTION_PARAMETERS* pConnectionParameters, nint pReserved);

    [LibraryImport(Dll)]
    public static partial uint WlanDisconnect(SafeWlanHandle hClientHandle, in Guid pInterfaceGuid, nint pReserved);

    [LibraryImport(Dll)]
    public static partial uint WlanRegisterNotification(
        SafeWlanHandle hClientHandle, uint dwNotifSource, int bIgnoreDuplicate, WlanNotificationCallback funcCallback, nint pCallbackContext, nint pReserved, nint pdwPrevNotifSource);

    [LibraryImport(Dll)]
    public static partial uint WlanReasonCodeToString(uint dwReasonCode, uint dwBufferSize, char* pStringBuffer, nint pReserved);
}

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
internal unsafe delegate void WlanNotificationCallback(WLAN_NOTIFICATION_DATA* data, nint context);

internal sealed class SafeWlanHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeWlanHandle()
        : base(ownsHandle: true)
    {
    }

    protected override bool ReleaseHandle() => WlanApi.WlanCloseHandle(handle, 0) == 0;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct DOT11_SSID
{
    public uint uSSIDLength;
    public fixed byte ucSSID[32];
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WLAN_INTERFACE_INFO
{
    public Guid InterfaceGuid;
    public fixed char strInterfaceDescription[256];
    public int isState;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WLAN_INTERFACE_INFO_LIST
{
    public uint dwNumberOfItems;
    public uint dwIndex;
    public WLAN_INTERFACE_INFO InterfaceInfo;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WLAN_BSS_ENTRY
{
    public DOT11_SSID dot11Ssid;
    public uint uPhyId;
    public fixed byte dot11Bssid[6];
    public int dot11BssType;
    public int dot11BssPhyType;
    public int lRssi;
    public uint uLinkQuality;
    public byte bInRegDomain;
    public ushort usBeaconPeriod;
    public ulong ullTimestamp;
    public ulong ullHostTimestamp;
    public ushort usCapabilityInformation;
    public uint ulChCenterFrequency;
    public uint uRateSetLength;
    public fixed ushort usRateSet[126];
    public uint ulIeOffset;
    public uint ulIeSize;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WLAN_BSS_LIST
{
    public uint dwTotalSize;
    public uint dwNumberOfItems;
    public WLAN_BSS_ENTRY wlanBssEntries;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WLAN_AVAILABLE_NETWORK
{
    public fixed char strProfileName[256];
    public DOT11_SSID dot11Ssid;
    public int dot11BssType;
    public uint uNumberOfBssids;
    public int bNetworkConnectable;
    public uint wlanNotConnectableReason;
    public uint uNumberOfPhyTypes;
    public fixed int dot11PhyTypes[8];
    public int bMorePhyTypes;
    public uint wlanSignalQuality;
    public int bSecurityEnabled;
    public uint dot11DefaultAuthAlgorithm;
    public uint dot11DefaultCipherAlgorithm;
    public uint dwFlags;
    public uint dwReserved;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WLAN_AVAILABLE_NETWORK_LIST
{
    public uint dwNumberOfItems;
    public uint dwIndex;
    public WLAN_AVAILABLE_NETWORK Network;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WLAN_CONNECTION_ATTRIBUTES
{
    public int isState;
    public int wlanConnectionMode;
    public fixed char strProfileName[256];

    // WLAN_ASSOCIATION_ATTRIBUTES
    public DOT11_SSID dot11Ssid;
    public int dot11BssType;
    public fixed byte dot11Bssid[6];
    public int dot11PhyType;
    public uint uDot11PhyIndex;
    public uint wlanSignalQuality;
    public uint ulRxRate;
    public uint ulTxRate;

    // WLAN_SECURITY_ATTRIBUTES
    public int bSecurityEnabled;
    public int bOneXEnabled;
    public uint dot11AuthAlgorithm;
    public uint dot11CipherAlgorithm;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WLAN_PROFILE_INFO
{
    public fixed char strProfileName[256];
    public uint dwFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WLAN_PROFILE_INFO_LIST
{
    public uint dwNumberOfItems;
    public uint dwIndex;
    public WLAN_PROFILE_INFO ProfileInfo;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WLAN_CONNECTION_PARAMETERS
{
    public int wlanConnectionMode;
    public char* strProfile;
    public DOT11_SSID* pDot11Ssid;
    public void* pDesiredBssidList;
    public int dot11BssType;
    public uint dwFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WLAN_NOTIFICATION_DATA
{
    public uint NotificationSource;
    public uint NotificationCode;
    public Guid InterfaceGuid;
    public uint dwDataSize;
    public void* pData;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WLAN_CONNECTION_NOTIFICATION_DATA
{
    public int wlanConnectionMode;
    public fixed char strProfileName[256];
    public DOT11_SSID dot11Ssid;
    public int dot11BssType;
    public int bSecurityEnabled;
    public uint wlanReasonCode;
    public uint dwFlags;
    public char strProfileXml;
}
