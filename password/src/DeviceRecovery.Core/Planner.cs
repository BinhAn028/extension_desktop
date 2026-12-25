namespace DeviceRecovery.Core;

/// <summary>Một điều kiện của phương án. State chỉ nhận Yes, No hoặc Unknown.</summary>
public sealed record Condition(string Text, Answer State, string WhyNot);

public sealed record Proposal(
    Rule Rule, RiskLabel Label, string Reason, IReadOnlyList<Condition> Conditions,
    DateTimeOffset? Deadline, bool Paused, IReadOnlyList<Step> Steps, bool TimeLimited = false);

public sealed record Rejection(Rule Rule, IReadOnlyList<string> Reasons);

/// <param name="Missing">Câu còn thiếu có thể làm đổi quyết định.</param>
/// <param name="MustStop">Luồng khóa màn hình dừng ở đây: máy của tổ chức, sai loại mã, hoặc cần xác minh quyền sở hữu.</param>
public sealed record Plan(
    IReadOnlyList<Proposal> Active, IReadOnlyList<Rejection> Rejected, IReadOnlyList<Question> Missing,
    DateTimeOffset? Deadline, bool MustStop)
{
    public bool HasTimeLimit => Active.Any(p => p.TimeLimited);
}

/// <summary>Chọn và xếp phương án theo mục 3 SRS. Hàm thuần: cùng phiên và cùng thời điểm luôn cho cùng kết quả.</summary>
public static class Planner
{
    public static readonly TimeSpan OldCodeLifetime = TimeSpan.FromHours(72);

    public static Plan Build(RecoverySession session, DateTimeOffset now)
    {
        if (StopRule(session) is { } stop)
        {
            var label = stop.Id == Rules.WindowsCheckBackup.Id ? RiskLabel.NeedsMoreChecking : RiskLabel.NeedsOwnerOrAdmin;
            return new Plan([new Proposal(stop, label, "Phải xử lý việc này trước. Các cách mở khóa màn hình không áp dụng.", [], null, false, stop.Steps(session))],
                [], [], null, MustStop: true);
        }

        var builder = new Builder(session, now);
        if (session.Get(Question.Screen) == Answer.Unknown)
        {
            builder.Add(Rules.IdentifyScreen, RiskLabel.NeedsMoreChecking, "Mỗi loại mã có cách xử lý khác nhau, nên cần biết đúng màn hình trước.");
        }
        else
        {
            if (session.Get(Question.Waiting) == Answer.Yes)
                builder.Add(Rules.WaitItOut, RiskLabel.NeedsMoreChecking, "Bạn cho biết máy đang bắt chờ.");
            if (session.Get(Question.OtherAccess) == Answer.Yes)
                builder.Add(Rules.BackUpWhileOpen, RiskLabel.CanTryWithoutErasing, "Bạn vẫn vào được máy, nên sao lưu là việc cần làm trước.");

            switch (session.Platform)
            {
                case Platform.IPhone: IPhone(builder); break;
                case Platform.Android: Android(builder); break;
                case Platform.Windows: Windows(builder); break;
                default: Mac(builder); break;
            }
        }
        return builder.ToPlan();
    }

    private static Rule? StopRule(RecoverySession s)
    {
        if (s.Get(Question.Managed) == Answer.Organization || s.Get(Question.AccountType) == Answer.WorkSchoolAccount) return Rules.Managed;
        if (s.WasErased || s.Get(Question.Screen) is Answer.ActivationLock or Answer.GoogleVerification)
        {
            return s.Platform switch
            {
                Platform.IPhone => Rules.IosActivationLock,
                Platform.Android => Rules.AndroidAccountCheck,
                Platform.Mac => Rules.MacActivationLock,
                _ => Rules.WindowsCheckBackup,
            };
        }
        return Questions.IsOutOfScope(s.Get(Question.Screen)) ? Rules.OutOfScope : null;
    }

    private static void IPhone(Builder b)
    {
        OldCode(b, Rules.IosPreviousPasscode, Rules.IosCheckPrevious,
            b.Is(Question.IosVersion, Answer.Ios17Plus, "iPhone chạy iOS 17 trở lên", "iPhone chạy iOS cũ hơn 17."));
        b.AddIfNothingLeft(Rules.IosCheckBackup);
    }

