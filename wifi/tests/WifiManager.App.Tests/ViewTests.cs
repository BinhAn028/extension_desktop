using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WifiManager.App.Services;
using WifiManager.App.Views;
using WifiManager.Core;
using WifiManager.Core.Tests;
using static WifiManager.Core.Tests.TestNetworks;

namespace WifiManager.App.Tests;

/// <summary>Mở giao diện thật (ngoài màn hình) để bắt lỗi XAML, vốn chỉ xuất hiện khi chạy.</summary>
public class ViewTests
{
    private static readonly string? SnapshotFolder = Environment.GetEnvironmentVariable("WIFI_SNAPSHOTS");

    private static FakeWlanClient Neighborhood()
    {
        var home = Ap("Nhà Mình", "10:AA:BB:CC:DD:01", 6, -52, profile: "Nhà Mình");
        var client = new FakeWlanClient { Connection = new WifiConnection("Nhà Mình", home.Ssid, home.Bssid, WifiSecurity.Wpa2Personal, -52, 286.8, 240) };
        client.AccessPoints.AddRange(
        [
            home,
            Wide("Nhà Mình", "10:AA:BB:CC:DE:05", 36, 5210, -61),
            Ap("Tầng 3 & Gác", "02:00:00:00:01:00", 6, -58, security: WifiSecurity.Wpa2Personal | WifiSecurity.Wpa3Personal),
            Ap("Cà phê Góc Phố", "02:00:00:00:02:00", 6, -66, security: WifiSecurity.Open),
            Ap("Camera cũ", "02:00:00:00:03:00", 1, -74, security: WifiSecurity.Wep, generation: 0),
            Ap("Văn phòng", "02:00:00:00:04:00", 1, -63, security: WifiSecurity.Wpa2Enterprise),
            Ap("Hàng xóm", "02:00:00:00:05:00", 3, -80, 40, center: 2432),
            Wide("Studio", "02:00:00:00:06:00", 149, 5775, -70),
            Ap("Phòng họp 6E", "02:00:00:00:07:00", 37, -68, 160, WifiBand.Band6, 6185, WifiSecurity.Wpa3Personal),
        ]);
        foreach (var (name, scope) in new[] { ("Nhà Mình", ProfileScope.AllUsers), ("Văn phòng", ProfileScope.GroupPolicy), ("Khách sạn Biển", ProfileScope.CurrentUser) })
        {
            client.Profiles.Add((name, new ProfileDocument(WlanProfileXml.Create(Ssid.FromText(name), new("WPA2PSK", "AES"), "matkhau123", name != "Khách sạn Biển"), scope)));
        }

        return client;
    }

    private static async Task Snapshot(Window window, string name)
    {
        await Ui.Settle();
        window.UpdateLayout();
        if (SnapshotFolder is null)
        {
            return;
        }

        await Task.Delay(600); // Chờ biểu đồ phổ chạy xong chuyển động.

        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(Path.Combine(SnapshotFolder, name + ".png"));
        encoder.Save(file);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => VisualTreeHelper.GetChild(root, i))
            .SelectMany(child => Descendants(child).Prepend(child));

    /// <summary>DataGrid âm thầm bóp cột khi thiếu chỗ, làm mất chữ; mọi cột phải giữ đủ bề rộng đã định.</summary>
    private static void AssertColumnsFit(DependencyObject root)
    {
        foreach (var table in Descendants(root).OfType<DataGrid>())
        {
            Assert.All(table.Columns, c => Assert.True(c.ActualWidth >= (c.Width.IsStar ? c.MinWidth : c.Width.Value), $"Cột \"{c.Header}\" chỉ còn {c.ActualWidth}"));
            Assert.True(table.Columns.Sum(c => c.ActualWidth) <= table.ActualWidth, "Bảng rộng hơn khung");
        }
    }

