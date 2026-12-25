using System.Xml.Linq;
using System.Xml.Schema;
using WifiManager.Core;

namespace WifiManager.Core.Tests;

public class WlanProfileXmlTests
{
    private static readonly XNamespace V1 = "http://www.microsoft.com/networking/WLAN/profile/v1";
    private static readonly XNamespace V4 = "http://www.microsoft.com/networking/WLAN/profile/v4";
    private static readonly ProfileSecurity Wpa2 = new("WPA2PSK", "AES");
    private static readonly ProfileSecurity Wpa3Transition = new("WPA3SAE", "AES", TransitionMode: true);
    private static readonly ProfileSecurity Open = new("open", "none");

    private static string Value(string xml, XName name) => XDocument.Parse(xml).Descendants(name).Single().Value;

    [Fact]
    public void Special_characters_survive_unchanged()
    {
        const string password = " a<b>&\"c'd ";

        var xml = WlanProfileXml.Create(Ssid.FromText("Tom & <Jerry>"), Wpa2, password, autoConnect: true);

        Assert.Equal(password, Value(xml, V1 + "keyMaterial"));
        Assert.Equal("Tom & <Jerry>", XDocument.Parse(xml).Root!.Element(V1 + "name")!.Value);
        Assert.Equal(Ssid.FromText("Tom & <Jerry>").Hex, Value(xml, V1 + "hex"));
    }

    [Fact]
    public void Passphrase_and_raw_key_use_different_key_types()
    {
        Assert.Equal("passPhrase", Value(WlanProfileXml.Create(Ssid.FromText("A"), Wpa2, "matkhau123", true), V1 + "keyType"));
        Assert.Equal("networkKey", Value(WlanProfileXml.Create(Ssid.FromText("A"), Wpa2, new string('a', 64), true), V1 + "keyType"));
    }

    [Fact]
    public void Open_network_has_no_key() =>
        Assert.Empty(XDocument.Parse(WlanProfileXml.Create(Ssid.FromText("A"), Open, null, true)).Descendants(V1 + "sharedKey"));

    [Fact]
    public void Wpa3_transition_mode_uses_the_v4_namespace()
    {
        Assert.Equal("true", Value(WlanProfileXml.Create(Ssid.FromText("A"), Wpa3Transition, "matkhau123", true), V4 + "transitionMode"));
        Assert.Empty(XDocument.Parse(WlanProfileXml.Create(Ssid.FromText("A"), Wpa2, "matkhau123", true)).Descendants(V4 + "transitionMode"));
    }

    [Theory]
    [InlineData(true, "auto")]
    [InlineData(false, "manual")]
    public void Auto_connect_maps_to_connection_mode(bool auto, string mode) =>
        Assert.Equal(mode, Value(WlanProfileXml.Create(Ssid.FromText("A"), Open, null, auto), V1 + "connectionMode"));

    [Fact]
    public void Changing_auto_connect_keeps_the_encrypted_key()
    {
        var saved = Protected(WlanProfileXml.Create(Ssid.FromText("A"), Wpa2, "matkhau123", autoConnect: true), "01000000D08C9DDF");

        var changed = WlanProfileXml.WithAutoConnect(saved, false);

        Assert.Equal("manual", Value(changed, V1 + "connectionMode"));
        Assert.Equal("01000000D08C9DDF", Value(changed, V1 + "keyMaterial"));
    }

    [Fact]
    public void Turning_off_auto_connect_works_when_the_profile_omits_the_element()
    {
        // Schema cho phép bỏ connectionMode (mặc định là auto); phần tử mới phải nằm ngay sau connectionType.
        var document = XDocument.Parse(WlanProfileXml.Create(Ssid.FromText("A"), Open, null, true));
        document.Descendants(V1 + "connectionMode").Remove();

        var changed = XDocument.Parse(WlanProfileXml.WithAutoConnect(document.ToString(), false));

        Assert.Equal(V1 + "connectionMode", ((XElement)changed.Root!.Element(V1 + "connectionType")!.NextNode!).Name);
        Assert.Equal("manual", changed.Descendants(V1 + "connectionMode").Single().Value);
    }

