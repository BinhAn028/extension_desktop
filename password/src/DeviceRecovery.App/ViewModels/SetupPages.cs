using CommunityToolkit.Mvvm.ComponentModel;
using DeviceRecovery.Core;

namespace DeviceRecovery.App.ViewModels;

/// <summary>Màn hình 01.</summary>
public sealed partial class DevicePage : PageViewModel
{
    [ObservableProperty] private QuestionList? _questions;

    public DevicePage(MainViewModel main) : base(main)
    {
        Platforms = new ChoiceGroup("Thiết bị nào đang bị khóa?", null,
        [
            Choice(Platform.IPhone, "iPhone"),
            Choice(Platform.Android, "Điện thoại hoặc máy tính bảng Android"),
            Choice(Platform.Windows, "Máy tính Windows 10 hoặc 11"),
            Choice(Platform.Mac, "Máy Mac"),
        ]);
        Load();
    }

    public override string Title => "Chọn thiết bị";
    public override Page Section => Page.Device;
    public ChoiceGroup Platforms { get; }
    public bool HasSession => Main.Session is not null;

    public bool KeepDataOnly
    {
        get => Main.Session?.KeepDataOnly ?? true;
        set { Main.Session?.SetKeepDataOnly(value); OnPropertyChanged(); Main.SessionChanged(); }
    }

    private ChoiceOption Choice(Platform platform, string label) => new(label, nameof(Platform),
        () => Main.Session?.Platform == platform,
        () => { Main.StartSession(platform); Load(); });

    private void Load()
    {
        Questions = Main.Session is { } session ? new QuestionList(session, Core.Questions.IsDeviceSetup, Main.SessionChanged) : null;
        Platforms.Refresh();
        OnPropertyChanged(nameof(HasSession));
        OnPropertyChanged(nameof(KeepDataOnly));
    }
}

/// <summary>Màn hình 02.</summary>
public sealed partial class ClassifyPage : PageViewModel
{
    private readonly RecoverySession _session;
    private DateTimeOffset? _date;
    private TimeSpan? _time;

    public ClassifyPage(MainViewModel main, RecoverySession session) : base(main)
    {
        _session = session;
        if (session.CodeChangedAt is { } changed)
        {
            var local = TimeZoneInfo.ConvertTime(changed, main.TimeZone);
            _date = local;
            _time = local.TimeOfDay;
        }
        Questions = new QuestionList(session, q => !Core.Questions.IsDeviceSetup(q), OnAnswered);
    }

    public override string Title => "Xác định loại khóa";
    public override Page Section => Page.Classify;
    public QuestionList Questions { get; }
    public bool AsksChangeTime => _session.Get(Question.CodeChange) == Answer.ChangedKnownTime;
    public DateTimeOffset MinDate => Main.Now.AddYears(-1);
    public DateTimeOffset MaxDate => Main.Now;

    public DateTimeOffset? ChangeDate { get => _date; set { _date = value; ApplyChangeTime(); } }
    public TimeSpan? ChangeTime { get => _time; set { _time = value; ApplyChangeTime(); } }

    public string ChangeTimeText => _session.CodeChangedAt switch
    {
        null when _date is not null && _time is not null => "Thời điểm này nằm trong tương lai. Hãy kiểm tra lại ngày và giờ.",
        null => "Chọn cả ngày và giờ. Nếu không chắc giờ, chọn giờ sớm nhất có thể để không bị trễ hạn.",
        { } changed when changed + Planner.OldCodeLifetime <= Main.Now => "Đã quá 72 giờ. Nhiều khả năng không còn dùng được mã trước đó.",
        { } changed => Main.DeadlineText(changed + Planner.OldCodeLifetime),
    };

    private void ApplyChangeTime()
    {
        DateTimeOffset? changed = null;
        if (_date is { } date && _time is { } time)
        {
            var local = DateTime.SpecifyKind(date.Date + time, DateTimeKind.Unspecified);
            var candidate = new DateTimeOffset(local, Main.TimeZone.GetUtcOffset(local));
            if (candidate <= Main.Now) changed = candidate;
        }
        _session.SetCodeChangedAt(changed);
        Main.SessionChanged();
        OnPropertyChanged(nameof(ChangeDate));
        OnPropertyChanged(nameof(ChangeTime));
        OnPropertyChanged(nameof(ChangeTimeText));
    }

    private void OnAnswered()
    {
        if (!AsksChangeTime) (_date, _time) = (null, null);
        Main.SessionChanged();
        OnPropertyChanged(nameof(AsksChangeTime));
        OnPropertyChanged(nameof(ChangeDate));
        OnPropertyChanged(nameof(ChangeTime));
        OnPropertyChanged(nameof(ChangeTimeText));
    }
}
