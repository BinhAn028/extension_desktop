using System.Xml.Linq;

namespace WifiManager.Core;

public enum ProfileScope
{
    AllUsers,
    CurrentUser,

    /// <summary>Do quản trị viên áp qua Group Policy; chỉ đọc.</summary>
    GroupPolicy,
}

/// <summary>Cặp giá trị &lt;authentication&gt;/&lt;encryption&gt; trong profile WLAN của Windows.</summary>
public sealed record ProfileSecurity(string Authentication, string Encryption, bool TransitionMode = false)
{
    public bool NeedsPassword => Authentication is "WPAPSK" or "WPA2PSK" or "WPA3SAE";
}

/// <summary>XML gốc của profile. Khóa bên trong luôn ở dạng Windows đã mã hóa.</summary>
public sealed record ProfileDocument(string Xml, ProfileScope Scope);

/// <param name="Security">Null khi Windows không cho đọc nội dung profile.</param>
public sealed record SavedProfile(
    string Name,
    WifiSecurity? Security,
    bool HasSharedKey,
    bool AutoConnect,
    ProfileScope Scope);

/// <summary>Tạo và đọc XML theo schema WLANProfile của Windows.</summary>
public static class WlanProfileXml
{
    private static readonly XNamespace V1 = "http://www.microsoft.com/networking/WLAN/profile/v1";
    private static readonly XNamespace V4 = "http://www.microsoft.com/networking/WLAN/profile/v4";

    /// <param name="profileName">Mặc định là tên mạng.</param>
    public static string Create(Ssid ssid, ProfileSecurity security, string? password, bool autoConnect, string? profileName = null)
    {
        var name = ssid.ToString();
        var profile = new XElement(V1 + "WLANProfile",
            new XElement(V1 + "name", profileName ?? name),
            new XElement(V1 + "SSIDConfig",
                new XElement(V1 + "SSID",
                    new XElement(V1 + "hex", ssid.Hex),
                    new XElement(V1 + "name", name))),
            new XElement(V1 + "connectionType", "ESS"),
            new XElement(V1 + "connectionMode", Mode(autoConnect)),
            new XElement(V1 + "MSM",
                new XElement(V1 + "security",
                    new XElement(V1 + "authEncryption",
                        new XElement(V1 + "authentication", security.Authentication),
                        new XElement(V1 + "encryption", security.Encryption),
                        new XElement(V1 + "useOneX", false),
                        security.TransitionMode ? new XElement(V4 + "transitionMode", true) : null),
                    password is null ? null : new XElement(V1 + "sharedKey",
                        new XElement(V1 + "keyType", password.Length == 64 ? "networkKey" : "passPhrase"),
                        new XElement(V1 + "protected", false),
                        new XElement(V1 + "keyMaterial", password)))));
        return profile.ToString(SaveOptions.DisableFormatting);
    }

    public static SavedProfile Parse(string name, ProfileDocument document)
    {
        var root = XElement.Parse(document.Xml);
        return new SavedProfile(
            name,
            ReadSecurity(root),
            HasSharedKey: root.Descendants(V1 + "sharedKey").Any(),
            AutoConnect: (string?)root.Element(V1 + "connectionMode") != Mode(false),
            document.Scope);
    }

    public static string WithAutoConnect(string xml, bool autoConnect)
    {
        var root = XElement.Parse(xml, LoadOptions.PreserveWhitespace);
        root.Element(V1 + "connectionMode")?.Remove();
        root.Element(V1 + "connectionType")!.AddAfterSelf(new XElement(V1 + "connectionMode", Mode(autoConnect)));
        return root.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Mật khẩu dạng rõ; null nếu mạng không dùng khóa chung hoặc Windows chỉ trả khóa đã mã hóa.</summary>
    public static string? ReadPlaintextKey(string xml)
    {
        var key = XElement.Parse(xml).Descendants(V1 + "sharedKey").FirstOrDefault();
        return (bool?)key?.Element(V1 + "protected") == false ? (string?)key!.Element(V1 + "keyMaterial") : null;
    }

    private static string Mode(bool autoConnect) => autoConnect ? "auto" : "manual";

    private static WifiSecurity ReadSecurity(XElement root)
    {
        var settings = root.Descendants(V1 + "authEncryption").FirstOrDefault();
        var transition = (bool?)settings?.Element(V4 + "transitionMode") == true;
        return (string?)settings?.Element(V1 + "authentication") switch
        {
            "shared" => WifiSecurity.Wep,
            "WPA" => WifiSecurity.WpaEnterprise,
            "WPAPSK" => WifiSecurity.WpaPersonal,
            "WPA2" => WifiSecurity.Wpa2Enterprise,
            "WPA2PSK" => WifiSecurity.Wpa2Personal,
            "WPA3" or "WPA3ENT" or "WPA3ENT192" => WifiSecurity.Wpa3Enterprise,
            "WPA3SAE" => WifiSecurity.Wpa3Personal | (transition ? WifiSecurity.Wpa2Personal : 0),
            "OWE" => WifiSecurity.EnhancedOpen,
            _ => (string?)settings?.Element(V1 + "encryption") == "WEP" ? WifiSecurity.Wep : WifiSecurity.Open,
        };
    }
}

public static class WifiPassword
{
    /// <summary>Trả về lý do mật khẩu không hợp lệ, hoặc null nếu dùng được.</summary>
    public static string? Validate(string password, ProfileSecurity security)
    {
        // WPA/WPA2 cho phép nhập thẳng khóa 256 bit dạng hex thay cho mật khẩu; WPA3 thì không.
        if (password.Length == 64 && security.Authentication != "WPA3SAE" && password.All(char.IsAsciiHexDigit))
        {
            return null;
        }

        if (password.Length is < 8 or > 63)
        {
            return "Mật khẩu Wi-Fi phải dài từ 8 đến 63 ký tự.";
        }

        return password.All(c => c is >= ' ' and <= '~')
            ? null
            : "Mật khẩu Wi-Fi chỉ gồm chữ không dấu, số và ký hiệu.";
    }
}
