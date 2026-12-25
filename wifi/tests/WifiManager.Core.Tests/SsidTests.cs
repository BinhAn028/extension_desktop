using System.Text;
using WifiManager.Core;

namespace WifiManager.Core.Tests;

public class SsidTests
{
    [Fact]
    public void Decodes_utf8_names() =>
        Assert.Equal("Cà phê Sáng ☕", Ssid.FromBytes(Encoding.UTF8.GetBytes("Cà phê Sáng ☕")).ToString());

    [Fact]
    public void Falls_back_to_latin1_when_bytes_are_not_utf8() =>
        Assert.Equal("Café", Ssid.FromBytes([0x43, 0x61, 0x66, 0xE9]).ToString());

    [Fact]
    public void Replaces_control_characters_so_the_name_is_safe_for_ui_and_xml()
    {
        Assert.Equal("A\uFFFDB", Ssid.FromBytes([0x41, 0x07, 0x42]).ToString());
        Assert.Equal("A\uFFFDB", Ssid.FromBytes([0x41, 0xEF, 0xBF, 0xBF, 0x42]).ToString());
        Assert.Equal("A\uFFFDB", Ssid.FromText("A\u202EB").ToString()); // Đổi chiều chữ để giả tên mạng quen.
        Assert.Equal("👨‍👩‍👧", Ssid.FromText("👨‍👩‍👧").ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("000000")]
    public void Empty_or_all_zero_ssid_is_hidden(string hex)
    {
        var ssid = Ssid.FromBytes(Convert.FromHexString(hex));

        Assert.True(ssid.IsHidden);
        Assert.Equal("(Mạng ẩn)", ssid.ToString());
    }

    [Fact]
    public void Names_that_look_alike_but_differ_in_bytes_are_different_networks() =>
        Assert.NotEqual(Ssid.FromText("Home"), Ssid.FromText("Home "));
}
