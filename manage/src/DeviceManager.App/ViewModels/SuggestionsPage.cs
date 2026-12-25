using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Android;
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

public sealed partial class SuggestionCard : ObservableObject
{
    private readonly SuggestionsPage _page;
    [ObservableProperty] private IReadOnlyList<TargetItem> _visible;

    public SuggestionCard(SuggestionsPage page, Suggestion suggestion)
    {
        _page = page;
        Suggestion = suggestion;
        Items = [.. suggestion.Targets.Select(t => new TargetItem(this, t))];
        _visible = Items;
    }

    public Suggestion Suggestion { get; }
    public IReadOnlyList<TargetItem> Items { get; }
    public bool HasItems => Items.Count > 0;
    public bool CanOpenSettings => Suggestion.Kind == ActionKind.OpenSettings;
    public string Header => $"{Suggestion.PriorityText} · {Suggestion.KindText}";
    public string SelectionText => $"Đã chọn {Items.Count(i => i.IsSelected)}/{Items.Count}" + (Visible.Count < Items.Count ? $", bộ lọc đang ẩn {Items.Count - Visible.Count}" : "");

    public void SelectionChanged()
    {
        OnPropertyChanged(nameof(SelectionText));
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

    [ObservableProperty] private IReadOnlyList<SuggestionCard> _cards = [];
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
        if (!Session.Ended) Main.SetInfo(Page.Suggestions, value.Count == 0 ? "Không có đề xuất" : $"{value.Count} việc nên xem");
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

    [RelayCommand]
    public Task AnalyzeAsync() => Session.RunAsync("Phân tích", async cancel =>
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
        else
        {
            var input = new AnalysisInput(DateTimeOffset.Now, Services.Platform.Drives(), Session.Scan, Session.Tracker, Session.Network,
                [.. Session.PickedFiles], [.. Session.MovedFiles], Services.Platform.ProtectedReason);
            suggestions = await Task.Run(() => SuggestionRules.Build(input), cancel);
        }
        cancel.ThrowIfCancellationRequested();
        // Lựa chọn đang có được giữ khi đối tượng vẫn còn y nguyên.
        var selected = Cards.SelectMany(c => c.Items).Where(i => i.IsSelected).Select(i => i.Target).ToHashSet();
        Cards = [.. suggestions.Where(s => !Session.Dismissed.Contains(s.Id)).Select(s => new SuggestionCard(this, s))];
        foreach (var item in Cards.SelectMany(c => c.Items)) item.IsSelected = item.Target is FileTarget && selected.Contains(item.Target);
        OnTextChanged(Text);
        SelectionChanged();
        Status = $"Phân tích lúc {DateTime.Now:HH:mm:ss}: {Cards.Count} đề xuất" + (Session.Dismissed.Count > 0 ? $", {Session.Dismissed.Count} đã bỏ qua trong phiên." : ".");
    });

    [RelayCommand]
    private void Dismiss(SuggestionCard card)
    {
        Session.Dismissed.Add(card.Suggestion.Id);
        Cards = [.. Cards.Where(c => c != card)];
        SelectionChanged();
    }

    [RelayCommand]
    private Task OpenSettings(SuggestionCard card) => Session.RunAsync("Mở cài đặt", _ =>
    {
        Services.Platform.OpenSettings(card.Suggestion.SettingsUri!);
        Status = "Đã mở cài đặt. Việc này chưa tính là hoàn thành; hãy bấm Phân tích lại sau khi bạn thay đổi.";
        return Task.CompletedTask;
    });

    private void ShowPreview(IEnumerable<(Suggestion, ActionTarget)> chosen) =>
        Preview = Plan.Create(chosen, Session.Tracker.Groups().Select(g => g.Path).OfType<string>());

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
        await AnalyzeAsync();
    }

    private async Task<Snapshot> MeasureAsync()
    {
        var tracker = new ProcessTracker();
        for (var i = 0; i < 2; i++)
        {
            if (i > 0) await Task.Delay(1000);
            if (await Task.Run(Services.Platform.Sample) is { } raw) tracker.Add(raw);
        }
        return new Snapshot(Services.Platform.Drives(), tracker.System.LastOrDefault());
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