    private static void Android(Builder b)
    {
        var s = b.Session;
        if (s.Get(Question.Brand) == Answer.Samsung && s.Get(Question.OneUi) != Answer.Unknown)
        {
            OldCode(b, Rules.GalaxyPreviousLock, null,
                b.Is(Question.OneUi, Answer.OneUi61Plus, "Galaxy chạy One UI 6.1 trở lên", "Galaxy chạy One UI cũ hơn 6.1."));
        }
        else
        {
            if (s.Get(Question.Brand) is not (Answer.Samsung or Answer.Unknown))
                b.Reject(Rules.GalaxyPreviousLock, "Máy không phải Samsung Galaxy, nên không áp dụng quy tắc 72 giờ của Samsung.");
            // Galaxy chưa rõ One UI thì mã cũ vẫn có thể dùng được, nên phải báo hạn như iPhone (mục 3.1, bước 3).
            var (within, deadline) = OldCodeWindow(b);
            var mayExpire = s.Get(Question.Brand) == Answer.Samsung && within != Answer.No
                && s.Get(Question.RemembersOldCode) != Answer.No && s.Get(Question.OldCodeRemoved) != Answer.Yes;
            b.Add(Rules.AndroidCheckModel, RiskLabel.NeedsMoreChecking, s.Get(Question.Brand) switch
            {
                Answer.Samsung => "Chưa rõ máy có One UI 6.1 trở lên không.",
                Answer.Unknown => "Chưa rõ máy của hãng nào.",
                _ => "Mỗi hãng Android có cách hỗ trợ riêng, cần đối chiếu đúng dòng máy.",
            }, deadline: mayExpire ? deadline : null, timeLimited: mayExpire);
        }
        b.AddIfNothingLeft(Rules.AndroidCheckBackup);
    }

    /// <summary>Còn trong 72 giờ không, kèm hạn ước tính nếu biết lúc đổi mã.</summary>
    private static (Answer Within, DateTimeOffset? Deadline) OldCodeWindow(Builder b)
    {
        var s = b.Session;
        if (s.Get(Question.CodeChange) == Answer.NotRecently) return (Answer.No, null);
        if (s.Get(Question.CodeChange) != Answer.ChangedKnownTime || s.CodeChangedAt is not { } changed || changed > b.Now) return (Answer.Unknown, null);
        return b.Now < changed + OldCodeLifetime ? (Answer.Yes, changed + OldCodeLifetime) : (Answer.No, null);
    }

    /// <summary>Dùng mã cũ trong 72 giờ, chung cho iPhone và Galaxy. Hạn thật do thiết bị quyết định.</summary>
    private static void OldCode(Builder b, Rule rule, Rule? checkRule, Condition version)
    {
        var s = b.Session;
        var (within, deadline) = OldCodeWindow(b);
        Condition[] conditions =
        [
            version,
            new("Đổi mã chưa đủ 72 giờ", within, "Đã quá 72 giờ kể từ khi đổi mã, hoặc không đổi mã gần đây."),
            b.Is(Question.RemembersOldCode, Answer.Yes, "Bạn còn nhớ mã trước đó", "Bạn không nhớ mã trước đó."),
            b.Is(Question.OldCodeRemoved, Answer.No, "Mã trước đó chưa bị xóa hoặc làm hết hạn", "Mã trước đó đã bị xóa hoặc làm hết hạn."),
        ];
        var state = AllOf(conditions);
        // iPhone: chưa đủ thông tin, hoặc đã thử mà không thấy tùy chọn, thì chuyển sang bước kiểm tra riêng (IOS-02).
        if (checkRule is not null && (state == Answer.Unknown || (state == Answer.Yes && s.WasTried(rule.Id))))
            b.Offer(checkRule, conditions, Answer.Unknown, deadline);
        else
            b.Offer(rule, conditions, state, deadline);
    }

