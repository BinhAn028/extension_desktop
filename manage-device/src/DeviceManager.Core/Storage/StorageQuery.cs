namespace DeviceManager.Core.Storage;

public enum StorageView { Tree, Category, Extension, Largest }

public enum SortKey { Size, Name, Modified, Count }

public sealed record FileFilter(string Text = "", Category? Category = null, long? MinSize = null, long? MaxSize = null, DateTime? FromUtc = null, DateTime? BeforeUtc = null);

/// <param name="Group">Nhóm đang mở trong chế độ Loại hoặc Phần mở rộng.</param>
/// <param name="Folder">Thư mục đang mở trong chế độ Cây; null là cấp trên cùng.</param>
public sealed record StorageRequest(StorageView View, FileFilter Filter, SortKey Sort = SortKey.Size, bool Descending = true,
    string? Group = null, int? Folder = null, bool FilesOnly = false);

public enum RowKind { Folder, Group, File }

/// <param name="Index">Chỉ số thư mục hoặc tệp trong kết quả quét.</param>
/// <param name="Share">Phần trăm so với cấp đang xem.</param>
public sealed record StorageRow(RowKind Kind, string Name, string Path, long Size, int Count, double? Share, DateTime? ModifiedUtc,
    string? Largest = null, int Index = -1, bool Incomplete = false);

/// <param name="Rows">Tối đa <see cref="StorageQuery.MaxRows"/> dòng; các tổng luôn tính trên toàn bộ.</param>
public sealed record StorageTable(IReadOnlyList<StorageRow> Rows, int RowCount, int FileCount, long TotalSize);

/// <summary>Mọi cách nhóm, lọc và sắp xếp đều dùng lại kết quả quét trong RAM (STO-02).</summary>
public static class StorageQuery
{
    public const int MaxRows = 5000;

    public static StorageTable Run(ScanResult scan, StorageRequest request, CancellationToken cancel = default)
    {
        var matched = Match(scan, request.Filter, cancel);
        return request switch
        {
            { View: StorageView.Tree } => Tree(scan, request, matched, cancel),
            { View: StorageView.Largest } => Files(scan, request, matched),
            { Group: { } group } => Files(scan, request, matched.FindAll(i => GroupOf(scan.Files[i], request.View) == group)),
            _ => Groups(scan, request, matched),
        };
    }

    private static List<int> Match(ScanResult scan, FileFilter filter, CancellationToken cancel)
    {
        var text = filter.Text.Trim();
        // Đường dẫn của thư mục chỉ dựng một lần cho mỗi thư mục, không dựng cho từng tệp.
        var folderPaths = text.Length > 0 ? Enumerable.Range(0, scan.Folders.Count).Select(scan.FolderPath).ToArray() : [];
        var folderMatches = Array.ConvertAll(folderPaths, p => p.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        var spansFolders = text.Contains(Path.DirectorySeparatorChar);

        var matched = new List<int>();
        for (var i = 0; i < scan.Files.Count; i++)
        {
            if (i % 4096 == 0) cancel.ThrowIfCancellationRequested();
            var file = scan.Files[i];
            if (filter.Category is { } category && file.Category != category) continue;
            if (file.Size < filter.MinSize || file.Size > filter.MaxSize) continue;
            if (file.ModifiedUtc < filter.FromUtc || file.ModifiedUtc >= filter.BeforeUtc) continue;
            if (text.Length > 0 && !folderMatches[file.Folder] && !file.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) &&
                !(spansFolders && Path.Join(folderPaths[file.Folder], file.Name).Contains(text, StringComparison.CurrentCultureIgnoreCase))) continue;
            matched.Add(i);
        }
        return matched;
    }

    private static string GroupOf(FileEntry file, StorageView view) => view == StorageView.Category ? file.Category.ToLabel()
        : file.Extension.Length == 0 ? Category.NoExtension.ToLabel() : file.Extension;

    private static StorageTable Groups(ScanResult scan, StorageRequest request, List<int> matched)
    {
        var total = matched.Sum(i => scan.Files[i].Size);
        var rows = matched.GroupBy(i => GroupOf(scan.Files[i], request.View)).Select(g =>
        {
            var size = g.Sum(i => scan.Files[i].Size);
            return new StorageRow(RowKind.Group, g.Key, g.Key, size, g.Count(), Share(size, total),
                g.Max(i => scan.Files[i].ModifiedUtc), scan.Files[g.MaxBy(i => scan.Files[i].Size)].Name);
        });
        return Table(rows, request, matched.Count, total);
    }

    private static StorageTable Files(ScanResult scan, StorageRequest request, List<int> matched)
    {
        var total = matched.Sum(i => scan.Files[i].Size);
        return new StorageTable(TopFiles(scan, request, matched, total), matched.Count, matched.Count, total);
    }

