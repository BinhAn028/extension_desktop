# SRS — Device Manager

**Dự án `manage` · Phiên bản 1.1 · 25/12/2026 · Đề xuất yêu cầu phần mềm**

Ứng dụng giúp chủ máy trả lời ba câu hỏi. Dữ liệu nào đang chiếm chỗ? Tài nguyên nào đang làm máy chậm? Thay đổi vừa thực hiện có cải thiện được tình hình không?

## 1. Phạm vi và cách dùng

Người dùng chọn đúng thiết bị, xem các phép kiểm tra khả dụng, chạy phân tích, xem bằng chứng rồi chọn từng gợi ý để ứng dụng xử lý hoặc hướng dẫn thực hiện. Sau mỗi thay đổi, người dùng có thể đo lại trong cùng phiên. Kỹ thuật viên có thể hỗ trợ khi chủ máy đồng ý. Chỉ phân tích thiết bị đã được chủ máy xác thực và cấp quyền theo cơ chế của nền tảng.

| Tình huống | Màn hình bắt đầu | Kết quả người dùng cần nhận |
|---|---|---|
| Sắp đầy ổ đĩa | Dung lượng | Thư mục, loại tệp, tệp lớn nhất và phần dung lượng chưa phân tích được |
| Chậm hoặc giật | Ứng dụng và hiệu năng | Tiến trình tiêu thụ CPU, RAM, đọc ghi kéo dài và tình trạng toàn máy cùng thời điểm |
| Tải chậm | Mạng | Phân biệt kết nối cục bộ, phân giải tên, độ trễ và tốc độ truyền |
| Máy nóng, pin tụt nhanh | Phần cứng | Trạng thái nguồn, nhiệt, tải máy và phép kiểm tra liên quan |
| Muốn kiểm tra ứng dụng bị chậm | Điều khiển màn hình | Mở ứng dụng, thao tác bằng chuột và bàn phím từ máy tính, đối chiếu độ trễ và số đo khả dụng |
| Muốn biết tối ưu có hiệu quả | So sánh | Số đo trước và sau, điều kiện đo khác nhau và phần chưa thể kết luận |

**Mặc định đề xuất** kế thừa cách xử lý cục bộ từ project `password`. Không cần tài khoản ứng dụng, cơ sở dữ liệu, lịch sử, báo cáo trên đĩa hay máy chủ quản lý. Mọi số đo, lựa chọn và kết quả so sánh chỉ tồn tại trong phiên. Hai dự án độc lập. Không tích hợp chức năng mở khóa.

## 2. Khả năng theo nền tảng

Đây là phạm vi thiết kế cho ứng dụng thông thường. Mỗi chức năng phải kiểm tra khả năng thực tế theo phiên bản, quyền, phần cứng và cách kết nối. Không suy ra quyền truy cập chỉ vì đã cắm USB.

| Chức năng | Windows | macOS | Android | iPhone / iOS |
|---|---|---|---|---|
| Quét tệp | Ổ và thư mục đọc được | Vùng được cấp quyền | Thư mục người dùng chọn, nội dung được cấp quyền [D1] | Vùng của ứng dụng và thư mục được chia sẻ qua bộ chọn [I1] |
| RAM và CPU theo ứng dụng | Tiến trình truy vấn được [W1] | Tiến trình có thể đọc, đối chiếu Activity Monitor [M1] | Ứng dụng thường chỉ đọc được bộ nhớ của tiến trình cùng UID trên Android 10 trở lên [D2] | Đo ứng dụng kiểm tra của mình. Không cung cấp danh sách RAM của mọi ứng dụng khác [I2] |
| Dung lượng cài đặt | Theo thông tin hệ thống nếu có | Gói ứng dụng và dữ liệu xác định được | Thống kê gói khác khi đủ quyền truy cập sử dụng [D3] | Hướng dẫn xem Cài đặt → Cài đặt chung → Dung lượng iPhone [I3] |
| Mạng và đo tốc độ | Tại máy | Tại máy | Chạy trên điện thoại | Chạy trên điện thoại khi ứng dụng hoạt động |
| Phần cứng | Chỉ số hệ thống và trình điều khiển cho phép | Chỉ số hệ thống cho phép | Theo API, hãng và cảm biến | Theo API công khai và kiểm tra tương tác |

Từng thẻ hiển thị nguồn và thời điểm đo. Phân biệt **đã đo**, **một phần**, **cần cấp quyền**, **không hỗ trợ**, **mất kết nối** và **chưa chạy**. Khi không đo được, hiển thị lý do và cách kiểm tra thủ công. Không thay dữ liệu thiếu bằng số 0 hoặc kết quả “tốt”.

## 3. Dung lượng lưu trữ

