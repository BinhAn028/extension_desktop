using DeviceRecovery.Core;
using Xunit;
using static DeviceRecovery.Core.Answer;

namespace DeviceRecovery.Tests;

/// <summary>Kịch bản nghiệm thu ở mục 9 SRS cho phần quy tắc. Dữ liệu đều là giả lập.</summary>
public class CoreTests
{
    internal static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.FromHours(7));

    internal static RecoverySession Session(Platform platform, params (Question, Answer)[] answers)
    {
        var s = new RecoverySession(platform);
        s.Set(Question.Managed, Personal);
        foreach (var (q, a) in answers) s.Set(q, a);
        return s;
    }

    private static RecoverySession IPhoneWithOldCode(double hoursAgo)
    {
        var s = Session(Platform.IPhone, (Question.IosVersion, Ios17Plus), (Question.Screen, ScreenLock),
            (Question.CodeChange, ChangedKnownTime), (Question.RemembersOldCode, Yes), (Question.OldCodeRemoved, No));
        s.SetCodeChangedAt(Now.AddHours(-hoursAgo));
        return s;
    }

    /// <summary>Đã hết cách giữ dữ liệu, tài khoản sẵn sàng, không có bản sao lưu.</summary>
    internal static RecoverySession Exhausted(Platform platform)
    {
        var s = platform switch
        {
            Platform.IPhone => Session(platform, (Question.IosVersion, IosBelow17), (Question.Screen, ScreenLock)),
            Platform.Android => Session(platform, (Question.Brand, Samsung), (Question.OneUi, OneUiBelow61), (Question.Screen, ScreenLock)),
            Platform.Windows => Session(platform, (Question.Screen, BitLocker), (Question.RecoveryKey, No)),
            _ => Session(platform, (Question.Screen, MacLogin), (Question.OtherAdmin, No), (Question.RecoveryKey, No)),
        };
        s.Set(Question.Waiting, No);
        s.Set(Question.OtherAccess, No);
        // Mac: có tài khoản nhưng đã thử đặt lại mật khẩu mà không được.
        s.Set(Question.CanVerifyAccount, Yes);
        if (platform == Platform.Mac) s.Record("MAC-01", StepOutcome.OptionNotVisible);
        s.SetDataItem(new DataItem(DataKind.Photos, DataSource.OnlyOnDevice));
        return s;
    }

    private static string[] ActiveIds(RecoverySession s) => [.. Planner.Build(s, Now).Active.Select(p => p.Rule.Id)];

    [Fact]
    public void AC01_iPhone_changed_71h_ago_offers_old_passcode_first_with_deadline()
    {
        var plan = Planner.Build(IPhoneWithOldCode(71), Now);
        Assert.Equal("IOS-01", plan.Active[0].Rule.Id);
        Assert.Equal(RiskLabel.CanTryWithoutErasing, plan.Active[0].Label);
        Assert.Equal(Now.AddHours(1), plan.Active[0].Deadline);
        Assert.Equal(Now.AddHours(1), plan.Deadline);
    }

    [Fact]
    public void AC02_iPhone_at_72h_or_with_removed_code_does_not_offer_old_passcode()
    {
        var removed = IPhoneWithOldCode(1);
        removed.Set(Question.OldCodeRemoved, Yes);
        foreach (var s in new[] { IPhoneWithOldCode(72), removed })
        {
            var plan = Planner.Build(s, Now);
            Assert.DoesNotContain(plan.Active, p => p.Rule.Id is "IOS-01" or "IOS-02");
            Assert.NotEmpty(Assert.Single(plan.Rejected, r => r.Rule.Id == "IOS-01").Reasons);
            Assert.Contains(plan.Active, p => p.Rule.Id == "IOS-03");
            Assert.Null(plan.Deadline);
        }
        // Thời điểm nằm ở tương lai là nhập nhầm, không được coi là đủ điều kiện.
        Assert.DoesNotContain("IOS-01", ActiveIds(IPhoneWithOldCode(-5)));
        Assert.Contains("IOS-02", ActiveIds(IPhoneWithOldCode(-5)));
    }

    [Fact]
    public void AC03_Galaxy_OneUi61_changed_yesterday_offers_previous_lock()
    {
        var s = Session(Platform.Android, (Question.Brand, Samsung), (Question.OneUi, OneUi61Plus), (Question.Screen, ScreenLock),
            (Question.CodeChange, ChangedKnownTime), (Question.RemembersOldCode, Yes), (Question.OldCodeRemoved, No));
        s.SetCodeChangedAt(Now.AddDays(-1));
        var first = Planner.Build(s, Now).Active[0];
        Assert.Equal(("AND-01", RiskLabel.CanTryWithoutErasing), (first.Rule.Id, first.Label));

        // Máy đang khóa thì khó biết One UI nào. Vẫn phải báo hạn, nếu không chủ máy lỡ mất 72 giờ (mục 2, bước 3).
        s.Set(Question.OneUi, Unknown);
        var plan = Planner.Build(s, Now);
        Assert.Equal(("AND-02", Now.AddDays(2)), (Assert.Single(plan.Active).Rule.Id, plan.Deadline));
        Assert.True(plan.HasTimeLimit);
        Assert.False(Planner.Build(s, Now.AddDays(2)).HasTimeLimit);
        s.Set(Question.CodeChange, ChangedUnknownTime);
        Assert.True(Planner.Build(s, Now).HasTimeLimit);
        s.Set(Question.RemembersOldCode, No);
        Assert.False(Planner.Build(s, Now).HasTimeLimit);
    }

    [Fact]
    public void AC04_other_Android_gets_no_Galaxy_rule_and_no_erase_proposal()
    {
        foreach (var brand in new[] { Xiaomi, Unknown })
        {
            var s = Session(Platform.Android, (Question.Brand, brand), (Question.Screen, ScreenLock));
            Assert.DoesNotContain(Questions.All, q => q.Applies(s) && q.Id is Question.OneUi or Question.CodeChange && q.Applies(s));
            Assert.Equal("AND-02", Assert.Single(ActiveIds(s)));
            Assert.False(Planner.Build(s, Now).HasTimeLimit); // Quy tắc 72 giờ là của Samsung.
            Assert.False(LinkGate.Request(s, "G1", Now).Allowed);
        }
    }

    [Fact]
    public void AC05_Windows_local_account_with_password_signs_in_then_resets_PIN()
    {
        var s = Session(Platform.Windows, (Question.Screen, WindowsPin), (Question.AccountType, LocalAccount), (Question.KnowsPassword, Yes));
        Assert.Equal("WIN-02", ActiveIds(s)[0]);
        Assert.DoesNotContain("WIN-01", ActiveIds(s)); // “Tôi quên mã PIN” không dành cho tài khoản cục bộ [M1]
        s.Set(Question.KnowsPassword, No);
        Assert.Equal(["WIN-02B"], ActiveIds(s));
    }

    [Fact]
    public void AC06_opening_BitLocker_is_not_signing_in()
    {
        var s = Session(Platform.Windows, (Question.Screen, BitLocker));
        Assert.Equal(["WIN-03"], ActiveIds(s));
        s.Record("WIN-03", StepOutcome.Completed);
        Assert.True(s.DriveUnlocked);
        Assert.Equal(SignInResult.NotConfirmed, s.Result.SignIn);
        Assert.False(s.HasAnswer(Question.Screen)); // WIN-04: phải phân loại lại
        Assert.Equal(["GEN-01"], ActiveIds(s));
        s.Set(Question.Screen, WindowsPin);
        Assert.Contains("WIN-01", ActiveIds(s));

        // Khởi động lại mà bị hỏi khóa lần nữa: khóa đã mở được ổ vẫn là cách giữ dữ liệu, không được coi là đã hết cách.
        s.Set(Question.Screen, BitLocker);
        Assert.Equal(["WIN-03"], ActiveIds(s));
        s.Record("WIN-03", StepOutcome.OptionNotVisible);
        Assert.Equal(["WIN-05"], ActiveIds(s));
    }

    [Fact]
    public void AC07_Mac_warns_before_new_keychain_and_records_saved_passwords_separately()
    {
        var s = Session(Platform.Mac, (Question.Screen, MacLogin), (Question.CanVerifyAccount, Yes));
        var steps = Planner.Build(s, Now).Active.Single(p => p.Rule.Id == "MAC-01").Steps.ToList();
        var keychain = steps.FindIndex(x => x.Text.Contains("chuỗi khóa mới"));
        Assert.True(keychain >= 0 && keychain < steps.Count - 1);
        Assert.False(string.IsNullOrEmpty(steps[keychain].Warning));

        s.Set(Question.Screen, KeychainPrompt);
        var prompt = Planner.Build(s, Now).Active[0];
        Assert.Equal(("MAC-03", RiskLabel.MayLosePartOfData), (prompt.Rule.Id, prompt.Label));

        var files = new ResultInfo(SignInResult.SignedIn, NewCodeResult.Set, EraseResult.NotErased, DataResult.All);
        Assert.Equal(Outcome.KeptOriginalData, Outcomes.Classify(files with { SavedPasswords = DataResult.All }));
        Assert.Equal(Outcome.KeptPartOfOriginalData, Outcomes.Classify(files with { SavedPasswords = DataResult.None }));
    }

    [Fact]
    public void AC08_unverified_backup_is_never_reported_as_safe()
    {
        var s = Session(Platform.IPhone);
        s.SetDataItem(new DataItem(DataKind.Photos, DataSource.ICloudSync, Evidence: BackupEvidence.SeenOnly));
        s.SetDataItem(new DataItem(DataKind.Documents, DataSource.ComputerBackup, new DateOnly(2026, 12, 1), Yes, BackupEvidence.OpenedElsewhere));
        s.SetDataItem(new DataItem(DataKind.Messages, DataSource.OnlyOnDevice));
        var summary = DataSummary.Build(s);
        Assert.Single(summary.Synced);
        Assert.Single(summary.BackedUp);
        Assert.Single(summary.OnlyOnDevice);
        Assert.Contains("Ảnh", Assert.Single(summary.NotVerified));
        Assert.Contains(summary.Warnings, w => w.Contains("mất vĩnh viễn"));
        Assert.Contains(summary.Warnings, w => w.Contains("01/12/2026"));
        Assert.DoesNotContain(summary.Warnings.Concat(summary.NotVerified).Concat(summary.Synced), t => t.Contains("an toàn", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AC09_erase_links_stay_closed_on_every_path_that_skips_the_guard()
    {
        foreach (var platform in Enum.GetValues<Platform>())
        {
            var s = Exhausted(platform);
            s.OpenEraseBranch(); // chế độ giữ dữ liệu vẫn bật
            Assert.False(s.EraseBranchOpened);
            Assert.False(s.AcknowledgeErase(true, Now));
            // Mọi trang có bước xóa đều bị chặn, kể cả A4 vốn cũng là nguồn của MAC-01.
            foreach (var link in Links.All.Where(l => l.Kind == LinkKind.Erase))
            {
                var decision = LinkGate.Request(s, link.Id, Now);
                Assert.False(decision.Allowed);
                Assert.Null(decision.Uri);
            }
            Assert.True(LinkGate.Request(s, Links.SupportFor(s), Now).Allowed);
        }
    }

    [Fact]
    public void AC12_waiting_time_pauses_code_entry_and_blocks_erase()
    {
        var s = IPhoneWithOldCode(10);
        s.Record("IOS-01", StepOutcome.RateLimited);
        Assert.Equal(Yes, s.Get(Question.Waiting));
        var plan = Planner.Build(s, Now);
        Assert.Equal("GEN-05", plan.Active[0].Rule.Id);
        var old = plan.Active.Single(p => p.Rule.Id == "IOS-01");
        Assert.True(old.Paused);
        Assert.Empty(old.Steps);
        Assert.NotNull(plan.Deadline); // vẫn báo hạn trong lúc chờ
        s.Set(Question.Waiting, No);
        Assert.False(Planner.Build(s, Now).Active.Single(p => p.Rule.Id == "IOS-01").Paused);

        var exhausted = Exhausted(Platform.IPhone);
        exhausted.Set(Question.Waiting, Yes);
        exhausted.SetKeepDataOnly(false);
        exhausted.OpenEraseBranch();
        Assert.False(EraseGuard.Check(exhausted, Now).ReadyToAcknowledge);
    }

    [Fact]
    public void AC13_results_are_never_upgraded_beyond_what_the_owner_confirmed()
    {
        var restored = new ResultInfo(SignInResult.SignedIn, NewCodeResult.Set, EraseResult.Erased);
        var original = new ResultInfo(SignInResult.SignedIn, NewCodeResult.NotRequired, EraseResult.NotErased, DataResult.All);
        (ResultInfo, Outcome)[] cases =
        [
            (new ResultInfo(), Outcome.Unknown),
            (new ResultInfo(SignInResult.StillLocked, OriginalData: DataResult.All), Outcome.NotUsable),
            (new ResultInfo(SignInResult.SignedIn), Outcome.UsableDataNotVerified),
            (original, Outcome.KeptOriginalData),
            (original with { NewCode = NewCodeResult.NotSetYet }, Outcome.UsableDataNotVerified),
            (original with { NewCode = NewCodeResult.NotConfirmed }, Outcome.UsableDataNotVerified),
            (original with { Erase = EraseResult.NotConfirmed }, Outcome.UsableDataNotVerified),
            (original with { OriginalData = DataResult.Partial }, Outcome.KeptPartOfOriginalData),
            (original with { OriginalData = DataResult.NotChecked }, Outcome.UsableDataNotVerified),
            (original with { Erase = EraseResult.ResetKeepingFiles }, Outcome.KeptPartOfOriginalData),
            (restored with { RestoredData = DataResult.Partial }, Outcome.RestoredPartlyFromBackup),
            (restored with { RestoredData = DataResult.All }, Outcome.RestoredFromBackup),
            (restored with { RestoredData = DataResult.None }, Outcome.SetUpAsNew),
            // Đã xóa thì không bao giờ tính là giữ dữ liệu gốc, dù ô dữ liệu gốc còn giá trị cũ.
            (restored with { OriginalData = DataResult.All }, Outcome.UsableDataNotVerified),
        ];
        foreach (var (result, expected) in cases) Assert.Equal(expected, Outcomes.Classify(result));
    }

    [Fact]
    public void AC15_managed_device_stops_at_the_administrator()
    {
        var byOwner = IPhoneWithOldCode(1);
        byOwner.Set(Question.Managed, Organization);
        var byAccount = Session(Platform.Windows, (Question.Screen, WindowsPin), (Question.AccountType, WorkSchoolAccount));
        foreach (var s in new[] { byOwner, byAccount })
        {
            var plan = Planner.Build(s, Now);
            Assert.True(plan.MustStop);
            Assert.Equal(("GEN-03", RiskLabel.NeedsOwnerOrAdmin), (Assert.Single(plan.Active).Rule.Id, plan.Active[0].Label));
        }
    }

    [Fact]
    public void AC16_erase_guide_opens_only_after_every_condition_and_opens_only_the_vendor_page()
    {
        foreach (var platform in Enum.GetValues<Platform>())
        {
            var s = Exhausted(platform);
            var guide = EraseGuard.GuideFor(platform);
            s.SetKeepDataOnly(false);
            Assert.False(EraseGuard.Check(s, Now).ReadyToAcknowledge); // chưa chủ động mở nhánh xóa
            Assert.True(s.OpenEraseBranch());
            var unmet = EraseGuard.Check(s, Now).Conditions.Where(c => !c.Met).Select(c => c.Text);
            Assert.True(EraseGuard.Check(s, Now).ReadyToAcknowledge, $"{platform}: {string.Join("; ", unmet)}");
            Assert.False(LinkGate.Request(s, guide.LinkId, Now).Allowed); // chưa xác nhận
            Assert.True(s.AcknowledgeErase(true, Now));
            Assert.Equal(Links.Find(guide.LinkId)!.Uri, LinkGate.Request(s, guide.LinkId, Now).Uri);
            // Điều kiện của máy này không mở hướng dẫn xóa của máy khác.
            Assert.All(Links.All.Where(l => l.Kind == LinkKind.Erase && l.Id != guide.LinkId),
                l => Assert.False(LinkGate.Request(s, l.Id, Now).Allowed));
        }
    }

    [Fact]
    public void AC17_locked_after_erase_goes_to_account_help_and_never_back_to_erase()
    {
        foreach (var (platform, rule) in new[] { (Platform.IPhone, "IOS-04"), (Platform.Android, "AND-04"), (Platform.Mac, "MAC-05") })
        {
            var s = Exhausted(platform);
            s.SetKeepDataOnly(false);
            s.OpenEraseBranch();
            s.AcknowledgeErase(true, Now);
            s.SetResult(new ResultInfo(SignInResult.StillLocked, Erase: EraseResult.Erased));
            Assert.Equal(Outcome.NotUsable, Outcomes.Classify(s.Result));
            Assert.Equal([rule], ActiveIds(s));
            Assert.False(s.AcknowledgeErase(true, Now));
            Assert.False(LinkGate.Request(s, EraseGuard.GuideFor(platform).LinkId, Now).Allowed);
        }
        // Gặp màn hình xác minh ngay từ đầu cũng vậy.
        Assert.Equal(["IOS-04"], ActiveIds(Session(Platform.IPhone, (Question.Screen, ActivationLock))));
        Assert.Equal(["AND-04"], ActiveIds(Session(Platform.Android, (Question.Screen, GoogleVerification))));
    }

    [Fact]
    public void Codes_outside_the_scope_stop_the_screen_lock_flow()
    {
        foreach (var screen in new[] { SimPin, AppPin, ScreenTime, BackupPassword })
        {
            var plan = Planner.Build(Session(Platform.IPhone, (Question.Screen, screen)), Now);
            Assert.True(plan.MustStop);
            Assert.Equal("GEN-04", Assert.Single(plan.Active).Rule.Id);
        }
    }

    [Fact]
    public void Owner_who_truly_does_not_know_is_not_stuck_but_must_say_so_for_each_question()
    {
        var s = Exhausted(Platform.IPhone);
        s.Set(Question.Managed, Unknown);
        s.SetKeepDataOnly(false);
        s.OpenEraseBranch();
        Assert.False(EraseGuard.Check(s, Now).ReadyToAcknowledge);
        s.MarkCheckedStillUnknown(Question.Managed, true);
        Assert.True(EraseGuard.Check(s, Now).ReadyToAcknowledge);

        // Hai câu không được bỏ qua: loại màn hình và khả năng đăng nhập tài khoản.
        s.Set(Question.CanVerifyAccount, Unknown);
        s.MarkCheckedStillUnknown(Question.CanVerifyAccount, true);
        Assert.False(EraseGuard.Check(s, Now).ReadyToAcknowledge);

        // Tài khoản Windows cục bộ không có tài khoản trực tuyến để xác minh.
        var local = Session(Platform.Windows, (Question.Screen, WindowsPassword), (Question.AccountType, LocalAccount),
            (Question.SecurityQuestions, No), (Question.OtherAdmin, No), (Question.Waiting, No), (Question.OtherAccess, No));
        local.SetNoImportantData(true);
        local.SetKeepDataOnly(false);
        local.OpenEraseBranch();
        Assert.True(EraseGuard.Check(local, Now).ReadyToAcknowledge);
    }

    [Fact]
    public void Untried_ways_to_keep_data_block_the_erase_guide()
    {
        var s = Exhausted(Platform.IPhone);
        s.SetKeepDataOnly(false);
        s.OpenEraseBranch();
        s.Set(Question.OtherAccess, Yes); // còn vào được máy: phải sao lưu trước
        Assert.False(EraseGuard.Check(s, Now).ReadyToAcknowledge);
        s.Record("GEN-02", StepOutcome.Stopped); // dừng giữa chừng chưa phải là đã xem xét
        Assert.False(EraseGuard.Check(s, Now).ReadyToAcknowledge);
        s.Record("GEN-02", StepOutcome.OptionNotVisible);
        Assert.True(EraseGuard.Check(s, Now).ReadyToAcknowledge);
    }

    [Fact]
    public void Any_change_to_device_account_or_backup_cancels_the_acknowledgement()
    {
        Action<RecoverySession>[] changes =
        [
            s => s.Set(Question.IosVersion, Unknown),
            s => s.Set(Question.CanVerifyAccount, NotLinked),
            s => s.SetDataItem(new DataItem(DataKind.Photos, DataSource.ICloudBackup)),
            s => s.RemoveDataItem(DataKind.Photos),
            s => s.SetNoImportantData(true),
            s => s.SetKeepDataOnly(true),
            s => s.Reopen("IOS-01"),
        ];
        foreach (var change in changes)
        {
            var s = Exhausted(Platform.IPhone);
            s.SetKeepDataOnly(false);
            s.OpenEraseBranch();
            Assert.True(s.AcknowledgeErase(true, Now));
            change(s);
            Assert.False(s.EraseAcknowledged);
        }
    }

    [Fact]
    public void Failed_option_is_not_repeated_and_the_next_one_appears()
    {
        var s = IPhoneWithOldCode(10);
        s.Record("IOS-01", StepOutcome.OptionNotVisible);
        Assert.Equal("IOS-02", ActiveIds(s)[0]);
        Assert.DoesNotContain("IOS-01", ActiveIds(s));
        s.Record("IOS-02", StepOutcome.OptionNotVisible);
        Assert.Equal(["IOS-03"], ActiveIds(s));
        s.Reopen("IOS-01"); // chỉ khi chủ máy muốn
        Assert.Equal("IOS-01", ActiveIds(s)[0]);
    }

    [Fact]
    public void Order_is_backup_first_then_deadline_then_ready_then_risk()
    {
        var s = IPhoneWithOldCode(10);
        s.Set(Question.OtherAccess, Yes);
        Assert.Equal(["GEN-02", "IOS-01"], ActiveIds(s));

        var windows = Session(Platform.Windows, (Question.Screen, WindowsPin), (Question.AccountType, MicrosoftAccount), (Question.KnowsPassword, Yes));
        Assert.Equal(["WIN-01B", "WIN-01"], ActiveIds(windows)); // đủ điều kiện đứng trước cần kiểm tra
        windows.Set(Question.ForgotPinVisible, No);
        Assert.Equal(["WIN-01B"], ActiveIds(windows));

        // Quên cả mật khẩu nhưng còn xác minh được tài khoản: vẫn đặt lại mật khẩu trực tuyến được, chưa hết cách giữ dữ liệu.
        windows.Set(Question.KnowsPassword, No);
        windows.Set(Question.CanVerifyAccount, Yes);
        var online = Assert.Single(Planner.Build(windows, Now).Active);
        Assert.Equal("WIN-01B", online.Rule.Id);
        Assert.Contains(online.Steps, x => x.Text.Contains("đặt lại mật khẩu tài khoản Microsoft"));
        windows.Set(Question.CanVerifyAccount, No);
        Assert.Equal(["WIN-05"], ActiveIds(windows));
    }

    [Fact]
    public void Changing_an_answer_drops_only_the_answers_that_no_longer_apply()
    {
        var s = IPhoneWithOldCode(10);
        s.Set(Question.IosVersion, IosBelow17);
        Assert.False(s.HasAnswer(Question.CodeChange));
        Assert.False(s.HasAnswer(Question.RemembersOldCode));
        Assert.Null(s.CodeChangedAt);
        Assert.Equal(ScreenLock, s.Get(Question.Screen));
        Assert.Throws<ArgumentException>(() => s.Set(Question.Screen, BitLocker)); // lựa chọn của máy khác
    }

    [Fact]
    public void Catalog_is_complete_and_links_stay_on_approved_domains()
    {
        Assert.Equal(Rules.All.Count, Rules.All.Select(r => r.Id).Distinct().Count());
        foreach (var rule in Rules.All)
        {
            Assert.All(new[] { rule.Title, rule.Scope, rule.Exclusions, rule.DataImpact, rule.DoneWhen, rule.StopWhen }, t => Assert.NotEmpty(t));
            Assert.All(rule.SourceIds, id => Assert.NotNull(Links.Find(id)));
            foreach (var platform in Enum.GetValues<Platform>())
            {
                var steps = rule.Steps(new RecoverySession(platform));
                Assert.NotEmpty(steps);
                // Không bước nào được dẫn thẳng tới trang có hướng dẫn xóa.
                Assert.All(steps, x => Assert.True(x.LinkId is null || Links.Find(x.LinkId)!.Kind != LinkKind.Erase, $"{rule.Id}: {x.LinkId}"));
            }
        }
        Assert.All(Links.All, l => Assert.True(l.Uri.Scheme == "https" && Links.AllowedHosts.Contains(l.Uri.Host), l.Id));
        Assert.False(LinkGate.Request(Session(Platform.IPhone), "khong-co", Now).Allowed);
    }
}
