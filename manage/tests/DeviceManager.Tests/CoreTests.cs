using System.Net;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Network;
using DeviceManager.Core.Optimize;
using DeviceManager.Core.Storage;
using Xunit;

namespace DeviceManager.Tests;

/// <summary>Cây thư mục giả, đếm số lần đọc để chứng minh không quét lại.</summary>
public sealed class FakeFiles : IDirectoryLister
{
    public static readonly string Root = OperatingSystem.IsWindows() ? @"C:\data" : "/data";
    public Dictionary<string, List<RawEntry>> Folders { get; } = new() { [Root] = [] };
    public HashSet<string> Denied { get; } = [];
    public Action? OnList { get; set; }
    public int Reads { get; private set; }
    private ulong _id = 1;

    public static string At(params string[] parts) => Path.Join([Root, .. parts]);

    public FakeFiles File(string folder, string name, long size, ulong? id = null, DateTime? modified = null)
    {
        Folders[folder].Add(new RawEntry(name, EntryKind.File, size, size, modified ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), id ?? _id++));
        return this;
    }

    public FakeFiles Folder(string parent, string name)
    {
        Folders[parent].Add(new RawEntry(name, EntryKind.Folder));
        Folders[Path.Join(parent, name)] = [];
        return this;
    }

    public IEnumerable<RawEntry> List(string folder)
    {
        Reads++;
        OnList?.Invoke();
        if (Denied.Contains(folder)) throw new UnauthorizedAccessException();
        return Folders[folder];
    }

    public const long MiB = 1 << 20;

    /// <summary>Bộ dữ liệu ví dụ ở mục 3 của SRS.</summary>
    public static FakeFiles Example() => new FakeFiles()
        .File(Root, "phim.MP4", 2048 * MiB).File(Root, "a.pdf", 300 * MiB).File(Root, "b.PDF", 100 * MiB).File(Root, "ghichu", 50 * MiB);
}

public class CoreTests
{
    private const long MiB = FakeFiles.MiB;
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 9, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void AC01_grouping_sorting_and_filtering_reuse_one_scan()
    {
        var files = FakeFiles.Example();
        var scan = Scanner.Scan([FakeFiles.Root], files);
        Assert.Equal(2498 * MiB, scan.TotalSize);

        var byExtension = StorageQuery.Run(scan, new(StorageView.Extension, new()));
        Assert.Equal(400 * MiB, byExtension.Rows.Single(r => r.Name == ".pdf").Size);
        Assert.Contains(byExtension.Rows, r => r.Name == "Không phần mở rộng" && r.Size == 50 * MiB);

        var large = new FileFilter(MinSize: 300 * MiB);
        var top = StorageQuery.Run(scan, new(StorageView.Largest, large));
        Assert.Equal(["phim.MP4", "a.pdf"], top.Rows.Select(r => r.Name));
        Assert.Equal(["a.pdf", "phim.MP4"], StorageQuery.Run(scan, new(StorageView.Largest, large, Descending: false)).Rows.Select(r => r.Name));
        Assert.Equal(["Video", "Tài liệu"], StorageQuery.Run(scan, new(StorageView.Category, large)).Rows.Select(r => r.Name));
        Assert.Equal(2, StorageQuery.Run(scan, new(StorageView.Extension, new(), Group: ".pdf")).RowCount);
        Assert.Equal(1, files.Reads);
    }

    [Fact]
    public void AC02_nested_roots_links_hard_links_and_denied_folders()
    {
        var files = FakeFiles.Example().Folder(FakeFiles.Root, "sub").Folder(FakeFiles.Root, "khoa");
        files.File(FakeFiles.At("sub"), "goc.bin", 10, id: 900).File(FakeFiles.At("sub"), "hardlink.bin", 10, id: 900);
        files.Folders[FakeFiles.At("sub")].Add(new RawEntry("vong", EntryKind.Link));
        files.Denied.Add(FakeFiles.At("khoa"));

        var scan = Scanner.Scan([FakeFiles.At("sub"), FakeFiles.Root, FakeFiles.Root + Path.DirectorySeparatorChar], files);
        Assert.Equal([FakeFiles.Root], scan.Roots);
        Assert.Equal(2498 * MiB + 10, scan.TotalSize);
        Assert.Equal(1, scan.HardLinkDuplicates);
        Assert.Equal([SkipReason.Denied, SkipReason.Link], scan.Skipped.Select(s => s.Reason).Order());

        var tree = StorageQuery.Run(scan, new(StorageView.Tree, new()));
        Assert.True(tree.Rows.Single(r => r.Name == "khoa").Incomplete);
        Assert.False(tree.Rows.Single(r => r.Name == "sub").Incomplete);
        Assert.True(scan.Folders[0].Incomplete);
    }

