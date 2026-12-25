using DeviceManager.Core.Apps;
using DeviceManager.Core.Storage;

namespace DeviceManager.Core.Optimize;

/// <summary>Đề xuất từ những nơi hay đầy và từ cấu hình Windows. Không cần người dùng quét ổ trước.</summary>
public static partial class SuggestionRules
{
    private const long GiB = 1L << 30;
    public const long LargePlace = GiB, LargeVirtualDisk = 10 * GiB;
    public const int ManyStartupItems = 8;
    public static readonly TimeSpan LongUptime = TimeSpan.FromDays(7);
    private const int MaxParts = 6;
    private const string NoChange = "Không thay đổi gì trên máy.", OnlyOpens = "Chỉ mở cài đặt, chưa thay đổi gì.";

    internal static FileTarget TargetOf(ScanResult scan, int i) => new(scan.FilePath(i), new FileIdentity(scan.Files[i].Size, scan.Files[i].ModifiedUtc, scan.Files[i].FileId));

    private static string Letter(string drive) => drive.TrimEnd('\\');
    private static bool IsOn(string path, DriveSpace drive) => Letter(Path.GetPathRoot(path) ?? "").Equals(Letter(drive.Name), StringComparison.OrdinalIgnoreCase);
    private static string DriveOf(string path) => $"ổ {Letter(Path.GetPathRoot(path) ?? path)}";
    private static bool Covers(ScanResult scan, DriveSpace drive) => scan.Completeness == ScanCompleteness.Complete && scan.Roots.Any(r => IsOn(r, drive) && Letter(r).Equals(Letter(drive.Name), StringComparison.OrdinalIgnoreCase));

    private static void AddDrives(List<Suggestion> list, AnalysisInput input)
    {
        foreach (var drive in input.Drives.Where(d => d.FreePercent < 15))
        {
            var name = Letter(drive.Name);
            var scanned = input.Scan is { } done && Covers(done, drive);
            var parts = scanned ? FoldersOf(input.Scan!, drive) : KnownOn(input, drive);
            var steps = new List<string>();
            if (!scanned) steps.Add($"Bấm Quét ổ {name} để thấy thư mục và tệp chiếm chỗ nhất.");
            if (parts.Count > 0) steps.Add(scanned ? "Mở trang Dung lượng, vào các thư mục ở trên rồi chọn tệp không cần." : "Xem các mục đã đo được ở trên; cách dọn từng mục nằm ở các thẻ khác trong trang này.");
            if (input.Drives.Where(d => d != drive && d.FreePercent >= 20 && d.Free > drive.Free).MaxBy(d => d.Free) is { } roomy)
                steps.Add($"Chuyển tệp lớn ít mở sang ổ {Letter(roomy.Name)}, đang còn {Display.Bytes(roomy.Free)}.");
            var urgent = drive.FreePercent < 10;
            list.Add(new Suggestion((urgent ? "disk:" : "disk-soon:") + drive.Name, drive.FreePercent < 2 ? 0 : urgent ? 2 : 3, ActionKind.OpenSettings, urgent ? $"Ổ {name} sắp đầy" : $"Ổ {name} còn ít chỗ",
                $"Còn trống {Display.Bytes(drive.Free)} trong {Display.Bytes(drive.Total)} ({drive.FreePercent:0.#}%).",
                "Mở cài đặt bộ nhớ của Windows để xem mục có thể dọn. Quét ổ ở trang Dung lượng để thấy tệp cụ thể.", OnlyOpens, Suggestion.NoUndo, [], "ms-settings:storagesense")
            {
                Value = $"Còn {Display.Bytes(drive.Free)}", Percent = 100 - drive.FreePercent, Parts = parts, Steps = steps, ScanRoot = scanned ? null : drive.Name, IsFirst = true,
                Brief = $"Đã dùng {100 - drive.FreePercent:0}% của {Display.Bytes(drive.Total)}." + (scanned || parts.Count > 0 ? "" : " Chưa biết thứ gì chiếm chỗ."),
            });
        }
    }

    private static List<SuggestionPart> FoldersOf(ScanResult scan, DriveSpace drive)
    {
        var root = Enumerable.Range(0, scan.Roots.Count).First(i => IsOn(scan.FolderPath(i), drive));
        return [.. StorageQuery.Run(scan, new StorageRequest(StorageView.Tree, new FileFilter(), Folder: root)).Rows.Take(MaxParts)
            .Select(r => new SuggestionPart(r.Name, r.Kind == RowKind.Folder ? $"{r.Count:#,0} tệp" : "Tệp", Display.Bytes(r.Size), 100.0 * r.Size / drive.Total))];
    }

