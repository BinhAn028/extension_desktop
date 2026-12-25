# Lộ trình Device Manager

**25/12/2026 · Đề xuất triển khai theo [SRS 1.1](SRS-Device-Manager.md)**

Ưu tiên kiểm chứng điều khiển thật trước khi đầu tư vào giao diện chung. Bản dùng thử đầu tiên tập trung Windows và Android. Kiểm chứng luồng Mac và iPhone ngay từ đầu để không phụ thuộc vào giả định về quyền truy cập. Chưa chốt thời lượng vì chưa xác định đội triển khai và thiết bị kiểm thử.

## Giai đoạn 0 — Xác minh điều kiện kỹ thuật

- Chuẩn bị máy Windows, Android cho phép kết nối USB, Mac và iPhone đủ điều kiện của Apple. Ghi model, phiên bản, quyền và lý do chưa kiểm tra được nếu thiếu thiết bị.
- Thử Windows → Android với scrcpy và Mac → iPhone với Phản chiếu iPhone. Kiểm tra mở ứng dụng, cuộn, nhập văn bản thử, chuyển ứng dụng và dừng. Xác định phép đo nào còn hoạt động khi ứng dụng kiểm tra chuyển nền.
- Kiểm tra khả năng mở công cụ ngoài, dừng phiên và nhận biết mất kết nối. Đánh giá điều kiện phân phối trước khi đóng gói công cụ bên thứ ba. Mặc định dùng bản đã được người dùng cài.
- **Điều kiện chuyển bước** có bảng khả năng riêng cho từng cặp máy theo REM-01 đến REM-05. Cặp chưa kiểm chứng giữ nhãn thử nghiệm. Có thể tiếp tục phần độc lập khi thiếu một cặp thiết bị.

## Giai đoạn 1 — Bản dùng thử Windows và Android

| Phần việc | Phạm vi | Đầu ra chấp nhận |
|---|---|---|
| Khung ứng dụng | Chọn máy, quyền, vòng đời phiên RAM, hủy tác vụ | Không lẫn kết quả giữa hai thiết bị, không khôi phục dữ liệu cũ |
| Quét Windows | STO-01 đến STO-09 | Nhóm theo thư mục, loại, phần mở rộng và tệp lớn, sắp xếp và lọc không quét lại |
| Tài nguyên Windows | APP-01 đến APP-05, HW-01 và HW-02 | Đối chiếu ứng dụng đang chạy với áp lực tài nguyên và số liệu hệ thống |
| Điều khiển Android | REM-01 đến REM-05 qua USB | Thao tác được trong ứng dụng từ máy tính, có mốc thời gian, không đánh đồng thời lượng quan sát với hiệu năng nội bộ |
| Chẩn đoán ban đầu | NET-01 đến NET-03, OPT-01 đến OPT-05 theo dữ liệu có thật | Giải thích được ít nhất một tình huống đầy ổ, tải cao và mạng lỗi bằng số đo |
| Tối ưu trực tiếp trên Windows | OPT-06 đến OPT-13 | Chọn riêng hoặc nhiều gợi ý, xác nhận, chuyển tệp vào Thùng rác, yêu cầu đóng ứng dụng, báo từng kết quả và đo lại |

Kiểm tra AC-17 đến AC-22 trước khi bật xử lý trực tiếp. Mục chưa hỗ trợ chỉ hiện hướng dẫn hoặc mở cài đặt.

Chỉ gọi là bản dùng thử có điều khiển khi AC-06 đạt trên thiết bị thật. Việc chỉ mở một công cụ hoặc chỉ gửi lệnh chạy bài đo chưa đủ. Nếu ADB không được cho phép, vẫn dùng đầy đủ chức năng Windows.

**Đã làm sớm trên Windows (25/12/2026):** tìm tệp trùng, xem mục khởi động cùng máy, đo tốc độ Internet (NET-04, chưa có phần LAN) và sức khỏe ổ NVMe (một phần HW-03).

