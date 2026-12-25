using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Apps;
using DeviceManager.Core.Optimize;

namespace DeviceManager.App.ViewModels;

public enum AppSort { Cpu, Memory, Disk, Name }

/// <summary>Giữ nguyên đối tượng dòng giữa các lần cập nhật để không mất lựa chọn và vị trí cuộn.</summary>
public sealed partial class AppRow(AppGroup group) : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Name), nameof(Extra), nameof(Title), nameof(State), nameof(Cpu), nameof(Memory), nameof(Read), nameof(Write), nameof(Spoken))] private AppGroup _group = group;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Spoken))] private AppWarning? _warning;

    public string Name => Group.FriendlyName;
    public string Extra => Group.Members.Count > 1 ? $"{Group.Members.Count} tiến trình" : $"PID {Group.Members[0].Key.Pid}";
    public string Title => $"{Name} · {Extra}";
    public string State => StateText(Group.State);
    /// <summary>Trung vị, cùng số với cách sắp xếp và cảnh báo. Số tức thời nằm ở khung chi tiết.</summary>
    public string Cpu => Group.Samples == 0 ? "chờ mẫu" : $"{Group.Cpu.Median:0.0}%";
    public string Memory => Display.Bytes(Group.Memory.Current);
    public string Read => Group.Samples == 0 ? "chờ mẫu" : Display.Rate(Group.Read);
    public string Write => Group.Samples == 0 ? "chờ mẫu" : Display.Rate(Group.Write);
    public string Spoken => $"{Title}, {(Warning is { } w ? $"cảnh báo {w.Label}, " : "")}{State}, CPU {Cpu}, RAM {Memory}";
    public override string ToString() => Spoken;

    public static string StateText(ProcessState state) => state switch
    {
        ProcessState.Window => "Có cửa sổ",
        ProcessState.Background => "Chạy nền",
        ProcessState.Service => "Dịch vụ, hệ thống",
        _ => "Chưa xác định",
    };
}

public sealed record StatLine(string Label, string Now, string Median, string Peak);

public sealed partial class AppsPage : PageViewModel, IMonitorPage
{
    public const int RunningTab = 0, InstalledTab = 1, StartupTab = 2;
    private const int MaxListed = 3;
    private Dictionary<string, AppRow> _known = [];

