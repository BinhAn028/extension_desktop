using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WifiManager.App.Services;
using WifiManager.Core;

namespace WifiManager.App.ViewModels;

/// <param name="RssiDbm">Sóng mạnh nhất của mạng này tại chỗ; null nếu đang ngoài tầm phủ.</param>
public sealed record SavedRow(SavedProfile Profile, int Priority, int? RssiDbm, bool IsConnected)
{
    public bool InRange => RssiDbm is not null;

    public int SignalPercent => RssiDbm is { } rssi ? Signal.ToPercent(rssi) : 0;

    public string RangeText => IsConnected ? "Đang dùng" : InRange ? "Trong tầm phủ" : "Ngoài tầm phủ";

    public string RssiText => RssiDbm is { } rssi ? $"{rssi} dBm" : "";

    public bool IsManaged => Profile.Scope == ProfileScope.GroupPolicy;

    public string Name => Profile.Name;

    public string SecurityText => Profile.Security?.ToLabel() ?? "Không có quyền đọc";

    public string AutoText => Profile.AutoConnect ? "Tự kết nối" : "Thủ công";

    public string ScopeText => Profile.Scope switch
    {
        ProfileScope.CurrentUser => "Riêng bạn",
        ProfileScope.GroupPolicy => "Do tổ chức quản lý",
        _ => "Mọi người dùng",
    };
}

public sealed partial class SavedNetworksViewModel : PageViewModel
{
    private readonly WifiMonitor _monitor;
    private readonly IUserInteraction _user;
    private readonly IPasswordRevealer _revealer;
    private Guid? _loadedFor;

    [ObservableProperty]
    private IReadOnlyList<SavedRow> _profiles = [];

