# Quản lý Wi-Fi

Ứng dụng desktop Windows để xem, quản lý và phân tích mạng Wi-Fi. Viết bằng C# .NET 10, WPF và Windows Native WLAN API.

## Chức năng

| Trang | Làm được gì |
|---|---|
| Mạng xung quanh | Phổ sóng 2,4 / 5 / 6 GHz liên kết với danh sách: bấm vào một khối sóng để chọn mạng. Hiện SSID, BSSID, cường độ sóng, tần số, kênh, chuẩn bảo mật và lịch sử tín hiệu. Lọc, tìm, kết nối, ngắt kết nối. |
| Phân tích kênh | Vẽ các mạng đang chiếm kênh nào và đề xuất kênh vắng nhất ở 2,4 / 5 / 6 GHz. |
| Chất lượng kết nối | Đo tín hiệu, tốc độ liên kết, độ trễ và mất gói tới router; nêu nguyên nhân và cách cải thiện. |
| Mạng đã lưu | Xem mạng nào đang trong tầm phủ, kết nối, đổi thứ tự ưu tiên, bật/tắt tự kết nối, quên mạng, xem lại mật khẩu có xác thực. |
| Cài đặt | Giao diện sáng/tối/theo Windows, chu kỳ quét, bật/tắt đo độ trễ. |

## Cài đặt và chạy

Cần Windows 10 1809 trở lên, bản 64-bit, và một card Wi-Fi.

Tạo bản chạy được trên máy chưa cài .NET (cần .NET 10 SDK):

    dotnet publish src/WifiManager.App -p:PublishProfile=win-x64

Chép **cả thư mục** `publish/` vào nơi chỉ admin ghi được, ví dụ `C:\Program Files\WifiManager`, rồi mở `WifiManager.exe`. Vị trí này quan trọng: chức năng xem mật khẩu chạy chính file đó bằng quyền admin, nên không chương trình thường nào được phép sửa nó.

File chưa có chữ ký số, nên SmartScreen có thể cảnh báo và UAC sẽ ghi "Unknown publisher".

**Windows 11 24H2 trở lên:** Windows yêu cầu quyền Vị trí mới cho đọc danh sách Wi-Fi. Nếu bị chặn, ứng dụng báo lý do và có nút mở đúng trang cài đặt.

## Phát triển

    dotnet build WifiManager.sln
    dotnet test tests/WifiManager.Core.Tests
    dotnet test tests/WifiManager.App.Tests     # chỉ chạy trên Windows

Build được trên cả Linux. Test giao diện mở cửa sổ thật ở ngoài màn hình với dữ liệu giả; đặt biến môi trường `WIFI_SNAPSHOTS` bằng một thư mục có sẵn để lưu ảnh từng trang. Không test nào kết nối mạng, xóa mạng, đọc mật khẩu thật hay gọi UAC.

## Kiến trúc

    WifiManager.App   (WPF)      Views → ViewModels → Services
                                                │
    WifiManager.Core  (net10.0)  IWlanClient, phân tích kênh, chẩn đoán, XML cấu hình mạng
                                                │
                                 Native/ : P/Invoke tới wlanapi.dll

- **Core không phụ thuộc giao diện.** Toàn bộ phần đọc beacon, tính kênh và chẩn đoán là hàm thuần, test được không cần card Wi-Fi.
- **`IWlanClient` là ranh giới với Windows.** `WlanClient` là bản thật; test dùng bản giả.
- **`WifiMonitor` giữ trạng thái chung** (card, danh sách mạng, kết nối, sự cố) để các trang luôn khớp nhau.

### Quyết định thiết kế

| Quyết định | Lý do |
|---|---|
| P/Invoke tự viết, không dùng thư viện bọc | Cần đọc beacon thô để có bảo mật, độ rộng kênh và tải router. Kích thước struct được test đối chiếu với metadata của Microsoft. |
| Beacon là dữ liệu không tin cậy | Ai cũng phát được beacon, nên mọi độ dài đều được kiểm tra; ký tự điều khiển trong tên mạng bị thay thế. |
| 2,4 GHz chỉ đề xuất kênh 1, 6, 11 | Các kênh khác chồng lấn với cả hai bên. 5 GHz xét theo khối 80 MHz, 6 GHz theo kênh PSC. |
| Kênh DFS bị trừ điểm | Router phải rời kênh khi phát hiện radar. |
| Chỉ khuyên đổi kênh khi lợi rõ rệt | Chênh lệch nhỏ thay đổi theo từng lần quét. |
| Điểm chất lượng lấy theo mục yếu nhất | Sóng mạnh không bù được mất gói. |

