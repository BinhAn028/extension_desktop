namespace WifiManager.Core;

public sealed record WlanInterface(Guid Id, string Description, bool IsConnected);

/// <summary>Một điểm phát (BSS) nhìn thấy trong lần quét gần nhất.</summary>
public sealed record AccessPoint
{
    public required Ssid Ssid { get; init; }

    public required string Bssid { get; init; }

    public required int RssiDbm { get; init; }

    /// <summary>Tần số trung tâm của kênh chính 20 MHz.</summary>
    public required int FrequencyMhz { get; init; }

    public required BeaconInfo Beacon { get; init; }

    /// <summary>Tên profile đã lưu khớp với mạng này; null nếu chưa lưu.</summary>
    public string? ProfileName { get; init; }

    /// <summary>Kiểu bảo mật Windows chọn cho card mạng này; null nếu ứng dụng không tạo được profile (doanh nghiệp, WEP).</summary>
    public ProfileSecurity? ConnectAs { get; init; }

    public WifiBand Band => WifiChannel.BandOf(FrequencyMhz);

    public int Channel => WifiChannel.FromMhz(FrequencyMhz);

    public string Standard => (Beacon.Generation, Band) switch
    {
        (7, _) => "Wi-Fi 7 (be)",
        (6, WifiBand.Band6) => "Wi-Fi 6E (ax)",
        (6, _) => "Wi-Fi 6 (ax)",
        (5, _) => "Wi-Fi 5 (ac)",
        (4, _) => "Wi-Fi 4 (n)",
        (_, WifiBand.Band24) => "802.11b/g",
        _ => "802.11a",
    };
}

/// <summary>Kết nối hiện tại của một card mạng.</summary>
public sealed record WifiConnection(
    string ProfileName,
    Ssid Ssid,
    string Bssid,
    WifiSecurity Security,
    int RssiDbm,
    double ReceiveMbps,
    double TransmitMbps);

public static class Signal
{
    /// <summary>Quy đổi của Microsoft: -100 dBm là 0%, -50 dBm trở lên là 100%.</summary>
    public static int ToPercent(int rssiDbm) => Math.Clamp(2 * (rssiDbm + 100), 0, 100);
}
