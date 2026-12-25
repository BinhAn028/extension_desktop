using DeviceManager.Core.Android;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Network;
using DeviceManager.Core.Storage;

namespace DeviceManager.Core.Optimize;

/// <summary>Chỉ <see cref="Direct"/> được chọn hàng loạt (OPT-07).</summary>
public enum ActionKind { Direct, OpenSettings, Guide, NeedsPermission, Unsupported }

public abstract record ActionTarget(string Id, string Name, string Detail);

public sealed record FileTarget(string Path, FileIdentity Identity)
    : ActionTarget("file:" + Path, System.IO.Path.GetFileName(Path), $"{Display.Bytes(Identity.Size)} · sửa {Identity.ModifiedUtc.ToLocalTime():dd/MM/yyyy} · {Path}");

public sealed record AppTarget(string Key, string AppName, string? Path, IReadOnlyList<ProcessKey> Processes, long Memory)
    : ActionTarget("app:" + Key, AppName, $"{Processes.Count} tiến trình · {Display.Bytes(Memory)} RAM");

/// <param name="Priority">Nhỏ hơn là gấp hơn: 0 nguy cơ mất dữ liệu hoặc quá nhiệt, 1 máy chậm, 2 dung lượng, 3 thông tin.</param>
public sealed record Suggestion(string Id, int Priority, ActionKind Kind, string Title, string Evidence, string Action, string Impact, string Undo,
    IReadOnlyList<ActionTarget> Targets, string? SettingsUri = null, string? KindReason = null)
{
    public string PriorityText => Priority switch { 0 => "Cần xử lý sớm", 1 => "Máy chậm", 2 => "Dung lượng", _ => "Thông tin" };
    public string KindText => Kind switch
    {
        ActionKind.Direct => "Áp dụng trực tiếp",
        ActionKind.OpenSettings => "Mở cài đặt",
        ActionKind.Guide => "Hướng dẫn",
        ActionKind.NeedsPermission => "Cần quyền",
        _ => "Không hỗ trợ",
    };
}

public sealed record AnalysisInput(DateTimeOffset Now, IReadOnlyList<DriveSpace> Drives, ScanResult? Scan, ProcessTracker Tracker, NetworkReport? Network,
    IReadOnlyCollection<string> PickedFiles, IReadOnlyCollection<string> MovedFiles, Func<string, string?> ProtectedReason);

public static class SuggestionRules
{
    public const int MaxTargets = 50;
    private const string TrashUndo = "Mở Thùng rác, chọn tệp rồi bấm Khôi phục.";
    private const string TrashImpact = "Tệp rời khỏi vị trí hiện tại. Thùng rác vẫn chiếm chỗ cho đến khi bạn tự dọn. Nếu tệp nằm trong thư mục đồng bộ đám mây, bản trên đám mây cũng bị gỡ theo.";

