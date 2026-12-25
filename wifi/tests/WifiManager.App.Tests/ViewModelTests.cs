using WifiManager.App.Services;
using WifiManager.App.ViewModels;
using WifiManager.Core;
using WifiManager.Core.Tests;
using static WifiManager.Core.Tests.TestNetworks;

namespace WifiManager.App.Tests;

public class ViewModelTests
{
    private static readonly AccessPoint Home = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);

    private readonly FakeWlanClient _client = new();
    private readonly FakeUser _user = new();

    private static ProfileDocument Profile(string name, ProfileScope scope = ProfileScope.AllUsers, string? password = "matkhau123") => new(
        WlanProfileXml.Create(Ssid.FromText(name), password is null ? new("open", "none") : new("WPA2PSK", "AES"), password, true), scope);

    private async Task<NetworksViewModel> Networks(params AccessPoint[] seen)
    {
        _client.AccessPoints.AddRange(seen);
        var monitor = new WifiMonitor(_client);
        var vm = new NetworksViewModel(monitor, _user);
        await monitor.RefreshAsync(scan: false);
        return vm;
    }

    private async Task<SavedNetworksViewModel> Saved(IPasswordRevealer revealer, params (string, ProfileDocument)[] profiles)
    {
        _client.Profiles.AddRange(profiles);
        var monitor = new WifiMonitor(_client);
        await monitor.RefreshAsync(scan: false);
        var vm = new SavedNetworksViewModel(monitor, _user, revealer);
        await vm.ActivateAsync();
        return vm;
    }

    [Fact]
    public Task Rescan_keeps_the_selected_network_and_updates_its_signal() => Ui.Run(async () =>
    {
        _client.AccessPoints.AddRange([Home, Ap("Quán", "02:00:00:00:01:00", 1)]);
        var monitor = new WifiMonitor(_client);
        var vm = new NetworksViewModel(monitor, _user);
        await monitor.RefreshAsync(scan: true);
        vm.Selected = vm.Rows.Cast<NetworkRow>().Single(r => r.Name == "Nhà");

        _client.AccessPoints[0] = Home with { RssiDbm = -77 };
        _client.AccessPoints.RemoveAt(1);
        await vm.ScanCommand.ExecuteAsync(null);

        Assert.Same(vm.Selected, vm.Rows.Cast<NetworkRow>().Single());
        Assert.Equal(-77, vm.Selected!.RssiDbm);
    });

    [Fact]
    public Task Opens_on_the_connected_network() => Ui.Run(async () =>
    {
        _client.Connection = new WifiConnection("Nhà", Home.Ssid, Home.Bssid, WifiSecurity.Wpa2Personal, -50, 866, 780);
        var vm = await Networks(Ap("Mạnh hơn", "02:00:00:00:01:00", 1, -30), Home);

        Assert.Equal("Nhà", vm.Selected!.Name);
        Assert.False(vm.IsLoading);
    });

    [Fact]
    public Task Picking_a_signal_on_the_spectrum_selects_its_row_and_back() => Ui.Run(async () =>
    {
        var cafe = Ap("Quán", "02:00:00:00:01:00", 1);
        var vm = await Networks(Home, cafe);

        vm.SelectedAccessPoint = cafe;
        Assert.Equal("Quán", vm.Selected!.Name);

        vm.Selected = vm.Rows.Cast<NetworkRow>().Single(r => r.Name == "Nhà");
        Assert.Equal(Home.Bssid, vm.SelectedAccessPoint!.Bssid);
    });

    [Fact]
    public Task Spectrum_follows_the_filters_and_filters_can_be_cleared() => Ui.Run(async () =>
    {
        var vm = await Networks(Home, Wide("Quán", "02:00:00:00:03:00", 36, 5210));

        vm.Band = WifiBand.Band5;
        Assert.Equal("Quán", vm.Visible.Single().Ssid.ToString());
        vm.Search = "không có";
        Assert.True(vm is { IsEmpty: true, IsFiltered: true });

        vm.ClearFiltersCommand.Execute(null);
        Assert.Equal(2, vm.Visible.Count);
        Assert.False(vm.IsEmpty || vm.IsFiltered);
    });

    [Fact]
    public void Signal_history_keeps_only_recent_readings()
    {
        var row = new NetworkRow(Home with { RssiDbm = -99 }, false);
        for (var i = 0; i < NetworkRow.HistoryLength; i++)
        {
            row.Update(Home with { RssiDbm = -40 - i }, false);
        }

        Assert.Equal(NetworkRow.HistoryLength, row.History.Count);
        Assert.Equal(-40, row.History[0]);
        Assert.Equal(row.RssiDbm, row.History[^1]);
    }

    [Fact]
    public Task Saved_networks_show_which_ones_are_in_range_and_in_use() => Ui.Run(async () =>
    {
        _client.AccessPoints.AddRange([Home with { ProfileName = "Nhà", RssiDbm = -70 }, Home with { ProfileName = "Nhà", Bssid = "10:AA:BB:CC:DD:02", RssiDbm = -48 }]);
        _client.Connection = new WifiConnection("Nhà", Home.Ssid, Home.Bssid, WifiSecurity.Wpa2Personal, -50, 866, 780);
        var vm = await Saved(new FakeRevealer(true), ("Quán", Profile("Quán")), ("Nhà", Profile("Nhà")));

        Assert.Null(vm.Profiles[0].RssiDbm);
        Assert.Equal(-48, vm.Profiles[1].RssiDbm);
        Assert.Equal("Nhà", vm.Selected!.Name);
        Assert.False(vm.ConnectCommand.CanExecute(null));
        vm.Selected = vm.Profiles[0];
        Assert.True(vm.ConnectCommand.CanExecute(null));
    });

    [Fact]
    public Task Sidebar_describes_the_current_connection() => Ui.Run(async () =>
    {
        _client.AccessPoints.Add(Home);
        _client.Connection = new WifiConnection("Nhà", Home.Ssid, Home.Bssid, WifiSecurity.Wpa2Personal, -50, 866, 780);
        var monitor = new WifiMonitor(_client);
        var vm = new MainViewModel(monitor, _user, new FakeRevealer(true), new FakeProbe(1), Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json"));
        await monitor.RefreshAsync(scan: false);

        Assert.Equal(("Nhà", "2,4 GHz, kênh 6"), (vm.ConnectionText, vm.ConnectionDetail));
        _client.Connection = null;
        await monitor.RefreshAsync(scan: false);
        Assert.Equal(("Chưa kết nối", "Chọn một mạng để kết nối", 0), (vm.ConnectionText, vm.ConnectionDetail, vm.ConnectionPercent));
    });

    private async Task<MainViewModel> Main()
    {
        var monitor = new WifiMonitor(_client);
        var vm = new MainViewModel(monitor, _user, new FakeRevealer(true), new FakeProbe(1), Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json"));
        await monitor.RefreshAsync(scan: false);
        await Ui.Settle();
        return vm;
    }

    private static string Info(MainViewModel vm, string title) => vm.Pages.Single(p => p.Title == title).Info;

    [Fact]
    public Task Menu_shows_counts_without_opening_the_pages() => Ui.Run(async () =>
    {
        _client.AccessPoints.AddRange([Home with { ProfileName = "Nhà" }, Home with { Bssid = "10:AA:BB:CC:DD:09" }, Ap("Quán", "02:00:00:00:01:00", 1)]);
        _client.Profiles.Add(("Nhà", Profile("Nhà")));
        var vm = await Main();
        for (var i = 0; i < 100 && !Info(vm, "Mạng đã lưu").StartsWith('1'); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.Equal(("2 mạng quanh đây", "1 mạng, 1 trong tầm", "Tìm kênh vắng nhất"), (Info(vm, "Mạng xung quanh"), Info(vm, "Mạng đã lưu"), Info(vm, "Phân tích kênh")));
    });

    [Fact]
    public Task Menu_hints_when_the_router_should_change_channel() => Ui.Run(async () =>
    {
        // Trang kênh mặc định mở ở 2,4 GHz, còn lời nhắc phải theo băng tần đang dùng.
        var mine = Wide("Nhà", "10:AA:BB:CC:DD:01", 36, 5210);
        _client.AccessPoints.AddRange([mine, Wide("A", "02:00:00:00:01:00", 36, 5210, -40), Wide("B", "02:00:00:00:02:00", 36, 5210, -40)]);
        _client.Connection = new WifiConnection("Nhà", mine.Ssid, mine.Bssid, WifiSecurity.Wpa2Personal, -50, 866, 780);
        var vm = await Main();

        var channels = vm.Pages.Single(p => p.Title == "Phân tích kênh");
        Assert.True(channels.IsHint);
        Assert.StartsWith("Nên đổi sang kênh ", channels.Info);
        _client.Connection = null;
        await vm.Monitor.RefreshAsync(scan: false);
        Assert.Equal(("Tìm kênh vắng nhất", false), (channels.Info, channels.IsHint));
    });

    [Fact]
    public Task Connection_card_opens_the_quality_page_and_shortcuts_open_any_page() => Ui.Run(async () =>
    {
        var vm = await Main();
        vm.OpenQualityCommand.Execute(null);
        Assert.IsType<QualityViewModel>(vm.Page);
        vm.OpenPageCommand.Execute("3");
        Assert.IsType<SavedNetworksViewModel>(vm.Page);
    });

    [Fact]
    public Task Auto_connect_switch_returns_to_the_real_state_when_the_change_fails() => Ui.Run(async () =>
    {
        var vm = await Saved(new FakeRevealer(true), ("Nhà", Profile("Nhà")));
        var raised = 0;
        vm.PropertyChanged += (_, e) => raised += e.PropertyName == nameof(vm.AutoConnect) ? 1 : 0;
        _client.Profiles[0] = ("Nhà", Profile("Nhà", ProfileScope.CurrentUser)); // Phạm vi đã đổi sau lưng, Windows vẫn báo tự kết nối.

        await vm.ToggleAutoConnectCommand.ExecuteAsync(null);

        Assert.True(raised > 0);
        Assert.Equal(vm.Selected!.Profile.AutoConnect, vm.AutoConnect);
    });

    [Fact]
    public Task Strongest_network_is_first_and_filters_combine() => Ui.Run(async () =>
    {
        var vm = await Networks(Ap("Yếu", "02:00:00:00:01:00", 1, -80), Ap("Mạnh", "02:00:00:00:02:00", 6, -40), Wide("Mạnh", "02:00:00:00:03:00", 36, 5210));

        Assert.Equal("Mạnh", ((NetworkRow)vm.Rows.GetItemAt(0)).Name);
        vm.Search = "mạnh";
        vm.Band = WifiBand.Band5;
        Assert.Equal("02:00:00:00:03:00", vm.Rows.Cast<NetworkRow>().Single().Bssid);
    });

    [Fact]
    public Task Asks_again_after_a_wrong_password_and_never_retries_by_itself() => Ui.Run(async () =>
    {
        var vm = await Networks(Home);
        vm.Selected = (NetworkRow)vm.Rows.GetItemAt(0);
        _client.ConnectError = new WlanConnectException(0x48014, "mismatch");
        _user.Passwords.Enqueue("saimatkhau");

        await vm.ConnectCommand.ExecuteAsync(null);

        Assert.Single(_client.ConnectAttempts);
        Assert.Equal(2, _user.PromptErrors.Count);
        Assert.Null(_user.PromptErrors[0]);
        Assert.NotNull(_user.PromptErrors[1]);
        Assert.Empty(_client.Profiles);
    });

    [Fact]
    public Task Saved_network_connects_without_asking() => Ui.Run(async () =>
    {
        var vm = await Networks(Home with { ProfileName = "Nhà" });
        vm.Selected = (NetworkRow)vm.Rows.GetItemAt(0);

        await vm.ConnectCommand.ExecuteAsync(null);

        Assert.Equal(["Nhà"], _client.ConnectAttempts);
        Assert.Empty(_user.PromptErrors);
        Assert.Contains(("Đã kết nối", false), _user.Notifications);
    });

    [Fact]
    public Task Other_connection_failures_are_reported_without_asking_for_a_password() => Ui.Run(async () =>
    {
        var vm = await Networks(Home with { ProfileName = "Nhà" });
        vm.Selected = (NetworkRow)vm.Rows.GetItemAt(0);
        _client.ConnectError = new WlanConnectException(0x2800B, "out of range");

        await vm.ConnectCommand.ExecuteAsync(null);

        Assert.Empty(_user.PromptErrors);
        Assert.True(_user.Notifications.Single().IsError);
    });

    [Fact]
    public Task Enterprise_networks_point_to_windows_settings() => Ui.Run(async () =>
    {
        var vm = await Networks(Ap("Công ty", "02:00:00:00:01:00", 1, security: WifiSecurity.Wpa2Enterprise));
        vm.Selected = (NetworkRow)vm.Rows.GetItemAt(0);

        Assert.False(vm.ConnectCommand.CanExecute(null));
        Assert.NotNull(vm.ConnectHint);
    });

    [Theory]
    [InlineData(WlanException.AccessDenied, "ms-settings:privacy-location")]
    [InlineData(WlanException.RadioOff, "ms-settings:network-wifi")]
    [InlineData(WlanException.ServiceNotActive, null)]
    public Task Explains_why_nothing_can_be_read(uint code, string? settings) => Ui.Run(async () =>
    {
        _client.ReadError = new WlanException(code, "error");
        var monitor = new WifiMonitor(_client);

        await monitor.RefreshAsync(scan: true);

        Assert.Equal(settings, monitor.Problem!.SettingsUri);
        Assert.False(monitor.IsScanning);
    });

    [Fact]
    public Task Plugging_in_an_adapter_is_noticed() => Ui.Run(async () =>
    {
        var adapter = _client.Interfaces.Single();
        _client.Interfaces.Clear();
        var monitor = new WifiMonitor(_client);
        await monitor.RefreshAsync(scan: true);
        Assert.Equal(WifiProblem.NoAdapter, monitor.Problem);

        var updated = new TaskCompletionSource();
        monitor.Updated += updated.SetResult;
        _client.Interfaces.Add(adapter);
        _client.Raise(new WlanNotification(WlanEvent.InterfacesChanged, adapter.Id));
        await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Null(monitor.Problem);
        Assert.Equal(adapter, monitor.SelectedInterface);

        // Đổi card khi danh sách của card cũ còn đang đọc: kết quả đến muộn không được đè lên card mới.
        monitor.Updated -= updated.SetResult;
        var second = new WlanInterface(Guid.NewGuid(), "USB", false);
        _client.Interfaces.Add(second);
        _client.Profiles.Add(("Card cũ", Profile("Card cũ")));
        await monitor.RefreshAsync(scan: false);
        using var gate = new ManualResetEventSlim();
        _client.OnGetSavedProfiles = id =>
        {
            if (id == adapter.Id)
            {
                gate.Wait(TimeSpan.FromSeconds(5));
            }
        };
        var saved = new SavedNetworksViewModel(monitor, _user, new FakeRevealer(true));
        var late = saved.ActivateAsync();
        await Task.Delay(200); // Để card cũ kịp đọc danh sách của nó.
        _client.Profiles[0] = ("Card mới", Profile("Card mới"));
        monitor.SelectedInterface = second;
        for (var i = 0; i < 100 && saved.Profiles.Count == 0; i++)
        {
            await Task.Delay(20);
        }

        gate.Set();
        await late;
        Assert.Equal("Card mới", Assert.Single(saved.Profiles).Name);
    });

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public Task Forgetting_a_network_needs_confirmation(bool confirm, int remaining) => Ui.Run(async () =>
    {
        var vm = await Saved(new FakeRevealer(true), ("Nhà", Profile("Nhà")));
        vm.Selected = vm.Profiles[0];
        _user.Confirm = confirm;

        await vm.ForgetCommand.ExecuteAsync(null);

        Assert.Equal(remaining, _client.Profiles.Count);
        Assert.Equal(remaining, vm.Profiles.Count);
    });

    [Fact]
    public Task Password_is_requested_only_for_the_selected_network_that_has_one() => Ui.Run(async () =>
    {
        var revealer = new FakeRevealer(approve: false);
        var vm = await Saved(revealer, ("Nhà", Profile("Nhà")), ("Quán", Profile("Quán", password: null)));

        Assert.Empty(revealer.Requests); // Mở trang tự chọn mạng đầu tiên nhưng không được tự đòi mật khẩu.
        vm.Selected = vm.Profiles[1];
        Assert.False(vm.RevealCommand.CanExecute(null));
        vm.Selected = vm.Profiles[0];
        await vm.RevealCommand.ExecuteAsync(null);

        Assert.Equal(["Nhà"], revealer.Requests);
        Assert.Contains(("Chưa xem mật khẩu", false), _user.Notifications);
    });

    [Fact]
    public Task Changes_priority_and_auto_connect_of_the_selected_network() => Ui.Run(async () =>
    {
        var vm = await Saved(new FakeRevealer(true), ("A", Profile("A")), ("B", Profile("B")));
        vm.Selected = vm.Profiles[1];
        Assert.False(vm.MoveDownCommand.CanExecute(null));

        await vm.MoveUpCommand.ExecuteAsync(null);
        await vm.ToggleAutoConnectCommand.ExecuteAsync(null);

        Assert.Equal(["B", "A"], vm.Profiles.Select(p => p.Name));
        Assert.Equal([false, true], vm.Profiles.Select(p => p.Profile.AutoConnect));
        Assert.Equal("B", vm.Selected!.Name);
    });

    [Fact]
    public Task Networks_managed_by_an_organization_are_read_only() => Ui.Run(async () =>
    {
        var vm = await Saved(new FakeRevealer(true), ("Công ty", Profile("Công ty", ProfileScope.GroupPolicy)), ("Nhà", Profile("Nhà")));

        vm.Selected = vm.Profiles[0];
        Assert.False(vm.ForgetCommand.CanExecute(null) || vm.ToggleAutoConnectCommand.CanExecute(null) || vm.MoveDownCommand.CanExecute(null));
        vm.Selected = vm.Profiles[1];
        Assert.False(vm.MoveUpCommand.CanExecute(null));
    });

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public Task Pings_the_router_only_when_allowed(bool allowed, int calls) => Ui.Run(async () =>
    {
        _client.AccessPoints.Add(Home);
        _client.Connection = new WifiConnection("Nhà", Home.Ssid, Home.Bssid, WifiSecurity.Wpa2Personal, -50, 866, 780);
        var monitor = new WifiMonitor(_client);
        await monitor.RefreshAsync(scan: false);
        var probe = new FakeProbe(3);
        var vm = new QualityViewModel(monitor, probe, () => new AppSettings(MeasureLatency: allowed));

        await vm.SampleAsync();

        Assert.Equal(calls, probe.Calls);
        Assert.True(vm.IsConnected);
        Assert.Equal(Grade.Excellent, vm.Overall);
        Assert.Equal([Grade.Excellent, allowed ? Grade.Excellent : null, allowed ? Grade.Excellent : null, null], vm.Metrics.Select(m => m.Grade));
    });

    [Fact]
    public void Settings_survive_a_restart_and_a_corrupted_file()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "settings.json");
        try
        {
            new AppSettings(AppTheme.Dark, 30, false, CompactMenu: true).Save(path);
            Assert.Equal(new AppSettings(AppTheme.Dark, 30, false, CompactMenu: true), AppSettings.Load(path));

            File.WriteAllText(path, "{ hỏng");
            Assert.Equal(new AppSettings(), AppSettings.Load(path));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    /// <summary>Khóa yêu cầu "không gửi dữ liệu ra ngoài": thêm HTTP hay socket vào ứng dụng là test này đỏ.</summary>
    [Fact]
    public void App_does_not_reference_any_internet_client()
    {
        var references = new[] { typeof(App).Assembly, typeof(IWlanClient).Assembly }.SelectMany(a => a.GetReferencedAssemblies()).Select(a => a.Name);

        Assert.DoesNotContain(references, name => name is "System.Net.Http" or "System.Net.Sockets" or "System.Net.WebClient" or "System.Net.Requests" or "System.Net.WebSockets.Client" or "System.Net.Mail");
    }
}
