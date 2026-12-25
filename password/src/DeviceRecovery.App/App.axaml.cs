using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DeviceRecovery.App.ViewModels;

namespace DeviceRecovery.App;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var viewModel = new MainViewModel(TimeProvider.System, uri => TopLevel.GetTopLevel(window)!.Launcher.LaunchUriAsync(uri));
            window.DataContext = viewModel;
            desktop.MainWindow = window;

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            timer.Tick += (_, _) => viewModel.Tick();
            timer.Start();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
