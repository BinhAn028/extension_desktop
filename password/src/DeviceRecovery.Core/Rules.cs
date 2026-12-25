namespace DeviceRecovery.Core;

/// <summary>Nhãn ở mục 3.2, xếp từ ít rủi ro đến nhiều rủi ro.</summary>
public enum RiskLabel { CanTryWithoutErasing, NeedsMoreChecking, NeedsOwnerOrAdmin, MayLosePartOfData }

public sealed record Step(string Text, string Where, bool NeedsInternet = false, string? LinkId = null, string? Warning = null);

/// <summary>NFR-04. Mọi quy tắc hiện mới dựa trên tài liệu hãng, chưa có bằng chứng trên thiết bị thật.</summary>
public sealed record Rule(
    string Id,
    string Title,
    string Scope,
    string Exclusions,
    IReadOnlyList<string> SourceIds,
    string DataImpact,
    string DoneWhen,
    string StopWhen,
    Func<RecoverySession, IReadOnlyList<Step>> Steps)
{
    public const string Version = "1.0";
    public const string EvidenceLabel = "Theo tài liệu hãng. Chưa xác minh trên thiết bị thật.";

    public DateOnly ReviewedOn => Links.ReviewedOn;
    /// <summary>Có thời hạn: luôn được xem trước các việc tốn thời gian.</summary>
    public bool TimeLimited { get; init; }
    /// <summary>Có bước nhập mã hoặc mật khẩu trên máy bị khóa, nên phải tạm dừng khi máy đang bắt chờ.</summary>
    public bool EntersCode { get; init; }
    /// <summary>Chỉ hướng dẫn kiểm tra hoặc liên hệ hỗ trợ. Không phải một cách giữ dữ liệu còn bỏ ngỏ.</summary>
    public bool AssessmentOnly { get; init; }
}

public static class Rules
{
    private const string LockedPhone = "Trên điện thoại bị khóa";
    private const string LockedPc = "Trên máy Windows bị khóa";
    private const string LockedMac = "Trên máy Mac bị khóa";
    private const string OtherDevice = "Trên một thiết bị khác của bạn";
    private const string Anywhere = "Không cần thao tác trên máy";
    private const string NoGuessing = "Đừng nhập thử nhiều mã để làm tùy chọn xuất hiện, vì máy sẽ khóa lâu hơn.";

    // ---- Chung ----

    public static readonly Rule IdentifyScreen = new("GEN-01", "Xác định màn hình đang hỏi mã",
        "Mọi thiết bị", "Đã biết loại màn hình", [],
        "Không ảnh hưởng đến dữ liệu.", "Bạn chọn được đúng loại màn hình.", "Vẫn không nhận ra màn hình sau khi đối chiếu.",
        _ =>
        [
            new("Đọc dòng chữ lớn nhất trên màn hình. Không cần nhập mã nào để kiểm tra.", "Trên máy bị khóa"),
            new("Quay lại phần thông tin và chọn mục khớp nhất. Nếu không có mục nào khớp, dùng trang hỗ trợ của hãng.", Anywhere),
        ]) { AssessmentOnly = true };

    public static readonly Rule BackUpWhileOpen = new("GEN-02", "Sao lưu ngay khi còn vào được máy",
        "Mọi thiết bị vẫn vào được bằng cách hợp lệ khác", "Không còn cách nào vào máy", [],
        "Giúp giảm nguy cơ mất dữ liệu. Không xóa gì.", "Bạn mở được bản sao trên một thiết bị khác.", "Máy yêu cầu mã mà bạn không nhớ để bắt đầu sao lưu.",
        s =>
        [
            new("Giữ máy luôn bật. Chưa đăng xuất tài khoản, chưa khởi động lại và chưa xóa máy.", "Trên máy bị khóa",
                Warning: "Sau khi khởi động lại, máy thường bắt nhập mã và không nhận vân tay hoặc khuôn mặt."),
            new("Vào máy bằng cách bạn vẫn dùng được, rồi mở các dữ liệu quan trọng để kiểm tra.", "Trên máy bị khóa"),
            new(s.Platform switch
            {
                Platform.IPhone => "Sao lưu bằng iCloud. Hoặc cắm vào máy tính đã tin cậy và sao lưu bằng Finder hoặc Apple Devices.",
                Platform.Android => "Sao lưu vào Tài khoản Google, hoặc chép ảnh và tệp sang máy tính.",
                Platform.Windows => "Chép tệp quan trọng sang ổ đĩa ngoài hoặc OneDrive.",
                _ => "Sao lưu bằng Time Machine, hoặc chép tệp quan trọng sang ổ đĩa ngoài.",
            }, "Trên máy bị khóa", NeedsInternet: true),
            new("Mở thử vài tệp từ bản sao trên thiết bị khác. Thấy tên bản sao lưu chưa đủ để biết nó dùng được.", OtherDevice),
        ]);

