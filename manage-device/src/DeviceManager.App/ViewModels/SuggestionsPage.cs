using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apple;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Optimize;

namespace DeviceManager.App.ViewModels;

public sealed partial class TargetItem(SuggestionCard card, ActionTarget target) : ObservableObject
{
    [ObservableProperty] private bool _isSelected;
    public SuggestionCard Card => card;
    public ActionTarget Target => target;
    public string ApplyName => $"Áp dụng riêng {target.Name}";
    partial void OnIsSelectedChanged(bool value) => card.SelectionChanged();
}

public sealed record DetailLine(string Label, string Text);

/// <param name="Number">Trống khi chỉ có một bước.</param>
public sealed record StepLine(string Number, string Text);

public sealed record SuggestionSection(string Title, string? Note, IReadOnlyList<SuggestionCard> Cards);

public sealed partial class SuggestionCard : ObservableObject
{
    private const int FirstShown = 6;
    private readonly SuggestionsPage _page;
    /// <summary>Các mục khớp bộ lọc. Phần thật sự vẽ ra là <see cref="Shown"/>.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Shown), nameof(MoreText), nameof(HasMore), nameof(SelectAllText))] private IReadOnlyList<TargetItem> _visible;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Shown), nameof(MoreText), nameof(HasMore))] private bool _showsAll;
    [ObservableProperty] private bool _showsDetail;

    /// <param name="related">Trang có số đo của đề xuất này; cho màu, biểu tượng và nút xem tiếp.</param>
    public SuggestionCard(SuggestionsPage page, Suggestion suggestion, Page related)
    {
        _page = page;
        Suggestion = suggestion;
        Related = related;
        Items = [.. suggestion.Targets.Select(t => new TargetItem(this, t))];
        _visible = Items;
        Details =
        [
            new("Số đo", suggestion.Evidence), new("Cách thực hiện", $"{suggestion.KindText}. {suggestion.KindReason}".TrimEnd()),
            new("Ảnh hưởng", suggestion.Impact), .. suggestion.Undo == Suggestion.NoUndo ? [] : new DetailLine[] { new("Khôi phục", suggestion.Undo) },
        ];
    }

    public Suggestion Suggestion { get; }
    public IReadOnlyList<TargetItem> Items { get; }
    public Page Related { get; }
    public IReadOnlyList<TargetItem> Shown => ShowsAll ? Visible : [.. Visible.Take(FirstShown)];
    public bool HasMore => Visible.Count > Shown.Count;
    public string MoreText => $"Hiện thêm {Visible.Count - Shown.Count} mục";
    public IReadOnlyList<StepLine> Steps => Suggestion.Steps.Count > 1 ? [.. Suggestion.Steps.Select((s, i) => new StepLine($"{i + 1}.", s))]
        : [new StepLine("", Suggestion.Steps.Count == 1 ? Suggestion.Steps[0] : Suggestion.Action)];
    public bool HasParts => Suggestion.Parts.Count > 0;
    public bool HasFolder => Suggestion.Folder is not null;
    public string FolderName => $"Mở thư mục của {Suggestion.Title}";
    public bool CanScan => Suggestion.ScanRoot is not null;
    public string ScanText => $"Quét ổ {Suggestion.ScanRoot?.TrimEnd('\\')}";
    public string RelatedText => $"Xem {_page.Main.Pages[(int)Related].Title}";
    public bool CanOpenRelated => Items.Count == 0 && !CanScan && Suggestion.Id is not ("trash" or "temp" or "cache" or "vdisk" or "wsl-left" or "sense" or "uptime" or "restart" or "downloads"); // Trang khác không có gì thêm về các mục này.
    public bool HasMany => Items.Count > 1;
    public bool HasValue => Suggestion.Value is not null;
    public bool HasBar => Suggestion.Percent is not null;
    public bool IsUrgent => Suggestion.Priority == 0;
    public string DetailName => $"Chi tiết về {Suggestion.Title}";
    public string DismissName => $"Bỏ qua {Suggestion.Title} trong phiên này";

