using System.Buffers.Binary;

namespace WifiManager.Core;

/// <summary>Thông tin một điểm phát tự công bố trong beacon.</summary>
/// <param name="Generation">4, 5, 6, 7 ứng với Wi-Fi 4 đến 7; 0 là 802.11a/b/g.</param>
/// <param name="CenterMhz">Tâm của toàn dải tần đang chiếm, khác tần số kênh chính khi rộng hơn 20 MHz.</param>
/// <param name="Utilization">Tỉ lệ thời gian kênh bận (0 đến 1) do điểm phát tự đo; null nếu không công bố.</param>
public sealed record BeaconInfo(
    WifiSecurity Security,
    int Generation,
    int WidthMhz,
    int CenterMhz,
    int? StationCount = null,
    double? Utilization = null);

/// <summary>
/// Đọc các information element (IEEE 802.11) mà Windows trả kèm mỗi BSS.
/// Dữ liệu này do bất kỳ thiết bị nào quanh đây phát ra nên mọi độ dài đều phải được kiểm tra.
/// </summary>
public static class BeaconParser
{
    private const uint Rsn = 0x000FAC;
    private const uint Microsoft = 0x0050F2;

    public static BeaconInfo Parse(ReadOnlySpan<byte> elements, bool privacy, int primaryMhz)
    {
        var band = WifiChannel.BandOf(primaryMhz);
        var security = WifiSecurity.Open;
        var generation = 0;
        var (width, center) = (20, primaryMhz);
        int? stations = null;
        double? utilization = null;

        while (elements.Length >= 2 && elements.Length >= 2 + elements[1])
        {
            var id = elements[0];
            var body = elements.Slice(2, elements[1]);
            elements = elements[(2 + body.Length)..];

            switch (id)
            {
                case 11 when body.Length >= 3: // BSS Load
                    stations = BinaryPrimitives.ReadUInt16LittleEndian(body);
                    utilization = body[2] / 255.0;
                    break;
                case 45: // HT Capabilities
                    generation = Math.Max(generation, 4);
                    break;
                case 48: // RSN
                    security |= ReadKeyManagement(body, Rsn);
                    break;
                case 61 when body.Length >= 2 && (body[1] & 4) != 0: // HT Operation
                    Widen(40, primaryMhz + ((body[1] & 3) switch { 1 => 10, 3 => -10, _ => int.MaxValue / 2 }));
                    break;
                case 191 when band != WifiBand.Band24: // VHT Capabilities
                    generation = Math.Max(generation, 5);
                    break;
                case 192 when body.Length >= 3 && band == WifiBand.Band5: // VHT Operation
                    ReadVhtWidth(body[0], body[1], body[2]);
                    break;
                case 221 when body.Length >= 4 && Suite(body) == (Microsoft, 1): // WPA
                    security |= ReadKeyManagement(body[4..], Microsoft);
                    break;
                case 255 when body.Length >= 1:
                    ReadExtension(body[0], body[1..]);
                    break;
            }
        }

        if (privacy && security == WifiSecurity.Open)
        {
            security = WifiSecurity.Wep;
        }

        return new BeaconInfo(security, generation, width, center, stations, utilization);

        // Bỏ qua dải tần không chứa kênh chính: chỉ có thể là beacon hỏng hoặc giả.
        void Widen(int newWidth, int newCenter)
        {
            if (Math.Abs((long)newCenter - primaryMhz) < newWidth / 2)
            {
                (width, center) = (newWidth, newCenter);
            }
        }

        void ReadVhtWidth(byte mode, byte segment0, byte segment1)
        {
            // Mode 2 và 3 là cách ghi cũ của 160 và 80+80 MHz. Với 80+80 chỉ tính nửa chứa kênh chính.
            var contiguous160 = mode == 1 && segment1 != 0 && Math.Abs(segment1 - segment0) == 8;
            if (mode is >= 1 and <= 3)
            {
                Widen(contiguous160 || mode == 2 ? 160 : 80, WifiChannel.ToMhz(band, contiguous160 ? segment1 : segment0));
            }
        }

        void ReadExtension(byte extensionId, ReadOnlySpan<byte> data)
        {
            switch (extensionId)
            {
                case 35: // HE Capabilities
                    generation = Math.Max(generation, 6);
                    break;
                case 36 when data.Length >= 6: // HE Operation
                    var flags = data[0] | (data[1] << 8) | (data[2] << 16);
                    var offset = 6 + ((flags & (1 << 14)) != 0 ? 3 : 0) + ((flags & (1 << 15)) != 0 ? 1 : 0);
                    if ((flags & (1 << 17)) != 0 && data.Length >= offset + 4)
                    {
                        ReadWidth(data[offset + 1] & 3, data[offset + 2], data[offset + 3]);
                    }

                    break;
                case 106 when data.Length >= 8 && (data[0] & 1) != 0: // EHT Operation
                    ReadWidth(data[5] & 7, data[6], data[7]);
                    break;
                case 108: // EHT Capabilities
                    generation = Math.Max(generation, 7);
                    break;
            }
        }

        // Cách ghi chung của HE (6 GHz) và EHT: từ 160 MHz trở lên, tâm của toàn dải nằm ở segment 1.
        void ReadWidth(int mode, byte segment0, byte segment1)
        {
            if (mode <= 4)
            {
                Widen(20 << mode, WifiChannel.ToMhz(band, mode >= 3 ? segment1 : segment0));
            }
        }
    }

