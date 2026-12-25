using DeviceManager.Core.Android;
using DeviceManager.Core.Apple;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Hardware;
using DeviceManager.Core.Network;
using DeviceManager.Core.Storage;

namespace DeviceManager.Core.Optimize;

/// <summary>Chỉ <see cref="Direct"/> được chọn hàng loạt (OPT-07).</summary>
public enum ActionKind { Direct, OpenSettings, OpenTrash, Guide, NeedsPermission, Unsupported }

public abstract record ActionTarget(string Id, string Name, string Detail)
{
    /// <summary>Con số để so các dòng với nhau, hiện ở cột riêng nên không lặp lại trong <see cref="Detail"/>.</summary>
    public abstract string Amount { get; }
}

public sealed record FileTarget(string Path, FileIdentity Identity)
    : ActionTarget("file:" + Path, System.IO.Path.GetFileName(Path), $"Sửa {Identity.ModifiedUtc.ToLocalTime():dd/MM/yyyy} · {Path}")
{
    public override string Amount => Display.Bytes(Identity.Size);
}

public sealed record AppTarget(string Key, string AppName, string? Path, IReadOnlyList<ProcessKey> Processes, long Memory)
    : ActionTarget("app:" + Key, AppName, $"{Processes.Count} tiến trình")
{
    public override string Amount => $"{Display.Bytes(Memory)} RAM";
}

/// <summary>Một dòng số liệu cụ thể trong thẻ, ví dụ một thư mục hay một ứng dụng.</summary>
/// <param name="Percent">Độ dài thanh so sánh; null thì không vẽ.</param>
public sealed record SuggestionPart(string Name, string Note, string Amount, double? Percent);

/// <param name="Evidence">Số đo đầy đủ, hiện khi mở Chi tiết. Phần luôn hiện là <see cref="Value"/> và <see cref="Brief"/>.</param>
/// <param name="Priority">Nhỏ hơn là gấp hơn: 0 nguy cơ mất dữ liệu hoặc quá nhiệt, 1 máy chậm, 2 dung lượng, 3 thông tin.</param>
public sealed record Suggestion(string Id, int Priority, ActionKind Kind, string Title, string Evidence, string Action, string Impact, string Undo,
    IReadOnlyList<ActionTarget> Targets, string? SettingsUri = null, string? KindReason = null)
{
    public const string NoUndo = "Không cần.";

    /// <summary>Con số đáng chú ý nhất, null khi vấn đề không gói được trong một số.</summary>
    public string? Value { get; init; }
    /// <summary>Một câu ngắn cho biết nên làm gì.</summary>
    public string Brief { get; init; } = "";
    /// <summary>Phần đã dùng, chỉ khi có trần 100%.</summary>
    public double? Percent { get; init; }
    /// <summary>Những thứ lớn nhất làm nên con số ở trên.</summary>
    public IReadOnlyList<SuggestionPart> Parts { get; init; } = [];
    /// <summary>Các bước làm theo thứ tự; trống thì dùng <see cref="Action"/>.</summary>
    public IReadOnlyList<string> Steps { get; init; } = [];
    /// <summary>Phần người dùng có thể xem lại để dọn. Không phải số chắc chắn lấy lại được.</summary>
    public long? Reviewable { get; init; }
    /// <summary>Thư mục hoặc tệp để mở trong trình quản lý tệp.</summary>
    public string? Folder { get; init; }
    /// <summary>Ổ nên quét để biết thêm.</summary>
    public string? ScanRoot { get; init; }
    /// <summary>Đứng đầu nhóm vì là vấn đề, các thẻ khác là cách xử lý.</summary>
    public bool IsFirst { get; init; }

    public string PriorityText => Priority switch { 0 => "Cần xử lý sớm", 1 => "Máy chậm", 2 => "Dung lượng", _ => "Nên xem thêm" };
    public string KindText => Kind switch
    {
        ActionKind.Direct => "Áp dụng trực tiếp",
        ActionKind.OpenSettings => "Mở cài đặt",
        ActionKind.OpenTrash => "Mở Thùng rác",
        ActionKind.Guide => "Hướng dẫn",
        ActionKind.NeedsPermission => "Cần quyền",
        _ => "Không hỗ trợ",
    };
}

