using System.Globalization;
using Avalonia;

namespace DeviceRecovery.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = new CultureInfo("vi-VN");
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = new CultureInfo("vi-VN");
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Cố ý không bật LogToTrace hoặc bộ ghi nhật ký nào (NFR-01).
    // Vẽ bằng phần mềm: khi dùng GPU, driver đồ họa tự ghi bộ nhớ đệm shader ra đĩa.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
        .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.Software] })
        .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
}