    public static readonly Rule Managed = new("GEN-03", "Liên hệ quản trị viên của công ty hoặc trường học",
        "Thiết bị do tổ chức quản lý", "Thiết bị cá nhân", [],
        "Không ảnh hưởng đến dữ liệu.", "Quản trị viên đã giúp bạn vào lại máy.", "Tổ chức không xác nhận bạn là người dùng máy.",
        _ =>
        [
            new("Liên hệ bộ phận CNTT và cho họ biết máy đang hỏi loại mã nào.", Anywhere),
            new("Để quản trị viên xử lý. Đừng tự đặt lại máy, vì máy có thể vẫn bị khóa theo chính sách của tổ chức.", Anywhere),
        ]) { AssessmentOnly = true };

    public static readonly Rule OutOfScope = new("GEN-04", "Đây không phải mã khóa màn hình",
        "PIN SIM, ngân hàng, ứng dụng, Screen Time và mật khẩu bản sao lưu", "Mã khóa màn hình hoặc mật khẩu đăng nhập máy", [],
        "Không ảnh hưởng đến dữ liệu.", "Bạn đã liên hệ đúng nơi hỗ trợ.", "Nơi hỗ trợ không xác nhận được bạn là chủ.",
        s =>
        [
            new(s.Get(Question.Screen) switch
            {
                Answer.SimPin => "Liên hệ nhà mạng để lấy mã PUK. Nhập sai PUK nhiều lần có thể làm hỏng SIM.",
                Answer.ScreenTime => "Mật mã Thời gian sử dụng được đặt lại bằng Tài khoản Apple đã dùng khi tạo mật mã đó. Liên hệ Apple nếu cần.",
                Answer.BackupPassword => "Mật khẩu bản sao lưu khác với mã khóa màn hình. Liên hệ hỗ trợ của phần mềm đã tạo bản sao lưu.",
                _ => "Dùng chức năng quên mã trong chính ứng dụng đó, hoặc gọi số hỗ trợ chính thức của ngân hàng hay nhà cung cấp.",
            }, Anywhere),
        ]) { AssessmentOnly = true };

    public static readonly Rule WaitItOut = new("GEN-05", "Chờ hết thời gian máy đang báo",
        "Máy đang giới hạn số lần thử", "Máy không báo thời gian chờ", [],
        "Không ảnh hưởng đến dữ liệu.", "Máy không còn báo thời gian chờ.", "Hết thời gian mà máy vẫn báo chờ hoặc báo khóa hẳn.",
        _ =>
        [
            new("Để máy bật và không nhập thêm mã nào cho đến khi hết thời gian chờ.", "Trên máy bị khóa",
                Warning: "Nhập thêm mã sai có thể làm máy khóa lâu hơn."),
            new("Trong lúc chờ, kiểm tra bản sao lưu và thử đăng nhập tài khoản gắn với máy trên một thiết bị khác.", OtherDevice, NeedsInternet: true),
            new("Khi máy hết báo chờ, sửa câu trả lời về thời gian chờ thành Không để xem lại các phương án.", Anywhere),
        ]) { AssessmentOnly = true };

    // ---- iPhone ----

