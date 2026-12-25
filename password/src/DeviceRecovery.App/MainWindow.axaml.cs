using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DeviceRecovery.App.ViewModels;

namespace DeviceRecovery.App;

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
        var width = ClientSize.Width / (main?.Zoom ?? 1);
        var narrow = width < 900;
        foreach (var control in new Control[] { Navigation, DisplayButton, CollapseButton }) control.Classes.Set("compact", narrow || main?.IsMenuCollapsed == true);
        CollapseButton.IsVisible = !narrow;
        TopBar.Classes.Set("tight", width < 760);
        Sheet.Classes.Set("tight", width < 480);
        // Ô ngày giờ của Avalonia có bề ngang tối thiểu gần 300px, rộng hơn chỗ còn lại khi phóng chữ.
        foreach (var key in new[] { "DatePickerThemeMinWidth", "TimePickerThemeMinWidth" })
            if (width < 480) Sheet.Resources[key] = 0.0;
            else Sheet.Resources.Remove(key);
    }

    /// <summary>Tên nhóm nằm trong mục đầu nhóm; bấm vào tên nhóm không được mở trang của mục đó.</summary>
    private void OnGroupPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;

    /// <summary>Hướng dẫn từng bước và nhánh xóa máy nằm trong một mục đang chọn sẵn, nên bấm lại mục đó phải đưa về trang của mục.</summary>
    private void OnNavigationTapped(object? sender, TappedEventArgs e)
    {
        // Tapped vẫn đến cả khi PointerPressed đã được xử lý, nên phải tự loại phần tên nhóm.
        var row = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("item"));
        if (DataContext is MainViewModel { Current: GuidePage or ErasePage } main && row?.DataContext == main.Navigation) main.Go(main.Navigation.Page);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        var viewModel = (MainViewModel)sender!;
        if (e.PropertyName is nameof(MainViewModel.Zoom) or nameof(MainViewModel.IsMenuCollapsed)) UpdateMenu();
        // Trang mới, thông báo và cảnh báo đều nằm ở đầu trang. Đưa con trỏ tới đó để người đang cuộn bên dưới,
        // người dùng bàn phím và trình đọc màn hình đều nhận ra. Với cảnh báo, con trỏ vào nút không mở trang.
        Control? target = e.PropertyName switch
        {
            nameof(MainViewModel.Current) => PageTitle,
            nameof(MainViewModel.Notice) when viewModel.HasNotice => PageTitle,
            nameof(MainViewModel.PendingLink) => viewModel.HasPendingLink ? CancelLinkButton : PageTitle,
            _ => null,
        };
        if (target is null) return;
        Dispatcher.UIThread.Post(() =>
        {
            Scroller.ScrollToHome();
            // Đang đi trong menu bằng phím mũi tên thì giữ con trỏ ở menu.
            if (target != PageTitle || !Navigation.IsKeyboardFocusWithin) target.Focus();
        }, DispatcherPriority.Loaded);
    }
}