    [ObservableProperty]
    private string _summary = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutoConnect), nameof(PriorityText))]
    [NotifyCanExecuteChangedFor(
        nameof(ConnectCommand), nameof(RevealCommand), nameof(ForgetCommand), nameof(ToggleAutoConnectCommand), nameof(MoveUpCommand), nameof(MoveDownCommand))]
    private SavedRow? _selected;

    public SavedNetworksViewModel(WifiMonitor monitor, IUserInteraction user, IPasswordRevealer revealer)
        : base("Mạng đã lưu", "Bookmark24", "Saved", "Thứ tự và mật khẩu")
    {
        _monitor = monitor;
        _user = user;
        _revealer = revealer;
        monitor.ProfilesChanged += () => _ = ActivateAsync();
        monitor.Updated += () =>
        {
            if (monitor.SelectedInterface?.Id == _loadedFor)
            {
                Show([.. Profiles.Select(p => p.Profile)]);
            }
            else
            {
                _ = LoadAsync(quiet: true); // Lần đầu, hoặc vừa chuyển sang card khác.
            }
        };
    }

    public bool AutoConnect => Selected?.Profile.AutoConnect == true;

    public string PriorityText => Selected is null ? "" : $"Thứ {Selected.Priority} trong {Profiles.Count} mạng";

    private bool CanConnect => Selected is { IsConnected: false };

    private bool CanEdit => Selected is not null && Selected.Profile.Scope != ProfileScope.GroupPolicy;

    private bool CanReveal => Selected?.Profile.HasSharedKey == true;

    private bool CanMoveUp => CanEdit && Selected!.Priority > 1 && Profiles[Selected.Priority - 2].Profile.Scope != ProfileScope.GroupPolicy;

    private bool CanMoveDown => CanEdit && Selected!.Priority < Profiles.Count;

    public override Task ActivateAsync() => LoadAsync(quiet: false);

    /// <param name="quiet">Không báo lỗi khi người dùng chưa mở trang này.</param>
    private async Task LoadAsync(bool quiet)
    {
        _loadedFor = _monitor.SelectedInterface?.Id;
        if (_monitor.SelectedInterface is not { } adapter)
        {
            Show([]);
            return;
        }

        IReadOnlyList<SavedProfile> profiles = [];
        string? error = null;
        try
        {
            profiles = await Task.Run(() => _monitor.Client.GetSavedProfiles(adapter.Id));
        }
        catch (WlanException e)
        {
            error = e.Message;
        }

        if (_loadedFor != adapter.Id)
        {
            return; // Đã chuyển sang card khác, bỏ kết quả đến muộn.
        }

        Show(profiles);
        if (error is not null && !quiet)
        {
            _user.Notify("Không đọc được mạng đã lưu", error, isError: true);
        }
    }

    private void Show(IReadOnlyList<SavedProfile> profiles)
    {
        var name = Selected?.Name;
        var inRange = _monitor.AccessPoints.Where(ap => ap.ProfileName is not null).ToLookup(ap => ap.ProfileName, ap => (int?)ap.RssiDbm);
        List<SavedRow> rows = [.. profiles.Select((p, i) => new SavedRow(p, i + 1, inRange[p.Name].Max(), p.Name == _monitor.Connection?.ProfileName))];

        // Không gán lại danh sách y hệt, để không mất vị trí cuộn sau mỗi lần quét.
        if (!rows.SequenceEqual(Profiles))
        {
            Profiles = rows;
        }

        Info = rows.Count > 0 ? $"{rows.Count} mạng, {rows.Count(r => r.InRange)} trong tầm" : About;
        Summary = rows.Count == 0 ? "" : $"{rows.Count} mạng, {rows.Count(r => r.InRange)} đang trong tầm phủ. Windows tự nối vào mạng đứng trên trước.";
        Selected = Profiles.FirstOrDefault(p => p.Name == name) ?? Profiles.FirstOrDefault(p => p.IsConnected) ?? Profiles.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private Task ConnectAsync() => ChangeAsync("Không kết nối được", async (id, row) =>
    {
        await Task.Run(() => _monitor.Client.ConnectAsync(id, row.Name));
        _user.Notify("Đã kết nối", $"Máy đang dùng mạng \"{row.Name}\".");
        await _monitor.RefreshAsync(scan: false);
    });

    [RelayCommand(CanExecute = nameof(CanReveal))]
    private Task RevealAsync() => ChangeAsync("Không xem được mật khẩu", async (id, row) =>
    {
        if (!await _revealer.RevealAsync(id, row.Name))
        {
            _user.Notify("Chưa xem mật khẩu", "Bạn đã hủy bước xác thực của Windows.");
        }
    });

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private Task ForgetAsync() => ChangeAsync("Không quên được mạng", async (id, row) =>
    {
        var confirmed = await _user.ConfirmAsync(
            $"Quên mạng \"{row.Name}\"?", "Windows sẽ xóa mật khẩu đã lưu. Lần sau bạn phải nhập lại mật khẩu để kết nối.", "Quên mạng");
        if (confirmed)
        {
            await Task.Run(() => _monitor.Client.DeleteProfile(id, row.Name));
        }
    });

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private Task ToggleAutoConnectAsync() => ChangeAsync("Không đổi được cài đặt", (id, row) => Task.Run(() =>
    {
        if (_monitor.Client.FindProfile(id, row.Name) is { } document)
        {
            var changed = document with { Xml = WlanProfileXml.WithAutoConnect(document.Xml, !row.Profile.AutoConnect) };
            _monitor.Client.SetProfile(id, changed, overwrite: true);
        }
    }));

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private Task MoveUpAsync() => MoveAsync(-1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private Task MoveDownAsync() => MoveAsync(+1);

    private Task MoveAsync(int offset) => ChangeAsync("Không đổi được thứ tự", (id, row) =>
        Task.Run(() => _monitor.Client.MoveProfile(id, row.Name, row.Priority - 1 + offset)));

    private async Task ChangeAsync(string failure, Func<Guid, SavedRow, Task> change)
    {
        if (_monitor.SelectedInterface is not { } adapter || Selected is not { } row)
        {
            return;
        }

        try
        {
            await change(adapter.Id, row);
        }
        catch (WlanException e)
        {
            var hint = e.Code == WlanException.AccessDenied ? " Thao tác này cần tài khoản có quyền sửa mạng." : "";
            _user.Notify(failure, e.Message + hint, isError: true);
        }

        await ActivateAsync();

        // Công tắc trên giao diện tự gạt khi bấm; báo lại để nó về đúng trạng thái thật nếu Windows từ chối.
        OnPropertyChanged(nameof(AutoConnect));
        OnPropertyChanged(nameof(PriorityText));
    }
}
