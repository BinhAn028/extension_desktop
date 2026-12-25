using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using WifiManager.App.Services;
using WifiManager.Core;
using Wpf.Ui.Controls;

namespace WifiManager.App.Views;

/// <summary>Hiện mật khẩu của đúng một mạng rồi tự đóng. Chạy trong tiến trình admin riêng, không ghi mật khẩu ra đâu cả.</summary>
public partial class RevealWindow : FluentWindow
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly string? _password;
    private int _secondsLeft = 60;
    private bool _copied;

    public RevealWindow(string profileName, Func<string?> readPassword)
    {
        InitializeComponent();
        Loaded += (_, _) => App.ApplyTheme(AppSettings.Load(AppSettings.DefaultPath).Theme, this);
        NetworkName.Text = profileName;
        try
        {
            _password = readPassword();
        }
        catch (WlanException e)
        {
            Fail(e.Message);
            return;
        }

        if (_password is null)
        {
            Fail("Windows không cung cấp mật khẩu của mạng này. Mạng không dùng mật khẩu chung, hoặc tài khoản chưa có quyền quản trị.");
            return;
        }

        PasswordText.Text = _password;
        ShowCountdown();
        _timer.Tick += (_, _) =>
        {
            _secondsLeft--;
            ShowCountdown();
            if (_secondsLeft <= 0)
            {
                Close();
            }
        };
        _timer.Start();
        Closed += (_, _) => Clear();
    }

    private void Fail(string message)
    {
        Problem.Text = message;
        Problem.Visibility = Visibility.Visible;
        PasswordPanel.Visibility = CopyButton.Visibility = Visibility.Collapsed;
    }

    private void ShowCountdown() =>
        Countdown.Text = $"Cửa sổ tự đóng sau {_secondsLeft} giây. Mật khẩu đã sao chép cũng bị xóa khỏi clipboard khi đóng.";

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var data = new DataObject(DataFormats.UnicodeText, _password!);

        // Không cho lịch sử clipboard giữ lại, và không cho Windows đồng bộ mật khẩu lên đám mây.
        foreach (var format in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
        {
            data.SetData(format, new MemoryStream(new byte[sizeof(int)]));
        }

        try
        {
            Clipboard.SetDataObject(data, copy: true);
            _copied = true;
            CopyButton.Content = "Đã sao chép";
        }
        catch (ExternalException)
        {
            CopyButton.Content = "Clipboard đang bận, thử lại";
        }
    }

    private void Clear()
    {
        _timer.Stop();
        try
        {
            if (_copied && Clipboard.GetText() == _password)
            {
                Clipboard.Clear();
            }
        }
        catch (ExternalException)
        {
            // Ứng dụng khác đang giữ clipboard; không còn gì làm được khi cửa sổ đã đóng.
        }
    }
}