| ID | Yêu cầu |
|---|---|
| STO-01 | Chọn ổ, một hoặc nhiều thư mục trong phạm vi cho phép. Hiển thị tổng, đã dùng, còn trống của ổ nếu đọc được. Tách tổng tệp đã quét khỏi dung lượng đã dùng của toàn ổ. |
| STO-02 | Chuyển giữa cây thư mục, loại nội dung, phần mở rộng, danh sách tệp lớn và ứng dụng khi có thông tin. Dùng chung kết quả quét trong RAM. Giữ bộ lọc khi đổi chế độ. |
| STO-03 | Cây thư mục cộng cả cấp con. Hiển thị số tệp, tổng kích thước, phần trăm so với thư mục cha và tệp lớn nhất. Cho phép đi sâu, quay lại và xem riêng tệp ngay tại cấp hiện tại. |
| STO-04 | Phân loại ảnh, video, âm thanh, tài liệu, tệp nén, bộ cài, mã nguồn, nhật ký và khác. Chuẩn hóa hoa thường, có nhóm không phần mở rộng và nhóm chưa xác định. Không mở nội dung để đoán định dạng. |
| STO-05 | Mặc định xếp kích thước giảm dần theo byte trước khi làm tròn. Cho phép đảo chiều, xếp theo tên, ngày sửa, số tệp hoặc tổng nhóm. Khi bằng nhau, dùng đường dẫn làm khóa phụ ổn định. |
| STO-06 | Lọc theo tên, đường dẫn, loại, khoảng kích thước và ngày sửa. Có lựa chọn 100 MiB, 1 GiB, 5 GiB và tự nhập. Chọn một nhóm để xem các tệp thành phần, đường dẫn, kích thước và ngày sửa. |
| STO-07 | Hiển thị tiến độ bằng số tệp, số byte, thư mục hiện tại, số mục bỏ qua. Hỗ trợ hủy và quét lại. Khi chưa biết tổng, không hiển thị phần trăm giả. Kết quả dở dang phải có nhãn. |
| STO-08 | Không bám theo liên kết gây vòng lặp. Loại trừ gốc quét lồng nhau. Với hard link, nếu có mã định danh tệp trên cùng ổ thì chỉ cộng tệp một lần vào tổng duy nhất. Nếu thiếu, nêu nguy cơ đếm trùng. |
| STO-09 | Tách kích thước logic và dung lượng cấp phát nếu hệ điều hành cung cấp. Không tự tải tệp đám mây. Tệp bị từ chối, đã biến mất hoặc chưa tải được liệt kê riêng. Không coi kích thước logic là dung lượng chắc chắn giải phóng được. |

**Ví dụ nghiệm thu** với một thư mục chứa video 2 GiB, hai tệp PDF 300 MiB và 100 MiB cùng một tệp không đuôi 50 MiB. Tổng logic là 2.498 MiB. Nhóm PDF chiếm 400 MiB. Lọc từ 300 MiB trả về hai tệp, video đứng đầu. Đổi cách nhóm không quét lại.

## 4. Ứng dụng đang chạy, chạy nền và RAM

| ID | Yêu cầu |
|---|---|
| APP-01 | Tách danh sách đang chạy và đã cài. Phân biệt đang hiển thị, chạy nền, dịch vụ và chưa xác định khi hệ điều hành cung cấp trạng thái. Không mặc định tiến trình không có cửa sổ là ứng dụng gây chậm. |
| APP-02 | Hiện tên, PID, CPU, RAM đang dùng, đọc/ghi mỗi giây, dung lượng cài đặt, dữ liệu và bộ nhớ đệm khi có. Tách rõ MiB RAM với GiB lưu trữ. Không gán dữ liệu thư mục dùng chung cho một ứng dụng khi chưa xác định được chủ sở hữu. |
| APP-03 | Đề xuất lấy mẫu mỗi 2 giây khi màn hình theo dõi mở, giữ tối đa 5 phút. Cho tạm dừng, lọc, sắp xếp, xem tức thời, trung vị và đỉnh. Định danh theo PID và thời điểm khởi chạy nếu có để tránh ghép nhầm khi PID được tái sử dụng. |
| APP-04 | Gộp nhiều tiến trình của cùng ứng dụng khi xác định được quan hệ. Cho xem từng tiến trình. Ghi tên phép đo bộ nhớ, cảnh báo phần dùng chung và không suy tổng RAM hệ thống bằng cộng các tiến trình. |
| APP-05 | Đối chiếu tải tiến trình với CPU toàn máy, áp lực bộ nhớ, bộ nhớ khả dụng, swap và tốc độ ổ đĩa khi có. Không coi RAM trống thấp là bằng chứng duy nhất của thiếu RAM. |
| APP-06 | Với Android có thể bổ sung chế độ kỹ thuật qua ADB khi chủ máy chủ động cấp quyền, chỉ đọc thống kê chẩn đoán được phép [D4]. Phải dùng được chế độ cơ bản khi không có ADB. Với iOS, hướng dẫn kiểm tra trong Cài đặt khi không có số liệu trực tiếp. |

## 5. Điều khiển và đo hiệu năng

### 5.1. Điều khiển màn hình và thao tác ứng dụng từ máy tính

Đây là chức năng chính. Chủ máy có thể chọn một thiết bị, mở phiên điều khiển, dùng chuột và bàn phím của máy tính thao tác trực tiếp trong ứng dụng cần kiểm tra. Phải phân biệt **điều khiển được**, **chỉ xem**, **chỉ đo tại máy** và **chưa hỗ trợ**. Gửi lệnh đo đơn thuần không đạt tiêu chí điều khiển.

