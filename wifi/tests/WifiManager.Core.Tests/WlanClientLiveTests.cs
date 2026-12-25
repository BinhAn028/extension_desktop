using System.Runtime.Versioning;
using WifiManager.Core;
using WifiManager.Core.Native;

namespace WifiManager.Core.Tests;

/// <summary>
/// Gọi wlanapi.dll thật nhưng chỉ đọc: không kết nối, không ngắt, không sửa profile nào.
/// Kết quả phụ thuộc phần cứng nên chỉ kiểm tra tính hợp lệ của dữ liệu.
/// </summary>
[SupportedOSPlatform("windows")]
public class WlanClientLiveTests
{
    [Fact]
    public async Task Reads_everything_windows_reports_without_errors()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Cần Windows.");
        using var client = new WlanClient();
        IReadOnlyList<WlanInterface> interfaces;
        try
        {
            interfaces = client.GetInterfaces();
        }
        catch (WlanException e) when (e.Code == WlanException.ServiceNotActive)
        {
            Assert.Skip("Dịch vụ WLAN không chạy trên máy này.");
            return;
        }

        Assert.SkipWhen(interfaces.Count == 0, "Máy này không có card Wi-Fi; đã mở được WLAN API nhưng không có gì để quét.");
        foreach (var adapter in interfaces)
        {
            Assert.NotEmpty(adapter.Description);
            client.GetSavedProfiles(adapter.Id);
            try
            {
                await client.ScanAsync(adapter.Id, TestContext.Current.CancellationToken);
                client.GetConnection(adapter.Id);
                Assert.All(client.GetAccessPoints(adapter.Id), ap =>
                {
                    Assert.InRange(ap.RssiDbm, -120, 0);
                    Assert.InRange(ap.Channel, 1, 233);
                    Assert.Matches("^([0-9A-F]{2}:){5}[0-9A-F]{2}$", ap.Bssid);
                });
            }
            catch (WlanException e) when (e.Code is WlanException.AccessDenied or WlanException.RadioOff)
            {
                Assert.Skip($"Không quét được trên máy này: {e.Message}");
            }
        }
    }

    [Fact]
    public void Unknown_interface_is_reported_as_an_error()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Cần Windows.");
        using var client = new WlanClient();

        var error = Assert.ThrowsAny<WlanException>(() => client.GetAccessPoints(Guid.NewGuid()));

        Assert.NotEmpty(error.Message);
    }
}
