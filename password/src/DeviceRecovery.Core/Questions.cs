namespace DeviceRecovery.Core;

public sealed record Option(Answer Value, string Label);

public sealed record QuestionDefinition(
    Question Id,
    string Text,
    string? Hint,
    bool ChangesDecision,
    Func<RecoverySession, bool> Applies,
    Func<RecoverySession, IReadOnlyList<Option>> OptionsFor)
{
    /// <summary>
    /// Màn hình: chưa rõ thì có thể đang nhầm loại mã. Tài khoản: mục 6.1 yêu cầu chuyển sang hỗ trợ tài khoản.
    /// Hai câu này không được bỏ qua bằng “đã kiểm tra, vẫn không rõ”.
    /// </summary>
    public bool UnknownCanBeAccepted => ChangesDecision && Id is not (Question.Screen or Question.CanVerifyAccount);
}

/// <summary>Các câu hỏi. Mọi câu trả lời đều chọn từ danh sách, nên không có chỗ nào để nhập bí mật (FR-03).</summary>
public static class Questions
{
    private static readonly Option DontKnow = new(Answer.Unknown, "Không rõ");
    private static readonly IReadOnlyList<Option> YesNo = [new(Answer.Yes, "Có"), new(Answer.No, "Không"), DontKnow];

    private static readonly IReadOnlyList<Option> IPhoneScreens =
    [
        new(Answer.ScreenLock, "Nhập mật mã trên màn hình khóa"),
        new(Answer.DeviceUnavailable, "“iPhone không khả dụng” hoặc “Khóa bảo mật”"),
        new(Answer.ActivationLock, "Khóa kích hoạt, hỏi Tài khoản Apple khi thiết lập máy"),
        new(Answer.SimPin, "PIN hoặc PUK của SIM"),
        new(Answer.ScreenTime, "Mật mã Thời gian sử dụng (Screen Time)"),
        new(Answer.BackupPassword, "Mật khẩu của bản sao lưu trên máy tính"),
        new(Answer.AppPin, "Mã của ngân hàng hoặc một ứng dụng"),
        DontKnow,
    ];

    private static readonly IReadOnlyList<Option> AndroidScreens =
    [
        new(Answer.ScreenLock, "PIN, mật khẩu hoặc mẫu hình trên màn hình khóa"),
        new(Answer.GoogleVerification, "Tài khoản Google đã dùng trước đó, sau khi máy bị xóa"),
        new(Answer.SimPin, "PIN hoặc PUK của SIM"),
        new(Answer.BackupPassword, "Mật khẩu của bản sao lưu"),
        new(Answer.AppPin, "Mã của ngân hàng hoặc một ứng dụng"),
        DontKnow,
    ];

    private static readonly IReadOnlyList<Option> WindowsScreens =
    [
        new(Answer.WindowsPin, "PIN của Windows Hello"),
        new(Answer.WindowsPassword, "Mật khẩu đăng nhập Windows"),
        new(Answer.BitLocker, "Khóa khôi phục BitLocker (BitLocker Recovery, 48 chữ số)"),
        new(Answer.AppPin, "Mã của ngân hàng hoặc một ứng dụng"),
        new(Answer.BackupPassword, "Mật khẩu của bản sao lưu"),
        DontKnow,
    ];

    private static readonly IReadOnlyList<Option> MacScreens =
    [
        new(Answer.MacLogin, "Mật khẩu đăng nhập máy Mac"),
        new(Answer.FileVault, "Khóa khôi phục FileVault"),
        new(Answer.KeychainPrompt, "Tạo chuỗi khóa mới hoặc mở chuỗi khóa đăng nhập"),
        new(Answer.ActivationLock, "Khóa kích hoạt, hỏi Tài khoản Apple khi thiết lập máy"),
        new(Answer.ScreenTime, "Mật mã Thời gian sử dụng (Screen Time)"),
        new(Answer.AppPin, "Mã của ngân hàng hoặc một ứng dụng"),
        new(Answer.BackupPassword, "Mật khẩu của bản sao lưu"),
        DontKnow,
    ];

