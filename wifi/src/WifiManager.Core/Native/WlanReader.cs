namespace WifiManager.Core.Native;

/// <summary>Chuyển các struct Windows trả về thành model của ứng dụng. Không gọi API nên kiểm thử được trên mọi hệ điều hành.</summary>
internal static unsafe class WlanReader
{
    private const int NameLength = 256;
    private const uint CipherNone = 0;
    private const uint CipherTkip = 2;
    private const uint CipherCcmp = 4;

    public static IReadOnlyList<WlanInterface> ReadInterfaces(WLAN_INTERFACE_INFO_LIST* list)
    {
        var result = new List<WlanInterface>();
        for (var i = 0; i < list->dwNumberOfItems; i++)
        {
            var item = &list->InterfaceInfo + i;
            result.Add(new WlanInterface(
                item->InterfaceGuid, ReadText(item->strInterfaceDescription), item->isState == WlanApi.WLAN_INTERFACE_STATE_CONNECTED));
        }

        return result;
    }

    public static IReadOnlyList<AccessPoint> ReadAccessPoints(WLAN_BSS_LIST* bssList, WLAN_AVAILABLE_NETWORK_LIST* networkList)
    {
        var networks = ReadNetworks(networkList);
        var result = new List<AccessPoint>();
        for (var i = 0; i < bssList->dwNumberOfItems; i++)
        {
            var entry = &bssList->wlanBssEntries + i;
            var ssid = ReadSsid(&entry->dot11Ssid);
            var mhz = (int)(entry->ulChCenterFrequency / 1000);
            var elements = ReadElements(bssList, entry);
            var beacon = BeaconParser.Parse(elements, privacy: (entry->usCapabilityInformation & 0x10) != 0, mhz);
            var known = networks.TryGetValue(ssid, out var network);
            if (known && elements.IsEmpty)
            {
                beacon = beacon with { Security = ToSecurity(network.Auth, network.Cipher) };
            }

            result.Add(new AccessPoint
            {
                Ssid = ssid,
                Bssid = ReadBssid(entry->dot11Bssid),
                RssiDbm = ToDbm(entry->lRssi, entry->uLinkQuality),
                FrequencyMhz = mhz,
                Beacon = beacon,
                ProfileName = known ? network.Profile : null,
                ConnectAs = known ? ToProfileSecurity(network.Auth, network.Cipher, beacon.Security) : null,
            });
        }

        return result;
    }

    public static WifiConnection ReadConnection(WLAN_CONNECTION_ATTRIBUTES* attributes, int? rssiDbm) => new(
        ReadText(attributes->strProfileName),
        ReadSsid(&attributes->dot11Ssid),
        ReadBssid(attributes->dot11Bssid),
        ToSecurity(attributes->dot11AuthAlgorithm, attributes->dot11CipherAlgorithm),
        ToDbm(rssiDbm, attributes->wlanSignalQuality),
        attributes->ulRxRate / 1000.0,
        attributes->ulTxRate / 1000.0);

    public static IReadOnlyList<(string Name, ProfileScope Scope)> ReadProfiles(WLAN_PROFILE_INFO_LIST* list)
    {
        var result = new List<(string, ProfileScope)>();
        for (var i = 0; i < list->dwNumberOfItems; i++)
        {
            var item = &list->ProfileInfo + i;
            result.Add((ReadText(item->strProfileName), ToScope(item->dwFlags)));
        }

        return result;
    }

    public static WlanNotification ReadNotification(WLAN_NOTIFICATION_DATA* data)
    {
        var kind = data->NotificationCode switch
        {
            7 or 8 => WlanEvent.ScanFinished,
            10 => WlanEvent.ConnectionCompleted,
            11 => WlanEvent.ConnectionAttemptFailed,
            13 or 14 => WlanEvent.InterfacesChanged,
            15 or 16 => WlanEvent.ProfilesChanged,
            21 => WlanEvent.Disconnected,
            _ => WlanEvent.Other,
        };

        // Phần cuối của struct (strProfileXml) có độ dài thay đổi nên không tính vào kích thước tối thiểu.
        var hasConnectionData = kind is WlanEvent.ConnectionCompleted or WlanEvent.ConnectionAttemptFailed or WlanEvent.Disconnected
            && data->pData != null && data->dwDataSize >= sizeof(WLAN_CONNECTION_NOTIFICATION_DATA) - sizeof(int);
        if (!hasConnectionData)
        {
            return new WlanNotification(kind, data->InterfaceGuid);
        }

        var connection = (WLAN_CONNECTION_NOTIFICATION_DATA*)data->pData;
        return new WlanNotification(kind, data->InterfaceGuid, ReadText(connection->strProfileName), connection->wlanReasonCode);
    }

