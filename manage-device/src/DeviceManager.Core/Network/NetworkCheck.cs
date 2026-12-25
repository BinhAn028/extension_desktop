using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;

namespace DeviceManager.Core.Network;

public enum StepStatus { Ok, Failed, Skipped }

public sealed record StepResult(string Name, StepStatus Status, double? Milliseconds, string Detail)
{
    public string StatusText => Status switch { StepStatus.Ok => "Đạt", StepStatus.Failed => "Lỗi", _ => "Không chạy" };
    public string TimeText => Milliseconds is { } ms ? Display.Ms(ms) : "";
}

public sealed record LinkInfo(string Id, string Name, string Kind, double? LinkMbps, IPAddress? Gateway);

/// <param name="TimedOut">Số yêu cầu không có phản hồi trong hạn. Không đồng nghĩa với mất gói.</param>
public sealed record LatencyResult(string Target, string Method, int Sent, int Received, int TimedOut, double? Median, double? P95, double? Jitter)
{
    public static LatencyResult From(string target, string method, IReadOnlyList<double?> replies)
    {
        var times = replies.OfType<double>().ToList();
        return new LatencyResult(target, method, replies.Count, times.Count, replies.Count - times.Count, Statistics.Median(times), Statistics.Percentile(times, 95),
            times.Count < 2 ? null : times.Zip(times.Skip(1), (a, b) => Math.Abs(a - b)).Average());
    }

    public string Text => Received == 0
        ? $"{Method}: gửi {Sent}, không có phản hồi. Đích có thể chặn kiểu kiểm tra này, chưa kết luận được là mất mạng."
        : $"{Method}: gửi {Sent}, nhận {Received}. Trung vị {Display.Ms(Median)}, phân vị 95 {Display.Ms(P95)}, dao động {Display.Ms(Jitter)}. " +
          $"Yêu cầu hết hạn: {TimedOut}/{Sent}. Tỷ lệ mất gói: chưa đo được bằng phương thức này.";
}

public sealed record NetworkReport(DateTimeOffset Time, Uri Target, LinkInfo? Link, IReadOnlyList<StepResult> Steps, LatencyResult? Lan, LatencyResult? Internet)
{
    public const string DnsStep = "Phân giải tên (DNS)";
    public const string TlsStep = "Kết nối HTTPS trực tiếp";
    public const string HttpStep = "Phản hồi dịch vụ";

    public string Conclusion
    {
        get
        {
            var failed = Steps.FirstOrDefault(s => s.Status == StepStatus.Failed);
            if (failed is null) return "Các bước kiểm tra đều đạt.";
            if (Steps.LastOrDefault() is { Name: HttpStep, Status: StepStatus.Ok })
                return $"Bước “{failed.Name}” lỗi nhưng dịch vụ vẫn phản hồi, có thể mạng dùng proxy hoặc chặn kiểu kiểm tra đó. Internet vẫn dùng được.";
            var lan = Lan is { Received: > 0 } ? " Router vẫn phản hồi, nên mạng nội bộ đang hoạt động." : "";
            return $"Lỗi đầu tiên ở bước “{failed.Name}”.{lan} Kết quả chỉ nói về đích {Target.Host}, chưa đủ để kết luận mất toàn bộ Internet.";
        }
    }
}

