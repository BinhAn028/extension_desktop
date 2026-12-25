using System.Collections.ObjectModel;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apple;

namespace DeviceManager.App.ViewModels;

public enum Page { Overview, Storage, Apps, Control, Performance, Network, Hardware, Suggestions }

public sealed record AppServices(ILocalPlatform Platform, Func<string, string?> FindTool, Func<Task<IReadOnlyList<string>>> PickFolders, Func<string, Task<string?>> PickProgram);

public abstract class PageViewModel(MainViewModel main) : ObservableObject
{
    public MainViewModel Main { get; } = main;
    public DeviceSession Session { get; } = main.Session;
    public AppServices Services => Main.Services;
    public abstract string Title { get; }

    /// <summary>Gọi mỗi khi trang được mở lại.</summary>
    public virtual void Opened() { }
}

/// <summary>Trang cần lấy mẫu mỗi 2 giây khi đang mở.</summary>
public interface IMonitorPage
{
    bool IsPaused { get; }
    void Refresh();
}

/// <param name="Group">Tên nhóm, chỉ có ở mục đầu nhóm.</param>
public sealed partial class NavigationItem(Page page, string title, string about, bool onPhone, string? group = null, bool first = false, bool last = false) : ObservableObject
{
    /// <summary>Dòng dưới tên mục: số đã đọc được, nếu chưa có thì nói trang này để làm gì.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Hint))] private string _info = about;

    private string About { get; } = about;
    public Page Page => page;
    public string Title => title;
    public string? Group => group;
    public bool IsFirst => first;
    public bool IsLast => last;
    public string Hint => $"{title}: {Info}  Ctrl+{(int)page + 1}";
    public void Reset(DeviceTarget device) => Info = device.IsLocal || onPhone && !(device.Apple is not null && page == Page.Control) ? About : "Chưa có cho điện thoại";
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly Dictionary<Page, PageViewModel> _pages = [];
    private bool _ticking;

