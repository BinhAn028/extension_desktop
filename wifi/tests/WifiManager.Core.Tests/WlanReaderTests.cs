using WifiManager.Core;
using WifiManager.Core.Native;

namespace WifiManager.Core.Tests;

/// <summary>Offset trong các test này chép từ Windows.Win32.winmd, không lấy từ struct C# của dự án.</summary>
public unsafe class WlanReaderTests
{
    private const int ListHeader = 8;
    private const int BssSize = 360;
    private const int NetworkSize = 628;
    private const ushort Privacy = 0x10;

    private static readonly Guid Id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private static void WriteBss(
        NativeBuffer buffer, int index, string ssid, byte[] bssid, int rssi, uint quality, uint khz, byte[] ies, int iePosition, ushort capability = Privacy)
    {
        var entry = ListHeader + (index * BssSize);
        buffer.WriteSsid(entry, ssid)
            .Write(entry + 40, bssid)
            .Write(entry + 56, rssi)
            .Write(entry + 60, quality)
            .Write(entry + 88, capability)
            .Write(entry + 92, khz)
            .Write(entry + 352, (uint)(iePosition - entry))
            .Write(entry + 356, (uint)ies.Length)
            .Write(iePosition, ies);
    }

    private static void WriteNetwork(NativeBuffer buffer, int index, string ssid, string profile, uint auth, uint cipher, uint flags = 0)
    {
        var entry = ListHeader + (index * NetworkSize);
        buffer.WriteText(entry, profile)
            .WriteSsid(entry + 512, ssid)
            .Write(entry + 612, auth)
            .Write(entry + 616, cipher)
            .Write(entry + 620, flags);
    }

    private static NativeBuffer BssList(int count, int total) =>
        new NativeBuffer(total).Write(0, (uint)total).Write(4, (uint)count);

    private static NativeBuffer NetworkList(int count) =>
        new NativeBuffer(ListHeader + (Math.Max(count, 1) * NetworkSize)).Write(0, (uint)count);

    private static IReadOnlyList<AccessPoint> Read(NativeBuffer bss, NativeBuffer networks) =>
        WlanReader.ReadAccessPoints((WLAN_BSS_LIST*)bss.Pointer, (WLAN_AVAILABLE_NETWORK_LIST*)networks.Pointer);

    [Fact]
    public void Reads_every_bss_with_its_own_information_elements()
    {
        var transition = Beacon.Rsn([2, 8]);
        byte[] wide = [.. Beacon.Rsn([2]), .. Beacon.VhtCapabilities, .. Beacon.VhtOperation(1, 42, 0)];
        using var bss = BssList(2, 1200);
        WriteBss(bss, 0, "Nhà", [0x10, 0xAA, 0xBB, 0xCC, 0xDD, 0x01], -48, 99, 2437000, transition, 800);
        WriteBss(bss, 1, "Quán", [0x02, 0, 0, 0, 0, 0xFF], -71, 58, 5180000, wide, 1000);
        using var networks = NetworkList(2);
        WriteNetwork(networks, 0, "Nhà", "Nhà cũ", auth: 9, cipher: 4, flags: 3);
        WriteNetwork(networks, 1, "Quán", "", auth: 7, cipher: 4);

        var result = Read(bss, networks);

        Assert.Equal(2, result.Count);
        Assert.Equal(("Nhà", "10:AA:BB:CC:DD:01", -48, 6), (result[0].Ssid.ToString(), result[0].Bssid, result[0].RssiDbm, result[0].Channel));
        Assert.Equal(WifiSecurity.Wpa2Personal | WifiSecurity.Wpa3Personal, result[0].Beacon.Security);
        Assert.Equal("Nhà cũ", result[0].ProfileName);
        Assert.Equal(new ProfileSecurity("WPA3SAE", "AES", TransitionMode: true), result[0].ConnectAs);

        Assert.Equal(("02:00:00:00:00:FF", 36, 80), (result[1].Bssid, result[1].Channel, result[1].Beacon.WidthMhz));
        Assert.Null(result[1].ProfileName);
        Assert.Equal(new ProfileSecurity("WPA2PSK", "AES"), result[1].ConnectAs);
    }

