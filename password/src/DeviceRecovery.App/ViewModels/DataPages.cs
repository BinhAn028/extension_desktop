using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceRecovery.Core;

namespace DeviceRecovery.App.ViewModels;

public sealed record Named<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class DataItemRow : ObservableObject
{
    private static readonly IReadOnlyList<Named<Answer>> AccessChoices =
        [new(Answer.Yes, "Đăng nhập được"), new(Answer.No, "Không đăng nhập được"), new(Answer.Unknown, "Chưa rõ")];
    private static readonly IReadOnlyList<Named<BackupEvidence>> EvidenceChoices =
        [new(BackupEvidence.OpenedElsewhere, "Đã mở thử trên thiết bị khác"), new(BackupEvidence.SeenOnly, "Mới thấy tên bản sao"), new(BackupEvidence.NotChecked, "Chưa kiểm tra")];

    private readonly RecoverySession _session;
    private readonly DataPage _page;
    private DataItem _item;

    public DataItemRow(DataPage page, RecoverySession session, DataKind kind)
    {
        _page = page;
        _session = session;
        _item = session.DataItems.FirstOrDefault(i => i.Kind == kind) ?? new DataItem(kind);
        Sources = [.. DataSummary.SourcesFor(session.Platform).Select(s => new Named<DataSource>(s, DataSummary.NameOf(s)))];
    }

    public string Name => DataSummary.NameOf(_item.Kind);
    public string SourceName => $"{Name}: nơi lưu";
    public string DateName => $"{Name}: ngày sao lưu gần nhất";
    public string AccessName => $"{Name}: đăng nhập tài khoản lưu bản sao";
    public string EvidenceName => $"{Name}: đã kiểm tra bản sao thế nào";

    public IReadOnlyList<Named<DataSource>> Sources { get; }
    public IReadOnlyList<Named<Answer>> Accesses => AccessChoices;
    public IReadOnlyList<Named<BackupEvidence>> Evidences => EvidenceChoices;

    public bool IsSelected
    {
        get => _session.DataItems.Any(i => i.Kind == _item.Kind);
        set
        {
            if (value == IsSelected) return;
            if (value) _session.SetDataItem(_item);
            else { _session.RemoveDataItem(_item.Kind); _item = new DataItem(_item.Kind); }
            _page.Changed();
        }
    }

    public Named<DataSource>? Source
    {
        get => Sources.FirstOrDefault(s => s.Value == _item.Source);
        set { if (value is not null && value.Value != _item.Source) Save(new DataItem(_item.Kind, value.Value)); }
    }

