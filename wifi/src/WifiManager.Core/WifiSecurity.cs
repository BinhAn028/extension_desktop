namespace WifiManager.Core;

/// <summary>Các phương thức bảo mật mà một mạng chấp nhận; mạng chuyển tiếp có nhiều cờ cùng lúc.</summary>
[Flags]
public enum WifiSecurity
{
    Open = 0,
    EnhancedOpen = 1,
    Wep = 2,
    WpaPersonal = 4,
    Wpa2Personal = 8,
    Wpa3Personal = 16,
    WpaEnterprise = 32,
    Wpa2Enterprise = 64,
    Wpa3Enterprise = 128,
}

public static class WifiSecurityExtensions
{
    private const WifiSecurity Enterprise =
        WifiSecurity.WpaEnterprise | WifiSecurity.Wpa2Enterprise | WifiSecurity.Wpa3Enterprise;

    public static bool IsEnterprise(this WifiSecurity security) => (security & Enterprise) != 0;

    /// <summary>Không mã hóa, hoặc chỉ có kiểu mã hóa đã bị phá (WEP, WPA đời đầu).</summary>
    public static bool IsWeak(this WifiSecurity security) =>
        security is WifiSecurity.Open or WifiSecurity.Wep or WifiSecurity.WpaPersonal or WifiSecurity.WpaEnterprise;

    public static string ToLabel(this WifiSecurity security)
    {
        if (security == WifiSecurity.Open)
        {
            return "Mở (không mã hóa)";
        }

        if (security.HasFlag(WifiSecurity.Wep))
        {
            return "WEP";
        }

        if (security.HasFlag(WifiSecurity.EnhancedOpen))
        {
            return "Enhanced Open (OWE)";
        }

        var enterprise = security.IsEnterprise();
        var (wpa, wpa2, wpa3) = enterprise
            ? (WifiSecurity.WpaEnterprise, WifiSecurity.Wpa2Enterprise, WifiSecurity.Wpa3Enterprise)
            : (WifiSecurity.WpaPersonal, WifiSecurity.Wpa2Personal, WifiSecurity.Wpa3Personal);
        (WifiSecurity Flag, string Name)[] versions = [(wpa, "WPA"), (wpa2, "WPA2"), (wpa3, "WPA3")];
        var names = versions.Where(v => security.HasFlag(v.Flag)).Select(v => v.Name);
        return $"{string.Join('/', names)}-{(enterprise ? "Enterprise" : "Personal")}";
    }
}
