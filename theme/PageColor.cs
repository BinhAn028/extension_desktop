using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DeviceTools.Theme;

/// <summary>
/// Đặt Of lên một phần tử thì mọi thứ bên trong dùng được màu của trang đó, đổi theo nền sáng hoặc tối.
/// Giá trị là enum Page của từng app; màu lấy từ khóa P.{Page} trong Colors.axaml của app đó.
/// </summary>
public sealed class PageColor
{
    public static readonly AttachedProperty<Enum?> OfProperty = AvaloniaProperty.RegisterAttached<PageColor, Control, Enum?>("Of");
    public static readonly AttachedProperty<IBrush?> SolidProperty = AvaloniaProperty.RegisterAttached<PageColor, Control, IBrush?>("Solid", inherits: true);
    public static readonly AttachedProperty<IBrush?> TintProperty = AvaloniaProperty.RegisterAttached<PageColor, Control, IBrush?>("Tint", inherits: true);

    static PageColor() => OfProperty.Changed.AddClassHandler<Control>((control, change) =>
    {
        if (change.NewValue is not { } page) return;
        control.Bind(SolidProperty, control.GetResourceObservable($"P.{page}"));
        control.Bind(TintProperty, control.GetResourceObservable($"P.{page}.Tint"));
    });

    public static Enum? GetOf(Control control) => control.GetValue(OfProperty);
    public static void SetOf(Control control, Enum? value) => control.SetValue(OfProperty, value);
    public static IBrush? GetSolid(Control control) => control.GetValue(SolidProperty);
    public static void SetSolid(Control control, IBrush? value) => control.SetValue(SolidProperty, value);
    public static IBrush? GetTint(Control control) => control.GetValue(TintProperty);
    public static void SetTint(Control control, IBrush? value) => control.SetValue(TintProperty, value);
}
