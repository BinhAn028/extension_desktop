using CommunityToolkit.Mvvm.ComponentModel;
using WifiManager.App.Services;
using WifiManager.Core;

namespace WifiManager.App.ViewModels;

/// <param name="Percent">Độ dài thanh so với kênh đông nhất.</param>
public sealed record ChannelRow(string Name, string Detail, double Percent, string LoadText, string Tag, bool IsBest);

public sealed partial class ChannelsViewModel : PageViewModel
{
    private readonly WifiMonitor _monitor;

    [ObservableProperty]
    private WifiBand _band = WifiBand.Band24;

    [ObservableProperty]
    private string _headline = "";

    [ObservableProperty]
    private string _explanation = "";

    [ObservableProperty]
    private bool _shouldChange;

    /// <summary>Kênh nên dùng, để tô vùng đề xuất trên phổ; null khi không có gì để đề xuất.</summary>
    [ObservableProperty]
    private ChannelCandidate? _suggested;

    [ObservableProperty]
    private string _currentChannel = "";

    [ObservableProperty]
    private string _suggestedChannel = "";

    [ObservableProperty]
    private IReadOnlyList<ChannelRow> _ratings = [];

    [ObservableProperty]
    private IReadOnlyList<AccessPoint> _accessPoints = [];

    [ObservableProperty]
    private string? _connectedBssid;

    public ChannelsViewModel(WifiMonitor monitor)
        : base("Phân tích kênh", "DataBarVertical24", "Channels", "Tìm kênh vắng nhất")
    {
        _monitor = monitor;
        monitor.Updated += Update;
        Update();
    }

    /// <summary>Mở trang ở đúng băng tần đang dùng.</summary>
    public override Task ActivateAsync()
    {
        Band = _monitor.Connected?.Band ?? Band;
        return Task.CompletedTask;
    }

    partial void OnBandChanged(WifiBand value) => Update();

    private static string NameOf(ChannelCandidate candidate) => $"Kênh {candidate.Channel}";

    private void Update()
    {
        var advice = ChannelAdvisor.Analyze(_monitor.AccessPoints, Band, _monitor.Connected);
        var best = advice.Best;
        AccessPoints = [.. _monitor.AccessPoints.Where(ap => ap.Band == Band)];
        ConnectedBssid = _monitor.Connection?.Bssid;

        // Lời nhắc trong menu luôn theo băng tần đang dùng, dù trang đang xem băng tần khác.
        var mine = _monitor.Connected is { } connected ? ChannelAdvisor.Analyze(_monitor.AccessPoints, connected.Band, connected) : null;
        IsHint = mine?.ShouldChange == true;
        Info = mine is null ? About : IsHint ? $"Nên đổi sang kênh {mine.Best.Candidate.Channel}" : $"Kênh {_monitor.Connected!.Channel} vẫn tốt";

        var scale = Math.Max(1, advice.Ratings.Max(r => r.Load));
        Ratings =
        [
            .. advice.Ratings.Select((r, i) => new ChannelRow(
                NameOf(r.Candidate),
                $"{r.RadioCount} bộ phát chồng lấn, rộng {r.Candidate.WidthMhz} MHz{(r.Candidate.IsDfs ? ", dùng chung với radar (DFS)" : "")}",
                100 * r.Load / scale,
                r.Load.ToString("0.0"),
                r.Candidate == advice.Current?.Candidate ? "Đang dùng" : i == 0 && AccessPoints.Count > 0 ? "Vắng nhất" : "",
                i == 0)),
        ];
        ShouldChange = advice.ShouldChange;
        Suggested = AccessPoints.Count > 0 && (advice.Current is null || advice.ShouldChange) ? best.Candidate : null;
        CurrentChannel = _monitor.Connected?.Channel.ToString() ?? "";
        SuggestedChannel = best.Candidate.Channel.ToString();

        (Headline, Explanation) = (AccessPoints.Count, advice.Current) switch
        {
            (0, _) => ($"Không thấy mạng nào ở {Band.ToLabel()}",
                "Băng tần này đang trống, hoặc card Wi-Fi của bạn không hỗ trợ nó."),
            (_, null) => ($"Nên dùng kênh {best.Candidate.Channel}",
                $"Đây là kênh ít bị chiếm nhất ở {Band.ToLabel()} tại vị trí của bạn. Hãy đặt kênh này trong trang quản trị router."),
            (_, { } current) when advice.ShouldChange => ($"Nên đổi sang kênh {best.Candidate.Channel}",
                $"Router của bạn đang ở kênh {_monitor.Connected!.Channel}. Đổi kênh sẽ giảm mức chiếm dụng từ {current.Load:0.0} xuống {best.Load:0.0}."),
            (_, { } current) => ($"Kênh {_monitor.Connected!.Channel} vẫn là lựa chọn tốt",
                $"Mức chiếm dụng hiện tại là {current.Load:0.0}. Đổi kênh sẽ không cải thiện đáng kể."),
        };
    }
}
