using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DeviceRecovery.App;
using DeviceRecovery.App.ViewModels;
using DeviceRecovery.Core;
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
                    var source = Visible<ComboBox>(window).First(c => c.Name != "ZoomBox");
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
        end.Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Null(vm.Session);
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
