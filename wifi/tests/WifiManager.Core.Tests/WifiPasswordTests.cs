using WifiManager.Core;

namespace WifiManager.Core.Tests;

public class WifiPasswordTests
{
    private static readonly ProfileSecurity Wpa2 = new("WPA2PSK", "AES");
    private static readonly ProfileSecurity Wpa3 = new("WPA3SAE", "AES");
    private static readonly string RawKey = string.Concat(Enumerable.Repeat("0aF9", 16));

    [Theory]
    [InlineData("12345678")]
    [InlineData("a b c d !~")]
    public void Accepts_8_to_63_printable_ascii_characters(string password)
    {
        Assert.Null(WifiPassword.Validate(password, Wpa2));
        Assert.Null(WifiPassword.Validate(password, Wpa3));
        Assert.Null(WifiPassword.Validate(new string('x', 63), Wpa3));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1234567")]
    [InlineData("mật khẩu nhà")]
    [InlineData("tab\there123")]
    public void Rejects_passwords_windows_would_refuse(string password) =>
        Assert.NotNull(WifiPassword.Validate(password, Wpa2));

    [Fact]
    public void Accepts_a_raw_64_digit_hex_key_only_where_the_protocol_allows_it()
    {
        Assert.Null(WifiPassword.Validate(RawKey, Wpa2));
        Assert.NotNull(WifiPassword.Validate(RawKey, Wpa3));
        Assert.NotNull(WifiPassword.Validate(new string('x', 64), Wpa2));
    }

    [Fact]
    public void Only_networks_with_a_shared_key_need_a_password()
    {
        Assert.True(Wpa2.NeedsPassword);
        Assert.True(Wpa3.NeedsPassword);
        Assert.False(new ProfileSecurity("open", "none").NeedsPassword);
        Assert.False(new ProfileSecurity("OWE", "AES").NeedsPassword);
    }
}
