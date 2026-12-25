using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WifiManager.App.Services;
using WifiManager.Core;

namespace WifiManager.App.ViewModels;

/// <summary>Một dòng trong danh sách; giữ nguyên đối tượng qua các lần quét để không mất lựa chọn.</summary>
public sealed class NetworkRow(AccessPoint accessPoint, bool isConnected) : ObservableObject
{
    public const int HistoryLength = 40;

    public AccessPoint AccessPoint { get; private set; } = accessPoint;

    public bool IsConnected { get; private set; } = isConnected;

    public bool IsSaved => AccessPoint.ProfileName is not null && !IsConnected;

    /// <summary>Tín hiệu ở các lần cập nhật gần đây, mới nhất ở cuối.</summary>
    public IReadOnlyList<double?> History { get; private set; } = [accessPoint.RssiDbm];

    public string Name => AccessPoint.Ssid.ToString();

    public string Bssid => AccessPoint.Bssid;

    public int RssiDbm => AccessPoint.RssiDbm;

    public string RssiText => $"{RssiDbm} dBm";

    public int SignalPercent => Signal.ToPercent(RssiDbm);

    public int Channel => AccessPoint.Channel;

    public int FrequencyMhz => AccessPoint.FrequencyMhz;

    public string FrequencyText => $"{FrequencyMhz} MHz";

    public WifiBand Band => AccessPoint.Band;

    public string ChannelText => $"{Band.ToLabel()}, kênh {Channel}";

    public string FrequencyDetail => $"{FrequencyText}, rộng {AccessPoint.Beacon.WidthMhz} MHz";

    public string Standard => AccessPoint.Standard;

    public string SecurityText => AccessPoint.Beacon.Security.ToLabel();

    public bool IsWeak => AccessPoint.Beacon.Security.IsWeak();

    public string LoadText => AccessPoint.Beacon is { StationCount: { } stations, Utilization: { } busy }
        ? $"{stations} thiết bị, kênh bận {busy:P0}"
        : "Router không công bố";

    public void Update(AccessPoint accessPoint, bool isConnected)
    {
        AccessPoint = accessPoint;
        IsConnected = isConnected;
        History = [.. History.TakeLast(HistoryLength - 1), accessPoint.RssiDbm];
        OnPropertyChanged(string.Empty);
    }
}

public sealed partial class NetworksViewModel : PageViewModel
{
    private readonly WifiMonitor _monitor;
    private readonly IUserInteraction _user;
    private readonly WifiConnector _connector;
    private readonly ObservableCollection<NetworkRow> _rows = [];

    [ObservableProperty]
    private string _search = "";

