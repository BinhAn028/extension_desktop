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
using DeviceManager.App.ViewModels;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apps;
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

public class AppTests
{
    private sealed class FakePlatform : ILocalPlatform
    {
        public FakeFiles Tree { get; } = FakeFiles.Example();
        public List<string> Trashed { get; } = [];
        public List<string> Opened { get; } = [];
        public Dictionary<string, ActionOutcome> Outcomes { get; } = [];
        public int Samples { get; private set; }

        public string Name => "Máy thử";
        public IDirectoryLister Files => Tree;
        public IReadOnlyList<DriveSpace> Drives() => [new(Path.GetPathRoot(FakeFiles.Root)!, "Dữ liệu", 1000 * FakeFiles.MiB, 50 * FakeFiles.MiB, true)];
        public IReadOnlyList<Reading> Hardware() => [new("CPU", "Thử", MeasureStatus.Measured, "Test", DateTimeOffset.Now, "Ghi chú"), new("Pin", "Không có", MeasureStatus.Unsupported, "Test")];
        public IReadOnlyList<InstalledApp> InstalledApps() => [new("Ứng dụng", "Hãng", "1", null)];
        public IReadOnlyList<Reading> WifiDetails(LinkInfo link) => [];
        public void OpenSettings(string uri) => Opened.Add(uri);
        public void ShowInFolder(string path) => Opened.Add(path);
        public void OpenTrash() => Opened.Add("trash");
        public string? ProtectedReason(string path) => null;
        public IReadOnlyDictionary<ProcessKey, long> AliveMemory(IReadOnlyCollection<ProcessKey> keys) => new Dictionary<ProcessKey, long>();
        public Task<ActionOutcome> CloseAsync(IReadOnlyCollection<ProcessKey> keys, CancellationToken stop) => throw new NotSupportedException();

        public SystemRaw Sample()
        {
            var i = ++Samples;
            return new SystemRaw(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero).AddSeconds(i * 2), TimeSpan.FromSeconds(i * 2), i * 50, i * 200, 1000, 500, 500, 1000, 10, null,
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
    private MainViewModel Create() => new(new AppServices(_platform, _ => null, () => Task.FromResult<IReadOnlyList<string>>([FakeFiles.Root]), _ => Task.FromResult<string?>(null)));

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
        await ScanAsync(vm);
        vm.Go(Page.Apps);
        for (var i = 0; i < 12; i++) await vm.TickAsync();
        ((AppsPage)vm.Current).Selected = ((AppsPage)vm.Current).Rows[0];
        var problems = new List<string>();
        foreach (var device in new[] { vm.Devices[0], Phone })
        {
            vm.Device = device;
            foreach (var (width, height, zoom) in new[] { (1180.0, 800.0, 0), (820.0, 560.0, 0), (1180.0, 800.0, 2) })
            {
                vm.ZoomIndex = zoom;
                var window = new MainWindow { DataContext = vm, Width = width, Height = height };
                window.Show();
                foreach (var item in vm.Pages)
                {
                    vm.Go(item.Page);
                    await Idle(vm);
                    Settle(window);
                    Assert.NotEmpty(vm.Current.Title);
                    var where = $"{item.Page} {device.IsLocal} {width}x{height} zoom {zoom}";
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
            Assert.Equal(25, avalonia.Count);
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
            var scroller = window.FindControl<ScrollViewer>("Scroller")!;
            foreach (var entry in vm.Pages)
            {
                vm.Go(entry.Page);
                Settle(window);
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
        Assert.Equal(reads, _platform.Tree.Reads);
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
        page.ApplySelected();
        Assert.Equal(["1.msi", "2.msi"], page.Preview!.Items.Select(i => i.Target.Name));
        page.CancelPreview();
        Assert.Empty(_platform.Trashed);
        Assert.False(page.ConfirmCommand.CanExecute(null));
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
    public async Task Sampling_runs_only_while_a_monitor_page_is_open_and_keeps_the_selected_row()
    {
        var vm = Create();
        await vm.TickAsync();
        Assert.Equal(0, _platform.Samples);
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
        Assert.Equal(4, _platform.Samples);
    }
}
