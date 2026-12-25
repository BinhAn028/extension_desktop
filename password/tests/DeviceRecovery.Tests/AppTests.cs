using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DeviceRecovery.App;
using DeviceRecovery.App.ViewModels;
using DeviceRecovery.Core;
using DeviceTools.Theme;
using Xunit;
using Page = DeviceRecovery.App.ViewModels.Page;

[assembly: AvaloniaTestApplication(typeof(DeviceRecovery.Tests.TestApp))]

namespace DeviceRecovery.Tests;

public static class TestApp
{
    // Vẽ giả lập, không tạo ảnh. Chỉ kiểm tra cây điều khiển và kích thước.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<global::DeviceRecovery.App.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });
}

public class AppTests
{
    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Time = CoreTests.Now;
        public override DateTimeOffset GetUtcNow() => Time.ToUniversalTime();
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("VN", TimeSpan.FromHours(7), "VN", "VN");
    }

    private readonly FakeClock _clock = new();
    private readonly List<Uri> _opened = [];

    private MainViewModel Create(Func<Uri, Task<bool>>? open = null) =>
        new(_clock, open ?? (uri => { _opened.Add(uri); return Task.FromResult(true); }));

    private static MainWindow Show(MainViewModel vm, double width = 960, double height = 760)
    {
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static List<T> Visible<T>(Window window) where T : Control =>
        [.. window.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible)];

    private static void FillForErase(RecoverySession s)
    {
        s.Set(Question.Managed, Answer.Personal);
        s.Set(Question.IosVersion, Answer.IosBelow17);
        s.Set(Question.Screen, Answer.ScreenLock);
        s.Set(Question.Waiting, Answer.No);
        s.Set(Question.OtherAccess, Answer.No);
        s.Set(Question.CanVerifyAccount, Answer.Yes);
        s.SetDataItem(new DataItem(DataKind.Photos, DataSource.OnlyOnDevice));
        s.SetKeepDataOnly(false);
    }

    [AvaloniaFact]
    public void AC10_changing_the_device_drops_every_confirmation_and_answer()
    {
        var vm = Create();
        vm.StartSession(Platform.IPhone);
        FillForErase(vm.Session!);
        ((DataPage)Open(vm, Page.Data)).OpenLastResortCommand.Execute(null);
        ((ErasePage)vm.Current).IsAcknowledged = true;
        Assert.True(((ErasePage)vm.Current).IsAllowed);
        vm.Session!.SetDataItem(new DataItem(DataKind.Photos, DataSource.ICloudBackup)); // AC-08: chưa kiểm tra thì không nói là đã có bản sao
        Assert.Contains("chưa xác minh", ((ErasePage)vm.Current).BackupAdvice);

        var device = (DevicePage)Open(vm, Page.Device);
        device.Platforms.Options[1].IsSelected = true;
        Assert.Equal(Platform.Android, vm.Session!.Platform);
        Assert.False(vm.Session.EraseAcknowledged);
        Assert.True(vm.Session.KeepDataOnly);
        Assert.Empty(vm.Session.DataItems);
        Assert.DoesNotContain(Questions.All, q => vm.Session.HasAnswer(q.Id));

        // AC-09 trên giao diện: mở thẳng trang xóa không mở nhánh xóa.
        FillForErase(StartFresh(vm));
        var erase = (ErasePage)Open(vm, Page.Erase);
        Assert.False(erase.IsReady);
        vm.OpenLinkCommand.Execute("A2");
        Assert.Empty(_opened);
        Assert.True(vm.HasNotice);
    }

    [AvaloniaFact]
    public void AC11_returning_from_a_vendor_page_never_reports_success()
    {
        var vm = Create();
        vm.StartSession(Platform.Windows);
        vm.Session!.Set(Question.Screen, Answer.BitLocker);
        vm.OpenGuide("WIN-03");

        vm.OpenLinkCommand.Execute("M3"); // trang có nhắc đặt lại máy: phải cảnh báo trước
        Assert.Empty(_opened);
        Assert.Contains("support.microsoft.com", vm.PendingLinkText);
        vm.ConfirmPendingLinkCommand.Execute(null);
        Assert.Equal(Links.Find("M3")!.Uri, Assert.Single(_opened));
        Assert.Equal(Outcome.Unknown, Outcomes.Classify(vm.Session.Result));

        // “Đã vào được máy” ở bước BitLocker cũng chưa phải là xác nhận đăng nhập (AC-06).
        ((GuidePage)vm.Current).SignedInCommand.Execute(null);
        Assert.Equal(Outcome.Unknown, ((ResultPage)vm.Current).Outcome);
    }

    [AvaloniaFact]
    public void AC14_ending_the_session_from_any_page_leaves_nothing_behind()
    {
        foreach (var page in Enum.GetValues<Page>())
        {
            var vm = Create();
            vm.StartSession(Platform.IPhone);
            FillForErase(vm.Session!);
            if (page == Page.Guide) vm.OpenGuide("IOS-03");
            else vm.Go(page);
            vm.EndSessionCommand.Execute(null);
            Assert.Null(vm.Session);
            Assert.IsType<DevicePage>(vm.Current);
            Assert.True(((DevicePage)vm.Current).KeepDataOnly);
            vm.Go(Page.Result); // không còn phiên thì không có kết quả để xem
            Assert.IsType<DevicePage>(vm.Current);
        }
    }

    [AvaloniaFact]
    public void AC18_works_without_a_network_and_explains_steps_that_need_it()
    {
        var vm = Create(_ => throw new IOException("/home/nguoi-dung/bi-mat"));
        vm.StartSession(Platform.IPhone);
        vm.Session!.Set(Question.IosVersion, Answer.Ios17Plus);
        vm.Session.Set(Question.Screen, Answer.ScreenLock);
        vm.OpenGuide("IOS-02");
        var window = Show(vm);
        ((GuidePage)vm.Current).DoneCommand.Execute(null);
        Settle(window);
        Assert.Contains(Visible<TextBlock>(window), t => t.Text?.StartsWith("Bước này cần Internet") == true);

        vm.OpenSupportCommand.Execute(null);
        Assert.StartsWith("Không mở được trình duyệt", vm.Notice);
        Assert.DoesNotContain("bi-mat", vm.Notice);
        ((GuidePage)vm.Current).PreviousStepCommand.Execute(null);
        Assert.Equal(0, ((GuidePage)vm.Current).Index);
        window.Close();
    }

    [Fact]
    public void AC19_app_code_references_no_file_network_registry_clipboard_or_text_input_api()
    {
        string[] banned =
        [
            "System.IO.", "System.Net.", "Microsoft.Win32.", "System.Diagnostics.Process", "System.Diagnostics.Trace", "System.Diagnostics.Debug",
            "Microsoft.Extensions.Logging.", "System.Console", "Avalonia.Input.Platform.", "Avalonia.Platform.Storage.IStorage", "Avalonia.Controls.TextBox",
            "Avalonia.Controls.AutoCompleteBox", "Avalonia.Controls.MaskedTextBox", "Avalonia.Controls.NumericUpDown",
        ];
        foreach (var assembly in new[] { typeof(RecoverySession).Assembly, typeof(MainViewModel).Assembly })
        {
            using var pe = new PEReader(File.OpenRead(assembly.Location));
            var metadata = pe.GetMetadataReader();
            var used = metadata.TypeReferences.Select(metadata.GetTypeReference)
                .Select(t => $"{metadata.GetString(t.Namespace)}.{metadata.GetString(t.Name)}").ToList();
            Assert.NotEmpty(used);
            Assert.DoesNotContain(used, name => banned.Any(b => b.EndsWith('.') ? name.StartsWith(b) : name == b || name.StartsWith(b + "Listener")));
        }
    }

    [AvaloniaFact]
    public void AC20_result_arriving_after_the_session_ended_is_ignored_and_expired_plans_disappear()
    {
        var browser = new TaskCompletionSource<bool>();
        var vm = Create(_ => browser.Task);
        vm.StartSession(Platform.IPhone);
        vm.OpenSupportCommand.Execute(null);
        vm.EndSessionCommand.Execute(null);
        vm.StartSession(Platform.Android);
        browser.SetResult(false);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Notice);

        // Hết 72 giờ khi đang đọc hướng dẫn: rời hướng dẫn, không để làm tiếp.
        var s = StartFresh(vm);
        s.Set(Question.IosVersion, Answer.Ios17Plus);
        s.Set(Question.Screen, Answer.ScreenLock);
        var classify = (ClassifyPage)Open(vm, Page.Classify);
        s.Set(Question.CodeChange, Answer.ChangedKnownTime);
        s.Set(Question.RemembersOldCode, Answer.Yes);
        s.Set(Question.OldCodeRemoved, Answer.No);
        classify.ChangeDate = _clock.Time.AddDays(-2);
        classify.ChangeTime = new TimeSpan(12, 0, 0);
        Assert.Equal(_clock.Time.AddDays(-2), s.CodeChangedAt);
        vm.OpenGuide("IOS-01");
        Assert.Contains("còn khoảng 24 giờ", ((GuidePage)vm.Current).DeadlineText);
        _clock.Time = _clock.Time.AddHours(24);
        vm.Tick();
        Assert.DoesNotContain(((PlansPage)vm.Current).Plan.Active, p => p.Rule.Id == "IOS-01");

        // Nhưng nếu đã làm dở thì không đóng hướng dẫn: có thể chủ máy vừa mở được máy và đang đặt mã mới.
        _clock.Time = _clock.Time.AddHours(-1);
        vm.OpenGuide("IOS-01");
        ((GuidePage)vm.Current).DoneCommand.Execute(null);
        _clock.Time = _clock.Time.AddHours(1);
        vm.Tick();
        Assert.Contains("Đã quá hạn", vm.Notice);
        ((GuidePage)vm.Current).DoneCommand.Execute(null);
        Assert.Equal(2, ((GuidePage)vm.Current).Index);
    }

    [AvaloniaFact]
    public void Every_page_is_named_for_screen_readers_and_has_no_text_input()
    {
        foreach (var platform in Enum.GetValues<Platform>())
        {
            var vm = Create();
            vm.StartSession(platform);
            var s = vm.Session!;
            s.Set(Question.Screen, platform switch { Platform.Windows => Answer.WindowsPin, Platform.Mac => Answer.MacLogin, _ => Answer.ScreenLock });
            s.SetDataItem(new DataItem(DataKind.Photos, DataSourceFor(platform)));
            s.SetKeepDataOnly(false);
            s.SetResult(new ResultInfo(SignInResult.SignedIn, Erase: EraseResult.NotErased));
            var window = Show(vm);
            foreach (var page in new[] { Page.Device, Page.Classify, Page.Plans, Page.Guide, Page.Data, Page.Erase, Page.Result })
            {
                if (page == Page.Guide) vm.OpenGuide(Planner.Build(s, vm.Now).Active[0].Rule.Id);
                else vm.Go(page);
                Settle(window);
                Assert.True(window.FindControl<TextBlock>("PageTitle")!.IsFocused, $"{platform}/{page}: con trỏ không ở tiêu đề");
                Assert.Empty(Visible<TextBox>(window));
                var controls = Visible<Control>(window).Where(c => c is Button or ComboBox or DatePicker or TimePicker && c.TemplatedParent is null).ToList();
                Assert.True(controls.Count > 2, $"{platform}/{page}: trang trống");
                if (page == Page.Data)
                {
                    // Chọn qua điều khiển thật, không gọi thẳng ViewModel.
                    var source = Visible<ComboBox>(window).First();
                    source.SelectedIndex = 1;
                    Settle(window);
                    Assert.Equal(DataSummary.SourcesFor(platform)[1], Assert.Single(s.DataItems).Source);
                    Visible<DatePicker>(window)[0].SelectedDate = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(7));
                    Settle(window);
                    Assert.Equal(new DateOnly(2026, 12, 1), Assert.Single(s.DataItems).LastBackup);
                }
                foreach (var control in controls)
                    Assert.False(string.IsNullOrWhiteSpace(ControlAutomationPeer.CreatePeerForElement(control).GetName()), $"{platform}/{page}: {control} không có tên");
            }
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_and_200_percent_text_keep_warnings_and_end_session_reachable()
    {
        var vm = Create();
        var window = Show(vm, 640, 560);

        // Chọn thiết bị chỉ bằng bàn phím.
        for (var i = 0; i < 6 && TopLevel.GetTopLevel(window)!.FocusManager!.GetFocusedElement() is not RadioButton; i++) Press(window, PhysicalKey.Tab);
        Press(window, PhysicalKey.Space);
        Assert.NotNull(vm.Session);

        vm.StartSession(Platform.IPhone);
        FillForErase(vm.Session!);
        ((DataPage)Open(vm, Page.Data)).OpenLastResortCommand.Execute(null);
        vm.ZoomIndex = 2;
        Settle(window);

        var acknowledge = Visible<CheckBox>(window).Single();
        acknowledge.BringIntoView();
        Settle(window);
        var end = window.FindControl<Button>("EndSessionButton")!;
        foreach (var control in new Control[] { end, acknowledge })
        {
            var box = BoundsIn(control, window);
            Assert.True(box.Width > 0 && box.Left >= 0 && box.Right <= 640 && box.Top >= 0 && box.Top < 560, $"{control}: {box}");
        }
        // Không nút nào bị cắt ngang ở mọi trang.
        foreach (var page in new[] { Page.Device, Page.Classify, Page.Plans, Page.Data, Page.Erase, Page.Result })
        {
            vm.Go(page);
            Settle(window);
            foreach (var button in Visible<Button>(window))
                Assert.True(BoundsIn(button, window).Right <= 640, $"{page}: {button.Content} {BoundsIn(button, window)}");
        }
        // Ô chọn ngày và giờ có bề ngang tối thiểu riêng, nên phải tự co lại khi menu và cỡ chữ đã chiếm chỗ.
        vm.Session!.SetDataItem(new DataItem(DataKind.Photos, DataSource.ICloudBackup));
        vm.Session.Set(Question.IosVersion, Answer.Ios17Plus);
        vm.Session.Set(Question.CodeChange, Answer.ChangedKnownTime);
        foreach (var zoom in new[] { 1, 2 })
        {
            vm.ZoomIndex = zoom;
            foreach (var page in new[] { Page.Data, Page.Classify })
            {
                vm.Go(page);
                Settle(window);
                var picks = Visible<Button>(window).Where(b => b.TemplatedParent is DatePicker or TimePicker).ToList();
                Assert.NotEmpty(picks);
                foreach (var pick in picks) Assert.True(BoundsIn(pick, window).Right <= 640, $"{page} {vm.Zoom}: {pick.TemplatedParent} {BoundsIn(pick, window)}");
            }
        }
        end.Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Null(vm.Session);
        window.Close();
    }

    [AvaloniaFact]
    public void The_menu_and_top_bar_follow_the_session()
    {
        var vm = Create();
        var window = Show(vm, 1100, 780);
        var menu = window.FindControl<ListBox>("Navigation")!;
        List<ListBoxItem> Items() => [.. menu.GetVisualDescendants().OfType<ListBoxItem>()];
        void Click(string title)
        {
            var target = menu.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == title);
            var point = target.TranslatePoint(new Point(4, target.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Settle(window);
        }

        // Chưa có phiên: chỉ bước đầu mở được, và bấm bước khác không đi đâu cả.
        Assert.Equal([true, false, false, false, false], Items().Select(i => i.IsEffectivelyEnabled));
        Assert.False(window.FindControl<Button>("EndSessionButton")!.IsEffectivelyEnabled);
        Click("Kết quả");
        Assert.IsType<DevicePage>(vm.Current);

        vm.StartSession(Platform.IPhone);
        FillForErase(vm.Session!);
        vm.Go(Page.Data);
        Settle(window);
        Assert.All(Items(), i => Assert.True(i.IsEffectivelyEnabled));
        Assert.Equal("iPhone", window.FindControl<TextBlock>("DeviceText")!.Text);
        Assert.Equal("Có thể xem cách xóa máy", vm.Mode);
        Assert.Equal("Đã chọn 1 loại", vm.Pages[3].Info);
        ((DataPage)vm.Current).NoImportantData = true; // Menu đổi ngay khi trả lời, không đợi mở lại trang.
        Assert.Equal("Không có gì cần giữ", vm.Pages[3].Info);

        // Nhánh xóa máy và hướng dẫn nằm trong mục cha; bấm lại mục cha thì quay về trang của mục.
        ((DataPage)vm.Current).OpenLastResortCommand.Execute(null);
        Settle(window);
        Assert.Equal(Page.Data, vm.Navigation.Page);
        Click("Dữ liệu và kết quả"); // Tên nhóm không phải là nút.
        Assert.IsType<ErasePage>(vm.Current);
        Click("Kiểm tra dữ liệu");
        Assert.IsType<DataPage>(vm.Current);
        Click("Phương án");
        Assert.IsType<PlansPage>(vm.Current);
        window.KeyPressQwerty(PhysicalKey.Digit2, RawInputModifiers.Control);
        Assert.IsType<ClassifyPage>(vm.Current);
        Settle(window);
        menu.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.IsSelected).Focus();
        Press(window, PhysicalKey.ArrowDown); // Đi bằng phím mũi tên thì con trỏ ở lại menu.
        Assert.IsType<PlansPage>(vm.Current);
        Assert.True(menu.IsKeyboardFocusWithin);

        // Thời hạn 72 giờ luôn thấy được, kể cả khi hẹp và thanh trên chỉ còn một dòng.
        var s = StartFresh(vm);
        s.Set(Question.IosVersion, Answer.Ios17Plus);
        s.Set(Question.Screen, Answer.ScreenLock);
        s.Set(Question.CodeChange, Answer.ChangedKnownTime);
        s.Set(Question.RemembersOldCode, Answer.Yes);
        s.Set(Question.OldCodeRemoved, Answer.No);
        s.SetCodeChangedAt(vm.Now.AddHours(-48));
        vm.Go(Page.Plans);
        foreach (var (width, compact) in new[] { (1100.0, false), (640.0, true) })
        {
            window.Width = width;
            Settle(window);
            Assert.Equal(compact ? 52 : 232, menu.Bounds.Width);
            Assert.Equal(!compact, window.FindControl<Button>("CollapseButton")!.IsVisible);
            Assert.Single(Visible<TextBlock>(window), t => t.Text == "Còn khoảng 24 giờ 0 phút");
            Assert.All(Items(), i => Assert.False(string.IsNullOrEmpty(ControlAutomationPeer.CreatePeerForElement(i).GetName())));
        }
        window.Close();
    }

    [AvaloniaFact]
    public void Every_step_has_its_own_color_and_stays_readable_in_light_and_dark()
    {
        static double Luminance(IBrush? brush)
        {
            double Channel(byte v) => v / 255.0 is var c && c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            var color = ((ISolidColorBrush)brush!).Color;
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }
        static double Contrast(IBrush? a, IBrush? b) => (Math.Max(Luminance(a), Luminance(b)) + 0.05) / (Math.Min(Luminance(a), Luminance(b)) + 0.05);

        var vm = Create();
        vm.StartSession(Platform.IPhone);
        FillForErase(vm.Session!);
        var window = Show(vm, 1100, 780);
        var scroller = window.FindControl<ScrollViewer>("Scroller")!;
        var display = window.FindControl<Button>("DisplayButton")!;
        display.Flyout!.ShowAt(display);
        Settle(window);
        foreach (var (index, theme) in new[] { (2, ThemeVariant.Dark), (1, ThemeVariant.Light) })
        {
            window.FindControl<ListBox>("ThemeBox")!.SelectedIndex = index;
            Settle(window);
            Assert.Equal(theme, window.ActualThemeVariant);
            IBrush Brush(string key) => (IBrush)window.FindResource(theme, key)!;
            var hues = new HashSet<Color>();
            foreach (var page in new[] { Page.Device, Page.Classify, Page.Plans, Page.Data, Page.Erase, Page.Result })
            {
                if (page == Page.Erase) ((DataPage)Open(vm, Page.Data)).OpenLastResortCommand.Execute(null);
                else vm.Go(page);
                Settle(window);
                var solid = PageColor.GetSolid(scroller);
                Assert.Same(Brush($"P.{vm.Navigation.Page}"), solid);
                if (page != Page.Erase) Assert.True(hues.Add(((ISolidColorBrush)solid!).Color));
                // Tiêu đề mục có thể nằm trên tờ nội dung, khối, thông báo hoặc cảnh báo.
                foreach (var key in new[] { "W.Surface", "W.Panel", "W.Selected", "W.WarnTint" }) Assert.True(Contrast(solid, Brush(key)) >= 4.5, $"{page} {theme} {key}: {Contrast(solid, Brush(key)):0.00}");
                foreach (var item in window.FindControl<ListBox>("Navigation")!.GetVisualDescendants().OfType<ListBoxItem>())
                {
                    var tile = item.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("tile"));
                    var icon = tile.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.IsVisible);
                    Assert.True(icon.Data!.Bounds.Height is > 8 and <= 20, $"{icon.Data.Bounds}");
                    Assert.True(Contrast(tile.Background, icon.Fill) >= 4.5);
                    if (item.IsSelected) Assert.True(Contrast(PageColor.GetTint(tile), Brush("W.Ink2")) >= 4.5, $"Dòng thông tin {page} {theme}");
                }
            }
            Assert.Equal(5, hues.Count);
        }
        window.FindControl<ListBox>("ZoomBox")!.SelectedIndex = 1;
        Assert.Equal(1.5, vm.Zoom);
        window.Close();
    }

    private static Rect BoundsIn(Control control, Window window) =>
        new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Settle(window);
    }

    private static PageViewModel Open(MainViewModel vm, Page page)
    {
        vm.Go(page);
        return vm.Current;
    }

    private static RecoverySession StartFresh(MainViewModel vm)
    {
        vm.EndSessionCommand.Execute(null);
        vm.StartSession(Platform.IPhone);
        return vm.Session!;
    }

    private static DataSource DataSourceFor(Platform platform) => DataSummary.SourcesFor(platform)[0];
}
