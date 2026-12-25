using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using Windows.Security.Credentials.UI;

namespace WifiManager.App.Services;

/// <summary>
/// Xác thực bằng Windows Hello (nếu máy đã thiết lập) rồi xin quyền admin qua UAC.
/// Mật khẩu chỉ được đọc và hiển thị trong tiến trình admin riêng, không truyền về ứng dụng chính.
/// </summary>
public sealed class WindowsPasswordRevealer(Window owner) : IPasswordRevealer
{
    public const string Argument = "--reveal";
    private const int CancelledByUser = 1223;

    public async Task<bool> RevealAsync(Guid interfaceId, string profileName)
    {
        if (await UserConsentVerifier.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available)
        {
            var result = await UserConsentVerifierInterop.RequestVerificationForWindowAsync(
                new WindowInteropHelper(owner).Handle, $"Xác nhận danh tính để xem mật khẩu mạng \"{profileName}\"");
            if (result != UserConsentVerificationResult.Verified)
            {
                return false;
            }
        }

        // Tên mạng do người khác đặt nên phải đi qua ArgumentList để được trích dẫn đúng.
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        start.ArgumentList.Add(Argument);
        start.ArgumentList.Add(interfaceId.ToString());
        start.ArgumentList.Add(profileName);
        try
        {
            using var process = Process.Start(start);
            return true;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == CancelledByUser)
        {
            return false;
        }
    }
}
