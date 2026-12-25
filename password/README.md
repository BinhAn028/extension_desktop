# Device Recovery Manager

Ứng dụng máy tính hướng dẫn chủ máy vào lại iPhone, Android, Windows hoặc Mac bằng cách chính thức, ưu tiên giữ dữ liệu. Ứng dụng không hỏi mã, không dò mã, không xóa máy và không lưu gì ra đĩa. Yêu cầu đầy đủ nằm trong [SRS](docs/SRS-Device-Recovery-Manager.md).

## Chạy và kiểm thử

Cần .NET 10 SDK và thư mục `theme` nằm cạnh thư mục này, vì giao diện dùng chung nằm ở đó.

```bash
dotnet run --project src/DeviceRecovery.App
dotnet test tests/DeviceRecovery.Tests
./publish.sh            # gói Windows x64 và macOS, ghi vào publish/
```

Gói macOS tạo trên Linux hoặc Windows chưa được ký. Hãy ký và notarize trên máy Mac trước khi phát hành.

## Cấu trúc

| Phần | Nội dung |
|---|---|
| `src/DeviceRecovery.Core` | Câu hỏi, quy tắc, xếp phương án và điều kiện bảo vệ dữ liệu. Không truy cập đĩa hoặc mạng |
| `src/DeviceRecovery.App` | Giao diện Avalonia |
| `tests/DeviceRecovery.Tests` | Test đặt tên theo kịch bản AC trong SRS |

## Khi sửa đổi

- **Giao diện:** theo [DESIGN.md](../theme/DESIGN.md). Màu và kiểu dáng chung nằm trong `theme/Theme.axaml`, phần riêng nằm trong `App.axaml`, màu của từng bước trong `Colors.axaml`, biểu tượng trong `Icons.axaml`.
- **Menu và thanh trên:** đọc từ phiên hiện tại. Mỗi khi một trang đổi dữ liệu phiên, gọi `MainViewModel.SessionChanged()`. `Ctrl+1` đến `Ctrl+5` mở từng bước, `Ctrl+B` thu gọn menu.
- **Liên kết:** mọi địa chỉ nằm trong `Links.cs` và chỉ mở qua `LinkGate`. Trang có các bước xóa máy phải là `LinkKind.Erase`, kể cả khi trang còn nội dung khác.
- **Quy tắc:** nội dung nằm trong `Rules.cs`, điều kiện nằm trong `Planner.cs`. Khi rà lại tài liệu hãng, cập nhật `Links.ReviewedOn`.
- **Mở hướng dẫn xóa:** chỉ `EraseGuard` quyết định. Giao diện không tự kiểm tra điều kiện.
- **Dữ liệu phiên:** chỉ nằm trong `RecoverySession`. Test AC-19 thất bại nếu code dùng API tệp, mạng, Registry, clipboard hoặc ô nhập chữ.

## Chưa có

- FR-11 và FR-12 (đọc thiết bị qua USB, đọc thư mục sao lưu) thuộc mức P1.
- Chưa kiểm chứng trên thiết bị thật, nên mọi quy tắc hiện nhãn “Chưa xác minh trên thiết bị thật”. Mục 10 của SRS yêu cầu bước này trước khi công bố hỗ trợ một nền tảng.
