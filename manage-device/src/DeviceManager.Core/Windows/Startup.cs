using System.Runtime.Versioning;
using DeviceManager.Core.Apps;
using Microsoft.Win32;

namespace DeviceManager.Core.Windows;

/// <summary>Đọc các mục mở cùng Windows ở đúng những nơi Task Manager đọc.</summary>
[SupportedOSPlatform("windows")]
internal static class Startup
{
    private const string Run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string StoreApps = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    public static IReadOnlyList<StartupItem> Read()
    {
        var items = new List<StartupItem>();
        foreach (var (hive, view, approved, source) in new[]
        {
            (RegistryHive.CurrentUser, RegistryView.Default, "Run", "Của bạn"),
            (RegistryHive.LocalMachine, RegistryView.Registry64, "Run", "Mọi tài khoản"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, "Run32", "Mọi tài khoản"),
        })
            Try(() =>
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var run = root.OpenSubKey(Run);
                foreach (var name in run?.GetValueNames() ?? [])
                    if (name.Length > 0) items.Add(new StartupItem(name, run!.GetValue(name)?.ToString() ?? "", source, IsEnabled(hive, approved, name)));
            });

        foreach (var (folder, hive, source) in new[]
        {
            (Environment.SpecialFolder.Startup, RegistryHive.CurrentUser, "Của bạn"),
            (Environment.SpecialFolder.CommonStartup, RegistryHive.LocalMachine, "Mọi tài khoản"),
        })
            Try(() =>
            {
                foreach (var file in new DirectoryInfo(Environment.GetFolderPath(folder)).EnumerateFiles().Where(f => !f.Attributes.HasFlag(FileAttributes.Hidden)))
                    items.Add(new StartupItem(Path.GetFileNameWithoutExtension(file.Name), file.FullName, source, IsEnabled(hive, "StartupFolder", file.Name)));
            });

        using var packages = Registry.CurrentUser.OpenSubKey(StoreApps);
        foreach (var package in packages?.GetSubKeyNames() ?? [])
            Try(() =>
            {
                using var app = packages!.OpenSubKey(package);
                foreach (var task in app?.GetSubKeyNames() ?? [])
                {
                    using var state = app!.OpenSubKey(task);
                    // 2 là người dùng bật, 4 là chính sách bật; các giá trị khác là tắt.
                    if (state?.GetValue("State") is int value) items.Add(new StartupItem(package.Split('_')[0], task, "Microsoft Store", value is 2 or 4));
                }
            });
        return [.. items.OrderByDescending(i => i.Enabled).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Byte đầu là số lẻ khi người dùng đã tắt. Không có giá trị nghĩa là chưa từng bị tắt.</summary>
    private static bool IsEnabled(RegistryHive hive, string kind, string name)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(Approved + kind);
        return key?.GetValue(name) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0;
    }

    private static void Try(Action read)
    {
        try { read(); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { } // Một nơi bị chặn thì vẫn hiện các nơi còn lại.
    }
}
