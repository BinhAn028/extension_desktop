using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using DeviceRecovery.App.ViewModels;

namespace DeviceRecovery.App;

public partial class MainWindow : Window
{
    private INotifyPropertyChanged? _watched;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_watched is not null) _watched.PropertyChanged -= OnViewModelChanged;
            _watched = DataContext as INotifyPropertyChanged;
            if (_watched is not null) _watched.PropertyChanged += OnViewModelChanged;
        };
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        var viewModel = (MainViewModel)sender!;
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
            target.Focus();
        }, DispatcherPriority.Loaded);
    }
}