    /// <summary>Chưa quét ổ thì chỉ nêu phần đã đo, không đoán phần còn lại.</summary>
    private static List<SuggestionPart> KnownOn(AnalysisInput input, DriveSpace drive)
    {
        var known = input.Places.Where(p => IsOn(p.Path, drive)).Select(p => (p.Place.Name, Note: p.Path, p.Size)).ToList();
        if (input.Trash?.ByDrive.FirstOrDefault(t => Letter(t.Key).Equals(Letter(drive.Name), StringComparison.OrdinalIgnoreCase)).Value is > 0 and var trash) known.Add(("Thùng rác", "Tệp đã xóa vẫn chiếm chỗ", trash));
        return [.. known.Where(k => k.Size >= 256L << 20).OrderByDescending(k => k.Size).Take(MaxParts).Select(k => new SuggestionPart(k.Name, k.Note, Display.Bytes(k.Size), 100.0 * k.Size / drive.Total))];
    }

    private static List<SuggestionPart> Rows(PlaceUsage usage) => [.. (usage.Largest ?? []).Where(r => r.Size > 0).Select(r => new SuggestionPart(r.Name,
        (r.Kind == RowKind.Folder ? $"{r.Count:#,0} tệp, lớn nhất là {r.Largest}" : "Tệp") + (r.ModifiedUtc is { } m ? $", sửa lần cuối {m.ToLocalTime():dd/MM/yyyy}" : ""), Display.Bytes(r.Size), r.Share))];

    private static string Partial(PlaceUsage usage) => usage.IsPartial ? " Một số thư mục không đọc được nên số thật có thể lớn hơn." : "";