    public static readonly Rule IosPreviousPasscode = new("IOS-01", "Dùng mật mã trước đó",
        "iOS 17 trở lên, đổi mật mã chưa đủ 72 giờ", "Mật mã cũ đã bị làm hết hạn, hoặc không nhớ mật mã cũ", ["A1"],
        "Giữ nguyên dữ liệu trên máy.", "iPhone mở khóa và bạn đã đặt mật mã mới.", "Không thấy tùy chọn, hoặc iPhone không nhận mật mã cũ.",
        _ =>
        [
            new("Kiểm tra iPhone có Wi-Fi hoặc mạng di động. Tùy chọn này cần máy đã đăng nhập Tài khoản Apple và đã bật tính năng Tìm.", LockedPhone, NeedsInternet: true),
            new("Nếu màn hình đã có sẵn dòng “Quên mật mã?”, chạm vào đó. Nếu chưa có, chọn “Không thấy tùy chọn”.", LockedPhone, LinkId: "A1", Warning: NoGuessing),
            new("Chạm “Nhập mật mã trước đó”. Tự nhập mật mã cũ trên iPhone.", LockedPhone),
            new("Đặt mật mã mới theo hướng dẫn trên iPhone, rồi mở vài dữ liệu quan trọng để kiểm tra.", LockedPhone),
        ]) { TimeLimited = true, EntersCode = true };

    public static readonly Rule IosCheckPrevious = new("IOS-02", "Kiểm tra xem còn dùng được mật mã trước đó không",
        "iPhone chưa rõ thời điểm đổi mật mã, hoặc không thấy tùy chọn", "Đã chắc chắn quá 72 giờ, hoặc mật mã cũ đã hết hiệu lực", ["A1"],
        "Không ảnh hưởng đến dữ liệu.", "Bạn biết chắc iPhone có hay không có tùy chọn này.", "Máy không có tùy chọn dù đã đủ điều kiện.",
        _ =>
        [
            new("Nhớ lại lần đổi mật mã gần nhất. Có thể đối chiếu với tin nhắn hoặc lịch của ngày hôm đó.", Anywhere),
            new("Kiểm tra iPhone có mạng. Máy cần đăng nhập sẵn Tài khoản Apple và đã bật tính năng Tìm.", LockedPhone, NeedsInternet: true),
            new("Xem trên màn hình có sẵn dòng “Quên mật mã?” không. Tùy chọn thực tế trên iPhone mới quyết định bạn có dùng được cách này hay không.", LockedPhone, LinkId: "A1", Warning: NoGuessing),
            new("Nếu có, chạm vào đó, chọn “Nhập mật mã trước đó” rồi tự nhập mật mã cũ trên iPhone. Nếu không có, chọn “Không thấy tùy chọn”.", LockedPhone),
        ]) { TimeLimited = true, EntersCode = true };

    public static readonly Rule IosCheckBackup = new("IOS-03", "Kiểm tra bản sao lưu và Tài khoản Apple",
        "iPhone không còn cách mở khóa nào giữ được dữ liệu", "Còn phương án giữ dữ liệu chưa thử", ["A2"],
        "Bước kiểm tra này không xóa gì. Quy trình đặt lại iPhone của Apple sẽ xóa dữ liệu trên máy.",
        "Bạn biết có bản sao lưu nào, ngày nào và có đăng nhập được Tài khoản Apple không.", "Không đăng nhập được Tài khoản Apple.",
        _ =>
        [
            new("Đăng nhập Tài khoản Apple trên thiết bị khác để biết chắc bạn còn dùng được.", OtherDevice, NeedsInternet: true),
            new("Tìm bản sao lưu của iPhone trên iCloud, hoặc trong Finder hay Apple Devices trên máy tính từng dùng. Ghi nhớ ngày sao lưu.", OtherDevice, NeedsInternet: true),
            new("Mở phần Kiểm tra dữ liệu và chọn nơi lưu của từng loại dữ liệu.", Anywhere),
        ]) { AssessmentOnly = true };

    public static readonly Rule IosActivationLock = new("IOS-04", "Xác minh quyền sở hữu với Apple",
        "iPhone đang ở màn hình Khóa kích hoạt", "iPhone đang hỏi mật mã màn hình", ["A3"],
        "Không ảnh hưởng thêm đến dữ liệu. Xóa máy lần nữa không gỡ được Khóa kích hoạt.", "iPhone kích hoạt xong và vào được màn hình chính.", "Bạn không có Tài khoản Apple và cũng không có bằng chứng mua hàng.",
        _ => AppleActivationSteps("iPhone")) { AssessmentOnly = true };

    // ---- Android ----

