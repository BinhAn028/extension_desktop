using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Optimize;

namespace DeviceManager.Core.Windows;

[SupportedOSPlatform("windows")]
internal sealed class Processes
{
    private const int SystemProcessInformation = 5, SystemPageFileInformation = 18, LengthMismatch = unchecked((int)0xC0000004);
    private readonly ConcurrentDictionary<ProcessKey, (string Name, string? Path)> _names = [];

    private readonly record struct Entry(ProcessKey Key, string Image, int Session, long CpuTicks, long Memory, ulong Read, ulong Write);

    public unsafe SystemRaw Sample()
    {
        var clock = Stopwatch.GetElapsedTime(0);
        if (!Native.GetSystemTimes(out var idle, out var kernel, out var user)) throw new Win32Exception();
        if (!Native.GetPerformanceInfo(out var memory, (uint)sizeof(Native.PerformanceInformation))) throw new Win32Exception();
        var page = (long)memory.PageSize;
        var entries = Entries();
        var windowed = Windows().Select(w => w.Pid).ToHashSet();

        var processes = new List<ProcessRaw>(entries.Count);
        foreach (var entry in entries)
        {
            var (name, path) = _names.GetOrAdd(entry.Key, _ => Describe(entry));
            var state = windowed.Contains(entry.Key.Pid) ? ProcessState.Window
                : entry.Session == 0 || entry.Image.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase) ? ProcessState.Service
                : path is null ? ProcessState.Unknown : ProcessState.Background;
            processes.Add(new ProcessRaw(entry.Key, name, path, state, entry.CpuTicks, entry.Memory, entry.Read, entry.Write));
        }
        foreach (var gone in _names.Keys.Except(entries.Select(e => e.Key)).ToList()) _names.TryRemove(gone, out _);

