using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceManager.Core;
using DeviceManager.Core.Apps;

namespace DeviceManager.App.ViewModels;

public enum AppSort { Cpu, Memory, Disk, Name }

/// <summary>Giữ nguyên đối tượng dòng giữa các lần cập nhật để không mất lựa chọn và vị trí cuộn.</summary>
public sealed partial class AppRow(AppGroup group) : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Title), nameof(State), nameof(Cpu), nameof(Memory), nameof(Io), nameof(Spoken))] private AppGroup _group = group;

    public string Title => Group.Members.Count > 1 ? $"{Group.Name} · {Group.Members.Count} tiến trình" : $"{Group.Name} · PID {Group.Members[0].Key.Pid}";
    public string State => StateText(Group.State);
    public string Cpu => Group.Samples == 0 ? "chờ mẫu" : $"{Group.Cpu.Current:0.0}%";
    public string Memory => Display.Bytes(Group.Memory.Current);
    public string Io => Group.Samples == 0 ? "chờ mẫu" : $"{Display.Rate(Group.Read)} / {Display.Rate(Group.Write)}";
    public string Spoken => $"{Title}, {State}, CPU {Cpu}, RAM {Memory}";

    public static string StateText(ProcessState state) => state switch
    {
        ProcessState.Window => "Có cửa sổ",
        ProcessState.Background => "Chạy nền",
        ProcessState.Service => "Dịch vụ, hệ thống",
        _ => "Chưa xác định",
    };
}

public sealed partial class AppsPage : PageViewModel, IMonitorPage
{
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private string _status = "Đang lấy mẫu đầu tiên…";
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private Option<AppSort> _sort;
    [ObservableProperty] private Option<ProcessState?> _state;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Detail), nameof(Members))] private AppRow? _selected;
    [ObservableProperty] private IReadOnlyList<InstalledApp> _installed = [];
    [ObservableProperty] private string _installedText = "Chưa đọc.";

    public AppsPage(MainViewModel main) : base(main) => (_sort, _state) = (Sorts[0], States[0]);

    public override string Title => "Ứng dụng";
    public ObservableCollection<AppRow> Rows { get; } = [];
    public IReadOnlyList<Option<AppSort>> Sorts { get; } = [new("CPU trung vị", AppSort.Cpu), new("RAM", AppSort.Memory), new("Đọc và ghi", AppSort.Disk), new("Tên", AppSort.Name)];
    public IReadOnlyList<Option<ProcessState?>> States { get; } =
        [new("Mọi trạng thái", null), .. Enum.GetValues<ProcessState>().Select(s => new Option<ProcessState?>(AppRow.StateText(s), s))];

    public string? Detail => Selected?.Group is not { } g ? null :
        $"CPU: tức thời {g.Cpu.Current:0.0}%, trung vị {g.Cpu.Median:0.0}%, đỉnh {g.Cpu.Peak:0.0}% của toàn máy.\n" +
        $"RAM riêng: tức thời {Display.Bytes(g.Memory.Current)}, trung vị {Display.Bytes(g.Memory.Median)}, đỉnh {Display.Bytes(g.Memory.Peak)}.\n" +
        $"Từ {g.Samples} mẫu, tối đa 5 phút gần nhất. {(g.Path is null ? "Không đọc được đường dẫn nên chưa gộp với tiến trình khác." : g.Path)}";
    public IReadOnlyList<string> Members => Selected?.Group.Members.OrderByDescending(m => m.Memory).Select(m =>
        $"PID {m.Key.Pid} · {AppRow.StateText(m.State)} · RAM {Display.Bytes(m.Memory)} · CPU {(Session.Tracker.HistoryOf(m.Key) is { Count: > 0 } h ? $"{h[^1].Cpu:0.0}%" : "chờ mẫu")}").ToList() ?? [];

    partial void OnTextChanged(string value) => Refresh();
    partial void OnSortChanged(Option<AppSort> value) => Refresh();
    partial void OnStateChanged(Option<ProcessState?> value) => Refresh();
    [RelayCommand] private void TogglePause() => IsPaused = !IsPaused;

    public void Refresh()
    {
        var groups = Session.Tracker.Groups();
        if (groups.Count == 0) return;
        var shown = groups.Where(g => (State.Value is null || g.State == State.Value) && g.Name.Contains(Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
        var wanted = (Sort.Value switch
        {
            AppSort.Memory => shown.OrderByDescending(g => g.Memory.Current),
            AppSort.Disk => shown.OrderByDescending(g => g.Read + g.Write),
            AppSort.Name => shown.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => shown.OrderByDescending(g => g.Cpu.Median),
        }).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();

        var rows = Rows.ToDictionary(r => r.Group.Key);
        var keys = wanted.Select(g => g.Key).ToHashSet();
        for (var i = Rows.Count - 1; i >= 0; i--) if (!keys.Contains(Rows[i].Group.Key)) Rows.RemoveAt(i);
        for (var i = 0; i < wanted.Count; i++)
        {
            if (rows.TryGetValue(wanted[i].Key, out var row))
            {
                row.Group = wanted[i];
                var at = Rows.IndexOf(row);
                if (at != i) Rows.Move(at, i);
            }
            else Rows.Insert(i, new AppRow(wanted[i]));
        }
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(Members));
        Status = $"{Rows.Count} ứng dụng và tiến trình. {Pressure.Of(Session.Tracker.System).Text}";
    }

    [RelayCommand]
    public Task LoadInstalled() => Session.RunAsync("Đọc ứng dụng đã cài", async cancel =>
    {
        var apps = await Task.Run(Services.Platform.InstalledApps, cancel);
        Installed = apps ?? [];
        InstalledText = apps is null ? "Bản này chưa đọc được danh sách trên hệ điều hành đang dùng."
            : $"{apps.Count} ứng dụng. Dung lượng do bộ cài tự khai báo, có thể khác thực tế và không gồm dữ liệu người dùng. Ứng dụng từ Microsoft Store không có trong danh sách này.";
    });
}
