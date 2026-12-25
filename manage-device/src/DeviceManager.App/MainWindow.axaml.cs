using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DeviceManager.App.ViewModels;

namespace DeviceManager.App;

public partial class MainWindow : Window
{
    private INotifyPropertyChanged? _watched;

    public MainWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateMenu();
        DataContextChanged += (_, _) =>
        {
            if (_watched is not null) _watched.PropertyChanged -= OnViewModelChanged;
            _watched = DataContext as INotifyPropertyChanged;
            if (_watched is not null) _watched.PropertyChanged += OnViewModelChanged;
            UpdateMenu();
        };
    }

    /// <summary>Khi hẹp hoặc phóng to chữ, menu chỉ còn biểu tượng để nhường chỗ cho nội dung. Khi đủ rộng thì theo ý người dùng.</summary>
    private void UpdateMenu()
    {
        var main = DataContext as MainViewModel;
        var narrow = ClientSize.Width / (main?.Zoom ?? 1) < 900;
        foreach (var control in new Control[] { Navigation, DisplayButton, CollapseButton }) control.Classes.Set("compact", narrow || main?.IsMenuCollapsed == true);
        CollapseButton.IsVisible = !narrow;
        TopBar.Classes.Set("tight", ClientSize.Width / (main?.Zoom ?? 1) < 760);
    }

    /// <summary>Tên nhóm nằm trong mục đầu nhóm; bấm vào tên nhóm không được mở trang của mục đó.</summary>
    private void OnGroupPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;

    private void OnDevicePicked(object? sender, SelectionChangedEventArgs e)
    {
        // Lần mở đầu tiên cũng báo đổi lựa chọn; chỉ đóng khi người dùng thật sự đổi thiết bị.
        if (e.RemovedItems.Count > 0 && e.AddedItems.Count > 0) DeviceButton.Flyout?.Hide();
    }

    private void OnEndSession(object? sender, RoutedEventArgs e) => DeviceButton.Flyout?.Hide();

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.Zoom) or nameof(MainViewModel.IsMenuCollapsed)) UpdateMenu();
        // Trang mới và thông báo nằm ở đầu trang, đưa vùng nhìn về đó. Không cướp con trỏ khỏi danh mục hoặc ô đang nhập.
        if (e.PropertyName is nameof(MainViewModel.Current) || (e.PropertyName is nameof(MainViewModel.Notice) && ((MainViewModel)sender!).HasNotice))
            Dispatcher.UIThread.Post(Scroller.ScrollToHome, DispatcherPriority.Loaded);
    }
}
