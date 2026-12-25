namespace DeviceManager.Core;

public enum MeasureStatus { Measured, Partial, NeedsPermission, Unsupported, Disconnected, NotRun }

/// <summary>Một số đo kèm nguồn và thời điểm. Khi không đo được, <see cref="Value"/> là lý do, không phải số 0.</summary>
public sealed record Reading(string Label, string Value, MeasureStatus Status, string Source, DateTimeOffset? Time = null, string? Note = null)
{
    public string StatusText => Status.ToLabel();
    public bool IsMeasured => Status == MeasureStatus.Measured;
    public string SourceText => Time is { } t ? $"{Source} · {t:HH:mm:ss}" : Source;

    /// <summary>Nguồn và thời điểm chung của cả khối, để không lặp lại ở từng dòng.</summary>
    public static string? SourcesOf(IReadOnlyCollection<Reading> readings) => readings.Count == 0 ? null
        : (readings.Max(r => r.Time) is { } time ? $"Đọc lúc {time:HH:mm:ss}. " : "") + $"Nguồn: {string.Join(", ", readings.Select(r => r.Source).Distinct())}.";
}

public static class Display
{
    public static string ToLabel(this MeasureStatus status) => status switch
    {
        MeasureStatus.Measured => "Đã đo",
        MeasureStatus.Partial => "Một phần",
        MeasureStatus.NeedsPermission => "Cần cấp quyền",
        MeasureStatus.Unsupported => "Không hỗ trợ",
        MeasureStatus.Disconnected => "Mất kết nối",
        _ => "Chưa chạy",
    };

    public static string Bytes(double bytes)
    {
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        var unit = 0;
        while (Math.Abs(bytes) >= 1024 && unit < units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }
        return $"{bytes:#,0.##} {units[unit]}";
    }

    public static string Bytes(double? bytes) => bytes is { } b ? Bytes(b) : "không đọc được";
    public static string Rate(double? bytesPerSecond) => bytesPerSecond is { } b ? Bytes(b) + "/s" : "không đọc được";
    public static string Percent(double? percent) => percent is { } p ? $"{p:0.#}%" : "không đọc được";
    public static string Ms(double? ms) => ms is { } m ? $"{m:0.#} ms" : "không đọc được";
}

public static class Statistics
{
    public static double? Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        if (sorted.Length == 0) return null;
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    /// <summary>Phân vị theo hạng gần nhất, luôn trả về một mẫu có thật.</summary>
    public static double? Percentile(IEnumerable<double> values, double percentile)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? null : sorted[Math.Clamp((int)Math.Ceiling(percentile / 100 * sorted.Length) - 1, 0, sorted.Length - 1)];
    }
}

/// <summary>Chênh lệch giữa hai lần đo cùng cách đo (BEN-05).</summary>
public sealed record Comparison(string Label, double? Before, double? After, Func<double?, string> Format, bool HigherIsBetter)
{
    public double? PercentChange => Before is { } b && After is { } a && b != 0 ? (a - b) / Math.Abs(b) * 100 : null;

    public string Text
    {
        get
        {
            if (Before is not { } before || After is not { } after) return $"{Label}: thiếu số đo, chưa thể so sánh.";
            var difference = after - before;
            var percent = PercentChange is { } p ? $", {p:+0.#;-0.#;0}%" : ", không tính phần trăm vì mốc bằng 0";
            var direction = difference == 0 ? "không đổi" : difference > 0 == HigherIsBetter ? "theo chiều tốt hơn" : "theo chiều kém hơn";
            return $"{Label}: {Format(before)} → {Format(after)} ({(difference > 0 ? "+" : difference < 0 ? "−" : "")}{Format(Math.Abs(difference))}{percent}, {direction}).";
        }
    }
}
