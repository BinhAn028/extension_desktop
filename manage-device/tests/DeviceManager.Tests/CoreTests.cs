using System.Net;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apple;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Hardware;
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
    public Dictionary<string, byte[]> Contents { get; } = [];
    public Stream Open(string path) => Contents.TryGetValue(path, out var bytes) ? new MemoryStream(bytes) : throw new IOException("Không mở được");

    /// <summary>Tệp có nội dung thật: lặp một byte, byte cuối đặt riêng.</summary>
    public FakeFiles Copy(string name, byte fill, byte last, int size = 2 << 20, int year = 2026)
    {
        var bytes = new byte[size];
        Array.Fill(bytes, fill);
        bytes[^1] = last;
        Contents[At(name)] = bytes;
        return File(Root, name, size, modified: new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }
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
    public void Duplicates_need_identical_content_and_stopping_keeps_a_labelled_partial_result()
    {
        var files = new FakeFiles().Copy("moi.zip", 1, 1).Copy("cu.zip", 1, 1, year: 2020).Copy("khac-cuoi.zip", 1, 2).Copy("khac-dau.zip", 3, 1).Copy("he-thong.zip", 1, 1).Copy("doi.zip", 1, 1)
            .Copy("a.iso", 5, 5, 3 << 20).Copy("b.iso", 5, 5, 3 << 20).Copy("nho-1", 1, 1, 100).Copy("nho-2", 1, 1, 100);
        files.File(FakeFiles.Root, "bi-khoa.zip", 2 << 20);
        files.Contents[FakeFiles.At("doi.zip")] = new byte[5]; // Đã đổi sau khi quét.
        var scan = Scanner.Scan([FakeFiles.Root], files);
        string[][] Names(DuplicateResult r) => [.. r.Groups.Select(g => g.Files.Select(i => scan.Files[i].Name).ToArray())];

        var found = Duplicates.Find(scan, files.Open, path => !path.Contains("he-thong"));
        Assert.Equal([["a.iso", "b.iso"], ["cu.zip", "moi.zip"]], Names(found));
        Assert.Equal((3L << 20, 2, true), (found.Groups[0].Extra, found.Unreadable, found.Complete));

        // Dừng khi vừa sang cỡ tệp thứ hai (lần mở thứ 12): vẫn giữ nhóm đáng giá nhất và nói rõ là chưa xong.
        using var stop = new CancellationTokenSource();
        var opened = 0;
        var partial = Duplicates.Find(scan, path => { if (++opened == 12) stop.Cancel(); return files.Open(path); }, _ => true, cancel: stop.Token);
        Assert.False(partial.Complete);
        Assert.Equal([["cu.zip", "he-thong.zip", "moi.zip"]], Names(partial));
    }

    [Fact]
    public async Task Speed_is_measured_within_the_announced_limit_and_failure_is_not_zero()
    {
        var port = new Random().Next(20000, 60000);
        using var server = new HttpListener { Prefixes = { $"http://localhost:{port}/" } };
        server.Start();
        long received = 0;
        var refuseUpload = false;
        var serving = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                HttpListenerContext context;
                try { context = await server.GetContextAsync(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                try
                {
                    var block = new byte[1 << 20];
                    if (context.Request.HttpMethod == "GET") for (var i = 0; i < 40; i++) await context.Response.OutputStream.WriteAsync(block); // Cố trả nhiều hơn mức đã xin.
                    else
                    {
                        for (int n; (n = await context.Request.InputStream.ReadAsync(block)) > 0; ) received += n;
                        if (refuseUpload) context.Response.StatusCode = 503;
                    }
                    context.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or IOException) { } // Bên đo đã ngắt khi đủ dữ liệu.
            }
        }, TestContext.Current.CancellationToken);
        var address = new Uri($"http://localhost:{port}/");

        var results = await SpeedTest.RunAsync(address, null, TestContext.Current.CancellationToken);
        Assert.Equal(["Tải xuống", "Tải lên"], results.Select(r => r.Name));
        Assert.All(results, r => Assert.True(r.Mbps > 0, r.Text));
        Assert.InRange(results[0].Bytes, SpeedTest.DownloadBytes, SpeedTest.DownloadBytes + (128 << 10));
        Assert.Equal((SpeedTest.UploadBytes, SpeedTest.UploadBytes), (results[1].Bytes, received));

        refuseUpload = true;
        var refused = (await SpeedTest.RunAsync(address, null, TestContext.Current.CancellationToken))[1];
        Assert.Null(refused.Mbps);
        Assert.Equal("Tải lên: chưa đo được. Máy chủ từ chối, mã 503.", refused.Text);
        server.Stop();
        await serving;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SpeedTest.RunAsync(address, null, new CancellationToken(true)));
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
    public async Task AC04_reused_pid_starts_a_new_history_and_processes_of_one_app_are_grouped()
    {
        // Trang Đề xuất phân tích ở luồng nền trong khi lần lấy mẫu cuối của trang trước còn đang ghi.
        var shared = new ProcessTracker();
        var adding = Task.Run(() => { for (var i = 0; i < 5000; i++) shared.Add(Raw(i, i * 50, 500, 500, App(1, 1, i, 10), App(2, i / 50, i, 10))); }, TestContext.Current.CancellationToken);
        while (!adding.IsCompleted) _ = (shared.Groups(), Pressure.Of(shared.System));
        await adding;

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

        // Đồng hồ máy bị chỉnh nhảy tới: lịch sử bị dọn thì số mẫu liền nhau cũng phải vơi theo.
        for (var i = 1; i <= 12; i++) tracker.Add(Raw(400 + i * 2, 5000 + i * 100, 500, 500));
        Assert.Equal(12, tracker.Continuous);
        tracker.Add(Raw(426, 6300, 500, 500) with { Time = T0.AddHours(2) });
        Assert.Equal((1, 1), (tracker.System.Count, tracker.Continuous));
    }

    [Fact]
    public void Heavy_apps_are_flagged_only_after_enough_samples_and_small_ones_only_when_ram_is_short()
    {
        static AppWarning? Of(int samples, long cpuPercent, long memory, long available = 500, long commit = 500)
        {
            var tracker = new ProcessTracker();
            for (var i = 0; i <= samples; i++) tracker.Add(Raw(i * 2, i * 20, available, commit, App(7, 1, i * 2 * cpuPercent, memory)));
            return AppWarning.Of(Assert.Single(tracker.Groups()), Pressure.Of(tracker.System), 1000);
        }
        Assert.Null(Of(9, 90, 900));
        Assert.Null(Of(20, 14, 199));
        Assert.Equal(("CPU cao", "dùng 15% CPU"), (Of(20, 15, 100)!.Label, Of(20, 15, 100)!.Text));
        Assert.Equal(("RAM cao", "giữ 200 B RAM (20% của máy)"), (Of(20, 0, 200)!.Label, Of(20, 0, 200)!.Text));
        Assert.Equal("CPU, RAM cao", Of(20, 40, 300)!.Label);
        Assert.Equal("RAM cao", Of(20, 0, 50, available: 50, commit: 900)!.Label); // Máy thiếu RAM: 5% cũng đáng xem.
        Assert.Null(Of(20, 0, 49, available: 50, commit: 900));

        // Vọt lên một lần không phải là dùng nhiều kéo dài.
        var spike = new ProcessTracker();
        for (var i = 0; i <= 20; i++) spike.Add(Raw(i * 2, i * 20, 500, 500, App(7, 1, i == 20 ? 200 : 0, 10)));
        Assert.Equal(100, Assert.Single(spike.Groups()).Cpu.Current);
        Assert.Null(AppWarning.Of(Assert.Single(spike.Groups()), Pressure.Of(spike.System), 1000));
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

        // Rời trang hai phút rồi quay lại: chỉ tính thời gian có đo, không tính khoảng trống.
        var paused = new ProcessTracker();
        foreach (var second in new[] { 0, 2, 4, 6, 8, 10, 130, 132, 134, 136, 138, 140 }) paused.Add(Raw(second, second * 95, 500, 500));
        Assert.Equal(10, paused.System.Count);
        Assert.Equal((false, 16.0), (Pressure.Of(paused.System).Cpu, Pressure.Of(paused.System).Observed.TotalSeconds));

        // Đồng hồ máy bị chỉnh lùi một giờ giữa chừng: vẫn kết luận được, không báo mẫu quá ngắn.
        var corrected = new ProcessTracker();
        for (var i = 0; i <= 20; i++) corrected.Add(Raw(i * 2, i * 20, 50, 950) with { Time = T0.AddSeconds(i * 2).AddHours(i > 10 ? -1 : 0) });
        Assert.True(Pressure.Of(corrected.System).Memory);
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
    public async Task AC05_an_ipad_is_read_through_the_existing_trust_and_only_the_shown_values_are_asked()
    {
        using var fake = new FakeApple();
        var usb = new AppleUsb(fake.Address);
        var cancel = TestContext.Current.CancellationToken;

        var device = Assert.Single((await usb.DevicesAsync(cancel))!); // Kết nối Wi-Fi của cùng máy không hiện lần hai.
        Assert.Equal(new AppleDevice("00008110-001A2B3C4D5E6F70", "iPad của tôi & bạn", "iPad", AppleState.Ready), device);
        var sample = await usb.ReadAsync(device.Udid, cancel);
        Assert.Equal(("iPad14,1", "18.2", 64000000000, 3200000000, 81, true), (sample.Model, sample.Version, sample.TotalDisk, sample.FreeDisk, sample.BatteryPercent, sample.Charging));
        Assert.Equal(fake.Values.Keys.Order(), fake.Asked.Order());
        Assert.Contains("iPad sắp đầy", Assert.Single(SuggestionRules.BuildApple("iPad", sample)).Title);

        fake.Values.Remove("TotalDataAvailable");
        fake.Values.Remove("BatteryCurrentCapacity");
        sample = await usb.ReadAsync(device.Udid, cancel);
        Assert.Equal([MeasureStatus.Unsupported, MeasureStatus.Unsupported], sample.Readings.TakeLast(2).Select(r => r.Status)); // Không điền số 0.
        Assert.Empty(SuggestionRules.BuildApple("iPad", sample));

        foreach (var (error, state) in new[] { ("InvalidHostID", AppleState.NotTrusted), ("PasswordProtected", AppleState.Locked), ("Khác", AppleState.Offline) })
        {
            fake.SessionError = error;
            Assert.Equal(state, (await usb.DevicesAsync(cancel))![0].State);
            await Assert.ThrowsAsync<IOException>(() => usb.ReadAsync(device.Udid, cancel));
        }
        (fake.SessionError, fake.Paired) = (null, false);
        Assert.Equal(AppleState.NotTrusted, (await usb.DevicesAsync(cancel))![0].State);
        fake.Attached = false;
        Assert.Empty((await usb.DevicesAsync(cancel))!);
        Assert.Contains("không còn cắm", (await Assert.ThrowsAsync<IOException>(() => usb.ReadAsync(device.Udid, cancel))).Message);
        fake.Garbage = true;
        await Assert.ThrowsAsync<IOException>(() => usb.DevicesAsync(cancel));
        fake.Dispose();
        Assert.Null(await usb.DevicesAsync(cancel)); // Máy chưa cài dịch vụ của Apple.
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

            // Dòng lỗi có thể tới sau khi tiến trình đã thoát. Mất dòng này thì người dùng không biết vì sao không mở được.
            using var failed = ControlSession.Start(Script("failed", "(sleep 0.2; echo 'ERROR: no device' >&2) &\nexit 1"), "adb", device, false);
            Assert.Equal((ControlEnd.FailedToStart, "ERROR: no device"), await failed.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

            // adb tự bật lại dịch vụ nền và dịch vụ giữ ống dẫn: phải báo lỗi trong hạn, không treo theo dịch vụ.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Assert.ThrowsAsync<IOException>(() => new Adb(Script("adb", "[ \"$1\" = start-server ] && exit 0\nsleep 8 &\necho 'R58M123ABC device'")).DevicesAsync(TestContext.Current.CancellationToken));
            Assert.InRange(clock.Elapsed.TotalSeconds, 0, 6);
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
    public void Places_that_fill_up_are_measured_and_listed_with_their_biggest_parts_and_no_file_twice()
    {
        const long gib = 1L << 30, mib = 1 << 20;
        var recent = T0.UtcDateTime.AddDays(-1);
        var files = new FakeFiles().Folder(FakeFiles.Root, "Temp").Folder(FakeFiles.At("Temp"), "cài đặt cũ").Folder(FakeFiles.Root, "Downloads").Folder(FakeFiles.Root, "npm").Folder(FakeFiles.Root, "wsl");
        files.File(FakeFiles.At("Temp", "cài đặt cũ"), "a.bin", 3 * gib).File(FakeFiles.At("Temp"), "mới.tmp", gib, modified: recent)
            .File(FakeFiles.At("Downloads"), "phim.mkv", 2 * gib).File(FakeFiles.At("Downloads"), "bộ.iso", gib).File(FakeFiles.At("Downloads"), "nhỏ.pdf", mib).File(FakeFiles.At("Downloads"), "vừa tải.zip", gib, modified: recent)
            .File(FakeFiles.At("npm"), "x", 2 * gib).File(FakeFiles.At("wsl"), "ext4.vhdx", 40 * gib);
        PlaceUsage Measure(PlaceKind kind, string name, string path) => PlaceUsage.Measure(new Place(kind, name, [path], "cách dọn"), files, T0, default);
        PlaceUsage[] places = [Measure(PlaceKind.Temp, "Tạm", FakeFiles.At("Temp")), Measure(PlaceKind.Downloads, "Tải xuống", FakeFiles.At("Downloads")),
            Measure(PlaceKind.Cache, "npm", FakeFiles.At("npm")), Measure(PlaceKind.VirtualDisk, "WSL: Ubuntu", FakeFiles.At("wsl", "ext4.vhdx")), Measure(PlaceKind.VirtualDisk, "Đã gỡ", FakeFiles.At("wsl", "khác.vhdx"))];
        Assert.Equal([(4 * gib, 3 * gib), (4 * gib + mib, 3 * gib + mib), (2 * gib, 2 * gib), (40 * gib, 0), (0, 0)], places.Select(p => (p.Size, p.StaleSize)));

        var drive = new DriveSpace(Path.GetPathRoot(FakeFiles.Root)!, "", 100 * gib, 5 * gib, true);
        AnalysisInput input = new(T0, [drive], null, new ProcessTracker(), null, [], [], _ => null) { Places = places, Trash = new TrashInfo(6 * gib, 9) { ByDrive = new Dictionary<string, long> { [drive.Name] = 6 * gib } } };
        var list = SuggestionRules.Build(input);
        Assert.Equal(["disk:" + drive.Name, "trash", "temp", "downloads", "cache", "vdisk", "missing"], list.Select(s => s.Id)); // Vấn đề trước, rồi thứ dọn được nhiều nhất.
        Assert.Equal(["WSL: Ubuntu", "Thùng rác", "Tải xuống", "Tạm", "npm"], list[0].Parts.Select(p => p.Name));
        Assert.Equal(drive.Name, list[0].ScanRoot);
        Assert.Equal("cài đặt cũ", list.Single(s => s.Id == "temp").Parts[0].Name);
        Assert.Equal("cách dọn", Assert.Single(list.Single(s => s.Id == "cache").Parts).Note);
        Assert.Equal(["phim.mkv", "bộ.iso"], list.Single(s => s.Id == "downloads").Targets.Select(t => t.Name));
        Assert.All(list, s => Assert.True(s.Steps.Count > 0 || s.Action.Length > 0));

        // Quét rồi: bộ cài đã có thẻ riêng, nên không nhắc lại ở Tải xuống. Tệp đã chuyển đi thì biến mất.
        var scan = Scanner.Scan([Path.GetPathRoot(FakeFiles.Root)!, FakeFiles.Root], new RootedFiles(files));
        var scanned = SuggestionRules.Build(input with { Scan = scan, MovedFiles = [FakeFiles.At("Downloads", "phim.mkv")] });
        Assert.Equal(["bộ.iso"], scanned.Single(s => s.Id == "installers").Targets.Select(t => t.Name));
        Assert.Equal(ActionKind.Guide, scanned.Single(s => s.Id == "downloads").Kind);
        Assert.Null(scanned[0].ScanRoot);
        Assert.Equal(scanned.SelectMany(s => s.Targets).Count(), scanned.SelectMany(s => s.Targets).Select(t => t.Id).Distinct().Count());

        // WSL để lại tệp hoán trang và bản ghi lỗi: thẻ riêng, chừa tệp mới nhất, và không cộng hai lần vào thư mục tạm.
        files.Folder(FakeFiles.At("Temp"), "cũ").Folder(FakeFiles.At("Temp"), "mới").Folder(FakeFiles.At("Temp"), "wsl-crashes")
            .File(FakeFiles.At("Temp", "cũ"), "swap.vhdx", 4 * gib).File(FakeFiles.At("Temp", "mới"), "swap.vhdx", 5 * gib, modified: recent).File(FakeFiles.At("Temp", "wsl-crashes"), "a.dmp", 3 * gib);
        var wsl = SuggestionRules.Build(input with { Places = [Measure(PlaceKind.Temp, "Tạm", FakeFiles.At("Temp"))] });
        Assert.Equal([FakeFiles.At("Temp", "cũ", "swap.vhdx"), FakeFiles.At("Temp", "wsl-crashes", "a.dmp")], wsl.Single(s => s.Id == "wsl-left").Targets.Select(t => ((FileTarget)t).Path));
        Assert.Equal((7 * gib, 9 * gib), (wsl.Single(s => s.Id == "wsl-left").Reviewable, wsl.Single(s => s.Id == "temp").Reviewable));
        Assert.Equal(["Tệp hoán trang WSL mới nhất", "cài đặt cũ", "mới.tmp"], wsl.Single(s => s.Id == "temp").Parts.Select(p => p.Name));

        Assert.DoesNotContain(SuggestionRules.Build(input with { Places = [], Trash = null }), s => s.Id is "temp" or "downloads" or "cache" or "vdisk" or "trash");
    }

    /// <summary>Cho phép quét từ gốc ổ, nơi chỉ có thư mục dữ liệu giả.</summary>
    private sealed class RootedFiles(FakeFiles files) : IDirectoryLister
    {
        public IEnumerable<RawEntry> List(string folder) => files.Folders.ContainsKey(folder) ? files.List(folder) : [new RawEntry(Path.GetFileName(FakeFiles.Root), EntryKind.Folder)];
    }

    [Fact]
    public void Windows_settings_disks_and_installed_apps_give_suggestions_only_past_their_limits()
    {
        AnalysisInput input = new(T0, [], null, new ProcessTracker(), null, [], [], _ => null);
        IEnumerable<string> Ids(AnalysisInput i) => SuggestionRules.Build(i).Select(s => s.Id).Where(id => id != "missing");
        StartupItem[] Items(int on) => [.. Enumerable.Range(0, on).Select(i => new StartupItem($"m{i}", "", "Của bạn", true)), new StartupItem("tắt", "", "Của bạn", false)];
        Assert.Empty(Ids(input with { Startup = Items(7), Installed = [new("Nhỏ", null, null, 100), new("Không khai", null, null, null)], System = new SystemState(TimeSpan.FromDays(6), false, false) }));
        Assert.Equal(["startup", "installed", "uptime"], Ids(input with { Startup = Items(8), Installed = [new("Lớn", null, null, 2L << 30)], System = new SystemState(TimeSpan.FromDays(8), false, null) }));
        Assert.Equal(["trash", "restart", "sense"], Ids(input with { Trash = new TrashInfo(2L << 30, 1), System = new SystemState(TimeSpan.FromDays(8), true, false) }));

        DiskHealth Disk(int used, double errors) => new("Ổ", "SSD NVMe", 40, used, 100, 10, 1, 1, errors);
        Assert.Empty(Ids(input with { Disks = [Disk(79, 0)] }));
        Assert.Equal(["wear:Ổ"], Ids(input with { Disks = [Disk(80, 0)] }));
        Assert.Equal((0, "errors:Ổ"), SuggestionRules.Build(input with { Disks = [Disk(80, 2)] }).Select(s => (s.Priority, s.Id)).First());

        // Máy chưa quá tải: ứng dụng nặng chỉ là thông tin. Khi quá tải thì đã có thẻ riêng, không lặp lại.
        ProcessTracker Load(int busy)
        {
            var tracker = new ProcessTracker();
            for (var i = 0; i <= 20; i++) tracker.Add(Raw(i * 2, i * 2 * busy, 500, 500, App(7, 1, i * 2 * 30, 300)));
            return tracker;
        }
        Assert.Equal(["heavy"], Ids(input with { Tracker = Load(40) }));
        Assert.Equal(["apps"], Ids(input with { Tracker = Load(95) }));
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

        Assert.All(list, s => Assert.NotEmpty(s.Brief));

        // Máy ảo giữ nhiều RAM bị Windows xếp vào dịch vụ: vẫn phải chỉ ra, trước các ứng dụng nhỏ hơn, và không mời đóng trực tiếp.
        var hosting = new ProcessTracker();
        for (var i = 0; i <= 20; i++) hosting.Add(Raw(i * 2, i * 10, 50, 900, App(7, 1, 0, 100), App(8, 1, 0, 400) with { Path = null, Name = "vmmem", State = ProcessState.Service }, App(9, 1, 0, 300) with { Path = null, Name = "MsMpEng.exe", State = ProcessState.Service }));
        var busy = SuggestionRules.Build(Input(hosting)).Where(s => s.Id is "vm" or "apps" or "background").ToList();
        Assert.Equal(["vm", "apps"], busy.Select(s => s.Id));
        Assert.Equal((ActionKind.Guide, "400 B", 40.0, 0), (busy[0].Kind, busy[0].Value, busy[0].Percent, busy[0].Targets.Count));
        Assert.Equal(("RAM đã dùng 95%", 95.0), (busy[1].Value, busy[1].Percent));

        // Không bao giờ mời đóng chính mình, dù đang tải nặng.
        var own = new ProcessTracker();
        for (var i = 0; i <= 20; i++) own.Add(Raw(i * 2, i * 190, 500, 500, App(Environment.ProcessId, 1, i * 160, 100)));
        Assert.DoesNotContain(SuggestionRules.Build(Input(own)), s => s.Id is "apps" or "background");
        Assert.NotNull(SuggestionRules.KeepReason(own.Groups()[0], _ => null));
        Assert.Null(SuggestionRules.KeepReason(tracker.Groups().Single(g => !g.Path!.Contains("explorer")), _ => null));

        // Sức khỏe ổ: chỉ báo hỏng khi chính ổ báo; nóng là chuyện khác; không đọc được thì không kết luận.
        var log = new byte[512];
        (log[1], log[2], log[3], log[4], log[5], log[48], log[128], log[129]) = (0x35, 0x01, 100, 10, 8, 2, 0x5C, 0x1B);
        var healthy = DiskHealth.FromNvmeLog("Tốt", log);
        Assert.Equal((36, 8, 100, 7004.0, 1_024_000.0, null), (healthy.Celsius, healthy.UsedPercent, healthy.SparePercent, healthy.Hours, healthy.WrittenBytes, healthy.Problem));
        IEnumerable<string> Checked(DiskHealth disk, long trash = 0) => SuggestionRules.Build(Input(new ProcessTracker()) with { Disks = [disk], Trash = new TrashInfo(trash, 3) })
            .Where(s => s.Id.StartsWith("health") || s.Id.StartsWith("hot") || s.Id == "trash").Select(s => $"{s.Priority} {s.Id}");
        Assert.Empty(Checked(healthy));
        Assert.Empty(Checked(new DiskHealth("Ổ SATA", "SSD")));
        Assert.Equal(["0 health:Tốt"], Checked(healthy with { SparePercent = 5 }));
        Assert.Equal(["0 health:Tốt"], Checked(healthy with { Warning = 4 }));
        Assert.Equal(["0 hot:Tốt"], Checked(healthy with { Warning = 2 }));
        Assert.Equal(["2 trash"], Checked(healthy, SuggestionRules.LargeTrash));
    }
}