| Máy điều khiển → thiết bị đích | Phương án triển khai | Giới hạn |
|---|---|---|
| Windows hoặc Mac → Android | Ưu tiên tích hợp scrcpy qua USB trong cửa sổ riêng do ứng dụng quản lý [R1]. Windows có thể dùng Phone Link trên mẫu máy phù hợp [R2]. | Chủ máy xác nhận máy tính và quyền cần thiết. Nếu chỉ xem được thì tắt điều khiển. Không tự bật gỡ lỗi. |
| Mac → iPhone | Chuyển sang cửa sổ Phản chiếu iPhone của Apple [R3]. Hướng dẫn kiểm tra điều kiện và quay về bảng số đo. | Cần Mac Apple silicon hoặc T2, macOS 15+, iOS 18+, cùng Tài khoản Apple có xác thực hai yếu tố, Wi-Fi và Bluetooth, iPhone có mật mã, ở gần và khóa khi phản chiếu. Kiểm tra thêm tình trạng hỗ trợ theo khu vực. |
| Windows → iPhone | Chưa hỗ trợ điều khiển toàn màn hình trong thiết kế này. Đọc dung lượng, pin và phiên bản qua USB khi chủ máy đã chọn Tin cậy, hoặc dùng Mac phù hợp để điều khiển. | Không hiển thị nút điều khiển khả dụng chỉ vì nhận diện được iPhone qua USB. |
| Windows → Windows | Mở Quick Assist khi hai bên đồng ý [R4]. | Quyền chia sẻ màn hình và quyền điều khiển là hai bước riêng. Có thể cần tài khoản và Internet của dịch vụ. |
| Mac → Mac | Dùng Screen Sharing của macOS khi chủ máy cho phép [R5]. | Chỉ dùng quyền đã cấu hình. Không tự mở chia sẻ hệ thống. |
| Windows → Mac hoặc Mac → Windows | Đưa vào khảo sát tương thích sau bản đầu. | Mặc định đo tại máy, không cam kết điều khiển chéo. |

| ID | Yêu cầu |
|---|---|
| REM-01 | Hiển thị đúng cặp máy, công cụ cần có, quyền, cách kết nối và thiết bị đích trước khi mở phiên. Không tự tải, cài hoặc nâng quyền công cụ. |
| REM-02 | Hỗ trợ mở ứng dụng, chọn mục, cuộn, nhập văn bản thử, quay lại và đổi ứng dụng theo khả năng công cụ. Tôn trọng nội dung được bảo vệ. Không thu phím, ghi hình, chụp màn hình, đồng bộ clipboard tự động hoặc lưu nội dung phiên trong Device Manager. |
| REM-03 | Cung cấp bảng đo bên cạnh cửa sổ điều khiển. Người dùng đánh dấu bắt đầu và kết thúc tác vụ, ví dụ mở ứng dụng rồi cuộn danh sách. Ghi thời lượng quan sát, CPU, RAM và mạng khả dụng trong cùng khoảng. Nếu ứng dụng đo bị hệ điều hành tạm dừng, đánh dấu khoảng trống. |
| REM-04 | Phân biệt thời gian do người dùng bấm mốc, độ trễ đường truyền và thời gian xử lý nội bộ có số đo trực tiếp. Không công bố FPS, thời gian khởi động chính xác hoặc RAM của ứng dụng khác nếu thiếu nguồn. Khi cần, lặp lại tác vụ tại máy để đối chiếu chi phí phản chiếu. |
| REM-05 | Với phiên quản lý trực tiếp, có nút dừng, ngắt đầu vào khi mất kết nối và không tự nối lại. Với công cụ ngoài, hiển thị cách kết thúc trong chính công cụ, cảnh báo khi rời Device Manager và không báo đã ngắt nếu chưa xác nhận. Không tự động chuyển quyền giữa các thiết bị. |

**Ranh giới tích hợp** — Bản đầu dùng cửa sổ điều khiển riêng. Các phiên bàn giao cho công cụ ngoài tuân theo xác thực, quy tắc lưu trữ và vòng đời của công cụ đó. Device Manager không giả định có API đọc màn hình hay trạng thái của công cụ ngoài. Phiên điều khiển và phiên đo có quyền độc lập.

### 5.2. Chạy bài đo chủ động

- **Tại máy** chạy ứng dụng trên thiết bị cần đo. Trên máy tính có thể phân tích ngay máy đang dùng. Điện thoại cần ứng dụng tương ứng để đo hiệu năng cục bộ.
- **Từ máy tính** chọn một thiết bị đã ghép nối và gửi yêu cầu chạy bài đo định sẵn. Ví dụ, khi chọn iPhone, phép đo CPU, mạng và thời gian phản hồi đều chạy trên iPhone. Máy tính nhận tiến độ và kết quả. Không lấy số đo của máy tính để điền cho điện thoại.

### 5.3. Ghép nối riêng cho bài đo qua LAN

