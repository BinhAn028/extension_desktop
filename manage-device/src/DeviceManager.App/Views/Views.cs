using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DeviceManager.App.ViewModels;

namespace DeviceManager.App.Views;

public partial class OverviewView : UserControl
{
    public OverviewView()
    {
        InitializeComponent();
        // Hẹp hoặc phóng to chữ thì xếp một cột, để số không bị cắt.
        Cards.SizeChanged += (_, e) => { if (Cards.ItemsPanelRoot is UniformGrid grid) grid.Columns = e.NewSize.Width < 560 ? 1 : 2; };
    }
}
public partial class UnavailableView : UserControl { public UnavailableView() => InitializeComponent(); }
public partial class HardwareView : UserControl { public HardwareView() => InitializeComponent(); }
public partial class NetworkView : UserControl { public NetworkView() => InitializeComponent(); }
public partial class PerformanceView : UserControl { public PerformanceView() => InitializeComponent(); }
public partial class ControlView : UserControl { public ControlView() => InitializeComponent(); }
public partial class SuggestionsView : UserControl { public SuggestionsView() => InitializeComponent(); }

/// <summary>Bảng cao vừa hết phần còn lại của cửa sổ, và thấp đi để nhường chỗ cho khung chi tiết bên dưới.</summary>
public partial class AppsView : UserControl
{
    private const double MinTableHeight = 220;
    private bool _reveal;

    public AppsView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Classes.Set("narrow", e.NewSize.Width < 760);
        Table.SelectionChanged += (_, _) => _reveal = true;
        LayoutUpdated += (_, _) => Fit();
    }

    private void Fit()
    {
        if (this.FindAncestorOfType<ScrollViewer>() is not { Content: Control page } scroller) return;
        foreach (var table in new[] { Table, InstalledTable, StartupTable })
        {
            if (!this.IsVisualAncestorOf(table)) continue; // Chỉ thẻ đang mở mới nằm trong cây hiển thị.
            var height = Math.Max(MinTableHeight, Math.Floor(scroller.Viewport.Height - (page.DesiredSize.Height - table.DesiredSize.Height)));
            if (Math.Abs(height - table.MaxHeight) >= 1) table.MaxHeight = height;
            else if (_reveal && table == Table)
            {
                // Bảng vừa thấp đi để nhường chỗ cho chi tiết, dòng vừa chọn có thể đã trôi khỏi tầm nhìn.
                _reveal = false;
                if (table.SelectedItem is not { } selected) continue;
                table.ScrollIntoView(selected);
                // Cửa sổ thấp mà có cảnh báo thì chi tiết vẫn nằm dưới đáy. Chỉ cuộn khi còn thấy cả bảng, để không mất dòng đang chọn.
                if (table.Bounds.Height + DetailPanel.Bounds.Height + 40 < scroller.Viewport.Height) DetailPanel.BringIntoView();
            }
        }
    }
}

public partial class StorageView : UserControl
{
    public StorageView() => InitializeComponent();

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (DataContext is StoragePage page && page.OpenRowCommand.CanExecute(null)) page.OpenRowCommand.Execute(null);
    }

    private void OnSelect(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is StoragePage page) page.Selection = [.. ((ListBox)sender!).SelectedItems!.OfType<StorageRowItem>()];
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
