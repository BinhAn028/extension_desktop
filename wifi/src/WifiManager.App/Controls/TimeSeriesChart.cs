using System.Windows;
using System.Windows.Media;

namespace WifiManager.App.Controls;

/// <summary>Một chuỗi số đo đều nhịp, mới nhất ở bên phải. Giá trị null (mất gói) tạo khoảng trống trên đường.</summary>
public sealed class TimeSeriesChart : ChartBase
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double?>), typeof(TimeSeriesChart),
        new FrameworkPropertyMetadata(Array.Empty<double?>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double?> Values
    {
        get => (IReadOnlyList<double?>)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(TimeSeriesChart), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public string Unit { get; set; } = "";

    /// <summary>Số điểm vừa hết bề ngang.</summary>
    public int Capacity { get; set; } = 120;

    /// <summary>Khoảng cách giữa hai điểm, ví dụ "giây".</summary>
    public string Step { get; set; } = "giây";

    public double Minimum { get; set; }

    /// <summary>Trục dọc tự nới lên nếu có giá trị cao hơn.</summary>
    public double Maximum { get; set; } = 100;

    protected override void OnRender(DrawingContext context)
    {
        var plot = new Rect(34, 8, Math.Max(1, ActualWidth - 42), Math.Max(1, ActualHeight - 32));
        context.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        var maximum = Math.Max(Maximum, Math.Ceiling((Values.Max() ?? Maximum) / 20) * 20);
        double X(int index) => plot.Right - ((Values.Count - 1 - index) * plot.Width / (Capacity - 1));
        double Y(double value) => plot.Bottom - ((Math.Clamp(value, Minimum, maximum) - Minimum) / (maximum - Minimum) * plot.Height);

        for (var i = 0; i <= 2; i++)
        {
            var value = Minimum + ((maximum - Minimum) * i / 2);
            context.DrawLine(new Pen(GridLine, 1), new Point(plot.Left, Y(value)), new Point(plot.Right, Y(value)));
            var label = Text(value.ToString("0"), MutedInk, 11.5);
            context.DrawText(label, new Point(plot.Left - label.Width - 8, Y(value) - (label.Height / 2)));
        }

        context.DrawText(Text($"{Capacity} {Step} trước", MutedInk, 11.5), new Point(plot.Left, plot.Bottom + 6));
        var now = Text("Bây giờ", MutedInk, 11.5);
        context.DrawText(now, new Point(plot.Right - now.Width, plot.Bottom + 6));

        var pen = new Pen(Stroke, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        for (var start = 0; start < Values.Count; start++)
        {
            if (Values[start] is null)
            {
                continue;
            }

            var end = start;
            while (end + 1 < Values.Count && Values[end + 1] is not null)
            {
                end++;
            }

            var points = Enumerable.Range(start, end - start + 1).Select(i => new Point(X(i), Y(Values[i]!.Value))).ToList();
            context.DrawGeometry(FadeDown(Stroke, 0.22, 0.02), null, Path([new(X(start), plot.Bottom), .. points, new(X(end), plot.Bottom)], filled: true));
            context.DrawGeometry(null, pen, Path(points, filled: false));
            start = end;
        }

        if (Values.Count == 0)
        {
            return;
        }

        var marked = Pointer is { } p && plot.Contains(p)
            ? (int)Math.Clamp(Math.Round(Values.Count - 1 - ((plot.Right - p.X) * (Capacity - 1) / plot.Width)), 0, Values.Count - 1)
            : Values.Count - 1;
        if (Values[marked] is { } current)
        {
            context.DrawEllipse(Stroke, new Pen(Surface, 2), new Point(X(marked), Y(current)), 5, 5);
        }

        if (Pointer is { } pointer && plot.Contains(pointer))
        {
            context.DrawLine(new Pen(MutedInk, 1), new Point(X(marked), plot.Top), new Point(X(marked), plot.Bottom));
            var value = Values[marked] is { } v ? $"{v:0.#} {Unit}" : "Không có phản hồi";
            DrawTooltip(context, new Point(X(marked), pointer.Y), value, marked == Values.Count - 1 ? "Bây giờ" : $"{Values.Count - 1 - marked} {Step} trước");
        }
    }

    private static StreamGeometry Path(IReadOnlyList<Point> points, bool filled)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], filled, filled);
            g.PolyLineTo([.. points.Skip(1)], isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        return geometry;
    }
}
