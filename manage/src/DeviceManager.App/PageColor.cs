using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Page = DeviceManager.App.ViewModels.Page;

namespace DeviceManager.App;

/// <summary>Đặt Of lên một phần tử thì mọi thứ bên trong dùng được màu của trang đó, đổi theo nền sáng hoặc tối.</summary>
public sealed class PageColor
{
    public static readonly AttachedProperty<Page?> OfProperty = AvaloniaProperty.RegisterAttached<PageColor, Control, Page?>("Of");
    public static readonly AttachedProperty<IBrush?> SolidProperty = AvaloniaProperty.RegisterAttached<PageColor, Control, IBrush?>("Solid", inherits: true);
    public static readonly AttachedProperty<IBrush?> TintProperty = AvaloniaProperty.RegisterAttached<PageColor, Control, IBrush?>("Tint", inherits: true);

    static PageColor() => OfProperty.Changed.AddClassHandler<Control>((control, change) =>
    {
        if (change.NewValue is not Page page) return;
        control.Bind(SolidProperty, control.GetResourceObservable($"P.{page}"));
        control.Bind(TintProperty, control.GetResourceObservable($"P.{page}.Tint"));
    });

    public static Page? GetOf(Control control) => control.GetValue(OfProperty);
    public static void SetOf(Control control, Page? value) => control.SetValue(OfProperty, value);
    public static IBrush? GetSolid(Control control) => control.GetValue(SolidProperty);
    public static void SetSolid(Control control, IBrush? value) => control.SetValue(SolidProperty, value);
    public static IBrush? GetTint(Control control) => control.GetValue(TintProperty);
    public static void SetTint(Control control, IBrush? value) => control.SetValue(TintProperty, value);
}
