using WifiManager.Core;

namespace WifiManager.Core.Tests;

public class WifiChannelTests
{
    [Theory]
    [InlineData(2412, WifiBand.Band24, 1)]
    [InlineData(2437, WifiBand.Band24, 6)]
    [InlineData(2472, WifiBand.Band24, 13)]
    [InlineData(2484, WifiBand.Band24, 14)]
    [InlineData(5180, WifiBand.Band5, 36)]
    [InlineData(5825, WifiBand.Band5, 165)]
    [InlineData(5885, WifiBand.Band5, 177)]
    [InlineData(5935, WifiBand.Band6, 2)]
    [InlineData(5955, WifiBand.Band6, 1)]
    [InlineData(7115, WifiBand.Band6, 233)]
    public void Maps_frequency_to_band_and_channel_and_back(int mhz, WifiBand band, int channel)
    {
        Assert.Equal(band, WifiChannel.BandOf(mhz));
        Assert.Equal(channel, WifiChannel.FromMhz(mhz));
        Assert.Equal(mhz, WifiChannel.ToMhz(band, channel));
    }

    [Fact]
    public void Unknown_frequency_has_no_channel() => Assert.Equal(0, WifiChannel.FromMhz(0));

    [Theory]
    [InlineData(-30, 100)]
    [InlineData(-50, 100)]
    [InlineData(-75, 50)]
    [InlineData(-100, 0)]
    [InlineData(-110, 0)]
    public void Converts_dbm_to_percent(int dbm, int percent) => Assert.Equal(percent, Signal.ToPercent(dbm));
}
