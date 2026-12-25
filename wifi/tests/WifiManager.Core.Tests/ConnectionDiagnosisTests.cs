using WifiManager.Core;
using static WifiManager.Core.Tests.TestNetworks;

namespace WifiManager.Core.Tests;

public class ConnectionDiagnosisTests
{
    private static readonly AccessPoint Mine5 = Wide("Nhà", "10:AA:BB:CC:DD:01", 36, 5210);

    private static ConnectionSample[] Pings(params double?[] latencies) =>
        latencies.Select((ms, i) => new ConnectionSample(DateTime.UnixEpoch.AddSeconds(i), -50, true, ms)).ToArray();

    private static ConnectionStats Healthy(double rssi = -50) => new(rssi, 3, 1, 0);

    [Fact]
    public void Computes_latency_jitter_and_loss()
    {
        var stats = ConnectionStats.From(Pings(10, 20, null, 30));

        Assert.Equal((20, 10, 0.25), (stats.LatencyMs, stats.JitterMs, stats.Loss));
    }

    [Fact]
    public void A_router_that_never_answers_ping_is_unknown_not_100_percent_loss()
    {
        var stats = ConnectionStats.From(Pings(null, null, null));

        Assert.Null(stats.Loss);
        Assert.Null(stats.LatencyMs);
    }

    [Fact]
    public void Averages_signal_over_the_samples() =>
        Assert.Equal(-60, ConnectionStats.From([new(DateTime.UnixEpoch, -50), new(DateTime.UnixEpoch, -70)]).RssiDbm);

    [Theory]
    [InlineData(-50, Grade.Excellent)]
    [InlineData(-60, Grade.Good)]
    [InlineData(-70, Grade.Fair)]
    [InlineData(-80, Grade.Poor)]
    public void Grades_signal_strength(double rssi, Grade expected) =>
        Assert.Equal(expected, ConnectionDiagnosis.Analyze(Healthy(rssi), Mine5, [Mine5]).Overall);

    [Fact]
    public void Overall_grade_is_the_weakest_link()
    {
        var report = ConnectionDiagnosis.Analyze(new ConnectionStats(-45, 4, 1, Loss: 0.2), Mine5, [Mine5]);

        Assert.Equal(Grade.Poor, report.Overall);
        Assert.Contains(report.Findings, f => f is { Grade: Grade.Poor, Title: "Mất gói" });
        Assert.Contains(report.Findings, f => f is { Grade: Grade.Excellent, Title: "Tín hiệu" });
    }

    [Fact]
    public void Says_nothing_about_latency_when_it_was_not_measured()
    {
        var report = ConnectionDiagnosis.Analyze(new ConnectionStats(-50, null, null, null), Mine5, [Mine5]);

        Assert.DoesNotContain(report.Findings, f => f.Title is "Độ trễ" or "Mất gói");
        Assert.Equal(Grade.Excellent, report.Overall);
    }

    [Fact]
    public void Names_the_channel_to_switch_to_when_the_current_one_is_crowded()
    {
        var mine = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);
        AccessPoint[] seen = [mine, .. Enumerable.Range(1, 5).Select(i => Ap($"N{i}", $"02:00:00:00:0{i}:00", 6))];

        var finding = ConnectionDiagnosis.Analyze(Healthy(), mine, seen).Findings.Single(f => f.Title == "Nhiễu kênh");

        Assert.Equal(Grade.Poor, finding.Grade);
        Assert.Contains("kênh 1", finding.Detail);
    }

    [Fact]
    public void Never_calls_a_channel_good_while_advising_to_leave_it()
    {
        var mine = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);

        var finding = ConnectionDiagnosis.Analyze(Healthy(), mine, [mine, Ap("A", "02:00:00:00:01:00", 6)])
            .Findings.Single(f => f.Title == "Nhiễu kênh");

        Assert.Contains("Nên đổi", finding.Detail);
        Assert.Equal(Grade.Fair, finding.Grade);
    }

    [Fact]
    public void Names_the_channel_actually_in_use_on_5_ghz()
    {
        var mine = Wide("Nhà", "10:AA:BB:CC:DD:01", 44, 5210);

        Assert.StartsWith("Kênh 44 ", ConnectionDiagnosis.Analyze(Healthy(), mine, [mine]).Findings.Single(f => f.Title == "Nhiễu kênh").Detail);
    }

    [Fact]
    public void Suggests_the_faster_band_of_the_same_network_without_lowering_the_grade()
    {
        var mine = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);

        var report = ConnectionDiagnosis.Analyze(Healthy(), mine, [mine, Mine5]);

        Assert.Contains(report.Findings, f => f.Grade is null && f.Detail.Contains("5 GHz"));
        Assert.Equal(Grade.Excellent, report.Overall);
    }

    [Fact]
    public void Does_not_suggest_a_faster_band_that_is_too_weak_to_help()
    {
        var mine = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);

        var report = ConnectionDiagnosis.Analyze(Healthy(), mine, [mine, Mine5 with { RssiDbm = -80 }]);

        Assert.DoesNotContain(report.Findings, f => f.Grade is null);
    }

    [Fact]
    public void Warns_about_weak_encryption()
    {
        var mine = Ap("Cà phê", "10:AA:BB:CC:DD:01", 6, security: WifiSecurity.Open);

        Assert.Contains(ConnectionDiagnosis.Analyze(Healthy(), mine, [mine]).Findings, f => f.Title == "Bảo mật");
    }
}
