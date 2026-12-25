using CommunityToolkit.Mvvm.ComponentModel;
using WifiManager.Core;

namespace WifiManager.App.Services;

/// <summary>Trạng thái Wi-Fi dùng chung cho mọi trang. Chỉ đọc và ghi trên luồng giao diện.</summary>
public sealed partial class WifiMonitor : ObservableObject
{
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private bool _publishing;

    [ObservableProperty]
    private IReadOnlyList<WlanInterface> _interfaces = [];

    [ObservableProperty]
    private WlanInterface? _selectedInterface;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private WifiProblem? _problem;

    [ObservableProperty]
    private bool _isScanning;

    public WifiMonitor(IWlanClient client)
    {
        Client = client;
        client.Notified += OnNotified;
    }

    /// <summary>Có dữ liệu mới, kể cả khi dữ liệu là "không có gì".</summary>
    public event Action? Updated;

    public event Action? ProfilesChanged;

    public IWlanClient Client { get; }

    public bool HasProblem => Problem is not null;

    public IReadOnlyList<AccessPoint> AccessPoints { get; private set; } = [];

    public WifiConnection? Connection { get; private set; }

    public DateTime? LastUpdate { get; private set; }

    /// <summary>Điểm phát đang kết nối; null nếu chưa kết nối hoặc chưa thấy trong lần quét gần nhất.</summary>
    public AccessPoint? Connected => AccessPoints.FirstOrDefault(ap => ap.Bssid == Connection?.Bssid);

    public async Task RefreshAsync(bool scan)
    {
        if (scan && IsScanning)
        {
            return;
        }

        IsScanning |= scan;
        try
        {
            var requested = SelectedInterface?.Id;
            var snapshot = await Task.Run(() => ReadAsync(requested, scan));

            // Người dùng đã chuyển sang card khác trong lúc chờ: bỏ kết quả cũ, lần làm mới của card mới sẽ thay thế.
            if (requested is null || requested == SelectedInterface?.Id)
            {
                Publish(snapshot);
            }
        }
        finally
        {
            if (scan)
            {
                IsScanning = false;
            }
        }
    }

    partial void OnSelectedInterfaceChanged(WlanInterface? value)
    {
        if (!_publishing && value is not null)
        {
            _ = RefreshAsync(scan: false);
        }
    }

    private async Task<Snapshot> ReadAsync(Guid? requested, bool scan)
    {
        IReadOnlyList<WlanInterface> interfaces = [];
        WlanInterface? selected = null;
        try
        {
            interfaces = Client.GetInterfaces();
            selected = interfaces.FirstOrDefault(i => i.Id == requested)
                ?? interfaces.FirstOrDefault(i => i.IsConnected)
                ?? interfaces.FirstOrDefault();
            if (selected is null)
            {
                return new Snapshot(interfaces, null, [], null, WifiProblem.NoAdapter);
            }

            WifiProblem? scanProblem = null;
            if (scan)
            {
                try
                {
                    await Client.ScanAsync(selected.Id);
                }
                catch (WlanException e)
                {
                    // Card bận thì vẫn dùng được danh sách Windows đã quét trước đó.
                    scanProblem = WifiProblem.From(e);
                    if (e.Code == WlanException.RadioOff)
                    {
                        return new Snapshot(interfaces, selected, [], null, scanProblem);
                    }
                }
            }

            var accessPoints = Client.GetAccessPoints(selected.Id);
            return new Snapshot(
                interfaces, selected, accessPoints, Client.GetConnection(selected.Id), accessPoints.Count == 0 ? scanProblem : null);
        }
        catch (WlanException e)
        {
            return new Snapshot(interfaces, selected, [], null, WifiProblem.From(e));
        }
    }

    private void Publish(Snapshot snapshot)
    {
        _publishing = true;
        try
        {
            if (!Interfaces.SequenceEqual(snapshot.Interfaces))
            {
                Interfaces = snapshot.Interfaces;
            }

            SelectedInterface = snapshot.Selected;
        }
        finally
        {
            _publishing = false;
        }

        AccessPoints = snapshot.AccessPoints;
        Connection = snapshot.Connection;
        Problem = snapshot.Problem;
        LastUpdate = DateTime.Now;
        Updated?.Invoke();
    }

    private void OnNotified(WlanNotification notification)
    {
        if (notification.Event is WlanEvent.Other or WlanEvent.ScanFinished)
        {
            return;
        }

        void Handle()
        {
            if (notification.Event == WlanEvent.ProfilesChanged)
            {
                ProfilesChanged?.Invoke();
            }

            _ = RefreshAsync(scan: false);
        }

        if (_ui is null)
        {
            Handle();
        }
        else
        {
            _ui.Post(_ => Handle(), null);
        }
    }

    private sealed record Snapshot(
        IReadOnlyList<WlanInterface> Interfaces,
        WlanInterface? Selected,
        IReadOnlyList<AccessPoint> AccessPoints,
        WifiConnection? Connection,
        WifiProblem? Problem);
}
