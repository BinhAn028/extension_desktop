namespace WifiManager.Core;

public enum WlanEvent
{
    Other,
    ScanFinished,
    ConnectionCompleted,
    ConnectionAttemptFailed,
    Disconnected,
    InterfacesChanged,
    ProfilesChanged,
}

public sealed record WlanNotification(WlanEvent Event, Guid InterfaceId, string? ProfileName = null, uint ReasonCode = 0);

/// <summary>Ranh giới giữa ứng dụng và Native WLAN API. Lỗi của Windows được ném ra dưới dạng <see cref="WlanException"/>.</summary>
public interface IWlanClient : IDisposable
{
    /// <summary>Phát trên thread pool.</summary>
    event Action<WlanNotification>? Notified;

    IReadOnlyList<WlanInterface> GetInterfaces();

    /// <summary>Yêu cầu quét và chờ card mạng báo xong (tối đa vài giây).</summary>
    Task ScanAsync(Guid interfaceId, CancellationToken cancellationToken = default);

    IReadOnlyList<AccessPoint> GetAccessPoints(Guid interfaceId);

    WifiConnection? GetConnection(Guid interfaceId);

    /// <summary>Theo đúng thứ tự ưu tiên của Windows.</summary>
    IReadOnlyList<SavedProfile> GetSavedProfiles(Guid interfaceId);

    ProfileDocument? FindProfile(Guid interfaceId, string name);

    void SetProfile(Guid interfaceId, ProfileDocument profile, bool overwrite);

    void DeleteProfile(Guid interfaceId, string name);

    void MoveProfile(Guid interfaceId, string name, int position);

    /// <summary>Kết nối bằng profile đã lưu và chờ kết quả; ném <see cref="WlanConnectException"/> nếu thất bại.</summary>
    Task ConnectAsync(Guid interfaceId, string profileName, CancellationToken cancellationToken = default);

    void Disconnect(Guid interfaceId);
}
