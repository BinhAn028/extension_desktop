namespace DeviceRecovery.Core;

public sealed record Attempt(string RuleId, StepOutcome Outcome);

/// <summary>
/// Toàn bộ trạng thái của một phiên, chỉ nằm trong RAM. Lớp này không có và không được có đường ghi ra ngoài (NFR-01).
/// Đổi thiết bị nghĩa là tạo phiên mới, nên Platform không đổi được.
/// </summary>
public sealed class RecoverySession(Platform platform)
{
    private readonly Dictionary<Question, Answer> _answers = [];
    private readonly HashSet<Question> _checkedStillUnknown = [];
    private readonly List<Attempt> _attempts = [];
    private readonly Dictionary<DataKind, DataItem> _data = [];

    public Platform Platform { get; } = platform;
    public bool KeepDataOnly { get; private set; } = true;
    public bool EraseBranchOpened { get; private set; }
    public bool EraseAcknowledged { get; private set; }
    public bool DriveUnlocked { get; private set; }
    public bool NoImportantData { get; private set; }
    public DateTimeOffset? CodeChangedAt { get; private set; }
    public ResultInfo Result { get; private set; } = new();
    public IReadOnlyList<Attempt> Attempts => _attempts;
    public IReadOnlyCollection<DataItem> DataItems => _data.Values;

    /// <summary>Đã xóa hoặc đặt lại máy trong phiên này. Từ đây không đề xuất xóa thêm lần nữa.</summary>
    public bool WasErased => Result.Erase is EraseResult.Erased or EraseResult.ResetKeepingFiles;

    public Answer Get(Question question) => _answers.GetValueOrDefault(question, Answer.Unknown);
    public bool HasAnswer(Question question) => _answers.ContainsKey(question);
    public bool IsCheckedStillUnknown(Question question) => _checkedStillUnknown.Contains(question);

    /// <summary>
    /// Đã đi hết phương án mà chưa vào được máy. Dừng giữa chừng không tính là đã xem xét.
    /// Riêng BitLocker, làm hết các bước nghĩa là khóa đã mở được ổ, nên máy hỏi lại thì vẫn còn cách đó.
    /// </summary>
    public bool WasTried(string ruleId) => _attempts.Any(a => a.RuleId == ruleId
        && (a.Outcome == StepOutcome.OptionNotVisible || (a.Outcome == StepOutcome.Completed && ruleId != Rules.BitLockerKey.Id)));

    public void Set(Question question, Answer answer)
    {
        var definition = Questions.Find(question);
        if (!definition.Applies(this) || definition.OptionsFor(this).All(o => o.Value != answer))
            throw new ArgumentException($"{answer} không phải lựa chọn hợp lệ của {question}.");
        if (HasAnswer(question) && Get(question) == answer) return;

        _answers[question] = answer;
        _checkedStillUnknown.Remove(question);
        if (question == Question.CodeChange && answer != Answer.ChangedKnownTime) CodeChangedAt = null;
        RemoveAnswersThatNoLongerApply();
        InvalidateAcknowledgement();
    }

    public void SetCodeChangedAt(DateTimeOffset? value)
    {
        CodeChangedAt = value;
        InvalidateAcknowledgement();
    }

    /// <summary>Chủ máy đã tìm hiểu nhưng vẫn không biết. Không dùng được cho câu mà thiếu nó thì không thể đi tiếp an toàn.</summary>
    public void MarkCheckedStillUnknown(Question question, bool value)
    {
        if (value && Questions.Find(question).UnknownCanBeAccepted && Get(question) == Answer.Unknown)
            _checkedStillUnknown.Add(question);
        else
            _checkedStillUnknown.Remove(question);
        InvalidateAcknowledgement();
    }

    public void SetKeepDataOnly(bool value)
    {
        KeepDataOnly = value;
        if (value) EraseBranchOpened = false;
        InvalidateAcknowledgement();
    }

    public bool OpenEraseBranch()
    {
        EraseBranchOpened = !KeepDataOnly;
        return EraseBranchOpened;
    }

    /// <summary>Chỉ nhận xác nhận khi mọi điều kiện khác ở mục 6.1 đã đạt.</summary>
    public bool AcknowledgeErase(bool value, DateTimeOffset now)
    {
        EraseAcknowledged = value && EraseGuard.Check(this, now).ReadyToAcknowledge;
        return EraseAcknowledged;
    }

    public void SetDataItem(DataItem item)
    {
        _data[item.Kind] = item;
        NoImportantData = false;
        InvalidateAcknowledgement();
    }

    public void RemoveDataItem(DataKind kind)
    {
        _data.Remove(kind);
        InvalidateAcknowledgement();
    }

    public void SetNoImportantData(bool value)
    {
        NoImportantData = value;
        if (value) _data.Clear();
        InvalidateAcknowledgement();
    }

    public void SetResult(ResultInfo result)
    {
        Result = result;
        InvalidateAcknowledgement();
    }

    public void Record(string ruleId, StepOutcome outcome)
    {
        InvalidateAcknowledgement();
        if (outcome == StepOutcome.RateLimited)
        {
            // Chưa phải thất bại: phương án tạm dừng và dùng lại được sau khi hết thời gian chờ.
            if (Questions.Find(Question.Waiting).Applies(this)) Set(Question.Waiting, Answer.Yes);
            return;
        }
        _attempts.RemoveAll(a => a.RuleId == ruleId);
        _attempts.Add(new Attempt(ruleId, outcome));

        if (ruleId == Rules.BitLockerKey.Id && outcome == StepOutcome.Completed)
        {
            // WIN-04: mở được ổ đĩa chưa phải là đăng nhập, phải hỏi lại đang ở màn hình nào.
            DriveUnlocked = true;
            _answers.Remove(Question.Screen);
            RemoveAnswersThatNoLongerApply();
        }
    }

    /// <summary>Chủ máy chủ động muốn xem lại. Ứng dụng không bao giờ tự gọi.</summary>
    public void Reopen(string ruleId)
    {
        _attempts.RemoveAll(a => a.RuleId == ruleId);
        InvalidateAcknowledgement();
    }

    private void InvalidateAcknowledgement() => EraseAcknowledged = false;

    private void RemoveAnswersThatNoLongerApply()
    {
        // Theo thứ tự khai báo, câu phụ thuộc luôn đứng sau câu nó phụ thuộc.
        foreach (var definition in Questions.All)
        {
            var valid = definition.Applies(this)
                && (!HasAnswer(definition.Id) || definition.OptionsFor(this).Any(o => o.Value == Get(definition.Id)));
            if (valid) continue;
            _answers.Remove(definition.Id);
            _checkedStillUnknown.Remove(definition.Id);
            if (definition.Id == Question.CodeChange) CodeChangedAt = null;
        }
    }
}
