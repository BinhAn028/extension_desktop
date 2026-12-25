using System.Diagnostics;

namespace DeviceManager.Core.Android;

/// <summary>Tìm công cụ do người dùng đã cài. Không tải và không cài gì (REM-01).</summary>
public static class Tools
{
    public static string? Find(string name)
    {
        var file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(f => f.Trim('"')).Append(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk", "platform-tools"));
        // Bỏ mục tương đối trong PATH để không chạy nhầm tệp trong thư mục hiện tại.
        return folders.Where(Path.IsPathFullyQualified).Select(f => Path.Join(f, file)).FirstOrDefault(File.Exists);
    }
}

public enum ControlEnd { StoppedByUser, WindowClosed, Disconnected, FailedToStart }

/// <summary>Một phiên scrcpy do ứng dụng mở. Dừng phiên là kết thúc tiến trình; không bao giờ tự nối lại (REM-05).</summary>
public sealed class ControlSession : IDisposable
{
    private readonly Process _process;
    private readonly TaskCompletionSource<(ControlEnd, string)> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _stopping;
    private volatile string _lastError = "";

    private ControlSession(Process process, bool viewOnly)
    {
        _process = process;
        ViewOnly = viewOnly;
    }

    public bool ViewOnly { get; }

    /// <summary>Xong khi tiến trình scrcpy đã thoát thật.</summary>
    public Task<(ControlEnd End, string Error)> Ended => _ended.Task;

    /// <summary>Không ghi hình, không truyền âm thanh, không tự đồng bộ clipboard (REM-02).</summary>
    public static IReadOnlyList<string> Arguments(AndroidDevice device, bool viewOnly)
    {
        List<string> arguments = [$"--serial={device.Serial}", $"--window-title=Device Manager · {device.Name}", "--no-audio", "--no-clipboard-autosync"];
        if (viewOnly) arguments.Add("--no-control");
        return arguments;
    }

    public static ControlSession Start(string scrcpy, string adb, AndroidDevice device, bool viewOnly)
    {
        if (device.State != AndroidState.Ready) throw new InvalidOperationException("Điện thoại chưa cho phép máy tính này.");
        var info = new ProcessStartInfo(scrcpy) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in Arguments(device, viewOnly)) info.ArgumentList.Add(argument);
        info.Environment["ADB"] = adb; // Hai bản adb khác nhau sẽ tự tắt dịch vụ của nhau.

        var process = new Process { StartInfo = info };
        var session = new ControlSession(process, viewOnly);
        process.OutputDataReceived += session.Read;
        process.ErrorDataReceived += session.Read;
        process.Exited += (_, _) => _ = session.FinishAsync();
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            process.Dispose();
            throw new IOException($"Không chạy được scrcpy: {e.Message}");
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.EnableRaisingEvents = true; // Sau khi đã bắt đầu đọc, nếu không tiến trình thoát ngay sẽ được báo trước cả dòng lỗi.
        return session;
    }

    /// <summary>Tiến trình có thể thoát trước khi dòng lỗi cuối được đọc, nên đọc nốt rồi mới báo. Có hạn, vì dịch vụ adb có thể còn giữ ống dẫn.</summary>
    private async Task FinishAsync()
    {
        var end = _stopping ? ControlEnd.StoppedByUser : _process.ExitCode switch
        {
            0 => ControlEnd.WindowClosed,
            2 => ControlEnd.Disconnected,
            _ => ControlEnd.FailedToStart,
        };
        if (end == ControlEnd.FailedToStart)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            try { await _process.WaitForExitAsync(limit.Token); } catch (OperationCanceledException) { }
        }
        _ended.TrySetResult((end, _lastError));
    }

    private void Read(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is { } line && line.Contains("ERROR")) _lastError = line.Trim();
    }

    // shortcut: nếu Device Manager bị tắt đột ngột thì cửa sổ scrcpy còn lại, dùng Job Object của Windows khi cần chặn cả trường hợp đó.
    public void Stop()
    {
        if (_ended.Task.IsCompleted) return;
        _stopping = true;
        try { _process.Kill(entireProcessTree: false); } catch (InvalidOperationException) { }
    }

    public void Dispose()
    {
        Stop();
        _ended.Task.ContinueWith(_ => _process.Dispose(), TaskScheduler.Default);
    }
}

public sealed record TaskReport(string Name, bool Finished, TimeSpan Observed, int Samples, int Gaps, double? CpuMedian, double? CpuPeak,
    long? LowestAvailableMemory, long? Received, long? Sent, double? CommandDelay)
{
    public string Text =>
        $"{(Finished ? "" : "Chưa hoàn tất. ")}Thời lượng quan sát theo hai lần bấm mốc: {Observed.TotalSeconds:0.0} giây.\n" +
        (Samples == 0 ? "Không có số đo nào từ điện thoại trong khoảng này.\n"
            : $"CPU toàn máy: trung vị {Display.Percent(CpuMedian)}, đỉnh {Display.Percent(CpuPeak)}. RAM khả dụng thấp nhất: {Display.Bytes(LowestAvailableMemory)}. " +
              $"Mạng toàn máy: nhận {Display.Bytes(Received)}, gửi {Display.Bytes(Sent)}.\n" +
              $"Từ {Samples} mẫu{(Gaps > 0 ? $", có {Gaps} khoảng trống không đo được" : "")}. Một lệnh đo qua USB mất {Display.Ms(CommandDelay)}.\n") +
        "Chưa có nguồn đo thời gian xử lý bên trong ứng dụng, FPS hoặc RAM riêng của ứng dụng.";
}

/// <summary>Gom số đo điện thoại giữa hai lần người dùng bấm mốc (REM-03, REM-04).</summary>
public sealed class TaskRecorder(string name, TimeSpan startedAt)
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private readonly List<(TimeSpan Clock, AndroidSample Sample)> _samples = [];
    private int _failures;

    public string Name => name;
    public void Add(TimeSpan clock, AndroidSample sample) => _samples.Add((clock, sample));
    public void Missed() => _failures++;

    public TaskReport Finish(TimeSpan now, bool finished = true)
    {
        var pairs = _samples.Zip(_samples.Skip(1)).ToList();
        var cpu = pairs.Where(p => p.Second.Sample.CpuTotal > p.First.Sample.CpuTotal)
            .Select(p => 100.0 * (p.Second.Sample.CpuBusy!.Value - p.First.Sample.CpuBusy!.Value) / (p.Second.Sample.CpuTotal!.Value - p.First.Sample.CpuTotal!.Value)).ToList();
        var gaps = pairs.Count(p => p.Second.Clock - p.First.Clock > Interval * 3);
        return new TaskReport(name, finished, now - startedAt, _samples.Count, Math.Max(gaps, _failures > 0 ? 1 : 0), Statistics.Median(cpu), cpu.Count > 0 ? cpu.Max() : null,
            _samples.Min(s => s.Sample.AvailableMemory), Change(s => s.Received), Change(s => s.Sent),
            Statistics.Median(_samples.Select(s => s.Sample.RoundTrip.TotalMilliseconds)));

        long? Change(Func<AndroidSample, long?> value) =>
            _samples.Count < 2 ? null : value(_samples[^1].Sample) - value(_samples[0].Sample) is { } d and >= 0 ? d : null;
    }
}
