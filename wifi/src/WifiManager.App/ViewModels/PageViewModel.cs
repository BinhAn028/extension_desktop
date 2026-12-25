using CommunityToolkit.Mvvm.ComponentModel;

namespace WifiManager.App.ViewModels;

public abstract partial class PageViewModel(string title, string icon, string colorKey, string about) : ObservableObject
{
    /// <summary>Dòng dưới tên trang trong menu: điều đã đọc được, nếu chưa có thì nói trang này để làm gì.</summary>
    [ObservableProperty]
    private string _info = about;

    /// <summary>Info là lời nhắc cần để ý, không chỉ là con số.</summary>
    [ObservableProperty]
    private bool _isHint;

    public string Title { get; } = title;

    /// <summary>Tên biểu tượng Fluent trong WPF-UI.</summary>
    public string Icon { get; } = icon;

    /// <summary>Màu của trang: khóa P.{ColorKey} trong Themes.</summary>
    public string ColorKey { get; } = colorKey;

    /// <summary>Lời giới thiệu trang, dùng cho <see cref="Info"/> khi chưa có số liệu.</summary>
    protected string About { get; } = about;

    /// <summary>Tên nhóm trong menu, chỉ có ở mục đầu nhóm.</summary>
    public string? Group { get; init; }

    /// <summary>Mục đầu và mục cuối của một khối trong menu.</summary>
    public bool IsFirst { get; init; }

    public bool IsLast { get; init; }

    /// <summary>Phím tắt, hiện trong chú thích của menu.</summary>
    public string Shortcut { get; init; } = "";

    /// <summary>Ghim ở đáy menu, tách khỏi các trang chính.</summary>
    public bool IsFooter { get; init; }

    /// <summary>Gọi mỗi khi người dùng mở trang.</summary>
    public virtual Task ActivateAsync() => Task.CompletedTask;
}