    /// <summary>Phần giải thích đầy đủ. Dòng không nói thêm điều gì thì không hiện.</summary>
    public IReadOnlyList<DetailLine> Details { get; }
    public bool CanOpenSettings => Suggestion.Kind is ActionKind.OpenSettings or ActionKind.OpenTrash;
    public string SelectionText => $"Đã chọn {Items.Count(i => i.IsSelected)}/{Items.Count}" + (Visible.Count < Items.Count ? $", bộ lọc đang ẩn {Items.Count - Visible.Count}" : "");

    /// <summary>Chỉ tính các mục khớp bộ lọc, để không chọn thứ người dùng không thấy.</summary>
    public string SelectAllText => Visible.All(i => i.IsSelected) ? "Bỏ chọn tất cả" : $"Chọn tất cả {Visible.Count} mục";

    public void SelectAll()
    {
        var select = Visible.Any(i => !i.IsSelected);
        foreach (var item in Visible) item.IsSelected = select;
    }

    public void SelectionChanged()
    {
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(SelectAllText));
        _page.SelectionChanged();
    }

    public void Filter(string text)
    {
        Visible = text.Length == 0 ? Items : [.. Items.Where(i => i.Target.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || i.Target.Detail.Contains(text, StringComparison.CurrentCultureIgnoreCase))];
        OnPropertyChanged(nameof(SelectionText));
    }
}

public sealed record ResultItem(ItemResult Result)
{
    public string Text => $"{Result.Outcome.StatusText}: {Result.Item.Target.Name}";
    public string Detail => Result.Outcome.Detail;
    public bool CanRetry => Result.Outcome.Status == ActionStatus.Failed;
    public string? Undo => Result.Outcome.Status is ActionStatus.Done or ActionStatus.Unverified ? "Khôi phục: " + Result.Item.Undo : null;
}

