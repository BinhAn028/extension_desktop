using System.Diagnostics;

namespace DeviceManager.Core.Apps;

/// <summary>PID kèm thời điểm khởi chạy, để không ghép nhầm khi PID được dùng lại (APP-03).</summary>
public readonly record struct ProcessKey(int Pid, long StartTicks);

public enum ProcessState { Window, Background, Service, Unknown }

/// <param name="Memory">Bộ nhớ làm việc riêng, không gồm phần dùng chung với tiến trình khác.</param>
/// <param name="ReadBytes">Bộ đếm mọi thao tác đọc: tệp, mạng và thiết bị.</param>
public sealed record ProcessRaw(ProcessKey Key, string Name, string? Path, ProcessState State, long CpuTicks, long Memory, ulong ReadBytes, ulong WriteBytes);

public sealed record DiskCounters(long ReadBytes, long WriteBytes, long IdleTicks, long QueryTicks);

/// <param name="Clock">Đồng hồ đơn điệu, dùng để tính tốc độ.</param>
/// <param name="CpuBusyTicks">Tổng thời gian bận của mọi lõi.</param>
public sealed record SystemRaw(DateTimeOffset Time, TimeSpan Clock, long CpuBusyTicks, long CpuTotalTicks, long TotalMemory, long AvailableMemory,
    long CommitUsed, long CommitLimit, long? SwapUsed, DiskCounters? Disk, IReadOnlyList<ProcessRaw> Processes);

public sealed record SystemSample(DateTimeOffset Time, double Cpu, long TotalMemory, long AvailableMemory, long CommitUsed, long CommitLimit,
    long? SwapUsed, double? DiskRead, double? DiskWrite, double? DiskBusy);

public sealed record ProcessSample(DateTimeOffset Time, double Cpu, long Memory, double Read, double Write);

public sealed record Spread(double Current, double Median, double Peak)
{
    public static Spread Of(IReadOnlyCollection<double> values) =>
        values.Count == 0 ? new Spread(0, 0, 0) : new Spread(values.Last(), Statistics.Median(values)!.Value, values.Max());
}

/// <summary>Một ứng dụng: các tiến trình cùng tệp chạy, hoặc một tiến trình riêng khi chưa xác định được quan hệ.</summary>
public sealed record AppGroup(string Key, string Name, string? Path, ProcessState State, IReadOnlyList<ProcessRaw> Members,
    Spread Cpu, Spread Memory, double Read, double Write, int Samples)
{
    public bool IsSelf => Members.Any(m => m.Key.Pid == Environment.ProcessId);

    /// <summary>RAM mà WSL, Docker hoặc Hyper-V đang giữ. Windows xếp vào dịch vụ, nhưng người dùng tự bật và tự tắt được.</summary>
    public bool IsVirtualMachine => State == ProcessState.Service && Path is null && Name.StartsWith("vmmem", StringComparison.OrdinalIgnoreCase);
    public string FriendlyName => IsVirtualMachine ? "Máy ảo (WSL, Docker, Hyper-V)" : Name;
}