    public static readonly Rule GalaxyPreviousLock = new("AND-01", "Dùng PIN, mật khẩu hoặc mẫu hình trước đó",
        "Samsung Galaxy chạy One UI 6.1 trở lên, đổi khóa chưa đủ 72 giờ", "Đã xóa phương thức cũ, hoặc không nhớ phương thức cũ", ["S1"],
        "Giữ nguyên dữ liệu trên máy.", "Galaxy mở khóa và bạn đã đặt khóa màn hình mới.", "Không thấy tùy chọn, hoặc máy không nhận mã cũ. Samsung chỉ cho nhập sai mã cũ ba lần.",
        _ =>
        [
            new("Nếu màn hình đã có sẵn dòng “Quên mã PIN?”, “Quên mật mã?” hoặc “Quên mẫu hình?”, chạm vào đó. Nếu chưa có, chọn “Không thấy tùy chọn”.", LockedPhone, LinkId: "S1", Warning: NoGuessing),
            new("Tự nhập mã trước đó trên Galaxy. Chỉ nhập khi bạn nhớ chắc.", LockedPhone, Warning: "Nhập sai mã cũ ba lần thì không thử lại được nữa."),
            new("Chọn kiểu khóa màn hình, đặt mã mới, rồi mở vài dữ liệu quan trọng để kiểm tra.", LockedPhone),
        ]) { TimeLimited = true, EntersCode = true };

    public static readonly Rule AndroidCheckModel = new("AND-02", "Đối chiếu dòng máy với tài liệu của hãng",
        "Galaxy chưa rõ One UI, hoặc Android của hãng khác", "Galaxy đã rõ là One UI 6.1 trở lên hoặc cũ hơn", ["G1"],
        "Không ảnh hưởng đến dữ liệu.", "Bạn biết hãng có cách mở khóa giữ dữ liệu cho đúng dòng máy hay không.", "Tài liệu của hãng chỉ còn cách xóa máy.",
        s =>
        [
            new("Tìm tên dòng máy trên hộp, hóa đơn hoặc mặt lưng máy.", Anywhere),
            s.Get(Question.Brand) == Answer.Samsung
                ? new("Vào trang hỗ trợ của Samsung để xem dòng máy có One UI 6.1 không, rồi sửa lại câu trả lời về phiên bản.", OtherDevice, NeedsInternet: true, LinkId: "S1")
                : new("Vào trang hỗ trợ chính thức của hãng và tìm cách mở khóa cho đúng dòng máy. Quy tắc 72 giờ của Samsung không áp dụng cho hãng khác.", OtherDevice, NeedsInternet: true),
            new("Nếu trang của hãng chỉ hướng dẫn xóa máy, dừng ở đó và chọn “Không thấy tùy chọn”.", Anywhere, Warning: "Chưa làm theo hướng dẫn xóa máy khi chưa kiểm tra bản sao lưu."),
        ]);

    public static readonly Rule AndroidCheckBackup = new("AND-03", "Kiểm tra Tài khoản Google và bản sao lưu",
        "Android không còn cách mở khóa nào giữ được dữ liệu", "Còn phương án giữ dữ liệu chưa thử", ["G1"],
        "Bước kiểm tra này không xóa gì. Google nêu rằng xóa điện thoại sẽ mất ứng dụng, ảnh và nhạc lưu trên máy.",
        "Bạn biết dữ liệu nào đã đồng bộ và có đăng nhập được Tài khoản Google không.", "Không đăng nhập được Tài khoản Google.",
        _ =>
        [
            new("Đăng nhập Tài khoản Google trên thiết bị khác để biết chắc bạn còn dùng được.", OtherDevice, NeedsInternet: true),
            new("Mở Google Photos, Danh bạ và Drive để xem dữ liệu nào đã đồng bộ.", OtherDevice, NeedsInternet: true),
            new("Mở phần Kiểm tra dữ liệu và chọn nơi lưu của từng loại dữ liệu.", Anywhere,
                Warning: "Để phục hồi một số dữ liệu đã sao lưu, Google có thể hỏi mã khóa màn hình tại thời điểm sao lưu."),
        ]) { AssessmentOnly = true };