    [Theory]
    [InlineData(1u, 0u, "open", "none")]
    [InlineData(4u, 2u, "WPAPSK", "TKIP")]
    [InlineData(4u, 4u, "WPAPSK", "AES")]
    [InlineData(7u, 2u, "WPA2PSK", "TKIP")]
    [InlineData(10u, 4u, "OWE", "AES")]
    public void Chooses_the_security_windows_selected_for_this_adapter(uint auth, uint cipher, string authentication, string encryption)
    {
        using var bss = BssList(1, 800);
        WriteBss(bss, 0, "A", new byte[6], -60, 80, 2412000, [], 400, capability: 0);
        using var networks = NetworkList(1);
        WriteNetwork(networks, 0, "A", "", auth, cipher);

        Assert.Equal(new ProfileSecurity(authentication, encryption), Read(bss, networks).Single().ConnectAs);
    }

    [Theory]
    [InlineData(1u, 257u)] // WEP
    [InlineData(2u, 257u)] // WEP khóa chung
    [InlineData(6u, 4u)] // WPA2-Enterprise
    [InlineData(8u, 9u)] // WPA3-Enterprise 192 bit
    public void Networks_the_app_cannot_join_have_no_profile_security(uint auth, uint cipher)
    {
        using var bss = BssList(1, 800);
        WriteBss(bss, 0, "A", new byte[6], -60, 80, 2412000, [], 400);
        using var networks = NetworkList(1);
        WriteNetwork(networks, 0, "A", "", auth, cipher);

        Assert.Null(Read(bss, networks).Single().ConnectAs);
    }

    [Fact]
    public void Prefers_the_entry_that_has_a_saved_profile_when_windows_lists_a_network_twice()
    {
        using var bss = BssList(1, 800);
        WriteBss(bss, 0, "A", new byte[6], -60, 80, 2412000, Beacon.Rsn([2]), 400);
        using var networks = NetworkList(2);
        WriteNetwork(networks, 0, "A", "", 7, 4);
        WriteNetwork(networks, 1, "A", "A 2", 7, 4, flags: 2);

        Assert.Equal("A 2", Read(bss, networks).Single().ProfileName);
    }

    [Fact]
    public void Uses_windows_view_of_security_when_the_driver_omits_information_elements()
    {
        using var bss = BssList(1, 800);
        WriteBss(bss, 0, "A", new byte[6], -60, 80, 2412000, [], 400);
        using var networks = NetworkList(1);
        WriteNetwork(networks, 0, "A", "", auth: 7, cipher: 4);

        Assert.Equal(WifiSecurity.Wpa2Personal, Read(bss, networks).Single().Beacon.Security);
    }

    [Fact]
    public void Derives_signal_from_quality_when_the_driver_reports_no_rssi()
    {
        using var bss = BssList(1, 800);
        WriteBss(bss, 0, "A", new byte[6], rssi: 0, quality: 60, 2412000, [], 400);
        using var networks = NetworkList(0);

        Assert.Equal(-70, Read(bss, networks).Single().RssiDbm);
    }

    [Fact]
    public void Ignores_information_elements_that_point_outside_the_buffer()
    {
        using var bss = BssList(1, 800);
        WriteBss(bss, 0, "A", new byte[6], -60, 80, 2412000, [], 400, capability: 0);
        bss.Write(ListHeader + 356, 0x7FFFFFFFu);
        using var networks = NetworkList(0);

        Assert.Equal(WifiSecurity.Open, Read(bss, networks).Single().Beacon.Security);
    }

