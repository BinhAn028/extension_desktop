using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Network;

namespace DeviceManager.App.ViewModels;

public sealed class UnavailablePage(MainViewModel main, string title, string reason, string manual) : PageViewModel(main)
{
    public override string Title => title;
    public string Reason => reason;
    public string Manual => manual;
}

public sealed partial class HardwarePage(MainViewModel main) : PageViewModel(main)
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Sources))] private IReadOnlyList<Reading> _readings = [];

    public override string Title => "Phần cứng";
    public string? Sources => Reading.SourcesOf(Readings);
    public override void Opened() { if (Readings.Count == 0) _ = LoadAsync(); }

    [RelayCommand]
    public Task LoadAsync() => Session.RunAsync("Đọc phần cứng", async cancel =>
    {
        if (Session.Device.Fix is { } fix)
        {
            Readings = [new Reading("Kết nối", Session.Device.Permission, Session.Device.IsOffline ? MeasureStatus.Disconnected : MeasureStatus.NeedsPermission, Session.Device.Connection, null, fix)];
            return;
        }
        if (Session.Device.Apple is { } apple)
        {
            Readings = (await Main.Apple.ReadAsync(apple.Udid, cancel)).Readings;
            return;
        }
        if (Session.Device.Android is not { } phone)
        {
            Readings = await Task.Run(Services.Platform.Hardware, cancel);
            return;
        }
        var adb = new Adb(Main.AdbPath ?? throw new IOException("Chưa chọn tệp adb ở trang Điều khiển."));
        var info = await adb.InfoAsync(phone.Serial, cancel);
        var sample = Session.LastSample = await adb.SampleAsync(phone.Serial, cancel);
        Readings = [.. info, .. Describe(sample)];
    });

    private static IEnumerable<Reading> Describe(AndroidSample s)
    {
        yield return Make("Pin", s.BatteryPercent is { } level ? $"{level}%{(s.Charging == true ? ", đang nhận điện" : "")}" : null, "dumpsys battery");
        yield return Make("Nhiệt độ pin", s.BatteryCelsius is { } c ? $"{c:0.0} °C" : null, "dumpsys battery") with { Note = "Đây là nhiệt độ pin, không phải nhiệt độ CPU." };
        yield return Make("Trạng thái nhiệt", s.ThermalStatus is { } t ? AndroidSample.ThermalText(t) : null, "dumpsys thermalservice");
        yield return Make("RAM khả dụng", s.AvailableMemory is { } m ? Display.Bytes(m) : null, "/proc/meminfo");

        Reading Make(string label, string? value, string source) =>
            new(label, value ?? "Điện thoại không công bố", value is null ? MeasureStatus.Unsupported : MeasureStatus.Measured, source, s.Time);
    }
}

