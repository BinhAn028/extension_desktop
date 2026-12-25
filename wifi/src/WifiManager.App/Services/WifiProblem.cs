using WifiManager.Core;

namespace WifiManager.App.Services;

/// <summary>Lý do không đọc được Wi-Fi, kèm nơi người dùng có thể khắc phục.</summary>
public sealed record WifiProblem(string Title, string Message, string? SettingsUri = null)
{
    public static readonly WifiProblem NoAdapter = new(
        "Không tìm thấy card Wi-Fi",
        "Máy này chưa có card Wi-Fi hoặc card đang bị tắt trong Device Manager. Cắm card USB vào là ứng dụng tự nhận.");

    public static WifiProblem From(WlanException error) => error.Code switch
    {
        WlanException.AccessDenied => new(
            "Windows đang chặn đọc danh sách Wi-Fi",
            "Từ Windows 11 24H2, ứng dụng cần quyền Vị trí để xem các mạng xung quanh. Hãy bật dịch vụ vị trí và cho phép ứng dụng máy tính.",
            "ms-settings:privacy-location"),
        WlanException.RadioOff => new("Wi-Fi đang tắt", "Hãy bật Wi-Fi và tắt chế độ máy bay để quét mạng.", "ms-settings:network-wifi"),
        WlanException.ServiceNotActive => new(
            "Dịch vụ Wi-Fi của Windows chưa chạy", "Hãy khởi động dịch vụ \"WLAN AutoConfig\" trong services.msc rồi quét lại."),
        _ => new("Không đọc được thông tin Wi-Fi", error.Message),
    };
}