    public static ProfileScope ToScope(uint flags) =>
        (flags & WlanApi.WLAN_PROFILE_GROUP_POLICY) != 0 ? ProfileScope.GroupPolicy
        : (flags & WlanApi.WLAN_PROFILE_USER) != 0 ? ProfileScope.CurrentUser
        : ProfileScope.AllUsers;

    /// <summary>Windows liệt kê theo SSID, và có thể liệt kê hai lần: một mục có profile, một mục không.</summary>
    private static Dictionary<Ssid, (string? Profile, uint Auth, uint Cipher, int Rank)> ReadNetworks(WLAN_AVAILABLE_NETWORK_LIST* list)
    {
        var result = new Dictionary<Ssid, (string? Profile, uint Auth, uint Cipher, int Rank)>();
        for (var i = 0; i < list->dwNumberOfItems; i++)
        {
            var item = &list->Network + i;
            var profile = ReadText(item->strProfileName);
            var rank = (item->dwFlags & WlanApi.WLAN_AVAILABLE_NETWORK_CONNECTED) != 0 ? 2 : profile.Length > 0 ? 1 : 0;
            var ssid = ReadSsid(&item->dot11Ssid);
            if (!result.TryGetValue(ssid, out var known) || rank > known.Rank)
            {
                result[ssid] = (profile.Length > 0 ? profile : null, item->dot11DefaultAuthAlgorithm, item->dot11DefaultCipherAlgorithm, rank);
            }
        }

        return result;
    }

    private static ReadOnlySpan<byte> ReadElements(WLAN_BSS_LIST* list, WLAN_BSS_ENTRY* entry)
    {
        var start = (ulong)((byte*)entry - (byte*)list) + entry->ulIeOffset;
        return start + entry->ulIeSize <= list->dwTotalSize
            ? new ReadOnlySpan<byte>((byte*)list + start, (int)entry->ulIeSize)
            : [];
    }

    private static string ReadText(char* text)
    {
        var span = new ReadOnlySpan<char>(text, NameLength);
        var end = span.IndexOf('\0');
        return new string(end < 0 ? span : span[..end]);
    }

    private static Ssid ReadSsid(DOT11_SSID* ssid) =>
        Ssid.FromBytes(new ReadOnlySpan<byte>(ssid->ucSSID, (int)Math.Min(ssid->uSSIDLength, 32)));

    private static string ReadBssid(byte* bssid) =>
        string.Join(':', new ReadOnlySpan<byte>(bssid, 6).ToArray().Select(b => b.ToString("X2")));

    /// <summary>Một số driver USB không báo RSSI thật (trả 0), khi đó suy ra từ phần trăm chất lượng.</summary>
    private static int ToDbm(int? rssi, uint quality) => rssi is < 0 and > -120 ? rssi.Value : ((int)Math.Min(quality, 100) / 2) - 100;

    /// <summary>Tham số là DOT11_AUTH_ALGORITHM và DOT11_CIPHER_ALGORITHM.</summary>
    private static WifiSecurity ToSecurity(uint auth, uint cipher) => auth switch
    {
        2 => WifiSecurity.Wep,
        3 => WifiSecurity.WpaEnterprise,
        4 => WifiSecurity.WpaPersonal,
        6 => WifiSecurity.Wpa2Enterprise,
        7 => WifiSecurity.Wpa2Personal,
        8 or 11 => WifiSecurity.Wpa3Enterprise,
        9 => WifiSecurity.Wpa3Personal,
        10 => WifiSecurity.EnhancedOpen,
        _ => cipher == CipherNone ? WifiSecurity.Open : WifiSecurity.Wep,
    };

    private static ProfileSecurity? ToProfileSecurity(uint auth, uint cipher, WifiSecurity advertised) => (auth, cipher) switch
    {
        (1, CipherNone) => new ProfileSecurity("open", "none"),
        (4, CipherTkip or CipherCcmp) => new ProfileSecurity("WPAPSK", cipher == CipherTkip ? "TKIP" : "AES"),
        (7, CipherTkip or CipherCcmp) => new ProfileSecurity("WPA2PSK", cipher == CipherTkip ? "TKIP" : "AES"),
        (9, _) => new ProfileSecurity("WPA3SAE", "AES", TransitionMode: advertised.HasFlag(WifiSecurity.Wpa2Personal)),
        (10, _) => new ProfileSecurity("OWE", "AES"),
        _ => null,
    };
}