public sealed partial class NetworkPage(MainViewModel main) : PageViewModel(main)
{
    [ObservableProperty] private string _target = NetworkCheck.DefaultTarget;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LinkSources))] private IReadOnlyList<Reading> _link = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasReport))] private NetworkReport? _report;
    [ObservableProperty] private string _status = "Chưa chạy.";
    [ObservableProperty] private string? _change;
    [ObservableProperty] private bool _asksSpeed;
    [ObservableProperty] private string _speedStatus = "Chưa đo.";
    [ObservableProperty] private IReadOnlyList<string> _speeds = [];

    public string SpeedCost => $"Lần đo dùng tối đa {Display.Bytes(SpeedTest.DownloadBytes + SpeedTest.UploadBytes)} dữ liệu rỗng trong khoảng 15 giây, qua máy chủ {SpeedTest.Server.Host} của Cloudflare. " +
        "Máy chủ sẽ thấy địa chỉ IP của bạn. Nếu mạng tính tiền theo dung lượng, lần đo này cũng bị tính.";
    public override string Title => "Mạng";
    public string? LinkSources => Reading.SourcesOf(Link);
    public bool HasReport => Report is not null;
    public override void Opened() { if (Link.Count == 0) _ = LoadLinkAsync(); }

    [RelayCommand]
    public Task LoadLinkAsync() => Session.RunAsync("Đọc kết nối", async cancel => Link = await Task.Run<IReadOnlyList<Reading>>(() =>
    {
        const string source = "Hệ điều hành";
        var now = DateTimeOffset.Now;
        if (NetworkCheck.ActiveLink() is not { } link) return [new("Đường truyền", "Không có giao diện nào có tuyến ra ngoài", MeasureStatus.Disconnected, source, now)];
        return
        [
            new("Đường truyền", link.Kind, link.Kind == "Chưa xác định" ? MeasureStatus.Partial : MeasureStatus.Measured, source, now, $"Giao diện: {link.Name}"),
            new("Tốc độ liên kết", link.LinkMbps is { } mbps ? $"{mbps:#,0} Mbps" : "Hệ thống không công bố", link.LinkMbps is null ? MeasureStatus.Unsupported : MeasureStatus.Measured, source, now,
                "Tốc độ giữa máy và thiết bị mạng gần nhất, không phải tốc độ Internet."),
            .. Services.Platform.WifiDetails(link),
        ];
    }, cancel));

    [RelayCommand]
    public Task RunAsync() => Session.RunAsync("Kiểm tra mạng", async cancel =>
    {
        if (!NetworkCheck.TryParseTarget(Target, out var uri)) throw new IOException("Đích kiểm tra phải là địa chỉ https đầy đủ, ví dụ " + NetworkCheck.DefaultTarget);
        var before = Report;
        Status = "Đang kiểm tra…";
        try
        {
            var report = await NetworkCheck.RunAsync(uri, new Progress<string>(step => { if (!cancel.IsCancellationRequested) Status = $"Đang chạy: {step}"; }), cancel);
            Session.Network = Report = report;
            Status = report.Conclusion;
            Change = before is null ? null : before.Target != report.Target ? "Đích đã đổi so với lần trước nên không so sánh."
                : new Comparison("So với lần trước, độ trễ ra ngoài", before.Internet?.Median, report.Internet?.Median, Display.Ms, HigherIsBetter: false).Text +
                  (before.Link?.Id != report.Link?.Id ? " Hai lần dùng đường truyền khác nhau." : "");
        }
        finally
        {
            if (cancel.IsCancellationRequested) Status = "Đã dừng, chưa hoàn tất.";
        }
    });

    [RelayCommand] private void AskSpeed() => AsksSpeed = true;
    [RelayCommand] private void CancelSpeed() => AsksSpeed = false;

    /// <summary>Chỉ chạy sau khi người dùng đã thấy lượng dữ liệu và máy chủ, rồi xác nhận (NET-04).</summary>
    [RelayCommand]
    public Task RunSpeed() => Session.RunAsync("Đo tốc độ mạng", async cancel =>
    {
        (AsksSpeed, Speeds) = (false, []);
        try
        {
            var results = await SpeedTest.RunAsync(SpeedTest.Server, new Progress<string>(step => { if (Speeds.Count == 0 && !cancel.IsCancellationRequested) SpeedStatus = step; }), cancel);
            Speeds = [.. results.Select(r => r.Text)];
            SpeedStatus = $"Đo lúc {DateTime.Now:HH:mm}. Kết quả thay đổi theo giờ và theo thiết bị khác đang dùng mạng.";
        }
        finally
        {
            if (cancel.IsCancellationRequested) SpeedStatus = "Đã dừng, chưa hoàn tất.";
        }
    });
}

