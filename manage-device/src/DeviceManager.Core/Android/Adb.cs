using System.Diagnostics;
using System.Globalization;

namespace DeviceManager.Core.Android;

public enum AndroidState { Ready, Unauthorized, Offline }

public sealed record AndroidDevice(string Serial, string Model, AndroidState State, bool IsUsb)
{
    /// <summary>Chỉ hiện 4 ký tự cuối để phân biệt hai máy cùng model.</summary>
    public string Name => $"{Model} (…{(Serial.Length > 4 ? Serial[^4..] : Serial)})";
}

/// <param name="CpuBusy">Bộ đếm từ khi khởi động; tính phần trăm từ hai lần đọc.</param>
/// <param name="RoundTrip">Thời gian chạy lệnh đo từ máy tính, gồm cả đường truyền.</param>
public sealed record AndroidSample(DateTimeOffset Time, TimeSpan RoundTrip, long? CpuBusy, long? CpuTotal, long? TotalMemory, long? AvailableMemory,
    long? Received, long? Sent, int? BatteryPercent, double? BatteryCelsius, bool? Charging, int? ThermalStatus)
{
    public static string ThermalText(int status) => status switch
    {
        0 => "Bình thường", 1 => "Ấm nhẹ", 2 => "Ấm vừa", 3 => "Nóng nghiêm trọng", 4 => "Nóng nguy cấp", 5 => "Nóng khẩn cấp", _ => "Sắp tự tắt vì nhiệt",
    };
}

/// <summary>Chỉ đọc danh sách thiết bị và số liệu chẩn đoán. Không có lệnh nào thay đổi dữ liệu trên điện thoại.</summary>
public sealed class Adb(string path)
{
    // Chuỗi lệnh cố định, không ghép dữ liệu người dùng vào.
    private const string SampleCommand =
        "echo @stat; head -n 1 /proc/stat; echo @mem; head -n 5 /proc/meminfo; echo @net; cat /proc/net/dev; echo @battery; dumpsys battery; echo @thermal; dumpsys thermalservice | grep 'Thermal Status'";
    private const string InfoCommand =
        "echo @brand; getprop ro.product.manufacturer; echo @model; getprop ro.product.model; echo @release; getprop ro.build.version.release; " +
        "echo @soc; getprop ro.soc.model; echo @cores; grep -c ^processor /proc/cpuinfo; echo @screen; wm size; echo @mem; head -n 1 /proc/meminfo; echo @disk; df -k /data";

    public string Path { get; } = path;

    public async Task<IReadOnlyList<AndroidDevice>> DevicesAsync(CancellationToken cancel)
    {
        // Khởi động dịch vụ adb riêng và không nối ống dẫn, nếu không dịch vụ giữ ống và lệnh không bao giờ kết thúc.
        using (var server = Start(["start-server"], redirect: false)) await WaitAsync(server, TimeSpan.FromSeconds(15), cancel);
        return ParseDevices(await RunAsync(["devices", "-l"], cancel));
    }

    public async Task<AndroidSample> SampleAsync(string serial, CancellationToken cancel)
    {
        var clock = Stopwatch.StartNew();
        var output = await RunAsync(["-s", serial, "shell", SampleCommand], cancel);
        return ParseSample(output, DateTimeOffset.Now, clock.Elapsed);
    }

    public async Task<IReadOnlyList<Reading>> InfoAsync(string serial, CancellationToken cancel) =>
        ParseInfo(await RunAsync(["-s", serial, "shell", InfoCommand], cancel), DateTimeOffset.Now);

