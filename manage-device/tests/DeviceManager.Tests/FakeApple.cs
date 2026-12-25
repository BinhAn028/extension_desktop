using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace DeviceManager.Tests;

/// <summary>Dịch vụ Apple và một iPad giả, nói đúng khung tin và TLS hai chiều để thử cả đường đọc mà không cần thiết bị.</summary>
public sealed class FakeApple : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly X509Certificate2 _host = Certificate("host"), _device = Certificate("device");

    public FakeApple()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    public EndPoint Address => _listener.LocalEndpoint;
    public bool Attached { get; set; } = true;
    public bool Paired { get; set; } = true;
    public string? SessionError { get; set; }
    public bool Garbage { get; set; }
    /// <summary>Mọi khóa đã bị hỏi, để chứng minh không hỏi mã định danh riêng tư.</summary>
    public HashSet<string> Asked { get; } = [];
    public Dictionary<string, string> Values { get; } = new()
    {
        ["DeviceName"] = "<string>iPad của tôi &amp; bạn</string>", ["DeviceClass"] = "<string>iPad</string>",
        ["ProductType"] = "<string>iPad14,1</string>", ["ProductVersion"] = "<string>18.2</string>",
        ["TotalDiskCapacity"] = "<integer>64000000000</integer>", ["TotalDataAvailable"] = "<integer>3200000000</integer>",
        ["BatteryCurrentCapacity"] = "<integer>81</integer>", ["BatteryIsCharging"] = "<true/>",
    };

    private static X509Certificate2 Certificate(string name)
    {
        using var key = RSA.Create(2048);
        using var made = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }

    private async Task AcceptAsync()
    {
        try { while (true) _ = ServeAsync(await _listener.AcceptTcpClientAsync()); }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        try
        {
            Stream stream = client.GetStream();
            var header = new byte[16];
            await stream.ReadExactlyAsync(header);
            var request = await BodyAsync(stream, BinaryPrimitives.ReadInt32LittleEndian(header) - 16);
            var answer = Text(request, "MessageType") switch
            {
                "ListDevices" => "<key>DeviceList</key><array>" + (Attached ? Device("USB", 7) + Device("Network", 8) : "") + "</array>",
                "Connect" => $"<key>Number</key><integer>{(request.Contains("<integer>7</integer>") && request.Contains("<integer>32498</integer>") ? 0 : 3)}</integer>",
                "ReadPairRecord" when Paired && Text(request, "PairRecordID") == "00008110-001A2B3C4D5E6F70" => $"<key>PairRecordData</key><data>{Convert.ToBase64String(Plist(PairRecord()))}</data>",
                _ => "<key>Number</key><integer>2</integer>",
            };
            var body = Garbage ? "không phải plist"u8.ToArray() : Plist(answer);
            BinaryPrimitives.WriteInt32LittleEndian(header, 16 + body.Length);
            await stream.WriteAsync(header);
            await stream.WriteAsync(body);
            if (Text(request, "MessageType") != "Connect") return;

            var trusted = false;
            while (true)
            {
                await stream.ReadExactlyAsync(header.AsMemory(0, 4));
                request = await BodyAsync(stream, BinaryPrimitives.ReadInt32BigEndian(header));
                var start = Text(request, "Request") == "StartSession";
                var key = Text(request, "Key");
                if (key.Length > 0) lock (Asked) Asked.Add(key);
                body = Plist(start ? SessionError is null ? "<key>EnableSessionSSL</key><true/>" : $"<key>Error</key><string>{SessionError}</string>"
                    // Như thiết bị thật: chưa có phiên thì chỉ cho biết tên và loại máy.
                    : Values.TryGetValue(key, out var value) && (trusted || key.StartsWith("Device")) ? $"<key>Value</key>{value}" : "<key>Error</key><string>MissingValue</string>");
                BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
                await stream.WriteAsync(header.AsMemory(0, 4));
                await stream.WriteAsync(body);
                if (!start || SessionError is not null) continue;
                var tls = new SslStream(stream);
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = _device, ClientCertificateRequired = true,
                    RemoteCertificateValidationCallback = (_, certificate, _, _) => certificate?.GetCertHashString() == _host.GetCertHashString(),
                });
                stream = tls;
                trusted = true;
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or System.Security.Authentication.AuthenticationException) { }
    }

    private string PairRecord()
    {
        static string Data(string pem) => $"<data>{Convert.ToBase64String(Encoding.ASCII.GetBytes(pem))}</data>";
        using var key = _host.GetRSAPrivateKey()!;
        return $"<key>HostID</key><string>H</string><key>SystemBUID</key><string>B</string><key>HostCertificate</key>{Data(_host.ExportCertificatePem())}<key>HostPrivateKey</key>{Data(key.ExportRSAPrivateKeyPem())}";
    }

    private static string Device(string connection, int id) =>
        $"<dict><key>DeviceID</key><integer>{id}</integer><key>Properties</key><dict><key>ConnectionType</key><string>{connection}</string><key>DeviceID</key><integer>{id}</integer><key>SerialNumber</key><string>00008110001A2B3C4D5E6F70</string></dict></dict>";

    private static byte[] Plist(string inner) => Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\"><plist version=\"1.0\"><dict>" + inner + "</dict></plist>");

    private static async Task<string> BodyAsync(Stream stream, int length)
    {
        var body = new byte[length];
        await stream.ReadExactlyAsync(body);
        return Encoding.UTF8.GetString(body);
    }

    private static string Text(string plist, string key) => Regex.Match(plist, $"<key>{key}</key><string>(.*?)</string>").Groups[1].Value;

    public void Dispose()
    {
        _listener.Dispose();
        _host.Dispose();
        _device.Dispose();
    }
}
