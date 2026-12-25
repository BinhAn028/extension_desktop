using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Hardware;
using DeviceManager.Core.Network;
using DeviceManager.Core.Optimize;
using DeviceManager.Core.Storage;
using Microsoft.Win32;
using WifiManager.Core;
using WifiManager.Core.Native;

namespace DeviceManager.Core.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsPlatform : ILocalPlatform
{
    private static readonly string SystemRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
    private static readonly string[] SystemFolders =
    [
        .. new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData }
            .Select(Environment.GetFolderPath).Where(f => f.Length > 0),
    ];
    private readonly Processes _processes = new();

    public string Name { get; } = OsName();
    public IDirectoryLister Files { get; } = new WindowsLister();
    public IReadOnlyList<DriveSpace> Drives() => BasicPlatform.ReadDrives(SystemRoot);
    public IReadOnlyList<DiskHealth> Disks() => Windows.Disks.Read();
    public IReadOnlyList<StartupItem> StartupItems() => Startup.Read();

    public unsafe TrashInfo? Trash()
    {
        var info = new Native.RecycleBinInfo { Size = sizeof(Native.RecycleBinInfo) };
        if (Native.SHQueryRecycleBinW(null, ref info) != 0) return null;
        var byDrive = new Dictionary<string, long>();
        foreach (var drive in Drives())
        {
            var one = new Native.RecycleBinInfo { Size = sizeof(Native.RecycleBinInfo) };
            if (Native.SHQueryRecycleBinW(drive.Name, ref one) == 0 && one.Bytes > 0) byDrive[drive.Name] = one.Bytes;
        }
        return new TrashInfo(info.Bytes, info.Items) { ByDrive = byDrive };
    }

    public IReadOnlyList<Place> Places() => CleanupPlaces.Find();
    public SystemState State() => CleanupPlaces.State();
    SystemState? ILocalPlatform.State() => State();

    public SystemRaw Sample() => _processes.Sample();
    SystemRaw? ILocalPlatform.Sample() => Sample();

    private static string OsName()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var name = key?.GetValue("ProductName") as string ?? "Windows";
        var build = Environment.OSVersion.Version.Build;
        if (build >= 22000) name = name.Replace("Windows 10", "Windows 11"); // Registry vẫn ghi tên cũ trên Windows 11.
        return $"{name} {key?.GetValue("DisplayVersion")} (bản dựng {build})";
    }

    public unsafe IReadOnlyList<Reading> Hardware()
    {
        var now = DateTimeOffset.Now;
        using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        using var cpu = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        var model = $"{bios?.GetValue("SystemManufacturer")} {bios?.GetValue("SystemProductName")}".Trim();
        List<Reading> readings =
        [
            Make("Model", model, "Registry (BIOS)"),
            Make("Hệ điều hành", Name, "Registry"),
            Make("CPU", (cpu?.GetValue("ProcessorNameString") as string)?.Trim(), "Registry"),
            Make("Số luồng xử lý", Environment.ProcessorCount.ToString(), "Windows"),
            Make("RAM Windows dùng được", Native.GetPerformanceInfo(out var memory, (uint)sizeof(Native.PerformanceInformation)) ? Display.Bytes((double)memory.PhysicalTotal * memory.PageSize) : null, "GetPerformanceInfo"),
        ];
        AddDisplays(readings, now);
        foreach (var drive in Drives())
            readings.Add(Make($"Ổ {drive.Name}", $"Tổng {Display.Bytes(drive.Total)}, còn trống {Display.Bytes(drive.Free)} ({drive.FreePercent:0.#}%)", "Windows"));
        foreach (var disk in Disks())
            readings.Add(new Reading($"Sức khỏe {disk.Model}", disk.Summary, disk.IsKnown ? MeasureStatus.Measured : MeasureStatus.NeedsPermission, disk.IsKnown ? "Nhật ký SMART của ổ" : "Windows", now, disk.Detail));
        AddPower(readings, now);
        return readings;

        Reading Make(string label, string? value, string source) => string.IsNullOrEmpty(value)
            ? new Reading(label, "Hệ thống không công bố", MeasureStatus.Unsupported, source, now) : new Reading(label, value, MeasureStatus.Measured, source, now);
    }

    private static unsafe void AddDisplays(List<Reading> readings, DateTimeOffset now)
    {
        const uint attached = 1;
        var graphics = new HashSet<string>();
        var info = new Native.DisplayDevice { Size = Marshal.SizeOf<Native.DisplayDevice>() };
        var settings = stackalloc byte[220]; // DEVMODEW
        for (var i = 0u; Native.EnumDisplayDevicesW(null, i, ref info, 0); i++)
        {
            if ((info.Flags & attached) == 0) continue;
            if (graphics.Add(info.Description)) readings.Add(new Reading("GPU", info.Description, MeasureStatus.Measured, "EnumDisplayDevices", now));
            new Span<byte>(settings, 220).Clear();
            *(ushort*)(settings + 68) = 220;
            if (Native.EnumDisplaySettingsW(info.Name, -1, settings))
                readings.Add(new Reading("Màn hình", $"{*(uint*)(settings + 172)} × {*(uint*)(settings + 176)}, {*(uint*)(settings + 184)} Hz", MeasureStatus.Measured, "EnumDisplaySettings", now));
        }
    }

    private static void AddPower(List<Reading> readings, DateTimeOffset now)
    {
        const string source = "GetSystemPowerStatus";
        if (!Native.GetSystemPowerStatus(out var power)) return;
        readings.Add(new Reading("Nguồn điện", power.Ac switch { 0 => "Đang dùng pin", 1 => "Đang cắm điện", _ => "Không xác định" }, MeasureStatus.Measured, source, now));
        var noBattery = (power.BatteryFlag & 128) != 0;
        if (noBattery) readings.Add(new Reading("Pin", "Máy không có pin", MeasureStatus.Unsupported, source, now));
        else
        {
            readings.Add(power.BatteryPercent <= 100
                ? new Reading("Pin", $"{power.BatteryPercent}%{((power.BatteryFlag & 8) != 0 ? ", đang sạc" : "")}", MeasureStatus.Measured, source, now)
                : new Reading("Pin", "Windows chưa đọc được mức pin", MeasureStatus.Partial, source, now));
            readings.Add(new Reading("Chu kỳ và độ chai pin", "Chưa đọc trong bản này", MeasureStatus.NotRun, "Device Manager", null, "Có thể tự xem bằng lệnh powercfg /batteryreport."));
        }
        readings.Add(new Reading("Chế độ tiết kiệm pin", power.Saver == 1 ? "Đang bật" : "Đang tắt", MeasureStatus.Measured, source, now));
        readings.Add(new Reading("Nhiệt", "Windows không công bố nhiệt độ cho ứng dụng quyền thường", MeasureStatus.Unsupported, "Windows", now, "Xem bằng công cụ của hãng máy. Không suy nhiệt độ từ mức tải."));
    }

    public IReadOnlyList<InstalledApp> InstalledApps()
    {
        const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        var apps = new Dictionary<string, InstalledApp>();
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(path);
            foreach (var id in list?.GetSubKeyNames() ?? [])
            {
                try
                {
                    using var app = list!.OpenSubKey(id);
                    if (app?.GetValue("DisplayName") is not string { Length: > 0 } name || app.GetValue("SystemComponent") is 1 || app.GetValue("ParentKeyName") is not null) continue;
                    var version = app.GetValue("DisplayVersion") as string;
                    apps.TryAdd($"{name}|{version}", new InstalledApp(name, app.GetValue("Publisher") as string, version, app.GetValue("EstimatedSize") is int kib and > 0 ? kib * 1024L : null));
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { } // Khóa bị chặn hoặc đang được gỡ: bỏ một mục, không bỏ cả danh sách.
            }
        }
        return [.. apps.Values.OrderByDescending(a => a.Size ?? -1).ThenBy(a => a.Name)];
    }

    /// <summary>Chỉ đọc kết nối và tín hiệu qua phần dùng chung với dự án wifi.</summary>
    public IReadOnlyList<Reading> WifiDetails(LinkInfo link)
    {
        const string source = "Native WLAN API";
        if (link.Kind != "Wi-Fi" || !Guid.TryParse(link.Id, out var id)) return [];
        var now = DateTimeOffset.Now;
        try
        {
            using var client = new WlanClient();
            if (client.GetConnection(id) is not { } connection) return [];
            List<Reading> readings =
            [
                new("Tín hiệu Wi-Fi", $"{connection.RssiDbm} dBm ({Signal.ToPercent(connection.RssiDbm)}%)", MeasureStatus.Measured, source, now),
                new("Tốc độ liên kết Wi-Fi", $"Nhận {connection.ReceiveMbps:0.#} Mbps, gửi {connection.TransmitMbps:0.#} Mbps", MeasureStatus.Measured, source, now, "Đây là tốc độ thỏa thuận với router, không phải tốc độ tải thực tế."),
            ];
            readings.Add(client.GetAccessPoints(id).FirstOrDefault(a => a.Bssid == connection.Bssid) is { } point
                ? new Reading("Băng tần và kênh", $"{point.Band.ToLabel()}, kênh {point.Channel}, {point.Standard}", MeasureStatus.Measured, source, now)
                : new Reading("Băng tần và kênh", "Không thấy trong lần quét gần nhất của Windows", MeasureStatus.Partial, source, now));
            return readings;
        }
        catch (WlanException e)
        {
            var denied = e.Code == WlanException.AccessDenied;
            return [new Reading("Chi tiết Wi-Fi", denied ? "Windows yêu cầu quyền Vị trí" : e.Message, denied ? MeasureStatus.NeedsPermission : MeasureStatus.Unsupported, source, now,
                denied ? "Mở Cài đặt → Quyền riêng tư → Vị trí và cho phép ứng dụng máy tính." : null)];
        }
    }

    public void OpenSettings(string uri)
    {
        if (!uri.StartsWith("ms-settings:")) throw new ArgumentException("Chỉ mở trang cài đặt của Windows.", nameof(uri));
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
    }

    public void ShowInFolder(string path) => Explorer($"/select,\"{path}\""); // Tên tệp Windows không chứa được dấu nháy kép.
    public void OpenTrash() => Explorer("shell:RecycleBinFolder");

    private static void Explorer(string arguments) =>
        Process.Start(new ProcessStartInfo(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), arguments))?.Dispose();

    public FileIdentity? Identify(string path)
    {
        using var file = Native.CreateFileW(Native.LongPath(path), 0, Native.ShareAll, 0, Native.OpenExisting, Native.BackupSemantics | Native.OpenReparsePoint, 0);
        if (file.IsInvalid)
            return Marshal.GetLastPInvokeError() is 2 or 3 ? null : throw new IOException("Không đọc được thông tin tệp, có thể thiếu quyền.");
        if (!Native.GetFileInformationByHandle(file, out var info)) throw new IOException("Không đọc được thông tin tệp.");
        return new FileIdentity(((long)info.SizeHigh << 32) | info.SizeLow, WindowsLister.Time(((long)info.Write.dwHighDateTime << 32) | (uint)info.Write.dwLowDateTime),
            ((ulong)info.IndexHigh << 32) | info.IndexLow);
    }

    public string? ProtectedReason(string path)
    {
        if (Scanner.IsSameOrInside(path, SystemFolders[0])) return SuggestionRules.SystemComponent;
        if (SystemFolders.Any(f => Scanner.IsSameOrInside(path, f))) return "Tệp của chương trình đã cài. Hãy gỡ bằng Cài đặt → Ứng dụng.";
        if (Path.GetDirectoryName(path) is { } folder && folder == Path.GetPathRoot(path)) return "Tệp nằm ngay ở gốc ổ, có thể thuộc hệ thống.";
        if (path.Contains(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase) || path.Contains(@"\System Volume Information\", StringComparison.OrdinalIgnoreCase)) return "Vùng do Windows quản lý.";
        return null;
    }

    public async Task<ActionOutcome> TrashAsync(string path) => (await RecycleBin.MoveAsync(path)).Outcome;
    public IReadOnlyDictionary<ProcessKey, long> AliveMemory(IReadOnlyCollection<ProcessKey> keys) => _processes.AliveMemory(keys);
    public Task<ActionOutcome> CloseAsync(IReadOnlyCollection<ProcessKey> keys, CancellationToken stop) => _processes.CloseAsync(keys, stop);
}