    public static readonly Rule AndroidAccountCheck = new("AND-04", "Khôi phục tài khoản đã gắn với máy",
        "Android đã bị xóa và đang hỏi tài khoản trước đó", "Android đang hỏi khóa màn hình", ["G2"],
        "Không ảnh hưởng thêm đến dữ liệu. Xóa máy lần nữa không bỏ được bước xác minh này.", "Máy nhận tài khoản và vào được màn hình chính.", "Bạn không khôi phục được tài khoản chính chủ.",
        _ =>
        [
            new("Nhớ lại tài khoản Google đã dùng trên máy trước khi xóa.", Anywhere),
            new("Khôi phục tài khoản trên trang của Google. Chỉ nhập thông tin xác minh trên trang đó.", OtherDevice, NeedsInternet: true, LinkId: "G2"),
            new("Tự nhập tài khoản trên điện thoại. Nếu vẫn không được, liên hệ hãng và mang theo hóa đơn mua máy.", LockedPhone, NeedsInternet: true),
        ]) { AssessmentOnly = true };

    // ---- Windows ----

    public static readonly Rule WindowsForgotPin = new("WIN-01", "Dùng “Tôi quên mã PIN”",
        "Windows 10/11, tài khoản Microsoft, đang hỏi PIN Windows Hello", "Tài khoản cục bộ, hoặc không có tùy chọn này", ["M1"],
        "Giữ nguyên dữ liệu trên máy.", "Bạn đã tạo PIN mới và vào được Windows.", "Không xác minh được tài khoản Microsoft.",
        _ =>
        [
            new("Kiểm tra máy có mạng. Biểu tượng mạng nằm ở góc dưới bên phải màn hình đăng nhập.", LockedPc, NeedsInternet: true),
            new("Chọn “Tôi quên mã PIN” (I forgot my PIN) dưới ô nhập PIN.", LockedPc, LinkId: "M1"),
            new("Xác minh với Microsoft ngay trên màn hình đó, rồi tạo PIN mới.", LockedPc, NeedsInternet: true),
        ]) { EntersCode = true };

    public static readonly Rule WindowsOtherSignIn = new("WIN-01B", "Dùng cách đăng nhập khác",
        "Windows 10/11, còn cách đăng nhập khác trong “Tùy chọn đăng nhập”", "Không còn mật khẩu và không xác minh được tài khoản", ["M1"],
        "Giữ nguyên dữ liệu trên máy.", "Bạn vào được Windows và đã đặt lại PIN hoặc mật khẩu.", "Không có cách đăng nhập nào khác trên màn hình.",
        s =>
        [
            .. s.Get(Question.Screen) == Answer.WindowsPin ? Array.Empty<Step>() :
            [
                new Step("Chọn “Tùy chọn đăng nhập” (Sign-in options). Xem có PIN, vân tay, khuôn mặt hoặc khóa bảo mật mà bạn dùng được không.", LockedPc),
            ],
            .. s.Get(Question.Screen) == Answer.WindowsPin && s.Get(Question.KnowsPassword) == Answer.Yes ? Array.Empty<Step>() :
            [
                new Step("Nếu không nhớ mật khẩu, đặt lại mật khẩu tài khoản Microsoft trên trang của Microsoft, ở phần “Bạn không thể đăng nhập?”.", OtherDevice, NeedsInternet: true, LinkId: "M1"),
                new Step("Kết nối mạng cho máy Windows để máy nhận mật khẩu mới.", LockedPc, NeedsInternet: true),
            ],
            new("Chọn “Tùy chọn đăng nhập” (Sign-in options), chọn biểu tượng mật khẩu, rồi tự nhập mật khẩu trên máy Windows.", LockedPc),
            .. s.Get(Question.Screen) != Answer.WindowsPin ? Array.Empty<Step>() :
            [
                new Step("Vào Cài đặt > Tài khoản > Tùy chọn đăng nhập > PIN (Windows Hello), chọn “Tôi quên mã PIN” để đặt PIN mới.", LockedPc, LinkId: "M1"),
            ],
        ]) { EntersCode = true };

    public static readonly Rule WindowsLocalPassword = new("WIN-02", "Đăng nhập bằng mật khẩu rồi đặt lại PIN",
        "Windows 10/11, tài khoản cục bộ, còn nhớ mật khẩu", "Quên cả mật khẩu", ["M1"],
        "Giữ nguyên dữ liệu trên máy.", "Bạn vào được Windows và đã đặt PIN mới.", "Windows không nhận mật khẩu.",
        _ =>
        [
            new("Chọn “Tùy chọn đăng nhập” (Sign-in options), rồi chọn đăng nhập bằng mật khẩu.", LockedPc),
            new("Tự nhập mật khẩu của tài khoản cục bộ trên máy Windows.", LockedPc),
            new("Vào Cài đặt > Tài khoản > Tùy chọn đăng nhập > PIN (Windows Hello), chọn “Tôi quên mã PIN” rồi làm theo hướng dẫn.", LockedPc, LinkId: "M1"),
        ]) { EntersCode = true };