    [ObservableProperty] private int _tab;
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private string _status = "Đang lấy mẫu đầu tiên…";
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private Option<AppSort> _sort;
    [ObservableProperty] private Option<ProcessState?> _state;
    [ObservableProperty] private bool _onlyWarnings;
    [ObservableProperty] private bool _hasWarnings;
    [ObservableProperty] private bool _isOverloaded;
    [ObservableProperty] private string _headline = "";
    [ObservableProperty] private string _numbers = "";
    [ObservableProperty] private string? _moreWarnings;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Stats), nameof(Source), nameof(Hint), nameof(Members), nameof(KeepReason)), NotifyCanExecuteChangedFor(nameof(CloseAppCommand), nameof(ShowInFolderCommand))] private AppRow? _selected;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShownInstalled))] private IReadOnlyList<InstalledApp> _installed = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShownInstalled))] private string _installedFilter = "";
    [ObservableProperty] private string _installedText = "Chưa đọc.";
    [ObservableProperty] private IReadOnlyList<StartupItem> _startup = [];
    [ObservableProperty] private string _startupText = "Chưa đọc.";

    public AppsPage(MainViewModel main) : base(main) => (_sort, _state) = (Sorts[0], States[0]);

    public override string Title => "Ứng dụng";
    public ObservableCollection<AppRow> Rows { get; } = [];
    /// <summary>Các ứng dụng nặng nhất đang bị cảnh báo, không phụ thuộc bộ lọc của bảng.</summary>
    public ObservableCollection<AppRow> Warned { get; } = [];
    public IReadOnlyList<Option<AppSort>> Sorts { get; } = [new("CPU trung vị", AppSort.Cpu), new("RAM", AppSort.Memory), new("Đọc và ghi", AppSort.Disk), new("Tên", AppSort.Name)];
    public IReadOnlyList<Option<ProcessState?>> States { get; } =
        [new("Mọi trạng thái", null), .. Enum.GetValues<ProcessState>().Select(s => new Option<ProcessState?>(AppRow.StateText(s), s))];

    public IReadOnlyList<StatLine> Stats => Selected?.Group is not { } g ? [] :
    [
        new("CPU toàn máy", $"{g.Cpu.Current:0.0}%", $"{g.Cpu.Median:0.0}%", $"{g.Cpu.Peak:0.0}%"),
        new("RAM riêng", Display.Bytes(g.Memory.Current), Display.Bytes(g.Memory.Median), Display.Bytes(g.Memory.Peak)),
    ];
    public string? Source => Selected is not { Group: var g } row ? null :
        $"{row.State}. Đọc {row.Read}, ghi {row.Write}. Từ {g.Samples} mẫu, tối đa 5 phút gần nhất.\n{g.Path ?? "Không đọc được đường dẫn nên chưa gộp với tiến trình khác."}";
    public string? Hint => Selected?.Group.IsVirtualMachine == true ? "Nếu là WSL hoặc Docker và bạn không dùng nữa: lưu việc bên trong, rồi chạy lệnh wsl --shutdown để lấy lại RAM." : null;
    public IReadOnlyList<string> Members => Selected?.Group.Members.OrderByDescending(m => m.Memory).Select(m =>
        $"PID {m.Key.Pid} · {AppRow.StateText(m.State)} · RAM {Display.Bytes(m.Memory)} · CPU {(Session.Tracker.HistoryOf(m.Key) is { Count: > 0 } h ? $"{h[^1].Cpu:0.0}%" : "chờ mẫu")}").ToList() ?? [];

    public string? KeepReason => Selected is { } row ? SuggestionRules.KeepReason(row.Group, Services.Platform.ProtectedReason) : null;
    public IReadOnlyList<InstalledApp> ShownInstalled => InstalledFilter.Trim() is { Length: > 0 } text
        ? [.. Installed.Where(a => $"{a.Name} {a.Publisher}".Contains(text, StringComparison.CurrentCultureIgnoreCase))] : Installed;

    /// <summary>Đọc lại mục khởi động mỗi lần mở trang, vì người dùng tắt chúng ở ngoài ứng dụng.</summary>
    public override void Opened()
    {
        if (Installed.Count == 0) _ = LoadInstalled();
        _ = LoadStartup();
    }

    partial void OnTextChanged(string value) => Refresh();
    partial void OnSortChanged(Option<AppSort> value) => Refresh();
    partial void OnStateChanged(Option<ProcessState?> value) => Refresh();
    partial void OnOnlyWarningsChanged(bool value) => Refresh();
    [RelayCommand] private void TogglePause() => IsPaused = !IsPaused;
    [RelayCommand] private void Deselect() => Selected = null;
    [RelayCommand] private void OpenSuggestions() => Main.Go(Page.Suggestions);

    /// <summary>Chọn dòng của một cảnh báo. Bộ lọc đang giấu dòng đó thì bỏ lọc.</summary>
    [RelayCommand]
    private void Show(AppRow row)
    {
        if (!Rows.Contains(row)) (Text, State) = ("", States[0]);
        Selected = Rows.Contains(row) ? row : null;
    }

    public void Refresh()
    {
        var groups = Session.Tracker.Groups();
        if (groups.Count == 0) return;
        var system = Session.Tracker.System;
        var pressure = Pressure.Of(system);
        var total = system.Count > 0 ? system[^1].TotalMemory : 0;
        _known = groups.ToDictionary(g => g.Key, g =>
        {
            var row = _known.GetValueOrDefault(g.Key) ?? new AppRow(g);
            (row.Group, row.Warning) = (g, AppWarning.Of(g, pressure, total));
            return row;
        });

        var shown = _known.Values.Where(r => (!OnlyWarnings || r.Warning is not null) && (State.Value is null || r.Group.State == State.Value) &&
            $"{r.Name} {r.Group.Name}".Contains(Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
        Sync(Rows, [.. (Sort.Value switch
        {
            AppSort.Memory => shown.OrderByDescending(r => r.Group.Memory.Current),
            AppSort.Disk => shown.OrderByDescending(r => r.Group.Read + r.Group.Write),
            AppSort.Name => shown.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => shown.OrderByDescending(r => r.Group.Cpu.Median),
        }).ThenBy(r => r.Group.Key, StringComparer.Ordinal)]);

        var warned = _known.Values.Where(r => r.Warning is not null).OrderByDescending(r => r.Warning!.Weight).ThenBy(r => r.Group.Key, StringComparer.Ordinal).ToList();
        Sync(Warned, [.. warned.Take(MaxListed)]);
        IsOverloaded = pressure.Cpu || pressure.Memory;
        HasWarnings = IsOverloaded || warned.Count > 0;
        Headline = IsOverloaded || warned.Count == 0 ? pressure.Verdict : $"{warned.Count} ứng dụng dùng nhiều CPU hoặc RAM. {pressure.Verdict}";
        Numbers = IsOverloaded ? pressure.Numbers : "";
        MoreWarnings = warned.Count > MaxListed ? $"Và {warned.Count - MaxListed} ứng dụng khác. Bật Chỉ cảnh báo để xem hết." : null;

        OnPropertyChanged(nameof(Stats));
        OnPropertyChanged(nameof(Source));
        OnPropertyChanged(nameof(Members));
        OnPropertyChanged(nameof(KeepReason));
        CloseAppCommand.NotifyCanExecuteChanged();
        var count = Rows.Count == _known.Count ? $"{Rows.Count} ứng dụng và tiến trình." : $"{Rows.Count} trong {_known.Count} ứng dụng và tiến trình.";
        Status = HasWarnings ? count : $"{count} {pressure.Verdict}";
    }

    /// <summary>Đưa danh sách về đúng nội dung và thứ tự mà không dựng lại các dòng còn giữ.</summary>
    private static void Sync(ObservableCollection<AppRow> rows, IReadOnlyList<AppRow> wanted)
    {
        var keep = wanted.ToHashSet();
        for (var i = rows.Count - 1; i >= 0; i--) if (!keep.Contains(rows[i])) rows.RemoveAt(i);
        for (var i = 0; i < wanted.Count; i++)
        {
            var at = rows.IndexOf(wanted[i]);
            if (at < 0) rows.Insert(i, wanted[i]);
            else if (at != i) rows.Move(at, i);
        }
    }

    private bool CanClose => Selected is not null && KeepReason is null;

    /// <summary>Mở bản xem trước ở trang Đề xuất. Chưa gửi yêu cầu đóng cho đến khi người dùng xác nhận ở đó.</summary>
    [RelayCommand(CanExecute = nameof(CanClose))]
    public void CloseApp()
    {
        var chosen = SuggestionRules.Close(Selected!.Group);
        Main.Go(Page.Suggestions);
        ((SuggestionsPage)Main.Current).ShowPreview([chosen]);
    }

    private bool HasPath => Selected?.Group.Path is not null;

    [RelayCommand(CanExecute = nameof(HasPath))]
    private Task ShowInFolder() => Session.RunAsync("Mở vị trí", _ =>
    {
        Services.Platform.ShowInFolder(Selected!.Group.Path!);
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task OpenSettings(string uri) => Session.RunAsync("Mở cài đặt", _ =>
    {
        Services.Platform.OpenSettings(uri);
        return Task.CompletedTask;
    });

    [RelayCommand]
    public Task LoadStartup() => Session.RunAsync("Đọc mục khởi động", async cancel =>
    {
        var items = await Task.Run(Services.Platform.StartupItems, cancel);
        Startup = items ?? [];
        StartupText = items is null ? "Bản này chưa đọc được trên hệ điều hành đang dùng."
            : $"{items.Count(i => i.Enabled)} mục đang bật, {items.Count(i => !i.Enabled)} mục đã tắt. Đọc lúc {DateTime.Now:HH:mm:ss}.";
    });

    [RelayCommand]
    public Task LoadInstalled() => Session.RunAsync("Đọc ứng dụng đã cài", async cancel =>
    {
        var apps = await Task.Run(Services.Platform.InstalledApps, cancel);
        Installed = apps ?? [];
        InstalledText = apps is null ? "Bản này chưa đọc được danh sách trên hệ điều hành đang dùng."
            : $"{apps.Count} ứng dụng. Dung lượng do bộ cài tự khai báo, có thể khác thực tế và không gồm dữ liệu người dùng. Ứng dụng từ Microsoft Store không có trong danh sách này.";
    });
}
