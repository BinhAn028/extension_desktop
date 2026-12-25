namespace DeviceRecovery.Core;

public enum Platform { IPhone, Android, Windows, Mac }

public enum Question
{
    Managed, Goal,
    IPhoneModel, IosVersion,
    Brand, GalaxyModel, OneUi, AndroidVersion,
    PcBrand, WindowsVersion,
    MacChip, MacOsVersion,
    Screen, Waiting, OtherAccess,
    CodeChange, RemembersOldCode, OldCodeRemoved,
    AccountType, ForgotPinVisible, KnowsPassword, OtherAdmin, SecurityQuestions, RecoveryKey,
    CanVerifyAccount,
}

public enum Answer
{
    Unknown, Yes, No, NotLinked,
    Personal, Organization,
    KeepOriginal, BackupIsFine, AnyUsable,
    FaceId, HomeButton, Ios17Plus, IosBelow17,
    Samsung, Pixel, Xiaomi, Oppo, Vivo, Realme, OtherBrand,
    GalaxyS, GalaxyZ, GalaxyNote, GalaxyA, GalaxyTab, OtherModel,
    OneUi61Plus, OneUiBelow61, Android14Plus, Android10To13, AndroidBelow10,
    Dell, Hp, Lenovo, Asus, Acer, Surface, Windows10, Windows11,
    AppleSilicon, Intel, Tahoe26Plus, OlderMacOs,
    // Màn hình đang hỏi mã
    ScreenLock, DeviceUnavailable, ActivationLock, GoogleVerification,
    WindowsPin, WindowsPassword, BitLocker,
    MacLogin, FileVault, KeychainPrompt,
    SimPin, AppPin, ScreenTime, BackupPassword,
    // Đổi mã
    ChangedKnownTime, ChangedUnknownTime, NotRecently,
    MicrosoftAccount, LocalAccount, WorkSchoolAccount,
}

public enum StepOutcome { Completed, OptionNotVisible, RateLimited, SignedIn, Stopped }

public enum DataKind { Photos, Contacts, Messages, Documents, AppData, SavedPasswords, Other }

public enum DataSource
{
    ICloudSync, GoogleSync, OneDriveSync,
    ICloudBackup, GoogleBackup, MakerCloud, ComputerBackup, FileHistory, TimeMachine, ExternalDrive, AppBackup,
    OnlyOnDevice, Unknown,
}

public enum DataSourceGroup { Synced, Backup, OnlyOnDevice, Unknown }

public enum BackupEvidence { NotChecked, SeenOnly, OpenedElsewhere }

/// <summary>Một loại dữ liệu chủ máy cho là quan trọng. Source = null nghĩa là chưa trả lời.</summary>
public sealed record DataItem(
    DataKind Kind,
    DataSource? Source = null,
    DateOnly? LastBackup = null,
    Answer AccountAccess = Answer.Unknown,
    BackupEvidence Evidence = BackupEvidence.NotChecked);

public enum SignInResult { NotConfirmed, SignedIn, StillLocked }
public enum NewCodeResult { NotConfirmed, Set, NotRequired, NotSetYet }
public enum EraseResult { NotConfirmed, NotErased, Erased, ResetKeepingFiles }
public enum DataResult { NotChecked, All, Partial, None }

/// <summary>FR-09: mỗi phần là một xác nhận riêng của chủ máy, mặc định là chưa xác nhận.</summary>
public sealed record ResultInfo(
    SignInResult SignIn = SignInResult.NotConfirmed,
    NewCodeResult NewCode = NewCodeResult.NotConfirmed,
    EraseResult Erase = EraseResult.NotConfirmed,
    DataResult OriginalData = DataResult.NotChecked,
    DataResult RestoredData = DataResult.NotChecked,
    DataResult SavedPasswords = DataResult.NotChecked);

public enum Outcome
{
    KeptOriginalData, KeptPartOfOriginalData,
    RestoredFromBackup, RestoredPartlyFromBackup,
    SetUpAsNew, UsableDataNotVerified, NotUsable, Unknown,
}
