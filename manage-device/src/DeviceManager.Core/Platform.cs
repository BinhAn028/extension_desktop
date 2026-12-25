using DeviceManager.Core.Apps;
using DeviceManager.Core.Hardware;
using DeviceManager.Core.Network;
using DeviceManager.Core.Optimize;
using DeviceManager.Core.Storage;

namespace DeviceManager.Core;

public sealed record DriveSpace(string Name, string Label, long Total, long Free, bool IsSystem)
{
    public long Used => Total - Free;
    public double FreePercent => 100.0 * Free / Total;
}

public sealed record TrashInfo(long Bytes, long Items)
{
    /// <summary>Rỗng khi hệ thống chỉ cho biết tổng.</summary>
    public IReadOnlyDictionary<string, long> ByDrive { get; init; } = new Dictionary<string, long>();
}

/// <summary>Ranh giới với hệ điều hành của máy đang chạy ứng dụng. Giá trị null nghĩa là nền tảng không cung cấp.</summary>
public interface ILocalPlatform : IFileActions
{
    string Name { get; }
    IDirectoryLister Files { get; }
    IReadOnlyList<DriveSpace> Drives();
    IReadOnlyList<Reading> Hardware();
    IReadOnlyList<DiskHealth> Disks();
    TrashInfo? Trash();
    IReadOnlyList<StartupItem>? StartupItems();
    SystemRaw? Sample();
    IReadOnlyList<InstalledApp>? InstalledApps();
    IReadOnlyList<Reading> WifiDetails(LinkInfo link);
    /// <summary>Nơi hay đầy, chỉ là đường dẫn. Đo bằng <see cref="PlaceUsage.Measure"/>.</summary>
    IReadOnlyList<Place> Places() => [];
    SystemState? State() => null;
    /// <summary>Mở trang cài đặt hoặc vị trí tệp của hệ thống. Không thay đổi gì.</summary>
    void OpenSettings(string uri);
    void ShowInFolder(string path);
    void OpenTrash();
}

/// <summary>Dùng khi chưa có lớp đọc dữ liệu cho hệ điều hành này: chỉ quét được tệp.</summary>
public sealed class BasicPlatform : ILocalPlatform
{
    private const string NotYet = "Bản này chưa đọc số liệu trên hệ điều hành đang dùng";

    public string Name => Environment.OSVersion.Platform.ToString();
    public IDirectoryLister Files { get; } = new ManagedLister();
    public IReadOnlyList<DriveSpace> Drives() => ReadDrives("/");
    public IReadOnlyList<Reading> Hardware() => [new("Phần cứng", NotYet, MeasureStatus.Unsupported, "Device Manager")];
    public IReadOnlyList<DiskHealth> Disks() => [];
    public TrashInfo? Trash() => null;
    public IReadOnlyList<StartupItem>? StartupItems() => null;
    public SystemRaw? Sample() => null;
    public IReadOnlyList<InstalledApp>? InstalledApps() => null;
    public IReadOnlyList<Reading> WifiDetails(LinkInfo link) => [];
    public void OpenSettings(string uri) => throw new IOException(NotYet);
    public void ShowInFolder(string path) => throw new IOException(NotYet);
    public void OpenTrash() => throw new IOException(NotYet);
    public FileIdentity? Identify(string path) => null;
    public string? ProtectedReason(string path) => NotYet;
    public Task<ActionOutcome> TrashAsync(string path) => Task.FromResult(new ActionOutcome(ActionStatus.Skipped, NotYet));
    public IReadOnlyDictionary<ProcessKey, long> AliveMemory(IReadOnlyCollection<ProcessKey> keys) => new Dictionary<ProcessKey, long>();
    public Task<ActionOutcome> CloseAsync(IReadOnlyCollection<ProcessKey> keys, CancellationToken stop) => Task.FromResult(new ActionOutcome(ActionStatus.Skipped, NotYet));

    public static IReadOnlyList<DriveSpace> ReadDrives(string systemRoot)
    {
        var drives = new List<DriveSpace>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType is DriveType.Fixed or DriveType.Removable && drive is { IsReady: true, TotalSize: > 0 })
                    drives.Add(new DriveSpace(drive.Name, drive.VolumeLabel, drive.TotalSize, drive.AvailableFreeSpace, drive.Name.Equals(systemRoot, StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Ổ vừa được rút hoặc đang khóa.
        }
        return drives;
    }
}