    /// <summary>Null là mọi băng tần.</summary>
    [ObservableProperty]
    private WifiBand? _band;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectHint), nameof(SelectedAccessPoint))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand))]
    private NetworkRow? _selected;

    [ObservableProperty]
    private string _summary = "";

    /// <summary>Các điểm phát qua được bộ lọc, để biểu đồ phổ luôn khớp với danh sách.</summary>
    [ObservableProperty]
    private IReadOnlyList<AccessPoint> _visible = [];

    [ObservableProperty]
    private string? _connectedBssid;

    /// <summary>Chưa có kết quả nào kể từ khi mở ứng dụng.</summary>
    [ObservableProperty]
    private bool _isLoading = true;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _isFiltered;

    public NetworksViewModel(WifiMonitor monitor, IUserInteraction user)
        : base("Mạng xung quanh", "Wifi124", "Networks", "Tìm và kết nối mạng")
    {
        _monitor = monitor;
        _user = user;
        _connector = new WifiConnector(monitor.Client);
        Rows = new ListCollectionView(_rows) { Filter = row => Matches((NetworkRow)row) };
        SortByDefault();
        monitor.Updated += Update;
    }

    public ListCollectionView Rows { get; }

    /// <summary>Lựa chọn dùng chung giữa biểu đồ phổ và danh sách.</summary>
    public AccessPoint? SelectedAccessPoint
    {
        get => Selected?.AccessPoint;
        set => Selected = value is null ? null : _rows.FirstOrDefault(r => r.Bssid == value.Bssid && r.FrequencyMhz == value.FrequencyMhz);
    }

    /// <summary>Vì sao không kết nối được từ ứng dụng; null nếu kết nối được.</summary>
    public string? ConnectHint => Selected?.AccessPoint switch
    {
        null or { ProfileName: not null } => null,
        { Ssid.IsHidden: true } => "Mạng ẩn không phát tên. Hãy thêm mạng này trong Cài đặt Windows.",
        { ConnectAs: null } => "Mạng doanh nghiệp hoặc WEP cần được thiết lập trong Cài đặt Windows.",
        _ => null,
    };

    [RelayCommand]
    private Task Scan() => _monitor.RefreshAsync(scan: true);

    [RelayCommand]
    private void ClearFilters()
    {
        Search = "";
        Band = null;
    }

    [RelayCommand]
    private void OpenWindowsSettings() => _user.OpenSettings("ms-settings:network-wifi");

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        if (_monitor.SelectedInterface is not { } adapter || Selected is not { } row)
        {
            return;
        }

        try
        {
            if (await ConnectAsync(adapter.Id, row.AccessPoint))
            {
                _user.Notify("Đã kết nối", $"Máy đang dùng mạng \"{row.Name}\".");
            }
        }
        catch (Exception e) when (e is WlanException or ArgumentException)
        {
            _user.Notify($"Không kết nối được \"{row.Name}\"", e.Message, isError: true);
        }

        await _monitor.RefreshAsync(scan: false);
    }

    private bool CanConnect() => Selected is { IsConnected: false } && ConnectHint is null;

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task DisconnectAsync()
    {
        try
        {
            var id = _monitor.SelectedInterface!.Id;
            await Task.Run(() => _monitor.Client.Disconnect(id));
        }
        catch (WlanException e)
        {
            _user.Notify("Không ngắt được kết nối", e.Message, isError: true);
        }

        await _monitor.RefreshAsync(scan: false);
    }

    private bool CanDisconnect() => Selected is { IsConnected: true };

    partial void OnSearchChanged(string value) => Filter();

    partial void OnBandChanged(WifiBand? value) => Filter();

    /// <returns>False nếu người dùng hủy.</returns>
    private async Task<bool> ConnectAsync(Guid interfaceId, AccessPoint accessPoint)
    {
        string? error = null;
        if (accessPoint.ProfileName is { } profile)
        {
            try
            {
                await Task.Run(() => _monitor.Client.ConnectAsync(interfaceId, profile));
                return true;
            }
            catch (WlanConnectException e) when (e.IsWrongPassword && accessPoint.ConnectAs is { NeedsPassword: true })
            {
                error = "Mật khẩu đã lưu không còn đúng. Hãy nhập mật khẩu mới.";
            }
        }

        // Mỗi lần thử đều do người dùng tự nhập; ứng dụng không tự thử lại mật khẩu nào.
        while (await _user.AskConnectAsync(accessPoint, error) is { } request)
        {
            try
            {
                await Task.Run(() => _connector.ConnectAsync(interfaceId, accessPoint, request.Password, request.AutoConnect));
                return true;
            }
            catch (WlanConnectException e) when (e.IsWrongPassword && accessPoint.ConnectAs is { NeedsPassword: true })
            {
                error = "Sai mật khẩu, hoặc router từ chối xác thực. Hãy kiểm tra chữ hoa/thường rồi nhập lại.";
            }
        }

        return false;
    }

    private bool Matches(NetworkRow row) =>
        (Band is null || row.AccessPoint.Band == Band)
        && (row.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase)
            || row.Bssid.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Sóng mạnh nhất lên đầu, trừ khi người dùng đã chọn cột khác.</summary>
    public void SortByDefault()
    {
        if (Rows.SortDescriptions.Count == 0)
        {
            Rows.SortDescriptions.Add(new SortDescription(nameof(NetworkRow.RssiDbm), ListSortDirection.Descending));
        }
    }

    private void Filter()
    {
        Rows.Refresh();
        Visible = [.. Rows.Cast<NetworkRow>().Select(r => r.AccessPoint)];
        IsEmpty = Visible.Count == 0;
        IsFiltered = Band is not null || Search.Trim().Length > 0;
    }

    private void Update()
    {
        var firstTime = _rows.Count == 0;
        // Một số driver trả trùng BSSID (cùng điểm phát trên hai băng tần), nên khóa gồm cả tần số.
        var seen = _monitor.AccessPoints.GroupBy(ap => (ap.Bssid, ap.FrequencyMhz)).ToDictionary(g => g.Key, g => g.First());
        foreach (var row in _rows.ToList())
        {
            if (seen.Remove((row.Bssid, row.FrequencyMhz), out var current))
            {
                row.Update(current, IsConnected(current));
            }
            else
            {
                _rows.Remove(row);
            }
        }

        foreach (var added in seen.Values)
        {
            _rows.Add(new NetworkRow(added, IsConnected(added)));
        }

        Filter();
        IsLoading = false;
        ConnectedBssid = _monitor.Connection?.Bssid;
        if (firstTime)
        {
            Selected ??= _rows.FirstOrDefault(r => r.IsConnected) ?? _rows.MaxBy(r => r.RssiDbm);
        }

        var names = _monitor.AccessPoints.Where(ap => !ap.Ssid.IsHidden).Select(ap => ap.Ssid).Distinct().Count();
        Info = names > 0 ? $"{names} mạng quanh đây" : About;
        Summary = _rows.Count == 0 ? "" : $"{names} mạng, {_rows.Count} điểm phát";
        OnPropertyChanged(nameof(ConnectHint));
        OnPropertyChanged(nameof(SelectedAccessPoint));
        ConnectCommand.NotifyCanExecuteChanged();
        DisconnectCommand.NotifyCanExecuteChanged();
    }

    private bool IsConnected(AccessPoint ap) => ap.Bssid == _monitor.Connection?.Bssid;
}
