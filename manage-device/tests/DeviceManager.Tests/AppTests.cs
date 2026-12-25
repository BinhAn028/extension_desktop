using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DeviceManager.App;
using DeviceTools.Theme;
using DeviceManager.App.ViewModels;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apple;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Hardware;
using DeviceManager.Core.Network;
using DeviceManager.Core.Optimize;
using DeviceManager.Core.Storage;
using Xunit;
using Page = DeviceManager.App.ViewModels.Page;

[assembly: AvaloniaTestApplication(typeof(DeviceManager.Tests.TestApp))]

namespace DeviceManager.Tests;

public static class TestApp
{
    // Vẽ giả lập, không tạo ảnh. Chỉ kiểm tra cây điều khiển và kích thước.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<global::DeviceManager.App.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });
}

public class AppTests : IDisposable
{
    private sealed class FakePlatform : ILocalPlatform
    {
        public FakeFiles Tree { get; } = FakeFiles.Example();
        public List<string> Trashed { get; } = [];
        public List<string> Opened { get; } = [];
        public Dictionary<string, ActionOutcome> Outcomes { get; } = [];
        public int Samples { get; private set; }
        public int SkippedSeconds { get; set; }
        public Exception? AppsError { get; set; }
        public bool DrivesReadOnUi { get; private set; }

        public string Name => "Máy thử";
        public IReadOnlyList<Place> PlaceList { get; set; } = [];
        public IReadOnlyList<Place> Places() => PlaceList;
        public SystemState State() => new(TimeSpan.FromDays(9), false, false);
        SystemState? ILocalPlatform.State() => State();
        public IDirectoryLister Files => Tree;
        public IReadOnlyList<DriveSpace> Drives()
        {
            DrivesReadOnUi |= Dispatcher.UIThread.CheckAccess();
            return [new(Path.GetPathRoot(FakeFiles.Root)!, "Dữ liệu", 1000 * FakeFiles.MiB, 50 * FakeFiles.MiB, true)];
        }
        public IReadOnlyList<Reading> Hardware() => [new("CPU", "Thử", MeasureStatus.Measured, "Test", DateTimeOffset.Now, "Ghi chú"), new("Pin", "Không có", MeasureStatus.Unsupported, "Test")];
        public IReadOnlyList<DiskHealth> Disks() => [new("Ổ SATA", "SSD"), new("Ổ thử", "SSD NVMe", 40, 100, 100, 10, 1, 1, 0)];
        public TrashInfo Trash() => new(2L << 30, 7);
        public IReadOnlyList<StartupItem> StartupItems() => [new("Đám mây", @"C:\cloud.exe /auto", "Của bạn", true), new("Cũ", "old.exe", "Mọi tài khoản", false)];
        public IReadOnlyList<InstalledApp> InstalledApps() => AppsError is null ? [new("Ứng dụng", "Hãng", "1", null)] : throw AppsError;
        public IReadOnlyList<Reading> WifiDetails(LinkInfo link) => [];
        public void OpenSettings(string uri) => Opened.Add(uri);
        public void ShowInFolder(string path) => Opened.Add(path);
        public void OpenTrash() => Opened.Add("trash");
        public string? ProtectedReason(string path) => null;
        public int CloseRequests { get; private set; }
        public IReadOnlyDictionary<ProcessKey, long> AliveMemory(IReadOnlyCollection<ProcessKey> keys) => keys.ToDictionary(k => k, _ => 100L);
        public Task<ActionOutcome> CloseAsync(IReadOnlyCollection<ProcessKey> keys, CancellationToken stop)
        {
            CloseRequests++;
            return Task.FromResult(new ActionOutcome(ActionStatus.Done, "Đã thoát"));
        }

        public SystemRaw Sample()
        {
            var i = ++Samples;
            var second = i * 2 + SkippedSeconds;
            return new SystemRaw(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero).AddSeconds(second), TimeSpan.FromSeconds(second), i * 50, i * 200, 1000, 500, 500, 1000, 10, null,
                [new(new(1, 1), "Trình duyệt", "browser", ProcessState.Window, i * 20, 100, 0, 0), new(new(2, 1), "Trình duyệt", "browser", ProcessState.Background, i * 10, 50, 0, 0),
                 new(new(3, 1), "svchost.exe", null, ProcessState.Service, 0, 10, 0, 0)]);
        }

        public FileIdentity? Identify(string path) => Tree.Folders[FakeFiles.Root].Where(f => FakeFiles.At(f.Name) == path && !Trashed.Contains(path)).Select(f => (FileIdentity?)new FileIdentity(f.Size, f.ModifiedUtc, f.FileId)).FirstOrDefault();

