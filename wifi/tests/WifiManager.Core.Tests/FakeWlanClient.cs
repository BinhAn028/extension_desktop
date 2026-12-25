using WifiManager.Core;

namespace WifiManager.Core.Tests;

/// <summary>Bản thay thế trong bộ nhớ, trả đúng các mã lỗi mà Windows trả.</summary>
internal sealed class FakeWlanClient : IWlanClient
{
    public static readonly Guid InterfaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    public event Action<WlanNotification>? Notified;

    public List<WlanInterface> Interfaces { get; } = [new(InterfaceId, "Fake Wi-Fi 6 Adapter", true)];

    public List<AccessPoint> AccessPoints { get; } = [];

    public WifiConnection? Connection { get; set; }

    /// <summary>Theo thứ tự ưu tiên.</summary>
    public List<(string Name, ProfileDocument Document)> Profiles { get; } = [];

    /// <summary>Lỗi sẽ ném ra khi kết nối; null là kết nối thành công.</summary>
    public Exception? ConnectError { get; set; }

    /// <summary>Lỗi sẽ ném ra khi đọc danh sách mạng.</summary>
    public WlanException? ReadError { get; set; }

    /// <summary>Lỗi sẽ ném ra khi xóa profile.</summary>
    public WlanException? DeleteError { get; set; }

    /// <summary>Chạy sau khi đã đọc danh sách và trước khi trả về, để giả lập card trả lời chậm.</summary>
    public Action<Guid>? OnGetSavedProfiles { get; set; }

    public int ScanCount { get; private set; }

    public List<string> ConnectAttempts { get; } = [];

    public void Raise(WlanNotification notification) => Notified?.Invoke(notification);

    public IReadOnlyList<WlanInterface> GetInterfaces() => [.. Interfaces];

    public Task ScanAsync(Guid interfaceId, CancellationToken cancellationToken = default)
    {
        ScanCount++;
        return ReadError is null ? Task.CompletedTask : Task.FromException(ReadError);
    }

    public IReadOnlyList<AccessPoint> GetAccessPoints(Guid interfaceId) => ReadError is null ? [.. AccessPoints] : throw ReadError;

    public WifiConnection? GetConnection(Guid interfaceId) => ReadError is null ? Connection : throw ReadError;

    public IReadOnlyList<SavedProfile> GetSavedProfiles(Guid interfaceId)
    {
        IReadOnlyList<SavedProfile> profiles = [.. Profiles.Select(p => WlanProfileXml.Parse(p.Name, p.Document))];
        OnGetSavedProfiles?.Invoke(interfaceId);
        return profiles;
    }

    public ProfileDocument? FindProfile(Guid interfaceId, string name) => Profiles.Find(p => p.Name == name).Document;

    public void SetProfile(Guid interfaceId, ProfileDocument profile, bool overwrite)
    {
        var name = System.Xml.Linq.XDocument.Parse(profile.Xml).Root!.Elements().First().Value;
        var index = Profiles.FindIndex(p => p.Name == name);
        if (index < 0)
        {
            Profiles.Insert(0, (name, profile));
        }
        else if (overwrite && Profiles[index].Document.Scope == profile.Scope)
        {
            Profiles[index] = (name, profile);
        }
        else
        {
            throw new WlanException(WlanException.AlreadyExists, "exists");
        }
    }

    public void DeleteProfile(Guid interfaceId, string name)
    {
        if (DeleteError is not null)
        {
            throw DeleteError;
        }

        if (Profiles.RemoveAll(p => p.Name == name) == 0)
        {
            throw new WlanException(WlanException.NotFound, "not found");
        }
    }

    public void MoveProfile(Guid interfaceId, string name, int position)
    {
        var profile = Profiles.Single(p => p.Name == name);
        Profiles.Remove(profile);
        Profiles.Insert(position, profile);
    }

    public Task ConnectAsync(Guid interfaceId, string profileName, CancellationToken cancellationToken = default)
    {
        ConnectAttempts.Add(profileName);
        return ConnectError is null ? Task.CompletedTask : Task.FromException(ConnectError);
    }

    public void Disconnect(Guid interfaceId) => Connection = null;

    public void Dispose()
    {
    }
}
