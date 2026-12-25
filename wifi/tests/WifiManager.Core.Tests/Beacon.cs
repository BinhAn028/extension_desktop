namespace WifiManager.Core.Tests;

/// <summary>Dựng các information element theo IEEE 802.11 để làm dữ liệu test.</summary>
internal static class Beacon
{
    public static byte[] Element(byte id, params byte[] body) => [id, (byte)body.Length, .. body];

    public static byte[] Extension(byte extensionId, params byte[] body) => Element(255, [extensionId, .. body]);

    /// <summary>RSN (WPA2/WPA3) với danh sách AKM cho trước.</summary>
    public static byte[] Rsn(byte[] akms, ushort capabilities = 0) => Element(48,
    [
        1, 0,
        0x00, 0x0F, 0xAC, 4,
        1, 0, 0x00, 0x0F, 0xAC, 4,
        (byte)akms.Length, 0, .. akms.SelectMany(akm => new byte[] { 0x00, 0x0F, 0xAC, akm }),
        (byte)capabilities, (byte)(capabilities >> 8),
    ]);

    /// <summary>WPA đời đầu, nằm trong element riêng của Microsoft.</summary>
    public static byte[] Wpa(byte akm) => Element(221,
    [
        0x00, 0x50, 0xF2, 1,
        1, 0,
        0x00, 0x50, 0xF2, 2,
        1, 0, 0x00, 0x50, 0xF2, 2,
        1, 0, 0x00, 0x50, 0xF2, akm,
    ]);

    public static byte[] HtCapabilities => Element(45, new byte[26]);

    public static byte[] VhtCapabilities => Element(191, new byte[12]);

    public static byte[] HeCapabilities => Extension(35, new byte[21]);

    public static byte[] EhtCapabilities => Extension(108, new byte[13]);

    /// <param name="secondary">1: kênh phụ ở trên, 3: ở dưới, 0: không có.</param>
    public static byte[] HtOperation(byte channel, byte secondary) =>
        Element(61, [channel, (byte)(secondary | (secondary == 0 ? 0 : 4)), .. new byte[20]]);

    public static byte[] VhtOperation(byte width, byte segment0, byte segment1) =>
        Element(192, width, segment0, segment1, 0, 0);

    /// <summary>HE Operation kèm 6 GHz Operation Information.</summary>
    public static byte[] HeOperation6Ghz(byte channel, byte width, byte segment0, byte segment1) =>
        Extension(36, 0, 0, 0x02, 0, 0, 0, channel, width, segment0, segment1, 0);

    public static byte[] EhtOperation(byte width, byte segment0, byte segment1) =>
        Extension(106, 1, 0, 0, 0, 0, width, segment0, segment1);

    public static byte[] BssLoad(ushort stations, byte utilization) =>
        Element(11, (byte)stations, (byte)(stations >> 8), utilization, 0, 0);
}
