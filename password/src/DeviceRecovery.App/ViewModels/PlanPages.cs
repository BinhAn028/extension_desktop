using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceRecovery.Core;

namespace DeviceRecovery.App.ViewModels;

public sealed record SourceItem(string Title, string? LinkId, string Note)
{
    public bool CanOpen => LinkId is not null;

    /// <summary>Luôn nêu nguồn, nhưng trang có bước xóa máy thì không có nút mở ở đây.</summary>
    public static SourceItem From(string id)
    {
        var link = Links.Find(id)!;
        return link.Kind == LinkKind.Erase
            ? new($"{link.Title} ({link.Domain})", null, "Trang này có hướng dẫn xóa máy, nên chỉ mở được ở phần Phương án cuối cùng.")
            : new($"Mở {link.Title} ({link.Domain})", link.Id, "");
    }
}

/// <summary>Đủ các mục mà FR-04 yêu cầu cho mỗi đề xuất.</summary>
public sealed partial class ProposalItem(MainViewModel main, Proposal proposal)
{
    public Rule Rule => proposal.Rule;
    public string LabelText => LabelName(proposal.Label);
    public bool IsRisky => proposal.Label == RiskLabel.MayLosePartOfData;
    public string Reason => proposal.Reason;
    public string? DeadlineText => proposal.Deadline is { } deadline ? main.DeadlineTime(deadline) : null;
    public bool HasDeadline => proposal.Deadline is not null;
    public bool CanOpen => !proposal.Paused;
    public string OpenName => $"Xem từng bước: {Rule.Title}";
    public string Where => string.Join("; ", Rule.Steps(main.Session!).Select(s => s.Where).Distinct());
    public IReadOnlyList<string> Conditions { get; } = [.. proposal.Conditions.Select(c => $"{(c.State == Answer.Yes ? "Đạt" : c.State == Answer.No ? "Không đạt" : "Chưa rõ")}: {c.Text}")];
    public bool HasConditions => Conditions.Count > 0;
    public IReadOnlyList<SourceItem> Sources { get; } = [.. proposal.Rule.SourceIds.Select(SourceItem.From)];
    public string RuleInfo => $"Quy tắc {Rule.Id}, phiên bản {Rule.Version}, rà soát ngày {Rule.ReviewedOn:dd/MM/yyyy}. Phạm vi: {Rule.Scope}. Không áp dụng khi: {Rule.Exclusions}. {Rule.EvidenceLabel}";

    [RelayCommand]
    private void Open() => main.OpenGuide(Rule.Id);

    public static string LabelName(RiskLabel label) => label switch
    {
        RiskLabel.CanTryWithoutErasing => "Có thể thử mà không xóa máy",
        RiskLabel.NeedsMoreChecking => "Cần kiểm tra thêm",
        RiskLabel.NeedsOwnerOrAdmin => "Cần chủ máy hoặc quản trị viên xác minh",
        _ => "Có nguy cơ mất một phần dữ liệu",
    };
}

public sealed record RejectedItem(string Title, string Reasons);

public sealed partial class AttemptItem(MainViewModel main, Attempt attempt)
{
    public string Text => $"{Rules.Find(attempt.RuleId).Title}: {OutcomeName(attempt.Outcome)}";
    public string ReopenName => $"Xem lại: {Rules.Find(attempt.RuleId).Title}";

    [RelayCommand]
    private void Reopen()
    {
        main.Session?.Reopen(attempt.RuleId);
        main.Go(Page.Plans);
    }

    private static string OutcomeName(StepOutcome outcome) => outcome switch
    {
        StepOutcome.Completed => "đã làm hết các bước",
        StepOutcome.OptionNotVisible => "không thấy tùy chọn",
        StepOutcome.SignedIn => "bạn báo đã vào được máy",
        _ => "đã dừng giữa chừng",
    };
}

/// <summary>Màn hình 03.</summary>
public sealed partial class PlansPage : PageViewModel
{
    private readonly RecoverySession _session;
    private Plan _plan;

