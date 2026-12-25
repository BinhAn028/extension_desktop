using WifiManager.Core;
using static WifiManager.Core.Tests.TestNetworks;

namespace WifiManager.Core.Tests;

public class ChannelAdvisorTests
{
    private static double LoadOf(ChannelAdvice advice, int channel) =>
        advice.Ratings.Single(r => r.Candidate.Channel == channel).Load;

    [Fact]
    public void Offers_only_the_three_non_overlapping_channels_on_2_4_ghz()
    {
        var advice = ChannelAdvisor.Analyze([], WifiBand.Band24, null);

        Assert.Equal([1, 6, 11], advice.Ratings.Select(r => r.Candidate.Channel).Order());
        Assert.All(advice.Ratings, r => Assert.Equal(0, r.Load));
    }

    [Fact]
    public void Picks_the_channel_with_the_least_competition()
    {
        AccessPoint[] seen =
        [
            Ap("A", "02:00:00:00:01:00", 1), Ap("B", "02:00:00:00:02:00", 1), Ap("C", "02:00:00:00:03:00", 6), Ap("D", "02:00:00:00:04:00", 11, rssi: -90),
        ];

        Assert.Equal([11, 6, 1], ChannelAdvisor.Analyze(seen, WifiBand.Band24, null).Ratings.Select(r => r.Candidate.Channel));
    }

    [Fact]
    public void A_strong_network_covering_the_whole_channel_counts_as_one()
    {
        var advice = ChannelAdvisor.Analyze([Ap("A", "02:00:00:00:01:00", 6, rssi: -50)], WifiBand.Band24, null);

        Assert.Equal(1, LoadOf(advice, 6), 3);
        Assert.Equal(0, LoadOf(advice, 1), 3);
    }

    [Fact]
    public void A_network_between_two_channels_disturbs_both()
    {
        // Kênh 3 (2422 MHz) phủ một nửa kênh 1; kênh 4 (2427 MHz) phủ một nửa kênh 6.
        Assert.Equal(0.5, LoadOf(ChannelAdvisor.Analyze([Ap("A", "02:00:00:00:01:00", 3)], WifiBand.Band24, null), 1), 3);
        Assert.Equal(0.5, LoadOf(ChannelAdvisor.Analyze([Ap("A", "02:00:00:00:01:00", 4)], WifiBand.Band24, null), 6), 3);
    }

    [Fact]
    public void Several_names_broadcast_by_one_router_count_as_one_radio()
    {
        // Router phát thêm mạng khách: chỉ khác octet đầu (bit "locally administered") hoặc octet cuối.
        AccessPoint[] seen = [Ap("Nhà", "10:AA:BB:CC:DD:01", 6), Ap("Khách", "12:AA:BB:CC:DD:02", 6)];

        var rating = ChannelAdvisor.Analyze(seen, WifiBand.Band24, null).Ratings.Single(r => r.Candidate.Channel == 6);

        Assert.Equal((1, 1.0), (rating.RadioCount, Math.Round(rating.Load, 3)));
    }

    [Fact]
    public void Your_own_router_is_not_interference()
    {
        var mine = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);

        var advice = ChannelAdvisor.Analyze([mine, Ap("Khách", "12:AA:BB:CC:DD:02", 6)], WifiBand.Band24, mine);

        Assert.Equal(0, advice.Current!.Load);
        Assert.False(advice.ShouldChange);
    }

    [Fact]
    public void Suggests_a_change_when_it_clears_at_least_one_strong_network()
    {
        var mine = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);
        AccessPoint[] seen = [mine, Ap("A", "02:00:00:00:01:00", 6), Ap("B", "02:00:00:00:02:00", 6), Ap("C", "02:00:00:00:03:00", 1)];

        var advice = ChannelAdvisor.Analyze(seen, WifiBand.Band24, mine);

        Assert.True(advice.ShouldChange);
        Assert.Equal(11, advice.Best.Candidate.Channel);
        Assert.Equal(2, advice.Current!.Load, 3);
    }

    [Fact]
    public void Does_not_suggest_a_change_for_a_marginal_gain()
    {
        var mine = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);

        Assert.False(ChannelAdvisor.Analyze([mine, Ap("A", "02:00:00:00:01:00", 6, rssi: -80)], WifiBand.Band24, mine).ShouldChange);
    }

    [Fact]
    public void Rates_the_channel_in_use_even_when_it_is_not_a_recommended_one()
    {
        var mine = Ap("Nhà", "10:AA:BB:CC:DD:01", 3);

        var current = ChannelAdvisor.Analyze([mine, Ap("A", "02:00:00:00:01:00", 3)], WifiBand.Band24, mine).Current!;

        Assert.Equal((3, 1.0), (current.Candidate.Channel, Math.Round(current.Load, 3)));
    }

    [Fact]
    public void Current_channel_is_null_when_connected_on_another_band() =>
        Assert.Null(ChannelAdvisor.Analyze([], WifiBand.Band5, Ap("Nhà", "10:AA:BB:CC:DD:01", 6)).Current);

    [Fact]
    public void Prefers_channels_without_radar_restrictions_when_equally_quiet()
    {
        var ratings = ChannelAdvisor.Analyze([], WifiBand.Band5, null).Ratings;

        Assert.Equal([36, 149], ratings.Take(2).Select(r => r.Candidate.Channel));
        Assert.All(ratings.Skip(2), r => Assert.True(r.Candidate.IsDfs));
    }

    [Fact]
    public void Uses_a_radar_channel_when_the_others_are_crowded()
    {
        AccessPoint[] seen = [Wide("A", "02:00:00:00:01:00", 36, 5210), Wide("B", "02:00:00:00:02:00", 149, 5775)];

        Assert.Equal(52, ChannelAdvisor.Analyze(seen, WifiBand.Band5, null).Best.Candidate.Channel);
    }

    [Fact]
    public void A_160_mhz_network_loads_every_80_mhz_block_it_covers()
    {
        var advice = ChannelAdvisor.Analyze(
            [Ap("A", "02:00:00:00:01:00", 36, -50, 160, WifiBand.Band5, 5250)], WifiBand.Band5, null);

        Assert.Equal((1.0, 1.0, 0.0), (LoadOf(advice, 36), LoadOf(advice, 52), LoadOf(advice, 149)));
    }

    [Fact]
    public void Current_5_ghz_channel_is_compared_as_the_whole_80_mhz_block()
    {
        var mine = Wide("Nhà", "10:AA:BB:CC:DD:01", 44, 5210);

        var current = ChannelAdvisor.Analyze([mine, Wide("A", "02:00:00:00:01:00", 36, 5210)], WifiBand.Band5, mine).Current!;

        Assert.Equal((36, 1.0), (current.Candidate.Channel, Math.Round(current.Load, 3)));
    }

    [Fact]
    public void Offers_only_the_part_of_6_ghz_allowed_in_every_region()
    {
        var ratings = ChannelAdvisor.Analyze([], WifiBand.Band6, null).Ratings;

        Assert.Equal([5, 21, 37, 53, 69, 85], ratings.Select(r => r.Candidate.Channel).Order());
        Assert.All(ratings, r => Assert.InRange(r.Candidate.CenterMhz, 5945 + 40, 6425 - 40));
    }

    [Fact]
    public void Networks_on_other_bands_are_ignored() =>
        Assert.All(ChannelAdvisor.Analyze([Ap("A", "02:00:00:00:01:00", 6)], WifiBand.Band5, null).Ratings, r => Assert.Equal(0, r.Load));
}
