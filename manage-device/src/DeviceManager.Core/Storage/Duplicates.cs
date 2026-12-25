using System.Security.Cryptography;

namespace DeviceManager.Core.Storage;

/// <param name="Files">Chỉ số các tệp giống hệt nhau trong kết quả quét, bản cũ nhất đứng đầu.</param>
public sealed record DuplicateGroup(long Size, IReadOnlyList<int> Files)
{
    public long Extra => Size * (Files.Count - 1);
}

/// <param name="Unreadable">Số tệp không đọc được hoặc đã đổi sau khi quét.</param>
public sealed record DuplicateResult(IReadOnlyList<DuplicateGroup> Groups, int Unreadable, long BytesRead, bool Complete);

/// <summary>Chỉ coi là trùng khi toàn bộ nội dung giống nhau. Cùng tên hay cùng kích thước chưa đủ.</summary>
public static class Duplicates
{
    public const long MinSize = 1 << 20;
    private const int HeadSize = 64 * 1024;

    /// <summary>Xét nhóm có thể thu hồi nhiều nhất trước, nên dừng giữa chừng vẫn giữ được phần đáng giá nhất.</summary>
    public static DuplicateResult Find(ScanResult scan, Func<string, Stream> open, Func<string, bool> include, IProgress<long>? progress = null, CancellationToken cancel = default)
    {
        var groups = new List<DuplicateGroup>();
        var (unreadable, read, lastReport) = (0, 0L, Environment.TickCount64);
        var buffer = new byte[1 << 20];
        try
        {
            var sameSize = Enumerable.Range(0, scan.Files.Count).Where(i => scan.Files[i].Size >= MinSize).GroupBy(i => scan.Files[i].Size)
                .Where(g => g.Count() > 1).OrderByDescending(g => g.Key * (g.Count() - 1));
            foreach (var candidates in sameSize)
            {
                // Phần đầu loại được hầu hết tệp khác nhau mà không phải đọc hết.
                var heads = candidates.Where(i => include(scan.FilePath(i))).GroupBy(i => Hash(i, HeadSize)).Where(g => g.Key is not null && g.Count() > 1).ToList();
                foreach (var same in heads.SelectMany(h => h.GroupBy(i => Hash(i, long.MaxValue))).Where(g => g.Key is not null && g.Count() > 1))
                    groups.Add(new DuplicateGroup(candidates.Key, [.. same.OrderBy(i => scan.Files[i].ModifiedUtc).ThenBy(scan.FilePath, StringComparer.Ordinal)]));
            }
            return Result(true);
        }
        catch (OperationCanceledException) { return Result(false); }

        DuplicateResult Result(bool complete) => new([.. groups.OrderByDescending(g => g.Extra)], unreadable, read, complete);

        string? Hash(int index, long limit)
        {
            cancel.ThrowIfCancellationRequested();
            var expected = Math.Min(limit, scan.Files[index].Size);
            try
            {
                using var file = open(scan.FilePath(index));
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long total = 0;
                int count;
                while (total < limit && (count = file.Read(buffer, 0, (int)Math.Min(buffer.Length, limit - total))) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    hash.AppendData(buffer, 0, count);
                    (total, read) = (total + count, read + count);
                    if (Environment.TickCount64 - lastReport < 200) continue;
                    lastReport = Environment.TickCount64;
                    progress?.Report(read);
                }
                if (total == expected) return Convert.ToHexString(hash.GetHashAndReset());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            unreadable++;
            return null;
        }
    }
}