public sealed record AnalysisInput(DateTimeOffset Now, IReadOnlyList<DriveSpace> Drives, ScanResult? Scan, ProcessTracker Tracker, NetworkReport? Network,
    IReadOnlyCollection<string> PickedFiles, IReadOnlyCollection<string> MovedFiles, Func<string, string?> ProtectedReason)
{
    public IReadOnlyList<DiskHealth> Disks { get; init; } = [];
    public TrashInfo? Trash { get; init; }
    public IReadOnlyList<PlaceUsage> Places { get; init; } = [];
    public IReadOnlyList<StartupItem> Startup { get; init; } = [];
    public IReadOnlyList<InstalledApp> Installed { get; init; } = [];
    public SystemState? System { get; init; }
}

public static partial class SuggestionRules
{
    public const int MaxTargets = 50;
    public const string Picked = "picked";
    /// <summary>Thùng rác nhỏ hơn mức này thì dọn cũng không đáng kể.</summary>
    public const long LargeTrash = 1L << 30;
    private const string TrashUndo = "Mở Thùng rác, chọn tệp rồi bấm Khôi phục.";
    private const string TrashImpact = "Tệp rời khỏi vị trí hiện tại. Thùng rác vẫn chiếm chỗ cho đến khi bạn tự dọn. Nếu tệp nằm trong thư mục đồng bộ đám mây, bản trên đám mây cũng bị gỡ theo.";