    [Fact]
    public void AC03_cancelling_or_reaching_the_memory_budget_keeps_a_labelled_partial_result()
    {
        var files = FakeFiles.Example().Folder(FakeFiles.Root, "sub").File(FakeFiles.At("sub"), "x", 1);
        using var cancel = new CancellationTokenSource();
        files.OnList = () => { if (files.Reads == 2) cancel.Cancel(); };
        var cancelled = Scanner.Scan([FakeFiles.Root], files, cancel: cancel.Token);
        Assert.Equal(ScanCompleteness.Cancelled, cancelled.Completeness);
        Assert.Equal(4, cancelled.Files.Count);
        Assert.True(cancelled.Folders[0].Incomplete);

        files.OnList = null;
        Assert.Equal(ScanCompleteness.LimitReached, Scanner.Scan([FakeFiles.Root], files, maxItems: 3).Completeness);
        Assert.Equal(ScanCompleteness.Complete, Scanner.Scan([FakeFiles.Root], files).Completeness);
    }

    [Fact]
    public void Tree_totals_include_subfolders_and_long_lists_are_cut_after_sorting_everything()
    {
        var files = new FakeFiles().Folder(FakeFiles.Root, "a").Folder(FakeFiles.At("a"), "b").File(FakeFiles.At("a"), "nho", 25).File(FakeFiles.At("a", "b"), "lon", 75);
        var scan = Scanner.Scan([FakeFiles.Root], files);
        var row = Assert.Single(StorageQuery.Run(scan, new(StorageView.Tree, new())).Rows);
        Assert.Equal((100, 2, "lon"), (row.Size, row.Count, row.Largest));
        var inside = StorageQuery.Run(scan, new(StorageView.Tree, new(), Folder: row.Index));
        Assert.Equal([("b", 75.0), ("nho", 25.0)], inside.Rows.Select(r => (r.Name, r.Share!.Value)));

        var many = new FakeFiles();
        for (var i = 0; i < 6000; i++) many.File(FakeFiles.Root, $"f{i:0000}", i / 2);
        var table = StorageQuery.Run(Scanner.Scan([FakeFiles.Root], many), new(StorageView.Largest, new()));
        Assert.Equal((StorageQuery.MaxRows, 6000), (table.Rows.Count, table.RowCount));
        Assert.Equal(["f5998", "f5999", "f5996"], table.Rows.Take(3).Select(r => r.Name)); // Bằng kích thước thì xếp theo đường dẫn.
    }

    [Fact]
    public void Names_are_classified_without_opening_files()
    {
        Category Of(string name) => Categories.Classify(name, Categories.Extension(name));
        Assert.Equal([Category.Image, Category.Installer, Category.Other, Category.Other, Category.NoExtension, Category.NoExtension, Category.Unknown],
            new[] { "A.JPG", "Zoom_Setup.exe", "app.exe", "uninstall.exe", ".gitignore", "cuoi.", "x.la" }.Select(Of));
    }

    private static SystemRaw Raw(int second, long busy, long available, long commit, params ProcessRaw[] processes) =>
        new(T0.AddSeconds(second), TimeSpan.FromSeconds(second), busy, second * 100, 1000, available, commit, 1000, null, null, processes);

    private static ProcessRaw App(int pid, long start, long cpu, long memory, string path = @"C:\app\app.exe") =>
        new(new ProcessKey(pid, start), "App", path, ProcessState.Window, cpu, memory, 0, 0);

    [Fact]
    public void AC04_reused_pid_starts_a_new_history_and_processes_of_one_app_are_grouped()
    {
        var tracker = new ProcessTracker();
        tracker.Add(Raw(0, 0, 500, 500, App(7, 1, 0, 100), App(8, 1, 0, 50)));
        tracker.Add(Raw(2, 100, 500, 500, App(7, 1, 40, 100), App(8, 1, 20, 50)));
        var group = Assert.Single(tracker.Groups());
        Assert.Equal((2, 30.0, 150.0), (group.Members.Count, group.Cpu.Current, group.Memory.Current));

        tracker.Add(Raw(4, 200, 500, 500, App(7, 99, 5000, 10)));
        Assert.Empty(tracker.HistoryOf(new ProcessKey(7, 1)));
        Assert.Empty(tracker.HistoryOf(new ProcessKey(7, 99))); // Chưa có hai lần đọc thì chưa có số CPU.

        tracker.Add(Raw(60, 5000, 500, 500, App(7, 99, 9000, 10))); // Khoảng trống dài không được tính thành một mẫu.
        Assert.Equal(2, tracker.System.Count);
        tracker.Add(Raw(400, 5000, 500, 500));
        Assert.Empty(tracker.System); // Quá 5 phút.
    }