### Quy ước giao diện

Bản đầy đủ nằm trong [DESIGN.md](../theme/DESIGN.md), dùng chung với hai ứng dụng còn lại.

- **Màu dành cho dữ liệu.** Mỗi trang có một màu để chỉ đường, dùng ở menu, ô biểu tượng và tên mục (`PageColor.cs`). Mỗi băng tần có một màu cố định ở mọi trang (cam 2,4 GHz, xanh lam 5 GHz, tím 6 GHz); xanh lá, vàng, đỏ chỉ dùng cho mức đánh giá và luôn đi kèm chữ. Bộ màu băng tần đã được kiểm tra với các dạng mù màu trên cả hai nền.
- Bảng màu nằm trong `src/WifiManager.App/Themes/` (sáng, tối, tương phản cao), kiểu dáng chung trong `Styles.xaml`. Trong XAML hãy dùng khóa `W.*` thay vì mã màu.
- Danh sách bên trái, chi tiết và hành động bên phải, giống nhau ở các trang.
- Thanh trên: mạng đang dùng (bấm để mở trang Chất lượng kết nối), tín hiệu, card Wi-Fi, việc đang chạy và nút Quét lại.
- Menu: các trang gom thành khối, Cài đặt ghim ở đáy. `Ctrl+1` đến `Ctrl+5` mở từng trang, `Ctrl+B` thu gọn, `F5` quét lại. Dưới 1240 px menu tự thu gọn.
- Test giao diện sẽ đỏ nếu cột nào trong bảng bị bóp hẹp, kể cả ở cỡ cửa sổ nhỏ nhất.

## Bảo mật và quyền riêng tư

- **Không gửi dữ liệu ra ngoài.** Ứng dụng không có mã HTTP hay kết nối Internet; một test sẽ báo lỗi nếu ai đó thêm vào. Gói tin duy nhất nó tự gửi là ping mỗi giây tới router đang dùng khi mở trang Chất lượng kết nối. Tắt được trong Cài đặt.
- **Không dò mật khẩu.** Mỗi lần thử là một lần người dùng tự nhập. Sai thì hỏi lại, không tự thử lại; cấu hình tạo cho lần thử hỏng bị xóa, hoặc trả về như cũ.
- **Không lưu mật khẩu.** Mật khẩu được giao cho Windows giữ. Ứng dụng chỉ lưu các tùy chọn giao diện và đo đạc trong `%LOCALAPPDATA%\WifiManager\settings.json`.
- **Ứng dụng chính chạy quyền thường.**

### Xem lại mật khẩu

1. Người dùng chọn **một** mạng đã lưu. Không có chức năng xem hay xuất hàng loạt.
2. Windows Hello xác nhận danh tính, nếu máy đã thiết lập. **Nếu chưa, chỉ còn bước 3.**
3. UAC xin quyền admin và mở một tiến trình riêng.
4. Tiến trình đó đọc mật khẩu của đúng mạng ấy qua API chính thức `WlanGetProfile`, tự hiển thị rồi đóng sau 60 giây. Mật khẩu không truyền về ứng dụng chính.

Mật khẩu đã sao chép không vào lịch sử hay đồng bộ clipboard của Windows, và bị xóa khỏi clipboard khi cửa sổ đóng.

Windows Hello ở đây ngăn người khác dùng nhờ máy đang mở khóa; nó không ngăn được người đã có quyền admin, vì Windows vốn cho admin đọc mật khẩu Wi-Fi.

## Giới hạn

- Mạng doanh nghiệp (802.1X), WEP và mạng ẩn: ứng dụng vẫn hiển thị nhưng việc kết nối lần đầu phải làm trong Cài đặt Windows.
- Đề xuất kênh dựa trên những mạng card nhìn thấy; nó không thấy nhiễu từ lò vi sóng hay Bluetooth. Đổi kênh phải làm trên trang quản trị của router.
- Mạng lưu "Riêng bạn" chỉ xem được mật khẩu nếu chính tài khoản đó có quyền admin.