    private static T OffScreen<T>(T window)
        where T : Window
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = -10_000;
        window.ShowInTaskbar = window.ShowActivated = false;
        return window;
    }

    [Theory]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.Dark)]
    public Task Every_page_opens_without_binding_errors(AppTheme theme) => Ui.Run(async () =>
    {
        var errors = new BindingErrors();
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var client = Neighborhood();
            var window = OffScreen(new MainWindow(client, new FakeProbe(3, 4, 2, 9, 3, null, 5), Path.Combine(folder.FullName, "settings.json")));
            var vm = window.ViewModel;
            vm.Settings.AutoScanSeconds = 0;
            vm.Settings.Theme = theme;
            window.Show();
            // Nút chính của WPF-UI phải lấy màu nhấn chung, không lấy màu của Windows.
            Assert.Equal(((System.Windows.Media.SolidColorBrush)Application.Current.Resources["W.Accent"]).Color, (System.Windows.Media.Color)Application.Current.Resources["SystemAccentColorPrimary"]);
            for (var i = 0; i < 24; i++)
            {
                client.AccessPoints[0] = client.AccessPoints[0] with { RssiDbm = -52 - (int)(7 * Math.Sin(i / 3.0)) };
                await vm.Monitor.RefreshAsync(scan: true);
            }

            foreach (var page in vm.Pages)
            {
                vm.Page = page;
                if (page is ViewModels.QualityViewModel quality)
                {
                    // Lần lấy mẫu khi mở trang có thể còn đang chạy, nên chờ đủ số mẫu thay vì đếm số lần gọi.
                    for (var i = 0; quality.SignalValues.Count < 90 && i < 5000; i++)
                    {
                        client.Connection = client.Connection! with { RssiDbm = -52 - (int)(6 * Math.Sin(quality.SignalValues.Count / 7.0)) };
                        await quality.SampleAsync();
                        await Ui.Settle();
                    }

                    Assert.Equal(90, quality.SignalValues.Count);
                }

                await Snapshot(window, $"{theme}-{vm.Pages.ToList().IndexOf(page)}");
                AssertColumnsFit(window);
            }

            vm.Settings.CompactMenu = true;
            Assert.True(window.IsCompact);
            await Snapshot(window, $"{theme}-compact");
            vm.Settings.CompactMenu = false;
            Assert.False(window.IsCompact);

            vm.Page = vm.Pages[0];
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            await Snapshot(window, $"{theme}-narrow");
            Assert.True(window.IsCompact);
            var levels = Descendants(window).OfType<DataGrid>().Single().Items.Cast<ViewModels.NetworkRow>().Select(r => r.RssiDbm).ToList();
            Assert.Equal(levels.OrderDescending(), levels); // Quay lại trang vẫn phải xếp theo sóng mạnh nhất.
            AssertColumnsFit(window);

            window.Close();
        }
        finally
        {
            folder.Delete(recursive: true);
            errors.Dispose();
        }

        Assert.Empty(Application.Current.Windows); // Không cửa sổ nào ngoài cửa sổ của test này.
        Assert.Empty(errors.Messages);
    });

    [Fact]
    public Task Missing_adapter_is_explained_on_screen() => Ui.Run(async () =>
    {
        using var errors = new BindingErrors();
        var client = new FakeWlanClient();
        client.Interfaces.Clear();
        var window = OffScreen(new MainWindow(client, new FakeProbe(1), Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")));
        window.Show();
        await window.ViewModel.Monitor.RefreshAsync(scan: true);
        Assert.Equal("Wi-Fi chưa sẵn sàng", window.ViewModel.ConnectionDetail);
        await Snapshot(window, "no-adapter");
        window.Close();

        Assert.Empty(errors.Messages);
    });

    [Fact]
    public Task Connect_dialog_stays_open_and_explains_until_the_password_is_valid() => Ui.Run(async () =>
    {
        var window = OffScreen(new MainWindow(Neighborhood(), new FakeProbe(1), Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")));
        window.Show();
        var answer = window.AskConnectAsync(Ap("Nhà", "10:AA:BB:CC:DD:01", 6), "Sai mật khẩu, hoặc router từ chối xác thực.");
        await Task.Delay(400, TestContext.Current.CancellationToken);
        var dialog = Assert.IsType<Wpf.Ui.Controls.ContentDialog>(window.Dialogs.Content);
        var form = Assert.IsType<ConnectForm>(dialog.Content);
        Assert.True(dialog.IsPrimaryButtonEnabled); // WPF-UI ẩn hẳn nút bị tắt, người dùng sẽ không biết bấm vào đâu.

        form.Password.Password = "ngan";
        dialog.Hide(Wpf.Ui.Controls.ContentDialogResult.Primary);
        await Snapshot(window, "connect-dialog");
        Assert.False(answer.IsCompleted);
        Assert.NotEqual("", form.Problem.Text);

        form.Password.Password = "matkhau123";
        Assert.Equal("", form.Problem.Text);
        dialog.Hide(Wpf.Ui.Controls.ContentDialogResult.Primary);
        Assert.Equal(new ConnectRequest("matkhau123", true), await answer.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        var cancelled = window.AskConnectAsync(Ap("Nhà", "10:AA:BB:CC:DD:01", 6), null);
        await Ui.Settle();
        ((Wpf.Ui.Controls.ContentDialog)window.Dialogs.Content!).Hide(Wpf.Ui.Controls.ContentDialogResult.None);
        Assert.Null(await cancelled.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        window.Close();
    });

    [Fact]
    public Task Reveal_window_shows_the_password_or_the_reason_it_cannot() => Ui.Run(async () =>
    {
        var shown = OffScreen(new RevealWindow("Nhà Mình", () => "matkhau123"));
        shown.Show();
        await Snapshot(shown, "reveal");
        Assert.Equal("matkhau123", shown.PasswordText.Text);
        shown.Close();

        var denied = OffScreen(new RevealWindow("Nhà Mình", () => null));
        denied.Show();
        await Snapshot(denied, "reveal-denied");
        Assert.Equal("", denied.PasswordText.Text);
        Assert.Equal(Visibility.Visible, denied.Problem.Visibility);
        denied.Close();
    });

    private sealed class BindingErrors : TraceListener
    {
        public BindingErrors()
        {
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
            PresentationTraceSources.DataBindingSource.Listeners.Add(this);
        }

        public List<string> Messages { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message) => Messages.Add(message ?? "");

        protected override void Dispose(bool disposing) => PresentationTraceSources.DataBindingSource.Listeners.Remove(this);
    }
}
