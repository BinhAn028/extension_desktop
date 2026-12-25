using System.Runtime.InteropServices;

namespace DeviceManager.Core.Storage;

public enum EntryKind { File, Folder, Link, CloudOnly }

/// <param name="Allocated">Dung lượng cấp phát; null nếu hệ thống không cung cấp.</param>
/// <param name="FileId">Định danh tệp trên ổ; 0 nếu hệ thống không cung cấp.</param>
public readonly record struct RawEntry(string Name, EntryKind Kind, long Size = 0, long? Allocated = null, DateTime ModifiedUtc = default, ulong FileId = 0);

public interface IDirectoryLister
{
    /// <summary>Liệt kê một cấp, không mở nội dung tệp. Ném UnauthorizedAccessException, DirectoryNotFoundException hoặc IOException khi không đọc được.</summary>
    IEnumerable<RawEntry> List(string folder);

    /// <summary>Đường dẫn thật khi thư mục được mở qua lối tắt, ví dụ C:\Users\All Users thật ra là C:\ProgramData.</summary>
    string Resolve(string folder) => folder;

    Stream Open(string path) => new FileStream(path, new FileStreamOptions { Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.SequentialScan, BufferSize = 0 });
}

public sealed class ManagedLister : IDirectoryLister
{
    private static readonly EnumerationOptions Options = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    public IEnumerable<RawEntry> List(string folder)
    {
        foreach (var info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", Options))
        {
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) yield return new RawEntry(info.Name, EntryKind.Link);
            else if (info is FileInfo file) yield return new RawEntry(file.Name, EntryKind.File, file.Length, null, file.LastWriteTimeUtc);
            else yield return new RawEntry(info.Name, EntryKind.Folder);
        }
    }
}

public enum SkipReason { Denied, Vanished, Unreadable, CloudOnly, Link }

public sealed record SkippedItem(string Path, SkipReason Reason)
{
    public string ReasonText => Reason.ToLabel();
    public override string ToString() => $"{Path}, {ReasonText}";
}

public static class SkipReasons
{
    public static string ToLabel(this SkipReason reason) => reason switch
    {
        SkipReason.Denied => "Bị từ chối quyền đọc",
        SkipReason.Vanished => "Đã biến mất khi đang quét",
        SkipReason.Unreadable => "Không đọc được",
        SkipReason.CloudOnly => "Chỉ có trên đám mây, chưa tải về máy",
        _ => "Liên kết, không đi theo",
    };
}

public readonly record struct FileEntry(string Name, string Extension, Category Category, int Folder, long Size, long? Allocated, DateTime ModifiedUtc, ulong FileId);

/// <param name="Parent">Chỉ số thư mục cha, luôn nhỏ hơn chỉ số của chính nó; -1 với thư mục gốc.</param>
public sealed record FolderNode(string Name, int Parent)
{
    public bool Incomplete { get; internal set; }
}

public sealed record ScanProgress(int Files, long Bytes, string Folder, int Skipped);

public enum ScanCompleteness { Complete, Cancelled, LimitReached }

public sealed class ScanResult
{
    internal readonly List<FileEntry> FileList = [];
    internal readonly List<FolderNode> FolderList = [];
    internal readonly List<SkippedItem> SkippedList = [];
    internal readonly Dictionary<SkipReason, int> SkippedCounts = [];

    public required IReadOnlyList<string> Roots { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public ScanCompleteness Completeness { get; internal set; }
    public IReadOnlyList<FileEntry> Files => FileList;
    public IReadOnlyList<FolderNode> Folders => FolderList;

    /// <summary>Chỉ giữ tối đa <see cref="Scanner.MaxSkippedDetails"/> dòng; số đếm đầy đủ nằm ở <see cref="SkippedByReason"/>.</summary>
    public IReadOnlyList<SkippedItem> Skipped => SkippedList;
    public IReadOnlyDictionary<SkipReason, int> SkippedByReason => SkippedCounts;
    public int SkippedCount => SkippedCounts.Values.Sum();

    /// <summary>Tổng logic, mỗi tệp có nhiều hard link chỉ tính một lần.</summary>
    public long TotalSize { get; internal set; }

    /// <summary>Null khi có tệp thiếu dung lượng cấp phát.</summary>
    public long? TotalAllocated { get; internal set; } = 0;
    public int HardLinkDuplicates { get; internal set; }
    public bool MayCountHardLinksTwice { get; internal set; }

    public string FolderPath(int index)
    {
        var folder = FolderList[index];
        return folder.Parent < 0 ? folder.Name : Path.Join(FolderPath(folder.Parent), folder.Name);
    }

    public string FilePath(int index) => Path.Join(FolderPath(FileList[index].Folder), FileList[index].Name);

    internal void Skip(string path, SkipReason reason)
    {
        SkippedCounts[reason] = SkippedCounts.GetValueOrDefault(reason) + 1;
        if (SkippedList.Count < Scanner.MaxSkippedDetails) SkippedList.Add(new SkippedItem(path, reason));
    }
}

public static class Scanner
{
    public const int MaxSkippedDetails = 1000;

