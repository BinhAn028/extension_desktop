using System.Text;

namespace WifiManager.Core;

/// <summary>Tên mạng đúng như phát trên sóng: tối đa 32 byte bất kỳ, không nhất thiết là UTF-8.</summary>
public sealed record Ssid(string Hex)
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    public static Ssid FromBytes(ReadOnlySpan<byte> bytes) => new(Convert.ToHexString(bytes));

    public static Ssid FromText(string text) => FromBytes(Encoding.UTF8.GetBytes(text));

    /// <summary>Mạng ẩn phát SSID rỗng hoặc toàn byte 0.</summary>
    public bool IsHidden => Hex.All(c => c == '0');

    public override string ToString()
    {
        if (IsHidden)
        {
            return "(Mạng ẩn)";
        }

        var bytes = Convert.FromHexString(Hex);
        string text;
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            text = Encoding.Latin1.GetString(bytes);
        }

        // U+FFFE và U+FFFF không phải ký tự điều khiển nhưng XML cũng cấm, nên không tạo được profile.
        // Ký tự đổi chiều chữ làm tên hiện khác với tên thật, đủ để giả một mạng quen.
        return string.Concat(text.Select(c => char.IsControl(c) || c > '\uFFFD' || c is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') ? '\uFFFD' : c));
    }
}
