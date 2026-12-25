using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core.Android;

namespace DeviceManager.App.ViewModels;

public sealed record PairInfo(string Pair, string Status, string Detail);

public sealed partial class ControlPage : PageViewModel
{
    private static TimeSpan Now => Stopwatch.GetElapsedTime(0);
    private TaskRecorder? _recorder;

    [ObservableProperty] private string? _scrcpyPath;
    [ObservableProperty] private bool _viewOnly;
    [ObservableProperty] private string _status = "Chưa mở phiên.";
    [ObservableProperty] private string _taskName = "Mở ứng dụng rồi cuộn danh sách";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(BeginTaskCommand), nameof(FinishTaskCommand))] private bool _isRecording;
    [ObservableProperty] private string _recordingText = "";

    public ControlPage(MainViewModel main) : base(main) => _scrcpyPath = main.Services.FindTool("scrcpy");

    public override string Title => "Điều khiển";
    public bool IsAndroid => Session.Device.Android is not null;
    public string PairText => IsAndroid ? $"Máy này → {Session.Device.Name}. {Session.Device.Connection}. {Session.Device.Permission}."
        : Session.Device.Apple is { } apple ? $"Windows không điều khiển được {apple.Kind}. Hãy thao tác trực tiếp trên máy; dung lượng và pin xem ở trang Tổng quan."
        : "Thiết bị đang chọn là chính máy này nên không cần điều khiển từ xa. Để điều khiển điện thoại Android, cắm cáp USB, bấm Tìm điện thoại, máy tính bảng rồi chọn điện thoại ở nút thiết bị góc trên bên trái.";
    public string ToolText => (ScrcpyPath, Main.AdbPath) switch
    {
        (null, null) => "Chưa thấy scrcpy và adb. Hãy tự tải scrcpy từ trang chính thức github.com/Genymobile/scrcpy (đã kèm adb), giải nén rồi chọn tệp bên dưới. Device Manager không tự tải hoặc cài.",
        (null, _) => "Chưa thấy scrcpy. Hãy tự tải từ trang chính thức github.com/Genymobile/scrcpy rồi chọn tệp bên dưới. Không có scrcpy vẫn đo được số liệu qua adb.",
        (_, null) => "Chưa thấy adb. Bản scrcpy cho Windows có sẵn adb.exe trong cùng thư mục, hãy chọn tệp đó.",
        _ => $"scrcpy: {ScrcpyPath}\nadb: {Main.AdbPath}",
    };
    public ObservableCollection<TaskReport> Reports { get; } = [];
    public IReadOnlyList<PairInfo> Pairs { get; } =
    [
        new("Windows → Android qua USB", "Thử nghiệm", "Qua scrcpy do bạn tự cài. Chưa kiểm chứng trên điện thoại thật."),
        new("Windows → iPhone, iPad", "Chỉ đọc số liệu", "Đọc dung lượng, pin và phiên bản qua USB. Windows không điều khiển được màn hình. Chưa kiểm chứng trên thiết bị thật."),
        new("Mac → iPhone", "Chưa có trong bản này", "Trên Mac phù hợp, dùng ứng dụng Phản chiếu iPhone của Apple."),
        new("Windows → Windows", "Chưa có trong bản này", "Có thể tự mở Quick Assist khi hai bên đồng ý."),
    ];

    [RelayCommand]
    private async Task ChooseScrcpy()
    {
        if (await Services.PickProgram("scrcpy") is not { } path) return;
        ScrcpyPath = path;
        // Bản phát hành cho Windows đặt adb cạnh scrcpy.
        var adb = Path.Join(Path.GetDirectoryName(path), OperatingSystem.IsWindows() ? "adb.exe" : "adb");
        if (Main.AdbPath is null && File.Exists(adb)) Main.AdbPath = adb;
        ToolsChanged();
    }

    [RelayCommand]
    private async Task ChooseAdb()
    {
        if (await Services.PickProgram("adb") is not { } path) return;
        Main.AdbPath = path;
        ToolsChanged();
    }

    private void ToolsChanged()
    {
        OnPropertyChanged(nameof(ToolText));
        SessionChanged();
        BeginTaskCommand.NotifyCanExecuteChanged();
    }

    private void SessionChanged()
    {
        StartCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        Main.ActivityChanged();
    }

    private bool CanStart => Session is { Control: null, Device.Android.State: AndroidState.Ready } && ScrcpyPath is not null && Main.AdbPath is not null;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task Start()
    {
        ControlSession control;
        try
        {
            control = ControlSession.Start(ScrcpyPath!, Main.AdbPath!, Session.Device.Android!, ViewOnly);
        }
        catch (IOException e)
        {
            Status = e.Message;
            return;
        }
        Session.Control = control;
        Status = ViewOnly ? "Đang mở ở chế độ chỉ xem. Chuột và bàn phím không được gửi sang điện thoại."
            : "Đang mở cửa sổ điều khiển. Hãy thử chạm một mục để tự xác nhận điện thoại nhận thao tác; một số máy cần bật thêm quyền điều khiển trong Tùy chọn nhà phát triển.";
        SessionChanged();

        var (end, error) = await control.Ended;
        control.Dispose();
        Session.Control = null;
        if (Session.Ended) return;
        Status = end switch
        {
            ControlEnd.StoppedByUser => "Đã dừng phiên. Tiến trình điều khiển đã thoát.",
            ControlEnd.WindowClosed => "Cửa sổ điều khiển đã đóng, phiên đã kết thúc.",
            ControlEnd.Disconnected => "Mất kết nối với điện thoại, phiên đã kết thúc. Ứng dụng không tự nối lại.",
            _ => $"scrcpy đã thoát do lỗi. {error}",
        };
        if (end == ControlEnd.Disconnected) Finish(finished: false);
        SessionChanged();
    }

    private bool CanStop => Session.Control is not null;
    [RelayCommand(CanExecute = nameof(CanStop))] private void Stop() => Session.Control?.Stop();

    private bool CanBegin => !IsRecording && Session.Device.Android?.State == AndroidState.Ready && Main.AdbPath is not null;

    [RelayCommand(CanExecute = nameof(CanBegin))]
    public async Task BeginTask()
    {
        _recorder = new TaskRecorder(string.IsNullOrWhiteSpace(TaskName) ? "Tác vụ" : TaskName.Trim(), Now);
        IsRecording = true;
        RecordingText = "Đang đo. Hãy thao tác trên điện thoại rồi bấm Kết thúc đo.";
        await SampleAsync();
    }

    [RelayCommand(CanExecute = nameof(IsRecording))]
    public void FinishTask() => Finish(finished: true);

    private void Finish(bool finished)
    {
        if (_recorder is null) return;
        Reports.Insert(0, _recorder.Finish(Now, finished));
        _recorder = null;
        IsRecording = false;
        RecordingText = "";
    }

    public async Task SampleAsync()
    {
        if (_recorder is not { } recorder || Main.AdbPath is not { } adb || Session.Device.Android is not { } phone) return;
        try
        {
            var sample = await new Adb(adb).SampleAsync(phone.Serial, CancellationToken.None);
            if (Session.Ended) return;
            Session.LastSample = sample;
            recorder.Add(Now, sample);
            if (sample.ThermalStatus >= 3) Main.Notice = $"Điện thoại báo mức nhiệt: {AndroidSample.ThermalText(sample.ThermalStatus.Value)}. Nên dừng và để máy nguội.";
        }
        catch (IOException e)
        {
            recorder.Missed();
            if (recorder == _recorder) RecordingText = $"Đang đo, nhưng lần đọc vừa rồi lỗi: {e.Message}";
        }
    }
}
