using WifiManager.Core.Native;

namespace WifiManager.Core.Tests;

/// <summary>Kích thước lấy từ Windows.Win32.winmd (metadata chính thức của Microsoft), kiến trúc 64 bit.</summary>
public unsafe class NativeLayoutTests
{
    [Fact]
    public void Struct_sizes_match_the_windows_sdk()
    {
        Assert.Equal(36, sizeof(DOT11_SSID));
        Assert.Equal(532, sizeof(WLAN_INTERFACE_INFO));
        Assert.Equal(360, sizeof(WLAN_BSS_ENTRY));
        Assert.Equal(628, sizeof(WLAN_AVAILABLE_NETWORK));
        Assert.Equal(604, sizeof(WLAN_CONNECTION_ATTRIBUTES));
        Assert.Equal(516, sizeof(WLAN_PROFILE_INFO));
        Assert.Equal(40, sizeof(WLAN_CONNECTION_PARAMETERS));
        Assert.Equal(40, sizeof(WLAN_NOTIFICATION_DATA));
        Assert.Equal(572, sizeof(WLAN_CONNECTION_NOTIFICATION_DATA));
    }

    [Fact]
    public void Connection_parameters_fields_are_where_windows_reads_them()
    {
        WLAN_CONNECTION_PARAMETERS p;
        Assert.Equal(8, (byte*)&p.strProfile - (byte*)&p);
        Assert.Equal(16, (byte*)&p.pDot11Ssid - (byte*)&p);
        Assert.Equal(24, (byte*)&p.pDesiredBssidList - (byte*)&p);
        Assert.Equal(32, (byte*)&p.dot11BssType - (byte*)&p);
        Assert.Equal(36, (byte*)&p.dwFlags - (byte*)&p);
    }
}
