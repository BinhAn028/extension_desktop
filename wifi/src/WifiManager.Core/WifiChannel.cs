namespace WifiManager.Core;

public enum WifiBand
{
    Band24,
    Band5,
    Band6,
}

/// <summary>Quy đổi giữa số kênh và tần số trung tâm (MHz).</summary>
public static class WifiChannel
{
    public static WifiBand BandOf(int mhz) => mhz switch
    {
        < 3000 => WifiBand.Band24,
        < 5925 => WifiBand.Band5,
        _ => WifiBand.Band6,
    };

    /// <summary>Số kênh, hoặc 0 nếu tần số không thuộc băng tần Wi-Fi nào.</summary>
    public static int FromMhz(int mhz) => mhz switch
    {
        < 2412 => 0,
        2484 => 14,
        < 3000 => (mhz - 2407) / 5,
        < 5925 => (mhz - 5000) / 5,
        5935 => 2,
        _ => (mhz - 5950) / 5,
    };

    public static int ToMhz(WifiBand band, int channel) => (band, channel) switch
    {
        (WifiBand.Band24, 14) => 2484,
        (WifiBand.Band24, _) => 2407 + (5 * channel),
        (WifiBand.Band5, _) => 5000 + (5 * channel),
        (_, 2) => 5935,
        _ => 5950 + (5 * channel),
    };

    public static string ToLabel(this WifiBand band) => band switch
    {
        WifiBand.Band24 => "2,4 GHz",
        WifiBand.Band5 => "5 GHz",
        _ => "6 GHz",
    };
}