    public PlansPage(MainViewModel main, RecoverySession session) : base(main)
    {
        _session = session;
        _plan = Planner.Build(session, main.Now);
    }

    public override string Title => "Phương án khôi phục";
    public override Page Section => Page.Plans;
    public Plan Plan => _plan;
    public IReadOnlyList<ProposalItem> Proposals => [.. _plan.Active.Select(p => new ProposalItem(Main, p))];
    public IReadOnlyList<RejectedItem> Rejected => [.. _plan.Rejected.Select(r => new RejectedItem(r.Rule.Title, string.Join(" ", r.Reasons)))];
    public bool HasRejected => _plan.Rejected.Count > 0;
    public IReadOnlyList<AttemptItem> Attempts => [.. _session.Attempts.Select(a => new AttemptItem(Main, a))];
    public bool HasAttempts => _session.Attempts.Count > 0;
    public IReadOnlyList<string> Missing => [.. _plan.Missing.Select(q => Questions.Find(q).Text)];
    public bool HasMissing => _plan.Missing.Count > 0;

    /// <summary>WIN-04.</summary>
    public bool DriveJustUnlocked => _session.DriveUnlocked && !_session.HasAnswer(Question.Screen);

    /// <summary>Luôn nằm trên danh sách, để không ai mất hạn 72 giờ vì mải tìm bản sao lưu.</summary>
    public bool HasTimeLimit => _plan.HasTimeLimit;
    public string TimeLimitText => _plan.Deadline is { } deadline
        ? $"Có cách chỉ dùng được trong 72 giờ sau khi đổi mã. {Main.DeadlineText(deadline)}"
        : "Có cách chỉ dùng được trong 72 giờ sau khi đổi mã. Kiểm tra cách này trước khi tìm bản sao lưu.";

    public void RefreshIfChanged()
    {
        var latest = Planner.Build(_session, Main.Now);
        var changed = !latest.Active.Select(p => (p.Rule.Id, p.Label, p.Paused, p.TimeLimited)).SequenceEqual(_plan.Active.Select(p => (p.Rule.Id, p.Label, p.Paused, p.TimeLimited)));
        _plan = latest;
        if (changed) OnPropertyChanged(string.Empty);
        else OnPropertyChanged(nameof(TimeLimitText));
    }
}

