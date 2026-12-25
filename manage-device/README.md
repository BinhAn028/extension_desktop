# Device Manager

Ứng dụng máy tính giúp chủ máy biết dữ liệu nào chiếm chỗ, thứ gì làm máy chậm, và thay đổi vừa làm có hiệu quả không. Mọi số đo và lựa chọn chỉ nằm trong RAM của phiên. Yêu cầu nằm trong [SRS](docs/SRS-Device-Manager.md), thứ tự làm nằm trong [lộ trình](docs/ROADMAP-Device-Manager.md).

Bản 0.1 là **Giai đoạn 1**: Windows đầy đủ, Android, iPhone và iPad qua USB ở mức thử nghiệm.

## Dùng để làm gì

| Việc | Mở ở đâu |
|---|---|
| Xem nhanh máy có ổn không: chỗ trống, CPU, RAM, sức khỏe ổ đĩa, Thùng rác, mục khởi động | Tổng quan. Bấm một thẻ để tới chỗ xử lý. |
| Biết nên làm gì trước | Đề xuất: tự đo thư mục tạm, Tải xuống, bộ nhớ đệm, đĩa ảo WSL và Docker. Mỗi thẻ có thứ chiếm chỗ nhất và các bước làm. |
| Dọn ổ đĩa | Dung lượng: bấm Tải xuống hoặc một ổ, Quét, chọn tệp (giữ Ctrl hoặc Shift để chọn nhiều), Đưa vào đề xuất |
| Bỏ bản trùng | Dung lượng, sau khi quét: Tìm tệp trùng, rồi Chỉ giữ bản này |
| Biết ứng dụng nào dùng nhiều CPU, RAM kéo dài | Ứng dụng: khối cảnh báo ở đầu trang, bấm Xem. Bật Chỉ cảnh báo để lọc bảng. |
| Đóng ứng dụng nặng | Ứng dụng: chọn một dòng, Yêu cầu đóng… |
| Máy mở chậm | Ứng dụng, thẻ Khởi động cùng máy |
| Mạng chậm | Mạng: kiểm tra từng bước, hoặc Đo tốc độ… |

Mọi thay đổi đều qua bản xem trước ở trang Đề xuất và chỉ chạy khi bạn xác nhận. Ứng dụng không xóa vĩnh viễn, không dọn Thùng rác, không ép dừng ứng dụng và không đổi cài đặt máy.

## Chạy và kiểm thử

Cần .NET 10 SDK và hai thư mục nằm cạnh thư mục này: `wifi`, vì phần đọc Wi-Fi biên dịch trực tiếp mã nguồn của `WifiManager.Core`, và `theme`, chứa giao diện chung.

```bash
dotnet run --project src/DeviceManager.App
dotnet test tests/DeviceManager.Tests
./publish.sh            # gói Windows x64, ghi vào publish/
./dev.sh                # từ WSL: mở trên Windows, sửa mã là tự build và mở lại
```

Test trong `WindowsTests.cs` chỉ chạy trên Windows. Từ WSL, đóng gói rồi chạy trên Windows:

```bash
dotnet publish tests/DeviceManager.Tests -c Release -r win-x64 --self-contained -o /mnt/c/<thư mục tạm>
/mnt/c/<thư mục tạm>/DeviceManager.Tests.exe
```

Các test này mở Notepad trong chốc lát, và đưa một tệp nhỏ vào Thùng rác rồi tự dọn.

Điều khiển Android cần `scrcpy` và `adb` do người dùng tự cài. Ứng dụng tìm trong PATH và thư mục Android SDK, hoặc cho chọn tệp.

iPhone và iPad cần dịch vụ Apple Mobile Device, có sẵn khi máy đã cài **Apple Devices** (Microsoft Store) hoặc **iTunes**. Cắm cáp, mở khóa, chạm **Tin cậy**, rồi bấm **Tìm điện thoại, máy tính bảng** ở nút thiết bị góc trên bên trái. Ứng dụng chỉ đọc tên, kiểu máy, phiên bản, dung lượng và pin.

## Cấu trúc

| Phần | Nội dung |
|---|---|
| `Core/Storage` | Quét, phân loại, nhóm, lọc, sắp xếp, tìm tệp trùng |
| `Core/Apps` | Lấy mẫu tiến trình, gộp ứng dụng, đánh giá áp lực toàn máy |
| `Core/Hardware` | Đọc nhật ký sức khỏe của ổ NVMe |
| `Core/Network` | Kiểm tra từng bước, độ trễ và tốc độ tải |
| `Core/Android` | Đọc số liệu qua adb, phiên scrcpy, đo tác vụ |
| `Core/Apple` | Đọc iPhone, iPad qua dịch vụ Apple Mobile Device |
| `Core/Optimize` | Quy tắc đề xuất, bản xem trước, thực hiện từng mục |
| `Core/Windows` | Mọi lời gọi Windows API, sau `ILocalPlatform` |
| `App` | Giao diện Avalonia, mỗi trang một view model |

