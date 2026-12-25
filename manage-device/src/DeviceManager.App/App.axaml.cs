using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using DeviceManager.App.ViewModels;
using DeviceManager.Core;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Windows;

namespace DeviceManager.App;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            ILocalPlatform platform = OperatingSystem.IsWindows() ? new WindowsPlatform() : new BasicPlatform();
            var viewModel = new MainViewModel(new AppServices(platform, Tools.Find,
                async () => [.. (await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = true, Title = "Chọn thư mục cần quét" }))
                    .Select(f => f.TryGetLocalPath()).OfType<string>()],
                async name => (await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = $"Chọn tệp chạy của {name}" })).FirstOrDefault()?.TryGetLocalPath()));
            window.DataContext = viewModel;
            window.Closed += (_, _) => viewModel.Dispose();
            desktop.MainWindow = window;

            var timer = new DispatcherTimer { Interval = ProcessTracker.Interval };
            timer.Tick += async (_, _) => await viewModel.TickAsync();
            timer.Start();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
