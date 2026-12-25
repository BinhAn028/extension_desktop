using DeviceManager.Core.Storage;

namespace DeviceManager.Core.Optimize;

public enum PlaceKind { Temp, Downloads, Cache, VirtualDisk }

/// <summary>Nơi thường phình to mà người dùng không để ý. Chỉ đọc tên và kích thước, không mở nội dung.</summary>
/// <param name="Paths">Thư mục; với <see cref="PlaceKind.VirtualDisk"/> là đúng một tệp.</param>
/// <param name="How">Cách dọn của chính ứng dụng sở hữu nơi này.</param>
public sealed record Place(PlaceKind Kind, string Name, IReadOnlyList<string> Paths, string How = "");

/// <param name="Size">Dung lượng cấp phát trên ổ, hoặc kích thước logic khi hệ thống không cung cấp.</param>
/// <param name="StaleSize">Phần không sửa đổi trên <see cref="StaleDays"/> ngày.</param>
/// <param name="Largest">Các mục lớn nhất ở cấp đầu, chỉ có với thư mục tạm và Tải xuống.</param>
/// <param name="SwapInUse">Tệp hoán trang WSL mới nhất, có thể đang được dùng.</param>
/// <param name="OldFiles">Với Tải xuống: tệp lớn và cũ. Với thư mục tạm: tệp WSL bỏ lại, xem <see cref="LeftByWsl"/>.</param>
public sealed record PlaceUsage(Place Place, long Size, int Files = 0, long StaleSize = 0, IReadOnlyList<StorageRow>? Largest = null, IReadOnlyList<FileTarget>? OldFiles = null, bool IsPartial = false, long SwapInUse = 0)
{
    /// <summary>WSL có thể để lại hàng chục tệp, nên giới hạn rộng hơn các thẻ khác.</summary>
    private const int MaxLeft = 500;
    public const int StaleDays = 7, OldDays = 90, MaxItems = 1_000_000;
    public const long LargeFile = 100L << 20;

    public string Path => Place.Paths[0];

    public static PlaceUsage Measure(Place place, IDirectoryLister lister, DateTimeOffset now, CancellationToken cancel)
    {
        if (place.Kind == PlaceKind.VirtualDisk) return new PlaceUsage(place, FileSize(place.Paths[0], lister));

        var scan = Scanner.Scan(place.Paths, lister, cancel: cancel, maxItems: MaxItems);
        cancel.ThrowIfCancellationRequested();
        var stale = now.UtcDateTime.AddDays(-StaleDays);
        var old = now.UtcDateTime.AddDays(-OldDays);
        var partial = scan.Completeness != ScanCompleteness.Complete || scan.SkippedByReason.Any(s => s.Key is SkipReason.Denied or SkipReason.Unreadable);
        var chosen = place.Kind switch
        {
            PlaceKind.Temp => LeftByWsl(scan),
            PlaceKind.Downloads => Enumerable.Range(0, scan.Files.Count).Where(i => scan.Files[i].Size >= LargeFile && scan.Files[i].ModifiedUtc < old),
            _ => [],
        };
        return new PlaceUsage(place, scan.TotalAllocated ?? scan.TotalSize, scan.Files.Count, scan.Files.Where(f => f.ModifiedUtc < stale).Sum(f => f.Allocated ?? f.Size),
            place.Kind == PlaceKind.Cache ? null : [.. StorageQuery.Run(scan, new StorageRequest(StorageView.Tree, new FileFilter()), cancel).Rows.Where(r => !IsWsl(r.Name) && !IsWsl(r.Largest)).Take(5)],
            [.. chosen.OrderByDescending(i => scan.Files[i].Size).Take(place.Kind == PlaceKind.Temp ? MaxLeft : SuggestionRules.MaxTargets).Select(i => SuggestionRules.TargetOf(scan, i))],
            partial, place.Kind == PlaceKind.Temp && Swaps(scan).FirstOrDefault(-1) is >= 0 and var newest ? scan.Files[newest].Allocated ?? scan.Files[newest].Size : 0);
    }

    private const string Swap = "swap.vhdx", Crashes = "wsl-crashes";
    private static bool IsWsl(string? name) => name is not null && (name.Equals(Swap, StringComparison.OrdinalIgnoreCase) || name.Equals(Crashes, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// WSL xóa swap.vhdx khi tắt bình thường, nên phiên bị ngắt đột ngột để lại tệp nhiều GiB. Bản ghi lỗi nằm trong %TEMP%\wsl-crashes.
    /// Tệp hoán trang mới nhất có thể đang được dùng nên không bao giờ đưa vào danh sách.
    /// </summary>
    private static IEnumerable<int> LeftByWsl(ScanResult scan)
    {
        return Swaps(scan).Skip(1).Concat(Enumerable.Range(0, scan.Files.Count).Where(i => scan.Files[i].Extension == ".dmp" && scan.Folders[scan.Files[i].Folder].Name.Equals(Crashes, StringComparison.OrdinalIgnoreCase)));
    }

    private static IEnumerable<int> Swaps(ScanResult scan) =>
        Enumerable.Range(0, scan.Files.Count).Where(i => scan.Files[i].Name.Equals(Swap, StringComparison.OrdinalIgnoreCase)).OrderByDescending(i => scan.Files[i].ModifiedUtc);

    private static long FileSize(string path, IDirectoryLister lister)
    {
        try
        {
            var name = System.IO.Path.GetFileName(path);
            var entry = lister.List(System.IO.Path.GetDirectoryName(path)!).FirstOrDefault(e => e.Kind == EntryKind.File && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return entry.Allocated ?? entry.Size;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }
}

/// <param name="StorageSense">Null khi chưa rõ người dùng bật hay tắt.</param>
public sealed record SystemState(TimeSpan Uptime, bool RestartPending, bool? StorageSense);
