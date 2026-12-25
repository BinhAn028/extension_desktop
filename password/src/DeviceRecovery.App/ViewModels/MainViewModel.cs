using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceRecovery.Core;

namespace DeviceRecovery.App.ViewModels;

public enum Page { Device, Classify, Plans, Guide, Data, Erase, Result }

public abstract partial class PageViewModel(MainViewModel main) : ObservableObject
{
    public MainViewModel Main { get; } = main;
    public abstract string Title { get; }
}

/// <summary>Giữ phiên hiện tại và điều hướng. Kết thúc phiên nghĩa là bỏ hẳn đối tượng phiên này.</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly TimeProvider _clock;
    private readonly Func<Uri, Task<bool>> _openInBrowser;

    [ObservableProperty] private PageViewModel _current;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasNotice))] private string? _notice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPendingLink), nameof(PendingLinkText))] private OfficialLink? _pendingLink;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Zoom))] private int _zoomIndex;

    public MainViewModel(TimeProvider clock, Func<Uri, Task<bool>> openInBrowser)
    {
        _clock = clock;
        _openInBrowser = openInBrowser;
        _current = new DevicePage(this);
    }

    public RecoverySession? Session { get; private set; }
    public DateTimeOffset Now => _clock.GetLocalNow();
    public TimeZoneInfo TimeZone => _clock.LocalTimeZone;

    public bool HasNotice => Notice is not null;
    public IReadOnlyList<string> ZoomLevels { get; } = ["100%", "150%", "200%"];
    public double Zoom => ZoomIndex switch { 1 => 1.5, 2 => 2, _ => 1 };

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
    }

    [RelayCommand]
    private void EndSession()
    {
        Session = null;
        PendingLink = null;
        Notice = null;
        Current = new DevicePage(this);
    }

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
        switch (Current)
        {
            case PlansPage plans: plans.RefreshIfChanged(); break;
            case GuidePage guide: guide.LeaveIfNoLongerAvailable(); break;
        }
    }

    public string DeadlineText(DateTimeOffset deadline)
    {
        var left = deadline - Now;
        var remaining = left.TotalHours >= 1 ? $"{(int)left.TotalHours} giờ {left.Minutes} phút" : $"{Math.Max(0, (int)Math.Ceiling(left.TotalMinutes))} phút";
        return $"{DeadlineTime(deadline)}, còn khoảng {remaining}. Thiết bị quyết định hạn thật.";
    }

    public string DeadlineTime(DateTimeOffset deadline) => $"Hạn ước tính: {TimeZoneInfo.ConvertTime(deadline, TimeZone):HH:mm dd/MM/yyyy}";
}
