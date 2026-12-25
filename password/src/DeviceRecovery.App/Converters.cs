using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Page = DeviceRecovery.App.ViewModels.Page;

namespace DeviceRecovery.App;

public static class Converters
{
    /// <summary>Biểu tượng của trang trong menu; tham số là regular hoặc filled.</summary>
    public static FuncValueConverter<Page, string, Geometry?> Icon { get; } = new((page, weight) => Application.Current!.FindResource($"Icon.{page}.{weight}") as Geometry);
}
