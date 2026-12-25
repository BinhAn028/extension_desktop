namespace DeviceManager.Core.Apps;

/// <summary>Một ứng dụng dùng nhiều CPU hoặc RAM kéo dài. Chỉ nói mức dùng, không kết luận nó làm máy chậm (APP-01, APP-05).</summary>
/// <param name="CpuPercent">Trung vị, tính trên toàn máy; null khi không cao.</param>
/// <param name="MemoryPercent">Trung vị so với RAM của máy; null khi không cao.</param>
public sealed record AppWarning(double? CpuPercent, double? MemoryPercent, string Text)
{
    /// <summary>Ít mẫu hơn thì một lần vọt lên cũng thành cảnh báo.</summary>
    public const int MinimumSamples = 10;
    public const double HighCpu = 15;
    public const double HighMemory = 20;
    /// <summary>Khi máy đang thiếu RAM thì phần nhỏ hơn cũng đáng xem.</summary>
    public const double HighMemoryUnderPressure = 5;

    public string Label => (CpuPercent, MemoryPercent) switch { (not null, not null) => "CPU, RAM cao", (not null, _) => "CPU cao", _ => "RAM cao" };
    /// <summary>Để xếp cảnh báo nặng lên trước.</summary>
    public double Weight => Math.Max(CpuPercent ?? 0, MemoryPercent ?? 0);

    public static AppWarning? Of(AppGroup group, Pressure pressure, long totalMemory)
    {
        if (group.Samples < MinimumSamples || totalMemory <= 0) return null;
        var share = 100 * group.Memory.Median / totalMemory;
        double? cpu = group.Cpu.Median >= HighCpu ? group.Cpu.Median : null;
        double? memory = share >= (pressure.Memory ? HighMemoryUnderPressure : HighMemory) ? share : null;
        if (cpu is null && memory is null) return null;
        return new AppWarning(cpu, memory, string.Join(", ", new[]
        {
            cpu is null ? null : $"dùng {cpu:0}% CPU",
            memory is null ? null : $"giữ {Display.Bytes(group.Memory.Median)} RAM ({memory:0}% của máy)",
        }.OfType<string>()));
    }
}
