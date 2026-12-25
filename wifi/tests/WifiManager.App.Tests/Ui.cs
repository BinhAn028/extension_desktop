using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace WifiManager.App.Tests;

/// <summary>Chạy test trên một luồng giao diện duy nhất, với đúng resource của ứng dụng.</summary>
internal static class Ui
{
    private static readonly Dispatcher Dispatcher = Start();

    public static Task Run(Func<Task> test) => Dispatcher.InvokeAsync(test).Task.Unwrap();

    /// <summary>Chờ bố cục, binding và các việc nền ưu tiên thấp chạy xong.</summary>
    public static async Task Settle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");
            var app = new TestApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            // Giống App.xaml; WPF không cho lớp con ở assembly khác gọi InitializeComponent.
            app.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Light });
            app.Resources.MergedDictionaries.Add(new ControlsDictionary());
            foreach (var name in new[] { "Themes/Light", "Styles" })
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"/WifiManager;component/{name}.xaml", UriKind.Relative) });
            }

            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>WPF tự gọi OnStartup ngay khi có Application; bỏ qua nó để test không mở cửa sổ thật với card Wi-Fi thật.</summary>
    private sealed class TestApp : App
    {
        protected override void OnStartup(StartupEventArgs e)
        {
        }
    }
}
