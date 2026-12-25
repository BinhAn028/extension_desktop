using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WifiManager.App.Services;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>Tùy chọn giao diện, lưu ở máy. Không bao giờ chứa tên mạng hay mật khẩu.</summary>
public sealed record AppSettings(AppTheme Theme = AppTheme.System, int AutoScanSeconds = 15, bool MeasureLatency = true, bool CompactMenu = false)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WifiManager", "settings.json");

    /// <summary>File thiếu hoặc hỏng thì dùng mặc định, vì mất tùy chọn không đáng để chặn ứng dụng khởi động.</summary>
    public static AppSettings Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new AppSettings();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
    }
}