    [Fact]
    public void Low_free_ram_alone_is_not_memory_pressure()
    {
        static Pressure Run(long available, long commit)
        {
            var tracker = new ProcessTracker();
            for (var i = 0; i <= 20; i++) tracker.Add(Raw(i * 2, i * 20, available, commit));
            return Pressure.Of(tracker.System);
        }
        Assert.False(Run(50, 400).Memory);
        Assert.True(Run(50, 950).Memory);
        Assert.False(Pressure.Of([]).Memory);
    }

    [Fact]
    public void AC11_lan_works_without_internet_and_timeouts_are_not_called_packet_loss()
    {
        var latency = LatencyResult.From("192.168.1.1", "ICMP", [1, 3, null, 2, 10]);
        Assert.Equal((5, 4, 1, 2.5, 10.0), (latency.Sent, latency.Received, latency.TimedOut, latency.Median, latency.P95));
        Assert.Equal((2 + 1 + 8) / 3.0, latency.Jitter!.Value, 6);
        Assert.Contains("mất gói: chưa đo được", latency.Text);

        var target = new Uri(NetworkCheck.DefaultTarget);
        StepResult dns = new(NetworkReport.DnsStep, StepStatus.Failed, 5000, "Hết hạn");
        var offline = new NetworkReport(T0, target, null, [dns, new(NetworkReport.HttpStep, StepStatus.Failed, 1, "")], latency, null);
        Assert.Contains("mạng nội bộ đang hoạt động", offline.Conclusion);
        Assert.Contains("chưa đủ để kết luận", offline.Conclusion);
        Assert.Contains("Internet vẫn dùng được", (offline with { Steps = [dns, new(NetworkReport.HttpStep, StepStatus.Ok, 1, "")] }).Conclusion);
        Assert.False(NetworkCheck.TryParseTarget("http://example.com", out _));
        Assert.False(NetworkCheck.TryParseTarget("file:///etc/passwd", out _));
    }

    [Fact]
    public void AC15_comparison_never_divides_by_zero()
    {
        var zero = new Comparison("CPU", 0, 5, Display.Percent, HigherIsBetter: false);
        Assert.Null(zero.PercentChange);
        Assert.Contains("mốc bằng 0", zero.Text);
        Assert.Contains("kém hơn", zero.Text);
        Assert.Equal(-50, new Comparison("CPU", 40, 20, Display.Percent, false).PercentChange);
        Assert.Contains("thiếu số đo", new Comparison("CPU", null, 20, Display.Percent, false).Text);
    }

    [Fact]
    public void AC05_android_output_is_parsed_and_missing_numbers_stay_missing()
    {
        var devices = Adb.ParseDevices("* daemon started successfully\nList of devices attached\nR58M123ABC   device product:a51 model:SM_A515F transport_id:1\r\n0123456789 unauthorized usb:1-2\n192.168.1.5:5555 offline\n\n");
        Assert.Equal([AndroidState.Ready, AndroidState.Unauthorized, AndroidState.Offline], devices.Select(d => d.State));
        Assert.Equal("SM A515F (…3ABC)", devices[0].Name);
        Assert.Equal([true, true, false], devices.Select(d => d.IsUsb));

        var sample = Adb.ParseSample("""
            @stat
            cpu  100 0 50 800 50 0 0 0 0 0
            @mem
            MemTotal:        4000000 kB
            MemFree:          100000 kB
            MemAvailable:    1000000 kB
            @net
            Inter-|   Receive                                                |  Transmit
             face |bytes    packets errs drop fifo frame compressed multicast|bytes    packets
                lo:  999 1 0 0 0 0 0 0 999 1 0 0 0 0 0 0
             wlan0: 1000 1 0 0 0 0 0 0 200 1 0 0 0 0 0 0
              tun0: 1000 1 0 0 0 0 0 0 200 1 0 0 0 0 0 0
            @battery
              AC powered: false
              USB powered: true
              level: 81
              temperature: 305
            @thermal
            Thermal Status: 3
            """, T0, TimeSpan.FromMilliseconds(80));
        Assert.Equal((150L, 1000L, 1000000L * 1024), (sample.CpuBusy, sample.CpuTotal, sample.AvailableMemory));
        Assert.Equal((1000L, 200L, 81, 30.5, true, 3), (sample.Received, sample.Sent, sample.BatteryPercent, sample.BatteryCelsius, sample.Charging, sample.ThermalStatus));

        var denied = Adb.ParseSample("@stat\nhead: /proc/stat: Permission denied\n@mem\n@net\n@battery\n@thermal\n", T0, TimeSpan.Zero);
        Assert.Equal(new AndroidSample(T0, TimeSpan.Zero, null, null, null, null, null, null, null, null, null, null), denied);
        Assert.All(Adb.ParseInfo("@brand\n@model\n", T0), r => Assert.Equal(MeasureStatus.Unsupported, r.Status));
    }

