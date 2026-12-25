using System.Windows;
using System.Windows.Media;
using WifiManager.Core;

namespace WifiManager.App.Controls;

/// <summary>Thang bốn nấc từ Kém đến Rất tốt. Luôn đặt cạnh chữ, nên màu không phải tín hiệu duy nhất.</summary>
public sealed class GradeScale : ChartBase
{
    public static readonly DependencyProperty GradeProperty = DependencyProperty.Register(
        nameof(Grade), typeof(Grade?), typeof(GradeScale), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Grade? Grade
    {
        get => (Grade?)GetValue(GradeProperty);
        set => SetValue(GradeProperty, value);
    }

    protected override void OnRender(DrawingContext context)
    {
        const double gap = 3;
        var brush = (Brush)FindResource(Grade switch { Core.Grade.Poor => "W.Bad", Core.Grade.Fair => "W.Warn", _ => "W.Good" });
        var width = Math.Max(1, (ActualWidth - (3 * gap)) / 4);
        for (var i = 0; i < 4; i++)
        {
            var filled = Grade is { } grade && i <= (int)grade;
            context.DrawRoundedRectangle(filled ? brush : GridLine, null, new Rect(i * (width + gap), 0, width, ActualHeight), 2, 2);
        }
    }
}