| ID | Yêu cầu |
|---|---|
| CTL-01 | Ghép nối trên mạng nội bộ bằng mã dùng một lần và xác nhận tại thiết bị đích. Hiển thị tên hai máy, quyền yêu cầu và thời hạn phiên. Mã hết hạn sau 2 phút hoặc ngay khi dùng. Không cần máy chủ Internet. |
| CTL-02 | Dùng kênh mã hóa và cơ chế xác thực hai đầu từ thư viện tiêu chuẩn. Xác minh đúng phiên trên hai thiết bị. Không lưu khóa ghép nối lâu dài. Từ chối yêu cầu chưa xác nhận, hết hạn, lặp lại hoặc gửi đến sai thiết bị. |
| CTL-03 | Trong kênh đo, máy điều khiển chỉ được chọn bài đo, xem phạm vi và chi phí, bắt đầu, hủy, xem tiến độ và đo lại. Máy đích hiển thị trạng thái và luôn có nút dừng. Không cấp quyền thực thi lệnh tùy ý, điều khiển ứng dụng khác hoặc đọc tệp từ xa. |
| CTL-04 | Yêu cầu xác nhận riêng trên máy đích trước bài đo có tải cao, ghi tệp tạm hoặc dùng dữ liệu Internet. Chỉ trả về số liệu tổng hợp, không gửi đường dẫn, danh sách tệp hay nội dung cá nhân. |
| CTL-05 | Mỗi máy chỉ chạy một bài tải tại một thời điểm. Đổi máy, rút quyền, mất kết nối hoặc ứng dụng di động không còn hoạt động thì dừng bài đo, đánh dấu chưa hoàn tất và loại bỏ phản hồi muộn. Không tự tiếp tục khi kết nối lại. |
| CTL-06 | Chế độ đo qua LAN yêu cầu ứng dụng hỗ trợ đang mở trên máy đích. Nếu hệ thống chặn kết nối nội bộ, cho phép dùng tại máy. Không tự mở cổng công khai, thay đổi tường lửa hay tạo dịch vụ chạy nền thường trực. |

### 5.4. Danh mục phép đo

Các giới hạn dưới đây là giá trị khởi điểm để thử nghiệm. Cho biết thời lượng, lượng dữ liệu tối đa và tác động trước khi bắt đầu.

| ID | Phép đo | Cách đo và đầu ra |
|---|---|---|
| BEN-01 | CPU | Khối lượng tính toán cố định một luồng và nhiều luồng, tối đa 10 giây mỗi chế độ. Hiện thao tác/giây, số luồng, phiên bản bài đo và trạng thái nhiệt. |
| BEN-02 | RAM | Sao chép vùng đệm giới hạn trong RAM, trả MiB/s. Giảm kích thước hoặc bỏ qua nếu thiếu bộ nhớ. Không cố dùng hết RAM để xác định giới hạn. |
| BEN-03 | Đọc/ghi lưu trữ | Mặc định chỉ xem thống kê sẵn có. Phép đo chủ động tùy chọn dùng tệp thử riêng tối đa 64 MiB do ứng dụng tạo, xác nhận trước, kiểm tra chỗ trống và dọn trong mọi đường kết thúc bình thường. Không ghi đè tệp có sẵn. Ghi rõ ảnh hưởng của bộ nhớ đệm. |
| BEN-04 | Độ phản hồi | Đo thời gian xử lý thao tác chuẩn trong ứng dụng kiểm tra trên máy đích, báo trung vị và phân vị 95 cùng số mẫu. Tách riêng độ trễ truyền lệnh. Không suy rộng thành tốc độ của mọi ứng dụng. |
| BEN-05 | Đo lại | Giữ hai kết quả trong RAM. Chạy cùng cấu hình và hiển thị chênh lệch tuyệt đối, phần trăm, chiều tốt hơn. Nếu mốc bằng 0, không tính phần trăm. Khi khác thiết bị, phiên bản bài đo hoặc chế độ nguồn, cảnh báo trước khi so sánh. |
| BEN-06 | Bảo vệ thiết bị | Dừng khi người dùng hủy, hệ thống cảnh báo nhiệt nghiêm trọng, thiếu tài nguyên hoặc mất quyền [D5] [I4]. Nếu không đọc được tình trạng nhiệt, giới hạn ở bài ngắn và không chạy lặp tự động. |

Bài ghi tạm là ngoại lệ riêng cho phép đo ổ đĩa, mặc định tắt. Khi người dùng yêu cầu tuyệt đối không ghi đĩa, ẩn bài ghi và vẫn dùng các phép đo khác. Sau sự cố, chỉ đề nghị dọn tệp kiểm tra do ứng dụng nhận diện chắc chắn trong vùng riêng. Không quét xóa tệp tạm chung.

## 6. Mạng