    private static void Windows(Builder b)
    {
        var s = b.Session;
        var account = s.Get(Question.AccountType);
        var onPin = s.Get(Question.Screen) == Answer.WindowsPin;

        if (s.Get(Question.Screen) == Answer.BitLocker)
        {
            b.OfferAll(Rules.BitLockerKey, b.Is(Question.RecoveryKey, Answer.Yes, "Có khóa khôi phục BitLocker khớp với ID trên màn hình", "Bạn đã tìm hết mà không có khóa khôi phục."));
        }
        else
        {
            var password = b.Is(Question.KnowsPassword, Answer.Yes, "Bạn còn nhớ mật khẩu tài khoản", "Bạn không nhớ mật khẩu tài khoản.");
            var canVerify = b.Is(Question.CanVerifyAccount, Answer.Yes, "Đăng nhập được tài khoản Microsoft để xác minh", "Bạn không đăng nhập được tài khoản Microsoft.");
            var isMicrosoft = b.Is(Question.AccountType, Answer.MicrosoftAccount, "Đăng nhập bằng tài khoản Microsoft", "Tùy chọn này không dành cho tài khoản cục bộ.");

            if (onPin)
                b.OfferAll(Rules.WindowsForgotPin, isMicrosoft, b.Is(Question.ForgotPinVisible, Answer.Yes, "Có dòng “Tôi quên mã PIN” trên màn hình", "Không thấy dòng “Tôi quên mã PIN”."), canVerify);

            if (account == Answer.LocalAccount)
            {
                if (onPin) b.OfferAll(Rules.WindowsLocalPassword, password);
            }
            else
            {
                // Quên mật khẩu tài khoản Microsoft vẫn đặt lại được trên trang của Microsoft, nên chỉ cần một trong hai.
                if (onPin) b.OfferAny(Rules.WindowsOtherSignIn, password, canVerify);
                else b.OfferAll(Rules.WindowsOtherSignIn, canVerify);
            }

            // Còn mật khẩu thì chưa cần đặt lại mật khẩu, trừ khi đã thử mà không vào được.
            var passwordMayWork = onPin && s.Get(Question.KnowsPassword) == Answer.Yes
                && !s.WasTried(Rules.WindowsLocalPassword.Id) && !s.WasTried(Rules.WindowsOtherSignIn.Id);
            if (account != Answer.MicrosoftAccount && !passwordMayWork)
            {
                b.OfferAny(Rules.WindowsLocalRecovery,
                    b.Is(Question.SecurityQuestions, Answer.Yes, "Có câu hỏi bảo mật hoặc đĩa đặt lại mật khẩu", "Không có câu hỏi bảo mật hoặc đĩa đặt lại mật khẩu."),
                    b.Is(Question.OtherAdmin, Answer.Yes, "Có quản trị viên khác trên máy", "Không có quản trị viên khác trên máy."));
            }
        }
        b.AddIfNothingLeft(Rules.WindowsCheckBackup);
    }

    private static void Mac(Builder b)
    {
        var s = b.Session;
        var screen = s.Get(Question.Screen);
        if (screen == Answer.KeychainPrompt)
        {
            b.Add(Rules.MacNewKeychain, RiskLabel.MayLosePartOfData, "macOS đang hỏi về chuỗi khóa. Cần biết phần có thể mất trước khi đồng ý.");
        }
        else
        {
            var key = b.Is(Question.RecoveryKey, Answer.Yes, "Có khóa khôi phục FileVault", "Bạn đã tìm hết mà không có khóa khôi phục.");
            if (screen == Answer.FileVault) b.OfferAll(Rules.FileVaultKey, key);

            // Theo Apple, khi không tìm được khóa FileVault thì chuyển sang các tùy chọn đặt lại trong chế độ Khôi phục.
            if (screen == Answer.MacLogin || key.State == Answer.No || s.WasTried(Rules.FileVaultKey.Id))
            {
                List<Condition> ways =
                [
                    b.Is(Question.CanVerifyAccount, Answer.Yes, "Đăng nhập được Tài khoản Apple", "Bạn không đăng nhập được Tài khoản Apple."),
                    b.Is(Question.OtherAdmin, Answer.Yes, "Có quản trị viên khác trên máy", "Không có quản trị viên khác trên máy."),
                ];
                if (screen == Answer.MacLogin) ways.Add(key);
                b.OfferAny(Rules.MacResetPassword, [.. ways]);
            }
        }
        b.AddIfNothingLeft(Rules.MacCheckBackup);
    }

