using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using DeviceManager.Core;
using Page = DeviceManager.App.ViewModels.Page;

namespace DeviceManager.App;

public static class Converters
{
    public static FuncValueConverter<long, string> Bytes { get; } = new(b => Display.Bytes(b));

    /// <summary>Biểu tượng của trang trong menu; tham số là regular hoặc filled.</summary>
    public static FuncValueConverter<Page, string, Geometry?> Icon { get; } = new((page, weight) => Application.Current!.FindResource($"Icon.{page}.{weight}") as Geometry);
}