| ID | Yêu cầu |
|---|---|
| NET-01 | Xác định đường truyền đang sử dụng trên máy đích, Wi-Fi, Ethernet, di động, VPN hoặc chưa xác định. Nếu được phép, hiển thị tín hiệu, tốc độ liên kết, băng tần, kênh và giao diện. Phân biệt tốc độ liên kết và tốc độ truyền thực tế. |
| NET-02 | Kiểm tra từng bước gồm giao diện, tuyến mặc định, DNS, kết nối HTTPS đến đích kiểm tra và phản hồi dịch vụ. Hiện bước lỗi cùng thời gian. Nếu một kiểu kiểm tra bị chặn, không kết luận toàn bộ Internet bị mất. |
| NET-03 | Đo độ trễ đến máy ghép nối trong LAN và điểm đo Internet riêng. Ghi đích, phương thức, số lần gửi/nhận, trung vị, phân vị 95 và dao động độ trễ. Tách tỷ lệ yêu cầu hết hạn khỏi mất gói đo được. |
| NET-04 | Đo tải xuống và tải lên theo Mbps bằng dữ liệu thử. Chọn rõ LAN hay Internet. Mặc định chỉ chạy khi được yêu cầu, báo trước điểm đo, giới hạn 25 MiB tổng lưu lượng dữ liệu thử hoặc 15 giây mỗi lượt, dừng khi chạm ngưỡng đầu tiên. Xin xác nhận riêng với mạng tính phí. |
| NET-05 | Không có điểm đo Internet được cấu hình hoặc không có mạng ngoài thì báo chưa đo được. Đo LAN giữa hai máy đã ghép nối vẫn dùng được khi mạng nội bộ cho phép. Không tải tệp cá nhân hoặc tự quét các máy lân cận. |

Trên Windows có thể tái sử dụng phần đọc kết nối và chẩn đoán trong `wifi/src/WifiManager.Core` sau khi kiểm tra tương thích. Chỉ cần thông tin kết nối và tín hiệu. Không đọc mật khẩu đã lưu, sửa cấu hình mạng hoặc tự đổi điểm truy cập.

## 7. Phần cứng

| ID | Hạng mục | Kết quả và giới hạn |
|---|---|---|
| HW-01 | Tổng quan | Model, phiên bản hệ điều hành, CPU, số lõi, RAM, dung lượng ổ, GPU và màn hình khi có thông tin. Không thu thập số sê-ri hoặc IMEI. |
| HW-02 | Pin, nguồn và nhiệt | Mức pin, sạc, nguồn điện, chế độ tiết kiệm, chu kỳ và tình trạng pin khi có. Trạng thái nhiệt khác nhiệt độ đo bằng °C. Không quy đổi mức cảnh báo thành nhiệt độ giả. |
| HW-03 | Lưu trữ | Dung lượng trống, tình trạng ổ do hệ thống công bố, SMART nếu truy cập được. Nếu không có dữ liệu, hiển thị chưa xác minh. Không ghi thử lên vùng dữ liệu người dùng. |
| HW-04 | Thiết bị tương tác | Chủ máy tự kiểm tra bàn phím, chuột, cảm ứng, loa, micrô, rung và cảm biến được hỗ trợ. Chỉ kiểm tra đầu vào khi cửa sổ được chọn. Micrô chỉ đo mức tín hiệu sau cấp quyền, không ghi âm. |
| HW-05 | Kết quả | Phân biệt hệ thống báo lỗi, người dùng xác nhận bất thường, đạt bài thử, bỏ qua và không hỗ trợ. Bài thử đạt không chứng minh toàn bộ linh kiện không có lỗi. |

## 8. Chọn và thực hiện tối ưu

Mỗi đề xuất gồm bằng chứng, phạm vi đo, việc có thể làm, ảnh hưởng, mức ưu tiên và nút kiểm tra lại. Ưu tiên cảnh báo có nguy cơ mất dữ liệu hoặc quá nhiệt, sau đó mới xét tác vụ chậm và dọn dung lượng. Không tự xóa tệp, dừng tiến trình, gỡ ứng dụng, thay đổi dịch vụ hay sửa cấu hình.

| ID | Dấu hiệu | Cách xử lý đề xuất |
|---|---|---|
| OPT-01 | Ổ sắp đầy, nhóm video hoặc bộ cài chiếm nhiều dung lượng | Hiển thị nhóm và tệp cụ thể. Cho xem vị trí và chọn từng tệp theo OPT-06. Chỉ báo dung lượng đã giải phóng sau khi đo lại. |
| OPT-02 | Ứng dụng có tải kéo dài đồng thời toàn máy chịu áp lực RAM hoặc CPU | Hiển thị khoảng thời gian, đỉnh và trung vị. Cho chọn ứng dụng ít dùng, nhắc lưu công việc và yêu cầu đóng bình thường khi được phép. Không khuyên đóng dịch vụ hệ thống. |
| OPT-03 | Tốc độ LAN ổn, truy vấn DNS hoặc kết nối Internet chậm | Ghi rõ điểm chậm quan sát được. Đề xuất thử lại cùng đích trên kết nối khác trước khi kết luận nguyên nhân. |
| OPT-04 | Mức nhiệt ảnh hưởng đến hiệu năng | Hoãn bài tải, để thiết bị hạ nhiệt rồi đo lại trong điều kiện tương đương. |
| OPT-05 | Thiếu quyền hoặc mẫu đo quá ngắn | Nêu giới hạn và bước kiểm tra bổ sung. Không gán điểm sức khỏe hoặc dự đoán phần trăm tăng tốc thiếu căn cứ. |