public sealed partial class SuggestionsPage(MainViewModel main) : PageViewModel(main)
{
    private sealed record Snapshot(IReadOnlyList<DriveSpace> Drives, SystemSample? System);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasTargets), nameof(Headline), nameof(Sections))] private IReadOnlyList<SuggestionCard> _cards = [];
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPreview), nameof(PreviewText), nameof(PreviewBlocked), nameof(ShowsList)), NotifyCanExecuteChangedFor(nameof(ConfirmCommand))] private Plan? _preview;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasResults))] private IReadOnlyList<ResultItem> _results = [];
    [ObservableProperty] private IReadOnlyList<string> _changes = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsList)), NotifyCanExecuteChangedFor(nameof(ApplySelectedCommand), nameof(ConfirmCommand))] private bool _isApplying;

    public override string Title => "Đề xuất";
    public bool HasPreview => Preview is not null;
    public bool HasResults => Results.Count > 0;
    public bool ShowsList => Preview is null && !IsApplying;
    public int SelectedCount => Cards.Sum(c => c.Items.Count(i => i.IsSelected));
    public string ApplySelectedText => $"Áp dụng mục đã chọn ({SelectedCount})";
    public bool HasTargets => Cards.Any(c => c.Items.Count > 0);
    public string Headline => Cards.Count(c => c.Suggestion.Priority < 3) is > 0 and var count ? $"{count} việc nên làm" : "Chưa thấy việc gì cần làm";

    public IReadOnlyList<SuggestionSection> Sections => [.. Cards.GroupBy(c => c.Suggestion.PriorityText).Select(g => new SuggestionSection(g.Key,
        g.Count(c => c.Suggestion.Reviewable > 0) > 1 ? $"Các mục đo được chiếm khoảng {Display.Bytes(g.Sum(c => c.Suggestion.Reviewable ?? 0))}. Xem lại trước khi dọn, không phải thứ nào cũng bỏ được." : null, [.. g]))];

    public string PreviewText
    {
        get
        {
            if (Preview is not { } plan) return "";
            var files = plan.Items.Count(i => i.Target is FileTarget);
            var apps = plan.Items.Count - files;
            var parts = new List<string>();
            if (files > 0) parts.Add($"{files} tệp vào Thùng rác, tổng kích thước logic {Display.Bytes(plan.FileBytes)}. Đây không phải dung lượng chắc chắn giải phóng được.");
            if (apps > 0) parts.Add($"Yêu cầu đóng {apps} ứng dụng, đang dùng {Display.Bytes(plan.AppBytes)} RAM. Hãy lưu công việc trước.");
            return parts.Count == 0 ? "Không còn mục nào để thực hiện." : string.Join("\n", parts);
        }
    }
    public IReadOnlyList<string> PreviewBlocked => Preview?.Blocked.Select(b => $"{b.Target.Name}: {b.Reason}").ToList() ?? [];

    public override void Opened()
    {
        if (ShowsList) _ = AnalyzeAsync();
    }

    partial void OnCardsChanged(IReadOnlyList<SuggestionCard> value)
    {
        if (!Session.Ended) Main.SetInfo(Page.Suggestions, Headline);
    }

    partial void OnTextChanged(string value)
    {
        foreach (var card in Cards) card.Filter(value.Trim());
    }

    public void SelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(ApplySelectedText));
        ApplySelectedCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand] private Task Analyze() => AnalyzeAsync(measure: true);

    /// <summary>Hiện ngay phần đọc nhanh, rồi mới đo các nơi hay đầy vì có thể mất vài giây.</summary>
    public Task AnalyzeAsync(bool measure = false) => Session.RunAsync("Phân tích", async cancel =>
    {
        await ReadAsync(cancel);
        if (!Session.Device.IsLocal || (!measure && Session.Places is not null)) return;
        Status = "Đang đo thư mục tạm, Tải xuống, bộ nhớ đệm và đĩa ảo…";
        try
        {
            var usages = await Task.Run(() => Services.Platform.Places().AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(p => PlaceUsage.Measure(p, Services.Platform.Files, DateTimeOffset.Now, cancel)).ToList(), cancel);
            Session.Places = usages;
        }
        finally
        {
            if (cancel.IsCancellationRequested) Status = "Đã dừng đo. Danh sách chỉ gồm phần đã đọc được; bấm Phân tích lại để đo tiếp.";
        }
        await ReadAsync(cancel);
    });

    /// <summary>Một nguồn bị chặn thì vẫn đề xuất từ các nguồn còn lại.</summary>
    private static T? Try<T>(Func<T?> read) where T : class
    {
        try { return read(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception) { return null; }
    }

    private async Task ReadAsync(CancellationToken cancel)
    {
        IReadOnlyList<Suggestion> suggestions;
        if (Session.Device.Android is { } phone)
        {
            if (phone.State == AndroidState.Ready && Main.AdbPath is { } adb)
            {
                try { Session.LastSample = await new Adb(adb).SampleAsync(phone.Serial, cancel); }
                catch (IOException) { Session.LastSample = null; }
            }
            suggestions = SuggestionRules.BuildAndroid(Session.LastSample);
        }
        else if (Session.Device.Apple is { } apple)
        {
            AppleSample? sample = null;
            if (apple.State == AppleState.Ready)
            {
                try { sample = await Main.Apple.ReadAsync(apple.Udid, cancel); }
                catch (IOException) { }
            }
            suggestions = SuggestionRules.BuildApple(apple.Kind, sample);
        }
        else
        {
            var input = new AnalysisInput(DateTimeOffset.Now, [], Session.Scan, Session.Tracker, Session.Network,
                [.. Session.PickedFiles], [.. Session.MovedFiles], Services.Platform.ProtectedReason) { Places = Session.Places ?? [] };
            var platform = Services.Platform;
            suggestions = await Task.Run(() => SuggestionRules.Build(input with
            {
                Drives = platform.Drives(), Disks = platform.Disks(), Trash = platform.Trash(), Startup = Try(platform.StartupItems) ?? [], Installed = Try(platform.InstalledApps) ?? [], System = Try(platform.State),
            }), cancel);
        }
        cancel.ThrowIfCancellationRequested();
        // Lựa chọn đang có được giữ khi đối tượng vẫn còn y nguyên.
        var selected = Cards.SelectMany(c => c.Items).Where(i => i.IsSelected).Select(i => i.Target).ToHashSet();
        var opened = Cards.Where(c => c.ShowsDetail).Select(c => c.Suggestion.Id).ToHashSet();
        var expanded = Cards.Where(c => c.ShowsAll).Select(c => c.Suggestion.Id).ToHashSet();
        Cards = [.. suggestions.Where(s => !Session.Dismissed.Contains(s.Id)).Select(s => new SuggestionCard(this, s, RelatedTo(s.Id)) { ShowsDetail = opened.Contains(s.Id), ShowsAll = expanded.Contains(s.Id) })];
        foreach (var item in Cards.SelectMany(c => c.Items)) item.IsSelected = item.Target is FileTarget && selected.Contains(item.Target);
        OnTextChanged(Text);
        SelectionChanged();
        Status = $"Phân tích lúc {DateTime.Now:HH:mm:ss}" + (Session.Dismissed.Count > 0 ? $", {Session.Dismissed.Count} mục đã bỏ qua trong phiên." : ".");
    }

    private Page RelatedTo(string id) => id.Split(':')[0] switch
    {
        "apps" or "vm" or "background" or "heavy" or "startup" or "installed" => Page.Apps,
        "health" or "hot" or "errors" or "wear" or "uptime" or "restart" or "thermal" or "phone-space" => Page.Hardware,
        "network" => Page.Network,
        "memory" => Page.Control,
        // Dẫn tới phép đo đầu tiên còn thiếu.
        "missing" => !Session.Device.IsLocal ? Page.Hardware : Session.Scan is null ? Page.Storage : Session.Network is null ? Page.Network : Page.Apps,
        _ => Page.Storage,
    };

    [RelayCommand]
    private void OpenRelated(SuggestionCard card)
    {
        Main.Go(card.Related);
        if (Main.Current is AppsPage apps) apps.Tab = card.Suggestion.Id switch { "startup" => AppsPage.StartupTab, "installed" => AppsPage.InstalledTab, _ => AppsPage.RunningTab };
    }

    [RelayCommand]
    private void ScanDrive(SuggestionCard card)
    {
        Main.Go(Page.Storage);
        ((StoragePage)Main.Current).Suggest(card.Suggestion.ScanRoot!);
    }

    [RelayCommand] private void SelectAll(SuggestionCard card) => card.SelectAll();
    [RelayCommand] private void ShowAll(SuggestionCard card) => card.ShowsAll = true;

    [RelayCommand]
    private Task ShowInFolder(SuggestionCard card) => Session.RunAsync("Mở vị trí", _ =>
    {
        Services.Platform.ShowInFolder(card.Suggestion.Folder!);
        return Task.CompletedTask;
    });

    [RelayCommand]
    private void Dismiss(SuggestionCard card)
    {
        // Tệp tự chọn thì chỉ dọn danh sách. Đánh dấu bỏ qua sẽ giấu luôn những tệp chọn sau này.
        if (card.Suggestion.Id == SuggestionRules.Picked) Session.PickedFiles.Clear();
        else Session.Dismissed.Add(card.Suggestion.Id);
        Cards = [.. Cards.Where(c => c != card)];
        SelectionChanged();
    }

    [RelayCommand]
    private Task OpenSettings(SuggestionCard card) => Session.RunAsync("Mở cài đặt", _ =>
    {
        if (card.Suggestion.Kind == ActionKind.OpenTrash) Services.Platform.OpenTrash();
        else Services.Platform.OpenSettings(card.Suggestion.SettingsUri!);
        Status = $"Đã {(card.Suggestion.Kind == ActionKind.OpenTrash ? "mở Thùng rác" : "mở cài đặt")}. Việc này chưa tính là hoàn thành; hãy bấm Phân tích lại sau khi bạn thay đổi.";
        return Task.CompletedTask;
    });

    public void ShowPreview(IEnumerable<(Suggestion, ActionTarget)> chosen)
    {
        if (IsApplying) Main.Notice = "Lượt trước còn đang chạy. Hãy đợi xong rồi chọn lại.";
        else Preview = Plan.Create(chosen, Session.Tracker.Groups().Select(g => g.Path).OfType<string>());
    }

    /// <summary>Chỉ một dòng, không kéo theo các dòng khác đang đánh dấu (AC-17).</summary>
    [RelayCommand]
    public void ApplyOne(TargetItem item) => ShowPreview([(item.Card.Suggestion, item.Target)]);

    private bool CanApplySelected => SelectedCount > 0 && !IsApplying;

    /// <summary>Lấy mọi mục đã chọn, kể cả mục đang bị bộ lọc ẩn (AC-18).</summary>
    [RelayCommand(CanExecute = nameof(CanApplySelected))]
    public void ApplySelected() => ShowPreview(Cards.SelectMany(c => c.Items.Where(i => i.IsSelected).Select(i => (c.Suggestion, i.Target))));

    [RelayCommand] private void RemoveFromPreview(PlanItem item) => Preview = Preview?.Without(item.Target);
    [RelayCommand] public void CancelPreview() => Preview = null;

    [RelayCommand]
    private void Retry(ResultItem item) => Preview = new Plan([item.Result.Item], []);

    private bool CanConfirm => Preview is { Items.Count: > 0 } && !IsApplying;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    public async Task Confirm()
    {
        var plan = Preview!;
        Preview = null;
        IsApplying = true;
        (Results, Changes) = ([], []);
        try
        {
            await Session.RunAsync("Áp dụng đề xuất", async stop =>
            {
                Status = "Đang đo trước khi thực hiện…";
                var before = await MeasureAsync();
                var progress = new Progress<ItemResult>(r => { if (IsApplying) Status = $"{r.Outcome.StatusText}: {r.Item.Target.Name}"; });
                var results = await Executor.RunAsync(plan, Services.Platform, progress, stop);
                foreach (var file in results.Where(r => r.Outcome.Status is ActionStatus.Done or ActionStatus.Unverified).Select(r => r.Item.Target).OfType<FileTarget>())
                {
                    Session.MovedFiles.Add(file.Path);
                    Session.PickedFiles.Remove(file.Path);
                }
                Results = [.. results.Select(r => new ResultItem(r))];
                if (Session.Ended) return;
                Status = "Đang đo lại…";
                Changes = Compare(plan, before, await MeasureAsync());
            });
        }
        finally
        {
            IsApplying = false;
        }
        await AnalyzeAsync(measure: plan.FileBytes > 0);
    }

    private async Task<Snapshot> MeasureAsync()
    {
        var tracker = new ProcessTracker();
        for (var i = 0; i < 2; i++)
        {
            if (i > 0) await Task.Delay(1000);
            if (await Task.Run(Services.Platform.Sample) is { } raw) tracker.Add(raw);
        }
        return new Snapshot(await Task.Run(Services.Platform.Drives), tracker.System.LastOrDefault());
    }

    private static IReadOnlyList<string> Compare(Plan plan, Snapshot before, Snapshot after)
    {
        var changes = new List<string>();
        foreach (var root in plan.Items.Select(i => i.Target).OfType<FileTarget>().Select(f => Path.GetPathRoot(f.Path)!).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            double? Free(Snapshot s) => s.Drives.FirstOrDefault(d => d.Name.Equals(root, StringComparison.OrdinalIgnoreCase))?.Free;
            changes.Add(new Comparison($"Dung lượng trống ổ {root}", Free(before), Free(after), Display.Bytes, true).Text);
        }
        if (plan.FileBytes > 0) changes.Add("Tệp trong Thùng rác vẫn chiếm chỗ. Dung lượng trống chỉ tăng sau khi bạn tự dọn Thùng rác.");
        if (plan.AppBytes > 0)
        {
            changes.Add(new Comparison("RAM khả dụng", before.System?.AvailableMemory, after.System?.AvailableMemory, Display.Bytes, true).Text);
            changes.Add(new Comparison("CPU toàn máy", before.System?.Cpu, after.System?.Cpu, Display.Percent, false).Text);
        }
        if (plan.Items.Count > 1) changes.Add("Đây là thay đổi của cả lượt và của mọi thứ khác đang chạy, không quy cho riêng mục nào.");
        return changes;
    }

    [RelayCommand]
    private Task OpenTrash() => Session.RunAsync("Mở Thùng rác", _ =>
    {
        Services.Platform.OpenTrash();
        return Task.CompletedTask;
    });
}
