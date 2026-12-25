using WifiManager.Core;

namespace WifiManager.Core.Tests;

public class BeaconParserTests
{
    private const int Channel6 = 2437;
    private const int Channel36 = 5180;

    private static BeaconInfo Parse(int mhz, bool privacy, params byte[][] elements) =>
        BeaconParser.Parse(elements.SelectMany(e => e).ToArray(), privacy, mhz);

    public static TheoryData<byte[], WifiSecurity> RsnCases => new()
    {
        { [2], WifiSecurity.Wpa2Personal },
        { [4, 6], WifiSecurity.Wpa2Personal },
        { [8], WifiSecurity.Wpa3Personal },
        { [24], WifiSecurity.Wpa3Personal },
        { [2, 8], WifiSecurity.Wpa2Personal | WifiSecurity.Wpa3Personal },
        { [1], WifiSecurity.Wpa2Enterprise },
        { [12], WifiSecurity.Wpa3Enterprise },
        { [18], WifiSecurity.EnhancedOpen },
    };

    [Theory]
    [MemberData(nameof(RsnCases))]
    public void Classifies_security_from_rsn_key_management(byte[] akms, WifiSecurity expected) =>
        Assert.Equal(expected, Parse(Channel6, true, Beacon.Rsn(akms)).Security);

    [Fact]
    public void Sha256_enterprise_with_mandatory_frame_protection_is_wpa3_enterprise() =>
        Assert.Equal(WifiSecurity.Wpa3Enterprise, Parse(Channel6, true, Beacon.Rsn([5], capabilities: 0xC0)).Security);

    [Fact]
    public void Sha256_enterprise_without_mandatory_frame_protection_is_wpa2_enterprise() =>
        Assert.Equal(WifiSecurity.Wpa2Enterprise, Parse(Channel6, true, Beacon.Rsn([5], capabilities: 0x80)).Security);

    [Fact]
    public void Combines_wpa_and_wpa2_in_mixed_mode() =>
        Assert.Equal(
            WifiSecurity.WpaPersonal | WifiSecurity.Wpa2Personal,
            Parse(Channel6, true, Beacon.Rsn([2]), Beacon.Wpa(2)).Security);

    [Fact]
    public void Privacy_bit_without_wpa_or_rsn_means_wep() =>
        Assert.Equal(WifiSecurity.Wep, Parse(Channel6, true).Security);

    [Fact]
    public void No_privacy_bit_means_open() =>
        Assert.Equal(WifiSecurity.Open, Parse(Channel6, false, Beacon.HtCapabilities).Security);

    [Fact]
    public void Legacy_network_is_20_mhz_and_has_no_generation()
    {
        var info = Parse(Channel6, false);

        Assert.Equal((0, 20, Channel6), (info.Generation, info.WidthMhz, info.CenterMhz));
    }

    [Theory]
    [InlineData(1, 2447)]
    [InlineData(3, 2427)]
    public void Wifi4_40_mhz_shifts_the_center_toward_the_secondary_channel(byte secondary, int center)
    {
        var info = Parse(Channel6, false, Beacon.HtCapabilities, Beacon.HtOperation(6, secondary));

        Assert.Equal((4, 40, center), (info.Generation, info.WidthMhz, info.CenterMhz));
    }

    [Theory]
    [InlineData(1, 42, 0, 80, 5210)]
    [InlineData(1, 42, 50, 160, 5250)]
    [InlineData(1, 42, 155, 80, 5210)]
    [InlineData(2, 50, 0, 160, 5250)]
    public void Wifi5_reads_width_and_center_from_vht_operation(byte width, byte seg0, byte seg1, int expected, int center)
    {
        var info = Parse(Channel36, true,
            Beacon.HtCapabilities, Beacon.HtOperation(36, 1), Beacon.VhtCapabilities, Beacon.VhtOperation(width, seg0, seg1));

        Assert.Equal((5, expected, center), (info.Generation, info.WidthMhz, info.CenterMhz));
    }

    [Theory]
    [InlineData(2, 39, 0, 80, 6145)]
    [InlineData(3, 39, 47, 160, 6185)]
    public void Wifi6e_reads_width_and_center_from_he_operation(byte width, byte seg0, byte seg1, int expected, int center)
    {
        var info = Parse(6135, true, Beacon.HeCapabilities, Beacon.HeOperation6Ghz(37, width, seg0, seg1));

        Assert.Equal((6, expected, center), (info.Generation, info.WidthMhz, info.CenterMhz));
    }

    [Fact]
    public void Wifi7_reads_320_mhz_from_eht_operation()
    {
        var info = Parse(6135, true,
            Beacon.HeCapabilities, Beacon.HeOperation6Ghz(37, 3, 39, 47), Beacon.EhtOperation(4, 47, 31), Beacon.EhtCapabilities);

        Assert.Equal((7, 320, 6105), (info.Generation, info.WidthMhz, info.CenterMhz));
    }

    [Fact]
    public void Ignores_vht_capabilities_on_2_4_ghz_because_wifi5_does_not_exist_there() =>
        Assert.Equal(4, Parse(Channel6, true, Beacon.HtCapabilities, Beacon.VhtCapabilities).Generation);

    [Fact]
    public void Ignores_an_advertised_center_that_does_not_cover_the_primary_channel()
    {
        var info = Parse(Channel36, true, Beacon.VhtCapabilities, Beacon.VhtOperation(1, 155, 0));

        Assert.Equal((20, Channel36), (info.WidthMhz, info.CenterMhz));
    }

    [Fact]
    public void Reads_station_count_and_channel_utilization()
    {
        var info = Parse(Channel6, false, Beacon.BssLoad(300, 51));

        Assert.Equal(300, info.StationCount);
        Assert.Equal(0.2, info.Utilization!.Value, 3);
    }

    [Fact]
    public void Truncated_elements_never_throw()
    {
        byte[][] elements =
        [
            Beacon.BssLoad(3, 9), Beacon.HtCapabilities, Beacon.Rsn([2, 8]), Beacon.HtOperation(36, 1), Beacon.VhtOperation(1, 42, 0),
            Beacon.Wpa(2), Beacon.HeOperation6Ghz(37, 3, 39, 47), Beacon.EhtOperation(4, 47, 31),
        ];

        // Cắt cụt phần thân nhưng giữ độ dài khai báo hợp lệ, rồi cắt cụt cả chuỗi.
        foreach (var element in elements)
        {
            for (var length = 0; length < element.Length - 2; length++)
            {
                Parse(Channel36, true, [element[0], (byte)length, .. element.AsSpan(2, length)]);
                Parse(Channel36, true, element[..(length + 2)]);
            }
        }
    }

    [Fact]
    public void Random_bytes_never_throw()
    {
        var random = new Random(20261225);
        var buffer = new byte[300];
        for (var i = 0; i < 20_000; i++)
        {
            random.NextBytes(buffer);
            var info = BeaconParser.Parse(buffer.AsSpan(0, random.Next(buffer.Length)), privacy: true, Channel36);
            Assert.InRange(info.WidthMhz, 20, 320);
        }
    }
}