    public static readonly IReadOnlyList<QuestionDefinition> All =
    [
        // Màn hình 01
        Ask(Question.Managed, "Máy này thuộc về ai?", "Máy có tài khoản công ty hoặc trường học thường do tổ chức quản lý.", true, _ => true,
            [new(Answer.Personal, "Của cá nhân tôi"), new(Answer.Organization, "Công ty hoặc trường học quản lý"), DontKnow]),
        Ask(Question.Goal, "Bạn muốn đạt được điều gì?", null, false, _ => true,
            [new(Answer.KeepOriginal, "Vào lại máy và giữ dữ liệu gốc"),
             new(Answer.BackupIsFine, "Vào lại máy, dùng bản sao lưu nếu cần"),
             new(Answer.AnyUsable, "Dùng lại được máy, kể cả thiết lập như mới"), DontKnow]),

        // Thiết bị và phiên bản
        Ask(Question.IPhoneModel, "iPhone thuộc loại nào?", null, false, On(Platform.IPhone),
            [new(Answer.FaceId, "Có Face ID"), new(Answer.HomeButton, "Có nút Home"), DontKnow]),
        Ask(Question.IosVersion, "iPhone đang chạy iOS nào?", "Nếu máy vẫn cập nhật trong hai năm gần đây, nhiều khả năng là iOS 17 trở lên.", true, On(Platform.IPhone),
            [new(Answer.Ios17Plus, "iOS 17 trở lên"), new(Answer.IosBelow17, "iOS 16 trở xuống"), DontKnow]),
        Ask(Question.Brand, "Máy của hãng nào?", null, true, On(Platform.Android),
            [new(Answer.Samsung, "Samsung Galaxy"), new(Answer.Pixel, "Google Pixel"), new(Answer.Xiaomi, "Xiaomi, Redmi, POCO"),
             new(Answer.Oppo, "OPPO"), new(Answer.Vivo, "vivo"), new(Answer.Realme, "realme"), new(Answer.OtherBrand, "Hãng khác"), DontKnow]),
        Ask(Question.GalaxyModel, "Dòng Galaxy nào?", null, false, s => s.Get(Question.Brand) == Answer.Samsung,
            [new(Answer.GalaxyS, "Galaxy S"), new(Answer.GalaxyZ, "Galaxy Z"), new(Answer.GalaxyNote, "Galaxy Note"),
             new(Answer.GalaxyA, "Galaxy A hoặc M"), new(Answer.GalaxyTab, "Galaxy Tab"), new(Answer.OtherModel, "Dòng khác"), DontKnow]),
        Ask(Question.OneUi, "Máy đang chạy One UI nào?", "One UI 6.1 ra mắt cùng Galaxy S24 và có bản cập nhật cho một số máy cũ hơn.", true,
            s => s.Get(Question.Brand) == Answer.Samsung,
            [new(Answer.OneUi61Plus, "One UI 6.1 trở lên"), new(Answer.OneUiBelow61, "Cũ hơn One UI 6.1"), DontKnow]),
        Ask(Question.AndroidVersion, "Máy đang chạy Android nào?", null, false,
            s => s.Platform == Platform.Android && s.Get(Question.Brand) != Answer.Samsung,
            [new(Answer.Android14Plus, "Android 14 trở lên"), new(Answer.Android10To13, "Android 10 đến 13"),
             new(Answer.AndroidBelow10, "Cũ hơn Android 10"), DontKnow]),
        Ask(Question.PcBrand, "Máy tính của hãng nào?", null, false, On(Platform.Windows),
            [new(Answer.Dell, "Dell"), new(Answer.Hp, "HP"), new(Answer.Lenovo, "Lenovo"), new(Answer.Asus, "ASUS"),
             new(Answer.Acer, "Acer"), new(Answer.Surface, "Microsoft Surface"), new(Answer.OtherBrand, "Hãng khác hoặc tự lắp"), DontKnow]),
        Ask(Question.WindowsVersion, "Máy đang chạy Windows nào?", null, false, On(Platform.Windows),
            [new(Answer.Windows11, "Windows 11"), new(Answer.Windows10, "Windows 10"), DontKnow]),
        Ask(Question.MacChip, "Máy Mac dùng chip nào?", "Cách vào chế độ Khôi phục macOS khác nhau theo loại chip.", false, On(Platform.Mac),
            [new(Answer.AppleSilicon, "Apple silicon (M1 trở lên)"), new(Answer.Intel, "Intel"), DontKnow]),
        Ask(Question.MacOsVersion, "Máy đang chạy macOS nào?", null, false, On(Platform.Mac),
            [new(Answer.Tahoe26Plus, "macOS Tahoe 26 trở lên"), new(Answer.OlderMacOs, "Cũ hơn macOS 26"), DontKnow]),

        // Loại khóa
        new(Question.Screen, "Màn hình đang hỏi gì?", "Đọc dòng chữ trên máy bị khóa rồi chọn mục gần nhất. Không cần nhập mã để kiểm tra.", true, _ => true,
            s => s.Platform switch
            {
                Platform.IPhone => IPhoneScreens,
                Platform.Android => AndroidScreens,
                Platform.Windows => WindowsScreens,
                _ => MacScreens,
            }),
        Ask(Question.Waiting, "Máy có đang bắt bạn chờ không?", "Ví dụ “thử lại sau 15 phút”. Nếu không thấy thời gian chờ, chọn Không.", true, AtLock, YesNo),
        Ask(Question.OtherAccess, "Bạn còn vào máy được bằng cách khác không?", "Ví dụ vân tay, khuôn mặt hoặc máy vẫn đang mở.", true, AtLock, YesNo),

        // Mã cũ trong 72 giờ
        Ask(Question.CodeChange, "Bạn có mới đổi mã khóa màn hình không?", "iPhone và một số máy Galaxy giữ mã cũ trong 72 giờ sau khi đổi.", true, MayHaveOldCode,
            [new(Answer.ChangedKnownTime, "Có, tôi biết thời điểm đổi"), new(Answer.ChangedUnknownTime, "Có, nhưng không nhớ lúc nào"),
             new(Answer.NotRecently, "Không, hoặc đã đổi quá 72 giờ"), DontKnow]),
        Ask(Question.RemembersOldCode, "Bạn có nhớ mã trước đó không?", "Chỉ cần trả lời có hoặc không. Đừng cho ai biết mã.", true, AsksAboutOldCode, YesNo),
        Ask(Question.OldCodeRemoved, "Bạn đã tự xóa hoặc làm mã cũ hết hạn sớm chưa?", "Đây là một nút riêng trong phần cài đặt mã khóa.", true, AsksAboutOldCode, YesNo),

        // Windows
        Ask(Question.AccountType, "Bạn đăng nhập Windows bằng tài khoản nào?", "Tài khoản Microsoft thường hiện địa chỉ email trên màn hình đăng nhập.", true,
            s => s.Get(Question.Screen) is Answer.WindowsPin or Answer.WindowsPassword,
            [new(Answer.MicrosoftAccount, "Tài khoản Microsoft"), new(Answer.LocalAccount, "Tài khoản cục bộ"),
             new(Answer.WorkSchoolAccount, "Tài khoản công ty hoặc trường học"), DontKnow]),
        Ask(Question.ForgotPinVisible, "Có thấy dòng “Tôi quên mã PIN” không?", "Dòng này nằm dưới ô nhập PIN.", true,
            s => s.Get(Question.Screen) == Answer.WindowsPin && s.Get(Question.AccountType) is Answer.MicrosoftAccount or Answer.Unknown, YesNo),
        Ask(Question.KnowsPassword, "Bạn còn nhớ mật khẩu của tài khoản đó không?", "Mật khẩu khác với PIN. Không nhập mật khẩu vào ứng dụng này.", true,
            s => s.Get(Question.Screen) == Answer.WindowsPin, YesNo),
        Ask(Question.SecurityQuestions, "Bạn có đặt câu hỏi bảo mật hoặc đĩa đặt lại mật khẩu không?", null, true,
            s => s.Get(Question.Screen) is Answer.WindowsPin or Answer.WindowsPassword && s.Get(Question.AccountType) == Answer.LocalAccount, YesNo),
        Ask(Question.OtherAdmin, "Trên máy có tài khoản quản trị viên khác mà bạn dùng được không?", null, true,
            s => s.Get(Question.Screen) is Answer.MacLogin or Answer.FileVault
                || (s.Get(Question.Screen) is Answer.WindowsPin or Answer.WindowsPassword && s.Get(Question.AccountType) == Answer.LocalAccount), YesNo),
        Ask(Question.RecoveryKey, "Bạn có khóa khôi phục của ổ đĩa không?", "BitLocker hoặc FileVault. Chọn Không khi đã tìm hết các nơi có thể lưu.", true,
            s => s.Get(Question.Screen) is Answer.BitLocker or Answer.MacLogin or Answer.FileVault, YesNo),

        // Tài khoản cần dùng để xác minh và để kích hoạt lại sau khi đặt lại máy
        Ask(Question.CanVerifyAccount, "Bạn có đăng nhập được tài khoản gắn với máy không?",
            "Tài khoản Apple, Google hoặc Microsoft. Thử đăng nhập trên thiết bị khác, không nhập vào ứng dụng này.", true,
            s => s.Get(Question.AccountType) != Answer.LocalAccount,
            [new(Answer.Yes, "Có, đã thử đăng nhập được"), new(Answer.No, "Không đăng nhập được"),
             new(Answer.NotLinked, "Máy chưa từng gắn tài khoản nào"), DontKnow]),
    ];