    /// <summary>Ngân sách RAM tính theo số mục. Đo trên ổ thật: khoảng 150 MiB cho mỗi triệu mục.</summary>
    public const int DefaultMaxItems = 3_000_000;

    private static readonly StringComparison PathComparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>Bỏ gốc trùng và gốc nằm trong gốc khác.</summary>
    public static IReadOnlyList<string> NormalizeRoots(IEnumerable<string> roots)
    {
        var kept = new List<string>();
        foreach (var root in roots.Select(r => Path.TrimEndingDirectorySeparator(Path.GetFullPath(r))).OrderBy(r => r.Length))
            if (!kept.Any(k => IsSameOrInside(root, k))) kept.Add(root);
        return kept;
    }

    public static bool IsSameOrInside(string path, string folder) =>
        path.Equals(folder, PathComparison) ||
        path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, PathComparison);

    /// <summary>Hủy hoặc chạm ngưỡng thì trả phần đã quét, có nhãn, thay vì ném lỗi.</summary>
    public static ScanResult Scan(IEnumerable<string> roots, IDirectoryLister lister, IProgress<ScanProgress>? progress = null,
        CancellationToken cancel = default, int maxItems = DefaultMaxItems)
    {
        var result = new ScanResult { Roots = NormalizeRoots(roots.Select(lister.Resolve)), StartedAt = DateTimeOffset.Now };
        var pending = new Stack<int>();
        var seen = new Dictionary<string, HashSet<ulong>>(StringComparer.OrdinalIgnoreCase);
        var extensions = new Dictionary<string, string>();
        var lastReport = Environment.TickCount64;

        foreach (var root in result.Roots.Reverse())
        {
            pending.Push(result.FolderList.Count);
            result.FolderList.Add(new FolderNode(root, -1));
        }

        while (pending.TryPop(out var index))
        {
            var path = result.FolderPath(index);
            var volume = Path.GetPathRoot(path) ?? "";
            if (!seen.TryGetValue(volume, out var ids)) seen[volume] = ids = [];
            try
            {
                foreach (var entry in lister.List(path))
                {
                    if (cancel.IsCancellationRequested) return Finish(result, ScanCompleteness.Cancelled, index, pending);
                    if (result.FileList.Count + result.FolderList.Count >= maxItems) return Finish(result, ScanCompleteness.LimitReached, index, pending);
                    switch (entry.Kind)
                    {
                        case EntryKind.Folder:
                            pending.Push(result.FolderList.Count);
                            result.FolderList.Add(new FolderNode(entry.Name, index));
                            break;
                        case EntryKind.Link:
                            result.Skip(Path.Join(path, entry.Name), SkipReason.Link);
                            break;
                        case EntryKind.CloudOnly:
                            result.Skip(Path.Join(path, entry.Name), SkipReason.CloudOnly);
                            break;
                        default:
                            if (entry.FileId == 0) result.MayCountHardLinksTwice = true;
                            else if (!ids.Add(entry.FileId))
                            {
                                result.HardLinkDuplicates++;
                                break;
                            }
                            var extension = Categories.Extension(entry.Name);
                            ref var shared = ref CollectionsMarshal.GetValueRefOrAddDefault(extensions, extension, out _);
                            shared ??= extension;
                            result.FileList.Add(new FileEntry(entry.Name, shared, Categories.Classify(entry.Name, shared), index,
                                entry.Size, entry.Allocated, entry.ModifiedUtc, entry.FileId));
                            result.TotalSize += entry.Size;
                            result.TotalAllocated += entry.Allocated;
                            break;
                    }
                }
            }
            catch (UnauthorizedAccessException) { MarkMissing(result, index, path, SkipReason.Denied); }
            catch (DirectoryNotFoundException) { MarkMissing(result, index, path, SkipReason.Vanished); }
            catch (IOException) { MarkMissing(result, index, path, SkipReason.Unreadable); }

            if (progress is not null && Environment.TickCount64 - lastReport >= 200)
            {
                lastReport = Environment.TickCount64;
                progress.Report(new ScanProgress(result.FileList.Count, result.TotalSize, path, result.SkippedCount));
            }
        }
        return Finish(result, ScanCompleteness.Complete, -1, pending);
    }

    private static void MarkMissing(ScanResult result, int index, string path, SkipReason reason)
    {
        result.Skip(path, reason);
        result.FolderList[index].Incomplete = true;
    }

    private static ScanResult Finish(ScanResult result, ScanCompleteness completeness, int current, Stack<int> pending)
    {
        result.Completeness = completeness;
        if (current >= 0) result.FolderList[current].Incomplete = true;
        foreach (var index in pending) result.FolderList[index].Incomplete = true;
        for (var i = result.FolderList.Count - 1; i >= 0; i--)
            if (result.FolderList[i] is { Incomplete: true, Parent: >= 0 and var parent }) result.FolderList[parent].Incomplete = true;
        return result;
    }
}
