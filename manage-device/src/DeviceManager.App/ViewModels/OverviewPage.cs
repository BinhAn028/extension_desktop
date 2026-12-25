using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Apple;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Hardware;
using DeviceManager.Core.Optimize;

namespace DeviceManager.App.ViewModels;

public sealed record Situation(string Text, string Goal, Page Page);

public enum Level { Info, Good, Warn, Bad }

/// <summary>Giữ nguyên đối tượng thẻ và chỉ đổi số, để thẻ không mất con trỏ bàn phím mỗi lần cập nhật.</summary>
public sealed partial class StatusCard(Page page, string title, Action open) : ObservableObject
{
    [ObservableProperty] private string _value = "Chưa có số đo";
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private string? _state;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsGood), nameof(IsWarn), nameof(IsBad))] private Level _level;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasBar))] private double? _percent;

    public Page Page => page;
    public string Title => title;
    public bool HasBar => Percent is not null;
    public bool IsGood => Level == Level.Good;
    public bool IsWarn => Level == Level.Warn;
    public bool IsBad => Level == Level.Bad;
    public string Spoken => string.Join(". ", new[] { $"{Title}: {Value}", State, Detail }.Where(t => !string.IsNullOrEmpty(t)));

    public void Set(string value, string detail, string? state = null, Level level = Level.Info, double? percent = null)
    {
        (Value, Detail, State, Level, Percent) = (value, detail, state, level, percent);
        OnPropertyChanged(nameof(Spoken));
    }

    [RelayCommand] private void Open() => open();
}

public sealed partial class OverviewPage : PageViewModel, IMonitorPage
{
    private readonly StatusCard _space, _load, _heaviest, _disk, _trash, _startup, _battery;

    public OverviewPage(MainViewModel main) : base(main)
    {
        _battery = new(Page.Hardware, "Pin", () => Main.Go(Page.Hardware));
        _space = new(Page.Storage, "Dung lượng", () => Main.Go(Page.Storage));
        StatusCard[] local =
        [
            _space,
            _load = new(Page.Performance, "CPU và RAM", () => Main.Go(Page.Performance)),
            _heaviest = new(Page.Apps, "Dùng nhiều RAM nhất", () => ShowApps(AppsPage.RunningTab)),
            _disk = new(Page.Hardware, "Sức khỏe ổ đĩa", () => Main.Go(Page.Hardware)),
            _trash = new(Page.Storage, "Thùng rác", () => _ = Session.RunAsync("Mở Thùng rác", _ => { Services.Platform.OpenTrash(); return Task.CompletedTask; })),
            _startup = new(Page.Apps, "Khởi động cùng máy", () => ShowApps(AppsPage.StartupTab)),
        ];
        Cards = Session.Device switch { { IsLocal: true } => local, { Apple.State: AppleState.Ready } => [_space, _battery], _ => [] };
    }

    public override string Title => "Tổng quan";
    public bool IsPaused => false;
    public bool HasCards => Cards.Count > 0;
    public string? Fix => Session.Device.Fix;
    public IReadOnlyList<StatusCard> Cards { get; }
    public IReadOnlyList<Situation> Situations { get; } =
    [
        new("Sắp đầy ổ đĩa", "Xem thư mục, loại tệp và tệp lớn nhất", Page.Storage),
        new("Máy chậm hoặc giật", "Xem ứng dụng dùng CPU, RAM kéo dài", Page.Apps),
        new("Tải chậm", "Đo tốc độ, tách lỗi mạng nội bộ và kết nối ra ngoài", Page.Network),
        new("Máy nóng, pin tụt nhanh", "Xem nguồn, pin và trạng thái nhiệt", Page.Hardware),
        new("Ứng dụng trên điện thoại bị chậm", "Thao tác từ máy tính và đo cùng lúc", Page.Control),
        new("Muốn biết thay đổi có hiệu quả", "Đặt mốc rồi so sánh trước và sau", Page.Performance),
    ];

    [RelayCommand] private void Go(Situation situation) => Main.Go(situation.Page);

    private void ShowApps(int tab)
    {
        Main.Go(Page.Apps);
        ((AppsPage)Main.Current).Tab = tab;
    }

    public override void Opened()
    {
        if (HasCards) _ = LoadAsync();
    }

