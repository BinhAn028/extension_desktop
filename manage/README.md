# Device Manager

Ứng dụng máy tính giúp chủ máy biết dữ liệu nào chiếm chỗ, thứ gì làm máy chậm, và thay đổi vừa làm có hiệu quả không. Mọi số đo và lựa chọn chỉ nằm trong RAM của phiên. Yêu cầu nằm trong [SRS](docs/SRS-Device-Manager.md), thứ tự làm nằm trong [lộ trình](docs/ROADMAP-Device-Manager.md).

Bản 0.1 là **Giai đoạn 1**: Windows đầy đủ, Android qua USB ở mức thử nghiệm.

## Chạy và kiểm thử

Cần .NET 10 SDK và hai thư mục nằm cạnh thư mục này: `wifi`, vì phần đọc Wi-Fi biên dịch trực tiếp mã nguồn của `WifiManager.Core`, và `theme`, chứa giao diện chung.

```bash
dotnet run --project src/DeviceManager.App
dotnet test tests/DeviceManager.Tests
./publish.sh            # gói Windows x64, ghi vào publish/
```

Test trong `WindowsTests.cs` chỉ chạy trên Windows. Từ WSL, đóng gói rồi chạy trên Windows:

```bash
dotnet publish tests/DeviceManager.Tests -c Release -r win-x64 --self-contained -o /mnt/c/<thư mục tạm>
/mnt/c/<thư mục tạm>/DeviceManager.Tests.exe
```

Các test này mở Notepad trong chốc lát, và đưa một tệp nhỏ vào Thùng rác rồi tự dọn.

Điều khiển Android cần `scrcpy` và `adb` do người dùng tự cài. Ứng dụng tìm trong PATH và thư mục Android SDK, hoặc cho chọn tệp.

## Cấu trúc

| Phần | Nội dung |
|---|---|
| `Core/Storage` | Quét, phân loại, nhóm, lọc, sắp xếp |
| `Core/Apps` | Lấy mẫu tiến trình, gộp ứng dụng, đánh giá áp lực toàn máy |
| `Core/Network` | Kiểm tra từng bước và độ trễ |
| `Core/Android` | Đọc số liệu qua adb, phiên scrcpy, đo tác vụ |
| `Core/Optimize` | Quy tắc đề xuất, bản xem trước, thực hiện từng mục |
| `Core/Windows` | Mọi lời gọi Windows API, sau `ILocalPlatform` |
| `App` | Giao diện Avalonia, mỗi trang một view model |

## Khi sửa đổi

- **Giao diện:** theo [DESIGN.md](../theme/DESIGN.md). Màu và kiểu dáng chung nằm trong `theme/Theme.axaml`, phần riêng nằm trong `App.axaml`. Phím tắt: Ctrl+1 đến Ctrl+8 mở trang, Ctrl+B thu gọn menu.
- **Đổi thiết bị:** `DeviceSession` giữ mọi dữ liệu của một thiết bị và bị bỏ hẳn khi đổi máy. Đừng giữ số đo ở nơi khác.
- **Xóa tệp:** chỉ qua `RecycleBin`. Nó từ chối khi ổ không có Thùng rác; các API đơn giản hơn sẽ xóa vĩnh viễn mà không báo.
- **Thực hiện đề xuất:** chỉ qua `Plan` rồi `Executor`. `Executor` kiểm tra lại từng tệp và tiến trình ngay trước khi làm.
- **Gợi ý bộ cài** bỏ qua `AppData`, vì nơi đó chứa bộ cài mà ứng dụng còn cần để cập nhật hoặc gỡ.
- **Thiếu số đo:** trả `null` hoặc `Reading` có trạng thái và lý do. Không điền số 0.
- **Lệnh adb** là chuỗi cố định và chỉ đọc. Không ghép dữ liệu người dùng vào lệnh shell.

## Trạng thái nghiệm thu (25/12/2026)

Máy kiểm: Windows 10 Pro 22H2, Ryzen 5 8500G, 32 GB RAM, quyền người dùng thường, mạng Ethernet.

| Mức | Tiêu chí |
|---|---|
| Đạt bằng test tự động và lớp Windows đã chạy trên máy thật | AC-01 đến AC-04, AC-17 đến AC-22 |
| Đạt bằng dữ liệu giả, chưa thử trên thiết bị hoặc tình huống thật | AC-05, AC-08, AC-10, AC-11, AC-15 (phần so sánh), AC-16 (phần không có ghép nối) |
| **Chưa kiểm chứng** | AC-06: chưa có điện thoại Android và scrcpy để thử |
| Thuộc giai đoạn sau | AC-07, AC-09, AC-12, AC-13, AC-14 |

Theo lộ trình, chỉ gọi đây là bản dùng thử **có điều khiển** sau khi AC-06 đạt trên điện thoại thật.

## Chưa có

- macOS, iPhone, ứng dụng đo trên điện thoại, ghép nối LAN, bài đo CPU, RAM, ổ đĩa và tốc độ mạng (Giai đoạn 2 và 3).
- Chi tiết Wi-Fi đã viết nhưng chưa thử, vì máy kiểm dùng Ethernet.
- SMART, chu kỳ pin, nhiệt độ trên Windows và dung lượng ứng dụng Microsoft Store.
