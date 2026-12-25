namespace DeviceManager.Core.Apps;

/// <summary>Một mục mở cùng máy. Ứng dụng chỉ đọc; người dùng tự bật hoặc tắt trong Cài đặt của hệ điều hành.</summary>
public sealed record StartupItem(string Name, string Command, string Source, bool Enabled)
{
    public string State => Enabled ? "Đang bật" : "Đã tắt";
    public override string ToString() => $"{Name}, {Source}, {State}"; // Trình đọc màn hình đọc chuỗi này cho cả dòng.
}
