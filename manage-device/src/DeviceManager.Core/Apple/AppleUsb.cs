using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace DeviceManager.Core.Apple;

public enum AppleState { Ready, NotTrusted, Locked, Offline }

/// <param name="Kind">iPhone hoặc iPad, theo thiết bị tự khai.</param>
public sealed record AppleDevice(string Udid, string Name, string Kind, AppleState State);

public sealed record AppleSample(DateTimeOffset Time, string? Model, string? Version, long? TotalDisk, long? FreeDisk, int? BatteryPercent, bool? Charging)
{
    public double? UsedPercent => TotalDisk is > 0 and { } total && FreeDisk is { } free ? 100.0 * (total - free) / total : null;

    public IReadOnlyList<Reading> Readings =>
    [
        Make("Mã kiểu máy", Model),
        Make("Phiên bản hệ điều hành", Version),
        Make("Tổng dung lượng", TotalDisk is { } total ? Display.Bytes(total) : null) with { Note = "Apple tính 1 GB là 1 tỷ byte, nên số ghi trên máy lớn hơn số GiB ở đây." },
        Make("Còn trống", FreeDisk is { } free ? Display.Bytes(free) : null),
        Make("Pin", BatteryPercent is { } level ? $"{level}%{(Charging == true ? ", đang sạc" : "")}" : null),
    ];

    private Reading Make(string label, string? value) =>
        new(label, value ?? "Thiết bị không công bố", value is null ? MeasureStatus.Unsupported : MeasureStatus.Measured, "Dịch vụ Apple qua USB", Time);
}

/// <summary>
/// Đọc iPhone, iPad qua dịch vụ Apple Mobile Device mà Apple Devices hoặc iTunes đã cài. Chỉ có lệnh đọc,
/// hỏi đúng từng giá trị cần hiện nên không lấy số sê-ri, IMEI hay số điện thoại. Không tự ghép nối.
/// </summary>
public sealed class AppleUsb(EndPoint? server = null)
{
    public const string ServiceMissing = "Chưa thấy dịch vụ của Apple trên máy này. Để đọc iPhone, iPad, hãy tự cài Apple Devices từ Microsoft Store hoặc iTunes.";
    private const int LockdownPort = 62078, MaxMessage = 1 << 20;

    private readonly EndPoint _server = server ?? (OperatingSystem.IsWindows() ? new IPEndPoint(IPAddress.Loopback, 27015) : new UnixDomainSocketEndPoint("/var/run/usbmuxd"));

    /// <returns>Null khi máy chưa có dịch vụ của Apple.</returns>
    public async Task<IReadOnlyList<AppleDevice>?> DevicesAsync(CancellationToken cancel)
    {
        try
        {
            var devices = new List<AppleDevice>();
            foreach (var (udid, id) in await Guard(AttachedAsync, cancel))
            {
                string? name = null, kind = null;
                AppleState state;
                try
                {
                    state = await Guard(async limit =>
                    {
                        await using var stream = await ConnectAsync(id, limit);
                        name = (await ValueAsync(stream, null, "DeviceName", limit))?.Value;
                        kind = (await ValueAsync(stream, null, "DeviceClass", limit))?.Value;
                        var (session, result) = await StartSessionAsync(stream, udid, limit);
                        if (session is not null) await session.DisposeAsync();
                        return result;
                    }, cancel);
                }
                catch (IOException) { state = AppleState.Offline; }
                devices.Add(new AppleDevice(udid, name ?? "iPhone hoặc iPad", kind ?? "iPhone hoặc iPad", state));
            }
            return devices;
        }
        catch (SocketException) { return null; }
    }

    public async Task<AppleSample> ReadAsync(string udid, CancellationToken cancel)
    {
        try
        {
            return await Guard(async limit =>
            {
                // Rút ra cắm lại thì số thứ tự đổi, nên luôn tìm lại theo mã thiết bị.
                var id = (await AttachedAsync(limit)).Where(d => d.Udid == udid).Select(d => (long?)d.Id).FirstOrDefault() ?? throw new IOException("Thiết bị không còn cắm vào máy tính.");
                await using var stream = await ConnectAsync(id, limit);
                var (session, state) = await StartSessionAsync(stream, udid, limit);
                if (session is null) throw new IOException(state == AppleState.Locked ? "Thiết bị đang khóa. Hãy mở khóa rồi thử lại." : "Thiết bị chưa tin cậy máy tính này.");
                await using (session)
                {
                    async Task<string?> Text(string? domain, string key) => (await ValueAsync(session, domain, key, limit))?.Value;
                    async Task<long?> Number(string domain, string key) => long.TryParse(await Text(domain, key), out var value) ? value : null;
                    const string disk = "com.apple.disk_usage", battery = "com.apple.mobile.battery";
                    return new AppleSample(DateTimeOffset.Now, await Text(null, "ProductType"), await Text(null, "ProductVersion"),
                        await Number(disk, "TotalDiskCapacity"), await Number(disk, "TotalDataAvailable"),
                        (int?)await Number(battery, "BatteryCurrentCapacity"), (await ValueAsync(session, battery, "BatteryIsCharging", limit))?.Name.LocalName switch { "true" => true, "false" => false, _ => null });
                }
            }, cancel);
        }
        catch (SocketException) { throw new IOException(ServiceMissing); }
    }

