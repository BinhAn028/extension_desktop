namespace DeviceRecovery.Core;

public sealed record GuardCondition(string Text, bool Met, string WhatToDo);

/// <param name="ReadyToAcknowledge">Mọi điều kiện đã đạt, chỉ còn chờ chủ máy xác nhận nguy cơ mất dữ liệu.</param>
/// <param name="Allowed">Được mở hướng dẫn của hãng.</param>
public sealed record GuardResult(IReadOnlyList<GuardCondition> Conditions, bool ReadyToAcknowledge, bool Allowed);

public sealed record EraseGuide(string LinkId, string Title, string CheckAfterwards);

/// <summary>
/// Điều kiện ở mục 6.1. Luôn tính lại từ trạng thái phiên, không lưu kết quả,
/// nên quay lại hay mở thẳng một bước đều không bỏ qua được. Ứng dụng không tự xóa máy.
/// </summary>
public static class EraseGuard
{
    public static EraseGuide GuideFor(Platform platform) => platform switch
    {
        Platform.IPhone => new("A2", "Xóa và thiết lập lại iPhone theo Apple", "Nếu iPhone hiện Khóa kích hoạt, dừng lại và xác minh quyền sở hữu với Apple. Đừng xóa lần nữa."),
        Platform.Android => new("G1", "Xóa và thiết lập lại điện thoại theo Google và hãng máy", "Nếu máy hỏi tài khoản Google trước đó, khôi phục tài khoản. Đừng xóa lần nữa."),
        Platform.Windows => new("M4", "Đặt lại PC theo Microsoft", "Kiểm tra bạn vào được Windows. Phân biệt tệp còn giữ trên máy với tệp lấy từ bản sao lưu."),
        _ => new("A4", "Xóa và cài lại macOS theo Apple", "Kiểm tra Mac đã kích hoạt và đăng nhập được. Nếu hiện Khóa kích hoạt, xác minh với Apple. Đừng xóa lần nữa."),
    };

    public static GuardResult Check(RecoverySession session, DateTimeOffset now)
    {
        var plan = Planner.Build(session, now);
        var untried = plan.Active.Where(p => !p.Rule.AssessmentOnly).Select(p => p.Rule.Title).ToList();
        var unresolved = Questions.Unresolved(session)
            .Where(q => Questions.Find(q).UnknownCanBeAccepted)
            .Select(q => Questions.Find(q).Text).ToList();
        var accountReady = session.Get(Question.AccountType) == Answer.LocalAccount
            || session.Get(Question.CanVerifyAccount) is Answer.Yes or Answer.NotLinked;

        GuardCondition[] conditions =
        [
            new("Bạn đã tắt “Chỉ xem cách giữ dữ liệu” và tự mở phần này", !session.KeepDataOnly && session.EraseBranchOpened,
                "Tắt lựa chọn này trong phần Kiểm tra dữ liệu nếu bạn thật sự muốn xem cách xóa máy."),
            new("Máy đang hỏi mã khóa màn hình, và do bạn sở hữu", !plan.MustStop && Questions.IsLockScreen(session.Get(Question.Screen)),
                "Xóa máy không giải quyết được trường hợp này. Xem lại loại màn hình hoặc liên hệ nơi hỗ trợ."),
            new("Máy không bắt chờ", session.Get(Question.Waiting) != Answer.Yes, "Chờ hết thời gian máy đang báo."),
            new("Đã xem hết các cách giữ dữ liệu", untried.Count == 0, $"Còn chưa xem: {string.Join("; ", untried)}."),
            new("Không còn câu hỏi bỏ trống có thể đổi kết quả", unresolved.Count == 0, $"Trả lời, hoặc xác nhận đã kiểm tra mà vẫn không rõ: {string.Join(" ", unresolved)}"),
            new("Tài khoản cần để kích hoạt lại máy đã sẵn sàng", accountReady, "Khôi phục tài khoản trước. Thiếu tài khoản, máy có thể vẫn bị khóa sau khi xóa."),
            new("Đã ghi nơi lưu của dữ liệu quan trọng", DataSummary.Build(session).Complete, "Chọn dữ liệu quan trọng và nơi lưu của từng loại, hoặc cho biết không có gì cần giữ."),
        ];
        var ready = conditions.All(c => c.Met);
        return new GuardResult(conditions, ready, ready && session.EraseAcknowledged);
    }
}