/// <summary>Màn hình 04. Mỗi lần một bước, và mỗi bước đều có đủ năm lựa chọn của FR-05.</summary>
public sealed partial class GuidePage : PageViewModel
{
    private readonly RecoverySession _session;
    private readonly Proposal _proposal;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLastQuestion), nameof(IsStep), nameof(Step), nameof(StepNumber), nameof(HasLink), nameof(LinkText), nameof(HasWarning), nameof(WarningText))]
    private int _index;

    public GuidePage(MainViewModel main, RecoverySession session, Proposal proposal) : base(main)
    {
        _session = session;
        _proposal = proposal;
    }

    public override string Title => _proposal.Rule.Title;
    public override Page Section => Page.Plans;
    public Rule Rule => _proposal.Rule;
    public string? DeadlineText => _proposal.Deadline is { } deadline ? Main.DeadlineText(deadline) : null;
    public bool HasDeadline => _proposal.Deadline is not null;

    public bool IsLastQuestion => Index >= _proposal.Steps.Count;
    public bool IsStep => !IsLastQuestion;
    public Step Step => _proposal.Steps[Math.Min(Index, _proposal.Steps.Count - 1)];
    public string StepNumber => IsLastQuestion ? "Đã hết các bước" : $"Bước {Index + 1} trên {_proposal.Steps.Count}";
    public bool HasLink => IsStep && Step.LinkId is not null;
    public string LinkText => Step.LinkId is { } id ? $"Mở {Links.Find(id)!.Title} ({Links.Find(id)!.Domain})" : "";
    public bool HasWarning => IsStep && Step.Warning is not null;
    public string WarningText => $"Cảnh báo: {Step.Warning}";

    private bool IsBitLocker => Rule.Id == Rules.BitLockerKey.Id;
    public string FinishQuestion => IsBitLocker ? "Ổ đĩa đã mở chưa?" : Rule.AssessmentOnly || Rule.Id == Rules.BackUpWhileOpen.Id ? "Bạn đã làm xong phần này chưa?" : "Bạn đã vào được máy chưa?";
    public string FinishText => IsBitLocker ? "Đã mở, máy đang hỏi đăng nhập Windows"
        : Rule.AssessmentOnly || Rule.Id == Rules.BackUpWhileOpen.Id ? "Xong, xem bước tiếp theo"
        : "Chưa vào được, xem cách khác";

    [RelayCommand]
    private void Done()
    {
        if (LeaveIfNoLongerAvailable()) return;
        Index++;
    }

    [RelayCommand]
    private void PreviousStep()
    {
        if (Index > 0) Index--;
        else Main.Go(Page.Plans);
    }

    [RelayCommand]
    private void Finish()
    {
        _session.Record(Rule.Id, StepOutcome.Completed);
        if (IsBitLocker)
            Main.Go(Page.Classify, "Ổ đĩa đã mở nhưng bạn chưa đăng nhập Windows. Hãy chọn màn hình đang hiện trên máy.");
        else if (Rule == Rules.IosCheckBackup || Rule == Rules.AndroidCheckBackup || Rule == Rules.WindowsCheckBackup || Rule == Rules.MacCheckBackup)
            Main.Go(_session.WasErased ? Page.Result : Page.Data);
        else
            Main.Go(Page.Plans);
    }

    [RelayCommand]
    private void NotVisible()
    {
        _session.Record(Rule.Id, StepOutcome.OptionNotVisible);
        Main.Go(Page.Plans, "Đã ghi nhận bạn không thấy tùy chọn này. Danh sách phương án đã được cập nhật.");
    }

    [RelayCommand]
    private void RateLimited()
    {
        _session.Record(Rule.Id, StepOutcome.RateLimited);
        Main.Go(Page.Plans, "Máy đang bắt chờ. Đừng nhập thêm mã cho đến khi hết thời gian máy hiển thị.");
    }

    [RelayCommand]
    private void SignedIn()
    {
        if (IsBitLocker)
        {
            // Mở được ổ đĩa rất dễ nhầm với đăng nhập, nên phải xác nhận riêng ở màn hình kết quả.
            Main.Go(Page.Result, "Mở ổ đĩa BitLocker chưa phải là đăng nhập. Chỉ chọn “Đã vào được” khi bạn đã thấy màn hình chính Windows.");
            return;
        }
        _session.Record(Rule.Id, StepOutcome.SignedIn);
        _session.SetResult(_session.Result with { SignIn = SignInResult.SignedIn });
        Main.Go(Page.Result);
    }

    [RelayCommand]
    private void Stop()
    {
        _session.Record(Rule.Id, StepOutcome.Stopped);
        Main.Go(Page.Result);
    }

    /// <returns>true nếu đã rời trang này.</returns>
    public bool LeaveIfNoLongerAvailable()
    {
        OnPropertyChanged(nameof(DeadlineText));
        if (Planner.Build(_session, Main.Now).Active.Any(p => p.Rule.Id == Rule.Id && !p.Paused)) return false;
        if (Index > 0)
        {
            // Hạn chỉ là ước tính, và chủ máy có thể vừa mở được máy. Đóng hướng dẫn lúc này sẽ làm mất bước đặt mã mới.
            Main.Notice = "Đã quá hạn 72 giờ ước tính. Nếu máy đã mở, hãy làm tiếp để đặt mã mới. Nếu chưa, chọn “Không thấy tùy chọn”.";
            return false;
        }
        Main.Go(Page.Plans, "Cách này không còn dùng được, có thể vì đã quá 72 giờ. Danh sách phương án đã được cập nhật.");
        return true;
    }
}
