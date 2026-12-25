using System.Collections.ObjectModel;
using DeviceManager.Core.Android;
using DeviceManager.Core.Apple;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Network;
using DeviceManager.Core.Optimize;
using DeviceManager.Core.Storage;

namespace DeviceManager.App.ViewModels;

/// <summary>Không có cả <paramref name="Android"/> và <paramref name="Apple"/> thì đó là máy đang chạy ứng dụng.</summary>
public sealed record DeviceTarget(string Name, AndroidDevice? Android = null, AppleDevice? Apple = null)
{
    public bool IsLocal => Android is null && Apple is null;
    public string? Id => Android?.Serial ?? Apple?.Udid;
    public string Title => IsLocal ? "Máy này" : Name;
    /// <summary>Hệ điều hành của máy này, bỏ số bản dựng cho ngắn; tên đầy đủ có ở chú thích và trang Phần cứng.</summary>
    public string System => IsLocal ? Name.Replace("Máy này · ", "").Split(" (")[0] : Apple?.Kind ?? "Điện thoại Android";
    public string Detail => $"{Connection} · {Permission}";
    public bool NeedsAttention => Android is { State: not AndroidState.Ready } || Apple is { State: not AppleState.Ready };
    public string Connection => Apple is not null ? "USB (Apple)" : Android switch { null => "Tại máy", { IsUsb: true } => "USB (adb)", _ => "Mạng (adb)" };
    public string Permission => (Android?.State, Apple?.State) switch
    {
        (null, null) => "Quyền người dùng thường",
        (AndroidState.Ready, _) => "Đã cho phép gỡ lỗi USB",
        (AndroidState.Unauthorized, _) => "Chưa cho phép trên điện thoại",
        (_, AppleState.Ready) => "Đã tin cậy máy tính này",
        (_, AppleState.NotTrusted) => "Chưa tin cậy máy tính này",
        (_, AppleState.Locked) => "Thiết bị đang khóa",
        _ => "Mất kết nối",
    };
    public bool IsOffline => Android is { State: AndroidState.Offline } || Apple is { State: AppleState.Offline };
    /// <summary>Việc cần làm để đọc được thiết bị; null khi đã sẵn sàng.</summary>
    public string? Fix => !NeedsAttention ? null : Android is not null
        ? "Mở khóa điện thoại, chấp nhận hộp thoại “Cho phép gỡ lỗi USB” rồi bấm Tìm điện thoại, máy tính bảng. Device Manager không tự bật quyền này."
        : Apple!.State == AppleState.NotTrusted
            ? $"Mở khóa {Apple.Kind}, chạm Tin cậy và nhập mật mã khi được hỏi. Nếu không thấy câu hỏi, mở ứng dụng Apple Devices hoặc iTunes một lần. Sau đó bấm Tìm điện thoại, máy tính bảng."
            : $"Mở khóa {Apple.Kind}, kiểm tra cáp rồi bấm Tìm điện thoại, máy tính bảng.";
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
    /// <summary>Các nơi hay đầy, đo khi mở trang Đề xuất lần đầu.</summary>
    public IReadOnlyList<PlaceUsage>? Places { get; set; }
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
        // Lỗi nào lọt qua đây cũng làm tắt cả ứng dụng, nên không chỉ bắt vài loại biết trước.
        catch (Exception e) when (e is not OutOfMemoryException)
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
