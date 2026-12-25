using System.Collections.ObjectModel;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Network;
using DeviceManager.Core.Storage;

namespace DeviceManager.App.ViewModels;

/// <param name="Android">Null với máy đang chạy ứng dụng.</param>
public sealed record DeviceTarget(string Name, AndroidDevice? Android = null)
{
    public bool IsLocal => Android is null;
    public string Title => IsLocal ? "Máy này" : Name;
    /// <summary>Hệ điều hành của máy này, bỏ số bản dựng cho ngắn; tên đầy đủ có ở chú thích và trang Phần cứng.</summary>
    public string System => IsLocal ? Name.Replace("Máy này · ", "").Split(" (")[0] : "Điện thoại Android";
    public string Detail => $"{Connection} · {Permission}";
    public bool NeedsAttention => Android is { State: not AndroidState.Ready };
    public string Connection => Android switch { null => "Tại máy", { IsUsb: true } => "USB (adb)", _ => "Mạng (adb)" };
    public string Permission => Android?.State switch
    {
        null => "Quyền người dùng thường",
        AndroidState.Ready => "Đã cho phép gỡ lỗi USB",
        AndroidState.Unauthorized => "Chưa cho phép trên điện thoại",
        _ => "Mất kết nối",
    };
    public override string ToString() => Name;
}

/// <summary>
/// Toàn bộ dữ liệu của một thiết bị, chỉ nằm trong RAM. Đổi thiết bị là bỏ hẳn đối tượng này,
/// nên kết quả đến muộn không thể rơi vào thiết bị mới (CTL-05, AC-10, AC-16).
/// </summary>
public sealed class DeviceSession(DeviceTarget device, Action<string> notify)
{
    private readonly Dictionary<string, CancellationTokenSource> _operations = [];

    public DeviceTarget Device { get; } = device;
    public bool Ended { get; private set; }
    public ObservableCollection<string> Running { get; } = [];

    public ScanResult? Scan { get; set; }
    public ProcessTracker Tracker { get; } = new();
    public NetworkReport? Network { get; set; }
    public AndroidSample? LastSample { get; set; }
    public HashSet<string> PickedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> MovedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Dismissed { get; } = [];
    public ControlSession? Control { get; set; }

    /// <summary>Chạy một tác vụ có thể dừng. Cùng một tên thì không chạy chồng.</summary>
    public async Task RunAsync(string name, Func<CancellationToken, Task> work)
    {
        if (Ended || _operations.ContainsKey(name)) return;
        using var cancel = _operations[name] = new CancellationTokenSource();
        Running.Add(name);
        try
        {
            await work(cancel.Token);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            if (!Ended) notify($"{name}: {e.Message}");
        }
        finally
        {
            _operations.Remove(name);
            Running.Remove(name);
        }
    }

    public void Stop()
    {
        foreach (var operation in _operations.Values.ToList()) operation.Cancel();
        Control?.Stop();
    }

    public void End()
    {
        Ended = true;
        Stop();
        Control?.Dispose();
    }
}
