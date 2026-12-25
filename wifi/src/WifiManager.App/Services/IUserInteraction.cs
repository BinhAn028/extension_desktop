using WifiManager.Core;

namespace WifiManager.App.Services;

public sealed record ConnectRequest(string? Password, bool AutoConnect);

/// <summary>Những gì view model cần hỏi hoặc báo cho người dùng.</summary>
public interface IUserInteraction
{
    /// <summary>Hỏi mật khẩu (nếu mạng cần). Trả về null khi người dùng hủy.</summary>
    Task<ConnectRequest?> AskConnectAsync(AccessPoint accessPoint, string? error);

    Task<bool> ConfirmAsync(string title, string message, string action);

    void Notify(string title, string message, bool isError = false);

    /// <summary>Mở một trang trong Cài đặt Windows.</summary>
    void OpenSettings(string uri);
}

/// <summary>Cho xem mật khẩu của đúng một mạng đã lưu, sau khi Windows xác thực người dùng.</summary>
public interface IPasswordRevealer
{
    /// <returns>False nếu người dùng từ chối xác thực.</returns>
    Task<bool> RevealAsync(Guid interfaceId, string profileName);
}

public interface ILatencyProbe
{
    /// <summary>Đo tới router của card mạng này. Sent là false khi không có router để đo.</summary>
    Task<(bool Sent, double? Milliseconds)> MeasureAsync(Guid interfaceId);
}
