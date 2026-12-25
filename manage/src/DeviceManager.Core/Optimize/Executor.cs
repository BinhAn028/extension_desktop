using DeviceManager.Core.Apps;

namespace DeviceManager.Core.Optimize;

/// <param name="FileId">0 khi hệ thống không cung cấp.</param>
public readonly record struct FileIdentity(long Size, DateTime ModifiedUtc, ulong FileId);

public enum ActionStatus { Done, Unverified, Cancelled, Skipped, Failed }

public sealed record ActionOutcome(ActionStatus Status, string Detail)
{
    public string StatusText => Status switch
    {
        ActionStatus.Done => "Hoàn tất",
        ActionStatus.Unverified => "Chưa xác minh",
        ActionStatus.Cancelled => "Đã hủy",
        ActionStatus.Skipped => "Bỏ qua",
        _ => "Lỗi",
    };
}

public interface IFileActions
{
    /// <summary>Null khi tệp không còn.</summary>
    FileIdentity? Identify(string path);
    /// <summary>Lý do không được đụng tới đường dẫn này; null nếu được phép.</summary>
    string? ProtectedReason(string path);
    /// <summary>Chỉ chuyển vào Thùng rác. Nếu ổ không có Thùng rác thì phải từ chối, không được xóa vĩnh viễn.</summary>
    Task<ActionOutcome> TrashAsync(string path);
    /// <summary>Các tiến trình còn sống đúng PID và thời điểm khởi chạy, kèm RAM hiện tại.</summary>
    IReadOnlyDictionary<ProcessKey, long> AliveMemory(IReadOnlyCollection<ProcessKey> keys);
    /// <summary>Yêu cầu đóng như bấm nút X, không ép dừng.</summary>
    Task<ActionOutcome> CloseAsync(IReadOnlyCollection<ProcessKey> keys, CancellationToken stop);
}

public sealed record PlanItem(ActionTarget Target, string Action, string Impact, string Undo);

/// <summary>Bản xem trước. Không sửa được: mỗi thay đổi lựa chọn tạo bản mới và phải xác nhận lại (OPT-08).</summary>
public sealed record Plan(IReadOnlyList<PlanItem> Items, IReadOnlyList<(ActionTarget Target, string Reason)> Blocked)
{
    public long FileBytes => Items.Sum(i => (i.Target as FileTarget)?.Identity.Size ?? 0);
    public long AppBytes => Items.Sum(i => (i.Target as AppTarget)?.Memory ?? 0);

    /// <param name="runningPaths">Tệp chạy của các ứng dụng đang mở, để chặn việc bỏ tệp đang dùng.</param>
    public static Plan Create(IEnumerable<(Suggestion Suggestion, ActionTarget Target)> chosen, IEnumerable<string> runningPaths)
    {
        var running = runningPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = new List<PlanItem>();
        var blocked = new List<(ActionTarget, string)>();
        foreach (var (suggestion, target) in chosen.Where(c => c.Suggestion.Kind == ActionKind.Direct).DistinctBy(c => c.Target.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (target is FileTarget file && running.Contains(file.Path)) blocked.Add((target, "Tệp này là ứng dụng đang chạy. Hãy đóng ứng dụng rồi phân tích lại."));
            else items.Add(new PlanItem(target, target is FileTarget ? "Chuyển vào Thùng rác" : "Yêu cầu đóng bình thường", suggestion.Impact, suggestion.Undo));
        }
        return new Plan(items, blocked);
    }

    public Plan Without(ActionTarget target) => this with { Items = [.. Items.Where(i => i.Target.Id != target.Id)] };
}

public sealed record ItemResult(PlanItem Item, ActionOutcome Outcome);

public static class Executor
{
    /// <summary>Chạy tuần tự, kiểm tra lại từng đối tượng ngay trước khi làm (OPT-09, OPT-11).</summary>
    public static async Task<IReadOnlyList<ItemResult>> RunAsync(Plan plan, IFileActions actions, IProgress<ItemResult>? progress, CancellationToken stop)
    {
        var results = new List<ItemResult>();
        foreach (var item in plan.Items)
        {
            ActionOutcome outcome;
            try
            {
                outcome = stop.IsCancellationRequested ? new ActionOutcome(ActionStatus.Cancelled, "Lượt chạy đã dừng trước mục này.") : item.Target switch
                {
                    FileTarget file => await TrashAsync(file, actions),
                    AppTarget app => await CloseAsync(app, actions, stop),
                    _ => new ActionOutcome(ActionStatus.Skipped, "Không có cách xử lý trực tiếp."),
                };
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                outcome = new ActionOutcome(ActionStatus.Failed, e.Message);
            }
            var result = new ItemResult(item, outcome);
            results.Add(result);
            progress?.Report(result);
        }
        return results;
    }

    private static async Task<ActionOutcome> TrashAsync(FileTarget file, IFileActions actions)
    {
        if (actions.ProtectedReason(file.Path) is { } reason) return new ActionOutcome(ActionStatus.Skipped, reason);
        if (actions.Identify(file.Path) is not { } now) return new ActionOutcome(ActionStatus.Skipped, "Tệp không còn ở vị trí cũ. Hãy quét lại.");
        if (now.Size != file.Identity.Size || now.ModifiedUtc != file.Identity.ModifiedUtc || (file.Identity.FileId != 0 && now.FileId != file.Identity.FileId))
            return new ActionOutcome(ActionStatus.Skipped, "Tệp đã thay đổi sau khi quét. Hãy quét lại rồi chọn lại.");
        return await actions.TrashAsync(file.Path);
    }

    private static async Task<ActionOutcome> CloseAsync(AppTarget app, IFileActions actions, CancellationToken stop)
    {
        var alive = actions.AliveMemory(app.Processes);
        if (alive.Count == 0) return new ActionOutcome(ActionStatus.Skipped, "Ứng dụng đã thoát trước đó hoặc đã khởi động lại. Hãy phân tích lại.");
        if (alive.Values.Sum() < app.Memory / 2)
            return new ActionOutcome(ActionStatus.Skipped, "Ứng dụng đang dùng ít RAM hơn nhiều so với lúc phân tích. Hãy phân tích lại.");
        return await actions.CloseAsync([.. alive.Keys], stop);
    }
}