    public static IReadOnlyList<Suggestion> Build(AnalysisInput input)
    {
        var list = new List<Suggestion>();
        AddDrives(list, input);

        foreach (var disk in input.Disks.Where(d => d.Problem is not null))
            list.Add(new Suggestion("health:" + disk.Model, 0, ActionKind.Guide, $"Ổ {disk.Model} có dấu hiệu hỏng", $"{disk.Problem} {disk.Detail}",
                "Sao lưu dữ liệu quan trọng sang ổ khác ngay, rồi mang máy đi kiểm tra hoặc thay ổ.", "Không thay đổi gì trên máy.", Suggestion.NoUndo, [])
                { Value = "Nên sao lưu ngay", Brief = disk.Problem! });
        foreach (var disk in input.Disks.Where(d => d.Problem is null && d.IsTooHot))
            list.Add(new Suggestion("hot:" + disk.Model, 0, ActionKind.Guide, $"Ổ {disk.Model} đang quá nóng", $"{disk.Summary}.",
                "Dừng việc chép tệp lớn, kiểm tra quạt và khe thoáng khí, để máy nguội rồi phân tích lại.", "Không thay đổi gì trên máy.", Suggestion.NoUndo, [])
                { Value = disk.Celsius is { } c ? $"{c} °C" : null, Brief = "Ngừng chép tệp lớn và để máy nguội." });
        if (input.Trash is { Bytes: >= LargeTrash } trash)
            list.Add(new Suggestion("trash", 2, ActionKind.OpenTrash, "Thùng rác đang chiếm chỗ", $"{trash.Items:#,0} mục trong Thùng rác của mọi ổ vẫn chiếm chỗ.",
                "Mở Thùng rác, xem lại rồi tự dọn nếu không còn cần. Device Manager không tự dọn.", "Chỉ mở Thùng rác. Khi bạn dọn, các mục đó bị xóa vĩnh viễn.", "Trước khi dọn: chọn tệp rồi bấm Khôi phục.", [])
                {
                    Value = Display.Bytes(trash.Bytes), Reviewable = trash.Bytes, Brief = $"{trash.Items:#,0} mục đã xóa nhưng chưa trả lại dung lượng.",
                    Parts = [.. trash.ByDrive.OrderByDescending(d => d.Value).Select(d => new SuggestionPart($"Trên ổ {Letter(d.Key)}", "", Display.Bytes(d.Value), 100.0 * d.Value / trash.Bytes))],
                    Steps = ["Bấm Mở Thùng rác, sắp theo Kích thước.", "Thứ còn cần: chọn rồi bấm Khôi phục.", "Còn lại: tự bấm Dọn sạch Thùng rác. Device Manager không tự dọn."],
                });

        var moved = input.MovedFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var listed = new HashSet<string>(moved, StringComparer.OrdinalIgnoreCase); // Mỗi tệp chỉ nằm ở một thẻ.
        if (input.Scan is { } scan)
        {
            var picked = input.PickedFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (picked.Count > 0) AddFiles(Picked, "Tệp bạn đã chọn ở trang Dung lượng", 0, i => picked.Contains(scan.FilePath(i)));
            // AppData chứa bộ cài mà ứng dụng còn cần để cập nhật, sửa hoặc gỡ (Package Cache, OneDriveSetup.exe), nên không tự gợi ý.
            AddFiles("installers", "Bộ cài không sửa đổi trên 30 ngày", 0,
                i => scan.Files[i].Category == Category.Installer && scan.Files[i].ModifiedUtc < input.Now.UtcDateTime.AddDays(-30) && scan.FilePath(i) is var path &&
                     !picked.Contains(path) && !path.Split(Path.DirectorySeparatorChar).Contains("AppData", StringComparer.OrdinalIgnoreCase));
            if (input.Drives.Any(d => d.FreePercent < 15 && scan.Roots.Any(r => Scanner.IsSameOrInside(r, d.Name))))
                AddFiles("videos", "Video lớn trên ổ sắp đầy", 500L << 20, i => scan.Files[i].Category == Category.Video && !picked.Contains(scan.FilePath(i)));
            AddFiles("archives", "Tệp nén lớn để lâu", PlaceUsage.LargeFile, i => scan.Files[i].Category == Category.Archive && IsOld(i) && !InAppData(i));
            AddFiles("logs", "Nhật ký và tệp báo lỗi lớn", 50L << 20, i => scan.Files[i].Category == Category.Log && !InAppData(i));
            AddLookalikes(list, input, scan, moved);

            bool IsOld(int i) => scan.Files[i].ModifiedUtc < input.Now.UtcDateTime.AddDays(-PlaceUsage.OldDays);
            bool InAppData(int i) => scan.FilePath(i).Split(Path.DirectorySeparatorChar).Contains("AppData", StringComparer.OrdinalIgnoreCase);

            void AddFiles(string id, string title, long minSize, Func<int, bool> match)
            {
                var found = Enumerable.Range(0, scan.Files.Count).Where(i => scan.Files[i].Size >= minSize && match(i) && !listed.Contains(scan.FilePath(i)))
                    .OrderByDescending(i => scan.Files[i].Size).ThenBy(scan.FilePath, StringComparer.Ordinal)
                    .Where(i => input.ProtectedReason(scan.FilePath(i)) is null).Take(MaxTargets + 1).ToList();
                if (found.Count == 0) return;
                var shown = found.Take(MaxTargets).ToList();
                var targets = shown.Select(i => (ActionTarget)TargetOf(scan, i)).ToList();
                listed.UnionWith(shown.Select(scan.FilePath));
                list.Add(new Suggestion(id, 2, ActionKind.Direct, title,
                    $"{(found.Count > MaxTargets ? $"{MaxTargets} tệp lớn nhất" : $"{shown.Count} tệp")}, tổng kích thước logic {Display.Bytes(shown.Sum(i => scan.Files[i].Size))}. " +
                    $"Theo lần quét lúc {scan.StartedAt:HH:mm}{(scan.Completeness == ScanCompleteness.Complete ? "" : ", kết quả một phần")}.",
                    "Chuyển từng tệp bạn chọn vào Thùng rác.", TrashImpact, TrashUndo, targets)
                    { Value = Display.Bytes(shown.Sum(i => scan.Files[i].Size)), Reviewable = shown.Sum(i => scan.Files[i].Size), Brief = $"{(found.Count > MaxTargets ? $"{MaxTargets} tệp lớn nhất" : $"{shown.Count} tệp")}. Chọn tệp muốn chuyển vào Thùng rác." });
            }
        }

        AddPlaces(list, input, listed);
        AddApps(list, input);
        AddHeavyApps(list, input);
        AddSystem(list, input);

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
                    "Không thay đổi gì trên máy.", Suggestion.NoUndo, [])
                    { Value = network.Internet is { Received: > 0 } delay ? Display.Ms(delay.Median) : null, Brief = failed ? "Thử một kết nối khác, ví dụ điểm phát di động, rồi kiểm tra lại." : "Độ trễ ra ngoài cao. Thử một kết nối khác rồi kiểm tra lại." });
        }

        var missing = new List<string>();
        if (input.Scan is null) missing.Add("chưa quét dung lượng");
        else if (input.Scan.Completeness != ScanCompleteness.Complete) missing.Add("lần quét dung lượng chưa trọn vẹn");
        else if (input.Scan.SkippedByReason.Any(s => s.Key is SkipReason.Denied or SkipReason.Unreadable)) missing.Add("một số thư mục không đọc được khi quét");
        if (Pressure.Of(input.Tracker.System).Observed < Pressure.MinimumWindow) missing.Add("theo dõi ứng dụng chưa đủ 30 giây");
        if (input.Network is null) missing.Add("chưa kiểm tra mạng");
        if (missing.Count > 0)
            list.Add(new Suggestion("missing", 3, ActionKind.Guide, "Đo thêm để có đánh giá đầy đủ", $"Còn thiếu: {string.Join("; ", missing)}.",
                "Mở các trang tương ứng để đo thêm rồi bấm Phân tích lại.", "Không thay đổi gì trên máy.", Suggestion.NoUndo, [])
                {
                    Brief = $"Còn thiếu: {string.Join("; ", missing)}.",
                    Steps =
                    [
                        .. input.Scan is null ? ["Trang Dung lượng: chọn ổ rồi bấm Quét, để tìm tệp lớn, bộ cài cũ và tệp trùng."] : Array.Empty<string>(),
                        .. input.Network is null ? ["Trang Mạng: bấm kiểm tra, để biết chậm ở máy, router hay Internet."] : Array.Empty<string>(),
                        .. Pressure.Of(input.Tracker.System).Observed < Pressure.MinimumWindow ? ["Trang Ứng dụng: để mở khoảng 30 giây, để biết ứng dụng nào nặng kéo dài."] : Array.Empty<string>(),
                    ],
                });

        return [.. list.OrderBy(s => s.Priority).ThenByDescending(s => s.IsFirst).ThenByDescending(s => s.Reviewable ?? 0)];
    }

    /// <summary>Chỉ gợi ý khi ứng dụng tải nặng cùng lúc toàn máy chịu áp lực (OPT-02).</summary>
    private static void AddApps(List<Suggestion> list, AnalysisInput input)
    {
        var pressure = Pressure.Of(input.Tracker.System);
        if (!pressure.Cpu && !pressure.Memory) return;
        var total = input.Tracker.System[^1].TotalMemory;
        var (load, percent) = pressure.Memory ? ($"RAM đã dùng {pressure.MemoryUsed:0}%", pressure.MemoryUsed) : ($"CPU {pressure.CpuMedian:0}%", pressure.CpuMedian);

        // Thường là phần lớn nhất, nên nói trước khi mời đóng các ứng dụng nhỏ hơn.
        if (pressure.Memory && input.Tracker.Groups().Where(g => g.IsVirtualMachine && 100 * g.Memory.Median / total >= AppWarning.HighMemoryUnderPressure).MaxBy(g => g.Memory.Median) is { } machine)
            list.Add(new Suggestion("vm", 1, ActionKind.Guide, "Máy ảo đang giữ nhiều RAM", $"{pressure.Text} Tiến trình {machine.Name}: RAM trung vị {Display.Bytes(machine.Memory.Median)}, đỉnh {Display.Bytes(machine.Memory.Peak)}.",
                "Lưu việc đang làm trong máy ảo rồi tắt nó. Với WSL và Docker: đóng ứng dụng đang dùng WSL, rồi chạy lệnh wsl --shutdown. Muốn giới hạn lâu dài, đặt dòng memory= trong tệp .wslconfig ở thư mục người dùng.",
                "Device Manager không tự tắt máy ảo. Khi bạn tắt, mọi thứ đang chạy bên trong sẽ dừng.", "Mở lại WSL, Docker hoặc máy ảo.", [])
                { Value = Display.Bytes(machine.Memory.Median), Brief = $"WSL, Docker hoặc Hyper-V đang giữ {100 * machine.Memory.Median / total:0}% RAM của máy. Tắt khi không dùng để lấy lại." , Percent = 100 * machine.Memory.Median / total });
        var heavy = input.Tracker.Groups().Where(g => g.State != ProcessState.Service && g.Samples >= AppWarning.MinimumSamples && !g.IsSelf &&
                ((pressure.Cpu && g.Cpu.Median >= AppWarning.HighCpu) || (pressure.Memory && 100 * g.Memory.Median / total >= AppWarning.HighMemoryUnderPressure)))
            .OrderByDescending(g => pressure.Cpu ? g.Cpu.Median : g.Memory.Median).ToList();
        // Tệp chạy nằm trong thư mục Windows là thành phần hệ thống: không gợi ý đóng.
        var closable = heavy.Where(g => KeepReason(g, input.ProtectedReason) is null).ToList();
        if (closable.Count > 0)
            list.Add(new Suggestion("apps", 1, ActionKind.Direct, pressure.Memory ? "Ứng dụng dùng nhiều RAM" : "Ứng dụng dùng nhiều CPU",
                $"{pressure.Text} " + string.Join(" ", closable.Select(g => $"{g.Name}: CPU trung vị {g.Cpu.Median:0.#}%, đỉnh {g.Cpu.Peak:0.#}%; RAM trung vị {Display.Bytes(g.Memory.Median)}, đỉnh {Display.Bytes(g.Memory.Peak)}.")),
                "Lưu công việc trước, rồi yêu cầu đóng ứng dụng ít dùng như khi bấm nút X.", CloseImpact, CloseUndo, [.. closable.Select(Target)])
                { Value = load, Brief = "Đóng bớt ứng dụng ít dùng. Nhớ lưu công việc trước.", Percent = percent });

        var others = heavy.Except(closable).ToList();
        if (others.Count > 0)
            list.Add(new Suggestion("background", 1, ActionKind.OpenSettings, "Tiến trình chạy nền đang tải nặng",
                $"{pressure.Text} " + string.Join(" ", others.Select(g => $"{g.Name}: CPU trung vị {g.Cpu.Median:0.#}%, RAM trung vị {Display.Bytes(g.Memory.Median)}.")),
                "Mở cài đặt khởi động cùng Windows để tự tắt mục không cần. Không nên tắt thành phần hệ thống.",
                "Chỉ mở cài đặt, chưa thay đổi gì.", Suggestion.NoUndo, [], "ms-settings:startupapps", "Không có cửa sổ để yêu cầu đóng bình thường.")
                { Value = load, Brief = $"{string.Join(", ", others.Take(3).Select(g => g.Name))}{(others.Count > 3 ? $" và {others.Count - 3} tiến trình khác" : "")}. Tắt mục khởi động không cần.", Percent = percent });
    }

    private const string CloseImpact = "Ứng dụng đóng lại. Nếu có tài liệu chưa lưu, ứng dụng sẽ tự hỏi bạn.", CloseUndo = "Mở lại ứng dụng. Không bảo đảm khôi phục phiên làm việc.";

    private static AppTarget Target(AppGroup group) => new(group.Key, group.Name, group.Path, [.. group.Members.Select(m => m.Key)], (long)group.Memory.Current);

    /// <summary>Lý do không được yêu cầu đóng; null nếu đóng được như bấm nút X.</summary>
    public static string? KeepReason(AppGroup group, Func<string, string?> protectedReason) =>
        group.IsSelf ? "Đây là chính Device Manager."
        : group.State != ProcessState.Window ? "Không có cửa sổ để yêu cầu đóng bình thường. Device Manager không ép dừng tiến trình."
        : group.Path is not { } path ? "Không đọc được đường dẫn, nên chưa chắc đây là ứng dụng nào."
        : protectedReason(path) == SystemComponent ? "Thành phần của Windows, không nên đóng." : null;

    /// <summary>Người dùng tự chọn đóng một ứng dụng ở trang Ứng dụng. Vẫn đi qua bản xem trước và xác nhận.</summary>
    public static (Suggestion, ActionTarget) Close(AppGroup group) => (new Suggestion("close", 1, ActionKind.Direct, "Ứng dụng bạn chọn đóng", "", "", CloseImpact, CloseUndo, []), Target(group));

    public const string SystemComponent = "Thành phần của hệ điều hành";

    public static IReadOnlyList<Suggestion> BuildApple(string kind, AppleSample? sample)
    {
        if (sample is null)
            return [new Suggestion("missing", 3, ActionKind.Guide, $"Chưa có số đo từ {kind}", "Chưa đọc được qua USB.", "Mở khóa thiết bị, kiểm tra cáp, chọn Tin cậy nếu được hỏi, rồi bấm Phân tích lại.", "Không thay đổi gì.", Suggestion.NoUndo, [])
                { Brief = "Mở khóa thiết bị, kiểm tra cáp rồi bấm Phân tích lại." }];
        if (sample is not { UsedPercent: > 90 and var used, FreeDisk: { } free, TotalDisk: { } total }) return [];
        return [new Suggestion("phone-space", used > 98 ? 0 : 1, ActionKind.Guide, $"{kind} sắp đầy", $"Còn {Display.Bytes(free)} trong {Display.Bytes(total)}.",
            $"Trên {kind}, mở Cài đặt → Cài đặt chung → Dung lượng {kind} để xem ứng dụng nào chiếm chỗ rồi tự gỡ hoặc giảm tải. Sao lưu ảnh trước khi xóa.", "Không thay đổi gì từ máy tính.", Suggestion.NoUndo, [])
            { Value = $"Còn {Display.Bytes(free)}", Brief = $"Đã dùng {used:0}%. Xem ứng dụng chiếm chỗ trong Cài đặt của {kind}.", Percent = used }];
    }

    public static IReadOnlyList<Suggestion> BuildAndroid(AndroidSample? sample)
    {
        var list = new List<Suggestion>();
        if (sample?.ThermalStatus is >= 3 and var status)
            list.Add(new Suggestion("thermal", 0, ActionKind.Guide, "Điện thoại đang quá nóng", $"Android báo mức nhiệt: {AndroidSample.ThermalText(status)}.",
                "Dừng phiên điều khiển, tắt ứng dụng nặng, để máy nguội rồi đo lại trong điều kiện tương đương.", "Không thay đổi gì từ máy tính.", Suggestion.NoUndo, [])
                { Value = AndroidSample.ThermalText(status), Brief = "Tắt ứng dụng nặng và để máy nguội." });
        if (sample is { AvailableMemory: { } available, TotalMemory: { } total } && available < total / 10)
            list.Add(new Suggestion("memory", 1, ActionKind.Guide, "RAM khả dụng trên điện thoại thấp", $"Còn {Display.Bytes(available)} trong {Display.Bytes(total)} ở một lần đọc.",
                "Đây chỉ là một thời điểm. Ghi một tác vụ ở trang Điều khiển để xem có kéo dài không, rồi tự đóng ứng dụng ít dùng trên điện thoại.", "Không thay đổi gì từ máy tính.", Suggestion.NoUndo, [])
                { Value = $"Còn {Display.Bytes(available)}", Brief = "Mới là một lần đọc. Ghi một tác vụ ở trang Điều khiển để xem có kéo dài không.", Percent = 100.0 * (total - available) / total });
        if (sample is null)
            list.Add(new Suggestion("missing", 3, ActionKind.Guide, "Chưa có số đo từ điện thoại", "Chưa đọc được mẫu nào qua USB.", "Kiểm tra cáp và quyền gỡ lỗi USB, rồi bấm Phân tích lại.", "Không thay đổi gì.", Suggestion.NoUndo, [])
                { Brief = "Kiểm tra cáp và quyền gỡ lỗi USB, rồi bấm Phân tích lại." });
        return [.. list.OrderBy(s => s.Priority)];
    }
}
