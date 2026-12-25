using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace WifiManager.App;

/// <summary>Hiện khi giá trị "có gì đó": true, chuỗi khác rỗng, danh sách khác rỗng, khác null. Tham số "Not" đảo lại.</summary>
public sealed class VisibleConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = value switch
        {
            null => false,
            bool b => b,
            string s => s.Length > 0,
            ICollection c => c.Count > 0,
            _ => true,
        };
        return visible != (parameter as string == "Not") ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Nối một RadioButton với một giá trị của thuộc tính enum.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Equals(value, parameter);

    public object? ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) => value is true ? parameter : Binding.DoNothing;
}
