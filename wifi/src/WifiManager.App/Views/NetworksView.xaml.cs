using System.Windows.Controls;
using System.Windows.Input;
using WifiManager.App.ViewModels;

namespace WifiManager.App.Views;

public partial class NetworksView : UserControl
{
    public NetworksView()
    {
        InitializeComponent();

        // DataGrid xóa thứ tự sắp xếp của danh sách mỗi khi trang được dựng lại.
        Loaded += (_, _) => (DataContext as NetworksViewModel)?.SortByDefault();
    }

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e) => ConnectSelected();

    private void OnTableKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ConnectSelected();
        }
    }

    private void ConnectSelected()
    {
        if (DataContext is NetworksViewModel vm && vm.ConnectCommand.CanExecute(null))
        {
            vm.ConnectCommand.Execute(null);
        }
    }
}