    private Process Start(string[] arguments, bool redirect)
    {
        var info = new ProcessStartInfo(Path) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = redirect, RedirectStandardError = redirect };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        try
        {
            return Process.Start(info)!;
        }
        catch (System.ComponentModel.Win32Exception e) { throw new IOException($"Không chạy được adb: {e.Message}"); }
    }

    private async Task<string> RunAsync(string[] arguments, CancellationToken cancel)
    {
        using var process = Start(arguments, redirect: true);
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var output = process.StandardOutput.ReadToEndAsync(reading.Token);
        var error = process.StandardError.ReadToEndAsync(reading.Token);
        await WaitAsync(process, TimeSpan.FromSeconds(10), cancel);
        // Lệnh đã thoát mà ống chưa đóng nghĩa là dịch vụ adb vừa tự bật lại và đang giữ ống, đọc tiếp sẽ treo mãi.
        reading.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            // Lệnh shell trả mã lỗi của lệnh con cuối cùng, nên chỉ coi là lỗi khi không có dữ liệu.
            var text = await output;
            if (process.ExitCode != 0 && text.Length == 0) throw new IOException((await error).Trim() is { Length: > 0 } message ? message : "adb không trả dữ liệu.");
            return text;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new IOException("adb vừa tự khởi động lại nên chưa trả dữ liệu. Hãy thử lại."); }
    }

    private static async Task WaitAsync(Process process, TimeSpan timeout, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(); } catch (InvalidOperationException) { }
            cancel.ThrowIfCancellationRequested();
            throw new IOException("Điện thoại không trả lời trong hạn.");
        }
    }

    public static IReadOnlyList<AndroidDevice> ParseDevices(string output)
    {
        var devices = new List<AndroidDevice>();
        foreach (var line in output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith('*') || line.StartsWith("List of devices")) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            var state = parts[1] switch { "device" => AndroidState.Ready, "unauthorized" => AndroidState.Unauthorized, _ => AndroidState.Offline };
            var model = parts.FirstOrDefault(p => p.StartsWith("model:"))?["model:".Length..].Replace('_', ' ') ?? "Thiết bị Android";
            var wireless = parts[0].Contains(':') || parts[0].Contains("._adb") || parts[0].StartsWith("emulator-");
            devices.Add(new AndroidDevice(parts[0], model, state, !wireless));
        }
        return devices;
    }

    private static Dictionary<string, List<string>> Sections(string output)
    {
        var sections = new Dictionary<string, List<string>>();
        List<string>? current = null;
        foreach (var line in output.Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith('@')) sections[line[1..]] = current = [];
            else if (line.Length > 0) current?.Add(line);
        }
        return sections;
    }

    public static AndroidSample ParseSample(string output, DateTimeOffset time, TimeSpan roundTrip)
    {
        var sections = Sections(output);
        List<string> Lines(string name) => sections.GetValueOrDefault(name) ?? [];

        long? busy = null, total = null;
        // cpu user nice system idle iowait irq softirq steal
        if (Lines("stat").FirstOrDefault(l => l.StartsWith("cpu ")) is { } cpu)
        {
            var ticks = cpu.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(t => long.TryParse(t, out var v) ? v : 0).ToArray();
            if (ticks.Length >= 5)
            {
                total = ticks.Sum();
                busy = total - ticks[3] - ticks[4];
            }
        }

        long? received = null, sent = null;
        foreach (var line in Lines("net"))
        {
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            // Bỏ giao diện ảo và VPN để không cộng hai lần cùng một lưu lượng.
            if (!new[] { "wlan", "rmnet_data", "ccmni", "eth" }.Any(line[..colon].Trim().StartsWith)) continue;
            var fields = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 9 || !long.TryParse(fields[0], out var rx) || !long.TryParse(fields[8], out var tx)) continue;
            received = (received ?? 0) + rx;
            sent = (sent ?? 0) + tx;
        }

        var battery = Lines("battery").Select(l => l.Split(':', 2)).Where(p => p.Length == 2).GroupBy(p => p[0].Trim()).ToDictionary(g => g.Key, g => g.First()[1].Trim());
        var sources = new[] { "AC powered", "USB powered", "Wireless powered", "Dock powered" }.Where(battery.ContainsKey).ToList();
        return new AndroidSample(time, roundTrip, busy, total, Memory("MemTotal"), Memory("MemAvailable"), received, sent,
            Number(battery.GetValueOrDefault("level")), Number(battery.GetValueOrDefault("temperature")) / 10.0,
            sources.Count == 0 ? null : sources.Any(s => battery[s] == "true"),
            Number(Lines("thermal").FirstOrDefault()?.Split(':').Last()));

        long? Memory(string name) => Kibibytes(Lines("mem").FirstOrDefault(l => l.StartsWith(name + ":")));
        static int? Number(string? text) => int.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private static long? Kibibytes(string? line) =>
        line?.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 2 } parts && long.TryParse(parts[1], out var kib) ? kib * 1024 : null;

    public static IReadOnlyList<Reading> ParseInfo(string output, DateTimeOffset time)
    {
        var sections = Sections(output);
        string? First(string name) => sections.GetValueOrDefault(name)?.FirstOrDefault();
        Reading Make(string label, string? value, string source) => value is null
            ? new Reading(label, "Điện thoại không công bố", MeasureStatus.Unsupported, source, time)
            : new Reading(label, value, MeasureStatus.Measured, source, time);

        string? disk = null;
        // Filesystem 1K-blocks Used Available Use% Mounted
        if (sections.GetValueOrDefault("disk")?.LastOrDefault()?.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 6 } df &&
            long.TryParse(df[1], out var size) && long.TryParse(df[3], out var free))
            disk = $"Tổng {Display.Bytes(size * 1024)}, còn trống {Display.Bytes(free * 1024)}";

        return
        [
            Make("Model", First("brand") is { } brand && First("model") is { } model ? $"{brand} {model}" : First("model"), "getprop"),
            Make("Phiên bản Android", First("release"), "getprop"),
            Make("Bộ xử lý", First("soc"), "getprop"),
            Make("Số lõi", First("cores"), "/proc/cpuinfo"),
            Make("RAM", Kibibytes(First("mem")) is { } memory ? Display.Bytes(memory) : null, "/proc/meminfo"),
            Make("Màn hình", First("screen")?.Split(':').Last().Trim(), "wm size"),
            Make(StorageLabel, disk, "df /data"),
        ];
    }

    public const string StorageLabel = "Vùng dữ liệu người dùng";
}
