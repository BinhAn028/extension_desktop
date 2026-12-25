using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DeviceManager.Core;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Network;
using DeviceManager.Core.Optimize;
using DeviceManager.Core.Storage;
using DeviceManager.Core.Windows;
using Xunit;

namespace DeviceManager.Tests;

/// <summary>Đối chiếu lớp đọc dữ liệu với Windows thật. Chỉ đụng tới tệp và tiến trình do chính test tạo.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsTests : IDisposable
{
    private readonly DirectoryInfo _folder;

    public WindowsTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Chỉ chạy trên Windows.");
        _folder = Directory.CreateTempSubdirectory("dm-test");
    }

    public void Dispose() => _folder.Delete(recursive: true);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string link, string existing, nint security);

    private string Write(string name, int size)
    {
        var path = Path.Join(_folder.FullName, name);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    [Fact]
    public void Known_places_and_windows_state_are_read_without_admin_rights()
    {
        var platform = new WindowsPlatform();
        var places = platform.Places();
        Assert.Contains(places, p => p.Kind == PlaceKind.Temp);
        Assert.All(places.SelectMany(p => p.Paths), p => Assert.True(Path.Exists(p), p));
        Assert.InRange(platform.State().Uptime, TimeSpan.FromSeconds(1), TimeSpan.FromDays(3650));
        Assert.True(platform.Trash() is not { } trash || trash.ByDrive.Values.Sum() <= trash.Bytes);
        Write("tệp.bin", 5000);
        Assert.Equal((8192, 1), PlaceUsage.Measure(new Place(PlaceKind.Temp, "", [_folder.FullName]), platform.Files, DateTimeOffset.Now, default) is var usage ? (usage.Size, usage.Files) : default);
        Assert.Equal(8192, PlaceUsage.Measure(new Place(PlaceKind.VirtualDisk, "", [Path.Join(_folder.FullName, "tệp.bin")]), platform.Files, DateTimeOffset.Now, default).Size);
    }

    [Fact]
    public void Scan_reads_sizes_and_counts_hard_links_once()
    {
        var file = Write("tiếng việt.bin", 5000);
        Assert.True(CreateHardLinkW(file + ".link", file, 0));
        for (var i = 0; i < 1500; i++) Write($"nhiều tệp để cần hơn một vùng đệm {i}.txt", 1);
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{_folder.FullName}\\vong\" \"{_folder.FullName}\"") { CreateNoWindow = true })!.WaitForExit();

        var platform = new WindowsPlatform();
        var scan = Scanner.Scan([_folder.FullName], platform.Files, cancel: TestContext.Current.CancellationToken);
        Assert.Equal((1501, 6500, 1), (scan.Files.Count, (int)scan.TotalSize, scan.HardLinkDuplicates));
        Assert.Equal(SkipReason.Link, Assert.Single(scan.Skipped).Reason);
        Assert.False(scan.MayCountHardLinksTwice);

        var entry = scan.Files.Single(f => f.Size == 5000);
        Assert.Equal(8192, entry.Allocated);
        Assert.Equal(new FileIdentity(5000, File.GetLastWriteTimeUtc(file), entry.FileId), platform.Identify(file));
        Assert.Null(platform.Identify(file + ".khong-co"));
        // Mở thư mục qua lối tắt thì quét đúng chỗ thật, để không đếm hai lần và vẫn nhận ra vùng hệ thống.
        Assert.Equal([_folder.FullName], Scanner.Scan([Path.Join(_folder.FullName, "vong"), _folder.FullName], platform.Files, cancel: new CancellationToken(true)).Roots, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), platform.Files.Resolve(@"C:\Users\All Users"), ignoreCase: true);
        Assert.Equal(@"C:\", platform.Files.Resolve(@"C:\"));
        Directory.Delete(Path.Join(_folder.FullName, "vong")); // Gỡ junction trước, nếu không việc dọn thư mục sẽ lỗi.
    }

    [Fact]
    public async Task Trash_is_recoverable_and_refuses_places_without_a_recycle_bin()
    {
        var file = Write("bo.txt", 10);
        var (outcome, recycled) = await RecycleBin.MoveAsync(file);
        Assert.Equal(ActionStatus.Done, outcome.Status);
        Assert.False(File.Exists(file));
        Assert.Equal(10, new FileInfo(recycled!).Length);
        // Dọn đúng tệp của test khỏi Thùng rác, cùng tệp mô tả $I đi kèm.
        File.Delete(recycled!);
        File.Delete(Path.Join(Path.GetDirectoryName(recycled), "$I" + Path.GetFileName(recycled)![2..]));

        var share = $@"\\localhost\{_folder.FullName[0]}$\{_folder.FullName[3..]}";
        Assert.SkipUnless(Directory.Exists(share), "Không mở được đường dẫn mạng để thử ổ không có Thùng rác.");
        var kept = Write("giu.txt", 10);
        outcome = (await RecycleBin.MoveAsync(Path.Join(share, "giu.txt"))).Outcome;
        Assert.True(File.Exists(kept), outcome.Detail);
        Assert.Equal(ActionStatus.Skipped, outcome.Status);
    }

    [Fact]
    public async Task Process_numbers_match_dotnet_and_rates_come_from_two_samples()
    {
        var platform = new WindowsPlatform();
        var tracker = new ProcessTracker();
        tracker.Add(platform.Sample());
        var spin = Stopwatch.StartNew();
        while (spin.ElapsedMilliseconds < 1500) { }
        var raw = platform.Sample();
        tracker.Add(raw);

        using var self = Process.GetCurrentProcess();
        var mine = raw.Processes.Single(p => p.Key.Pid == self.Id);
        Assert.Equal(self.StartTime.ToFileTimeUtc(), mine.Key.StartTicks);
        Assert.Equal(self.MainModule!.FileName, mine.Path!, ignoreCase: true);
        Assert.InRange(mine.Memory, 1 << 20, self.WorkingSet64 + (64 << 20));
        Assert.InRange(tracker.HistoryOf(mine.Key)[^1].Cpu, 50.0 / Environment.ProcessorCount, 100);
        var system = tracker.System[^1];
        Assert.InRange(system.Cpu, 50.0 / Environment.ProcessorCount, 100);
        Assert.Equal(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, system.TotalMemory);
        Assert.NotNull(system.DiskBusy);
        Assert.Contains(raw.Processes, p => p.State == ProcessState.Service);
        TestContext.Current.TestOutputHelper!.WriteLine(system.ToString());
        TestContext.Current.TestOutputHelper!.WriteLine(string.Join("\n", raw.Processes.Where(p => p.State == ProcessState.Window).Select(p => p.State).GroupBy(s => s).Select(g => $"{g.Key}: {g.Count()}")));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Closing_an_app_is_a_normal_request()
    {
        var platform = new WindowsPlatform();
        using var notepad = Process.Start(Path.Join(Environment.SystemDirectory, "notepad.exe"));
        try
        {
            notepad.WaitForInputIdle(5000);
            await Task.Delay(500, TestContext.Current.CancellationToken);
            var key = platform.Sample().Processes.Single(p => p.Key.Pid == notepad.Id);
            Assert.Equal(ProcessState.Window, key.State);
            Assert.Equal(ActionStatus.Done, (await platform.CloseAsync([key.Key], TestContext.Current.CancellationToken)).Status);
            Assert.Empty(platform.AliveMemory([key.Key]));
            Assert.Equal(ActionStatus.Skipped, (await platform.CloseAsync([new ProcessKey(Environment.ProcessId, 0)], default)).Status);
        }
        finally { if (!notepad.HasExited) notepad.Kill(); }
    }

    [Fact]
    public void Hardware_apps_and_network_are_read_and_system_files_are_protected()
    {
        var platform = new WindowsPlatform();
        var output = TestContext.Current.TestOutputHelper!;
        foreach (var r in platform.Hardware()) output.WriteLine($"{r.Label}: {r.Value} [{r.StatusText}]");
        Assert.Contains(platform.Hardware(), r => r is { Label: "CPU", Status: MeasureStatus.Measured });
        Assert.Contains(platform.Hardware(), r => r is { Label: "Màn hình", Status: MeasureStatus.Measured });
        var disks = platform.Disks();
        Assert.NotEmpty(disks);
        foreach (var disk in disks) output.WriteLine($"{disk.Model}: {disk.Summary}. {disk.Detail}");
        Assert.All(disks.Where(d => d.IsKnown), d => Assert.InRange(d.Celsius ?? 30, 1, 100));
        output.WriteLine($"Thùng rác: {platform.Trash()}");
        Assert.NotNull(platform.Trash());
        var startup = platform.StartupItems();
        output.WriteLine($"Khởi động cùng máy: {startup.Count(s => s.Enabled)} bật, {startup.Count(s => !s.Enabled)} tắt; theo nguồn {string.Join(", ", startup.GroupBy(s => s.Source).Select(g => $"{g.Key} {g.Count()}"))}");
        Assert.All(startup, s => Assert.NotEmpty(s.Name));
        var apps = platform.InstalledApps();
        output.WriteLine($"Ứng dụng đã cài: {apps.Count}, có dung lượng: {apps.Count(a => a.Size > 0)}");
        Assert.NotEmpty(apps);
        var link = NetworkCheck.ActiveLink();
        output.WriteLine($"Mạng: {link?.Kind}, {link?.LinkMbps} Mbps, có router: {link?.Gateway is not null}");
        if (link is not null) foreach (var r in platform.WifiDetails(link)) output.WriteLine($"{r.Label}: {r.Value} [{r.StatusText}]");

        Assert.Equal(SuggestionRules.SystemComponent, platform.ProtectedReason(Path.Join(Environment.SystemDirectory, "notepad.exe")));
        Assert.NotNull(platform.ProtectedReason(@"C:\pagefile.sys"));
        Assert.Null(platform.ProtectedReason(Path.Join(_folder.FullName, "a.txt")));
    }
}