### 8.1. Thao tác trên từng gợi ý

Mỗi dòng hiển thị thiết bị, đối tượng, lý do, số đo hiện tại, hành động, tác động và khả năng hoàn tác. Người dùng có thể **Áp dụng** ngay một dòng, đánh dấu nhiều dòng rồi chọn **Áp dụng mục đã chọn (N)** hoặc **Bỏ qua** từng gợi ý trong phiên. Bấm áp dụng mở bản xem trước. Chỉ xác nhận cuối cùng mới thực hiện thay đổi.

| Ví dụ | Hành động người dùng có thể chọn | Cách kiểm chứng |
|---|---|---|
| Bộ cài cũ trong Downloads | Chọn từng tệp → Chuyển vào Thùng rác | Kiểm tra tệp được chuyển và đo lại dung lượng trống. Thùng rác có thể vẫn chiếm chỗ. |
| Ứng dụng ít dùng đang chiếm nhiều RAM | Lưu công việc → Yêu cầu đóng bình thường | Kiểm tra ứng dụng đã thoát và đo lại RAM, CPU toàn máy |
| Ứng dụng mở cùng hệ thống | Mở cài đặt khởi động → Chủ máy tự tắt mục mong muốn | Đọc lại cấu hình nếu có quyền, nếu không thì ghi nhận chủ máy xác nhận |
| Thiết bị quá nóng | Dừng bài đo do Device Manager đang chạy | Kiểm tra bài đo đã dừng và đọc lại trạng thái nhiệt |
| Kết nối chậm | Kiểm tra lại DNS hoặc đo lại mạng sau khi chủ máy đổi kết nối | So sánh cùng đích và phương thức, giữ điều kiện đồng ý tại NET-04 |

| ID | Yêu cầu thực thi |
|---|---|
| OPT-06 | Mặc định không chọn sẵn. Cho chọn độc lập từng gợi ý và từng tệp hoặc ứng dụng bên trong. Nhóm chọn một phần phải hiện số lượng. Bỏ chọn hết thì vô hiệu hóa nút áp dụng hàng loạt. Áp dụng riêng một dòng không chạy các dòng khác đang đánh dấu. |
| OPT-07 | Phân loại “Áp dụng trực tiếp”, “Mở cài đặt”, “Hướng dẫn”, “Cần quyền” hoặc “Không hỗ trợ”. Chỉ mục thực thi trực tiếp mới có ô chọn hàng loạt. Các mục khác có hành động riêng và lý do. Mở cài đặt chưa tính là hoàn thành. |
| OPT-08 | Xem trước toàn bộ mục đã chọn kể cả mục bị bộ lọc ẩn. Nêu đối tượng, số lượng, tác động, rủi ro, cách khôi phục và tổng ước tính sau khi loại trùng. Chặn thao tác xung đột. Cho bỏ từng mục hoặc hủy. Nếu đổi lựa chọn, phải cập nhật lại bản xem trước và xác nhận. |
| OPT-09 | Ngay trước khi chạy, kiểm tra lại đúng máy, quyền, định danh và trạng thái của từng đối tượng. Nếu tệp đã đổi, PID bị dùng lại hoặc số đo không còn phù hợp, bỏ qua và đề nghị phân tích lại. Không thay mục đã chọn bằng mục khác cùng tên. |
| OPT-10 | Chỉ chuyển tệp người dùng chọn vào Thùng rác nếu nền tảng hỗ trợ khôi phục. Không xóa vĩnh viễn, dọn Thùng rác, xử lý tệp hệ thống hoặc ép dừng tiến trình. Tôn trọng hộp thoại lưu tài liệu. Người dùng hủy đóng thì giữ ứng dụng và ghi nhận đã hủy. |
| OPT-11 | Thực hiện tuần tự, khóa nút chạy lặp. Cho dừng các mục còn lại. Lỗi riêng lẻ không chặn mục độc lập. Dừng cả lượt khi đổi máy, mất phiên hoặc mất quyền chung. Không tự chạy lại mục đã thành công. |
| OPT-12 | Hiển thị từng kết quả gồm hoàn tất, chưa xác minh, đã hủy, bỏ qua hoặc lỗi kèm lý do. Cho thử lại riêng mục lỗi sau khi kiểm tra và xác nhận lại. Đo lại sau lượt chạy, tách thay đổi quan sát được khỏi ước tính. Nếu nhiều mục cùng chạy, không gán toàn bộ cải thiện cho từng mục. |
| OPT-13 | Đưa ra cách phục hồi phù hợp theo từng mục, ví dụ mở Thùng rác để khôi phục. Không hứa khôi phục phiên làm việc khi mở lại ứng dụng. Kết thúc phiên chỉ xóa lựa chọn và số đo trong RAM, không đảo ngược thay đổi đã thực hiện. |

### 8.2. Quyền xử lý theo thiết bị