    private static readonly Dictionary<Question, QuestionDefinition> ById = All.ToDictionary(q => q.Id);

    public static QuestionDefinition Find(Question id) => ById[id];

    public static bool IsDeviceSetup(Question id) => id is Question.Managed or Question.Goal;

    /// <summary>Các câu còn thiếu có thể làm đổi quyết định, trừ câu chủ máy đã kiểm tra mà vẫn không biết.</summary>
    public static IReadOnlyList<Question> Unresolved(RecoverySession s) =>
        [.. All.Where(q => q.ChangesDecision && q.Applies(s) && s.Get(q.Id) == Answer.Unknown && !s.IsCheckedStillUnknown(q.Id)).Select(q => q.Id)];

    public static bool IsOutOfScope(Answer screen) =>
        screen is Answer.SimPin or Answer.AppPin or Answer.ScreenTime or Answer.BackupPassword;

    public static bool IsLockScreen(Answer screen) => screen
        is Answer.ScreenLock or Answer.DeviceUnavailable or Answer.WindowsPin or Answer.WindowsPassword
        or Answer.BitLocker or Answer.MacLogin or Answer.FileVault;

    private static bool AtLock(RecoverySession s) => IsLockScreen(s.Get(Question.Screen));

    private static bool MayHaveOldCode(RecoverySession s) =>
        (s.Platform == Platform.IPhone && s.Get(Question.Screen) is Answer.ScreenLock or Answer.DeviceUnavailable && s.Get(Question.IosVersion) != Answer.IosBelow17)
        || (s.Get(Question.Brand) == Answer.Samsung && s.Get(Question.Screen) == Answer.ScreenLock && s.Get(Question.OneUi) != Answer.OneUiBelow61);

    private static bool AsksAboutOldCode(RecoverySession s) => MayHaveOldCode(s) && s.Get(Question.CodeChange) != Answer.NotRecently;

    private static Func<RecoverySession, bool> On(Platform platform) => s => s.Platform == platform;

    private static QuestionDefinition Ask(Question id, string text, string? hint, bool changesDecision,
        Func<RecoverySession, bool> applies, IReadOnlyList<Option> options) => new(id, text, hint, changesDecision, applies, _ => options);
}