    [Fact]
    public void Reads_interfaces()
    {
        using var buffer = new NativeBuffer(ListHeader + (2 * 532)).Write(0, 2u)
            .Write(ListHeader, Id).WriteText(ListHeader + 16, "Intel(R) Wi-Fi 6E AX211").Write(ListHeader + 528, 1)
            .Write(ListHeader + 532, Guid.Empty).WriteText(ListHeader + 532 + 16, "USB").Write(ListHeader + 532 + 528, 4);

        Assert.Equal(
            [new WlanInterface(Id, "Intel(R) Wi-Fi 6E AX211", true), new WlanInterface(Guid.Empty, "USB", false)],
            WlanReader.ReadInterfaces((WLAN_INTERFACE_INFO_LIST*)buffer.Pointer));
    }

    [Theory]
    [InlineData(-52, -52)]
    [InlineData(null, -60)]
    [InlineData(0, -60)] // Driver trả 0 nghĩa là không đo được, không phải sóng cực mạnh.
    public void Reads_the_current_connection(int? rssi, int expectedRssi)
    {
        using var buffer = new NativeBuffer(604)
            .WriteText(8, "Nhà cũ")
            .WriteSsid(520, "Nhà")
            .Write(560, [0x10, 0xAA, 0xBB, 0xCC, 0xDD, 0x01])
            .Write(576, 80u)
            .Write(580, 866_700u)
            .Write(584, 780_000u)
            .Write(588, 1)
            .Write(596, 7u)
            .Write(600, 4u);

        Assert.Equal(
            new WifiConnection("Nhà cũ", Ssid.FromText("Nhà"), "10:AA:BB:CC:DD:01", WifiSecurity.Wpa2Personal, expectedRssi, 866.7, 780),
            WlanReader.ReadConnection((WLAN_CONNECTION_ATTRIBUTES*)buffer.Pointer, rssi));
    }

    [Fact]
    public void Reads_profiles_in_priority_order_with_their_scope()
    {
        using var buffer = new NativeBuffer(ListHeader + (3 * 516)).Write(0, 3u)
            .WriteText(ListHeader, "Nhà")
            .WriteText(ListHeader + 516, "Công ty").Write(ListHeader + 516 + 512, 1u)
            .WriteText(ListHeader + 1032, "Riêng").Write(ListHeader + 1032 + 512, 2u);

        Assert.Equal(
            [("Nhà", ProfileScope.AllUsers), ("Công ty", ProfileScope.GroupPolicy), ("Riêng", ProfileScope.CurrentUser)],
            WlanReader.ReadProfiles((WLAN_PROFILE_INFO_LIST*)buffer.Pointer));
    }

    [Theory]
    [InlineData(10u, WlanEvent.ConnectionCompleted)]
    [InlineData(11u, WlanEvent.ConnectionAttemptFailed)]
    [InlineData(21u, WlanEvent.Disconnected)]
    public void Reads_connection_notifications(uint code, WlanEvent expected)
    {
        using var data = new NativeBuffer(572).WriteText(4, "Nhà").Write(560, 0x48014u);
        using var buffer = Notification(code, data, 572);

        Assert.Equal(
            new WlanNotification(expected, Id, "Nhà", 0x48014),
            WlanReader.ReadNotification((WLAN_NOTIFICATION_DATA*)buffer.Pointer));
    }

    [Theory]
    [InlineData(7u, WlanEvent.ScanFinished)]
    [InlineData(8u, WlanEvent.ScanFinished)]
    [InlineData(10u, WlanEvent.ConnectionCompleted)]
    [InlineData(13u, WlanEvent.InterfacesChanged)]
    [InlineData(14u, WlanEvent.InterfacesChanged)]
    [InlineData(15u, WlanEvent.ProfilesChanged)]
    [InlineData(26u, WlanEvent.Other)]
    public void Reads_notifications_without_connection_data(uint code, WlanEvent expected)
    {
        using var buffer = Notification(code, null, 0);

        Assert.Equal(new WlanNotification(expected, Id), WlanReader.ReadNotification((WLAN_NOTIFICATION_DATA*)buffer.Pointer));
    }

    private static NativeBuffer Notification(uint code, NativeBuffer? data, uint size) =>
        new NativeBuffer(40).Write(0, 8u).Write(4, code).Write(8, Id).Write(24, size).Write(32, (nint)(data is null ? null : data.Pointer));
}