    public DateTimeOffset? Date
    {
        get => _item.LastBackup is { } d ? new DateTimeOffset(d.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
        set
        {
            DateOnly? date = value is { } v ? DateOnly.FromDateTime(v.Date) : null;
            if (date > DateOnly.FromDateTime(_page.Main.Now.Date)) date = null; // ngày trong tương lai là chọn nhầm
            Save(_item with { LastBackup = date });
        }
    }

    public Named<Answer>? Access
    {
        get => AccessChoices.First(a => a.Value == _item.AccountAccess);
        set { if (value is not null) Save(_item with { AccountAccess = value.Value }); }
    }

    public Named<BackupEvidence>? Evidence
    {
        get => EvidenceChoices.First(e => e.Value == _item.Evidence);
        set { if (value is not null) Save(_item with { Evidence = value.Value }); }
    }

    public bool HasCopy => _item.Source is { } s && DataSummary.GroupOf(s) is DataSourceGroup.Backup or DataSourceGroup.Synced;
    public bool NeedsAccount => _item.Source is { } s && DataSummary.NeedsAccount(s);

    private void Save(DataItem item)
    {
        // Combo box có thể báo lại giá trị cũ khi trang vừa mở hoặc vừa đóng. Không được coi đó là một thay đổi.
        if (item == _item || !IsSelected) return;
        _item = item;
        _session.SetDataItem(item);
        _page.Changed();
    }

    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed class UnresolvedRow(RecoverySession session, Question question, Action changed) : ObservableObject
{
    public string Text => Questions.Find(question).Text;
    public string CheckName => $"Đã kiểm tra, vẫn không rõ: {Text}";
    public bool IsAccepted
    {
        get => session.IsCheckedStillUnknown(question);
        set { session.MarkCheckedStillUnknown(question, value); OnPropertyChanged(); changed(); }
    }
}

/// <summary>Màn hình 05.</summary>
public sealed partial class DataPage : PageViewModel
{
    private readonly RecoverySession _session;

    public DataPage(MainViewModel main, RecoverySession session) : base(main)
    {
        _session = session;
        Rows = [.. Enum.GetValues<DataKind>().Select(k => new DataItemRow(this, session, k))];
        Unresolved = [.. Questions.All
            .Where(q => q.UnknownCanBeAccepted && q.Applies(session) && session.Get(q.Id) == Answer.Unknown)
            .Select(q => new UnresolvedRow(session, q.Id, Changed))];
    }

    public override string Title => "Kiểm tra dữ liệu";
    public override Page Section => Page.Data;
    public IReadOnlyList<DataItemRow> Rows { get; }
    public IReadOnlyList<UnresolvedRow> Unresolved { get; }
    public bool HasUnresolved => Unresolved.Count > 0;
    public DataSummary Summary => DataSummary.Build(_session);
    public bool HasSynced => Summary.Synced.Count > 0;
    public bool HasBackedUp => Summary.BackedUp.Count > 0;
    public bool HasOnlyOnDevice => Summary.OnlyOnDevice.Count > 0;
    public bool HasNotVerified => Summary.NotVerified.Count > 0;
    public bool HasSummary => HasSynced || HasBackedUp || HasOnlyOnDevice || HasNotVerified;
    public bool HasTimeLimit => Planner.Build(_session, Main.Now).HasTimeLimit;
    public DateTimeOffset MinDate => Main.Now.AddYears(-10);
    public DateTimeOffset MaxDate => Main.Now;

    public bool NoImportantData
    {
        get => _session.NoImportantData;
        set { if (value != _session.NoImportantData) { _session.SetNoImportantData(value); Changed(); } }
    }

    public bool KeepDataOnly
    {
        get => _session.KeepDataOnly;
        set { _session.SetKeepDataOnly(value); Changed(); }
    }

    public bool CanSeeLastResort => !_session.KeepDataOnly && !_session.WasErased;

    [RelayCommand]
    private void OpenLastResort()
    {
        _session.OpenEraseBranch();
        Main.Go(Page.Erase);
    }

    public void Changed()
    {
        foreach (var row in Rows) row.Refresh();
        OnPropertyChanged(string.Empty);
        Main.SessionChanged();
    }
}

public sealed record GuardRow(string Text, bool Met, string WhatToDo)
{
    public string State => Met ? "Đạt" : "Chưa đạt";
    public bool NotMet => !Met;
}

/// <summary>Nhánh riêng cho phương án cuối cùng. Trang này chỉ hiển thị, còn quyết định luôn thuộc về EraseGuard.</summary>
public sealed partial class ErasePage(MainViewModel main, RecoverySession session) : PageViewModel(main)
{
    private GuardResult Guard => EraseGuard.Check(session, Main.Now);
    private EraseGuide Guide => EraseGuard.GuideFor(session.Platform);

    public override string Title => "Phương án cuối cùng: xóa máy";
    public override Page Section => Page.Data;
    public IReadOnlyList<GuardRow> Conditions => [.. Guard.Conditions.Select(c => new GuardRow(c.Text, c.Met, c.WhatToDo))];
    public bool IsReady => Guard.ReadyToAcknowledge;
    public bool IsNotReady => !IsReady;
    public bool IsAllowed => Guard.Allowed;
    public DataSummary Summary => DataSummary.Build(session);
    public bool HasNotVerified => Summary.NotVerified.Count > 0;
    public string BackupAdvice => Summary.HasBackup
        ? (HasNotVerified ? "Bạn đã ghi nhận bản sao nhưng còn phần chưa xác minh. Hãy mở thử trên thiết bị khác trước khi xóa máy. " : "")
            + "Sau khi thiết lập lại máy, hãy khôi phục từ bản sao trước khi dùng máy như mới."
        : "Bạn chưa ghi nhận bản sao nào. Máy sẽ được thiết lập như mới và dữ liệu cũ trên máy sẽ mất.";
    public string GuideTitle => Guide.Title;
    public string GuideLink => Guide.LinkId;
    public string OpenText => $"Mở {Links.Find(Guide.LinkId)!.Title} ({Links.Find(Guide.LinkId)!.Domain})";
    public string CheckAfterwards => Guide.CheckAfterwards;

    public bool IsAcknowledged
    {
        get => session.EraseAcknowledged;
        set { session.AcknowledgeErase(value, Main.Now); OnPropertyChanged(string.Empty); }
    }
}

/// <summary>Màn hình 06. Mỗi phần là một xác nhận riêng, không tự điền thay chủ máy.</summary>
public sealed partial class ResultPage : PageViewModel
{
    private readonly RecoverySession _session;
    private readonly ChoiceGroup _signIn, _erase, _newCode, _original, _restored, _passwords;

    public ResultPage(MainViewModel main, RecoverySession session) : base(main)
    {
        _session = session;
        _signIn = Ask("Bạn đã vào màn hình chính và dùng được máy chưa?", r => r.SignIn, (r, v) => r with { SignIn = v },
            (SignInResult.SignedIn, "Đã vào được"), (SignInResult.StillLocked, "Chưa, máy vẫn khóa hoặc chưa kích hoạt"), (SignInResult.NotConfirmed, "Chưa rõ"));
        (EraseResult, string)[] erase = [(EraseResult.NotErased, "Không"), (EraseResult.Erased, "Có, đã xóa toàn bộ"), (EraseResult.NotConfirmed, "Chưa rõ")];
        if (session.Platform == Platform.Windows) erase = [erase[0], (EraseResult.ResetKeepingFiles, "Có, đặt lại PC bằng “Giữ tệp của tôi”"), erase[1], erase[2]];
        _erase = Ask("Máy có bị xóa hoặc đặt lại không?", r => r.Erase, (r, v) => r with { Erase = v }, erase);
        _newCode = Ask("Bạn đã đặt mã hoặc mật khẩu mới chưa?", r => r.NewCode, (r, v) => r with { NewCode = v },
            (NewCodeResult.Set, "Đã đặt"), (NewCodeResult.NotRequired, "Máy không yêu cầu"), (NewCodeResult.NotSetYet, "Chưa đặt"), (NewCodeResult.NotConfirmed, "Chưa rõ"));
        _original = Ask("Dữ liệu gốc trên máy còn mở được không?", r => r.OriginalData, (r, v) => r with { OriginalData = v },
            (DataResult.All, "Đã mở được mọi dữ liệu cần giữ"), (DataResult.Partial, "Chỉ mở được một phần"), (DataResult.NotChecked, "Chưa kiểm tra"));
        _restored = Ask("Dữ liệu phục hồi từ bản sao lưu thế nào?", r => r.RestoredData, (r, v) => r with { RestoredData = v },
            (DataResult.All, "Đã phục hồi đầy đủ"), (DataResult.Partial, "Phục hồi được một phần"), (DataResult.None, "Không phục hồi, thiết lập như mới"), (DataResult.NotChecked, "Chưa kiểm tra"));
        _passwords = Ask("Các mật khẩu lưu trong chuỗi khóa còn mở được không?", r => r.SavedPasswords, (r, v) => r with { SavedPasswords = v },
            (DataResult.All, "Còn đủ"), (DataResult.Partial, "Chỉ còn một phần"), (DataResult.None, "Không mở được"), (DataResult.NotChecked, "Chưa kiểm tra"));
        ChoiceGroup.Sync(Groups, RelevantGroups());
    }

    public override string Title => "Kết quả";
    public override Page Section => Page.Result;

    /// <summary>Chỉ gồm phần có nghĩa với câu trả lời hiện tại.</summary>
    public ObservableCollection<ChoiceGroup> Groups { get; } = [];

    private IReadOnlyList<ChoiceGroup> RelevantGroups()
    {
        List<ChoiceGroup> groups = [_signIn, _erase];
        if (_session.Result.SignIn != SignInResult.SignedIn) return groups;
        if (_session.Result.Erase == EraseResult.Erased) return [.. groups, _restored];
        groups.AddRange([_newCode, _original]);
        if (_session.Platform == Platform.Mac) groups.Add(_passwords);
        return groups;
    }

    public Outcome Outcome => Outcomes.Classify(_session.Result);
    public string OutcomeText => Outcomes.Title(Outcome);
    public IReadOnlyList<string> NextSteps => Outcomes.NextSteps(_session);
    public string GoalText => _session.Get(Question.Goal) switch
    {
        Answer.KeepOriginal => "Mục tiêu bạn chọn: vào lại máy và giữ dữ liệu gốc.",
        Answer.BackupIsFine => "Mục tiêu bạn chọn: vào lại máy, dùng bản sao lưu nếu cần.",
        Answer.AnyUsable => "Mục tiêu bạn chọn: dùng lại được máy, kể cả thiết lập như mới.",
        _ => "Bạn chưa chọn mục tiêu.",
    };
    public string DeviceText => "Thông tin do bạn khai báo, ứng dụng không đọc gì từ thiết bị: " + string.Join("; ",
        Questions.All.Where(q => _session.HasAnswer(q.Id) && q.Applies(_session) && q.Id != Question.Goal)
            .Select(q => $"{q.Text} {q.OptionsFor(_session).First(o => o.Value == _session.Get(q.Id)).Label}")) + ".";
    public IReadOnlyList<AttemptItem> Attempts => [.. _session.Attempts.Select(a => new AttemptItem(Main, a))];
    public bool HasAttempts => _session.Attempts.Count > 0;
    public IReadOnlyList<string> DataToCheck => [.. DataSummary.Build(_session).NotVerified, .. DataSummary.Build(_session).OnlyOnDevice.Select(n => $"{n}: chỉ có trên máy bị khóa.")];
    public bool HasDataToCheck => DataToCheck.Count > 0;

    private ChoiceGroup Ask<T>(string title, Func<ResultInfo, T> get, Func<ResultInfo, T, ResultInfo> with, params (T, string)[] options) where T : struct, Enum =>
        ChoiceGroup.For(title, () => get(_session.Result), v => { _session.SetResult(with(_session.Result, v)); Changed(); }, options);

    private void Changed()
    {
        ChoiceGroup.Sync(Groups, RelevantGroups());
        OnPropertyChanged(string.Empty);
        Main.SessionChanged();
    }
}
