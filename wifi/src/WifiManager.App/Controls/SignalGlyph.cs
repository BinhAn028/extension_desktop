using System.Windows;
using System.Windows.Media;

namespace WifiManager.App.Controls;

/// <summary>Biểu tượng Wi-Fi bốn nấc: chấm và ba cung, nấc chưa đạt được vẽ mờ.</summary>
public sealed class SignalGlyph : ChartBase
{
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(int), typeof(SignalGlyph), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Percent
    {
        get => (int)GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    protected override void OnRender(DrawingContext context)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        var center = new Point(ActualWidth / 2, (ActualHeight / 2) + (size * 0.34));
        var level = Percent <= 0 ? 0 : Math.Min(4, 1 + (Percent / 25));

        context.DrawEllipse(level >= 1 ? Ink : GridLineStrong, null, center, size * 0.085, size * 0.085);
        for (var ring = 1; ring <= 3; ring++)
        {
            var radius = size * (0.05 + (0.215 * ring));
            var (dx, dy) = (radius * Math.Sin(Math.PI / 4), radius * Math.Cos(Math.PI / 4));
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(new Point(center.X - dx, center.Y - dy), false, false);
                g.ArcTo(new Point(center.X + dx, center.Y - dy), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            }

            arc.Freeze();
            var pen = new Pen(level > ring ? Ink : GridLineStrong, size * 0.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            context.DrawGeometry(null, pen, arc);
        }
    }
}
