using System.Runtime.Versioning;
using DeviceManager.Core.Optimize;
using Microsoft.Win32;

namespace DeviceManager.Core.Windows;

/// <summary>Các nơi hay đầy của tài khoản đang dùng. Chỉ trả nơi có thật trên máy.</summary>
[SupportedOSPlatform("windows")]
internal static class CleanupPlaces
{
    public static IReadOnlyList<Place> Find()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        const string browser = "Trong trình duyệt: Xóa dữ liệu duyệt web, chỉ chọn hình ảnh và tệp trong bộ nhớ đệm.";
        var places = new List<Place>
        {
            new(PlaceKind.Temp, "Thư mục tạm", [Path.TrimEndingDirectorySeparator(Path.GetTempPath())]),
            new(PlaceKind.Downloads, "Tải xuống", [Downloads(home)]),
            new(PlaceKind.Cache, "Microsoft Edge", Chromium(Path.Join(local, @"Microsoft\Edge\User Data")), browser),
            new(PlaceKind.Cache, "Google Chrome", Chromium(Path.Join(local, @"Google\Chrome\User Data")), browser),
            new(PlaceKind.Cache, "Mozilla Firefox", [.. Folders(Path.Join(local, @"Mozilla\Firefox\Profiles")).Select(p => Path.Join(p, "cache2"))], browser),
            new(PlaceKind.Cache, "Visual Studio Code", [Path.Join(roaming, @"Code\Cache"), Path.Join(roaming, @"Code\CachedData"), Path.Join(roaming, @"Code\CachedExtensionVSIXs")], "Đóng VS Code rồi xóa các thư mục Cache, CachedData, CachedExtensionVSIXs trong %APPDATA%\\Code."),
            new(PlaceKind.Cache, "Gói NuGet", [Path.Join(home, @".nuget\packages")], "Chạy dotnet nuget locals all --clear. Lần build sau sẽ tải lại gói."),
            new(PlaceKind.Cache, "npm", [Path.Join(local, "npm-cache")], "Chạy npm cache clean --force."),
            new(PlaceKind.Cache, "Yarn", [Path.Join(local, @"Yarn\Cache")], "Chạy yarn cache clean."),
            new(PlaceKind.Cache, "pip", [Path.Join(local, @"pip\cache")], "Chạy pip cache purge."),
            new(PlaceKind.Cache, "Gradle", [Path.Join(home, @".gradle\caches")], "Đóng Android Studio, rồi xóa thư mục .gradle\\caches. Lần build sau sẽ tải lại thư viện."),
            new(PlaceKind.Cache, "Tệp báo lỗi ứng dụng", [Path.Join(local, "CrashDumps")], "Xóa trong %LOCALAPPDATA%\\CrashDumps nếu bạn không cần gửi báo lỗi."),
        };
        places.AddRange(VirtualDisks(local));
        return [.. places.Select(p => p with { Paths = [.. p.Paths.Where(path => p.Kind == PlaceKind.VirtualDisk ? File.Exists(path) : Directory.Exists(path))] }).Where(p => p.Paths.Count > 0)];
    }

    private static string Downloads(string home)
    {
        // Người dùng có thể đã chuyển Tải xuống sang ổ khác.
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
        return key?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") is string { Length: > 0 } path ? path : Path.Join(home, "Downloads");
    }

    private static IReadOnlyList<string> Chromium(string data) =>
        [.. Folders(data).Where(p => Path.GetFileName(p) is var name && (name == "Default" || name.StartsWith("Profile ")))
            .SelectMany(p => new[] { "Cache", "Code Cache" }.Select(c => Path.Join(p, c)))];

    private static IEnumerable<Place> VirtualDisks(string local)
    {
        var disks = new List<Place>();
        using var list = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        foreach (var id in list?.GetSubKeyNames() ?? [])
        {
            using var distro = list!.OpenSubKey(id);
            if (distro?.GetValue("BasePath") is not string folder) continue;
            if (folder.StartsWith(@"\\?\")) folder = folder[4..];
            disks.Add(new Place(PlaceKind.VirtualDisk, $"WSL: {distro.GetValue("DistributionName")}", [Path.Join(folder, distro.GetValue("VhdFileName") as string ?? "ext4.vhdx")]));
        }
        disks.Add(new Place(PlaceKind.VirtualDisk, "Docker: dữ liệu", [Path.Join(local, @"Docker\wsl\disk\docker_data.vhdx")]));
        return disks;
    }

    private static string[] Folders(string path)
    {
        try { return Directory.GetDirectories(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static SystemState State()
    {
        const string updates = @"SOFTWARE\Microsoft\Windows\CurrentVersion\";
        using var policy = Registry.CurrentUser.OpenSubKey(updates + @"StorageSense\Parameters\StoragePolicy");
        return new SystemState(TimeSpan.FromMilliseconds(Environment.TickCount64), Exists(updates + @"WindowsUpdate\Auto Update\RebootRequired") || Exists(updates + @"Component Based Servicing\RebootPending"),
            policy?.GetValue("01") is int on ? on == 1 : null);

        static bool Exists(string path)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var key = root.OpenSubKey(path);
                return key is not null;
            }
            catch (System.Security.SecurityException) { return false; }
        }
    }
}
