using WifiManager.Core;

namespace WifiManager.Core.Tests;

public class WifiSecurityTests
{
    [Theory]
    [InlineData(WifiSecurity.Open, "Mở (không mã hóa)")]
    [InlineData(WifiSecurity.EnhancedOpen, "Enhanced Open (OWE)")]
    [InlineData(WifiSecurity.Wep, "WEP")]
    [InlineData(WifiSecurity.Wpa2Personal, "WPA2-Personal")]
    [InlineData(WifiSecurity.WpaPersonal | WifiSecurity.Wpa2Personal, "WPA/WPA2-Personal")]
    [InlineData(WifiSecurity.Wpa2Personal | WifiSecurity.Wpa3Personal, "WPA2/WPA3-Personal")]
    [InlineData(WifiSecurity.Wpa2Enterprise | WifiSecurity.Wpa3Enterprise, "WPA2/WPA3-Enterprise")]
    public void Has_the_familiar_label(WifiSecurity security, string label) => Assert.Equal(label, security.ToLabel());

    [Theory]
    [InlineData(WifiSecurity.Open, true)]
    [InlineData(WifiSecurity.Wep, true)]
    [InlineData(WifiSecurity.WpaPersonal, true)]
    [InlineData(WifiSecurity.EnhancedOpen, false)]
    [InlineData(WifiSecurity.WpaPersonal | WifiSecurity.Wpa2Personal, false)]
    [InlineData(WifiSecurity.Wpa3Personal, false)]
    [InlineData(WifiSecurity.Wpa2Enterprise, false)]
    public void Flags_networks_without_sound_encryption(WifiSecurity security, bool weak) =>
        Assert.Equal(weak, security.IsWeak());

    [Fact]
    public void Knows_enterprise_networks()
    {
        Assert.True(WifiSecurity.Wpa2Enterprise.IsEnterprise());
        Assert.False(WifiSecurity.Wpa2Personal.IsEnterprise());
    }
}
