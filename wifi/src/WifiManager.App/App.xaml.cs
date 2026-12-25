using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using WifiManager.App.Services;
using WifiManager.App.Views;
using WifiManager.Core.Native;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace WifiManager.App;

public partial class App : Application
{
    private WlanClient? _client;

    private const string PaletteFolder = "/WifiManager;component/Themes/";

    public App() => ApplicationThemeManager.Changed += (theme, _) => LoadPalette(theme);

    /// <param name="window">Cửa sổ sẽ tự đổi màu theo Windows khi chọn "Theo hệ thống".</param>
    public static void ApplyTheme(AppTheme theme, Window window)
    {
        if (theme == AppTheme.System)
        {
            SystemThemeWatcher.Watch(window, WindowBackdropType.None, updateAccents: false);
            ApplicationThemeManager.ApplySystemTheme(updateAccent: false);
        }
        else
        {
            SystemThemeWatcher.UnWatch(window);
            ApplicationThemeManager.Apply(theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light, WindowBackdropType.None, updateAccent: false);
        }

        // Sự kiện Changed không phát khi giao diện vốn đã đúng, ví dụ ở lần mở đầu tiên.
        LoadPalette(ApplicationThemeManager.GetAppTheme());
    }

    private static void LoadPalette(ApplicationTheme theme)
    {
        var name = theme switch { ApplicationTheme.Dark => "Dark", ApplicationTheme.HighContrast => "HighContrast", _ => "Light" };
        var dictionaries = Current.Resources.MergedDictionaries;
        var index = dictionaries.ToList().FindIndex(d => d.Source?.OriginalString.StartsWith(PaletteFolder, StringComparison.Ordinal) == true);
        dictionaries[index] = new ResourceDictionary { Source = new Uri($"{PaletteFolder}{name}.xaml", UriKind.Relative) };

        // Màu nhấn chung của bộ công cụ, không theo màu nhấn của Windows. WPF-UI tự chọn màu chữ nằm trên nó.
        if (theme != ApplicationTheme.HighContrast)
        {
            var accent = ((SolidColorBrush)dictionaries[index]["W.Accent"]).Color;
            ApplicationAccentColorManager.Apply(accent, accent, accent, accent);
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        // Giao diện tiếng Việt nên số và ngày giờ cũng theo kiểu Việt Nam.
        var culture = CultureInfo.GetCultureInfo("vi-VN");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        _client = new WlanClient();
        Window window = e.Args is [WindowsPasswordRevealer.Argument, var id, var profile] && Guid.TryParse(id, out var interfaceId)
            ? new RevealWindow(profile, () => _client.ReadPassword(interfaceId, profile))
            : new MainWindow(_client, new GatewayProbe(), AppSettings.DefaultPath);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _client?.Dispose();
        base.OnExit(e);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        System.Windows.MessageBox.Show(
            $"Ứng dụng gặp lỗi ngoài dự kiến:\n\n{e.Exception.Message}", "Quản lý Wi-Fi", System.Windows.MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