    private static (uint Oui, byte Type) Suite(ReadOnlySpan<byte> suite) =>
        ((uint)((suite[0] << 16) | (suite[1] << 8) | suite[2]), suite[3]);

    /// <summary>Phần thân chung của RSN và WPA: version, group cipher, danh sách pairwise cipher, danh sách AKM.</summary>
    private static WifiSecurity ReadKeyManagement(ReadOnlySpan<byte> body, uint oui)
    {
        var result = WifiSecurity.Open;
        if (!TrySkip(ref body, 6) || !TryReadList(ref body, out _) || !TryReadList(ref body, out var akms))
        {
            // Chuẩn quy định thiếu trường AKM nghĩa là 802.1X.
            return oui == Rsn ? WifiSecurity.Wpa2Enterprise : WifiSecurity.WpaEnterprise;
        }

        var frameProtectionRequired = body.Length >= 1 && (body[0] & 0x40) != 0;
        for (; akms.Length >= 4; akms = akms[4..])
        {
            var suite = Suite(akms);
            if (suite.Oui == oui)
            {
                result |= oui == Rsn ? FromRsn(suite.Type, frameProtectionRequired) : FromWpa(suite.Type);
            }
        }

        return result;
    }

    private static WifiSecurity FromRsn(byte akm, bool frameProtectionRequired) => akm switch
    {
        2 or 4 or 6 or 19 or 20 => WifiSecurity.Wpa2Personal,
        8 or 9 or 24 or 25 => WifiSecurity.Wpa3Personal,
        5 when frameProtectionRequired => WifiSecurity.Wpa3Enterprise,
        12 or 13 => WifiSecurity.Wpa3Enterprise,
        18 => WifiSecurity.EnhancedOpen,
        _ => WifiSecurity.Wpa2Enterprise,
    };

    private static WifiSecurity FromWpa(byte akm) => akm == 2 ? WifiSecurity.WpaPersonal : WifiSecurity.WpaEnterprise;

    private static bool TrySkip(ref ReadOnlySpan<byte> data, int count)
    {
        if (data.Length < count)
        {
            return false;
        }

        data = data[count..];
        return true;
    }

    /// <summary>Danh sách gồm số lượng (2 byte) rồi tới các suite 4 byte.</summary>
    private static bool TryReadList(ref ReadOnlySpan<byte> data, out ReadOnlySpan<byte> list)
    {
        list = default;
        if (data.Length < 2)
        {
            return false;
        }

        var size = 4 * BinaryPrimitives.ReadUInt16LittleEndian(data);
        if (data.Length < 2 + size)
        {
            return false;
        }

        list = data.Slice(2, size);
        data = data[(2 + size)..];
        return true;
    }
}