## Khi sửa đổi

- **Giao diện:** theo [DESIGN.md](../theme/DESIGN.md). Màu và kiểu dáng chung nằm trong `theme/Theme.axaml`, phần riêng nằm trong `App.axaml`. Phím tắt: Ctrl+1 đến Ctrl+8 mở trang, Ctrl+B thu gọn menu.
- **Đổi thiết bị:** `DeviceSession` giữ mọi dữ liệu của một thiết bị và bị bỏ hẳn khi đổi máy. Đừng giữ số đo ở nơi khác.
- **Xóa tệp:** chỉ qua `RecycleBin`. Nó từ chối khi ổ không có Thùng rác; các API đơn giản hơn sẽ xóa vĩnh viễn mà không báo.
- **Thực hiện đề xuất:** chỉ qua `Plan` rồi `Executor`. `Executor` kiểm tra lại từng tệp và tiến trình ngay trước khi làm.
- **Gợi ý bộ cài** bỏ qua `AppData`, vì nơi đó chứa bộ cài mà ứng dụng còn cần để cập nhật hoặc gỡ.
- **Tệp trùng:** chỉ kết luận khi toàn bộ nội dung giống nhau. `DuplicateFinder.Keep` kiểm tra bản giữ lại còn tồn tại trước khi đưa các bản kia vào đề xuất.
- **Đo tốc độ:** máy chủ Cloudflare chỉ nhận một số cỡ tải xuống (10 MiB được, 15 MiB bị từ chối). Đổi cỡ thì phải thử với máy chủ thật, vì test dùng máy chủ giả.
- **Nơi hay đầy** khai báo trong `CleanupPlaces`, đo trong `PlaceUsage`, thành đề xuất trong `MoreSuggestions.cs`. Mỗi tệp chỉ nằm ở một thẻ, để không chọn và cộng trùng. Đo một lần mỗi phiên; Phân tích lại thì đo lại.
- **Tệp hoán trang WSL mới nhất** không bao giờ được đưa vào danh sách chọn, vì WSL có thể đang dùng.
- **Ngưỡng cảnh báo ứng dụng** nằm trong `AppWarning`, dùng chung với quy tắc đề xuất: CPU trung vị từ 15% toàn máy, RAM từ 20% của máy (từ 5% khi máy thiếu RAM), sau ít nhất 10 mẫu.
- **Mục khởi động:** chỉ đọc. Người dùng tự bật, tắt trong Cài đặt Windows.
- **Thiếu số đo:** trả `null` hoặc `Reading` có trạng thái và lý do. Không điền số 0.
- **iPhone, iPad:** dùng lại lần ghép nối người dùng đã đồng ý, không tự ghép nối. Hỏi đúng từng khóa cần hiện; hỏi cả gói sẽ trả luôn số sê-ri, IMEI và số điện thoại.
- **Lệnh adb** là chuỗi cố định và chỉ đọc. Không ghép dữ liệu người dùng vào lệnh shell.

## Trạng thái nghiệm thu (25/12/2026)

Máy kiểm: Windows 10 Pro 22H2, Ryzen 5 8500G, 32 GB RAM, quyền người dùng thường, mạng Ethernet.

| Mức | Tiêu chí |
|---|---|
| Đạt bằng test tự động và lớp Windows đã chạy trên máy thật | AC-01 đến AC-04, AC-17 đến AC-22 |
| Đạt bằng dữ liệu giả, chưa thử trên thiết bị hoặc tình huống thật | AC-05, AC-08, AC-10, AC-11, AC-15 (phần so sánh), AC-16 (phần không có ghép nối) |
| **Chưa kiểm chứng** | AC-06: chưa có điện thoại Android và scrcpy để thử. Đọc iPhone, iPad mới chạy với thiết bị giả; dịch vụ Apple thật đã trả lời lệnh liệt kê nhưng chưa có máy nào cắm vào |
| Thuộc giai đoạn sau | AC-07, AC-09, AC-12, AC-13, AC-14 |

Theo lộ trình, chỉ gọi đây là bản dùng thử **có điều khiển** sau khi AC-06 đạt trên điện thoại thật.

## Chưa có

- macOS, điều khiển iPhone, ứng dụng đo trên điện thoại, ghép nối LAN, bài đo CPU, RAM và ổ đĩa, đo tốc độ trong LAN (Giai đoạn 2 và 3).
- Chi tiết Wi-Fi đã viết nhưng chưa thử, vì máy kiểm dùng Ethernet.
- Sức khỏe ổ SATA và USB (Windows đòi quyền quản trị), chu kỳ pin, nhiệt độ CPU và dung lượng ứng dụng Microsoft Store.
- Thư mục tăng dung lượng nhanh giữa hai lượt quét.
