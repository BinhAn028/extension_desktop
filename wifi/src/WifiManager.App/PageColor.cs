using System.Windows;
using System.Windows.Media;

namespace WifiManager.App;

/// <summary>
/// Đặt Of lên một phần tử thì mọi thứ bên trong dùng được màu của trang đó, đổi theo giao diện sáng, tối hoặc tương phản cao.
/// Giá trị là PageViewModel.ColorKey; màu lấy từ khóa P.{ColorKey} trong Themes. Cùng cách làm với theme/PageColor.cs của các app Avalonia.
/// </summary>
public static class PageColor
{
    public static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached(
        "Of", typeof(string), typeof(PageColor), new PropertyMetadata(null, OnOfChanged));

    public static readonly DependencyProperty SolidProperty = DependencyProperty.RegisterAttached(
        "Solid", typeof(Brush), typeof(PageColor), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty TintProperty = DependencyProperty.RegisterAttached(
        "Tint", typeof(Brush), typeof(PageColor), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static string? GetOf(DependencyObject element) => (string?)element.GetValue(OfProperty);

    public static void SetOf(DependencyObject element, string? value) => element.SetValue(OfProperty, value);

    public static Brush? GetSolid(DependencyObject element) => (Brush?)element.GetValue(SolidProperty);

    public static void SetSolid(DependencyObject element, Brush? value) => element.SetValue(SolidProperty, value);

    public static Brush? GetTint(DependencyObject element) => (Brush?)element.GetValue(TintProperty);

    public static void SetTint(DependencyObject element, Brush? value) => element.SetValue(TintProperty, value);

    private static void OnOfChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is FrameworkElement target && e.NewValue is string page)
        {
            target.SetResourceReference(SolidProperty, $"P.{page}");
            target.SetResourceReference(TintProperty, $"P.{page}.Tint");
        }
    }
}
