using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Storage;

namespace DeviceManager.App.ViewModels;

public sealed record Option<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

public sealed record FolderShortcut(string Label, string Path);

public sealed record StorageRowItem(StorageRow Row)
{
    public string Name => Row.Kind == RowKind.Folder ? $"▸ {Row.Name}{(Row.Incomplete ? "  (thiếu dữ liệu)" : "")}" : Row.Kind == RowKind.Group ? $"▸ {Row.Name}" : Row.Name;
    public string Size => Display.Bytes(Row.Size);
    public string Share => Row.Share is { } s ? $"{s:0.#}%" : "–";
    public string Count => $"{Row.Count:#,0}";
    public string Modified => Row.ModifiedUtc is { } m ? $"{m.ToLocalTime():dd/MM/yyyy}" : "–";
    public string Largest => Row.Kind == RowKind.File ? Row.Path : Row.Largest is { } l ? $"Lớn nhất: {l}" : "";
    public string Spoken => $"{Row.Name}, {Size}, {Share}, {Count} tệp";
    public override string ToString() => Spoken;
}

public sealed partial class StoragePage : PageViewModel
{
    private const double MiB = 1 << 20;
    private CancellationTokenSource? _query;

    [ObservableProperty] private string _progress = "Chưa quét. Thêm ổ hoặc thư mục rồi bấm Quét.";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasScan))] private string? _summary;
    [ObservableProperty] private string? _warning;
    [ObservableProperty] private IReadOnlyList<StorageRowItem> _rows = [];
    [ObservableProperty] private string _tableText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanGoUp))] private string? _location;
    [ObservableProperty] private IReadOnlyList<string> _skippedCounts = [];
    [ObservableProperty] private IReadOnlyList<SkippedItem> _skipped = [];

    [ObservableProperty] private Option<StorageView> _view;
    [ObservableProperty] private Option<SortKey> _sort;
    [ObservableProperty] private bool _ascending;
    [ObservableProperty] private bool _filesOnly;
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private Option<Category?> _category;
    [ObservableProperty] private Option<long?> _size;
    [ObservableProperty] private string _minMiB = "";
    [ObservableProperty] private string _maxMiB = "";
    [ObservableProperty] private DateTime? _from;
    [ObservableProperty] private DateTime? _to;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(OpenRowCommand), nameof(ShowInFolderCommand), nameof(PickFileCommand)), NotifyPropertyChangedFor(nameof(SelectedText))] private StorageRowItem? _selected;

    /// <summary>Mọi dòng đang chọn trong bảng. Giữ Ctrl hoặc Shift để chọn nhiều.</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PickFileCommand)), NotifyPropertyChangedFor(nameof(SelectedText))] private IReadOnlyList<StorageRowItem> _selection = [];

    private string? _group;
    private int? _folder;

    public StoragePage(MainViewModel main) : base(main)
    {
        Categories = [new("Mọi loại", null), .. Enum.GetValues<Category>().Select(c => new Option<Category?>(c.ToLabel(), c))];
        (_view, _sort, _category, _size) = (Views[0], Sorts[0], Categories[0], Sizes[0]);
        Duplicates = new DuplicateFinder(main, Session);
        Roots.CollectionChanged += (_, _) => ScanCommand.NotifyCanExecuteChanged();
    }

    public override string Title => "Dung lượng";
    public DuplicateFinder Duplicates { get; }
    public ObservableCollection<string> Roots { get; } = [];

    /// <summary>Những nơi người dùng tự bỏ tệp vào, nên thường có thứ dọn được.</summary>
    public IReadOnlyList<FolderShortcut> Shortcuts { get; } =
    [
        .. new FolderShortcut[]
        {
            new("Tải xuống", Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")),
            new("Màn hình nền", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            new("Tài liệu", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            new("Ảnh", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            new("Video", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
        }.Where(f => Directory.Exists(f.Path)),
    ];
    public ObservableCollection<DriveSpace> Drives { get; } = [];
    public IReadOnlyList<Option<StorageView>> Views { get; } = [new("Cây thư mục", StorageView.Tree), new("Loại nội dung", StorageView.Category), new("Phần mở rộng", StorageView.Extension), new("Tệp lớn nhất", StorageView.Largest)];
    public IReadOnlyList<Option<SortKey>> Sorts { get; } = [new("Kích thước", SortKey.Size), new("Tên", SortKey.Name), new("Ngày sửa", SortKey.Modified), new("Số tệp", SortKey.Count)];
    public IReadOnlyList<Option<Category?>> Categories { get; }
    public IReadOnlyList<Option<long?>> Sizes { get; } = [new("Mọi kích thước", null), new("Từ 100 MiB", 100L << 20), new("Từ 1 GiB", 1L << 30), new("Từ 5 GiB", 5L << 30), new("Tự nhập (MiB)", -1)];
    public bool IsCustomSize => Size.Value == -1;
    public bool HasScan => Summary is not null;
    public bool CanGoUp => _group is not null || _folder is not null;
    private IReadOnlyList<StorageRowItem> Chosen => Selection.Count > 1 ? Selection : Selected is null ? [] : [Selected];
    public string? SelectedText => Selected is null ? null
        : Selection.Count > 1 ? $"Đã chọn {Selection.Count(r => r.Row.Kind == RowKind.File):#,0} tệp, tổng {Display.Bytes(Selection.Where(r => r.Row.Kind == RowKind.File).Sum(r => r.Row.Size))}."
        : Selected.Row.Path + (Selected.Row.Kind == RowKind.File && Session.Scan!.Files[Selected.Row.Index].Allocated is { } a ? $"\nCấp phát trên ổ: {Display.Bytes(a)}" : "");

    /// <summary>Ổ đang ngủ có thể mất vài giây mới trả lời, nên không đọc ở luồng giao diện.</summary>
    public override void Opened() => _ = Session.RunAsync("Đọc ổ đĩa", async cancel =>
    {
        var drives = await Task.Run(Services.Platform.Drives, cancel);
        Drives.Clear();
        foreach (var drive in drives) Drives.Add(drive);
    });

    [RelayCommand] private void AddDrive(DriveSpace drive) => AddRoot(drive.Name);
    [RelayCommand] private void AddShortcut(FolderShortcut folder) => AddRoot(folder.Path);
    [RelayCommand] private void RemoveRoot(string root) => Roots.Remove(root);

    [RelayCommand]
    private async Task AddFolders()
    {
        foreach (var folder in await Services.PickFolders()) AddRoot(folder);
    }

    private void AddRoot(string root)
    {
        if (!Roots.Contains(root)) Roots.Add(root);
    }

    /// <summary>Từ thẻ đề xuất: quét ngay nếu chưa có kết quả nào. Có rồi thì để người dùng tự bấm, vì quét lại sẽ bỏ kết quả và lựa chọn cũ.</summary>
    public void Suggest(string root)
    {
        AddRoot(root);
        if (Session.Scan is null) ScanCommand.Execute(null);
        else Main.Notice = $"Đã thêm {root} vào danh sách. Bấm Quét để quét lại; kết quả và lựa chọn hiện có sẽ được thay mới.";
    }

    private bool CanScan => Roots.Count > 0;

    [RelayCommand(CanExecute = nameof(CanScan))]
    public Task Scan() => Session.RunAsync("Quét dung lượng", async cancel =>
    {
        // Bỏ kết quả cũ trước để không giữ hai chỉ mục lớn trong RAM.
        _query?.Cancel();
        Session.Scan = null;
        (_group, _folder, Selected, Summary, Warning, Rows, Skipped, SkippedCounts) = (null, null, null, null, null, [], [], []);
        Duplicates.Reset();
        var roots = Roots.ToList();
        Progress = "Đang quét…";
        var progress = new Progress<ScanProgress>(p =>
        {
            if (Session.Scan is null) Progress = $"Đang quét: {p.Files:#,0} tệp, {Display.Bytes(p.Bytes)}, bỏ qua {p.Skipped:#,0} mục. {p.Folder}";
        });
        var (scan, drives) = await Task.Run(() => (Scanner.Scan(roots, Services.Platform.Files, progress, cancel), Services.Platform.Drives()), CancellationToken.None);
        if (Session.Ended) return;
        Session.Scan = scan;
        Session.MovedFiles.Clear();
        Session.PickedFiles.Clear();
        Describe(scan, drives);
        await RefreshAsync();
    });

    private void Describe(ScanResult scan, IReadOnlyList<DriveSpace> drives)
    {
        Progress = scan.Completeness switch
        {
            ScanCompleteness.Complete => $"Quét xong lúc {DateTime.Now:HH:mm}.",
            ScanCompleteness.Cancelled => "KẾT QUẢ MỘT PHẦN: đã dừng quét giữa chừng.",
            _ => "KẾT QUẢ MỘT PHẦN: đã chạm giới hạn bộ nhớ dành cho kết quả. Hãy quét thư mục hẹp hơn.",
        };
        Summary = $"{scan.Files.Count:#,0} tệp, kích thước logic {Display.Bytes(scan.TotalSize)}, cấp phát trên ổ {(scan.TotalAllocated is { } a ? Display.Bytes(a) : "hệ thống không cung cấp")}.";
        var notes = new List<string>();
        foreach (var drive in drives.Where(d => scan.Roots.Any(r => Scanner.NormalizeRoots([d.Name])[0].Equals(r, StringComparison.OrdinalIgnoreCase))))
            if (scan.Roots.Count == 1 && scan.TotalAllocated is { } allocated)
                notes.Add($"Ổ {drive.Name} đã dùng {Display.Bytes(drive.Used)}; {Display.Bytes(Math.Max(0, drive.Used - allocated))} chưa phân tích được, gồm vùng hệ thống, thư mục bị từ chối và dữ liệu của hệ tệp.");
        if (scan.HardLinkDuplicates > 0) notes.Add($"{scan.HardLinkDuplicates:#,0} hard link trùng chỉ được tính một lần.");
        if (scan.MayCountHardLinksTwice) notes.Add("Ổ này không cung cấp định danh tệp, nên tệp có nhiều hard link có thể bị đếm trùng.");
        Warning = notes.Count > 0 ? string.Join("\n", notes) : null;
        SkippedCounts = [.. scan.SkippedByReason.OrderBy(s => s.Key).Select(s => $"{s.Key.ToLabel()}: {s.Value:#,0}")];
        Skipped = scan.Skipped;
    }

    partial void OnViewChanged(Option<StorageView> value)
    {
        (_group, _folder) = (null, null);
        _ = RefreshAsync();
    }
    partial void OnSortChanged(Option<SortKey> value) => _ = RefreshAsync();
    partial void OnAscendingChanged(bool value) => _ = RefreshAsync();
    partial void OnFilesOnlyChanged(bool value) => _ = RefreshAsync();
    partial void OnTextChanged(string value) => _ = RefreshAsync(delay: true);
    partial void OnCategoryChanged(Option<Category?> value) => _ = RefreshAsync();
    partial void OnSizeChanged(Option<long?> value)
    {
        OnPropertyChanged(nameof(IsCustomSize));
        _ = RefreshAsync();
    }
    partial void OnMinMiBChanged(string value) => _ = RefreshAsync(delay: true);
    partial void OnMaxMiBChanged(string value) => _ = RefreshAsync(delay: true);
    partial void OnFromChanged(DateTime? value) => _ = RefreshAsync();
    partial void OnToChanged(DateTime? value) => _ = RefreshAsync();

    private FileFilter Filter()
    {
        // "1.5" và "1,5" đều là một phẩy năm, "1.000" là một nghìn. Đọc theo vùng của máy thì "1.5" kiểu Việt Nam thành 15.
        long? Parse(string text) => double.TryParse(Regex.Replace(text, @"[.,](?=\d{3}(\D|$))", "").Replace(',', '.'), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) && v is >= 0 and < 1e12 ? (long)(v * MiB) : null;
        return new FileFilter(Text, Category.Value, IsCustomSize ? Parse(MinMiB) : Size.Value, IsCustomSize ? Parse(MaxMiB) : null,
            From?.Date.ToUniversalTime(), To?.Date.AddDays(1).ToUniversalTime());
    }

    /// <summary>Truy vấn lại trên kết quả trong RAM. Truy vấn mới hủy truy vấn cũ.</summary>
    public async Task RefreshAsync(bool delay = false)
    {
        _query?.Cancel();
        if (Session.Scan is not { } scan) return;
        var cancel = (_query = new CancellationTokenSource()).Token;
        var request = new StorageRequest(View.Value, Filter(), Sort.Value, !Ascending, _group, _folder, FilesOnly);
        try
        {
            if (delay) await Task.Delay(250, cancel);
            var table = await Task.Run(() => StorageQuery.Run(scan, request, cancel), cancel);
            if (cancel.IsCancellationRequested) return;
            (Selected, Selection) = (null, []);
            Rows = [.. table.Rows.Select(r => new StorageRowItem(r))];
            Location = _folder is { } f ? scan.FolderPath(f) : _group is { } g ? $"{View.Label}: {g}" : View.Value == StorageView.Tree ? string.Join(", ", scan.Roots) : View.Label;
            OnPropertyChanged(nameof(CanGoUp));
            TableText = $"{table.RowCount:#,0} dòng, {table.FileCount:#,0} tệp, tổng {Display.Bytes(table.TotalSize)}." +
                        (table.RowCount > table.Rows.Count ? $" Chỉ hiện {table.Rows.Count:#,0} dòng đầu; tổng vẫn tính đủ." : "");
        }
        catch (OperationCanceledException) { }
    }

    private bool CanOpenRow => Selected is { Row.Kind: not RowKind.File };

    [RelayCommand(CanExecute = nameof(CanOpenRow))]
    public Task OpenRow()
    {
        if (Selected!.Row is { Kind: RowKind.Folder } folder) _folder = folder.Index;
        else _group = Selected.Row.Name;
        return RefreshAsync();
    }

    [RelayCommand]
    public Task GoUp()
    {
        if (_group is not null) _group = null;
        // Quét một gốc thì bảng đầu tiên chính là gốc đó (số 0), không phải thêm một cấp nữa.
        else if (_folder is { } f) _folder = Session.Scan!.Folders[f].Parent is var parent && parent >= (Session.Scan.Roots.Count == 1 ? 1 : 0) ? parent : null;
        return RefreshAsync();
    }

    private bool IsRealPath => Selected is { Row.Kind: not RowKind.Group };
    private bool CanPick => Chosen.Any(r => r.Row.Kind == RowKind.File && !Session.PickedFiles.Contains(r.Row.Path));

    [RelayCommand(CanExecute = nameof(IsRealPath))]
    private Task ShowInFolder() => Session.RunAsync("Mở vị trí", _ =>
    {
        Services.Platform.ShowInFolder(Selected!.Row.Path);
        return Task.CompletedTask;
    });

    /// <summary>Chỉ đưa vào danh sách đề xuất. Chưa thay đổi gì cho đến khi người dùng xác nhận ở trang Đề xuất.</summary>
    [RelayCommand(CanExecute = nameof(CanPick))]
    public void PickFile()
    {
        var files = Chosen.Where(r => r.Row.Kind == RowKind.File).Select(r => r.Row.Path).ToList();
        var refused = files.Select(path => (Path: path, Reason: Session.MovedFiles.Contains(path) ? "tệp đã được chuyển vào Thùng rác. Quét lại để cập nhật bảng." : Services.Platform.ProtectedReason(path)))
            .Where(f => f.Reason is not null).ToList();
        var accepted = files.Except(refused.Select(f => f.Path)).ToList();
        foreach (var path in accepted) Session.PickedFiles.Add(path);
        PickFileCommand.NotifyCanExecuteChanged();
        Main.Notice = string.Join(" ", new[]
        {
            accepted.Count switch { 0 => null, 1 => $"Đã đưa {Path.GetFileName(accepted[0])} vào trang Đề xuất. Tệp chưa bị thay đổi.", _ => $"Đã đưa {accepted.Count:#,0} tệp vào trang Đề xuất. Chưa tệp nào bị thay đổi." },
            refused.Count switch { 0 => null, 1 => $"Không đưa {Path.GetFileName(refused[0].Path)} vào được: {refused[0].Reason}", _ => $"Không đưa {refused.Count:#,0} tệp vào được, ví dụ {Path.GetFileName(refused[0].Path)}: {refused[0].Reason}" },
        }.OfType<string>());
    }
}