    private static void AddPlaces(List<Suggestion> list, AnalysisInput input, HashSet<string> listed)
    {
        foreach (var temp in input.Places.Where(p => p.Place.Kind == PlaceKind.Temp))
        {
            var left = (temp.OldFiles ?? []).Where(f => !listed.Contains(f.Path) && input.ProtectedReason(f.Path) is null).ToList();
            var leftSize = left.Sum(f => f.Identity.Size);
            if (leftSize >= LargePlace)
            {
                listed.UnionWith(left.Select(f => f.Path));
                list.Add(new Suggestion("wsl-left", 2, ActionKind.Direct, "WSL để lại tệp cũ trong thư mục tạm",
                    $"{left.Count} tệp trong {temp.Path}. Tệp swap.vhdx mới nhất không có trong danh sách vì WSL có thể đang dùng.",
                    "Chuyển từng tệp bạn chọn vào Thùng rác.", TrashImpact, TrashUndo, left)
                {
                    Value = Display.Bytes(leftSize), Reviewable = leftSize, Folder = left[0].Path,
                    Brief = $"{left.Count(f => f.Name.EndsWith(".vhdx", StringComparison.OrdinalIgnoreCase))} tệp hoán trang của các phiên WSL bị ngắt và {left.Count(f => f.Name.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase))} bản ghi lỗi, đều trên {DriveOf(temp.Path)}.",
                    Steps =
                    [
                        "Đánh dấu tệp muốn bỏ rồi bấm Áp dụng mục đã chọn ở đầu trang. Bản ghi lỗi chỉ cần giữ nếu bạn định gửi báo lỗi.",
                        "Kiểm tra WSL vẫn mở được, rồi tự dọn Thùng rác để lấy lại chỗ.",
                        "Muốn WSL giữ ít bản ghi lỗi hơn: thêm dòng maxCrashDumpCount=2 dưới mục [wsl2] trong tệp .wslconfig ở thư mục người dùng.",
                    ],
                });
            }
            var rest = temp.Size - (leftSize >= LargePlace ? leftSize : 0);
            if (rest < LargePlace) continue;
            list.Add(new Suggestion("temp", 2, ActionKind.OpenSettings, "Thư mục tạm đang phình to",
                $"{temp.Files:#,0} tệp trong {temp.Path}, chiếm tổng cộng {Display.Bytes(temp.Size)}. {Display.Bytes(temp.StaleSize)} không sửa đổi trên {PlaceUsage.StaleDays} ngày.{Partial(temp)}",
                "Dọn bằng cài đặt bộ nhớ của Windows.", "Chỉ mở cài đặt. Khi bạn dọn, tệp tạm bị xóa vĩnh viễn; ứng dụng đang chạy có thể còn cần tệp mới tạo.", Suggestion.NoUndo, [], "ms-settings:storagesense")
            {
                Value = Display.Bytes(rest), Reviewable = rest, Folder = temp.Path,
                Parts = temp.SwapInUse >= 100L << 20 ? [new SuggestionPart("Tệp hoán trang WSL mới nhất", "WSL có thể đang dùng, đừng xóa. Tự mất khi WSL tắt bình thường.", Display.Bytes(temp.SwapInUse), 100.0 * temp.SwapInUse / temp.Size), .. Rows(temp)] : Rows(temp),
                Brief = $"Nằm trên {DriveOf(temp.Path)}, thường là đồ ứng dụng quên dọn." + (rest < temp.Size ? " Chưa tính tệp WSL ở thẻ riêng." : ""),
                Steps =
                [
                    "Đóng các ứng dụng đang cài đặt hoặc cập nhật.",
                    "Bấm Mở cài đặt, vào Tệp tạm thời, chỉ đánh dấu mục tệp tạm rồi xóa. Đừng đánh dấu Tải xuống nếu còn cần tệp trong đó.",
                    "Còn lại thư mục lớn nào thì bấm Mở thư mục, xem nó thuộc ứng dụng nào rồi mới tự xóa.",
                ],
            });
        }

        foreach (var downloads in input.Places.Where(p => p.Place.Kind == PlaceKind.Downloads))
        {
            // Tệp đã có ở thẻ khác thì không nhắc lại, để chọn và cộng dung lượng không bị trùng.
            var old = (downloads.OldFiles ?? []).Where(f => !listed.Contains(f.Path) && input.ProtectedReason(f.Path) is null).ToList();
            if (old.Count == 0 && downloads.Size < 2 * LargePlace) continue;
            var total = old.Sum(f => f.Identity.Size);
            list.Add(new Suggestion("downloads", 2, old.Count > 0 ? ActionKind.Direct : ActionKind.Guide, old.Count > 0 ? "Tệp lớn để lâu trong Tải xuống" : "Tải xuống đang chứa nhiều tệp",
                $"Tải xuống có {downloads.Files:#,0} tệp, chiếm {Display.Bytes(downloads.Size)} trên {DriveOf(downloads.Path)}.{Partial(downloads)}",
                old.Count > 0 ? "Chuyển từng tệp bạn chọn vào Thùng rác." : "Mở thư mục, xem các mục lớn nhất rồi tự xóa thứ không cần.",
                old.Count > 0 ? TrashImpact : NoChange, old.Count > 0 ? TrashUndo : Suggestion.NoUndo, old)
            {
                Value = Display.Bytes(old.Count > 0 ? total : downloads.Size), Reviewable = old.Count > 0 ? total : downloads.Size, Folder = downloads.Path, Parts = old.Count > 0 ? [] : Rows(downloads),
                Brief = old.Count > 0 ? $"{old.Count} tệp từ {Display.Bytes(PlaceUsage.LargeFile)}, không sửa đổi trên {PlaceUsage.OldDays} ngày." : $"{downloads.Files:#,0} tệp. Không có tệp lớn nào thật sự cũ, nên hãy tự xem lại.",
            });
        }

        var caches = input.Places.Where(p => p.Place.Kind == PlaceKind.Cache && p.Size >= 100L << 20).OrderByDescending(p => p.Size).ToList();
        if (caches.Sum(c => c.Size) is >= LargePlace and var cached)
            list.Add(new Suggestion("cache", 2, ActionKind.Guide, "Bộ nhớ đệm của ứng dụng chiếm chỗ", $"{string.Join(" ", caches.Select(c => $"{c.Place.Name}: {Display.Bytes(c.Size)}, {c.Files:#,0} tệp."))}",
                "Đóng ứng dụng, rồi dọn theo cách ghi ở từng dòng. Bắt đầu từ dòng lớn nhất.", "Device Manager không tự dọn. Sau khi bạn dọn, ứng dụng tải lại phần cần dùng nên lần mở hoặc build sau sẽ chậm hơn.", Suggestion.NoUndo, [])
            {
                Value = Display.Bytes(cached), Reviewable = cached, Brief = "Bản sao để mở nhanh hơn. Ứng dụng tự tải lại khi cần.",
                Parts = [.. caches.Take(MaxParts + 2).Select(c => new SuggestionPart(c.Place.Name, c.Place.How, Display.Bytes(c.Size), 100.0 * c.Size / cached))],
            });

        var disks = input.Places.Where(p => p.Place.Kind == PlaceKind.VirtualDisk && p.Size >= LargeVirtualDisk).OrderByDescending(p => p.Size).ToList();
        if (disks.Count > 0)
        {
            var tight = input.Drives.Where(d => d.FreePercent < 15 && disks.Any(v => IsOn(v.Path, d))).ToList();
            list.Add(new Suggestion("vdisk", tight.Count > 0 ? 2 : 3, ActionKind.Guide, "Đĩa ảo WSL, Docker chiếm nhiều chỗ", string.Join(" ", disks.Select(d => $"{d.Path}: {Display.Bytes(d.Size)}.")),
                "Dọn bên trong trước, rồi mới thu nhỏ tệp đĩa ảo.", "Device Manager không đụng tới đĩa ảo. Thu nhỏ hoặc chuyển sai cách có thể mất toàn bộ dữ liệu bên trong, nên phải sao lưu trước.", Suggestion.NoUndo, [])
            {
                Value = Display.Bytes(disks.Sum(d => d.Size)), Folder = disks[0].Path,
                Brief = tight.Count > 0 ? $"Nằm trên ổ {string.Join(", ", tight.Select(d => Letter(d.Name)))} đang thiếu chỗ. Tệp này lớn dần và không tự nhỏ lại." : "Tệp này lớn dần khi dùng và không tự nhỏ lại khi bạn xóa đồ bên trong.",
                Parts = [.. disks.Take(MaxParts).Select(d => new SuggestionPart(d.Place.Name, d.Path, Display.Bytes(d.Size), input.Drives.FirstOrDefault(v => IsOn(d.Path, v)) is { } on ? 100.0 * d.Size / on.Total : null))],
                Steps =
                [
                    "Trong WSL, chạy df -h / để biết bên trong thật sự dùng bao nhiêu. Gần bằng tệp đĩa ảo thì phải xóa bớt đồ bên trong trước.",
                    "Sao lưu sang ổ khác bằng wsl --export.",
                    "Chạy wsl --shutdown, rồi dùng diskpart với quyền quản trị: select vdisk, attach vdisk readonly, compact vdisk, detach vdisk.",
                    "Hoặc chuyển hẳn sang ổ còn chỗ bằng bản sao lưu và wsl --import. Chỉ gỡ bản cũ khi bản mới đã mở được, vì wsl --unregister xóa hết dữ liệu bên trong.",
                ],
            });
        }
    }

    /// <summary>Cùng kích thước và phần mở rộng mới chỉ là nghi ngờ; so nội dung là việc của trang Dung lượng.</summary>
    private static void AddLookalikes(List<Suggestion> list, AnalysisInput input, ScanResult scan, HashSet<string> moved)
    {
        var groups = Enumerable.Range(0, scan.Files.Count).Where(i => scan.Files[i].Size >= 50L << 20).GroupBy(i => (scan.Files[i].Size, scan.Files[i].Extension)).Where(g => g.Count() > 1)
            .Select(g => (g.Key.Size, Files: g.Select(scan.FilePath).Where(p => !moved.Contains(p) && input.ProtectedReason(p) is null).ToList())).Where(g => g.Files.Count > 1)
            .OrderByDescending(g => g.Size * (g.Files.Count - 1)).ToList();
        if (groups.Count == 0) return;
        list.Add(new Suggestion("lookalikes", 2, ActionKind.Guide, "Có thể có tệp trùng", $"{groups.Count:#,0} nhóm tệp từ {Display.Bytes(50L << 20)} có cùng kích thước và phần mở rộng. Chưa so nội dung nên chưa chắc là trùng.",
            "Mở trang Dung lượng, bấm Tìm tệp trùng để so từng byte, rồi chọn bản muốn giữ.", NoChange, Suggestion.NoUndo, [])
        {
            Value = $"{groups.Count:#,0} nhóm", Brief = $"Nếu đúng là trùng, các bản thừa chiếm {Display.Bytes(groups.Sum(g => g.Size * (g.Files.Count - 1)))}.",
            Parts = [.. groups.Take(MaxParts).Select(g => new SuggestionPart(Path.GetFileName(g.Files[0]), $"{g.Files.Count} tệp: {string.Join(", ", g.Files.Take(3).Select(Path.GetDirectoryName))}", $"{g.Files.Count} × {Display.Bytes(g.Size)}", null))],
        });
    }

    /// <summary>Máy chưa quá tải thì chỉ là thông tin, cùng ngưỡng với cảnh báo ở trang Ứng dụng.</summary>
    private static void AddHeavyApps(List<Suggestion> list, AnalysisInput input)
    {
        var system = input.Tracker.System;
        var pressure = Pressure.Of(system);
        if (system.Count == 0 || pressure.Cpu || pressure.Memory) return;
        var heavy = input.Tracker.Groups().Select(g => (Group: g, Warning: AppWarning.Of(g, pressure, system[^1].TotalMemory))).Where(g => g.Warning is not null).OrderByDescending(g => g.Warning!.Weight).ToList();
        if (heavy.Count == 0) return;
        var steps = new List<string> { "Mở trang Ứng dụng, chọn ứng dụng để xem số tức thời, trung vị và đỉnh." };
        if (heavy.Any(h => h.Group.IsVirtualMachine)) steps.Add("Máy ảo WSL: lưu việc bên trong rồi chạy wsl --shutdown khi không dùng. Muốn giới hạn lâu dài, đặt dòng memory= trong tệp .wslconfig ở thư mục người dùng.");
        if (heavy.Any(h => KeepReason(h.Group, input.ProtectedReason) is null)) steps.Add("Ứng dụng có cửa sổ mà bạn ít dùng: lưu công việc rồi bấm Yêu cầu đóng.");
        list.Add(new Suggestion("heavy", 3, ActionKind.Guide, "Ứng dụng đang dùng nhiều tài nguyên", $"{pressure.Text} " + string.Join(" ", heavy.Select(h => $"{h.Group.FriendlyName} {h.Warning!.Text}.")),
            steps[0], NoChange, Suggestion.NoUndo, [])
        {
            Value = $"{heavy.Count} ứng dụng", Brief = "Máy chưa quá tải, nên chỉ cần xử lý khi bạn thấy chậm.", Steps = steps,
            Parts = [.. heavy.Take(MaxParts).Select(h => new SuggestionPart(h.Group.FriendlyName, $"{h.Group.Members.Count} tiến trình", $"CPU {h.Group.Cpu.Median:0.#}% · {Display.Bytes(h.Group.Memory.Median)}", Math.Min(100, h.Warning!.Weight)))],
        });
    }

    private static void AddSystem(List<Suggestion> list, AnalysisInput input)
    {
        foreach (var disk in input.Disks.Where(d => d.Problem is null))
        {
            if (disk.DataErrors > 0)
                list.Add(new Suggestion("errors:" + disk.Model, 0, ActionKind.Guide, $"Ổ {disk.Model} từng đọc sai dữ liệu", $"{disk.Summary}. {disk.Detail}", "Sao lưu dữ liệu quan trọng, rồi theo dõi xem số lỗi có tăng không.", NoChange, Suggestion.NoUndo, [])
                    { Value = $"{disk.DataErrors:#,0} lỗi", Brief = "Ổ ghi nhận lỗi toàn vẹn dữ liệu. Nên sao lưu sớm.", Steps = ["Sao lưu dữ liệu quan trọng sang ổ khác.", "Vài ngày sau xem lại số lỗi ở trang Phần cứng.", "Số lỗi tăng thì nên thay ổ."] });
            else if (disk.UsedPercent >= 80)
                list.Add(new Suggestion("wear:" + disk.Model, 3, ActionKind.Guide, $"Ổ {disk.Model} đã mòn nhiều", $"{disk.Summary}. {disk.Detail}", "Giữ bản sao lưu mới và tính chuyện thay ổ.", NoChange, Suggestion.NoUndo, [])
                    { Value = $"Đã mòn {disk.UsedPercent}%", Percent = Math.Min(100, disk.UsedPercent!.Value), Brief = "Tính theo tuổi thọ ghi mà hãng công bố, không có nghĩa là sắp hỏng ngay." });
        }

        var startup = input.Startup.Where(s => s.Enabled).ToList();
        if (startup.Count >= ManyStartupItems)
            list.Add(new Suggestion("startup", 3, ActionKind.OpenSettings, "Nhiều ứng dụng mở cùng Windows", $"{startup.Count} mục đang bật: {string.Join(", ", startup.Select(s => s.Name))}.", "Tắt mục không cần trong cài đặt khởi động.", OnlyOpens, "Bật lại công tắc của mục đó.", [], "ms-settings:startupapps")
            {
                Value = $"{startup.Count} mục", Brief = "Mỗi mục làm máy mở chậm thêm và chạy nền suốt phiên. Chưa đo được mục nào chậm nhất.",
                Parts = [.. startup.Take(MaxParts).Select(s => new SuggestionPart(s.Name, s.Command.Length > 0 ? s.Command : s.Source, s.Source, null))],
                Steps = ["Bấm Mở cài đặt rồi gạt tắt ứng dụng bạn không cần ngay khi bật máy, ví dụ ứng dụng nhắn tin, trò chơi.", "Giữ lại phần mềm diệt vi-rút, trình điều khiển và bộ gõ.", "Khởi động lại máy để thấy khác biệt."],
            });

        var apps = input.Installed.Where(a => a.Size >= GiB).OrderByDescending(a => a.Size).ToList();
        if (apps.Count > 0)
            list.Add(new Suggestion("installed", 3, ActionKind.OpenSettings, "Ứng dụng đã cài chiếm nhiều chỗ", $"{apps.Count} ứng dụng khai báo từ {Display.Bytes(GiB)}, tổng {Display.Bytes(apps.Sum(a => a.Size!.Value))}. Số do bộ cài tự khai báo, có thể khác thực tế.",
                "Gỡ ứng dụng không còn dùng trong Cài đặt → Ứng dụng.", OnlyOpens + " Gỡ ứng dụng có thể xóa cả thiết lập của nó.", "Cài lại ứng dụng.", [], "ms-settings:appsfeatures")
            {
                Value = $"{apps.Count} ứng dụng", Brief = "Xem có thứ nào bạn không còn dùng.",
                Parts = [.. apps.Take(MaxParts).Select(a => new SuggestionPart(a.Name, a.Publisher ?? "", a.SizeText, 100.0 * a.Size / apps[0].Size))],
            });

        if (input.System is not { } state) return;
        if (state.RestartPending)
            list.Add(new Suggestion("restart", 3, ActionKind.OpenSettings, "Windows đang chờ khởi động lại", "Windows ghi nhận bản cập nhật chưa hoàn tất.", "Lưu công việc rồi khởi động lại máy.", OnlyOpens, Suggestion.NoUndo, [], "ms-settings:windowsupdate")
                { Brief = "Bản cập nhật chỉ có hiệu lực sau khi khởi động lại.", Steps = ["Lưu công việc và đóng ứng dụng.", "Chọn Khởi động lại. Tắt máy rồi bật có thể không đủ khi Windows bật Khởi động nhanh."] });
        else if (state.Uptime >= LongUptime)
            list.Add(new Suggestion("uptime", 3, ActionKind.Guide, "Máy chạy lâu chưa khởi động lại", $"Windows đã chạy {state.Uptime.TotalDays:0} ngày {state.Uptime.Hours} giờ.", "Lưu công việc rồi khởi động lại máy.", NoChange, Suggestion.NoUndo, [])
                { Value = $"{state.Uptime.TotalDays:0} ngày", Brief = "Khởi động lại giúp đóng các tiến trình bị kẹt và nhả RAM ứng dụng giữ lâu.", Steps = ["Lưu công việc và đóng ứng dụng.", "Chọn Khởi động lại. Tắt máy rồi bật có thể không đủ khi Windows bật Khởi động nhanh."] });

        var wasteful = input.Trash is { Bytes: >= LargeTrash } || input.Places.Any(p => p.Place.Kind == PlaceKind.Temp && p.Size >= LargePlace) || input.Drives.Any(d => d.IsSystem && d.FreePercent < 15);
        if (state.StorageSense == false && wasteful)
            list.Add(new Suggestion("sense", 3, ActionKind.OpenSettings, "Để Windows tự dọn định kỳ", "Tính năng Storage Sense của Windows đang tắt.", "Bật Storage Sense và đặt lịch dọn.", "Chỉ mở cài đặt. Khi bạn bật, Windows tự xóa vĩnh viễn tệp tạm và đồ cũ trong Thùng rác theo lịch.", "Tắt lại ở cùng chỗ. Tệp đã bị dọn thì không lấy lại được.", [], "ms-settings:storagepolicies")
            {
                Brief = "Storage Sense đang tắt nên tệp tạm và Thùng rác chỉ tăng lên.",
                Steps = ["Bấm Mở cài đặt rồi bật Storage Sense.", "Chọn số ngày giữ đồ trong Thùng rác, ví dụ 30 ngày.", "Để mục Tải xuống ở Không bao giờ, nếu bạn còn cất tệp ở đó."],
            });
    }
}
