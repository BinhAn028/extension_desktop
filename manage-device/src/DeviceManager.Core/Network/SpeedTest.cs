using System.Diagnostics;
using System.Net;

namespace DeviceManager.Core.Network;

/// <param name="Error">Lý do khi không đo được; khi đó <paramref name="Mbps"/> là null.</param>
public sealed record SpeedResult(string Name, double? Mbps, long Bytes, double Seconds, string? Error = null)
{
    public string Text => Mbps is not { } speed ? $"{Name}: chưa đo được. {Error}"
        : $"{Name}: {speed:#,0.#} Mbps, dùng {Display.Bytes(Bytes)} trong {Seconds:0.0} giây." +
          (Seconds < 1 ? " Dữ liệu thử hết quá nhanh nên tốc độ thật có thể cao hơn." : "");
}

/// <summary>Đo bằng dữ liệu rỗng, dừng khi chạm giới hạn dung lượng hoặc thời gian, tùy cái nào đến trước (NET-04).</summary>
public static class SpeedTest
{
    public static readonly Uri Server = new("https://speed.cloudflare.com/");
    // Máy chủ chỉ nhận một số cỡ: 10 MiB được, 15 MiB bị trả 403. Đổi số này thì phải đo thử với máy chủ thật.
    public const long DownloadBytes = 10 << 20, UploadBytes = 10 << 20;
    private static readonly TimeSpan DownloadTime = TimeSpan.FromSeconds(8), UploadTime = TimeSpan.FromSeconds(7), Connect = TimeSpan.FromSeconds(10);

    public static async Task<IReadOnlyList<SpeedResult>> RunAsync(Uri server, IProgress<string>? progress, CancellationToken cancel)
    {
        using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = Connect }) { Timeout = Connect + UploadTime + DownloadTime };
        progress?.Report("Đang đo tải xuống…");
        var down = await Measure("Tải xuống", () => DownloadAsync(http, server, cancel), cancel);
        progress?.Report("Đang đo tải lên…");
        return [down, await Measure("Tải lên", () => UploadAsync(http, server, cancel), cancel)];
    }

    private static async Task<SpeedResult> Measure(string name, Func<Task<(long Bytes, TimeSpan Time)>> work, CancellationToken cancel)
    {
        try
        {
            var (bytes, time) = await work();
            return bytes == 0 ? new SpeedResult(name, null, 0, 0, "Máy chủ không trao đổi dữ liệu.")
                : new SpeedResult(name, bytes * 8 / 1e6 / time.TotalSeconds, bytes, time.TotalSeconds);
        }
        catch (Exception e) when (!cancel.IsCancellationRequested && e is HttpRequestException or IOException or OperationCanceledException)
        {
            return new SpeedResult(name, null, 0, 0, e switch
            {
                OperationCanceledException => "Hết thời gian chờ máy chủ.",
                HttpRequestException { StatusCode: { } code } => $"Máy chủ từ chối, mã {(int)code}.",
                _ => $"Không kết nối được máy chủ đo. {e.Message}",
            });
        }
    }

    private static async Task<(long, TimeSpan)> DownloadAsync(HttpClient http, Uri server, CancellationToken cancel)
    {
        using var response = await http.GetAsync(new Uri(server, $"__down?bytes={DownloadBytes}"), HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(DownloadTime);
        await using var body = await response.Content.ReadAsStreamAsync(cancel);
        var buffer = new byte[128 * 1024];
        var clock = Stopwatch.StartNew();
        long total = 0;
        try
        {
            int count;
            // Máy chủ có thể trả nhiều hơn mức đã xin, nên tự dừng ở giới hạn đã báo với người dùng.
            while (total < DownloadBytes && (count = await body.ReadAsync(buffer, limit.Token)) > 0) total += count;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { }
        return (total, clock.Elapsed);
    }

    private static async Task<(long, TimeSpan)> UploadAsync(HttpClient http, Uri server, CancellationToken cancel)
    {
        var content = new Zeros();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server, "__up")) { Content = content };
        using var response = await http.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        return (content.Sent, content.Clock.Elapsed); // Tính tới lúc máy chủ xác nhận, vì dữ liệu có thể còn nằm trong bộ đệm của máy.
    }

    private sealed class Zeros : HttpContent
    {
        public Stopwatch Clock { get; } = new();
        public long Sent { get; private set; }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            var block = new byte[64 * 1024];
            Clock.Start();
            for (; Sent < UploadBytes && Clock.Elapsed < UploadTime; Sent += block.Length) await stream.WriteAsync(block);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false; // Không khai trước độ dài, vì có thể dừng sớm theo thời gian.
        }
    }
}
