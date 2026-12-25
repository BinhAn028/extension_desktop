using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using WifiManager.App.Services;
using WifiManager.App.ViewModels;
using WifiManager.Core;
using Wpf.Ui.Controls;

namespace WifiManager.App.Views;

public partial class MainWindow : FluentWindow, IUserInteraction
{
    /// <summary>Dưới bề ngang này thanh bên thu lại còn biểu tượng, nhường chỗ cho danh sách.</summary>
    private const double CompactWidth = 1240;

    /// <summary>Cửa sổ quá hẹp nên menu buộc phải thu gọn, bất kể lựa chọn của người dùng.</summary>
    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.Register(nameof(IsNarrow), typeof(bool), typeof(MainWindow));

    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(MainWindow));

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow(IWlanClient client, ILatencyProbe probe, string settingsPath)
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        ViewModel = new MainViewModel(new WifiMonitor(client), this, new WindowsPasswordRevealer(this), probe, settingsPath);
        DataContext = ViewModel;

        SizeChanged += (_, _) => UpdateMenu();
        _timer.Tick += OnTick;
        Loaded += (_, _) =>
        {
            // WPF-UI chỉ đổi được giao diện của cửa sổ đã tải xong.
            ApplyTheme();
            ViewModel.Settings.Changed += ApplyTheme;
            ViewModel.Settings.Changed += UpdateMenu;
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    public MainViewModel ViewModel { get; }

    public bool IsNarrow => (bool)GetValue(IsNarrowProperty);

    public bool IsCompact => (bool)GetValue(IsCompactProperty);

    public async Task<ConnectRequest?> AskConnectAsync(AccessPoint accessPoint, string? error)
    {
        var form = new ConnectForm(accessPoint, error);
        var dialog = new ContentDialog(Dialogs)
        {
            Title = $"Kết nối \"{accessPoint.Ssid}\"",
            Content = form,
            PrimaryButtonText = "Kết nối",
            CloseButtonText = "Hủy",
        };
        dialog.Closing += (_, e) => e.Cancel = e.Result == ContentDialogResult.Primary && !form.Validate();
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? form.Request : null;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string action)
    {
        var dialog = new ContentDialog(Dialogs)
        {
            Title = title,
            Content = new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = action,
            PrimaryButtonAppearance = ControlAppearance.Danger,
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    public void Notify(string title, string message, bool isError = false) => new Snackbar(Snackbars)
    {
        Title = title,
        Content = message,
        Appearance = isError ? ControlAppearance.Danger : ControlAppearance.Secondary,
        Timeout = TimeSpan.FromSeconds(isError ? 8 : 4),
    }.Show();

    public void OpenSettings(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();

    private void UpdateMenu()
    {
        SetValue(IsNarrowProperty, ActualWidth < CompactWidth);
        SetValue(IsCompactProperty, IsNarrow || ViewModel.Settings.CompactMenu);
    }

    /// <summary>Tên nhóm nằm trong mục đầu nhóm nên phải chặn cú bấm trước khi ListBoxItem nhận được.</summary>
    private void OnGroupPressed(object sender, System.Windows.Input.MouseButtonEventArgs e) => e.Handled = true;

    private void ApplyTheme() => App.ApplyTheme(ViewModel.Settings.Theme, this);

    private async void OnTick(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized)
        {
            await ViewModel.TickAsync(DateTime.Now);
        }
    }
}