- **Windows và macOS** ưu tiên xử lý trực tiếp tại máy cho tệp người dùng có thể chuyển vào Thùng rác, yêu cầu đóng ứng dụng thông thường và dừng bài đo của Device Manager. Khi thiếu quyền, chuyển sang hướng dẫn.
- **Android và iOS** ưu tiên thao tác trong phạm vi ứng dụng được cấp phép và dừng bài đo của chính ứng dụng. Đối với dữ liệu hoặc tiến trình của ứng dụng khác, hướng dẫn chủ máy qua tính năng hệ thống. Chỉ hiện nút áp dụng trực tiếp khi xác minh được khả năng thực hiện.
- **Khi điều khiển từ máy tính** chủ máy có thể thao tác trên giao diện thiết bị đích nếu nền tảng cho phép. Kênh đo LAN không nhận lệnh sửa tệp hoặc đóng ứng dụng. Quyền xem màn hình không thay cho xác nhận tối ưu. Không tự động hóa thao tác bấm xác nhận.

## 9. Giao diện, kiến trúc và chức năng bổ sung

**Điều hướng chính** — Tổng quan · Dung lượng · Ứng dụng · Điều khiển · Hiệu năng · Mạng · Phần cứng · Đề xuất. Thanh trên cùng luôn hiện thiết bị đích, chế độ kết nối, trạng thái quyền và nút dừng. Đổi thiết bị phải kết thúc tác vụ cũ trước khi nhận dữ liệu mới.

- **Desktop** đề xuất C#/.NET và Avalonia trên Windows, macOS. Tách giao diện, bộ tổng hợp số đo, bộ quy tắc đề xuất và lớp đọc dữ liệu theo nền tảng. Công cụ điều khiển chạy riêng.
- **Mobile** đề xuất Kotlin trên Android và Swift trên iOS cho quét dữ liệu được phép, đo tại máy và kết nối phiên LAN. Cài ứng dụng đo là tùy chọn khi chỉ dùng công cụ phản chiếu đã hỗ trợ.
- **Quét lớn** dùng hàng đợi có giới hạn, tổng hợp tăng dần và danh sách ảo hóa. Khi gần vượt ngân sách RAM, dừng có thông báo hoặc chỉ giữ tổng nhóm và danh sách tệp lớn nhất. Báo rõ phần mất chi tiết và cho quét lại thư mục hẹp hơn. Không âm thầm ghi chỉ mục ra đĩa.
- **Bổ sung sau bản đầu** gồm tìm ứng viên tệp trùng theo kích thước và tên, xác minh nội dung chỉ khi có quyền và người dùng chọn, xem ứng dụng khởi động cùng máy, phát hiện thư mục tăng nhanh giữa hai lượt quét trong phiên và hướng dẫn kiểm tra cập nhật. Không tự xóa cả khi phát hiện bản trùng.
- **Trợ năng và riêng tư** hỗ trợ bàn phím, chữ phóng lớn, đơn vị nhất quán và trạng thái bằng chữ. Khi kết thúc phiên, giải phóng mẫu đo, dữ liệu quét và thông tin ghép nối. Không ghi đường dẫn riêng tư hoặc nội dung màn hình vào nhật ký.

## 10. Nghiệm thu

Các tiêu chí dưới đây là kịch bản dự kiến. Mỗi lần đánh giá ghi rõ phiên bản hệ điều hành, model, quyền, công cụ và trạng thái bằng văn bản. Tách trường hợp chưa đo được khỏi kết quả kiểm tra thành công.

