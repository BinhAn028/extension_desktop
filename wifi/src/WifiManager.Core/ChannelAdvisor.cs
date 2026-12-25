namespace WifiManager.Core;

/// <summary>Một lựa chọn kênh có thể đặt trên router.</summary>
/// <param name="IsDfs">Kênh dùng chung với radar: router phải chờ dò radar và có thể bị buộc đổi kênh.</param>
public sealed record ChannelCandidate(int Channel, int CenterMhz, int WidthMhz, bool IsDfs = false)
{
    internal double Low => CenterMhz - (WidthMhz / 2.0);

    internal double High => CenterMhz + (WidthMhz / 2.0);
}

/// <param name="Load">Mức chiếm dụng: một mạng mạnh phủ kín kênh tính là 1.</param>
/// <param name="RadioCount">Số bộ phát chồng lấn lên kênh.</param>
public sealed record ChannelRating(ChannelCandidate Candidate, double Load, int RadioCount)
{
    private const double DfsPenalty = 0.5;

    /// <summary>Giá trị dùng để xếp hạng; kênh DFS chỉ được chọn khi thật sự vắng hơn.</summary>
    public double Cost => Load + (Candidate.IsDfs ? DfsPenalty : 0);
}

/// <param name="Ratings">Xếp từ tốt nhất đến kém nhất.</param>
/// <param name="Current">Kênh router của bạn đang dùng; null nếu không kết nối ở băng tần này.</param>
public sealed record ChannelAdvice(IReadOnlyList<ChannelRating> Ratings, ChannelRating? Current)
{
    public ChannelRating Best => Ratings[0];

    /// <summary>Chỉ khuyên đổi khi tránh được ít nhất một mạng mạnh, vì đổi kênh làm gián đoạn mọi thiết bị.</summary>
    public bool ShouldChange => Current is not null && Current.Cost - Best.Cost >= 1;
}

/// <summary>Chấm điểm và đề xuất kênh dựa trên các điểm phát nhìn thấy.</summary>
public static class ChannelAdvisor
{
    // 2,4 GHz: chỉ 1, 6, 11 không chồng lấn nhau.
    private static readonly ChannelCandidate[] Band24 = [new(1, 2412, 20), new(6, 2437, 20), new(11, 2462, 20)];

    // 5 GHz: các khối 80 MHz, độ rộng mặc định của phần lớn router Wi-Fi 5/6.
    private static readonly ChannelCandidate[] Band5 =
    [
        new(36, 5210, 80), new(149, 5775, 80),
        new(52, 5290, 80, true), new(100, 5530, 80, true), new(116, 5610, 80, true), new(132, 5690, 80, true),
    ];

    // 6 GHz: khối 80 MHz theo kênh PSC, giới hạn ở 5945-6425 MHz là phần được phép ở mọi khu vực đã mở băng tần này.
    private static readonly ChannelCandidate[] Band6 =
        [.. Enumerable.Range(0, 6).Select(i => new ChannelCandidate(5 + (16 * i), 5985 + (80 * i), 80))];

    /// <param name="connected">Điểm phát đang kết nối; mọi mạng do chính nó phát ra sẽ không bị tính là nhiễu.</param>
    public static ChannelAdvice Analyze(IReadOnlyList<AccessPoint> accessPoints, WifiBand band, AccessPoint? connected)
    {
        var own = connected is null ? default : RadioOf(connected);
        var radios = accessPoints
            .Where(ap => ap.Band == band)
            .GroupBy(RadioOf)
            .Where(group => connected is null || group.Key != own)
            .Select(group => group.MaxBy(ap => ap.RssiDbm)!)
            .ToList();

        var candidates = band switch
        {
            WifiBand.Band24 => Band24,
            WifiBand.Band5 => Band5,
            _ => Band6,
        };

        ChannelRating? current = null;
        if (connected?.Band == band)
        {
            // 5 và 6 GHz so theo cả khối 80 MHz để cùng thước đo với các lựa chọn khác.
            var block = band == WifiBand.Band24
                ? null
                : candidates.FirstOrDefault(c => connected.FrequencyMhz > c.Low && connected.FrequencyMhz < c.High);
            current = Rate(block ?? new ChannelCandidate(connected.Channel, connected.FrequencyMhz, 20), radios);
        }

        return new ChannelAdvice([.. candidates.Select(c => Rate(c, radios)).OrderBy(r => r.Cost)], current);
    }

    private static ChannelRating Rate(ChannelCandidate candidate, List<AccessPoint> radios)
    {
        var loads = radios.Select(ap => Overlap(ap, candidate) * Strength(ap.RssiDbm)).Where(load => load > 0).ToList();
        return new ChannelRating(candidate, loads.Sum(), loads.Count);
    }

    /// <summary>Phần phổ của kênh bị điểm phát này phủ lên, từ 0 đến 1.</summary>
    private static double Overlap(AccessPoint ap, ChannelCandidate candidate)
    {
        var low = ap.Beacon.CenterMhz - (ap.Beacon.WidthMhz / 2.0);
        var high = ap.Beacon.CenterMhz + (ap.Beacon.WidthMhz / 2.0);
        return Math.Max(0, Math.Min(high, candidate.High) - Math.Max(low, candidate.Low)) / candidate.WidthMhz;
    }

    /// <summary>-50 dBm trở lên tính trọn vẹn, từ -95 dBm trở xuống chìm trong nhiễu nền nên bỏ qua.</summary>
    private static double Strength(int rssiDbm) => Math.Clamp((rssiDbm + 95) / 45.0, 0, 1);

    /// <summary>
    /// Các SSID của cùng một bộ phát chỉ khác octet đầu hoặc cuối của BSSID, và luôn chung kênh.
    /// shortcut: đây là quy ước phổ biến của nhà sản xuất chứ không phải chuẩn; router lạ có thể bị đếm thành nhiều bộ phát.
    /// </summary>
    private static (string Device, int Mhz) RadioOf(AccessPoint ap) => (ap.Bssid[3..14], ap.FrequencyMhz);
}
