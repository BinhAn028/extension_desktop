using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceRecovery.Core;

namespace DeviceRecovery.App.ViewModels;

public enum Page { Device, Classify, Plans, Guide, Data, Erase, Result }

public abstract partial class PageViewModel(MainViewModel main) : ObservableObject
{
    public MainViewModel Main { get; } = main;
    public abstract string Title { get; }

    /// <summary>Mục được chọn trong menu khi trang này mở.</summary>
    public abstract Page Section { get; }
}

/// <param name="Group">Tên nhóm, chỉ có ở mục đầu nhóm.</param>
public sealed partial class NavigationItem(Page page, string title, string? group = null, bool first = false, bool last = false) : ObservableObject
{
    /// <summary>Dòng dưới tên mục: điều đã biết trong phiên, nếu chưa có thì nói cần làm gì trước.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Hint))] private string _info = "";
    [ObservableProperty] private bool _isAvailable;

    public Page Page => page;
    public string Title => title;
    public string? Group => group;
    public bool IsFirst => first;
    public bool IsLast => last;
    public int Number { get; init; }
    public string Hint => $"{title}: {Info}  Ctrl+{Number}";
}

/// <summary>Giữ phiên hiện tại và điều hướng. Kết thúc phiên nghĩa là bỏ hẳn đối tượng phiên này.</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly TimeProvider _clock;
    private readonly Func<Uri, Task<bool>> _openInBrowser;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Navigation))] private PageViewModel _current;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasNotice))] private string? _notice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPendingLink), nameof(PendingLinkText))] private OfficialLink? _pendingLink;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Zoom))] private int _zoomIndex;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Theme))] private int _themeIndex;
    [ObservableProperty] private bool _isMenuCollapsed;

    public MainViewModel(TimeProvider clock, Func<Uri, Task<bool>> openInBrowser)
    {
        _clock = clock;
        _openInBrowser = openInBrowser;
        _current = new DevicePage(this);
        SessionChanged();
    }

    public RecoverySession? Session { get; private set; }
    public DateTimeOffset Now => _clock.GetLocalNow();
    public TimeZoneInfo TimeZone => _clock.LocalTimeZone;

    public bool HasNotice => Notice is not null;
    public IReadOnlyList<string> ZoomLevels { get; } = ["100%", "150%", "200%"];
    public double Zoom => ZoomIndex switch { 1 => 1.5, 2 => 2, _ => 1 };
    /// <summary>Không lưu ra đĩa (NFR-01), nên mở lại ứng dụng sẽ theo hệ thống.</summary>
    public IReadOnlyList<string> Themes { get; } = ["Theo hệ thống", "Sáng", "Tối"];
    public ThemeVariant Theme => ThemeIndex switch { 1 => ThemeVariant.Light, 2 => ThemeVariant.Dark, _ => ThemeVariant.Default };

    /// <summary>Hướng dẫn thuộc về Phương án, còn nhánh xóa máy thuộc về Kiểm tra dữ liệu và không có mục riêng (FR-08).</summary>
    public IReadOnlyList<NavigationItem> Pages { get; } =
    [
        new(Page.Device, "Chọn thiết bị", "Khai báo", first: true) { Number = 1 },
        new(Page.Classify, "Xác định loại khóa", last: true) { Number = 2 },
        new(Page.Plans, "Phương án", first: true, last: true) { Number = 3 },
        new(Page.Data, "Kiểm tra dữ liệu", "Dữ liệu và kết quả", first: true) { Number = 4 },
        new(Page.Result, "Kết quả", last: true) { Number = 5 },
    ];

    public NavigationItem Navigation
    {
        get => Pages.First(p => p.Page == Current.Section);
        set
        {
            if (value is { IsAvailable: true } && value != Navigation) Go(value.Page);
            else OnPropertyChanged(); // Danh sách báo null hoặc mục chưa mở được: giữ mục đang chọn.
        }
    }

    // Thanh trên
    public bool HasSession => Session is not null;
    public bool IsComputer => Session?.Platform is Platform.Windows or Platform.Mac;
    public string DeviceName => Session?.Platform switch
    {
        null => "Chưa chọn thiết bị",
        Platform.IPhone => "iPhone",
        Platform.Android => "Android",
        Platform.Windows => "Windows",
        _ => "Mac",
    };
    public string Mode => Session is null ? "" : Session.KeepDataOnly ? "Chỉ xem cách giữ dữ liệu" : "Có thể xem cách xóa máy";
    public string? TimeLimit { get; private set; }
    public bool HasTimeLimit => TimeLimit is not null;
    /// <summary>Khi cửa sổ hẹp chỉ còn một dòng, thời hạn quan trọng hơn chế độ.</summary>
    public string ShortStatus => TimeLimit ?? Mode;

    public bool HasPendingLink => PendingLink is not null;
    public string PendingLinkText => PendingLink is null ? "" :
        $"Cảnh báo: trang {PendingLink.Domain} có nhắc đến việc đặt lại máy, thao tác này có thể xóa dữ liệu. Chỉ làm theo phần nói về bước hiện tại.";

    /// <summary>Đổi thiết bị luôn tạo phiên mới, không mang theo thông tin hoặc xác nhận cũ.</summary>
    public void StartSession(Platform platform)
    {
        if (Session?.Platform == platform) return;
        var replaced = Session is not null;
        Session = new RecoverySession(platform);
        PendingLink = null;
        Notice = replaced ? "Đã bắt đầu phiên mới. Thông tin của máy trước đã được xóa." : null;
        SessionChanged();
    }

    /// <summary>Gọi sau mỗi thay đổi trong phiên để thanh trên và menu nói đúng điều đang có.</summary>
    public void SessionChanged()
    {
        foreach (var item in Pages) item.IsAvailable = item.Page == Page.Device || HasSession;
        if (Session is { } session)
        {
            var plan = Planner.Build(session, Now);
            var asked = Questions.All.Where(q => !Questions.IsDeviceSetup(q.Id) && q.Applies(session)).ToList();
            var usable = plan.Active.Count(p => !p.Paused);
            TimeLimit = !plan.HasTimeLimit ? null : plan.Deadline is { } deadline ? $"Còn khoảng {Remaining(deadline)}" : "72 giờ sau khi đổi mã";
            SetInfo(Page.Device, DeviceName);
            SetInfo(Page.Classify, $"Đã trả lời {asked.Count(q => session.HasAnswer(q.Id))}/{asked.Count} câu");
            SetInfo(Page.Plans, usable > 0 ? $"{usable} cách xem được" : "Chưa có cách phù hợp");
            SetInfo(Page.Data, session.NoImportantData ? "Không có gì cần giữ" : session.DataItems.Count > 0 ? $"Đã chọn {session.DataItems.Count} loại" : "Chưa chọn dữ liệu cần giữ");
            SetInfo(Page.Result, Outcomes.Title(Outcomes.Classify(session.Result)));
        }
        else
        {
            TimeLimit = null;
            foreach (var item in Pages) item.Info = item.Page == Page.Device ? "Máy nào đang bị khóa?" : "Cần chọn thiết bị trước";
        }
        foreach (var name in new[] { nameof(HasSession), nameof(IsComputer), nameof(DeviceName), nameof(Mode), nameof(TimeLimit), nameof(HasTimeLimit), nameof(ShortStatus) }) OnPropertyChanged(name);
        EndSessionCommand.NotifyCanExecuteChanged();

        void SetInfo(Page page, string text) => Pages.First(p => p.Page == page).Info = text;
    }

    [RelayCommand(CanExecute = nameof(HasSession))]
    private void EndSession()
    {
        Session = null;
        PendingLink = null;
        Notice = null;
        Current = new DevicePage(this);
        SessionChanged();
    }

    [RelayCommand] private void ToggleMenu() => IsMenuCollapsed = !IsMenuCollapsed;
    [RelayCommand] private void CloseNotice() => Notice = null;

    [RelayCommand]
    public void Go(Page page)
    {
        Notice = null;
        PendingLink = null;
        Current = Session is null ? new DevicePage(this) : page switch
        {
            Page.Classify => new ClassifyPage(this, Session),
            Page.Plans => new PlansPage(this, Session),
            Page.Data => new DataPage(this, Session),
            Page.Erase => new ErasePage(this, Session),
            Page.Result => new ResultPage(this, Session),
            _ => new DevicePage(this),
        };
        SessionChanged();
    }

    public void Go(Page page, string notice)
    {
        Go(page);
        Notice = notice;
    }

    public void OpenGuide(string ruleId)
    {
        if (Session is null) return;
        var proposal = Planner.Build(Session, Now).Active.FirstOrDefault(p => p.Rule.Id == ruleId);
        if (proposal is null || proposal.Paused)
        {
            Go(Page.Plans, "Phương án này hiện không dùng được. Danh sách đã được cập nhật.");
            return;
        }
        Notice = null;
        PendingLink = null;
        Current = new GuidePage(this, Session, proposal);
    }

    /// <summary>Mọi liên kết đều đi qua đây, và địa chỉ chỉ lấy được từ <see cref="LinkGate"/>.</summary>
    [RelayCommand]
    private async Task OpenLink(string linkId)
    {
        if (Links.Find(linkId) is { Kind: LinkKind.MentionsReset } link)
        {
            PendingLink = link;
            return;
        }
        await Launch(linkId);
    }

    [RelayCommand]
    private async Task ConfirmPendingLink()
    {
        if (PendingLink is not { } link) return;
        PendingLink = null;
        await Launch(link.Id);
    }

    [RelayCommand]
    private void CancelPendingLink() => PendingLink = null;

    [RelayCommand]
    private Task OpenSupport() => Session is null ? Task.CompletedTask : Launch(Links.SupportFor(Session));

    private async Task Launch(string linkId)
    {
        if (Session is not { } session) return;
        var decision = LinkGate.Request(session, linkId, Now);
        if (!decision.Allowed)
        {
            Notice = decision.Message;
            return;
        }

        bool opened;
        try { opened = await _openInBrowser(decision.Uri!); }
        catch (Exception) { opened = false; } // Không hiện chi tiết lỗi: có thể chứa đường dẫn cá nhân (NFR-02).

        // Kết quả về muộn của phiên đã kết thúc thì bỏ qua (FR-14).
        if (!ReferenceEquals(session, Session)) return;
        Notice = opened
            ? $"Đã mở {decision.Uri!.Host} trong trình duyệt. Làm xong, bạn hãy tự xác nhận kết quả ở đây."
            : "Không mở được trình duyệt. Bạn vẫn đọc được hướng dẫn trong ứng dụng. Bước cần Internet có thể làm sau.";
    }

    /// <summary>Gọi định kỳ để phương án hết hạn 72 giờ không còn hiện như đang dùng được.</summary>
    public void Tick()
    {
        SessionChanged();
        switch (Current)
        {
            case PlansPage plans: plans.RefreshIfChanged(); break;
            case GuidePage guide: guide.LeaveIfNoLongerAvailable(); break;
        }
    }

    public string DeadlineText(DateTimeOffset deadline) =>
        $"{DeadlineTime(deadline)}, còn khoảng {Remaining(deadline)}. Thiết bị quyết định hạn thật.";

    private string Remaining(DateTimeOffset deadline)
    {
        var left = deadline - Now;
        return left.TotalHours >= 1 ? $"{(int)left.TotalHours} giờ {left.Minutes} phút" : $"{Math.Max(0, (int)Math.Ceiling(left.TotalMinutes))} phút";
    }

    public string DeadlineTime(DateTimeOffset deadline) => $"Hạn ước tính: {TimeZoneInfo.ConvertTime(deadline, TimeZone):HH:mm dd/MM/yyyy}";
}
