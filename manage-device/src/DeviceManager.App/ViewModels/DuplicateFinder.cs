using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Storage;

namespace DeviceManager.App.ViewModels;

public sealed record DuplicateFile(DuplicateItem Group, string Path, DateTime ModifiedUtc)
{
    public string Modified => $"Sửa {ModifiedUtc.ToLocalTime():dd/MM/yyyy}";
    public string KeepName => $"Chỉ giữ {Path}";
}

public sealed partial class DuplicateItem : ObservableObject
{
    [ObservableProperty] private string? _choice;

    public DuplicateItem(ScanResult scan, DuplicateGroup group)
    {
        Header = $"{group.Files.Count} bản giống hệt, mỗi bản {Display.Bytes(group.Size)}. Bản thừa chiếm {Display.Bytes(group.Extra)}.";
        Files = [.. group.Files.Select(i => new DuplicateFile(this, scan.FilePath(i), scan.Files[i].ModifiedUtc))];
    }

    public string Header { get; }
    public IReadOnlyList<DuplicateFile> Files { get; }
}

/// <summary>Tìm tệp giống hệt nhau trong kết quả đã quét. Chỉ đọc nội dung khi người dùng bấm tìm.</summary>
public sealed partial class DuplicateFinder(MainViewModel main, DeviceSession session) : ObservableObject
{
    private const int MaxShown = 100;
    private const string Intro = "So nội dung các tệp từ 1 MiB trong kết quả vừa quét. Tệp của Windows và của chương trình đã cài được bỏ ra ngoài.";

    [ObservableProperty] private string _status = Intro;
    [ObservableProperty] private IReadOnlyList<DuplicateItem> _items = [];

    public void Reset() => (Status, Items) = (Intro, []);

    [RelayCommand]
    public Task Find() => session.RunAsync("Tìm tệp trùng", async cancel =>
    {
        if (session.Scan is not { } scan) return;
        Items = [];
        Status = "Đang so nội dung…";
        var running = true;
        var progress = new Progress<long>(read => { if (running && session.Scan == scan) Status = $"Đang so nội dung, đã đọc {Display.Bytes(read)}…"; });
        var platform = main.Services.Platform;
        var moved = session.MovedFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = await Task.Run(() => Duplicates.Find(scan, platform.Files.Open, path => !moved.Contains(path) && platform.ProtectedReason(path) is null, progress, cancel), CancellationToken.None);
        running = false;
        if (session.Ended || session.Scan != scan) return; // Đã quét lại trong lúc tìm.
        Items = [.. found.Groups.Take(MaxShown).Select(g => new DuplicateItem(scan, g))];
        Status = (found.Complete ? "" : "KẾT QUẢ MỘT PHẦN: đã dừng giữa chừng. ") +
                 (found.Groups.Count == 0 ? "Không thấy tệp nào trùng nội dung." : $"{found.Groups.Count:#,0} nhóm trùng, bản thừa chiếm {Display.Bytes(found.Groups.Sum(g => g.Extra))}.") +
                 (found.Groups.Count > MaxShown ? $" Chỉ hiện {MaxShown} nhóm chiếm nhiều nhất." : "") +
                 (found.Unreadable > 0 ? $" {found.Unreadable:#,0} tệp không đọc được hoặc đã đổi sau khi quét." : "");
    });

    /// <summary>Đưa các bản còn lại vào danh sách đề xuất. Luôn chừa lại đúng bản được chọn, kể cả khi người dùng đổi ý.</summary>
    [RelayCommand]
    public Task Keep(DuplicateFile kept) => session.RunAsync("Chọn bản giữ lại", async _ =>
    {
        // Bản muốn giữ mà không còn thì các bản kia có thể là bản cuối cùng, nên không được đưa vào danh sách dọn.
        if (session.MovedFiles.Contains(kept.Path) || await Task.Run(() => main.Services.Platform.Identify(kept.Path)) is null)
        {
            kept.Group.Choice = $"Không chọn được {kept.Path} vì tệp không còn ở đó. Hãy quét lại.";
            return;
        }
        foreach (var file in kept.Group.Files)
            if (file == kept) session.PickedFiles.Remove(file.Path);
            else if (!session.MovedFiles.Contains(file.Path)) session.PickedFiles.Add(file.Path);
        kept.Group.Choice = $"Giữ lại {kept.Path}. {kept.Group.Files.Count - 1} bản kia đã vào trang Đề xuất, chưa bị thay đổi.";
    });
}
