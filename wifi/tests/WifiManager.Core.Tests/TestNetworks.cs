using WifiManager.Core;

namespace WifiManager.Core.Tests;

internal static class TestNetworks
{
    public static AccessPoint Ap(
        string ssid, string bssid, int channel, int rssi = -50, int width = 20, WifiBand band = WifiBand.Band24, int? center = null,
        WifiSecurity security = WifiSecurity.Wpa2Personal, string? profile = null, int generation = 6)
    {
        var mhz = WifiChannel.ToMhz(band, channel);
        return new AccessPoint
        {
            Ssid = Ssid.FromText(ssid),
            Bssid = bssid,
            RssiDbm = rssi,
            FrequencyMhz = mhz,
            Beacon = new BeaconInfo(security, generation, width, center ?? mhz),
            ProfileName = profile,
            ConnectAs = security switch
            {
                WifiSecurity.Open => new ProfileSecurity("open", "none"),
                WifiSecurity.Wpa2Personal => new ProfileSecurity("WPA2PSK", "AES"),
                _ => null,
            },
        };
    }

    /// <summary>Điểm phát 80 MHz ở băng tần 5 GHz.</summary>
    public static AccessPoint Wide(string ssid, string bssid, int channel, int centerMhz, int rssi = -50) =>
        Ap(ssid, bssid, channel, rssi, 80, WifiBand.Band5, centerMhz);
}