    public static readonly Rule WindowsLocalRecovery = new("WIN-02B", "Đặt lại mật khẩu tài khoản cục bộ",
        "Windows 10/11, tài khoản cục bộ, quên mật khẩu", "Không có câu hỏi bảo mật, đĩa đặt lại mật khẩu hoặc quản trị viên khác", ["M2"],
        "Tệp vẫn còn. Nếu quản trị viên khác đặt lại mật khẩu, bạn có thể mất quyền mở tệp mã hóa bằng EFS và mật khẩu đã lưu.",
        "Bạn vào được Windows bằng mật khẩu mới và mở được tệp quan trọng.", "Không trả lời được câu hỏi bảo mật và không có quản trị viên khác.",
        s =>
        [
            .. s.Get(Question.SecurityQuestions) == Answer.No ? Array.Empty<Step>() :
            [
                new Step("Nếu dưới ô mật khẩu đã có “Đặt lại mật khẩu” (Reset password), chọn dòng đó. Dùng câu hỏi bảo mật hoặc đĩa đặt lại mật khẩu.", LockedPc, LinkId: "M2", Warning: "Đừng nhập thử nhiều mật khẩu. Nếu không thấy dòng này, chuyển sang bước sau hoặc chọn “Không thấy tùy chọn”."),
            ],
            .. s.Get(Question.OtherAdmin) == Answer.No ? Array.Empty<Step>() :
            [
                new Step("Nếu có quản trị viên khác, nhờ người đó đăng nhập. Mở Quản lý Máy tính (Computer Management) > Người dùng và Nhóm Cục bộ > Người dùng, rồi đặt mật khẩu mới cho tài khoản của bạn.", LockedPc, LinkId: "M2",
                    Warning: "Cách này có thể làm mất quyền mở tệp mã hóa bằng EFS, chứng chỉ và mật khẩu đã lưu. Đọc kỹ cảnh báo của Windows trước khi đồng ý."),
            ],
            new("Đăng nhập bằng mật khẩu mới và mở vài tệp quan trọng để kiểm tra.", LockedPc),
        ]) { EntersCode = true };

    public static readonly Rule BitLockerKey = new("WIN-03", "Tìm đúng khóa khôi phục BitLocker",
        "Windows đang ở màn hình BitLocker Recovery", "Đã tìm hết các nơi mà không có khóa", ["M3"],
        "Giữ nguyên dữ liệu nếu tìm được đúng khóa.", "Ổ đĩa đã mở và máy chuyển sang màn hình đăng nhập Windows.", "Không tìm thấy khóa nào khớp với ID trên màn hình.",
        _ =>
        [
            new("Ghi lại 8 ký tự đầu của ID khóa (Recovery key ID) trên màn hình. Đây chỉ là mã để đối chiếu, không phải khóa.", LockedPc),
            new("Tìm khóa trong tài khoản Microsoft của người đã thiết lập máy, theo đường dẫn trong trang của Microsoft. Tìm cả bản in và USB đã lưu.", OtherDevice, NeedsInternet: true, LinkId: "M3"),
            new("Chọn khóa có ID khớp với màn hình, rồi tự nhập 48 chữ số trên máy Windows bị khóa.", LockedPc, Warning: "Không nhập khóa vào ứng dụng này hoặc gửi cho người khác."),
        ]) { EntersCode = true };

    public static readonly Rule WindowsCheckBackup = new("WIN-05", "Kiểm tra bản sao lưu và liên hệ Microsoft",
        "Windows không còn cách đăng nhập nào giữ được dữ liệu", "Còn phương án giữ dữ liệu chưa thử", ["M4"],
        "Bước kiểm tra này không xóa gì. Tùy lựa chọn, đặt lại PC có thể xóa ứng dụng, cài đặt và tệp cá nhân.",
        "Bạn biết tệp nào có bản sao và bản sao đó ở đâu.", "Không có bản sao của dữ liệu quan trọng.",
        _ =>
        [
            new("Đăng nhập OneDrive trên thiết bị khác và tìm các thư mục quan trọng.", OtherDevice, NeedsInternet: true),
            new("Kiểm tra ổ đĩa ngoài từng dùng để sao lưu.", OtherDevice),
            new("Mở phần Kiểm tra dữ liệu và chọn nơi lưu của từng loại dữ liệu.", Anywhere),
        ]) { AssessmentOnly = true };