        public Task<ActionOutcome> TrashAsync(string path)
        {
            var outcome = Outcomes.GetValueOrDefault(Path.GetFileName(path)) ?? new ActionOutcome(ActionStatus.Done, "Đã chuyển vào Thùng rác.");
            if (outcome.Status == ActionStatus.Done) Trashed.Add(path);
            return Task.FromResult(outcome);
        }
    }

    private static readonly DeviceTarget Phone = new("SM A515F (…3ABC)", new AndroidDevice("R58M123ABC", "SM A515F", AndroidState.Ready, true));
    private readonly FakePlatform _platform = new();
    private readonly FakeApple _apple = new();
    public void Dispose() => _apple.Dispose();
    private MainViewModel Create() => new(new AppServices(_platform, _ => null, () => Task.FromResult<IReadOnlyList<string>>([FakeFiles.Root]), _ => Task.FromResult<string?>(null))) { Apple = new AppleUsb(_apple.Address) };

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task Idle(MainViewModel vm)
    {
        for (var i = 0; i < 500 && (vm.Session.Running.Count > 0 || i < 3); i++) await Task.Delay(10);
        Assert.Empty(vm.Session.Running);
    }

    private static async Task<StoragePage> ScanAsync(MainViewModel vm)
    {
        vm.Go(Page.Storage);
        var page = (StoragePage)vm.Current;
        await page.AddFoldersCommand.ExecuteAsync(null);
        await page.ScanCommand.ExecuteAsync(null);
        return page;
    }

    [AvaloniaFact]
    public async Task Every_page_fits_the_window_at_each_zoom_and_every_control_has_a_name()
    {
        var vm = Create();
        vm.Devices.Add(Phone);
        await vm.FindPhonesCommand.ExecuteAsync(null); // Chưa có adb vẫn tìm thấy iPad; máy Android không còn thì bỏ khỏi danh sách.
        var ipad = Assert.Single(vm.Devices, d => !d.IsLocal);
        Assert.Contains("Thấy 1 thiết bị", vm.Notice);
        var untrusted = ipad with { Apple = ipad.Apple! with { State = AppleState.NotTrusted } };
        vm.Devices.Add(Phone);
        vm.Devices.Add(untrusted);
        _platform.Tree.Copy("trùng 1.zip", 1, 1).Copy("trùng 2.zip", 1, 1);
        _platform.Tree.Folder(FakeFiles.Root, "Tạm").File(FakeFiles.At("Tạm"), "cũ.tmp", 3L << 30);
        _platform.PlaceList = [new(PlaceKind.Temp, "Thư mục tạm", [FakeFiles.At("Tạm")]), new(PlaceKind.Cache, "npm", [FakeFiles.At("Tạm")], "Chạy npm cache clean --force."), new(PlaceKind.VirtualDisk, "WSL", [FakeFiles.At("Tạm", "cũ.tmp")])];
        await (await ScanAsync(vm)).Duplicates.Find();
        vm.Go(Page.Network);
        ((NetworkPage)vm.Current).AskSpeedCommand.Execute(null);
        vm.Go(Page.Apps);
        for (var i = 0; i < 12; i++) await vm.TickAsync();
        ((AppsPage)vm.Current).Selected = ((AppsPage)vm.Current).Rows[0];
        var problems = new List<string>();
        foreach (var device in new[] { vm.Devices[0], Phone, ipad, untrusted })
        {
            vm.Device = device;
            foreach (var (width, height, zoom) in new[] { (1180.0, 800.0, 0), (820.0, 560.0, 0), (1180.0, 800.0, 2) })
            {
                vm.ZoomIndex = zoom;
                var window = new MainWindow { DataContext = vm, Width = width, Height = height };
                window.Show();
                foreach (var (item, tab) in vm.Pages.SelectMany(p => Enumerable.Range(0, p.Page == Page.Apps && device.IsLocal ? 3 : 1).Select(t => (p, t))))
                {
                    vm.Go(item.Page);
                    if (vm.Current is AppsPage apps) apps.Tab = tab;
                    await Idle(vm);
                    Settle(window);
                    Assert.NotEmpty(vm.Current.Title);
                    if (device == ipad && vm.Current is OverviewPage overview) Assert.Equal([("Còn 2,98 GiB", "Sắp đầy"), ("81%", null)], overview.Cards.Select(c => (c.Value.Replace('.', ','), c.State)));
                    if (device == ipad && vm.Current is HardwarePage hardware) Assert.Equal(5, hardware.Readings.Count(r => r.IsMeasured));
                    if (device == ipad && vm.Current is SuggestionsPage analysis) Assert.Equal(["phone-space"], analysis.Cards.Select(c => c.Suggestion.Id));
                    if (vm.Current is SuggestionsPage suggestions)
                    {
                        foreach (var card in suggestions.Cards) card.ShowsDetail = true;
                        Settle(window);
                    }
                    var where = $"{item.Page} thẻ {tab} {device.System} {width}x{height} zoom {zoom}";
                    foreach (var row in window.GetVisualDescendants().OfType<ListBoxItem>().Where(r => r.IsEffectivelyVisible))
                        if (Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(row).GetName() is var spoken && (string.IsNullOrWhiteSpace(spoken) || spoken.Contains('{') || spoken.Contains("DeviceManager.")))
                            problems.Add($"{where}: dòng danh sách đọc thành \"{spoken}\"");
                    foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is Button or CheckBox or ComboBox or TextBox or ListBox && c.TemplatedParent is null))
                    {
                        var name = AutomationProperties.GetName(control) ?? (control as ContentControl)?.Content as string;
                        if (string.IsNullOrWhiteSpace(name)) problems.Add($"{where}: {control.GetType().Name} không có tên");
                        if (control.TranslatePoint(new Point(control.Bounds.Width, 0), window) is { } right && right.X > width + 1) problems.Add($"{where}: {name} tràn phải ({right.X:0})");
                    }
                }
                window.DataContext = null;
                window.Close();
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems.Distinct().Take(20)));
    }

    [AvaloniaFact]
    public void The_menu_shrinks_to_named_icons_when_space_is_short_or_on_request()
    {
        var vm = Create();
        var window = new MainWindow { DataContext = vm, Width = 1180, Height = 800 };
        window.Show();
        var menu = window.FindControl<ListBox>("Navigation")!;
        void Check(double width, bool compact)
        {
            Settle(window);
            Assert.Equal(width, menu.Bounds.Width);
            Assert.Equal(width, window.FindControl<Button>("DisplayButton")!.Bounds.Width + 12); // Hai khối thẳng mép nhau.
            var items = menu.GetVisualDescendants().OfType<ListBoxItem>().ToList();
            Assert.Equal(vm.Pages.Select(p => p.Title), items.Select(AutomationProperties.GetName));
            foreach (var item in items)
            {
                var entry = (NavigationItem)item.DataContext!;
                Assert.Equal(compact ? [] : new[] { entry.Group, entry.Title, entry.Info }.OfType<string>(), item.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
                Assert.NotNull(Assert.Single(item.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>(), p => p.IsVisible).Data);
            }
        }
        Check(232, false);
        vm.ZoomIndex = 2;
        Check(52, true);
        vm.ZoomIndex = 0;
        Check(232, false);
        var toggle = window.FindControl<Button>("CollapseButton")!;
        window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.Control);
        Check(52, true);
        window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.Control);
        Check(232, false);
        window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.Control);
        Assert.Equal(Page.Apps, vm.Navigation.Page);

        // Bấm tên nhóm không mở trang; bấm vào mục thì mở.
        Settle(window);
        void Click(Func<Visual, bool> match)
        {
            var target = menu.GetVisualDescendants().First(match);
            var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Settle(window);
        }
        Click(v => v is TextBlock { Text: "Đo và kiểm tra" });
        Assert.Equal(Page.Apps, vm.Navigation.Page);
        Click(v => v is TextBlock { Text: "Hiệu năng" });
        Assert.Equal(Page.Performance, vm.Navigation.Page);

        // Dòng thông tin: số thật của máy này, và nói rõ khi trang chưa dùng được với điện thoại.
        for (var i = 0; i < 200 && !vm.Pages[1].Info.Contains("còn"); i++) { Thread.Sleep(5); Settle(window); }
        Assert.EndsWith("còn 50 MiB", vm.Pages[1].Info);
        vm.Devices.Add(Phone);
        vm.Device = Phone;
        Assert.Equal("Chưa có cho điện thoại", vm.Pages[1].Info);
        vm.Device = vm.Devices[0];
        window.Width = 820;
        Check(52, true);
        Assert.False(toggle.IsVisible); // Đang hẹp thì không mở rộng được, nên không mời bấm.
        window.Close();
    }

    /// <summary>Ba app dùng ba bộ giao diện khác nhau nên màu phải chép tay. Test này báo khi có nơi bị lệch.</summary>
    [Fact]
    public void Theme_wifi_and_DESIGN_md_share_one_palette()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourceFile())!, "../../.."));
        Assert.SkipUnless(File.Exists(Path.Combine(root, "theme/DESIGN.md")), "Chỉ chạy được khi có mã nguồn.");
        var theme = File.ReadAllText(Path.Combine(root, "theme/Theme.axaml"));
        var design = Colors(File.ReadAllText(Path.Combine(root, "theme/DESIGN.md")), "^  ([a-z0-9-]+): \"(#\\w{6})\"");
        foreach (var name in new[] { "Light", "Dark" })
        {
            var start = theme.IndexOf($"<ResourceDictionary x:Key=\"{name}\">", StringComparison.Ordinal);
            var avalonia = Colors(theme[start..theme.IndexOf("</ResourceDictionary>", start, StringComparison.Ordinal)], "x:Key=\"W\\.(\\w+)\" Color=\"(#\\w{6})\"");
            var wpf = Colors(File.ReadAllText(Path.Combine(root, $"wifi/src/WifiManager.App/Themes/{name}.xaml")), "x:Key=\"W\\.(\\w+)\" Color=\"(#\\w{6})\"");
            Assert.Equal(22, avalonia.Count);
            string[] only = ["Field", "AccentHover", "OnAccent"]; // WPF-UI tự tính các màu này cho wifi.
            Assert.All(avalonia.Where(c => !only.Contains(c.Key)), c => Assert.Equal((c.Key, wpf[c.Key]), (c.Key, c.Value)));
            foreach (var (key, color) in wpf.Concat(avalonia.Where(c => only.Contains(c.Key))))
            {
                var token = System.Text.RegularExpressions.Regex.Replace(key, "(?<=[a-z])(?=[A-Z])", "-").ToLowerInvariant() + (name == "Dark" ? "-dark" : "");
                Assert.Equal((token, color), (token, design.GetValueOrDefault(token)));
            }
        }

        static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
        static Dictionary<string, string> Colors(string text, string pattern) =>
            System.Text.RegularExpressions.Regex.Matches(text, pattern, System.Text.RegularExpressions.RegexOptions.Multiline).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
    }

    [AvaloniaFact]
    public async Task Theme_text_size_and_device_are_chosen_from_flyouts_that_follow_the_window()
    {
        static double Luminance(IBrush? brush)
        {
            double Channel(byte v) => v / 255.0 is var c && c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            var color = ((ISolidColorBrush)brush!).Color;
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }
        var vm = Create();
        await ScanAsync(vm); // Để trang Dung lượng hiện ô chọn.
        vm.Devices.Add(Phone);
        var window = new MainWindow { DataContext = vm, Width = 1180, Height = 800 };
        window.Show();
        var display = window.FindControl<Button>("DisplayButton")!;
        display.Flyout!.ShowAt(display);
        Settle(window);
        var box = window.FindControl<ListBox>("ThemeBox")!;
        foreach (var (index, theme) in new[] { (2, ThemeVariant.Dark), (1, ThemeVariant.Light) })
        {
            box.SelectedIndex = index;
            Settle(window);
            Assert.Equal(theme, window.ActualThemeVariant);
            Assert.Equal(3, box.GetRealizedContainers().Count());
            Assert.All(box.GetRealizedContainers(), item => Assert.Equal(theme, item.ActualThemeVariant));
            var (back, text) = (Luminance(window.Background), Luminance(window.Foreground));
            Assert.Equal(theme == ThemeVariant.Dark, back < text);
            Assert.True((Math.Max(back, text) + 0.05) / (Math.Min(back, text) + 0.05) >= 4.5);
            // Mỗi trang một màu, và chữ hay biểu tượng nào cũng phải đọc được trên nền của nó, ở cả hai chế độ.
            static double Contrast(IBrush? a, IBrush? b) => (Math.Max(Luminance(a), Luminance(b)) + 0.05) / (Math.Min(Luminance(a), Luminance(b)) + 0.05);
            IBrush Brush(string key) => (IBrush)window.FindResource(window.ActualThemeVariant, key)!;
            var hues = new HashSet<Color>();
            var checks = 0;
            var chips = new HashSet<string>();
            var scroller = window.FindControl<ScrollViewer>("Scroller")!;
            foreach (var entry in vm.Pages)
            {
                vm.Go(entry.Page);
                for (var i = 0; i < 100 && vm.Session.Running.Count > 0; i++) await Task.Delay(10);
                Settle(window);
                foreach (var chip in scroller.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("chip") && b.IsEffectivelyVisible))
                {
                    Assert.True(Contrast(chip.Background, ((TextBlock)chip.Child!).Foreground) >= 4.5, $"{((TextBlock)chip.Child!).Text} {theme}");
                    chips.Add(((TextBlock)chip.Child!).Text!);
                }
                var solid = PageColor.GetSolid(scroller);
                if (scroller.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(c => c.IsEffectivelyVisible) is { } check)
                {
                    check.IsChecked = true;
                    Settle(window);
                    Assert.Equal(((ISolidColorBrush)Brush("W.Accent")).Color, ((ISolidColorBrush)check.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "NormalRectangle").Background!).Color);
                    checks++;
                }
                Assert.Same(Brush($"P.{entry.Page}"), solid);
                Assert.True(hues.Add(((ISolidColorBrush)solid!).Color));
                Assert.All(scroller.GetVisualDescendants().OfType<TextBlock>().Where(h => h.Classes.Contains("heading")), h => Assert.Same(solid, h.Foreground));
                Assert.All(new[] { "W.Surface", "W.Panel" }, key => Assert.True(Contrast(solid, Brush(key)) >= 4.5, $"{entry.Page} {theme} {key}"));
                foreach (var container in window.FindControl<ListBox>("Navigation")!.GetRealizedContainers().Cast<ListBoxItem>())
                {
                    var tile = container.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("tile"));
                    var icon = tile.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.IsVisible);
                    Assert.Equal(container.IsSelected, ReferenceEquals(tile.Background, solid));
                    Assert.True(Contrast(tile.Background, icon.Fill) >= 4.5, $"Biểu tượng {((NavigationItem)container.DataContext!).Page} {theme}");
                    if (container.IsSelected) Assert.True(Contrast(PageColor.GetTint(tile), Brush("W.Ink2")) >= 4.5, $"Dòng thông tin {entry.Page} {theme}");
                }
            }
            Assert.True(checks > 0);
            Assert.Superset(new HashSet<string> { "Sắp đầy", "Nên sao lưu ngay", "Có thể dọn" }, chips);
            Assert.All(new[] { "W.Accent", "W.AccentHover" }, key => Assert.True(Contrast(Brush(key), Brush("W.OnAccent")) >= 4.5));
            Assert.True(Contrast(Brush("W.Accent"), Brush("W.Thumb")) >= 4.5);
        }
        box.SelectedIndex = 0;
        Assert.Equal(ThemeVariant.Default, vm.Theme);

        // Bảng xổ nằm ngoài vùng phóng của cửa sổ nhưng chữ bên trong vẫn phải to đúng một lần.
        window.FindControl<ListBox>("ZoomBox")!.SelectedIndex = 2;
        Settle(window);
        Assert.Equal(2, box.TransformToVisual(TopLevel.GetTopLevel(box)!)!.Value.M11, 3);
        // Lúc này menu đã thu gọn; chữ trong bảng không được ẩn theo chữ của nút.
        Assert.Contains("compact", display.Classes);
        Assert.All(box.GetVisualDescendants().OfType<TextBlock>(), text => Assert.True(text.IsEffectivelyVisible));
        display.Flyout.Hide();
        vm.ZoomIndex = 0;

        var device = window.FindControl<Button>("DeviceButton")!;
        device.Flyout!.ShowAt(device);
        Settle(window);
        Assert.True(device.Flyout.IsOpen); // Mở ra không được tự đóng.
        window.FindControl<ListBox>("DeviceBox")!.SelectedItem = Phone;
        Settle(window);
        Assert.Equal((Phone, false), (vm.Device, device.Flyout.IsOpen));
        window.Close();
    }

    [AvaloniaFact]
    public async Task AC01_the_filter_survives_changing_the_view_without_rescanning()
    {
        var page = await ScanAsync(Create());
        var reads = _platform.Tree.Reads;
        page.Size = page.Sizes[1];
        page.View = page.Views[1];
        await page.RefreshAsync();
        Assert.Equal(["▸ Video", "▸ Tài liệu"], page.Rows.Select(r => r.Name));
        page.Selected = page.Rows[1];
        Assert.False(page.PickFileCommand.CanExecute(null));
        await page.OpenRow();
        Assert.Equal(["a.pdf", "b.PDF"], page.Rows.Select(r => r.Name));
        await page.GoUp();
        Assert.Equal(2, page.Rows.Count);

        // "99.5" và "99,5" đều là số lẻ, còn "1.000" là một nghìn, dù máy đặt vùng nào.
        page.View = page.Views[3];
        page.Size = page.Sizes[4];
        foreach (var (text, rows) in new[] { ("99.5", 3), ("99,5", 3), ("1.000", 1), ("1,000", 1) })
        {
            page.MinMiB = text;
            await page.RefreshAsync();
            Assert.Equal((text, rows), (text, page.Rows.Count));
        }
        Assert.Equal(reads, _platform.Tree.Reads);

        // Về tới thư mục gốc là hết đường lên.
        _platform.Tree.Folder(FakeFiles.Root, "sub").File(FakeFiles.At("sub"), "x", 1);
        await page.ScanCommand.ExecuteAsync(null);
        page.Size = page.Sizes[0];
        page.View = page.Views[0];
        await page.RefreshAsync();
        Assert.False(page.CanGoUp);
        page.Selected = page.Rows.Single(r => r.Row.Kind == RowKind.Folder);
        await page.OpenRow();
        Assert.True(page.CanGoUp);
        await page.GoUp();
        Assert.False(page.CanGoUp);
        Assert.False(_platform.DrivesReadOnUi); // Ổ đang ngủ trả lời chậm; đọc ở luồng giao diện là đứng cửa sổ.
    }

    private async Task<(MainViewModel, SuggestionsPage, IReadOnlyList<TargetItem>)> WithSuggestions()
    {
        foreach (var name in new[] { "1.msi", "2.msi", "3.msi", "4.msi", "5.msi" }) _platform.Tree.File(FakeFiles.Root, name, 10);
        var vm = Create();
        await ScanAsync(vm);
        vm.Go(Page.Suggestions);
        await Idle(vm);
        var page = (SuggestionsPage)vm.Current;
        return (vm, page, page.Cards.Single(c => c.Suggestion.Id == "installers").Items);
    }

    [AvaloniaFact]
    public async Task AC17_applying_one_row_ignores_the_ticked_ones_and_AC18_hidden_picks_stay_in_the_preview()
    {
        var (_, page, items) = await WithSuggestions();
        Assert.Equal(5, items.Count);
        Assert.DoesNotContain(items, i => i.IsSelected);
        Assert.False(page.ApplySelectedCommand.CanExecute(null));

        (items[0].IsSelected, items[1].IsSelected) = (true, true);
        page.ApplyOne(items[2]);
        Assert.Equal(items[2].Target, Assert.Single(page.Preview!.Items).Target);
        page.CancelPreview();
        Assert.Equal(2, page.SelectedCount);

        page.Text = "5.msi";
        Assert.Contains("đang ẩn 4", items[0].Card.SelectionText);
        page.SelectAllCommand.Execute(items[0].Card); // Chỉ chọn mục đang thấy.
        Assert.Equal(("Bỏ chọn tất cả", 3), (items[0].Card.SelectAllText, page.SelectedCount));
        page.SelectAllCommand.Execute(items[0].Card);
        Assert.Equal(2, page.SelectedCount);
        page.ApplySelected();
        Assert.Equal(["1.msi", "2.msi"], page.Preview!.Items.Select(i => i.Target.Name));
        page.CancelPreview();
        Assert.Empty(_platform.Trashed);
        Assert.False(page.ConfirmCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Suggestions_are_grouped_measure_known_places_once_and_lead_to_the_right_place()
    {
        _platform.Tree.Folder(FakeFiles.Root, "Tải");
        for (var i = 0; i < 8; i++) _platform.Tree.File(FakeFiles.At("Tải"), $"phim {i}.mkv", 1L << 30, modified: new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        _platform.PlaceList = [new(PlaceKind.Downloads, "Tải xuống", [FakeFiles.At("Tải")])];
        _platform.AppsError = new System.Security.SecurityException("Khóa Registry bị chặn"); // Một nguồn hỏng không được làm mất cả trang.
        var vm = Create();
        vm.Go(Page.Suggestions);
        await Idle(vm);
        var page = (SuggestionsPage)vm.Current;
        Assert.Equal(["Cần xử lý sớm", "Dung lượng", "Nên xem thêm"], page.Sections.Select(s => s.Title));
        Assert.Contains("10 GiB", page.Sections[1].Note);
        Assert.Equal(page.Cards, page.Sections.SelectMany(s => s.Cards));

        var downloads = page.Cards.Single(c => c.Suggestion.Id == "downloads");
        Assert.Equal((8, 6, "Hiện thêm 2 mục"), (downloads.Items.Count, downloads.Shown.Count, downloads.MoreText));
        downloads.Items[7].IsSelected = true;
        page.ShowAllCommand.Execute(downloads);
        Assert.Equal((8, false), (downloads.Shown.Count, downloads.HasMore));
        page.ShowInFolderCommand.Execute(downloads);
        await Idle(vm);
        Assert.Equal(FakeFiles.At("Tải"), _platform.Opened[^1]);

        var reads = _platform.Tree.Reads;
        vm.Go(Page.Hardware);
        vm.Go(Page.Suggestions);
        await Idle(vm);
        Assert.Equal(reads, _platform.Tree.Reads); // Mở lại trang không đo lại, và giữ lựa chọn cũ.
        Assert.Equal(1, page.SelectedCount);
        await page.AnalyzeCommand.ExecuteAsync(null);
        Assert.True(_platform.Tree.Reads > reads);

        // Quét ổ từ thẻ đề xuất: chưa có kết quả thì chạy ngay.
        var disk = page.Cards.Single(c => c.CanScan);
        _platform.Tree.Folders[disk.Suggestion.ScanRoot!] = [];
        page.ScanDriveCommand.Execute(disk);
        await Idle(vm);
        Assert.IsType<StoragePage>(vm.Current);
        Assert.NotNull(vm.Session.Scan);
    }

    [AvaloniaFact]
    public async Task AC21_results_are_listed_per_item_with_free_space_measured_again()
    {
        var (vm, page, items) = await WithSuggestions();
        _platform.Outcomes["2.msi"] = new ActionOutcome(ActionStatus.Failed, "Tệp đang được dùng");
        (items[0].IsSelected, items[1].IsSelected) = (true, true);
        page.ApplySelected();
        Assert.Empty(_platform.Trashed);
        await page.Confirm();
        Assert.Equal([ActionStatus.Done, ActionStatus.Failed], page.Results.Select(r => r.Result.Outcome.Status));
        Assert.Equal([FakeFiles.At("1.msi")], _platform.Trashed);
        Assert.Contains(page.Changes, c => c.Contains("Dung lượng trống") && c.Contains("không đổi"));
        Assert.Contains("Khôi phục", page.Results[0].Undo);
        Assert.Equal(4, page.Cards.Single(c => c.Suggestion.Id == "installers").Items.Count);

        page.RetryCommand.Execute(page.Results[1]);
        Assert.Equal("2.msi", Assert.Single(page.Preview!.Items).Target.Name); // Thử lại vẫn phải xác nhận.
        Assert.Single(_platform.Trashed);
        page.CancelPreview();

        // AC-20: mở cài đặt không được tính là hoàn tất.
        page.OpenSettingsCommand.Execute(page.Cards.First(c => c.CanOpenSettings));
        await Idle(vm);
        Assert.Equal("ms-settings:storagesense", Assert.Single(_platform.Opened));
        Assert.Contains("chưa tính là hoàn thành", page.Status);
        page.OpenSettingsCommand.Execute(page.Cards.Single(c => c.Suggestion.Id == "trash"));
        await Idle(vm);
        Assert.Equal("trash", _platform.Opened[^1]);

        // Bỏ qua danh sách tự chọn rồi chọn tệp khác thì tệp mới vẫn phải hiện. Tệp đã vào Thùng rác thì nói rõ, không nhận rồi im lặng.
        void Pick(string name)
        {
            vm.Go(Page.Storage);
            var storage = (StoragePage)vm.Current;
            storage.Selected = storage.Rows.Single(r => r.Name == name);
            storage.PickFile();
        }
        async Task<SuggestionCard?> PickedCard()
        {
            vm.Go(Page.Suggestions);
            await Idle(vm);
            return page.Cards.SingleOrDefault(c => c.Suggestion.Id == "picked");
        }
        Pick("a.pdf");
        page.DismissCommand.Execute(await PickedCard());
        Assert.Null(await PickedCard());
        Pick("b.PDF");
        Assert.Equal(["b.PDF"], (await PickedCard())?.Items.Select(i => i.Target.Name) ?? []);
        Pick("1.msi");
        Assert.Contains("Thùng rác", vm.Notice);
        Assert.Equal([FakeFiles.At("b.PDF")], vm.Session.PickedFiles);
        Assert.False(_platform.DrivesReadOnUi);

        // Chọn nhiều dòng: nhận tệp còn lại, và nói rõ tệp nào không nhận.
        var files = (StoragePage)vm.Current;
        files.Selected = files.Rows.Single(r => r.Name == "1.msi");
        files.Selection = [.. files.Rows.Where(r => r.Name is "1.msi" or "a.pdf" or "phim.MP4")];
        Assert.Contains("3 tệp", files.SelectedText);
        files.PickFile();
        Assert.Equal(3, vm.Session.PickedFiles.Count);
        Assert.Contains("2 tệp", vm.Notice);
        Assert.Contains("1.msi", vm.Notice);
    }

    [AvaloniaFact]
    public async Task Keeping_one_duplicate_always_leaves_a_copy_and_closing_an_app_needs_a_confirmation()
    {
        _platform.Tree.Copy("a.zip", 1, 1).Copy("b.zip", 1, 1).Copy("c.zip", 1, 1);
        var vm = Create();
        var finder = (await ScanAsync(vm)).Duplicates;
        await finder.Find();
        var copies = Assert.Single(finder.Items).Files;
        await finder.Keep(copies[0]);
        await finder.Keep(copies[1]); // Đổi ý: bản đầu phải vào danh sách, bản thứ hai phải ra.
        Assert.Equal([copies[0].Path, copies[2].Path], vm.Session.PickedFiles.Order());

        vm.Go(Page.Suggestions);
        await Idle(vm);
        var page = (SuggestionsPage)vm.Current;
        foreach (var item in page.Cards.Single(c => c.Suggestion.Id == "picked").Items) item.IsSelected = true;
        page.ApplySelected();
        await page.Confirm();
        Assert.Equal(2, _platform.Trashed.Count);
        await finder.Keep(copies[0]); // Bản này đã vào Thùng rác, nên bản còn lại cuối cùng không được vào danh sách.
        Assert.Empty(vm.Session.PickedFiles);
        Assert.Contains("không còn", copies[0].Group.Choice);

        // Đóng ứng dụng từ trang Ứng dụng: chỉ mở bản xem trước, và không mời đóng dịch vụ.
        vm.Go(Page.Apps);
        var apps = (AppsPage)vm.Current;
        for (var i = 0; i < 3; i++) await vm.TickAsync();
        apps.Selected = apps.Rows.Single(r => r.Group.State == ProcessState.Service);
        Assert.False(apps.CloseAppCommand.CanExecute(null));
        Assert.NotNull(apps.KeepReason);
        apps.Selected = apps.Rows.Single(r => r.Group.State == ProcessState.Window);
        apps.CloseApp();
        await Idle(vm);
        Assert.Same(page, vm.Current);
        Assert.Equal("Trình duyệt", Assert.Single(page.Preview!.Items).Target.Name);
        Assert.Equal(0, _platform.CloseRequests);
        await page.Confirm();
        Assert.Equal(1, _platform.CloseRequests);

        // Mục khởi động chỉ đọc; nút dẫn sang Cài đặt của Windows.
        vm.Go(Page.Apps);
        apps.InstalledFilter = "không có";
        Assert.Empty(apps.ShownInstalled);
        await Idle(vm);
        Assert.StartsWith("1 mục đang bật, 1 mục đã tắt", apps.StartupText);
        apps.OpenSettingsCommand.Execute("ms-settings:startupapps");
        await Idle(vm);
        Assert.Contains("ms-settings:startupapps", _platform.Opened);
    }

    [AvaloniaFact]
    public async Task AC10_switching_device_cancels_work_and_drops_late_results_and_AC16_nothing_survives_the_session()
    {
        var vm = Create();
        vm.Devices.Add(Phone);
        vm.Go(Page.Storage);
        var page = (StoragePage)vm.Current;
        await page.AddFoldersCommand.ExecuteAsync(null);
        using var gate = new ManualResetEventSlim();
        _platform.Tree.OnList = () => gate.Wait(TimeSpan.FromSeconds(5));
        var scanning = page.ScanCommand.ExecuteAsync(null);
        Assert.True(vm.IsBusy);
        var old = vm.Session;

        vm.Device = Phone;
        gate.Set();
        await scanning;
        Assert.True(old.Ended);
        Assert.Null(old.Scan);
        Assert.Null(vm.Session.Scan);
        Assert.False(vm.IsBusy);
        Assert.IsType<UnavailablePage>(vm.Current); // AC-05: không dựng bảng số giả cho điện thoại.
        vm.Go(Page.Apps);
        Assert.IsType<UnavailablePage>(vm.Current);
        vm.Go(Page.Control);
        Assert.False(((ControlPage)vm.Current).StartCommand.CanExecute(null)); // Chưa có scrcpy thì không mở được.

        _platform.Tree.OnList = null;
        vm.Device = vm.Devices[0];
        await ScanAsync(vm);
        Assert.NotNull(vm.Session.Scan);
        vm.EndSessionCommand.Execute(null);
        Assert.Null(vm.Session.Scan);
        Assert.Empty(((StoragePage)vm.Current).Roots);
    }

    [AvaloniaFact]
    public async Task Heavy_apps_are_warned_about_and_one_click_shows_them_with_their_details_in_view()
    {
        var vm = Create();
        vm.Go(Page.Apps);
        var page = (AppsPage)vm.Current;
        for (var i = 0; i < 5; i++) await vm.TickAsync();
        Assert.False(page.HasWarnings);
        for (var i = 0; i < 8; i++) await vm.TickAsync();
        var warned = Assert.Single(page.Warned);
        Assert.Equal(("Trình duyệt", "CPU cao"), (warned.Name, warned.Warning!.Label));
        Assert.Contains("cảnh báo CPU cao", warned.Spoken);
        Assert.StartsWith("1 ứng dụng dùng nhiều", page.Headline);
        Assert.False(page.IsOverloaded);

        page.OnlyWarnings = true;
        Assert.Same(warned, Assert.Single(page.Rows));
        Assert.StartsWith("1 trong 2", page.Status);
        page.OnlyWarnings = false;

        // Bộ lọc đang giấu ứng dụng: cảnh báo vẫn còn, và bấm Xem thì bỏ lọc.
        page.Text = "svchost";
        Assert.Same(warned, Assert.Single(page.Warned));
        var window = new MainWindow { DataContext = vm, Width = 1180, Height = 800 };
        window.Show();
        Settle(window);
        AssertInView("WarningPanel");
        page.ShowCommand.Execute(warned);
        Assert.Equal((warned, "", 2), (page.Selected, page.Text, page.Rows.Count));
        await vm.TickAsync();
        Assert.Same(warned, page.Selected);

        Settle(window);
        AssertInView("DetailPanel");
        window.Close();

        void AssertInView(string name)
        {
            var panel = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == name);
            Assert.True(panel.IsEffectivelyVisible);
            Assert.InRange(panel.TranslatePoint(default, window)!.Value.Y, 1, 800);
            Assert.InRange(panel.TranslatePoint(new Point(0, panel.Bounds.Height), window)!.Value.Y, 1, 800);
        }
    }

    [AvaloniaFact]
    public async Task Sampling_runs_only_while_a_monitor_page_is_open_and_keeps_the_selected_row()
    {
        var vm = Create();
        // Tổng quan hiện số thật và đo liên tục; trang không theo dõi thì không đo.
        for (var i = 0; i < 3; i++) await vm.TickAsync();
        await Idle(vm);
        var cards = ((OverviewPage)vm.Current).Cards;
        Assert.Equal(["Sắp đầy", "Đang đo", null, "Nên sao lưu ngay", "Có thể dọn", null], cards.Select(c => c.State));
        Assert.Equal(["CPU 25% · RAM 50%", "150 B", "Đã mòn 100%, 40 °C", "1 mục đang bật"], [cards[1].Value, cards[2].Value, cards[3].Value, cards[5].Value]);
        Assert.Equal("Trình duyệt, 15% RAM của máy.", cards[2].Detail);
        vm.Go(Page.Hardware);
        await vm.TickAsync();
        Assert.Equal(3, _platform.Samples);
        _platform.SkippedSeconds = 1000;
        vm.EndSessionCommand.Execute(null);
        vm.Go(Page.Apps);
        var page = (AppsPage)vm.Current;
        for (var i = 0; i < 3; i++) await vm.TickAsync();
        Assert.Equal(2, page.Rows.Count);
        Assert.Contains("2 tiến trình", page.Rows[0].Title);
        Assert.Equal("15,0%", page.Rows[0].Cpu.Replace('.', ','));
        var row = page.Selected = page.Rows[0];
        page.Sort = page.Sorts[3];
        await vm.TickAsync();
        Assert.Same(row, page.Selected);
        page.IsPaused = true;
        await vm.TickAsync();
        Assert.Equal(7, _platform.Samples);

        // Lỗi ngoài dự kiến của một tác vụ chỉ được thành thông báo, không được làm tắt ứng dụng.
        _platform.AppsError = new System.Security.SecurityException("Khóa Registry bị chặn");
        await page.LoadInstalled();
        Assert.Contains("Khóa Registry bị chặn", vm.Notice);

        // So sánh chỉ được dùng số đo mới: sau mốc và sau lần rời trang gần nhất.
        vm.Go(Page.Performance);
        var performance = (PerformancePage)vm.Current;
        for (var i = 0; i < 12; i++) await vm.TickAsync();
        performance.SetMarkCommand.Execute(null);
        Assert.False(performance.CompareCommand.CanExecute(null));
        for (var i = 1; i <= 10; i++)
        {
            await vm.TickAsync();
            Assert.Equal((i, i == 10), (i, performance.CompareCommand.CanExecute(null)));
        }
        _platform.SkippedSeconds += 60; // Sang trang khác để thay đổi rồi quay lại: lần đọc đầu chỉ lấy mốc, chưa phải một mẫu.
        for (var i = 0; i <= 10; i++)
        {
            await vm.TickAsync();
            Assert.Equal((i, i == 10), (i, performance.CompareCommand.CanExecute(null)));
        }
        performance.CompareCommand.Execute(null);
        Assert.Equal(4, performance.Comparisons.Count);
    }
}
