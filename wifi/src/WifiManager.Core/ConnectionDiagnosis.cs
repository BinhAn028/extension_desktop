namespace WifiManager.Core;

public enum Grade
{
    Poor,
    Fair,
    Good,
    Excellent,
}

/// <param name="PingSent">Có gửi ping tới router ở lần đo này hay không.</param>
/// <param name="LatencyMs">Null khi không gửi hoặc router không trả lời.</param>
public sealed record ConnectionSample(DateTime Time, int RssiDbm, bool PingSent = false, double? LatencyMs = null);

/// <summary>Latency, Jitter, Loss là null khi router không trả lời ping lần nào: khi đó không kết luận được gì.</summary>
public sealed record ConnectionStats(double RssiDbm, double? LatencyMs, double? JitterMs, double? Loss)
{
    public static ConnectionStats From(IReadOnlyList<ConnectionSample> samples)
    {
        var rssi = samples.Average(s => s.RssiDbm);
        var replies = samples.Where(s => s.LatencyMs is not null).Select(s => s.LatencyMs!.Value).ToList();
        if (replies.Count == 0)
        {
            return new ConnectionStats(rssi, null, null, null);
        }

        var changes = replies.Zip(replies.Skip(1), (a, b) => Math.Abs(a - b)).DefaultIfEmpty();
        var loss = 1 - ((double)replies.Count / samples.Count(s => s.PingSent));
        return new ConnectionStats(rssi, replies.Average(), changes.Average(), loss);
    }
}

/// <param name="Grade">Null là gợi ý thêm, không tính vào đánh giá chung.</param>
public sealed record Finding(Grade? Grade, string Title, string Detail);

public sealed record ConnectionReport(Grade Overall, IReadOnlyList<Finding> Findings);

/// <summary>Đánh giá kết nối theo mắt xích yếu nhất và giải thích vì sao.</summary>
public static class ConnectionDiagnosis
{
    public const string SignalTitle = "Tín hiệu";
    public const string LatencyTitle = "Độ trễ";
    public const string LossTitle = "Mất gói";

    private const int UsefulRssi = -70;

    public static ConnectionReport Analyze(
        ConnectionStats stats, AccessPoint? connected, IReadOnlyList<AccessPoint> accessPoints)
    {
        List<Finding> findings = [Signal(stats.RssiDbm)];
        if (stats is { LatencyMs: { } latency, JitterMs: { } jitter, Loss: { } loss })
        {
            findings.Add(Latency(latency, jitter));
            findings.Add(Loss(loss));
        }

        if (connected is not null)
        {
            findings.Add(Interference(connected.Channel, ChannelAdvisor.Analyze(accessPoints, connected.Band, connected)));
            findings.AddRange(Suggestions(connected, accessPoints));
        }

        return new ConnectionReport(findings.Min(f => f.Grade) ?? Grade.Excellent, findings);
    }

    private static Finding Signal(double rssi)
    {
        var grade = AtLeast(rssi, -55, -67, -75);
        return new Finding(grade, SignalTitle, $"{rssi:0} dBm. " + grade switch
        {
            Grade.Excellent => "Rất mạnh, đủ cho mọi nhu cầu.",
            Grade.Good => "Ổn định cho gọi video và xem phim độ phân giải cao.",
            Grade.Fair => "Đủ lướt web nhưng gọi video có thể giật. Hãy lại gần router hoặc dời router ra chỗ thoáng.",
            _ => "Quá yếu, dễ rớt mạng. Hãy lại gần router, hoặc lắp thêm điểm phát/mesh ở khu vực này.",
        });
    }

    private static Finding Latency(double latency, double jitter)
    {
        var grade = (Grade)Math.Min((int)AtMost(latency, 10, 30, 100), (int)AtMost(jitter, 5, 15, 40));
        return new Finding(grade, LatencyTitle, $"Trung bình {latency:0.#} ms tới router, dao động {jitter:0.#} ms. " + (grade >= Grade.Good
            ? "Phản hồi nhanh."
            : "Mạng nội bộ phản hồi chậm hoặc thất thường; kiểm tra thiết bị đang tải nặng và nhiễu kênh."));
    }

    private static Finding Loss(double loss)
    {
        var grade = AtMost(loss, 0, 0.01, 0.05);
        return new Finding(grade, LossTitle, $"{loss:P0} gói tin tới router bị mất. " + (grade >= Grade.Good
            ? "Đường truyền ổn định."
            : "Nguyên nhân thường gặp là sóng yếu, nhiễu kênh hoặc router quá tải."));
    }

    private static Finding Interference(int channel, ChannelAdvice advice)
    {
        var current = advice.Current!;
        var grade = AtMost(current.Load, 0.5, 1.5, 3);
        return new Finding(
            advice.ShouldChange && grade > Grade.Fair ? Grade.Fair : grade,
            "Nhiễu kênh",
            $"Kênh {channel} có {current.RadioCount} bộ phát khác chồng lấn. " + (advice.ShouldChange
                ? $"Nên đổi router sang kênh {advice.Best.Candidate.Channel}."
                : "Không có kênh nào tốt hơn đáng kể."));
    }

    private static IEnumerable<Finding> Suggestions(AccessPoint connected, IReadOnlyList<AccessPoint> accessPoints)
    {
        var faster = accessPoints
            .Where(ap => ap.Ssid == connected.Ssid && ap.Band > connected.Band && ap.RssiDbm >= UsefulRssi)
            .MaxBy(ap => ap.RssiDbm);
        if (connected.Band == WifiBand.Band24 && faster is not null)
        {
            yield return new Finding(null, "Băng tần nhanh hơn",
                $"Mạng này cũng phát ở {faster.Band.ToLabel()} với sóng tốt ({faster.RssiDbm} dBm). Hãy ưu tiên băng tần đó để nhanh và ít nhiễu hơn.");
        }

        if (connected.Beacon.Security.IsWeak())
        {
            yield return new Finding(null, "Bảo mật",
                $"Mạng dùng {connected.Beacon.Security.ToLabel()}, người xung quanh có thể đọc trộm dữ liệu. Nếu là router của bạn, hãy bật WPA2 hoặc WPA3.");
        }
    }

    private static Grade AtLeast(double value, double excellent, double good, double fair) =>
        value >= excellent ? Grade.Excellent : value >= good ? Grade.Good : value >= fair ? Grade.Fair : Grade.Poor;

    private static Grade AtMost(double value, double excellent, double good, double fair) =>
        AtLeast(-value, -excellent, -good, -fair);
}