    // ---- macOS ----

    public static readonly Rule MacResetPassword = new("MAC-01", "Đặt lại mật khẩu đăng nhập Mac",
        "Mac cá nhân, còn Tài khoản Apple, quản trị viên khác hoặc khóa khôi phục", "Không còn phương thức xác minh nào", ["A4"],
        "Tệp vẫn còn. Bạn có thể mất quyền mở các mật khẩu lưu trong chuỗi khóa cũ.", "Bạn đăng nhập được, mở được tệp và biết rõ mật khẩu đã lưu còn dùng được không.", "Mac chỉ còn đưa ra lựa chọn xóa máy.",
        s =>
        [
            .. s.Get(Question.OtherAdmin) == Answer.No ? Array.Empty<Step>() :
            [
                new Step("Nếu dùng được một tài khoản quản trị viên khác, đăng nhập tài khoản đó. Vào Cài đặt hệ thống > Người dùng & Nhóm và đặt lại mật khẩu cho tài khoản của bạn.", LockedMac),
            ],
            new("Ở cửa sổ đăng nhập, bấm dấu hỏi cạnh ô mật khẩu nếu có. Chọn “Đặt lại mật khẩu” hoặc “Khởi động lại và hiển thị các tùy chọn đặt lại mật khẩu”.", LockedMac,
                Warning: "Đừng nhập thử nhiều mật khẩu để làm tùy chọn này xuất hiện."),
            new("Nếu không thấy, vào chế độ Khôi phục macOS. " + (s.Get(Question.MacChip) switch
            {
                Answer.AppleSilicon => "Tắt máy, nhấn giữ nút nguồn đến khi hiện tùy chọn khởi động, rồi chọn Tùy chọn > Tiếp tục.",
                Answer.Intel => "Tắt máy, bật lại rồi giữ ngay Command-R đến khi hiện logo Apple.",
                _ => "Máy chip Apple: nhấn giữ nút nguồn đến khi hiện tùy chọn khởi động. Máy Intel: bật máy rồi giữ ngay Command-R.",
            }) + " Khi được hỏi người dùng mà bạn biết mật khẩu, chọn “Bạn quên tất cả mật khẩu?”.", LockedMac, NeedsInternet: true,
                Warning: "Trong chế độ Khôi phục có mục Xóa máy Mac. Không chọn mục đó."),
            new("Xác minh trên Mac bằng Tài khoản Apple hoặc khóa khôi phục, rồi đặt mật khẩu mới.", LockedMac, NeedsInternet: true),
            KeychainStep,
            new("Đăng nhập, mở vài tệp quan trọng, rồi mở ứng dụng Mật khẩu để xem các mật khẩu đã lưu.", LockedMac),
        ]) { EntersCode = true };

    public static readonly Rule FileVaultKey = new("MAC-02", "Tìm khóa khôi phục FileVault",
        "Mac đang hỏi khóa khôi phục FileVault", "Đã tìm hết các nơi mà không có khóa", ["A4"],
        "Giữ nguyên dữ liệu nếu tìm được đúng khóa.", "Ổ đĩa mở và bạn đăng nhập được macOS.", "Không tìm thấy khóa của đúng máy Mac này.",
        s =>
        [
            new("Khóa FileVault gồm 24 chữ và số, tạo ra khi bật FileVault. Khóa này khác với khóa khôi phục Tài khoản Apple.", Anywhere),
            new("Tìm ở nơi bạn cất giấy tờ quan trọng khi thiết lập máy.", Anywhere),
            .. s.Get(Question.MacOsVersion) == Answer.OlderMacOs ? Array.Empty<Step>() :
            [
                new Step("Nếu Mac chạy macOS Tahoe 26 trở lên, mở ứng dụng Mật khẩu trên iPhone, iPad hoặc Mac khác cùng Tài khoản Apple. Tìm “khóa khôi phục” và chọn mục có tên máy Mac này.", OtherDevice, NeedsInternet: true),
            ],
            new("Tự nhập khóa trên máy Mac bị khóa.", LockedMac, Warning: "Không nhập khóa vào ứng dụng này hoặc gửi cho người khác."),
        ]) { EntersCode = true };

