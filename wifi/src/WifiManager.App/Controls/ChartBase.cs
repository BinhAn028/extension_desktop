using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using WifiManager.Core;

namespace WifiManager.App.Controls;

/// <summary>Phần chung của các hình tự vẽ: màu theo giao diện sáng/tối, chữ, vị trí chuột và tên cho trình đọc màn hình.</summary>
public abstract class ChartBase : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = Brush(nameof(Ink));
    public static readonly DependencyProperty MutedInkProperty = Brush(nameof(MutedInk));
    public static readonly DependencyProperty GridLineProperty = Brush(nameof(GridLine));
    public static readonly DependencyProperty GridLineStrongProperty = Brush(nameof(GridLineStrong));
    public static readonly DependencyProperty SurfaceProperty = Brush(nameof(Surface));

    private static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");

    protected ChartBase()
    {
        SetResourceReference(InkProperty, "W.Ink");
        SetResourceReference(MutedInkProperty, "W.Ink2");
        SetResourceReference(GridLineProperty, "W.Line");
        SetResourceReference(GridLineStrongProperty, "W.LineStrong");
        SetResourceReference(SurfaceProperty, "W.Surface");
    }

    public Brush Ink => (Brush)GetValue(InkProperty);

    public Brush MutedInk => (Brush)GetValue(MutedInkProperty);

    public Brush GridLine => (Brush)GetValue(GridLineProperty);

    public Brush GridLineStrong => (Brush)GetValue(GridLineStrongProperty);

    public Brush Surface => (Brush)GetValue(SurfaceProperty);

    protected Point? Pointer { get; private set; }

    // FrameworkElement mặc định vô hình với trình đọc màn hình, kể cả khi đã đặt AutomationProperties.Name.
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Pointer = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        Pointer = null;
        InvalidateVisual();
    }

    protected static Brush Fade(Brush brush, double opacity)
    {
        var copy = brush.Clone();
        copy.Opacity *= opacity;
        copy.Freeze();
        return copy;
    }

    /// <summary>Nền đậm ở trên, tan dần xuống chân.</summary>
    protected static Brush FadeDown(Brush brush, double top, double bottom)
    {
        var color = (brush as SolidColorBrush)?.Color ?? Colors.Gray;
        var gradient = new LinearGradientBrush(
            Color.FromArgb((byte)(255 * top), color.R, color.G, color.B), Color.FromArgb((byte)(255 * bottom), color.R, color.G, color.B), 90);
        gradient.Freeze();
        return gradient;
    }

    protected Brush BandBrush(WifiBand band) => (Brush)FindResource(band switch
    {
        WifiBand.Band24 => "W.Band24",
        WifiBand.Band5 => "W.Band5",
        _ => "W.Band6",
    });

    protected FormattedText Text(string text, Brush brush, double size = 12, bool strong = false) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(Font, FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
        size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>Ô chú thích cạnh con trỏ, luôn nằm trọn trong biểu đồ. Dòng đầu là tiêu đề.</summary>
    protected void DrawTooltip(DrawingContext context, Point at, string title, string detail)
    {
        var heading = Text(title, Ink, 12.5, strong: true);
        heading.MaxTextWidth = 260;
        var body = Text(detail, MutedInk);
        body.LineHeight = 17;
        var (width, height) = (Math.Max(heading.Width, body.Width) + 24, heading.Height + body.Height + 20);
        var x = at.X + 16 + width > ActualWidth ? at.X - 16 - width : at.X + 16;
        var box = new Rect(Math.Max(0, x), Math.Clamp(at.Y - (height / 2), 0, Math.Max(0, ActualHeight - height)), width, height);
        for (var i = 3; i >= 1; i--)
        {
            context.DrawRoundedRectangle(Fade(Brushes.Black, 0.05), null, Rect.Offset(Rect.Inflate(box, i, i), 0, 2), 6 + i, 6 + i);
        }

        context.DrawRoundedRectangle(Surface, new Pen(GridLineStrong, 1), box, 6, 6);
        context.DrawText(heading, new Point(box.X + 12, box.Y + 8));
        context.DrawText(body, new Point(box.X + 12, box.Y + 11 + heading.Height));
    }

    private static DependencyProperty Brush(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(ChartBase), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
}
