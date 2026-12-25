using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WifiManager.Core;

namespace WifiManager.App.Controls;

/// <summary>
/// Phổ sóng: mỗi điểm phát là một khối, bề ngang là dải tần nó chiếm, chiều cao là độ mạnh, màu là băng tần.
/// Bấm vào một khối để chọn. Danh sách mạng là bản tương đương cho bàn phím và trình đọc màn hình.
/// </summary>
public sealed class SpectrumChart : ChartBase
{
    public static readonly DependencyProperty AccessPointsProperty = DependencyProperty.Register(
        nameof(AccessPoints), typeof(IReadOnlyList<AccessPoint>), typeof(SpectrumChart),
        new FrameworkPropertyMetadata(Array.Empty<AccessPoint>(), FrameworkPropertyMetadataOptions.AffectsRender, OnAccessPointsChanged));

    public static readonly DependencyProperty BandProperty = DependencyProperty.Register(
        nameof(Band), typeof(WifiBand?), typeof(SpectrumChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ConnectedBssidProperty = DependencyProperty.Register(
        nameof(ConnectedBssid), typeof(string), typeof(SpectrumChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(
        nameof(Selected), typeof(AccessPoint), typeof(SpectrumChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty SuggestedProperty = DependencyProperty.Register(
        nameof(Suggested), typeof(ChannelCandidate), typeof(SpectrumChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(SpectrumChart), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double MinDbm = -95;
    private const double MaxDbm = -25;

    /// <summary>Phần bề ngang dành cho mỗi sườn dốc của khối.</summary>
    private const double Shoulder = 0.24;

    /// <summary>Độ cao đang vẽ trước lần cập nhật gần nhất, để khối trượt tới giá trị mới thay vì nhảy.</summary>
    private Dictionary<(string, int), double> _previous = [];

    /// <summary>Băng tần cần vẽ; null là cả ba cạnh nhau.</summary>
    public WifiBand? Band
    {
        get => (WifiBand?)GetValue(BandProperty);
        set => SetValue(BandProperty, value);
    }

    public IReadOnlyList<AccessPoint> AccessPoints
    {
        get => (IReadOnlyList<AccessPoint>)GetValue(AccessPointsProperty);
        set => SetValue(AccessPointsProperty, value);
    }

    public string? ConnectedBssid
    {
        get => (string?)GetValue(ConnectedBssidProperty);
        set => SetValue(ConnectedBssidProperty, value);
    }

    public AccessPoint? Selected
    {
        get => (AccessPoint?)GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Kênh được đề xuất, tô nền trên phổ.</summary>
    public ChannelCandidate? Suggested
    {
        get => (ChannelCandidate?)GetValue(SuggestedProperty);
        set => SetValue(SuggestedProperty, value);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = HitTest(e.GetPosition(this)) is null ? null : Cursors.Hand;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (HitTest(e.GetPosition(this)) is { } hit)
        {
            SetCurrentValue(SelectedProperty, hit);
        }
    }

    protected override void OnRender(DrawingContext context)
    {
        context.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // Để nhận chuột ở cả vùng trống.
        var hovered = Pointer is { } p ? HitTest(p) : null;
        var used = new List<Rect>();
        foreach (var panel in Panels())
        {
            DrawFrame(context, panel);
            DrawSuggestion(context, panel, used);

            var focus = hovered ?? Selected;
            var ordered = AccessPoints.Where(ap => ap.Band == panel.Band)
                .OrderBy(ap => Same(ap, focus)).ThenBy(ap => ap.Bssid == ConnectedBssid).ThenBy(ap => ap.RssiDbm).ToList();
            foreach (var ap in ordered)
            {
                DrawBlock(context, panel, ap, Same(ap, focus), focus is not null);
            }

            ordered.Reverse();
            foreach (var ap in ordered)
            {
                DrawName(context, panel, ap, Same(ap, focus), used);
            }
        }

        if (hovered is not null)
        {
            DrawTooltip(context, Pointer!.Value, hovered.Ssid.ToString(),
                $"{hovered.Bssid}\n{hovered.RssiDbm} dBm\nKênh {hovered.Channel}, rộng {hovered.Beacon.WidthMhz} MHz\n{hovered.Standard}");
        }
    }

    private static void OnAccessPointsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var chart = (SpectrumChart)d;
        var progress = (double)chart.GetValue(ProgressProperty);
        chart._previous = ((IReadOnlyList<AccessPoint>)e.OldValue)
            .GroupBy(Key).ToDictionary(g => g.Key, g => chart.LevelOf(g.First(), progress));
        chart.BeginAnimation(ProgressProperty, SystemParameters.ClientAreaAnimation
            ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }
            : null);
    }

    private static (string Bssid, int FrequencyMhz) Key(AccessPoint ap) => (ap.Bssid, ap.FrequencyMhz);

    private static bool Same(AccessPoint ap, AccessPoint? other) => other is not null && Key(ap) == Key(other);

    /// <returns>Độ mạnh đang hiển thị, tính cả phần chuyển động chưa xong.</returns>
    private double LevelOf(AccessPoint ap, double progress)
    {
        var target = Math.Clamp(ap.RssiDbm, MinDbm + 3, MaxDbm);
        return _previous.TryGetValue(Key(ap), out var from) ? from + ((target - from) * progress) : MinDbm + ((target - MinDbm) * progress);
    }

    private double Top(Panel panel, AccessPoint ap) => panel.Y(LevelOf(ap, (double)GetValue(ProgressProperty)));

    private List<Panel> Panels()
    {
        const double left = 34, right = 4, top = 26, bottom = 24, gap = 28;
        WifiBand[] bands = Band is { } only ? [only] : [WifiBand.Band24, WifiBand.Band5, WifiBand.Band6];

        // Băng tần trống thu lại một nửa để nhường chỗ cho băng tần có mạng.
        double Weight(WifiBand band) => (band == WifiBand.Band5 ? 0.42 : 0.29) * (AccessPoints.Any(ap => ap.Band == band) ? 1 : 0.5);
        var total = bands.Sum(Weight);
        var available = Math.Max(bands.Length, ActualWidth - left - right - (gap * (bands.Length - 1)));
        var x = left;
        var panels = new List<Panel>();
        foreach (var band in bands)
        {
            var width = available * Weight(band) / total;
            var (low, high) = band switch
            {
                WifiBand.Band24 => (2397.0, 2487.0),
                WifiBand.Band5 => (5160.0, 5905.0),
                _ => (5935.0, Math.Max(6435.0, AccessPoints.Where(ap => ap.Band == band).Select(ap => ap.Beacon.CenterMhz + 100.0).DefaultIfEmpty().Max())),
            };
            panels.Add(new Panel(band, new Rect(x, top, width, Math.Max(1, ActualHeight - top - bottom)), low, high));
            x += width + gap;
        }

        return panels;
    }

    private AccessPoint? HitTest(Point point)
    {
        var panel = Panels().Find(p => p.Plot.Contains(point));
        return panel is null ? null : AccessPoints
            .Where(ap => ap.Band == panel.Band)
            .Select(ap => (Ap: ap, Distance: point.Y - Edge(panel, ap, point.X)))
            .Where(hit => hit.Distance >= -4)
            .OrderBy(hit => hit.Distance)
            .FirstOrDefault().Ap;
    }

    /// <summary>Đường viền trên của khối tại hoành độ x; ngoài khối thì là vô cực để không bao giờ trúng.</summary>
    private double Edge(Panel panel, AccessPoint ap, double x)
    {
        var (left, right) = panel.Span(ap);
        var fromSide = Math.Min(x - left, right - x) / (right - left);
        if (fromSide < 0)
        {
            return double.PositiveInfinity;
        }

        var t = Math.Min(1, fromSide / Shoulder);
        return panel.Plot.Bottom - ((panel.Plot.Bottom - Top(panel, ap)) * t * t * (3 - (2 * t)));
    }

    private void DrawFrame(DrawingContext context, Panel panel)
    {
        var plot = panel.Plot;
        for (var dbm = -80; dbm <= -40; dbm += 20)
        {
            var y = Math.Round(panel.Y(dbm)) + 0.5;
            context.DrawLine(new Pen(GridLine, 1), new Point(plot.Left, y), new Point(plot.Right, y));
            if (plot.Left < 40)
            {
                var label = Text(dbm.ToString(), MutedInk, 11.5);
                context.DrawText(label, new Point(plot.Left - label.Width - 8, y - (label.Height / 2)));
            }
        }

        context.DrawLine(new Pen(GridLineStrong, 1), new Point(plot.Left, Math.Round(plot.Bottom) + 0.5), new Point(plot.Right, Math.Round(plot.Bottom) + 0.5));

        IEnumerable<int> channels = panel.Band switch
        {
            WifiBand.Band24 => plot.Width < 400 ? [1, 6, 11] : Enumerable.Range(1, 13),
            WifiBand.Band5 => [36, 44, 52, 60, 100, 108, 116, 124, 132, 140, 149, 157, 165],
            _ => Enumerable.Range(0, 15).Select(i => 5 + (16 * i)),
        };
        var free = double.NegativeInfinity;
        foreach (var channel in channels.Where(c => WifiChannel.ToMhz(panel.Band, c) < panel.High))
        {
            var label = Text(channel.ToString(), MutedInk, 11.5);
            var x = panel.X(WifiChannel.ToMhz(panel.Band, channel)) - (label.Width / 2);
            if (x > free)
            {
                context.DrawText(label, new Point(x, plot.Bottom + 6));
                free = x + label.Width + 8;
            }
        }

        var count = AccessPoints.Count(ap => ap.Band == panel.Band);
        var title = Text(panel.Band.ToLabel(), Ink, 12.5, strong: true);
        context.DrawEllipse(BandBrush(panel.Band), null, new Point(plot.Left + 4, 9), 4, 4);
        context.DrawText(title, new Point(plot.Left + 14, 9 - (title.Height / 2)));
        var note = Text(count == 0 ? "trống" : $"{count} điểm phát", MutedInk);
        if (title.Width + note.Width + 24 < plot.Width)
        {
            context.DrawText(note, new Point(plot.Left + 22 + title.Width, 9 - (note.Height / 2)));
        }
    }

    private void DrawSuggestion(DrawingContext context, Panel panel, List<Rect> used)
    {
        if (Suggested is not { } channel || WifiChannel.BandOf(channel.CenterMhz) != panel.Band)
        {
            return;
        }

        var (left, right) = (panel.X(channel.CenterMhz - (channel.WidthMhz / 2.0)), panel.X(channel.CenterMhz + (channel.WidthMhz / 2.0)));
        var good = (Brush)FindResource("W.Good");
        context.DrawRoundedRectangle(
            (Brush)FindResource("W.GoodTint"), new Pen(good, 1) { DashStyle = new DashStyle([4, 3], 0) }, new Rect(left, panel.Plot.Top, right - left, panel.Plot.Height), 4, 4);
        var label = Text($"Nên dùng kênh {channel.Channel}", good, 12, strong: true);
        var at = new Point(Math.Clamp(((left + right) / 2) - (label.Width / 2), panel.Plot.Left, Math.Max(panel.Plot.Left, panel.Plot.Right - label.Width)), panel.Plot.Top + 8);
        context.DrawText(label, at);
        used.Add(new Rect(at, new Size(label.Width, label.Height)));
    }

    private void DrawBlock(DrawingContext context, Panel panel, AccessPoint ap, bool focused, bool anyFocus)
    {
        var brush = BandBrush(ap.Band);
        var strong = focused || ap.Bssid == ConnectedBssid;
        var (left, right) = panel.Span(ap);
        var (top, bottom, slope) = (Top(panel, ap), panel.Plot.Bottom, (right - left) * Shoulder);
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(left, bottom), isFilled: true, isClosed: false);
            g.BezierTo(new Point(left + (slope / 2), bottom), new Point(left + (slope / 2), top), new Point(left + slope, top), true, true);
            g.LineTo(new Point(right - slope, top), true, true);
            g.BezierTo(new Point(right - (slope / 2), top), new Point(right - (slope / 2), bottom), new Point(right, bottom), true, true);
        }

        shape.Freeze();
        var line = strong ? 1 : anyFocus ? 0.45 : 0.75;
        context.DrawGeometry(
            FadeDown(brush, focused ? 0.45 : strong ? 0.28 : 0.12, 0.02), new Pen(Fade(brush, line), strong ? 2 : 1.25) { LineJoin = PenLineJoin.Round }, shape);
    }

    /// <summary>Ghi tên từ khối quan trọng nhất, bỏ qua tên nào đè lên tên đã ghi.</summary>
    private void DrawName(DrawingContext context, Panel panel, AccessPoint ap, bool focused, List<Rect> used)
    {
        var strong = focused || ap.Bssid == ConnectedBssid;
        var label = Text(ap.Ssid.ToString(), strong ? Ink : MutedInk, 12, strong);
        label.MaxTextWidth = 130;
        label.MaxLineCount = 1;
        label.Trimming = TextTrimming.CharacterEllipsis;
        var x = Math.Clamp(panel.X(ap.Beacon.CenterMhz) - (label.Width / 2), panel.Plot.Left, Math.Max(panel.Plot.Left, panel.Plot.Right - label.Width));
        var box = new Rect(x, Math.Max(panel.Plot.Top - 6, Top(panel, ap) - label.Height - 4), label.Width, label.Height);
        if (used.TrueForAll(r => !r.IntersectsWith(box)))
        {
            used.Add(box);
            context.DrawRoundedRectangle(Fade((Brush)FindResource("W.Panel"), 0.8), null, Rect.Inflate(box, 3, 0), 3, 3);
            context.DrawText(label, box.TopLeft);
        }
    }

    private sealed record Panel(WifiBand Band, Rect Plot, double Low, double High)
    {
        public double X(double mhz) => Plot.Left + ((mhz - Low) / (High - Low) * Plot.Width);

        public double Y(double dbm) => Plot.Bottom - ((dbm - MinDbm) / (MaxDbm - MinDbm) * Plot.Height);

        public (double Left, double Right) Span(AccessPoint ap) =>
            (X(ap.Beacon.CenterMhz - (ap.Beacon.WidthMhz / 2.0)), X(ap.Beacon.CenterMhz + (ap.Beacon.WidthMhz / 2.0)));
    }
}