    public static IReadOnlyList<Suggestion> Build(AnalysisInput input)
    {
        var list = new List<Suggestion>();
        foreach (var drive in input.Drives.Where(d => d.FreePercent < 10))
            list.Add(new Suggestion("disk:" + drive.Name, drive.FreePercent < 2 ? 0 : 2, ActionKind.OpenSettings, $"Ổ {drive.Name} sắp đầy",
                $"Còn trống {Display.Bytes(drive.Free)} trong {Display.Bytes(drive.Total)} ({drive.FreePercent:0.#}%).",
                "Mở cài đặt bộ nhớ của Windows để xem mục có thể dọn. Quét ổ ở trang Dung lượng để thấy tệp cụ thể.",
                "Chỉ mở cài đặt, chưa thay đổi gì.", "Không cần.", [], "ms-settings:storagesense"));

        if (input.Scan is { } scan)
        {
            var moved = input.MovedFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var picked = input.PickedFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
            AddFiles("picked", "Tệp bạn đã chọn ở trang Dung lượng", 0, i => picked.Contains(scan.FilePath(i)));
            // AppData chứa bộ cài mà ứng dụng còn cần để cập nhật, sửa hoặc gỡ (Package Cache, OneDriveSetup.exe), nên không tự gợi ý.
            AddFiles("installers", "Bộ cài không sửa đổi trên 30 ngày", 0,
                i => scan.Files[i].Category == Category.Installer && scan.Files[i].ModifiedUtc < input.Now.UtcDateTime.AddDays(-30) && scan.FilePath(i) is var path &&
                     !picked.Contains(path) && !path.Split(Path.DirectorySeparatorChar).Contains("AppData", StringComparer.OrdinalIgnoreCase));
            if (input.Drives.Any(d => d.FreePercent < 15 && scan.Roots.Any(r => Scanner.IsSameOrInside(r, d.Name))))
                AddFiles("videos", "Video lớn trên ổ sắp đầy", 500L << 20, i => scan.Files[i].Category == Category.Video && !picked.Contains(scan.FilePath(i)));

            void AddFiles(string id, string title, long minSize, Func<int, bool> match)
            {
                var found = Enumerable.Range(0, scan.Files.Count).Where(i => scan.Files[i].Size >= minSize && match(i) && !moved.Contains(scan.FilePath(i)))
                    .OrderByDescending(i => scan.Files[i].Size).ThenBy(scan.FilePath, StringComparer.Ordinal)
                    .Where(i => input.ProtectedReason(scan.FilePath(i)) is null).Take(MaxTargets + 1).ToList();
                if (found.Count == 0) return;
                var shown = found.Take(MaxTargets).ToList();
                var targets = shown.Select(i => (ActionTarget)new FileTarget(scan.FilePath(i), new FileIdentity(scan.Files[i].Size, scan.Files[i].ModifiedUtc, scan.Files[i].FileId))).ToList();
                list.Add(new Suggestion(id, 2, ActionKind.Direct, title,
                    $"{(found.Count > MaxTargets ? $"{MaxTargets} tệp lớn nhất" : $"{shown.Count} tệp")}, tổng kích thước logic {Display.Bytes(shown.Sum(i => scan.Files[i].Size))}. " +
                    $"Theo lần quét lúc {scan.StartedAt:HH:mm}{(scan.Completeness == ScanCompleteness.Complete ? "" : ", kết quả một phần")}.",
                    "Chuyển từng tệp bạn chọn vào Thùng rác.", TrashImpact, TrashUndo, targets));
            }
        }

        AddApps(list, input);

        if (input.Network is { } network)
        {
            var dns = network.Steps.FirstOrDefault(s => s.Name == NetworkReport.DnsStep);
            var failed = network.Steps.Any(s => s.Status == StepStatus.Failed);
            var lanFine = network.Lan is { Median: < 20, TimedOut: 0 };
            if (failed || dns?.Milliseconds > 200 || network.Internet?.Median > 150)
                list.Add(new Suggestion("network", 1, ActionKind.Guide, failed ? "Một bước kết nối bị lỗi" : "Kết nối ra ngoài chậm",
                    $"{network.Conclusion} DNS: {(dns?.Status == StepStatus.Ok ? Display.Ms(dns.Milliseconds) : "lỗi")}. Đo lúc {network.Time:HH:mm}, đích {network.Target.Host}." +
                    (network.Internet is { Received: > 0 } i ? $" Độ trễ ra ngoài: {Display.Ms(i.Median)}." : "") + (lanFine ? $" Router phản hồi ổn ({Display.Ms(network.Lan!.Median)})." : ""),
                    "Đổi sang kết nối khác, ví dụ điểm phát di động, rồi chạy lại ở trang Mạng với cùng đích trước khi kết luận nguyên nhân.",
                    "Không thay đổi gì trên máy.", "Không cần.", []));
        }

        var missing = new List<string>();
        if (input.Scan is null) missing.Add("chưa quét dung lượng");
        else if (input.Scan.Completeness != ScanCompleteness.Complete) missing.Add("lần quét dung lượng chưa trọn vẹn");
        else if (input.Scan.SkippedByReason.Any(s => s.Key is SkipReason.Denied or SkipReason.Unreadable)) missing.Add("một số thư mục không đọc được khi quét");
        if (Pressure.Of(input.Tracker.System).Observed < Pressure.MinimumWindow) missing.Add("theo dõi ứng dụng chưa đủ 30 giây");
        if (input.Network is null) missing.Add("chưa kiểm tra mạng");
        if (missing.Count > 0)
            list.Add(new Suggestion("missing", 3, ActionKind.Guide, "Chưa đủ dữ liệu để kết luận", $"Còn thiếu: {string.Join("; ", missing)}.",
                "Mở các trang tương ứng để đo thêm rồi bấm Phân tích lại.", "Không thay đổi gì trên máy.", "Không cần.", []));

        return [.. list.OrderBy(s => s.Priority)];
    }

