using System.Buffers.Binary;

namespace DeviceManager.Core.Hardware;

/// <summary>Tình trạng do chính ổ công bố. Null nghĩa là ổ hoặc Windows không cho đọc, không phải là tốt.</summary>
public sealed record DiskHealth(string Model, string Kind, int? Celsius = null, int? UsedPercent = null, int? SparePercent = null, int SpareLimit = 0,
    double? Hours = null, double? WrittenBytes = null, double? DataErrors = null, byte Warning = 0)
{
    private const byte TooHot = 2;

    public bool IsKnown => UsedPercent is not null;
    public bool IsTooHot => (Warning & TooHot) != 0;

    /// <summary>Dấu hiệu có thể mất dữ liệu. Nóng quá mức được báo riêng vì để nguội là hết.</summary>
    public string? Problem => (Warning & ~TooHot) != 0 ? "Ổ tự báo có sự cố."
        : SparePercent < SpareLimit ? $"Vùng dự phòng còn {SparePercent}%, thấp hơn mức {SpareLimit}% hãng đặt."
        : UsedPercent >= 100 ? "Ổ đã dùng hết tuổi thọ ghi mà hãng công bố." : null;

    public string Summary => !IsKnown ? $"{Kind}, chưa đọc được tình trạng" : string.Join(", ", new[]
    {
        Problem?.TrimEnd('.') ?? (IsTooHot ? "Đang quá nóng" : "Ổ không báo sự cố"), $"đã mòn {UsedPercent}%",
        Celsius is { } c ? $"{c} °C" : null,
    }.OfType<string>());

    public string? Detail => !IsKnown ? "Ổ SATA và USB cần quyền quản trị mới đọc được SMART."
        : $"Đã chạy {Hours:#,0} giờ, đã ghi {Display.Bytes(WrittenBytes)}, {DataErrors:#,0} lỗi dữ liệu. Tình trạng tốt không thay được việc sao lưu.";

    /// <summary>Trang nhật ký SMART / Health Information của chuẩn NVMe, 512 byte.</summary>
    public static DiskHealth FromNvmeLog(string model, ReadOnlySpan<byte> log)
    {
        var kelvin = BinaryPrimitives.ReadUInt16LittleEndian(log[1..]);
        return new DiskHealth(model, "SSD NVMe", kelvin == 0 ? null : kelvin - 273, log[5], log[3], log[4],
            Count(log[128..]), Count(log[48..]) * 512_000, Count(log[160..]), log[0]); // Lượng ghi tính theo khối 512.000 byte.

        static double Count(ReadOnlySpan<byte> number) => (double)BinaryPrimitives.ReadUInt128LittleEndian(number);
    }
}