    [Fact]
    public void Reads_back_what_the_saved_networks_page_shows()
    {
        var xml = WlanProfileXml.Create(Ssid.FromText("Nhà"), Wpa3Transition, "matkhau123", autoConnect: false);

        var profile = WlanProfileXml.Parse("Nhà", new ProfileDocument(xml, ProfileScope.CurrentUser));

        Assert.Equal(
            new SavedProfile("Nhà", WifiSecurity.Wpa2Personal | WifiSecurity.Wpa3Personal, true, false, ProfileScope.CurrentUser),
            profile);
    }

    [Theory]
    [InlineData("open", "none", WifiSecurity.Open)]
    [InlineData("open", "WEP", WifiSecurity.Wep)]
    [InlineData("WPAPSK", "TKIP", WifiSecurity.WpaPersonal)]
    [InlineData("WPA2", "AES", WifiSecurity.Wpa2Enterprise)]
    [InlineData("WPA3ENT192", "GCMP256", WifiSecurity.Wpa3Enterprise)]
    [InlineData("OWE", "AES", WifiSecurity.EnhancedOpen)]
    public void Maps_profile_authentication_to_security(string authentication, string encryption, WifiSecurity expected)
    {
        var xml = WlanProfileXml.Create(Ssid.FromText("A"), new ProfileSecurity(authentication, encryption), null, true);

        Assert.Equal(expected, WlanProfileXml.Parse("A", new ProfileDocument(xml, ProfileScope.AllUsers)).Security);
    }

    [Fact]
    public void Plaintext_key_is_returned_only_when_windows_decrypted_it()
    {
        var plain = WlanProfileXml.Create(Ssid.FromText("A"), Wpa2, "matkhau123", true);

        Assert.Equal("matkhau123", WlanProfileXml.ReadPlaintextKey(plain));
        Assert.Null(WlanProfileXml.ReadPlaintextKey(Protected(plain, "01000000D08C9DDF")));
        Assert.Null(WlanProfileXml.ReadPlaintextKey(WlanProfileXml.Create(Ssid.FromText("A"), Open, null, true)));
    }

    /// <summary>Đối chiếu với chính schema mà Windows dùng, nên chỉ chạy được trên Windows.</summary>
    [Fact]
    public void Created_profiles_match_the_schema_shipped_with_windows()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "L2Schemas");
        Assert.SkipUnless(Directory.Exists(folder), "Cần thư mục L2Schemas của Windows.");
        var schemas = new XmlSchemaSet();
        schemas.Add(null, Path.Combine(folder, "WLAN_profile_v1.xsd"));

        string[] profiles =
        [
            WlanProfileXml.Create(Ssid.FromText("Nhà & bếp"), Wpa2, "matkhau123", true),
            WlanProfileXml.Create(Ssid.FromText("A"), Wpa3Transition, "matkhau123", false),
            WlanProfileXml.Create(Ssid.FromText("A"), new ProfileSecurity("WPAPSK", "TKIP"), new string('0', 64), true),
            WlanProfileXml.Create(Ssid.FromText("A"), new ProfileSecurity("OWE", "AES"), null, true),
            WlanProfileXml.Create(Ssid.FromBytes([0xFF, 0xFE, 0x07]), Open, null, true),
        ];

        foreach (var profile in profiles)
        {
            XDocument.Parse(profile).Validate(schemas, (_, e) => Assert.Fail($"{e.Message}\n{profile}"));
        }
    }

    private static string Protected(string xml, string encryptedKey)
    {
        var document = XDocument.Parse(xml);
        document.Descendants(V1 + "protected").Single().Value = "true";
        document.Descendants(V1 + "keyMaterial").Single().Value = encryptedKey;
        return document.ToString(SaveOptions.DisableFormatting);
    }
}