    [Fact]
    public async Task AC08_view_only_blocks_input_and_AC10_stopping_ends_the_real_process()
    {
        var device = new AndroidDevice("R58M123ABC", "SM A515F", AndroidState.Ready, true);
        Assert.Contains("--no-control", ControlSession.Arguments(device, viewOnly: true));
        Assert.DoesNotContain("--no-control", ControlSession.Arguments(device, viewOnly: false));
        Assert.DoesNotContain(ControlSession.Arguments(device, false), a => a.StartsWith("--record"));
        Assert.Throws<InvalidOperationException>(() => ControlSession.Start("x", "adb", device with { State = AndroidState.Unauthorized }, false));
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Phần tiến trình giả dùng shell script.");

        var folder = Directory.CreateTempSubdirectory("dm-test");
        try
        {
            string Script(string name, string body)
            {
                var path = Path.Join(folder.FullName, name);
                File.WriteAllText(path, "#!/bin/sh\n" + body);
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                return path;
            }
            using var running = ControlSession.Start(Script("run", "exec sleep 30"), "adb", device, false);
            Assert.False(running.Ended.IsCompleted);
            running.Stop();
            Assert.Equal(ControlEnd.StoppedByUser, (await running.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).End);
            using var lost = ControlSession.Start(Script("lost", "echo 'ERROR: Device disconnected' >&2; sleep 0.2; exit 2"), "adb", device, false);
            Assert.Equal(ControlEnd.Disconnected, (await lost.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).End);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void AC06_task_report_marks_gaps_and_separates_kinds_of_time()
    {
        AndroidSample Sample(long busy, long total, long received) => new(T0, TimeSpan.FromMilliseconds(50), busy, total, 1000, 400, received, 0, null, null, null, null);
        var recorder = new TaskRecorder("Mở ứng dụng", TimeSpan.Zero);
        recorder.Add(TimeSpan.FromSeconds(1), Sample(0, 0, 0));
        recorder.Add(TimeSpan.FromSeconds(3), Sample(50, 100, 500));
        recorder.Add(TimeSpan.FromSeconds(20), Sample(60, 200, 900));
        var report = recorder.Finish(TimeSpan.FromSeconds(21));
        Assert.Equal((21, 1, 30.0, 50.0, 900L), ((int)report.Observed.TotalSeconds, report.Gaps, report.CpuMedian, report.CpuPeak, report.Received));
        Assert.Contains("hai lần bấm mốc", report.Text);
        Assert.Contains("Chưa có nguồn đo", report.Text);
        Assert.Contains("Không có số đo", new TaskRecorder("x", TimeSpan.Zero).Finish(TimeSpan.FromSeconds(1)).Text);
    }

    private sealed class FakeActions : IFileActions
    {
        public Dictionary<string, FileIdentity> Files { get; } = [];
        public List<string> Trashed { get; } = [];
        public Dictionary<ProcessKey, long> Alive { get; } = [];
        public Action? AfterTrash { get; set; }
        public FileIdentity? Identify(string path) => Files.TryGetValue(path, out var f) ? f : null;
        public string? ProtectedReason(string path) => path.Contains("Windows") ? SuggestionRules.SystemComponent : null;
        public Task<ActionOutcome> TrashAsync(string path)
        {
            Trashed.Add(path);
            AfterTrash?.Invoke();
            return Task.FromResult(new ActionOutcome(ActionStatus.Done, ""));
        }
        public IReadOnlyDictionary<ProcessKey, long> AliveMemory(IReadOnlyCollection<ProcessKey> keys) => Alive.Where(a => keys.Contains(a.Key)).ToDictionary();
        public Task<ActionOutcome> CloseAsync(IReadOnlyCollection<ProcessKey> keys, CancellationToken stop) => Task.FromResult(new ActionOutcome(ActionStatus.Cancelled, "Giữ lại"));
    }

    private static readonly FileIdentity Old = new(10, T0.UtcDateTime, 5);
    private static Suggestion Direct(params ActionTarget[] targets) => new("s", 2, ActionKind.Direct, "", "", "", "", "", targets);
    private static Plan PlanOf(params ActionTarget[] targets) => Plan.Create(targets.Select(t => (Direct(targets), t)), []);

    [Fact]
    public async Task AC19_each_item_gets_its_own_result_and_changed_targets_are_not_touched()
    {
        var actions = new FakeActions { Files = { ["ok"] = Old, ["changed"] = Old with { Size = 11 }, ["swapped"] = Old with { FileId = 6 }, [@"C:\Windows\x"] = Old }, Alive = { [new(1, 1)] = 100 } };
        var app = new AppTarget("a", "App", null, [new(1, 1)], 100);
        var plan = PlanOf(new FileTarget("ok", Old), new FileTarget("changed", Old), new FileTarget("swapped", Old), new FileTarget("gone", Old), new FileTarget(@"C:\Windows\x", Old),
            app, app with { Id = "app:reused", Processes = [new(1, 2)] });
        var results = await Executor.RunAsync(plan, actions, null, default);
        Assert.Equal([ActionStatus.Done, ActionStatus.Skipped, ActionStatus.Skipped, ActionStatus.Skipped, ActionStatus.Skipped, ActionStatus.Cancelled, ActionStatus.Skipped], results.Select(r => r.Outcome.Status));
        Assert.Equal(["ok"], actions.Trashed);
    }

    [Fact]
    public async Task AC22_stopping_keeps_finished_results_and_starts_nothing_else()
    {
        using var stop = new CancellationTokenSource();
        var actions = new FakeActions { Files = { ["a"] = Old, ["b"] = Old }, AfterTrash = stop.Cancel };
        var results = await Executor.RunAsync(PlanOf(new FileTarget("a", Old), new FileTarget("b", Old)), actions, null, stop.Token);
        Assert.Equal([ActionStatus.Done, ActionStatus.Cancelled], results.Select(r => r.Outcome.Status));
        Assert.Equal(["a"], actions.Trashed);
    }

    [Fact]
    public void AC20_only_direct_items_enter_a_plan_without_duplicates_or_running_files()
    {
        var file = new FileTarget("a", Old);
        var settings = Direct(new FileTarget("c", Old)) with { Kind = ActionKind.OpenSettings };
        var plan = Plan.Create([(Direct(file), file), (Direct(file), file), (settings, settings.Targets[0]), (Direct(), new FileTarget("running.exe", Old))], ["RUNNING.exe"]);
        Assert.Equal(file, Assert.Single(plan.Items).Target);
        Assert.Equal(10, plan.FileBytes);
        Assert.Single(plan.Blocked);
        Assert.Empty(plan.Without(file).Items);
    }

    [Fact]
    public void Suggestions_need_evidence_and_never_offer_system_files_or_unpressured_apps()
    {
        var files = FakeFiles.Example().Folder(FakeFiles.Root, "Windows").Folder(FakeFiles.Root, "AppData");
        files.File(FakeFiles.Root, "cu.msi", 5).File(FakeFiles.Root, "moi.msi", 5, modified: T0.UtcDateTime).File(FakeFiles.At("Windows"), "he-thong.msi", 5).File(FakeFiles.At("AppData"), "OneDriveSetup.exe", 5);
        var tracker = new ProcessTracker();
        for (var i = 0; i <= 20; i++) tracker.Add(Raw(i * 2, i * 190, 500, 500, App(7, 1, i * 100, 100), App(9, 1, i * 60, 100, @"C:\Windows\explorer.exe")));
        AnalysisInput Input(ProcessTracker t) => new(T0, [new DriveSpace("C:", "", 1000, 50, true)], Scanner.Scan([FakeFiles.Root], files), t, null, [FakeFiles.At("a.pdf")], [], new FakeActions().ProtectedReason);

        var list = SuggestionRules.Build(Input(tracker));
        Assert.Equal(["cu.msi"], list.Single(s => s.Id == "installers").Targets.Select(t => t.Name));
        Assert.Equal(["a.pdf"], list.Single(s => s.Id == "picked").Targets.Select(t => t.Name));
        Assert.Equal("App", Assert.Single(list.Single(s => s.Id == "apps").Targets).Name);
        Assert.Contains("explorer", Assert.Single(tracker.Groups(), g => g.Path!.Contains("explorer")).Path);
        Assert.Equal(ActionKind.OpenSettings, list.Single(s => s.Id == "background").Kind);
        Assert.Equal(ActionKind.OpenSettings, list.Single(s => s.Id == "disk:C:").Kind);
        Assert.Contains("chưa kiểm tra mạng", list.Single(s => s.Id == "missing").Evidence);
        Assert.DoesNotContain(SuggestionRules.Build(Input(new ProcessTracker())), s => s.Id is "apps" or "background");
    }
}
