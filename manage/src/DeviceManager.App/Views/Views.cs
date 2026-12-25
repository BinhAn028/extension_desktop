using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DeviceManager.App.ViewModels;

namespace DeviceManager.App.Views;

public partial class OverviewView : UserControl { public OverviewView() => InitializeComponent(); }
public partial class UnavailableView : UserControl { public UnavailableView() => InitializeComponent(); }
public partial class HardwareView : UserControl { public HardwareView() => InitializeComponent(); }
public partial class NetworkView : UserControl { public NetworkView() => InitializeComponent(); }
public partial class PerformanceView : UserControl { public PerformanceView() => InitializeComponent(); }
public partial class AppsView : UserControl { public AppsView() => InitializeComponent(); }
public partial class ControlView : UserControl { public ControlView() => InitializeComponent(); }
public partial class SuggestionsView : UserControl { public SuggestionsView() => InitializeComponent(); }

public partial class StorageView : UserControl
{
    public StorageView() => InitializeComponent();

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (DataContext is StoragePage page && page.OpenRowCommand.CanExecute(null)) page.OpenRowCommand.Execute(null);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not StoragePage page) return;
        if (e.Key == Key.Enter) OnOpen(sender, e);
        else if (e.Key == Key.Back && page.CanGoUp) page.GoUpCommand.Execute(null);
        else return;
        e.Handled = true;
    }
}