## Giai đoạn 2 — macOS, iPhone và hỗ trợ máy tính khác

- Mở rộng OPT-06 đến OPT-13 sang macOS theo từng quyền và kiểm tra cách phục hồi tệp.
- Đưa quét dung lượng, theo dõi tài nguyên và kiểm tra mạng cục bộ lên macOS theo phạm vi quyền được cấp.
- Bổ sung luồng Mac → iPhone, Mac → Mac và Windows → Windows. Hướng dẫn thao tác trong cửa sổ của công cụ tương ứng, nhận diện rõ giới hạn và xác nhận kết thúc.
- Đã làm sớm: đọc dung lượng, pin và phiên bản của iPhone, iPad từ Windows qua USB. Còn phải thử trên thiết bị thật.
- Kiểm tra trường hợp Windows → iPhone và quyền chỉ xem. Chỉ mở rộng điều khiển chéo máy tính khi có phương án đã được kiểm chứng.
- **Điều kiện hoàn thành** đạt AC-07, AC-08 và phần chuyển phiên của AC-10 trên các cặp công bố hỗ trợ. Không công bố quyền đọc RAM mọi ứng dụng iOS.

## Giai đoạn 3 — Đo ngay trên thiết bị đích

- Bổ sung lựa chọn cho từng gợi ý trên Android và iOS theo mục 8.2. Không chuyển lệnh thay đổi dữ liệu qua kênh đo.
- Phát triển ứng dụng đo Android và iOS. Ưu tiên thư mục được chia sẻ, dữ liệu ứng dụng được phép, kiểm tra mạng và phần cứng. Chế độ đọc ADB của Android là tùy chọn.
- Triển khai CTL-01 đến CTL-06, BEN-01 đến BEN-06, NET-04 và NET-05. Chạy tại máy trước, sau đó mới nhận bài đo qua LAN. Tách quyền ghép nối khỏi quyền điều khiển màn hình.
- Hoàn thiện HW-03 đến HW-05. Gắn giới hạn nhiệt, pin, dữ liệu mạng và ghi tạm. So sánh trước và sau trên cùng máy.
- **Điều kiện hoàn thành** xác định được thiết bị thực hiện mỗi phép đo. Không phát sinh quyền điều khiển từ lệnh đo. Không tiếp tục tải khi đã hủy hoặc mất phiên.

## Giai đoạn 4 — Hoàn thiện và phát hành

- Đánh giá độ chính xác trên ổ lớn, trạng thái thiếu quyền, thiết bị cấu hình thấp và các trường hợp không có Internet. Đối chiếu chỉ số bằng cùng đơn vị, nguồn và khoảng thời gian.
- Kiểm tra 22 tình huống nghiệm thu tại mục 10 của SRS theo phạm vi nền tảng. Ghi nhận bằng văn bản, không lưu dữ liệu cá nhân. Với chức năng chưa xác minh, giữ nhãn phù hợp và không công bố đã hỗ trợ.
- Chặn phát hành nếu điều khiển nhầm máy, phiên không dừng như cam kết, ghi dữ liệu khi chưa đồng ý, làm mất tệp hoặc báo kết quả giả.
- Sau khi luồng chính ổn định mới xem xét thư mục tăng dung lượng nhanh.

## Ví dụ quy trình bàn giao

Chủ máy nối Android với Windows, xác nhận quyền, mở ứng dụng cần kiểm tra từ máy tính rồi đánh dấu thời gian cuộn danh sách. Device Manager hiển thị thời lượng quan sát và số liệu có quyền đọc trên Android. Chủ máy xem đề xuất, chọn áp dụng hoặc làm theo hướng dẫn phù hợp với quyền của thiết bị và đo lại. Nếu chỉ thu được dữ liệu Windows, hệ thống ghi rõ thiếu số đo Android. Kết thúc phiên phải dừng điều khiển do ứng dụng quản lý và xóa kết quả khỏi phiên.
