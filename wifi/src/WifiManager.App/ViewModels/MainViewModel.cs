using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WifiManager.App.Services;
using WifiManager.Core;

namespace WifiManager.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IUserInteraction _user;
    private readonly QualityViewModel _quality;
    private DateTime _nextScan = DateTime.MinValue;

    [ObservableProperty]
    private PageViewModel _page;

    [ObservableProperty]
    private string _connectionText = "Chưa kết nối";

    [ObservableProperty]
    private string _connectionDetail = "";

    [ObservableProperty]
    private string _connectionSignal = "";

    [ObservableProperty]
    private int _connectionPercent;

    public MainViewModel(WifiMonitor monitor, IUserInteraction user, IPasswordRevealer revealer, ILatencyProbe probe, string settingsPath)
    {
        _user = user;
        Monitor = monitor;
        Settings = new SettingsViewModel(settingsPath, user) { IsFooter = true, Shortcut = "Ctrl+5" };
        _quality = new QualityViewModel(monitor, probe, () => Settings.Current) { Shortcut = "Ctrl+3", IsLast = true };
        Pages =
        [
            new NetworksViewModel(monitor, user) { Shortcut = "Ctrl+1", IsFirst = true, IsLast = true },
            new ChannelsViewModel(monitor) { Shortcut = "Ctrl+2", Group = "Đo và phân tích", IsFirst = true },
            _quality,
            new SavedNetworksViewModel(monitor, user, revealer) { Shortcut = "Ctrl+4", IsFirst = true, IsLast = true },
            Settings,
        ];
        _page = Pages[0];
        monitor.Updated += Update;
        monitor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WifiMonitor.IsScanning))
            {
                OnPropertyChanged(nameof(Activity));
            }
        };
    }

    public WifiMonitor Monitor { get; }

    /// <summary>Việc đang chạy, hoặc số liệu đang hiện được đọc lúc nào.</summary>
    public string Activity => Monitor.IsScanning ? "Đang quét…"
        : Monitor.LastUpdate is { } time ? $"Cập nhật lúc {time:HH:mm:ss}"
        : "Chưa quét lần nào";

    public SettingsViewModel Settings { get; }

    public IReadOnlyList<PageViewModel> Pages { get; }

    /// <summary>Nhịp mỗi giây khi cửa sổ đang hiện: tự quét theo cài đặt và lấy mẫu chất lượng.</summary>
    public async Task TickAsync(DateTime now)
    {
        if (Page == _quality)
        {
            await _quality.SampleAsync();
        }

        // Quét làm card rời kênh trong chốc lát và tạo độ trễ giả, nên không tự quét khi đang đo chất lượng.
        var measuring = Page == _quality && Monitor.LastUpdate is not null;
        if (Settings.AutoScanSeconds > 0 && !measuring && now >= _nextScan)
        {
            _nextScan = now.AddSeconds(Settings.AutoScanSeconds);
            await Monitor.RefreshAsync(scan: true);
        }
    }

    [RelayCommand]
    private void OpenQuality() => Page = _quality;

    /// <param name="index">Vị trí trong menu, tính từ 0; là chuỗi vì được gán từ XAML.</param>
    [RelayCommand]
    private void OpenPage(string index) => Page = Pages[int.Parse(index, System.Globalization.CultureInfo.InvariantCulture)];

    [RelayCommand]
    private void ToggleMenu() => Settings.CompactMenu = !Settings.CompactMenu;

    [RelayCommand]
    private void FixProblem()
    {
        if (Monitor.Problem?.SettingsUri is { } uri)
        {
            _user.OpenSettings(uri);
        }
    }

    private void Update()
    {
        var connection = Monitor.Connection;
        ConnectionText = connection?.Ssid.ToString() ?? "Chưa kết nối";
        ConnectionDetail = Monitor.Connected is { } ap ? $"{ap.Band.ToLabel()}, kênh {ap.Channel}"
            : connection is not null ? ""
            : Monitor.Problem is null ? "Chọn một mạng để kết nối" : "Wi-Fi chưa sẵn sàng";
        ConnectionSignal = connection is null ? "" : $"{connection.RssiDbm} dBm";
        ConnectionPercent = connection is null ? 0 : Signal.ToPercent(connection.RssiDbm);
        OnPropertyChanged(nameof(Activity));
    }

    partial void OnPageChanged(PageViewModel value) => _ = value.ActivateAsync();
}