public sealed partial class PerformancePage(MainViewModel main) : PageViewModel(main), IMonitorPage
{
    private const int Enough = 10;
    private sealed record Mark(DateTimeOffset Time, int Samples, double? Cpu, double? Available, double? Disk);
    private Mark? _mark;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Sources))] private IReadOnlyList<Reading> _readings = [];
    [ObservableProperty] private string _verdict = "Đang chờ hai lần đọc đầu tiên…";
    [ObservableProperty] private string _pressureText = "";
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private string _markText = "Chưa có mốc.";
    [ObservableProperty] private IReadOnlyList<string> _comparisons = [];

    public override string Title => "Hiệu năng";
    public string? Sources => Reading.SourcesOf(Readings);
    public bool CanMark => Session.Tracker.Continuous >= Enough;

    public void Refresh()
    {
        var samples = Session.Tracker.System;
        if (samples.Count == 0) return;
        var pressure = Pressure.Of(samples);
        (Verdict, PressureText) = (pressure.Verdict, pressure.Numbers);
        var last = samples[^1];
        Readings =
        [
            Row("CPU toàn máy", s => s.Cpu, Display.Percent, "GetSystemTimes"),
            Row("RAM khả dụng", s => s.AvailableMemory, Display.Bytes, "GetPerformanceInfo", $"trên tổng {Display.Bytes(last.TotalMemory)}"),
            Row("Bộ nhớ đã cam kết", s => s.CommitUsed, Display.Bytes, "GetPerformanceInfo", $"giới hạn {Display.Bytes(last.CommitLimit)}"),
            Row("Tệp hoán trang đang dùng", s => s.SwapUsed, Display.Bytes, "NtQuerySystemInformation"),
            Row("Đọc ổ hệ thống", s => s.DiskRead, Display.Rate, "IOCTL_DISK_PERFORMANCE"),
            Row("Ghi ổ hệ thống", s => s.DiskWrite, Display.Rate, "IOCTL_DISK_PERFORMANCE"),
            Row("Thời gian ổ hệ thống bận", s => s.DiskBusy, Display.Percent, "IOCTL_DISK_PERFORMANCE"),
        ];
        SetMarkCommand.NotifyCanExecuteChanged();
        CompareCommand.NotifyCanExecuteChanged();

        Reading Row(string label, Func<SystemSample, double?> value, Func<double?, string> format, string source, string? note = null)
        {
            var values = samples.Select(value).OfType<double>().ToList();
            if (values.Count == 0) return new Reading(label, "Hệ thống không cung cấp", MeasureStatus.Unsupported, source, last.Time);
            var spread = Spread.Of(values);
            return new Reading(label, format(spread.Current), MeasureStatus.Measured, source, last.Time,
                $"Trung vị {format(spread.Median)} · cao nhất {format(spread.Peak)}{(note is null ? "" : " · " + note)}");
        }
    }

    [RelayCommand] private void TogglePause() => IsPaused = !IsPaused;

    private Mark Take()
    {
        var recent = Session.Tracker.System.TakeLast(Enough).ToList();
        return new Mark(recent[^1].Time, recent.Count, Statistics.Median(recent.Select(s => s.Cpu)), Statistics.Median(recent.Select(s => (double)s.AvailableMemory)),
            Statistics.Median(recent.Select(s => s.DiskBusy).OfType<double>()));
    }

    [RelayCommand(CanExecute = nameof(CanMark))]
    private void SetMark()
    {
        _mark = Take();
        MarkText = $"Mốc lúc {_mark.Time:HH:mm:ss}, trung vị của {_mark.Samples} mẫu gần nhất. Sau khi thay đổi, giữ trang này mở khoảng 20 giây rồi bấm So sánh với mốc.";
        Comparisons = [];
        CompareCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Chỉ so khi mọi số đo đều sau mốc, nếu không là đem số cũ so với chính nó.</summary>
    private bool CanCompare => _mark is not null && CanMark && Session.Tracker.System[^Enough].Time > _mark.Time;

    [RelayCommand(CanExecute = nameof(CanCompare))]
    private void Compare()
    {
        var (before, now) = (_mark!, Take());
        Comparisons =
        [
            new Comparison("CPU toàn máy", before.Cpu, now.Cpu, Display.Percent, false).Text,
            new Comparison("RAM khả dụng", before.Available, now.Available, Display.Bytes, true).Text,
            new Comparison("Ổ hệ thống bận", before.Disk, now.Disk, Display.Percent, false).Text,
            "Các số này đổi theo việc bạn đang làm trên máy. Chỉ so sánh khi hai lần đo có cùng ứng dụng đang mở.",
        ];
    }
}
