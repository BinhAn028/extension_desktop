namespace DeviceRecovery.Core;

/// <summary>Tóm tắt dữ liệu quan trọng ở FR-07. Chỉ nói điều chủ máy đã khai, không kết luận dữ liệu an toàn.</summary>
/// <param name="Complete">Chủ máy đã trả lời nơi lưu cho mọi mục đã chọn. Trả lời “Không rõ” vẫn tính là đã trả lời.</param>
public sealed record DataSummary(
    IReadOnlyList<string> Synced, IReadOnlyList<string> BackedUp, IReadOnlyList<string> OnlyOnDevice,
    IReadOnlyList<string> NotVerified, IReadOnlyList<string> Warnings, bool HasBackup, bool Complete)
{
    public static DataSummary Build(RecoverySession session)
    {
        List<string> synced = [], backedUp = [], onlyOnDevice = [], notVerified = [], warnings = [];
        foreach (var item in session.DataItems.OrderBy(i => i.Kind))
        {
            var name = NameOf(item.Kind);
            if (item.Source is not { } source)
            {
                notVerified.Add($"{name}: chưa chọn nơi lưu.");
                continue;
            }
            switch (GroupOf(source))
            {
                case DataSourceGroup.OnlyOnDevice:
                    onlyOnDevice.Add(name);
                    warnings.Add($"{name}: chỉ còn trên máy này, có thể mất vĩnh viễn nếu xóa máy.");
                    continue;
                case DataSourceGroup.Unknown:
                    notVerified.Add($"{name}: không rõ nơi lưu.");
                    warnings.Add($"{name}: không rõ có bản sao hay không, có thể mất vĩnh viễn nếu xóa máy.");
                    continue;
                case DataSourceGroup.Synced:
                    synced.Add($"{name}: {NameOf(source)}{DateText(item)}");
                    warnings.Add($"{name}: phần chưa kịp đồng bộ có thể mất.");
                    break;
                default:
                    backedUp.Add($"{name}: {NameOf(source)}{DateText(item)}");
                    warnings.Add(item.LastBackup is { } date
                        ? $"{name}: dữ liệu mới sau ngày {date:dd/MM/yyyy} có thể không có trong bản sao lưu."
                        : $"{name}: không rõ ngày sao lưu, nên không biết phần nào có thể mất.");
                    break;
            }
            if (WhyNotVerified(item, source) is { } why) notVerified.Add($"{name}: {why}");
        }

        var hasBackup = synced.Count + backedUp.Count > 0;
        if (!hasBackup && !session.NoImportantData)
            warnings.Add("Chưa ghi nhận bản sao nào. Dữ liệu chỉ còn trên máy có thể mất vĩnh viễn.");
        var complete = session.NoImportantData || (session.DataItems.Count > 0 && session.DataItems.All(i => i.Source is not null));
        return new DataSummary(synced, backedUp, onlyOnDevice, notVerified, warnings, hasBackup, complete);
    }

    public static DataSourceGroup GroupOf(DataSource source) => source switch
    {
        DataSource.ICloudSync or DataSource.GoogleSync or DataSource.OneDriveSync => DataSourceGroup.Synced,
        DataSource.OnlyOnDevice => DataSourceGroup.OnlyOnDevice,
        DataSource.Unknown => DataSourceGroup.Unknown,
        _ => DataSourceGroup.Backup,
    };

    public static bool NeedsAccount(DataSource source) =>
        GroupOf(source) == DataSourceGroup.Synced || source is DataSource.ICloudBackup or DataSource.GoogleBackup or DataSource.MakerCloud;

    public static IReadOnlyList<DataSource> SourcesFor(Platform platform) => platform switch
    {
        Platform.IPhone => [DataSource.ICloudSync, DataSource.ICloudBackup, DataSource.ComputerBackup, DataSource.AppBackup, DataSource.OnlyOnDevice, DataSource.Unknown],
        Platform.Android => [DataSource.GoogleSync, DataSource.GoogleBackup, DataSource.MakerCloud, DataSource.ComputerBackup, DataSource.AppBackup, DataSource.OnlyOnDevice, DataSource.Unknown],
        Platform.Windows => [DataSource.OneDriveSync, DataSource.FileHistory, DataSource.ExternalDrive, DataSource.AppBackup, DataSource.OnlyOnDevice, DataSource.Unknown],
        _ => [DataSource.ICloudSync, DataSource.TimeMachine, DataSource.ExternalDrive, DataSource.AppBackup, DataSource.OnlyOnDevice, DataSource.Unknown],
    };

    public static string NameOf(DataKind kind) => kind switch
    {
        DataKind.Photos => "Ảnh và video",
        DataKind.Contacts => "Danh bạ",
        DataKind.Messages => "Tin nhắn",
        DataKind.Documents => "Tài liệu và tệp",
        DataKind.AppData => "Dữ liệu ứng dụng",
        DataKind.SavedPasswords => "Mật khẩu đã lưu trong máy",
        _ => "Dữ liệu khác",
    };

    public static string NameOf(DataSource source) => source switch
    {
        DataSource.ICloudSync => "Đồng bộ iCloud",
        DataSource.GoogleSync => "Đồng bộ Tài khoản Google",
        DataSource.OneDriveSync => "Đồng bộ OneDrive",
        DataSource.ICloudBackup => "Bản sao lưu iCloud",
        DataSource.GoogleBackup => "Bản sao lưu Google",
        DataSource.MakerCloud => "Dịch vụ sao lưu của hãng máy",
        DataSource.ComputerBackup => "Bản sao lưu trên máy tính",
        DataSource.FileHistory => "Lịch sử Tệp hoặc Windows Backup",
        DataSource.TimeMachine => "Time Machine",
        DataSource.ExternalDrive => "Ổ đĩa ngoài",
        DataSource.AppBackup => "Sao lưu riêng của ứng dụng",
        DataSource.OnlyOnDevice => "Chỉ còn trên máy bị khóa",
        _ => "Không rõ",
    };

    private static string DateText(DataItem item) => item.LastBackup is { } date ? $", gần nhất {date:dd/MM/yyyy}" : ", không rõ ngày";

    private static string? WhyNotVerified(DataItem item, DataSource source)
    {
        if (NeedsAccount(source) && item.AccountAccess != Answer.Yes) return "chưa xác nhận đăng nhập được tài khoản lưu bản sao.";
        return item.Evidence switch
        {
            BackupEvidence.OpenedElsewhere => null,
            BackupEvidence.SeenOnly => "mới thấy tên bản sao, chưa mở thử.",
            _ => "chưa kiểm tra bản sao có mở được không.",
        };
    }
}