    public static readonly Rule MacNewKeychain = new("MAC-03", "Đọc trước khi tạo chuỗi khóa mới",
        "macOS đề nghị tạo chuỗi khóa mới", "Còn nhớ mật khẩu đăng nhập cũ để mở chuỗi khóa cũ", ["A4"],
        "Có thể mất quyền mở các mật khẩu lưu trong chuỗi khóa cũ. Tệp không bị xóa.", "Bạn vào được máy, và đã kiểm tra riêng tệp cùng mật khẩu đã lưu.", "Bạn cần mật khẩu trong chuỗi khóa cũ và chưa có bản sao.",
        _ =>
        [
            new("Kiểm tra mật khẩu đã lưu có trên iPhone, iPad hoặc Mac khác cùng Tài khoản Apple không.", OtherDevice, NeedsInternet: true),
            KeychainStep,
            new("Mở vài tệp quan trọng. Sau đó mở ứng dụng Mật khẩu và kiểm tra riêng các mật khẩu đã lưu.", LockedMac),
        ]);

    public static readonly Rule MacCheckBackup = new("MAC-04", "Kiểm tra Time Machine và liên hệ Apple",
        "Mac không còn khóa hoặc cách xác minh nào", "Còn phương án giữ dữ liệu chưa thử", ["A4"],
        "Bước kiểm tra này không xóa gì.", "Bạn biết có bản sao Time Machine nào và ngày nào.", "Không có bản sao của dữ liệu quan trọng.",
        _ =>
        [
            new("Tìm ổ đĩa Time Machine và xem ngày sao lưu gần nhất trên một máy Mac khác.", OtherDevice),
            new("Mở phần Kiểm tra dữ liệu và chọn nơi lưu của từng loại dữ liệu.", Anywhere),
            new("Liên hệ hỗ trợ của Apple trước khi quyết định việc khác.", OtherDevice, NeedsInternet: true, LinkId: "SUP-A"),
        ]) { AssessmentOnly = true };

    public static readonly Rule MacActivationLock = new("MAC-05", "Xác minh quyền sở hữu với Apple",
        "Mac đang ở màn hình Khóa kích hoạt", "Mac đang hỏi mật khẩu đăng nhập", ["A3"],
        "Không ảnh hưởng thêm đến dữ liệu. Xóa máy lần nữa không gỡ được Khóa kích hoạt.", "Mac kích hoạt xong và vào được màn hình chính.", "Bạn không có Tài khoản Apple và cũng không có bằng chứng mua hàng.",
        _ => AppleActivationSteps("máy Mac")) { AssessmentOnly = true };

    public static readonly IReadOnlyList<Rule> All =
    [
        IdentifyScreen, BackUpWhileOpen, Managed, OutOfScope, WaitItOut,
        IosPreviousPasscode, IosCheckPrevious, IosCheckBackup, IosActivationLock,
        GalaxyPreviousLock, AndroidCheckModel, AndroidCheckBackup, AndroidAccountCheck,
        WindowsForgotPin, WindowsOtherSignIn, WindowsLocalPassword, WindowsLocalRecovery, BitLockerKey, WindowsCheckBackup,
        MacResetPassword, FileVaultKey, MacNewKeychain, MacCheckBackup, MacActivationLock,
    ];

    public static Rule Find(string id) => All.First(r => r.Id == id);

    private static Step KeychainStep => new("Nếu Mac đề nghị tạo chuỗi khóa mới, chỉ đồng ý khi bạn chấp nhận phần có thể mất.", LockedMac,
        Warning: "Các mật khẩu trong chuỗi khóa cũ có thể không mở được nữa, trừ khi sau này bạn nhớ lại mật khẩu cũ.");

    private static IReadOnlyList<Step> AppleActivationSteps(string device) =>
    [
        new($"Tự nhập Tài khoản Apple đã dùng để thiết lập {device} trên chính máy đó.", $"Trên {device} đang bị khóa kích hoạt", NeedsInternet: true),
        new("Nếu không nhớ tài khoản hoặc có bằng chứng mua hàng, bắt đầu yêu cầu hỗ trợ trên trang của Apple.", OtherDevice, NeedsInternet: true, LinkId: "A3"),
    ];
}
