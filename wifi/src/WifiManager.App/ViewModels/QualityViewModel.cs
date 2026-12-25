using CommunityToolkit.Mvvm.ComponentModel;
using WifiManager.App.Services;
using WifiManager.Core;

namespace WifiManager.App.ViewModels;

/// <param name="Note">Chữ đi kèm thang điểm: tên mức đánh giá, hoặc thông tin thêm khi không chấm điểm.</param>
public sealed record MetricRow(string Title, string Value, Grade? Grade, string Note);

public sealed record FindingRow(string Title, string Detail, string GradeText, Grade? Grade);

public sealed partial class QualityViewModel : PageViewModel
{
    /// <summary>Hai phút, mỗi giây một mẫu.</summary>
    public const int Capacity = 120;

    private readonly WifiMonitor _monitor;
    private readonly ILatencyProbe _probe;
    private readonly Func<AppSettings> _settings;
    private readonly List<ConnectionSample> _samples = [];
    private string? _sampledBssid;
    private bool _sampling;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private string _overallText = "";

    [ObservableProperty]
    private Grade? _overall;

    [ObservableProperty]
    private string _network = "";

    [ObservableProperty]
    private WifiBand _band;

    /// <summary>Câu giải thích yếu tố kéo chất lượng xuống nhiều nhất.</summary>
    [ObservableProperty]
    private string _reason = "";

    [ObservableProperty]
    private IReadOnlyList<MetricRow> _metrics = [];

    [ObservableProperty]
    private IReadOnlyList<double?> _signalValues = [];

    [ObservableProperty]
    private IReadOnlyList<double?> _latencyValues = [];

    [ObservableProperty]
    private IReadOnlyList<FindingRow> _findings = [];

    public QualityViewModel(WifiMonitor monitor, ILatencyProbe probe, Func<AppSettings> settings)
        : base("Chất lượng kết nối", "ChartMultiple24", "Quality", "Đo tín hiệu và độ trễ")
    {
        _monitor = monitor;
        _probe = probe;
        _settings = settings;
    }

    public static string Label(Grade? grade) => grade switch
    {
        Grade.Excellent => "Rất tốt",
        Grade.Good => "Tốt",
        Grade.Fair => "Trung bình",
        Grade.Poor => "Kém",
        _ => "Gợi ý",
    };

    public override Task ActivateAsync() => SampleAsync();

    /// <summary>Lấy một mẫu; được gọi mỗi giây khi trang đang mở.</summary>
    public async Task SampleAsync()
    {
        if (_sampling || _monitor.SelectedInterface is not { } adapter)
        {
            return;
        }

        _sampling = true;
        try
        {
            var connection = await Task.Run(() => _monitor.Client.GetConnection(adapter.Id));
            if (connection is null)
            {
                Reset();
                return;
            }

            // Chuyển mạng hoặc chuyển điểm phát thì số đo cũ không còn ý nghĩa.
            if (connection.Bssid != _sampledBssid)
            {
                _samples.Clear();
                _sampledBssid = connection.Bssid;
            }

            var (sent, latency) = _settings().MeasureLatency ? await _probe.MeasureAsync(adapter.Id) : (false, null);
            _samples.Add(new ConnectionSample(DateTime.Now, connection.RssiDbm, sent, latency));
            if (_samples.Count > Capacity)
            {
                _samples.RemoveAt(0);
            }

            Show(connection);
        }
        catch (WlanException)
        {
            // Lý do cụ thể đã được WifiMonitor báo ở đầu trang.
            Reset();
        }
        finally
        {
            _sampling = false;
        }
    }

    private void Show(WifiConnection connection)
    {
        var accessPoint = _monitor.AccessPoints.FirstOrDefault(ap => ap.Bssid == connection.Bssid);
        var stats = ConnectionStats.From(_samples);
        var report = ConnectionDiagnosis.Analyze(stats, accessPoint, _monitor.AccessPoints);

        IsConnected = true;
        Network = accessPoint is null
            ? connection.Ssid.ToString()
            : $"{connection.Ssid} · {accessPoint.Band.ToLabel()} · kênh {accessPoint.Channel} · {accessPoint.Standard}";
        Band = accessPoint?.Band ?? Band;
        Overall = report.Overall;
        OverallText = Label(report.Overall);
        Reason = report.Findings.Where(f => f.Grade is not null).MinBy(f => f.Grade)!.Detail;

        MetricRow Graded(string title, string? value)
        {
            var grade = report.Findings.FirstOrDefault(f => f.Title == title)?.Grade;
            return new MetricRow(title, value ?? "–", grade, grade is null ? "Chưa đo được" : Label(grade));
        }

        Metrics =
        [
            Graded(ConnectionDiagnosis.SignalTitle, $"{connection.RssiDbm} dBm"),
            Graded(ConnectionDiagnosis.LatencyTitle, stats.LatencyMs is { } latency ? $"{latency:0.#} ms" : null),
            Graded(ConnectionDiagnosis.LossTitle, stats.Loss?.ToString("P0")),
            new MetricRow("Tốc độ liên kết", $"{connection.ReceiveMbps:0} Mbps", null, $"Chiều gửi {connection.TransmitMbps:0} Mbps"),
        ];
        SignalValues = [.. _samples.Select(s => (double?)s.RssiDbm)];
        LatencyValues = [.. _samples.Select(s => s.LatencyMs)];
        Findings = [.. report.Findings.OrderBy(f => f.Grade ?? Grade.Good).Select(f => new FindingRow(f.Title, f.Detail, Label(f.Grade), f.Grade))];
    }

    private void Reset()
    {
        _samples.Clear();
        _sampledBssid = null;
        IsConnected = false;
        SignalValues = LatencyValues = [];
        Findings = [];
    }
}