    /// <summary>Sắp theo khóa trước, chỉ dựng đường dẫn cho phần sẽ hiện và các dòng bằng khóa ở ranh giới.</summary>
    private static List<StorageRow> TopFiles(ScanResult scan, StorageRequest request, List<int> files, long total)
    {
        var items = files.ToArray();
        if (request.Sort is SortKey.Name or SortKey.Count) Cut(Array.ConvertAll(items, i => scan.Files[i].Name), StringComparer.CurrentCultureIgnoreCase);
        else Cut(Array.ConvertAll(items, i => request.Sort == SortKey.Size ? scan.Files[i].Size : scan.Files[i].ModifiedUtc.Ticks), Comparer<long>.Default);

        return Sort(items.Select(i => FileRow(scan, i, total)), request).Take(MaxRows).ToList();

        void Cut<T>(T[] keys, IComparer<T> comparer)
        {
            if (items.Length <= MaxRows) return;
            Array.Sort(keys, items, comparer);
            if (request.Descending)
            {
                Array.Reverse(keys);
                Array.Reverse(items);
            }
            var end = MaxRows;
            while (end < items.Length && comparer.Compare(keys[end], keys[MaxRows - 1]) == 0) end++;
            items = items[..end];
        }
    }

    private static StorageTable Tree(ScanResult scan, StorageRequest request, List<int> matched, CancellationToken cancel)
    {
        var sizes = new long[scan.Folders.Count];
        var counts = new int[scan.Folders.Count];
        var latest = new DateTime[scan.Folders.Count];
        var largest = new int[scan.Folders.Count];
        Array.Fill(largest, -1);
        foreach (var i in matched)
        {
            var file = scan.Files[i];
            Add(file.Folder, file.Size, 1, file.ModifiedUtc, i);
        }
        // Thư mục cha luôn có chỉ số nhỏ hơn con, nên đi ngược là cộng đủ mọi cấp.
        for (var i = scan.Folders.Count - 1; i >= 0; i--)
            if (scan.Folders[i].Parent is >= 0 and var parent) Add(parent, sizes[i], counts[i], latest[i], largest[i]);
        cancel.ThrowIfCancellationRequested();

        var current = request.Folder ?? (scan.Roots.Count == 1 ? 0 : -1);
        var total = current >= 0 ? sizes[current] : Enumerable.Range(0, scan.Roots.Count).Sum(i => sizes[i]);
        var fileCount = current >= 0 ? counts[current] : Enumerable.Range(0, scan.Roots.Count).Sum(i => counts[i]);
        var unfiltered = request.Filter == new FileFilter();

        var folders = request.FilesOnly ? [] : Enumerable.Range(0, scan.Folders.Count)
            .Where(i => scan.Folders[i].Parent == current && (counts[i] > 0 || unfiltered))
            .Select(i => new StorageRow(RowKind.Folder, scan.Folders[i].Name, scan.FolderPath(i), sizes[i], counts[i], Share(sizes[i], total),
                counts[i] > 0 ? latest[i] : null, largest[i] >= 0 ? scan.Files[largest[i]].Name : null, i, scan.Folders[i].Incomplete))
            .ToList();
        var direct = matched.FindAll(i => scan.Files[i].Folder == current);
        var rows = Sort(folders.Concat(TopFiles(scan, request, direct, total)), request).Take(MaxRows).ToList();
        return new StorageTable(rows, folders.Count + direct.Count, fileCount, total);

        void Add(int folder, long size, int count, DateTime modified, int largestFile)
        {
            sizes[folder] += size;
            counts[folder] += count;
            if (modified > latest[folder]) latest[folder] = modified;
            if (largestFile >= 0 && (largest[folder] < 0 || scan.Files[largestFile].Size > scan.Files[largest[folder]].Size)) largest[folder] = largestFile;
        }
    }

    private static StorageRow FileRow(ScanResult scan, int index, long total)
    {
        var file = scan.Files[index];
        return new StorageRow(RowKind.File, file.Name, scan.FilePath(index), file.Size, 1, Share(file.Size, total), file.ModifiedUtc, null, index);
    }

    private static double? Share(long size, long total) => total == 0 ? null : 100.0 * size / total;

    private static StorageTable Table(IEnumerable<StorageRow> rows, StorageRequest request, int files, long total)
    {
        var all = Sort(rows, request).ToList();
        return new StorageTable(all.Count > MaxRows ? all[..MaxRows] : all, all.Count, files, total);
    }

    private static IEnumerable<StorageRow> Sort(IEnumerable<StorageRow> rows, StorageRequest request)
    {
        var ordered = request.Sort switch
        {
            SortKey.Name => By(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
            SortKey.Modified => By(r => r.ModifiedUtc ?? DateTime.MinValue, null),
            SortKey.Count => By(r => r.Count, null),
            _ => By(r => r.Size, null),
        };
        return ordered.ThenBy(r => r.Path, StringComparer.Ordinal);

        IOrderedEnumerable<StorageRow> By<T>(Func<StorageRow, T> key, IComparer<T>? comparer) =>
            request.Descending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer);
    }
}
