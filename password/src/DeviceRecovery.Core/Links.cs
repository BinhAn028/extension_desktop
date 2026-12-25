namespace DeviceRecovery.Core;

public enum LinkKind
{
    /// <summary>Không có hướng dẫn xóa máy.</summary>
    Support,
    /// <summary>Có nhắc đến việc đặt lại máy nhưng không phải trang hướng dẫn xóa. Phải cảnh báo trước khi mở.</summary>
    MentionsReset,
    /// <summary>Có các bước xóa hoặc đặt lại máy. Chỉ mở được qua <see cref="EraseGuard"/>, kể cả khi trang còn nội dung khác.</summary>
    Erase,
}

public sealed record OfficialLink(string Id, string Title, Uri Uri, LinkKind Kind)
{
    public string Domain => Uri.Host;
}

public sealed record LinkDecision(bool Allowed, Uri? Uri, string Message);

public static class Links
{
    public static readonly DateOnly ReviewedOn = new(2026, 12, 25);

    public static readonly IReadOnlySet<string> AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "support.apple.com", "www.samsung.com", "support.google.com", "support.microsoft.com",
    };

    public static readonly IReadOnlyList<OfficialLink> All =
    [
        Link("A1", "Apple: Dùng mật mã trước đó trong 72 giờ", "https://support.apple.com/vi-vn/105039", LinkKind.MentionsReset),
        Link("A2", "Apple: Đặt lại thiết bị khi quên mật mã", "https://support.apple.com/vi-vn/105090", LinkKind.Erase),
        Link("A3", "Apple: Hỗ trợ Khóa kích hoạt", "https://support.apple.com/vi-vn/108934", LinkKind.Support),
        Link("A4", "Apple: Quên mật khẩu đăng nhập Mac", "https://support.apple.com/vi-vn/102633", LinkKind.Erase),
        Link("S1", "Samsung: Mở khóa Galaxy bằng phương thức trước đó", "https://www.samsung.com/vn/support/mobile-devices/how-to-unlock-your-samsung-galaxy-device-using-the-previous-screen-lock-method/", LinkKind.Support),
        Link("G1", "Google: Không thể mở khóa Android", "https://support.google.com/android/answer/7663172?hl=vi", LinkKind.Erase),
        Link("G2", "Google: Khôi phục tài khoản", "https://support.google.com/accounts/answer/7682439?hl=vi", LinkKind.Support),
        Link("M1", "Microsoft: Đặt lại PIN Windows Hello", "https://support.microsoft.com/vi-vn/windows/security/change-or-reset-your-pin-in-windows", LinkKind.Support),
        Link("M2", "Microsoft: Khôi phục mật khẩu tài khoản cục bộ (tiếng Anh)", "https://support.microsoft.com/en-us/windows/security/change-or-reset-your-local-account-password-in-windows", LinkKind.MentionsReset),
        Link("M3", "Microsoft: Tìm khóa khôi phục BitLocker", "https://support.microsoft.com/vi-vn/windows/security/encryption/find-your-bitlocker-recovery-key", LinkKind.MentionsReset),
        Link("M4", "Microsoft: Đặt lại PC", "https://support.microsoft.com/vi-vn/windows/experience/backup-recovery/reset-your-pc", LinkKind.Erase),
        Link("SUP-A", "Apple: Trang hỗ trợ", "https://support.apple.com/vi-vn", LinkKind.Support),
        Link("SUP-S", "Samsung: Trang hỗ trợ", "https://www.samsung.com/vn/support/", LinkKind.Support),
        Link("SUP-G", "Google: Trang hỗ trợ Android", "https://support.google.com/android?hl=vi", LinkKind.Support),
        Link("SUP-M", "Microsoft: Trang hỗ trợ", "https://support.microsoft.com/vi-vn", LinkKind.Support),
    ];

    private static readonly Dictionary<string, OfficialLink> ById = All.ToDictionary(l => l.Id);

    public static OfficialLink? Find(string id) => ById.GetValueOrDefault(id);

    /// <summary>Trang hỗ trợ chung, dùng được cả khi điều kiện xem hướng dẫn xóa chưa đạt.</summary>
    public static string SupportFor(RecoverySession s) => s.Platform switch
    {
        Platform.IPhone or Platform.Mac => "SUP-A",
        Platform.Windows => "SUP-M",
        _ => s.Get(Question.Brand) == Answer.Samsung ? "SUP-S" : "SUP-G",
    };

    private static OfficialLink Link(string id, string title, string uri, LinkKind kind) => new(id, title, new Uri(uri), kind);
}

/// <summary>Cửa duy nhất để lấy địa chỉ mở bằng trình duyệt. Giao diện không tự tạo địa chỉ.</summary>
public static class LinkGate
{
    public static LinkDecision Request(RecoverySession session, string linkId, DateTimeOffset now)
    {
        if (Links.Find(linkId) is not { } link || link.Uri.Scheme != Uri.UriSchemeHttps || !Links.AllowedHosts.Contains(link.Uri.Host))
            return new(false, null, "Liên kết này không nằm trong danh sách đã duyệt.");

        if (link.Kind == LinkKind.Erase
            && (link.Id != EraseGuard.GuideFor(session.Platform).LinkId || !EraseGuard.Check(session, now).Allowed))
            return new(false, null, "Trang này có hướng dẫn xóa máy. Chỉ mở được ở phần Phương án cuối cùng, khi đã đủ điều kiện bảo vệ dữ liệu.");

        return new(true, link.Uri, "");
    }
}