| ID | Tình huống | Điều kiện đạt |
|---|---|---|
| AC-01 | Đổi nhóm, đảo thứ tự, lọc trên bộ dữ liệu ở mục 3 | Đúng tổng, đúng số dòng, không quét lại. |
| AC-02 | Chọn thư mục lồng nhau, liên kết vòng, thư mục bị từ chối | Không lặp vô hạn, không cộng hai lần phần giao, chỉ rõ thiếu dữ liệu. |
| AC-03 | Hủy quét hoặc đạt ngưỡng RAM | Giao diện còn phản hồi, có nhãn kết quả một phần, có thể bắt đầu lại. |
| AC-04 | Ứng dụng nhiều tiến trình và PID được tái sử dụng | Không nhập nhầm lịch sử, phân biệt CPU, RAM và kích thước lưu trữ. |
| AC-05 | Android không cấp quyền bổ sung hoặc iOS không có số liệu ứng dụng khác | Hiển thị giới hạn đúng, không dựng bảng RAM giả. |
| AC-06 | Android đã cấp quyền điều khiển từ máy tính | Mở ứng dụng, cuộn, nhập văn bản thử, quay lại, đánh dấu thời lượng, dừng phiên. |
| AC-07 | Mac đủ điều kiện điều khiển iPhone, sau đó mở khóa iPhone | Dùng được công cụ Apple, hướng dẫn xác nhận phiên đã dừng. Không điền mẫu giả khi mất số đo. |
| AC-08 | Windows kết nối iPhone hoặc chủ máy chỉ cho xem | Không cho thao tác đầu vào. Vẫn có phương án đo cục bộ. |
| AC-09 | Bấm lệnh đo, chưa cấp quyền điều khiển màn hình | Chỉ chạy bài đo đã đồng ý. Không phát sinh quyền điều khiển. |
| AC-10 | Đổi máy, mất kết nối hoặc hủy khi đang đo | Hủy tác vụ do ứng dụng quản lý, bỏ phản hồi muộn, báo rõ nếu phải tự đóng công cụ ngoài. |
| AC-11 | Mạng nội bộ hoạt động nhưng không có Internet | Đo LAN riêng, nêu bước lỗi kết nối ngoài, không báo tốc độ Internet bằng 0. |
| AC-12 | Đạt hạn mức truyền hoặc người dùng từ chối mạng tính phí | Dừng đúng ngưỡng hoặc không bắt đầu truyền. |
| AC-13 | Không có cảm biến, máy báo quá nhiệt hoặc người dùng từ chối micrô | Không kết luận phần cứng hỏng do thiếu quyền. Dừng tải khi có cảnh báo nghiêm trọng. |
| AC-14 | Từ chối ghi tệp thử, sau đó kiểm tra luồng hủy khi đã đồng ý | Lượt từ chối không tạo tệp. Lượt hủy dọn đúng tệp thử, không ảnh hưởng dữ liệu khác. |
| AC-15 | So sánh số đo có giá trị gốc bằng 0 hoặc khác điều kiện | Không chia cho 0, ghi rõ khác biệt và không kết luận tăng tốc vô căn cứ. |
| AC-16 | Đóng và mở lại ứng dụng | Không còn kết quả và phiên ghép nối. Không tự khôi phục quyền điều khiển. |
| AC-17 | Đánh dấu A và B rồi chọn áp dụng riêng C | Chỉ C xuất hiện trong xác nhận và được thực hiện. A và B vẫn chờ. |
| AC-18 | Chọn hai trong năm tệp, đổi bộ lọc, xem trước rồi hủy | Xem đủ hai tệp kể cả tệp bị ẩn. Không có thay đổi sau khi hủy. |
| AC-19 | Một mục thành công, một tệp đã thay đổi, một ứng dụng từ chối đóng | Báo riêng từng kết quả. Không ép đóng hoặc chạy lại mục thành công. |
| AC-20 | Một gợi ý chỉ mở cài đặt, một mục thiếu quyền và một mục thực thi được | Chỉ mục thực thi được tham gia lượt áp dụng. Mở cài đặt không làm tăng số mục hoàn tất. |
| AC-21 | Chuyển tệp vào Thùng rác nhưng dung lượng trống chưa đổi | Hiện trạng thái đã chuyển, dung lượng trống không đổi và cách khôi phục tệp. |
| AC-22 | Dừng giữa lượt hoặc mất kết nối | Không chạy mục kế tiếp. Giữ kết quả đã xác minh trong phiên, đánh dấu phần chưa rõ, không tự nối lại. |

## 11. Nguồn đối chiếu

- [D1] [Android Storage Access Framework](https://developer.android.com/training/data-storage/shared/documents-files)
- [D2] [Android ActivityManager](https://developer.android.com/reference/android/app/ActivityManager)
- [D3] [Android StorageStatsManager](https://developer.android.com/reference/android/app/usage/StorageStatsManager)
- [D4] [Android — Công cụ đánh giá bộ nhớ](https://developer.android.com/topic/performance/memory/guide/tools-overview)
- [D5] [Android PowerManager](https://developer.android.com/reference/android/os/PowerManager)
- [I1] [Apple — Truy cập thư mục do người dùng chọn](https://developer.apple.com/documentation/uikit/providing-access-to-directories)
- [I2] [Apple — Giới hạn truy cập của ứng dụng iOS](https://support.apple.com/en-sg/guide/security/sec15bfe098e/web)
- [I3] [Apple — Dung lượng iPhone](https://support.apple.com/en-gb/108429)
- [I4] [Apple — Trạng thái nhiệt](https://developer.apple.com/documentation/foundation/processinfo/thermalstate-swift.enum)
- [W1] [Microsoft — Bộ nhớ tiến trình](https://learn.microsoft.com/en-us/windows/win32/psapi/process-memory-usage-information)
- [M1] [Apple — Bộ nhớ trong Activity Monitor](https://support.apple.com/en-lamr/guide/activity-monitor/actmntr1004/mac)
- [R1] [Genymobile — scrcpy](https://github.com/Genymobile/scrcpy)
- [R2] [Microsoft — Thiết bị hỗ trợ Phone Link](https://support.microsoft.com/en-au/windows/apps/phonelink/supported-devices-for-phone-link-experiences)
- [R3] [Apple — Phản chiếu iPhone](https://support.apple.com/vi-vn/120421)
- [R4] [Microsoft — Quick Assist](https://support.microsoft.com/en-gb/windows/apps/solve-pc-problems-remotely-using-quick-assist)
- [R5] [Apple — Screen Sharing](https://support.apple.com/en-sg/guide/mac-help/mh11848/mac/1000)

Xem [lộ trình triển khai](ROADMAP-Device-Manager.md) để biết thứ tự ưu tiên và điều kiện hoàn thành từng giai đoạn.