public static class NetworkCheck
{
    /// <summary>Trang trả phản hồi rỗng dành cho kiểm tra kết nối. Người dùng thấy và đổi được trước khi chạy.</summary>
    public const string DefaultTarget = "https://cp.cloudflare.com/generate_204";
    private const int Probes = 10;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static bool TryParseTarget(string text, out Uri target) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out target!) && target.Scheme == Uri.UriSchemeHttps && target.UserInfo.Length == 0;

    /// <summary>Giao diện mạng mà hệ điều hành sẽ dùng để ra ngoài. Không gửi gói tin nào.</summary>
    public static LinkInfo? ActiveLink()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(IPAddress.Parse("192.0.2.1"), 9); // Địa chỉ tài liệu; kết nối UDP chỉ chọn tuyến.
            var local = ((IPEndPoint)socket.LocalEndPoint!).Address;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                var properties = nic.GetIPProperties();
                if (!properties.UnicastAddresses.Any(a => a.Address.Equals(local))) continue;
                var gateway = properties.GatewayAddresses.Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
                return new LinkInfo(nic.Id, nic.Name, KindOf(nic), nic.Speed > 0 ? nic.Speed / 1e6 : null, gateway);
            }
        }
        catch (Exception e) when (e is SocketException or NetworkInformationException) { }
        return null;
    }

    private static string KindOf(NetworkInterface nic)
    {
        string[] vpn = ["vpn", "wireguard", "wintun", "tap-", "tailscale", "zerotier", "anyconnect", "fortinet"];
        if (vpn.Any(v => nic.Description.Contains(v, StringComparison.OrdinalIgnoreCase))) return "VPN";
        return nic.NetworkInterfaceType switch
        {
            NetworkInterfaceType.Wireless80211 => "Wi-Fi",
            NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet => "Ethernet",
            NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => "Di động",
            NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel => "VPN",
            _ => "Chưa xác định",
        };
    }

    public static async Task<NetworkReport> RunAsync(Uri target, IProgress<string>? progress, CancellationToken cancel)
    {
        var link = ActiveLink();
        List<StepResult> steps =
        [
            link is null ? new("Giao diện mạng", StepStatus.Failed, null, "Không có giao diện nào có tuyến ra ngoài.")
                : new("Giao diện mạng", StepStatus.Ok, null, $"{link.Kind} · {link.Name}"),
            link?.Gateway is { } gateway ? new("Tuyến mặc định", StepStatus.Ok, null, $"Qua {gateway}")
                : new("Tuyến mặc định", link is null ? StepStatus.Failed : StepStatus.Skipped, null, "Không đọc được địa chỉ router. VPN có thể không công bố router."),
        ];

        progress?.Report(NetworkReport.DnsStep);
        IPAddress[] addresses = [];
        steps.Add(await Step(NetworkReport.DnsStep, async token =>
        {
            addresses = await Dns.GetHostAddressesAsync(target.IdnHost, token);
            return $"{addresses.Length} địa chỉ cho {target.Host}. Thời gian có thể ngắn vì hệ điều hành đã lưu đệm.";
        }, cancel));

        progress?.Report(NetworkReport.TlsStep);
        steps.Add(addresses.Length == 0 ? new(NetworkReport.TlsStep, StepStatus.Skipped, null, "Cần có địa chỉ từ DNS.")
            : await Step(NetworkReport.TlsStep, async token =>
            {
                using var client = new TcpClient();
                await client.ConnectAsync(addresses, target.Port, token);
                await using var tls = new SslStream(client.GetStream());
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = target.IdnHost }, token);
                return $"Kết nối và xác thực chứng chỉ qua {tls.SslProtocol}.";
            }, cancel));

        progress?.Report(NetworkReport.HttpStep);
        steps.Add(await Step(NetworkReport.HttpStep, async token =>
        {
            using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false });
            using var response = await http.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is >= 300 and < 400)
                throw new HttpRequestException("Bị chuyển hướng sang trang khác. Mạng có thể đang yêu cầu đăng nhập.");
            return response.IsSuccessStatusCode ? $"Dịch vụ trả mã {(int)response.StatusCode}." : throw new HttpRequestException($"Dịch vụ trả mã {(int)response.StatusCode}.");
        }, cancel));

        progress?.Report("Độ trễ tới router");
        var lan = link?.Gateway is { } router
            ? LatencyResult.From(router.ToString(), "ICMP tới router", await Probe(token => PingAsync(router, token), cancel)) : null;

        progress?.Report("Độ trễ tới điểm đo Internet");
        var internet = addresses.Length > 0
            ? LatencyResult.From(target.Host, $"Mở kết nối TCP cổng {target.Port}", await Probe(token => ConnectAsync(addresses[0], target.Port, token), cancel)) : null;

        return new NetworkReport(DateTimeOffset.Now, target, link, steps, lan, internet);
    }

    private static async Task<StepResult> Step(string name, Func<CancellationToken, Task<string>> work, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Timeout);
        var clock = Stopwatch.StartNew();
        try
        {
            var detail = await work(limit.Token);
            return new StepResult(name, StepStatus.Ok, clock.Elapsed.TotalMilliseconds, detail);
        }
        catch (Exception e) when (!cancel.IsCancellationRequested)
        {
            return new StepResult(name, StepStatus.Failed, clock.Elapsed.TotalMilliseconds,
                e is OperationCanceledException ? $"Hết hạn sau {Timeout.TotalSeconds:0} giây." : e.Message);
        }
    }

    private static async Task<List<double?>> Probe(Func<CancellationToken, Task<double?>> once, CancellationToken cancel)
    {
        var replies = new List<double?>();
        for (var i = 0; i < Probes; i++)
        {
            replies.Add(await once(cancel));
            await Task.Delay(100, cancel);
        }
        return replies;
    }

    private static async Task<double?> PingAsync(IPAddress address, CancellationToken cancel)
    {
        using var ping = new Ping();
        try
        {
            var clock = Stopwatch.StartNew();
            var reply = await ping.SendPingAsync(address, TimeSpan.FromSeconds(1), cancellationToken: cancel);
            return reply.Status == IPStatus.Success ? clock.Elapsed.TotalMilliseconds : null;
        }
        catch (PingException) { return null; }
    }

    private static async Task<double?> ConnectAsync(IPAddress address, int port, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(2));
        using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            var clock = Stopwatch.StartNew();
            await socket.ConnectAsync(new IPEndPoint(address, port), limit.Token);
            return clock.Elapsed.TotalMilliseconds;
        }
        catch (Exception e) when (e is SocketException || (e is OperationCanceledException && !cancel.IsCancellationRequested)) { return null; }
    }
}
