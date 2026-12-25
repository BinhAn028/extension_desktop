namespace DeviceRecovery.Core;

/// <summary>Kết quả ở mục 1.1. Phần nào chủ máy chưa xác nhận thì không được suy ra là thành công.</summary>
public static class Outcomes
{
    public static Outcome Classify(ResultInfo r) => r switch
    {
        { SignIn: SignInResult.NotConfirmed } => Outcome.Unknown,
        { SignIn: SignInResult.StillLocked } => Outcome.NotUsable,

        { Erase: EraseResult.Erased } => r.RestoredData switch
        {
            DataResult.All => Outcome.RestoredFromBackup,
            DataResult.Partial => Outcome.RestoredPartlyFromBackup,
            DataResult.None => Outcome.SetUpAsNew,
            _ => Outcome.UsableDataNotVerified,
        },
        // Tùy chọn “Giữ tệp của tôi” của Windows vẫn xóa ứng dụng và cài đặt, nên không phải giữ nguyên dữ liệu gốc.
        { Erase: EraseResult.ResetKeepingFiles, OriginalData: DataResult.All or DataResult.Partial } => Outcome.KeptPartOfOriginalData,

        { Erase: EraseResult.NotErased, NewCode: NewCodeResult.Set or NewCodeResult.NotRequired } => r switch
        {
            { OriginalData: DataResult.Partial } => Outcome.KeptPartOfOriginalData,
            { OriginalData: DataResult.All, SavedPasswords: DataResult.Partial or DataResult.None } => Outcome.KeptPartOfOriginalData,
            { OriginalData: DataResult.All } => Outcome.KeptOriginalData,
            _ => Outcome.UsableDataNotVerified,
        },
        _ => Outcome.UsableDataNotVerified,
    };

    public static string Title(Outcome outcome) => outcome switch
    {
        Outcome.KeptOriginalData => "Dùng lại được, giữ dữ liệu gốc",
        Outcome.KeptPartOfOriginalData => "Dùng lại được, giữ một phần dữ liệu gốc",
        Outcome.RestoredFromBackup => "Dùng lại được, phục hồi đầy đủ từ bản sao lưu",
        Outcome.RestoredPartlyFromBackup => "Dùng lại được, phục hồi một phần từ bản sao lưu",
        Outcome.SetUpAsNew => "Dùng lại được, thiết lập như mới. Dữ liệu trên máy đã mất",
        Outcome.UsableDataNotVerified => "Dùng lại được, chưa xác minh dữ liệu",
        Outcome.NotUsable => "Chưa dùng lại được",
        _ => "Chưa rõ kết quả",
    };

    public static IReadOnlyList<string> NextSteps(RecoverySession session)
    {
        var r = session.Result;
        List<string> steps = [];
        switch (Classify(r))
        {
            case Outcome.Unknown:
                steps.Add("Khi biết kết quả, xác nhận máy đã vào được hay chưa.");
                if (session.DriveUnlocked) steps.Add("Ổ đĩa đã mở nhưng chưa phải là đã đăng nhập Windows. Hãy chọn lại màn hình đang hiện.");
                break;
            case Outcome.NotUsable when session.WasErased:
                steps.Add("Xác minh tài khoản đã gắn với máy theo hướng dẫn trong phần Phương án. Xóa máy lần nữa không giải quyết được bước này.");
                break;
            case Outcome.NotUsable:
                steps.Add("Quay lại phần Phương án để xem cách còn lại hoặc nơi hỗ trợ.");
                break;
            default:
                if (r.NewCode is NewCodeResult.NotSetYet or NewCodeResult.NotConfirmed && r.Erase != EraseResult.Erased)
                    steps.Add("Đặt mã mới nếu máy yêu cầu, rồi xác nhận lại.");
                if (r.Erase == EraseResult.NotConfirmed) steps.Add("Cho biết máy có bị xóa hoặc đặt lại không.");
                if (r is { Erase: EraseResult.NotErased or EraseResult.ResetKeepingFiles, OriginalData: DataResult.NotChecked })
                    steps.Add("Mở vài dữ liệu quan trọng trên máy để kiểm tra.");
                if (r is { Erase: EraseResult.Erased, RestoredData: DataResult.NotChecked })
                    steps.Add("Kiểm tra dữ liệu đã phục hồi từ bản sao lưu, hoặc cho biết bạn đã thiết lập như mới.");
                if (session.Platform == Platform.Mac && r.Erase == EraseResult.NotErased && r.SavedPasswords == DataResult.NotChecked)
                    steps.Add("Mở ứng dụng Mật khẩu để kiểm tra riêng các mật khẩu đã lưu.");
                steps.Add("Sao lưu máy ngay khi đã ổn định, và cất mã mới ở nơi chỉ bạn biết.");
                break;
        }
        return steps;
    }
}