    private static Answer AllOf(IEnumerable<Condition> conditions)
    {
        var states = conditions.Select(c => c.State).ToList();
        return states.Contains(Answer.No) ? Answer.No : states.Contains(Answer.Unknown) ? Answer.Unknown : Answer.Yes;
    }

    private static Answer AnyOf(IEnumerable<Condition> conditions)
    {
        var states = conditions.Select(c => c.State).ToList();
        return states.Contains(Answer.Yes) ? Answer.Yes : states.Contains(Answer.Unknown) ? Answer.Unknown : Answer.No;
    }

    private sealed class Builder(RecoverySession session, DateTimeOffset now)
    {
        private readonly List<Proposal> _active = [];
        private readonly List<Rejection> _rejected = [];

        public RecoverySession Session => session;
        public DateTimeOffset Now => now;

        public Condition Is(Question question, Answer wanted, string text, string whyNot)
        {
            var given = session.Get(question);
            return new Condition(text, given == wanted ? Answer.Yes : given == Answer.Unknown ? Answer.Unknown : Answer.No, whyNot);
        }

        public void OfferAll(Rule rule, params Condition[] conditions) => Offer(rule, conditions, AllOf(conditions), null);
        public void OfferAny(Rule rule, params Condition[] conditions) => Offer(rule, conditions, AnyOf(conditions), null);

        public void Offer(Rule rule, IReadOnlyList<Condition> conditions, Answer state, DateTimeOffset? deadline)
        {
            if (session.WasTried(rule.Id)) return;
            if (state == Answer.No)
            {
                Reject(rule, [.. conditions.Where(c => c.State == Answer.No).Select(c => c.WhyNot)]);
                return;
            }
            var unclear = conditions.Where(c => c.State == Answer.Unknown).Select(c => c.Text).ToList();
            Add(rule,
                state == Answer.Yes ? RiskLabel.CanTryWithoutErasing : RiskLabel.NeedsMoreChecking,
                state == Answer.Yes ? "Các điều kiện đã biết đều phù hợp."
                    : unclear.Count > 0 ? $"Cần kiểm tra thêm: {string.Join("; ", unclear)}."
                    : "Đủ điều kiện nhưng máy không hiện tùy chọn. Cần kiểm tra lại trên máy.",
                conditions, deadline);
        }

        public void Add(Rule rule, RiskLabel label, string reason, IReadOnlyList<Condition>? conditions = null, DateTimeOffset? deadline = null, bool timeLimited = false)
        {
            if (!rule.AssessmentOnly && session.WasTried(rule.Id)) return;
            var paused = rule.EntersCode && session.Get(Question.Waiting) == Answer.Yes;
            _active.Add(new Proposal(rule, label,
                paused ? "Tạm dừng vì máy đang bắt chờ. " + reason : reason,
                conditions ?? [], deadline, paused, paused ? [] : rule.Steps(session), timeLimited || rule.TimeLimited));
        }

        public void Reject(Rule rule, params string[] reasons) => _rejected.Add(new Rejection(rule, reasons));

        public void AddIfNothingLeft(Rule rule)
        {
            if (_active.All(p => p.Rule.AssessmentOnly))
                Add(rule, RiskLabel.NeedsMoreChecking, "Không còn cách nào đã biết để mở khóa mà giữ được dữ liệu. Hãy kiểm tra dữ liệu và liên hệ hãng trước khi quyết định.");
        }

        public Plan ToPlan()
        {
            var ordered = _active
                .OrderBy(p => p.Rule == Rules.WaitItOut ? 0 : p.Rule == Rules.BackUpWhileOpen ? 1 : 2)
                .ThenBy(p => p.Label == RiskLabel.MayLosePartOfData)
                .ThenBy(p => !p.TimeLimited)
                .ThenBy(p => p.Deadline ?? DateTimeOffset.MaxValue)
                .ThenBy(p => p.Label)
                .ThenBy(p => p.Steps.Count)
                .ToList();
            return new Plan(ordered, _rejected, Questions.Unresolved(session), ordered.Min(p => p.Deadline), MustStop: false);
        }
    }
}
