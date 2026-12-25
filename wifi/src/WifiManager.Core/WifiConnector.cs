namespace WifiManager.Core;

/// <summary>Kết nối tới mạng mới bằng mật khẩu người dùng nhập, và hoàn tác nếu không vào được.</summary>
public sealed class WifiConnector(IWlanClient client)
{
    public async Task ConnectAsync(
        Guid interfaceId, AccessPoint accessPoint, string? password, bool autoConnect, CancellationToken cancellationToken = default)
    {
        var security = accessPoint.ConnectAs
            ?? throw new ArgumentException("Loại bảo mật này phải kết nối qua Cài đặt Windows.", nameof(accessPoint));
        if (security.NeedsPassword && WifiPassword.Validate(password ?? "", security) is { } problem)
        {
            throw new ArgumentException(problem, nameof(password));
        }

        var name = accessPoint.ProfileName ?? accessPoint.Ssid.ToString();
        var previous = client.FindProfile(interfaceId, name);
        var xml = WlanProfileXml.Create(accessPoint.Ssid, security, security.NeedsPassword ? password : null, autoConnect, name);
        client.SetProfile(interfaceId, new ProfileDocument(xml, previous?.Scope ?? ProfileScope.AllUsers), overwrite: previous is not null);
        try
        {
            await client.ConnectAsync(interfaceId, name, cancellationToken);
        }
        catch
        {
            // Không để lại profile có mật khẩu sai, và trả lại profile cũ nếu có.
            try
            {
                if (previous is null)
                {
                    client.DeleteProfile(interfaceId, name);
                }
                else
                {
                    client.SetProfile(interfaceId, previous, overwrite: true);
                }
            }
            catch (WlanException)
            {
                // Lý do không kết nối được quan trọng hơn lỗi lúc dọn dẹp.
            }

            throw;
        }
    }
}