    [ObservableProperty] private DeviceTarget _device;
    [ObservableProperty] private PageViewModel _current;
    [ObservableProperty] private NavigationItem _navigation;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasNotice))] private string? _notice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Zoom))] private int _zoomIndex;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Theme))] private int _themeIndex;
    [ObservableProperty] private bool _isMenuCollapsed;
    [ObservableProperty] private string? _adbPath;

    public MainViewModel(AppServices services)
    {
        Services = services;
        _device = new DeviceTarget($"Máy này · {services.Platform.Name}");
        Devices = [_device];
        _adbPath = services.FindTool("adb");
        Session = NewSession();
        _navigation = Pages[0];
        _current = Open(Page.Overview);
    }

    public AppServices Services { get; }
    public AppleUsb Apple { get; init; } = new();
    public DeviceSession Session { get; private set; }
    public ObservableCollection<DeviceTarget> Devices { get; }
    public IReadOnlyList<NavigationItem> Pages { get; } =
    [
        // Thứ tự theo SRS mục 9; nhóm chỉ gom các mục đang đứng cạnh nhau.
        new(Page.Overview, "Tổng quan", "Chọn vấn đề đang gặp", true, first: true, last: true),
        new(Page.Storage, "Dung lượng", "Tìm tệp chiếm chỗ", false, "Quản lý", first: true),
        new(Page.Apps, "Ứng dụng", "Đang chạy và đã cài", false),
        new(Page.Control, "Điều khiển", "Dùng điện thoại từ xa", true, last: true),
        new(Page.Performance, "Hiệu năng", "CPU và RAM lúc này", false, "Đo và kiểm tra", first: true),
        new(Page.Network, "Mạng", "Tìm chỗ nghẽn mạng", false),
        new(Page.Hardware, "Phần cứng", "Cấu hình của máy", true, last: true),
        new(Page.Suggestions, "Đề xuất", "Việc nên làm tiếp", true, first: true, last: true),
    ];
    public IReadOnlyList<string> ZoomLevels { get; } = ["100%", "150%", "200%"];
    public double Zoom => ZoomIndex switch { 1 => 1.5, 2 => 2, _ => 1 };
    /// <summary>Không lưu ra đĩa như mọi lựa chọn khác, nên mở lại ứng dụng sẽ theo hệ thống.</summary>
    public IReadOnlyList<string> Themes { get; } = ["Theo hệ thống", "Sáng", "Tối"];
    public ThemeVariant Theme => ThemeIndex switch { 1 => ThemeVariant.Light, 2 => ThemeVariant.Dark, _ => ThemeVariant.Default };
    public bool HasNotice => Notice is not null;
    public bool IsBusy => Session.Running.Count > 0 || Session.Control is not null;
    public string Activity => Session.Running.Count == 0 && Session.Control is null ? "Không có tác vụ"
        : string.Join(", ", Session.Running.Concat(Session.Control is null ? [] : ["Phiên điều khiển"]));

    private DeviceSession NewSession()
    {
        DeviceSession? session = null;
        session = new DeviceSession(Device, text => { if (Session == session) Notice = text; });
        session.Running.CollectionChanged += (_, _) => { if (Session == session) ActivityChanged(); };
        return session;
    }

    public void ActivityChanged()
    {
        OnPropertyChanged(nameof(Activity));
        OnPropertyChanged(nameof(IsBusy));
        StopCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Kết thúc tác vụ cũ trước, rồi mới nhận dữ liệu của thiết bị mới.</summary>
    private void Restart(string notice)
    {
        Session.End();
        _pages.Clear();
        Session = NewSession();
        foreach (var item in Pages) item.Reset(Device);
        Current = Open(Navigation.Page);
        Notice = notice;
        ActivityChanged();
    }

    partial void OnDeviceChanged(DeviceTarget? oldValue, DeviceTarget newValue)
    {
        if (newValue is null) Device = oldValue!; // ComboBox báo null khi danh sách đổi.
        else if (oldValue is not null && newValue != Session.Device) Restart($"Đã chuyển sang {newValue.Name}. Tác vụ và số đo của thiết bị trước đã được bỏ.");
    }

    partial void OnNavigationChanged(NavigationItem? oldValue, NavigationItem newValue)
    {
        if (newValue is null) Navigation = oldValue!;
        else Current = Open(newValue.Page);
    }

    public void Go(Page page) => Navigation = Pages.First(p => p.Page == page);

    private PageViewModel Open(Page page)
    {
        Notice = null;
        if (!_pages.TryGetValue(page, out var view)) _pages[page] = view = Create(page);
        view.Opened();
        _ = ReadFreeSpaceAsync();
        return view;
    }

    public void SetInfo(Page page, string text) => Pages[(int)page].Info = text;

    /// <summary>Hiện ổ đầy nhất, vì đó là ổ cần chú ý. Đọc ngoài luồng giao diện vì ổ đang ngủ có thể trả lời chậm.</summary>
    private async Task ReadFreeSpaceAsync()
    {
        var session = Session;
        if (!session.Device.IsLocal) return;
        var drives = await Task.Run(Services.Platform.Drives);
        if (Session == session && drives.MinBy(d => d.FreePercent) is { } drive)
            SetInfo(Page.Storage, $"Ổ {drive.Name.TrimEnd('\\')} còn {Display.Bytes(drive.Free)}");
    }

    private PageViewModel Create(Page page) => (page, Device.IsLocal) switch
    {
        (Page.Overview, _) => new OverviewPage(this),
        (Page.Control, _) => new ControlPage(this),
        (Page.Hardware, _) => new HardwarePage(this),
        (Page.Suggestions, _) => new SuggestionsPage(this),
        (Page.Storage, true) => new StoragePage(this),
        (Page.Apps, true) => new AppsPage(this),
        (Page.Performance, true) => new PerformancePage(this),
        (Page.Network, true) => new NetworkPage(this),
        (Page.Storage, _) when Device.Apple is { } apple => new UnavailablePage(this, "Dung lượng", $"Apple không cho máy tính đọc tệp của các ứng dụng trên {apple.Kind}. Tổng dung lượng và phần còn trống xem được ở trang Tổng quan.",
            $"Trên {apple.Kind}: Cài đặt → Cài đặt chung → Dung lượng {apple.Kind}."),
        (Page.Apps, _) when Device.Apple is { } apple => new UnavailablePage(this, "Ứng dụng", $"Apple không cung cấp RAM của từng ứng dụng, và bản này không đọc danh sách ứng dụng trên {apple.Kind}.",
            $"Trên {apple.Kind}: Cài đặt → Cài đặt chung → Dung lượng {apple.Kind} để xem ứng dụng nào chiếm chỗ."),
        (Page.Performance, _) when Device.Apple is { } apple => new UnavailablePage(this, "Hiệu năng", $"Bản này không đo được CPU và RAM của {apple.Kind}.",
            $"Trên {apple.Kind}: Cài đặt → Pin để xem ứng dụng nào dùng nhiều pin."),
        (Page.Storage, _) => new UnavailablePage(this, "Dung lượng", "Quét tệp trên Android cần ứng dụng Device Manager cài trên điện thoại, chưa có trong bản này. Tổng dung lượng xem được ở trang Phần cứng.",
            "Trên điện thoại: Cài đặt → Bộ nhớ (hoặc Chăm sóc thiết bị → Bộ nhớ)."),
        (Page.Apps, _) => new UnavailablePage(this, "Ứng dụng", "Android không cho ứng dụng thường đọc RAM của ứng dụng khác, và bản này không đọc danh sách ứng dụng qua adb.",
            "Trên điện thoại: Cài đặt → Ứng dụng để xem dung lượng từng ứng dụng, hoặc Tùy chọn nhà phát triển → Dịch vụ đang chạy."),
        (Page.Performance, _) => new UnavailablePage(this, "Hiệu năng", "Bản này chỉ đo CPU, RAM và lưu lượng mạng toàn máy trong lúc bạn đánh dấu một tác vụ.",
            "Mở trang Điều khiển, đặt tên tác vụ rồi bấm Bắt đầu đo."),
        _ => new UnavailablePage(this, "Mạng", "Phép kiểm tra mạng phải chạy trên chính thiết bị đó, chưa có trong bản này. Số đo của máy tính không thay cho số đo của nó.",
            "Trên thiết bị: thử cùng một trang web bằng Wi-Fi rồi bằng dữ liệu di động để so sánh."),
    };

    [RelayCommand]
    private Task FindPhones() => Session.RunAsync("Tìm điện thoại, máy tính bảng", async cancel =>
    {
        List<DeviceTarget> targets = [];
        List<string> errors = [], missing = [];
        await Search(d => d.Android is not null, async () =>
        {
            if (AdbPath is null) missing.Add("Android cần adb: tự cài scrcpy hoặc platform-tools rồi chọn tệp adb ở trang Điều khiển.");
            else targets.AddRange((await new Adb(AdbPath).DevicesAsync(cancel)).Select(d => new DeviceTarget(d.Name, d)));
        });
        await Search(d => d.Apple is not null, async () =>
        {
            if (await Apple.DevicesAsync(cancel) is { } found) targets.AddRange(found.Select(d => new DeviceTarget(d.Name, Apple: d)));
            else missing.Add(AppleUsb.ServiceMissing);
        });
        cancel.ThrowIfCancellationRequested();
        // Giữ nguyên đối tượng đang chọn nếu trạng thái của nó không đổi, để không cắt phiên đang mở.
        foreach (var gone in Devices.Where(d => !d.IsLocal && !targets.Contains(d)).ToList())
        {
            if (gone == Device) Device = targets.FirstOrDefault(t => t.Id == gone.Id) is { } updated && AddOnce(updated) ? updated : Devices[0];
            Devices.Remove(gone);
        }
        foreach (var target in targets) AddOnce(target);
        Notice = string.Join(" ", targets.Count == 0
            ? ["Không thấy thiết bị nào. Kiểm tra cáp và mở khóa thiết bị rồi thử lại. Android cần bật Gỡ lỗi USB.", .. errors, .. missing]
            : [$"Thấy {targets.Count} thiết bị. Chọn thiết bị ở nút góc trên bên trái.", .. errors]);

        // Một loại lỗi thì vẫn tìm loại kia, và giữ các máy đã thấy trước đó.
        async Task Search(Func<DeviceTarget, bool> kind, Func<Task> find)
        {
            try { await find(); }
            catch (IOException e)
            {
                errors.Add(e.Message);
                targets.AddRange(Devices.Where(kind));
            }
        }
    });

    private bool AddOnce(DeviceTarget target)
    {
        if (!Devices.Contains(target)) Devices.Add(target);
        return true;
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Stop() => Session.Stop();

    [RelayCommand]
    private void EndSession() => Restart("Đã kết thúc phiên. Số đo và lựa chọn trong phiên đã được bỏ; thay đổi đã áp dụng vẫn giữ nguyên.");

    [RelayCommand] private void OpenPage(Page page) => Go(page);
    [RelayCommand] private void ToggleMenu() => IsMenuCollapsed = !IsMenuCollapsed;

    [RelayCommand]
    private void CloseNotice() => Notice = null;

    /// <summary>Lấy mẫu khi trang theo dõi đang mở hoặc đang ghi tác vụ trên điện thoại.</summary>
    public async Task TickAsync()
    {
        if (_ticking) return;
        _ticking = true;
        var session = Session;
        try
        {
            if (Device.IsLocal && Current is IMonitorPage { IsPaused: false } page)
            {
                var raw = await Task.Run(Services.Platform.Sample);
                if (raw is null || session.Ended) return;
                session.Tracker.Add(raw);
                page.Refresh();
            }
            else if (_pages.GetValueOrDefault(Page.Control) is ControlPage { IsRecording: true } control) await control.SampleAsync();
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception)
        {
            if (!session.Ended) Notice = $"Không lấy được mẫu: {e.Message}";
        }
        finally
        {
            _ticking = false;
        }
    }

    public void Dispose() => Session.End();
}
