using System.Windows;
using System.Windows.Controls;
using WifiManager.App.Services;
using WifiManager.Core;

namespace WifiManager.App.Views;

public partial class ConnectForm : UserControl
{
    private readonly ProfileSecurity _security;

    public ConnectForm(AccessPoint accessPoint, string? error)
    {
        InitializeComponent();
        _security = accessPoint.ConnectAs!;
        SecurityText.Text = $"Bảo mật: {accessPoint.Beacon.Security.ToLabel()}";
        ErrorBar.Message = error ?? "";
        ErrorBar.IsOpen = error is not null;
        OpenWarning.IsOpen = accessPoint.Beacon.Security == WifiSecurity.Open;
        PasswordPanel.Visibility = _security.NeedsPassword ? Visibility.Visible : Visibility.Collapsed;
        AutoConnect.IsChecked = accessPoint.Beacon.Security != WifiSecurity.Open;
        Loaded += (_, _) => Password.Focus();
    }

    public ConnectRequest Request => new(_security.NeedsPassword ? Password.Password : null, AutoConnect.IsChecked == true);

    /// <summary>Kiểm tra khi bấm Kết nối; nếu sai định dạng thì nêu lý do ngay dưới ô nhập.</summary>
    public bool Validate()
    {
        Problem.Text = _security.NeedsPassword ? WifiPassword.Validate(Password.Password, _security) ?? "" : "";
        if (Problem.Text.Length == 0)
        {
            return true;
        }

        Password.Focus();
        return false;
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e) => Problem.Text = "";
}