/// <summary>Tính tốc độ từ hai lần đọc liên tiếp và giữ lịch sử 5 phút trong RAM.</summary>
public sealed class ProcessTracker
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan History = TimeSpan.FromMinutes(5);

    /// <summary>Nghỉ lâu hơn mức này thì chỉ lấy mốc mới, không tính trung bình qua khoảng trống.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(6);

    private readonly Lock _gate = new(); // Trang Đề xuất đọc ở luồng nền trong khi lần lấy mẫu cuối có thể còn đang ghi.
    private readonly List<SystemSample> _system = [];
    private readonly Dictionary<ProcessKey, List<ProcessSample>> _processes = [];
    private SystemRaw? _last;
    private long _addedAt;
    private int _run;

    public IReadOnlyList<SystemSample> System { get { lock (_gate) return [.. _system]; } }

    /// <summary>Số mẫu đo liền nhau tính đến lúc này. Bằng 0 sau khi ngừng đo, vì số cũ không còn cho biết tình trạng hiện tại.</summary>
    public int Continuous => Stopwatch.GetElapsedTime(_addedAt) > MaxGap ? 0 : Math.Min(_run, _system.Count); // Đồng hồ máy bị chỉnh thì lịch sử vơi đi trước bộ đếm.

    public IReadOnlyList<ProcessSample> HistoryOf(ProcessKey key) => _processes.TryGetValue(key, out var samples) ? samples : [];

    public void Add(SystemRaw raw)
    {
        using var locked = _gate.EnterScope();
        var previous = _last;
        _last = raw;
        _addedAt = Stopwatch.GetTimestamp();
        foreach (var gone in _processes.Keys.Except(raw.Processes.Select(p => p.Key)).ToList()) _processes.Remove(gone);
        _system.RemoveAll(s => raw.Time - s.Time > History);
        foreach (var samples in _processes.Values) samples.RemoveAll(s => raw.Time - s.Time > History);

        if (previous is null) return;
        var elapsed = raw.Clock - previous.Clock;
        var cpuTotal = raw.CpuTotalTicks - previous.CpuTotalTicks;
        if (elapsed <= TimeSpan.Zero || elapsed > MaxGap || cpuTotal <= 0)
        {
            _run = 0;
            return;
        }

        var seconds = elapsed.TotalSeconds;
        double? read = null, write = null, busy = null;
        if (raw.Disk is { } disk && previous.Disk is { } before)
        {
            read = Math.Max(0, disk.ReadBytes - before.ReadBytes) / seconds;
            write = Math.Max(0, disk.WriteBytes - before.WriteBytes) / seconds;
            if (disk.QueryTicks > before.QueryTicks)
                busy = Math.Clamp(100 - 100.0 * (disk.IdleTicks - before.IdleTicks) / (disk.QueryTicks - before.QueryTicks), 0, 100);
        }
        _system.Add(new SystemSample(raw.Time, Math.Clamp(100.0 * (raw.CpuBusyTicks - previous.CpuBusyTicks) / cpuTotal, 0, 100), raw.TotalMemory,
            raw.AvailableMemory, raw.CommitUsed, raw.CommitLimit, raw.SwapUsed, read, write, busy));
        _run++;

        var old = previous.Processes.ToDictionary(p => p.Key);
        foreach (var process in raw.Processes)
        {
            if (!old.TryGetValue(process.Key, out var was)) continue;
            if (!_processes.TryGetValue(process.Key, out var samples)) _processes[process.Key] = samples = [];
            samples.Add(new ProcessSample(raw.Time, Math.Clamp(100.0 * (process.CpuTicks - was.CpuTicks) / cpuTotal, 0, 100), process.Memory,
                Delta(process.ReadBytes, was.ReadBytes) / seconds, Delta(process.WriteBytes, was.WriteBytes) / seconds));
        }

        static double Delta(ulong now, ulong before) => now >= before ? now - before : 0;
    }

    public IReadOnlyList<AppGroup> Groups()
    {
        using var locked = _gate.EnterScope();
        if (_last is null) return [];
        return [.. _last.Processes.GroupBy(GroupKey).Select(g =>
        {
            var members = g.ToList();
            var totals = members.SelectMany(m => HistoryOf(m.Key)).GroupBy(s => s.Time).OrderBy(t => t.Key)
                .Select(t => (Cpu: t.Sum(s => s.Cpu), Memory: (double)t.Sum(s => s.Memory), Read: t.Sum(s => s.Read), Write: t.Sum(s => s.Write))).ToList();
            var memory = totals.Count > 0 ? totals.ConvertAll(t => t.Memory) : [members.Sum(m => (double)m.Memory)];
            var state = members.Any(m => m.State == ProcessState.Window) ? ProcessState.Window : members[0].State;
            return new AppGroup(g.Key, members[0].Name, members[0].Path, state, members, Spread.Of(totals.ConvertAll(t => t.Cpu)), Spread.Of(memory),
                totals.LastOrDefault().Read, totals.LastOrDefault().Write, totals.Count);
        })];
    }

    private static string GroupKey(ProcessRaw process) => process is { Path: { } path, State: not ProcessState.Service }
        ? path.ToLowerInvariant() : $"{process.Key.Pid}@{process.Key.StartTicks}";
}

/// <summary>Đánh giá toàn máy. RAM trống thấp một mình không đủ để kết luận thiếu RAM (APP-05).</summary>
public sealed record Pressure(bool Cpu, bool Memory, TimeSpan Observed, string Verdict, string Numbers)
{
    public string Text => $"{Verdict} {Numbers}".TrimEnd();
    public double CpuMedian { get; private init; }
    public double MemoryUsed { get; private init; }

    public static readonly TimeSpan MinimumWindow = TimeSpan.FromSeconds(30);

    public static Pressure Of(IReadOnlyList<SystemSample> samples)
    {
        // Chỉ cộng thời gian có đo: rời trang rồi quay lại để một khoảng trống, đồng hồ máy bị chỉnh lùi để một khoảng âm.
        var observed = samples.Zip(samples.Skip(1), (a, b) => b.Time - a.Time).Where(gap => gap > TimeSpan.Zero && gap <= ProcessTracker.MaxGap).Aggregate(TimeSpan.Zero, (sum, gap) => sum + gap);
        if (observed < MinimumWindow || samples.Count < 10)
            return new Pressure(false, false, observed, "Đang đo, cần khoảng 30 giây để kết luận.", "");

        var cpu = Statistics.Median(samples.Select(s => s.Cpu))!.Value;
        var available = Statistics.Median(samples.Select(s => 100.0 * s.AvailableMemory / s.TotalMemory))!.Value;
        var commit = Statistics.Median(samples.Select(s => 100.0 * s.CommitUsed / s.CommitLimit))!.Value;
        var cpuHigh = cpu >= 80;
        var memoryHigh = available < 10 && commit >= 80;
        var text = (cpuHigh, memoryHigh) switch
        {
            (true, true) => "CPU và RAM đều quá tải kéo dài.",
            (true, false) => "CPU quá tải kéo dài.",
            (false, true) => "Máy đang thiếu RAM.",
            _ when available < 10 => "RAM trống ít nhưng chưa đủ căn cứ để nói thiếu RAM.",
            _ => "Chưa thấy quá tải.",
        };
        return new Pressure(cpuHigh, memoryHigh, observed,
            text, $"Trung vị trong {observed.TotalSeconds:0} giây: CPU {cpu:0}%, RAM khả dụng {available:0}%, bộ nhớ cam kết {commit:0}% giới hạn.") { CpuMedian = cpu, MemoryUsed = 100 - available };
    }
}

/// <param name="Size">Theo khai báo của bộ cài; null khi không khai báo.</param>
public sealed record InstalledApp(string Name, string? Publisher, string? Version, long? Size)
{
    public string SizeText => Size is { } s ? Display.Bytes(s) : "không khai báo";
    public override string ToString() => $"{Name}, {Publisher}, {SizeText}"; // Trình đọc màn hình đọc chuỗi này cho cả dòng.
}