    [RelayCommand]
    public Task LoadAsync() => Session.RunAsync("Đọc tổng quan", async cancel =>
    {
        if (Session.Device.Apple is { } apple)
        {
            Describe(await Main.Apple.ReadAsync(apple.Udid, cancel));
            return;
        }
        var platform = Services.Platform;
        var (drives, disks, trash, startup) = await Task.Run(() => (platform.Drives(), platform.Disks(), platform.Trash(), platform.StartupItems()), cancel);
        Describe(drives);
        Describe(disks);
        if (trash is null) _trash.Set("Chưa đọc được", "Hệ thống không cung cấp.");
        else _trash.Set(trash.Items == 0 ? "Trống" : Display.Bytes(trash.Bytes), trash.Items == 0 ? "Không có gì để dọn." : $"{trash.Items:#,0} mục vẫn chiếm chỗ. Bấm để mở và tự dọn.",
            trash.Bytes >= SuggestionRules.LargeTrash ? "Có thể dọn" : null);
        if (startup is null) _startup.Set("Chưa đọc được", "Hệ thống không cung cấp.");
        else _startup.Set($"{startup.Count(s => s.Enabled)} mục đang bật", $"{startup.Count(s => !s.Enabled)} mục đã tắt. Càng ít mục, máy mở càng nhanh.");
    });

    private void Describe(AppleSample sample)
    {
        if (sample is { UsedPercent: { } used, TotalDisk: { } total, FreeDisk: { } free })
        {
            var (state, level) = SpaceLevel(100 - used);
            _space.Set($"Còn {Display.Bytes(free)}", $"Đã dùng {used:0}% của {Display.Bytes(total)}.", state, level, used);
        }
        else _space.Set("Chưa đọc được", "Thiết bị không công bố.");
        if (sample.BatteryPercent is { } battery) _battery.Set($"{battery}%", sample.Charging == true ? "Đang sạc qua cáp." : "Không sạc.", percent: battery);
        else _battery.Set("Chưa đọc được", "Thiết bị không công bố.");
    }

    private static (string, Level) SpaceLevel(double freePercent) => freePercent switch { < 2 => ("Gần hết chỗ", Level.Bad), < 10 => ("Sắp đầy", Level.Warn), _ => ("Đủ chỗ", Level.Good) };

    private void Describe(IReadOnlyList<DriveSpace> drives)
    {
        if (drives.MinBy(d => d.FreePercent) is not { } drive)
        {
            _space.Set("Không thấy ổ đĩa", "Hệ thống không trả ổ nào.");
            return;
        }
        var (state, level) = SpaceLevel(drive.FreePercent);
        _space.Set($"Ổ {drive.Name.TrimEnd('\\')} còn {Display.Bytes(drive.Free)}",
            $"Đã dùng {100 - drive.FreePercent:0}% của {Display.Bytes(drive.Total)}." + (drives.Count > 1 ? $" Đây là ổ đầy nhất trong {drives.Count} ổ." : ""), state, level, 100 - drive.FreePercent);
    }

    private void Describe(IReadOnlyList<DiskHealth> disks)
    {
        // Ổ đáng lo nhất đứng trước; ổ không đọc được không được che ổ đang có vấn đề.
        if (disks.OrderByDescending(d => d.Problem is not null).ThenByDescending(d => d.IsTooHot).ThenByDescending(d => d.UsedPercent ?? -1).FirstOrDefault() is not { } disk)
        {
            _disk.Set("Chưa đọc được", "Hệ thống không cung cấp.");
            return;
        }
        var more = disks.Count > 1 ? $" Có {disks.Count} ổ, xem đủ ở trang Phần cứng." : "";
        if (!disk.IsKnown) _disk.Set(disk.Model, disk.Detail + more, "Chưa đọc được");
        else _disk.Set($"Đã mòn {disk.UsedPercent}%" + (disk.Celsius is { } c ? $", {c} °C" : ""), (disk.Problem is { } problem ? $"{disk.Model}: {problem}" : disk.Model + ".") + more,
            disk.Problem is not null ? "Nên sao lưu ngay" : disk.IsTooHot ? "Quá nóng" : "Không báo sự cố", disk.Problem is not null ? Level.Bad : disk.IsTooHot ? Level.Warn : Level.Good);
    }

    public void Refresh()
    {
        var samples = Session.Tracker.System;
        if (samples.Count == 0) return;
        var last = samples[^1];
        var pressure = Pressure.Of(samples);
        var used = 100.0 * (last.TotalMemory - last.AvailableMemory) / last.TotalMemory;
        var (state, level) = pressure switch
        {
            { Cpu: true } or { Memory: true } => ("Đang chịu tải kéo dài", Level.Warn),
            _ when pressure.Observed < Pressure.MinimumWindow => ("Đang đo", Level.Info),
            _ => ("Chưa thấy quá tải", Level.Good),
        };
        _load.Set($"CPU {last.Cpu:0}% · RAM {used:0}%", $"Còn {Display.Bytes(last.AvailableMemory)} RAM khả dụng.", state, level, used);

        if (Session.Tracker.Groups().Where(g => (g.State != ProcessState.Service || g.IsVirtualMachine) && !g.IsSelf).MaxBy(g => g.Memory.Current) is { } heaviest)
            _heaviest.Set(Display.Bytes(heaviest.Memory.Current), $"{heaviest.FriendlyName}, {100 * heaviest.Memory.Current / last.TotalMemory:0}% RAM của máy.", percent: 100 * heaviest.Memory.Current / last.TotalMemory);
    }
}
