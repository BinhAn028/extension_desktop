namespace WifiManager.Core;

/// <summary>Lỗi do Native WLAN API trả về.</summary>
public class WlanException(uint code, string message) : Exception(message)
{
    public const uint AccessDenied = 5;
    public const uint AlreadyExists = 183;
    public const uint ServiceNotActive = 1062;
    public const uint NotFound = 1168;
    public const uint RadioOff = 0x80342002;

    public uint Code { get; } = code;
}

/// <summary>Windows đã thử kết nối nhưng không thành công; <see cref="WlanException.Code"/> là WLAN_REASON_CODE.</summary>
public sealed class WlanConnectException(uint reasonCode, string message) : WlanException(reasonCode, message)
{
    /// <summary>
    /// Bước trao đổi khóa thất bại. Chuẩn WPA không báo rõ "sai mật khẩu", nên đây là cách nhận biết gần đúng nhất:
    /// lỗi bảo mật của MSM (0x38005-0x38007) hoặc nhóm MSMSEC khi đang kết nối (0x48000-0x4FFFF).
    /// </summary>
    public bool IsWrongPassword => Code is (>= 0x38005 and <= 0x38007) or (>= 0x48000 and <= 0x4FFFF);
}