    /// <summary>Đặt hạn chờ và đổi mọi lỗi giao thức thành một câu đọc hiểu được. Lỗi không nối được dịch vụ thì để nguyên.</summary>
    private static async Task<T> Guard<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        try { return await work(limit.Token); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new IOException("Thiết bị không trả lời trong hạn. Hãy mở khóa thiết bị rồi thử lại."); }
        catch (EndOfStreamException e) { throw new IOException("Thiết bị đã ngắt kết nối giữa chừng.", e); }
        catch (Exception e) when (e is XmlException or FormatException or CryptographicException or AuthenticationException or InvalidDataException)
        {
            throw new IOException($"Không đọc được thiết bị Apple: {e.Message}", e);
        }
    }

    // --- Dịch vụ trên máy tính (usbmux): khung 16 byte đầu, số nguyên little-endian, thân là plist XML.

    private async Task<(NetworkStream Stream, XElement Answer)> AskServiceAsync(XElement request, CancellationToken cancel)
    {
        var socket = new Socket(_server.AddressFamily, SocketType.Stream, ProtocolType.Unspecified);
        try { await socket.ConnectAsync(_server, cancel); }
        catch { socket.Dispose(); throw; }
        var stream = new NetworkStream(socket, ownsSocket: true);
        try
        {
            var body = Write(request);
            var packet = new byte[16 + body.Length];
            foreach (var (value, at) in new[] { (packet.Length, 0), (1, 4), (8, 8), (1, 12) }) BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(at), value);
            body.CopyTo(packet, 16);
            await stream.WriteAsync(packet, cancel);
            var header = new byte[16];
            await stream.ReadExactlyAsync(header, cancel);
            return (stream, await ReadAsync(stream, BinaryPrimitives.ReadInt32LittleEndian(header) - 16, cancel));
        }
        catch { await stream.DisposeAsync(); throw; }
    }

    private async Task<IReadOnlyList<(string Udid, long Id)>> AttachedAsync(CancellationToken cancel)
    {
        var (stream, answer) = await AskServiceAsync(Dict(("MessageType", "ListDevices"), ("ProgName", "DeviceManager"), ("ClientVersionString", "1")), cancel);
        await stream.DisposeAsync();
        // Bỏ kết nối Wi-Fi: cùng một máy sẽ hiện hai lần.
        return [.. (Find(answer, "DeviceList")?.Elements() ?? []).Select(d => Find(d, "Properties")).OfType<XElement>()
            .Where(p => Find(p, "ConnectionType")?.Value == "USB")
            .Select(p => (Hyphenate(Find(p, "SerialNumber")?.Value ?? ""), long.TryParse(Find(p, "DeviceID")?.Value, out var id) ? id : -1)).Where(d => d.Item1.Length > 0 && d.Item2 >= 0)];
    }

    /// <summary>Máy đời mới có mã 24 ký tự; dịch vụ trên Windows bỏ dấu gạch, còn bản ghi ghép nối thì lưu theo mã có gạch.</summary>
    private static string Hyphenate(string udid) => udid.Length == 24 ? $"{udid[..8]}-{udid[8..]}" : udid;

    private async Task<NetworkStream> ConnectAsync(long device, CancellationToken cancel)
    {
        var port = BinaryPrimitives.ReverseEndianness((ushort)LockdownPort); // Dịch vụ nhận cổng theo thứ tự byte của mạng.
        var (stream, answer) = await AskServiceAsync(Dict(("MessageType", "Connect"), ("DeviceID", device), ("PortNumber", (long)port), ("ProgName", "DeviceManager"), ("ClientVersionString", "1")), cancel);
        if (Find(answer, "Number")?.Value == "0") return stream;
        await stream.DisposeAsync();
        throw new IOException("Thiết bị không nhận kết nối. Hãy rút cáp, cắm lại rồi thử lại.");
    }

    // --- Thiết bị (lockdown): 4 byte độ dài big-endian, thân là plist XML.

    private static async Task<XElement> AskDeviceAsync(Stream stream, XElement request, CancellationToken cancel)
    {
        var body = Write(request);
        var packet = new byte[4 + body.Length];
        BinaryPrimitives.WriteInt32BigEndian(packet, body.Length);
        body.CopyTo(packet, 4);
        await stream.WriteAsync(packet, cancel);
        await stream.FlushAsync(cancel);
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, cancel);
        return await ReadAsync(stream, BinaryPrimitives.ReadInt32BigEndian(header), cancel);
    }

    private static async Task<XElement?> ValueAsync(Stream stream, string? domain, string key, CancellationToken cancel)
    {
        var request = Dict(("Label", "DeviceManager"), ("Request", "GetValue"), ("Key", key));
        if (domain is not null) request.Add(new XElement("key", "Domain"), new XElement("string", domain));
        return Find(await AskDeviceAsync(stream, request, cancel), "Value");
    }

    /// <summary>Dùng lại lần ghép nối mà người dùng đã đồng ý trên thiết bị. Khóa riêng chỉ nằm trong bộ nhớ của ứng dụng.</summary>
    private async Task<(SslStream? Session, AppleState State)> StartSessionAsync(Stream stream, string udid, CancellationToken cancel)
    {
        var (service, answer) = await AskServiceAsync(Dict(("MessageType", "ReadPairRecord"), ("PairRecordID", udid), ("ProgName", "DeviceManager"), ("ClientVersionString", "1")), cancel);
        await service.DisposeAsync();
        if (Find(answer, "PairRecordData")?.Value is not { } data) return (null, AppleState.NotTrusted);
        // shortcut: chỉ đọc bản ghi dạng XML như Windows và usbmuxd đang lưu, thêm bplist khi gặp máy lưu dạng nhị phân.
        var record = Parse(Convert.FromBase64String(data));
        string Need(string key) => Find(record, key)?.Value ?? throw new InvalidDataException($"bản ghi ghép nối thiếu {key}");

        var started = await AskDeviceAsync(stream, Dict(("Label", "DeviceManager"), ("Request", "StartSession"), ("HostID", Need("HostID")), ("SystemBUID", Need("SystemBUID"))), cancel);
        if (Find(started, "Error")?.Value is { } error)
            return (null, error == "PasswordProtected" ? AppleState.Locked : error is "InvalidHostID" or "InvalidPairRecord" ? AppleState.NotTrusted : throw new IOException($"Thiết bị từ chối mở phiên đọc ({error})."));

        string Pem(string key) => Encoding.ASCII.GetString(Convert.FromBase64String(Need(key)));
        using var pem = X509Certificate2.CreateFromPem(Pem("HostCertificate"), Pem("HostPrivateKey"));
        // Windows không dùng được khóa tạm khi bắt tay TLS, nên phải nạp lại; hệ điều hành tự xóa khóa khi giải phóng.
        using var certificate = X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pfx), null);
        // Chứng chỉ của thiết bị do chính lần ghép nối tự ký, không có tổ chức nào để đối chiếu. Đường truyền là cáp USB và chỉ có số liệu đọc.
        var tls = new SslStream(stream, leaveInnerStreamOpen: true, (_, _, _, _) => true, (_, _, _, _, _) => certificate);
        try
        {
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = "Device", ClientCertificates = [certificate] }, cancel);
            return (tls, AppleState.Ready);
        }
        catch { await tls.DisposeAsync(); throw; }
    }

    // --- Plist XML

    private static XElement Dict(params (string Key, object Value)[] pairs) =>
        new("dict", pairs.Select(p => new[] { new XElement("key", p.Key), new XElement(p.Value is long ? "integer" : "string", p.Value) }));

    private static byte[] Write(XElement dict) => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
        new XElement("plist", new XAttribute("version", "1.0"), dict).ToString(SaveOptions.DisableFormatting));

    private static async Task<XElement> ReadAsync(Stream stream, int length, CancellationToken cancel)
    {
        if (length is <= 0 or > MaxMessage) throw new InvalidDataException("độ dài gói tin không hợp lệ");
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancel);
        return Parse(body);
    }

    private static XElement Parse(byte[] body)
    {
        using var reader = XmlReader.Create(new MemoryStream(body), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        return XDocument.Load(reader).Root?.Element("dict") ?? throw new InvalidDataException("gói tin không có nội dung");
    }

    private static XElement? Find(XElement dict, string key) => dict.Elements("key").FirstOrDefault(k => k.Value == key)?.ElementsAfterSelf().FirstOrDefault();
}