    /// <summary>Chỉ gợi ý khi ứng dụng tải nặng cùng lúc toàn máy chịu áp lực (OPT-02).</summary>
    private static void AddApps(List<Suggestion> list, AnalysisInput input)
    {
        var pressure = Pressure.Of(input.Tracker.System);
        if (!pressure.Cpu && !pressure.Memory) return;
        var total = input.Tracker.System[^1].TotalMemory;
        var heavy = input.Tracker.Groups().Where(g => g.State != ProcessState.Service && g.Samples >= 10 &&
                ((pressure.Cpu && g.Cpu.Median >= 15) || (pressure.Memory && g.Memory.Median >= 0.05 * total)))
            .OrderByDescending(g => pressure.Cpu ? g.Cpu.Median : g.Memory.Median).ToList();
        // Tệp chạy nằm trong thư mục Windows là thành phần hệ thống: không gợi ý đóng.
        var closable = heavy.Where(g => g is { State: ProcessState.Window, Path: { } p } && input.ProtectedReason(p) != SystemComponent).ToList();
        if (closable.Count > 0)
            list.Add(new Suggestion("apps", 1, ActionKind.Direct, "Ứng dụng tải nặng khi máy đang chịu áp lực",
                $"{pressure.Text} " + string.Join(" ", closable.Select(g => $"{g.Name}: CPU trung vị {g.Cpu.Median:0.#}%, đỉnh {g.Cpu.Peak:0.#}%; RAM trung vị {Display.Bytes(g.Memory.Median)}, đỉnh {Display.Bytes(g.Memory.Peak)}.")),
                "Lưu công việc trước, rồi yêu cầu đóng ứng dụng ít dùng như khi bấm nút X.",
                "Ứng dụng đóng lại. Nếu có tài liệu chưa lưu, ứng dụng sẽ tự hỏi bạn.", "Mở lại ứng dụng. Không bảo đảm khôi phục phiên làm việc.",
                [.. closable.Select(g => new AppTarget(g.Key, g.Name, g.Path, [.. g.Members.Select(m => m.Key)], (long)g.Memory.Current))]));

        var others = heavy.Except(closable).ToList();
        if (others.Count > 0)
            list.Add(new Suggestion("background", 1, ActionKind.OpenSettings, "Tiến trình chạy nền hoặc thành phần hệ thống đang tải nặng",
                $"{pressure.Text} " + string.Join(" ", others.Select(g => $"{g.Name}: CPU trung vị {g.Cpu.Median:0.#}%, RAM trung vị {Display.Bytes(g.Memory.Median)}.")),
                "Mở cài đặt khởi động cùng Windows để tự tắt mục không cần. Không nên tắt thành phần hệ thống.",
                "Chỉ mở cài đặt, chưa thay đổi gì.", "Không cần.", [], "ms-settings:startupapps", "Không có cửa sổ để yêu cầu đóng bình thường."));
    }

    public const string SystemComponent = "Thành phần của hệ điều hành";

    public static IReadOnlyList<Suggestion> BuildAndroid(AndroidSample? sample)
    {
        var list = new List<Suggestion>();
        if (sample?.ThermalStatus is >= 3 and var status)
            list.Add(new Suggestion("thermal", 0, ActionKind.Guide, "Điện thoại đang quá nóng", $"Android báo mức nhiệt: {AndroidSample.ThermalText(status)}.",
                "Dừng phiên điều khiển, tắt ứng dụng nặng, để máy nguội rồi đo lại trong điều kiện tương đương.", "Không thay đổi gì từ máy tính.", "Không cần.", []));
        if (sample is { AvailableMemory: { } available, TotalMemory: { } total } && available < total / 10)
            list.Add(new Suggestion("memory", 1, ActionKind.Guide, "RAM khả dụng trên điện thoại thấp", $"Còn {Display.Bytes(available)} trong {Display.Bytes(total)} ở một lần đọc.",
                "Đây chỉ là một thời điểm. Ghi một tác vụ ở trang Điều khiển để xem có kéo dài không, rồi tự đóng ứng dụng ít dùng trên điện thoại.", "Không thay đổi gì từ máy tính.", "Không cần.", []));
        if (sample is null)
            list.Add(new Suggestion("missing", 3, ActionKind.Guide, "Chưa có số đo từ điện thoại", "Chưa đọc được mẫu nào qua USB.", "Kiểm tra cáp và quyền gỡ lỗi USB, rồi bấm Phân tích lại.", "Không thay đổi gì.", "Không cần.", []));
        return [.. list.OrderBy(s => s.Priority)];
    }
}