        // Thời gian kernel của GetSystemTimes đã gồm thời gian rảnh.
        return new SystemRaw(DateTimeOffset.Now, clock, kernel + user - idle, kernel + user, (long)memory.PhysicalTotal * page, (long)memory.PhysicalAvailable * page,
            (long)memory.CommitTotal * page, (long)memory.CommitLimit * page, PageFileUsed(page), Disk(), processes);
    }

    public Dictionary<ProcessKey, long> AliveMemory(IReadOnlyCollection<ProcessKey> keys) =>
        Entries().Where(e => keys.Contains(e.Key)).ToDictionary(e => e.Key, e => e.Memory);

    private static unsafe List<Entry> Entries()
    {
        var size = 1u << 20;
        while (true)
        {
            var buffer = (byte*)NativeMemory.Alloc(size);
            try
            {
                var status = Native.NtQuerySystemInformation(SystemProcessInformation, buffer, size, out var needed);
                if (status == LengthMismatch)
                {
                    size = Math.Max(needed, size) + (256 << 10);
                    continue;
                }
                if (status < 0) throw new IOException($"Windows không trả danh sách tiến trình (0x{status:X8}).");

                // SYSTEM_PROCESS_INFORMATION bản 64-bit.
                var entries = new List<Entry>();
                for (var p = buffer; ; p += *(uint*)p)
                {
                    var pid = (int)*(long*)(p + 80);
                    var image = *(char**)(p + 64);
                    if (pid != 0) // PID 0 là thời gian rảnh, không phải tiến trình.
                        entries.Add(new Entry(new ProcessKey(pid, *(long*)(p + 32)), image == null ? "" : new string(image, 0, *(ushort*)(p + 56) / 2), *(int*)(p + 100),
                            *(long*)(p + 40) + *(long*)(p + 48), *(long*)(p + 8), *(ulong*)(p + 232), *(ulong*)(p + 240)));
                    if (*(uint*)p == 0) return entries;
                }
            }
            finally
            {
                NativeMemory.Free(buffer);
            }
        }
    }

    private static (string, string?) Describe(Entry entry)
    {
        var fallback = entry.Image.Length > 0 ? entry.Image : $"PID {entry.Key.Pid}";
        if (ImagePath(entry.Key.Pid) is not { } path) return (fallback, null);
        try
        {
            var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            return (string.IsNullOrEmpty(description) ? fallback : $"{description} ({entry.Image})", path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (fallback, path); }
    }

    private static unsafe string? ImagePath(int pid)
    {
        using var process = Native.OpenProcess(Native.ProcessQueryLimitedInformation, false, pid);
        if (process.IsInvalid) return null;
        var name = stackalloc char[1024];
        var length = 1024u;
        return Native.QueryFullProcessImageNameW(process, 0, name, ref length) ? new string(name, 0, (int)length) : null;
    }

    private static unsafe long? PageFileUsed(long page)
    {
        var buffer = stackalloc byte[4096];
        if (Native.NtQuerySystemInformation(SystemPageFileInformation, buffer, 4096, out var written) < 0) return null;
        if (written == 0) return 0;
        long used = 0;
        for (var p = buffer; ; p += *(uint*)p)
        {
            used += *(uint*)(p + 8) * page;
            if (*(uint*)p == 0) return used;
        }
    }

    private static unsafe DiskCounters? Disk()
    {
        using var volume = Native.CreateFileW($@"\\.\{Environment.SystemDirectory[..2]}", 0, Native.ShareAll, 0, Native.OpenExisting, 0, 0);
        if (volume.IsInvalid) return null;
        var data = stackalloc long[11]; // DISK_PERFORMANCE, 88 byte.
        return Native.DeviceIoControl(volume, Native.IoctlDiskPerformance, null, 0, data, 88, out _, 0) ? new DiskCounters(data[0], data[1], data[4], data[7]) : null;
    }

    /// <summary>Cửa sổ chính đang có trên màn hình hoặc thanh tác vụ, kèm tiến trình thật của ứng dụng Store.</summary>
    private static List<(nint Handle, int Pid)> Windows()
    {
        var windows = new List<(nint, int)>();
        Native.EnumWindows((window, _) =>
        {
            const uint owner = 4, cloaked = 14;
            if (!Native.IsWindowVisible(window) || Native.GetWindowTextLengthW(window) == 0 || Native.GetWindow(window, owner) != 0) return true;
            if (Native.DwmGetWindowAttribute(window, cloaked, out var hidden, 4) == 0 && hidden != 0) return true;
            Native.GetWindowThreadProcessId(window, out var pid);
            var name = new StringBuilder(64);
            Native.GetClassNameW(window, name, name.Capacity);
            if (name.ToString() is "Progman" or "WorkerW") return true; // Màn hình nền.
            if (name.ToString() == "ApplicationFrameWindow")
            {
                var host = pid;
                Native.EnumChildWindows(window, (child, _) =>
                {
                    Native.GetWindowThreadProcessId(child, out var inner);
                    if (inner == host) return true;
                    pid = inner;
                    return false;
                }, 0);
            }
            windows.Add((window, pid));
            return true;
        }, 0);
        return windows;
    }

    public async Task<ActionOutcome> CloseAsync(IReadOnlyCollection<ProcessKey> keys, CancellationToken stop)
    {
        var pids = keys.Select(k => k.Pid).ToHashSet();
        if (pids.Contains(Environment.ProcessId)) return new ActionOutcome(ActionStatus.Skipped, "Đây là chính Device Manager.");
        var windows = Windows().Where(w => pids.Contains(w.Pid)).ToList();
        if (windows.Count == 0) return new ActionOutcome(ActionStatus.Skipped, "Ứng dụng không còn cửa sổ để yêu cầu đóng. Ứng dụng không bị ép dừng.");

        var denied = windows.Count(w => !Native.PostMessageW(w.Handle, Native.WmClose, 0, 0));
        if (denied == windows.Count) return new ActionOutcome(ActionStatus.Failed, "Windows từ chối yêu cầu, thường vì ứng dụng chạy quyền quản trị. Hãy tự đóng ứng dụng.");

        // Chờ lâu hơn khi ứng dụng đang hỏi lưu tài liệu: hộp thoại làm cửa sổ chính bị khóa.
        var clock = Stopwatch.StartNew();
        while (true)
        {
            if (AliveMemory(keys).Count == 0) return new ActionOutcome(ActionStatus.Done, "Ứng dụng đã thoát.");
            var open = Windows().Where(w => pids.Contains(w.Pid)).ToList();
            var asking = open.Any(w => !Native.IsWindowEnabled(w.Handle));
            if (stop.IsCancellationRequested) return new ActionOutcome(ActionStatus.Unverified, "Đã gửi yêu cầu đóng nhưng dừng chờ trước khi biết kết quả.");
            if (clock.Elapsed > TimeSpan.FromMinutes(2)) return new ActionOutcome(ActionStatus.Unverified, "Ứng dụng vẫn đang chờ bạn trả lời hộp thoại.");
            if (clock.Elapsed > TimeSpan.FromSeconds(10) && !asking)
                return open.Count == 0
                    ? new ActionOutcome(ActionStatus.Unverified, "Cửa sổ đã đóng nhưng ứng dụng vẫn chạy nền.")
                    : new ActionOutcome(ActionStatus.Cancelled, "Ứng dụng vẫn mở: bạn đã chọn giữ lại, hoặc ứng dụng không nhận yêu cầu đóng. Ứng dụng không bị ép dừng.");
            await Task.Delay(300, CancellationToken.None);
        }
    }
}
