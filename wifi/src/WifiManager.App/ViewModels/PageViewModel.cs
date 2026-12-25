using CommunityToolkit.Mvvm.ComponentModel;

namespace WifiManager.App.ViewModels;

public abstract partial class PageViewModel(string title, string icon) : ObservableObject
{
    /// <summary>Thông tin ngắn cạnh tên trang trong menu; rỗng là không hiện.</summary>
    [ObservableProperty]
    private string _badge = "";

    /// <summary>Badge là lời nhắc cần để ý, không chỉ là con số.</summary>
    [ObservableProperty]
    private bool _isHint;

    public string Title { get; } = title;

    /// <summary>Tên biểu tượng Fluent trong WPF-UI.</summary>
    public string Icon { get; } = icon;

    /// <summary>Phím tắt, hiện trong chú thích của menu.</summary>
    public string Shortcut { get; init; } = "";

    /// <summary>Ghim ở đáy menu, tách khỏi các trang chính.</summary>
    public bool IsFooter { get; init; }

    /// <summary>Gọi mỗi khi người dùng mở trang.</summary>
    public virtual Task ActivateAsync() => Task.CompletedTask;
}
