using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Network;

namespace DeviceManager.App.ViewModels;

public sealed record Situation(string Text, string Goal, Page Page);

public sealed partial class OverviewPage(MainViewModel main) : PageViewModel(main)
{
    public override string Title => "Tổng quan";
    public string DeviceText => $"{Session.Device.Name}. Kết nối: {Session.Device.Connection}. {Session.Device.Permission}.";
    public bool NeedsAuthorization => Session.Device.Android is { State: not AndroidState.Ready };
    public IReadOnlyList<Situation> Situations { get; } =
    [
        new("Sắp đầy ổ đĩa", "Xem thư mục, loại tệp và tệp lớn nhất", Page.Storage),
        new("Máy chậm hoặc giật", "Xem ứng dụng dùng CPU, RAM kéo dài", Page.Apps),
        new("Tải chậm", "Tách lỗi mạng nội bộ, DNS và kết nối ra ngoài", Page.Network),
        new("Máy nóng, pin tụt nhanh", "Xem nguồn, pin và trạng thái nhiệt", Page.Hardware),
        new("Ứng dụng trên điện thoại bị chậm", "Thao tác từ máy tính và đo cùng lúc", Page.Control),
        new("Muốn biết thay đổi có hiệu quả", "Đặt mốc rồi so sánh trước và sau", Page.Performance),
    ];

    [RelayCommand] private void Go(Situation situation) => Main.Go(situation.Page);
}

public sealed class UnavailablePage(MainViewModel main, string title, string reason, string manual) : PageViewModel(main)
{
    public override string Title => title;
    public string Reason => reason;
    public string Manual => manual;
}

public sealed partial class HardwarePage(MainViewModel main) : PageViewModel(main)
{
    [ObservableProperty] private IReadOnlyList<Reading> _readings = [];

    public override string Title => "Phần cứng";
    public override void Opened() { if (Readings.Count == 0) _ = LoadAsync(); }

    [RelayCommand]
    public Task LoadAsync() => Session.RunAsync("Đọc phần cứng", async cancel =>
    {
        if (Session.Device.Android is not { } phone)
        {
            Readings = await Task.Run(Services.Platform.Hardware, cancel);
            return;
        }
        if (phone.State != AndroidState.Ready || Main.AdbPath is not { } path)
        {
            Readings = [new Reading("Điện thoại", phone.State == AndroidState.Offline ? "Mất kết nối" : "Chưa cho phép máy tính này",
                phone.State == AndroidState.Offline ? MeasureStatus.Disconnected : MeasureStatus.NeedsPermission, "adb", null, "Mở khóa điện thoại, chấp nhận hộp thoại gỡ lỗi USB rồi tìm lại thiết bị.")];
            return;
        }
        var adb = new Adb(path);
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
    [ObservableProperty] private IReadOnlyList<Reading> _link = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasReport))] private NetworkReport? _report;
    [ObservableProperty] private string _status = "Chưa chạy.";
    [ObservableProperty] private string? _change;

    public override string Title => "Mạng";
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
}

public sealed partial class PerformancePage(MainViewModel main) : PageViewModel(main), IMonitorPage
{
    private sealed record Mark(DateTimeOffset Time, int Samples, double? Cpu, double? Available, double? Disk);
    private Mark? _mark;

    [ObservableProperty] private IReadOnlyList<Reading> _readings = [];
    [ObservableProperty] private string _pressureText = "Đang chờ hai lần đọc đầu tiên…";
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private string _markText = "Chưa có mốc.";
    [ObservableProperty] private IReadOnlyList<string> _comparisons = [];

    public override string Title => "Hiệu năng";
    public bool CanMark => Session.Tracker.System.Count >= 10;

    public void Refresh()
    {
        var samples = Session.Tracker.System;
        if (samples.Count == 0) return;
        PressureText = Pressure.Of(samples).Text;
        var last = samples[^1];
        Readings =
        [
            Row("CPU toàn máy", s => s.Cpu, Display.Percent, "GetSystemTimes"),
            Row("RAM khả dụng", s => s.AvailableMemory, Display.Bytes, "GetPerformanceInfo", $"Tổng {Display.Bytes(last.TotalMemory)}. RAM trống thấp chưa đủ để kết luận thiếu RAM."),
            Row("Bộ nhớ đã cam kết", s => s.CommitUsed, Display.Bytes, "GetPerformanceInfo", $"Giới hạn {Display.Bytes(last.CommitLimit)}."),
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
            return new Reading(label, $"{format(spread.Current)} · trung vị {format(spread.Median)} · cao nhất {format(spread.Peak)}", MeasureStatus.Measured, source, last.Time, note);
        }
    }

    [RelayCommand] private void TogglePause() => IsPaused = !IsPaused;

    private Mark Take()
    {
        var recent = Session.Tracker.System.TakeLast(10).ToList();
        return new Mark(recent[^1].Time, recent.Count, Statistics.Median(recent.Select(s => s.Cpu)), Statistics.Median(recent.Select(s => (double)s.AvailableMemory)),
            Statistics.Median(recent.Select(s => s.DiskBusy).OfType<double>()));
    }

    [RelayCommand(CanExecute = nameof(CanMark))]
    private void SetMark()
    {
        _mark = Take();
        MarkText = $"Mốc lúc {_mark.Time:HH:mm:ss}, trung vị của {_mark.Samples} mẫu gần nhất.";
        Comparisons = [];
        CompareCommand.NotifyCanExecuteChanged();
    }

    private bool CanCompare => _mark is not null && CanMark;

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
