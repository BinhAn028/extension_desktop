# SRS — Device Recovery Manager

**Phiên bản 1.2 · 25/12/2026 · Đặc tả yêu cầu phần mềm**

Ứng dụng hướng dẫn chủ máy lấy lại quyền sử dụng thiết bị. Ưu tiên giữ dữ liệu gốc. Nếu đã hết cách giữ dữ liệu, chủ máy có thể chọn phục hồi từ bản sao lưu hoặc thiết lập máy như mới. Ứng dụng chỉ xử lý thông tin phiên trong RAM.

| Thuộc tính | Đặc tả |
|---|---|
| Người dùng | Chủ thiết bị cá nhân quên mã khóa màn hình hoặc mật khẩu đăng nhập |
| Thiết bị cần hỗ trợ | Android, iPhone, Windows 10/11 và macOS |
| Nơi chạy ứng dụng | Máy Windows hoặc Mac còn sử dụng được, có thể khác máy bị khóa |
| Ngôn ngữ | Tiếng Việt, kèm tên nút tiếng Anh khi cần đối chiếu |
| Điều kiện hoàn tất | Chủ máy xác nhận đã qua bước đăng nhập hoặc kích hoạt và sử dụng được máy |
| Lưu trữ | Không cơ sở dữ liệu, không lịch sử, không xuất tệp, không đồng bộ phiên |
| Trạng thái | Yêu cầu sản phẩm. Chưa xác nhận tương thích trên thiết bị thật |

## 1. Mục tiêu và giới hạn

Sản phẩm giúp chủ máy tìm và thực hiện phương án khôi phục chính thức có khả năng giữ dữ liệu cao nhất dựa trên thông tin hiện có. Người dùng phải có thể bắt đầu dù máy bị khóa chưa từng cài phần mềm, không kết nối USB hoặc không rõ phiên bản hệ điều hành.

### 1.1. Cách xác định kết quả

| Trạng thái | Điều kiện xác nhận của chủ máy |
|---|---|
| Dùng lại được, giữ dữ liệu gốc | Đã đăng nhập, mở được dữ liệu cần giữ và hoàn tất yêu cầu đặt mã mới nếu có |
| Dùng lại được, giữ một phần dữ liệu gốc | Đã đăng nhập nhưng chỉ mở được một phần dữ liệu gốc. Gồm cả đặt lại PC bằng “Giữ tệp của tôi” và mất mật khẩu trong chuỗi khóa cũ |
| Dùng lại được, phục hồi từ bản sao lưu | Đã hoàn tất thiết lập và kiểm tra dữ liệu phục hồi. Phân biệt đầy đủ và một phần |
| Dùng lại được, thiết lập như mới | Đã hoàn tất kích hoạt và vào được màn hình chính sau khi xóa. Ghi rõ dữ liệu cục bộ đã mất |
| Dùng lại được, chưa xác minh dữ liệu | Đã vào máy nhưng chưa kiểm tra dữ liệu hoặc chưa xác nhận kết quả phục hồi |
| Chưa dùng lại được | Vẫn bị khóa, chờ xác minh, cần quản trị viên hoặc chưa qua kích hoạt |
| Chưa rõ kết quả | Chủ máy dừng hoặc chưa xác nhận kết quả |

Tìm lại đúng PIN ban đầu không phải điều kiện hoàn tất. Việc xóa máy, mở ổ đĩa hoặc mở được trang hỗ trợ chưa đủ để kết luận đã dùng lại được máy.

### 1.2. Giới hạn thao tác

Phần mềm không thu thập, suy đoán hay thử hàng loạt PIN, không can thiệp giới hạn lần thử, không vượt khóa kích hoạt hoặc mã hóa. Mã cũ, thông tin xác minh và khóa khôi phục chỉ được nhập trong giao diện của hệ điều hành hoặc nhà cung cấp. Không cam kết lấy lại PIN gốc.

## 2. Người dùng và quyền thao tác

- **Chủ thiết bị** chọn mục tiêu, cung cấp thông tin không nhạy cảm, tự xác thực với nhà cung cấp và xác nhận kết quả.
- **Kỹ thuật viên hỗ trợ** có thể cùng đọc hướng dẫn khi chủ máy đồng ý. Chủ máy trực tiếp thực hiện các bước xác minh. Ứng dụng không cấp quyền quản trị bổ sung.
- **Thiết bị công ty hoặc trường học** chuyển đến quản trị viên nếu có chính sách quản lý. Phiên bản này không gửi lệnh quản trị từ xa.
- **Ngoài phạm vi** gồm PIN SIM, PIN ngân hàng, mã khóa ứng dụng, Screen Time và mật khẩu bản sao lưu. Khi nhận diện được các loại mã này, dừng luồng khóa màn hình và giải thích đúng loại hỗ trợ cần tìm.

### 2.1. Kiến trúc và môi trường chạy

- **Đề xuất triển khai** dùng C# trên .NET 10 và Avalonia UI. Ưu tiên gói tự chứa cho Windows và gói ứng dụng macOS. Chạy với quyền người dùng thông thường. Không cần dịch vụ nền, máy chủ riêng, tài khoản ứng dụng hoặc phần mềm cài trước trên thiết bị bị khóa.
- **Xử lý cục bộ** gồm giao diện, bộ quy tắc theo nền tảng, trạng thái phiên trong RAM và màn hình kết quả. Quy tắc cùng tài liệu hướng dẫn ngoại tuyến được đóng gói chỉ đọc với phiên bản ứng dụng. Không dùng SQLite hay cơ sở dữ liệu khác.
- **Khi máy tính bị khóa** dùng một máy Windows hoặc Mac khác để xem hướng dẫn. Không giả định có thể khởi chạy ứng dụng từ màn hình đăng nhập của máy bị khóa.
- **Ngoại tuyến** cho phép chọn máy, phân loại, xem hướng dẫn đã đóng gói và kết quả. Chỉ mở trình duyệt theo yêu cầu của chủ máy. Xác minh tài khoản, kích hoạt hoặc tải bộ phục hồi của hãng có thể cần Internet.
- **Phụ thuộc bên ngoài** gồm trình duyệt, trình điều khiển và tiện ích chính hãng khi cần. Các thành phần này có thể lưu lịch sử hoặc tệp riêng. Ứng dụng không tải firmware, tạo bản sao lưu hay tự quản lý các tệp đó.

## 3. Quy tắc chọn phương án

### 3.1. Thứ tự xử lý bắt buộc

1. Xác định đúng màn hình đang hỏi mã. Nếu có thời gian chờ, yêu cầu tôn trọng thời gian hệ thống hiển thị. Không hướng dẫn nhập sai để làm xuất hiện tùy chọn.
2. Nếu máy vẫn vào được bằng cách hợp lệ khác, ưu tiên kiểm tra dữ liệu và sao lưu khi hệ điều hành cho phép. Tránh đề xuất đăng xuất, khởi động lại hoặc xóa máy ở bước này.
3. Kiểm tra ngay phương án có thời hạn trên iPhone và Galaxy. Hiển thị cảnh báo thời hạn trước các tác vụ dài như dò tìm bản sao lưu. Không bắt buộc kết nối USB hoặc hoàn tất kiểm kê dữ liệu để xem hướng dẫn này.
4. Liệt kê các phương thức đăng nhập, đặt lại mã hoặc khôi phục ổ đĩa đúng loại khóa. Chỉ xếp phương án đủ điều kiện vào nhóm có thể thực hiện ngay.
5. Nếu còn thiếu thông tin, đặt câu hỏi có khả năng thay đổi quyết định tiếp theo. Luôn cho phép chọn “Không rõ”. Không dùng giá trị thiếu để kết luận phải xóa máy.
6. Khi hết phương án giữ dữ liệu đã biết, dừng tại màn hình đánh giá dữ liệu và hỗ trợ chính hãng. Chỉ hiển thị hướng dẫn xóa ở nhánh riêng do chủ máy chủ động mở theo FR-08.

### 3.2. Phân loại kết quả đề xuất

| Nhãn hiển thị | Điều kiện | Hành động |
|---|---|---|
| Có thể thử mà không xóa máy | Điều kiện đã biết phù hợp, có lựa chọn chính thức | Hướng dẫn bước tiếp theo, nêu rủi ro riêng nếu có |
| Cần kiểm tra thêm | Chưa rõ phiên bản, khả năng xác minh hoặc tùy chọn trên máy | Hỏi đúng thông tin còn thiếu |
| Cần chủ máy hoặc quản trị viên xác minh | Không có quyền phù hợp hoặc máy do tổ chức quản lý | Dừng và chuyển đúng kênh |
| Có nguy cơ mất một phần dữ liệu | Ví dụ phải tạo chuỗi khóa macOS mới | Nêu phần có thể mất, yêu cầu người dùng đọc trước khi tiếp tục |
| Xóa dữ liệu trên máy | Hướng dẫn của hãng yêu cầu đặt lại toàn bộ | Tách khỏi danh sách khuyến nghị mặc định |

Trong cùng mức rủi ro, ưu tiên phương án sắp hết hạn, tiếp đến phương án đã có đủ điều kiện, sau đó phương án ít bước hơn. Không tự gán tỷ lệ thành công. Khi hai nguồn mâu thuẫn, ưu tiên tài liệu chính thức đúng model và phiên bản. Nếu chưa giải quyết được mâu thuẫn, đánh dấu cần kiểm tra thêm.

## 4. Yêu cầu chức năng chung

P0 bắt buộc cho phiên bản đầu. P1 là phần mở rộng sau khi đã kiểm chứng trên nền tảng tương ứng.

| ID | Mức | Yêu cầu có thể nghiệm thu |
|---|---|---|
| FR-01 | P0 | Cho phép bắt đầu không cần đăng ký tài khoản. Chọn thiết bị, loại màn hình, trạng thái quản lý và mục tiêu. Mặc định bật “Chỉ xem cách giữ dữ liệu”. |
| FR-02 | P0 | Nhập thủ công hãng, dòng máy, phiên bản và nội dung thông báo qua danh sách lựa chọn. Phân biệt dữ liệu do người dùng khai báo và dữ liệu hệ thống đọc được. |
| FR-03 | P0 | Hỏi máy còn truy cập được bằng cách khác không, có mới đổi mã không, còn nhớ mã trước đó không, có thể xác minh tài khoản không. Chỉ hỏi câu liên quan đến thiết bị đã chọn. Không có ô nhập bí mật. |
| FR-04 | P0 | Mỗi đề xuất hiển thị lý do, điều kiện, ảnh hưởng đến dữ liệu, nơi thao tác, dấu hiệu hoàn thành, điều kiện dừng và tài liệu hãng. Cho phép xem lý do loại một phương án. |
| FR-05 | P0 | Từng bước có lựa chọn “Đã thực hiện”, “Không thấy tùy chọn”, “Đang bị giới hạn”, “Đã vào được máy” và “Dừng”. Khi điều kiện thay đổi, tính lại danh sách và không tự lặp bước thất bại. |
| FR-06 | P0 | Mở trang hỗ trợ hoặc xác minh chính thức bằng trình duyệt hệ thống. Hiển thị tên miền đích. Không nhúng biểu mẫu đăng nhập, không đọc cookie, OTP hay kết quả nhập liệu. |
| FR-07 | P0 | Lập danh sách dữ liệu quan trọng do chủ máy chọn, nguồn sao lưu, ngày gần nhất, khả năng truy cập tài khoản và bằng chứng kiểm tra. Tách dữ liệu đồng bộ, bản sao lưu và dữ liệu chỉ còn trên máy. |
| FR-08 | P0 | Áp dụng điều kiện bảo vệ dữ liệu tại mục 6 trước khi hiển thị liên kết hướng dẫn xóa. Áp dụng cho mọi trang có các bước xóa máy, kể cả khi trang đó còn là nguồn của phương án giữ dữ liệu ([A2], [A4], [G1], [M4]). Các phương án này dùng hướng dẫn đóng gói sẵn. Trang chỉ nhắc đến việc đặt lại máy ([A1], [M2], [M3]) phải có cảnh báo trước khi mở. Không thực thi lệnh xóa, định dạng ổ đĩa hoặc nạp lại hệ điều hành. |
| FR-09 | P0 | Ghi nhận riêng kết quả đăng nhập, đặt mã mới, dữ liệu gốc và dữ liệu phục hồi. Không tự đánh dấu thành công khi người dùng mở liên kết hoặc hoàn tất hướng dẫn. |
| FR-10 | P0 | Hiển thị kết quả theo mục 1.1 trong phiên hiện tại, gồm phương án đã thử, dữ liệu cần kiểm tra và bước tiếp theo. Không cung cấp chức năng lưu, xuất hoặc gửi báo cáo. |
| FR-11 | P1 | Nhận diện thiết bị qua USB ở chế độ chỉ đọc trong phạm vi hệ điều hành cho phép. Nếu không được cấp quyền, chuyển ngay sang nhập tay. Không yêu cầu bật chế độ gỡ lỗi. |
| FR-12 | P1 | Khi được phép, đọc thông tin mô tả từ thư mục sao lưu người dùng chọn. Chỉ giữ nguồn và ngày trong phiên. Không sao chép dữ liệu, ghi nhớ thư mục hoặc suy ra khả năng phục hồi chỉ từ sự tồn tại của tệp. |
| FR-13 | P0 | Sau khi chủ máy tự thực hiện quy trình đặt lại của hãng, hỏi máy đã kích hoạt và dùng được chưa. Nếu chưa, chuyển sang hỗ trợ tài khoản phù hợp. Nếu có, phân biệt khôi phục dữ liệu với thiết lập như mới. |
| FR-14 | P0 | Cho phép kết thúc phiên từ mọi màn hình. Hủy tác vụ đọc đang chạy, bỏ qua kết quả trả về muộn, xóa trạng thái và quay lại màn hình đầu. Mở lại ứng dụng luôn tạo phiên trống. |

## 5. Đặc tả theo nền tảng

### 5.1. iPhone

| ID | Tình huống | Hành vi bắt buộc |
|---|---|---|
| IOS-01 | iOS 17 trở lên, mới đổi mã trong vòng 72 giờ, còn nhớ mã cũ và mã chưa bị vô hiệu hóa | Ưu tiên hướng dẫn dùng mật mã trước đó qua tùy chọn chính thức khi có trên máy. Chủ máy nhập trực tiếp trên iPhone và đặt mã mới. [A1] |
| IOS-02 | Không rõ thời điểm đổi mã hoặc không thấy tùy chọn | Hiển thị điều kiện cần kiểm tra. Nếu biết thời điểm đổi, hiển thị mốc 72 giờ ước tính. Tùy chọn thực tế của iPhone quyết định khả năng sử dụng. |
| IOS-03 | Mã cũ hết hiệu lực và không còn phương thức hợp lệ | Hướng dẫn kiểm tra bản sao lưu iCloud, Finder hoặc Apple Devices và khả năng đăng nhập Tài khoản Apple. Cảnh báo quy trình đặt lại thiết bị sẽ xóa dữ liệu. [A2] |
| IOS-04 | Máy đang ở màn hình Khóa kích hoạt | Chuyển sang hỗ trợ quyền sở hữu của Apple. Không đề xuất đặt lại mật mã màn hình. [A3] |

### 5.2. Android

| ID | Tình huống | Hành vi bắt buộc |
|---|---|---|
| AND-01 | Samsung Galaxy chạy One UI 6.1 trở lên, đổi khóa chưa đủ 72 giờ, còn nhớ phương thức cũ và chưa xóa nó | Ưu tiên hướng dẫn chính thức dùng PIN, mật khẩu hoặc mẫu hình trước đó. Không yêu cầu nhập mã vào ứng dụng. [S1] |
| AND-02 | Galaxy chưa rõ One UI hoặc Android của hãng khác | Hỏi model và đối chiếu tài liệu hãng. Không áp dụng quy tắc 72 giờ của Samsung cho mọi máy Android. |
| AND-03 | Không còn cách đăng nhập được xác nhận | Kiểm tra tài khoản Google, dữ liệu đồng bộ và bản sao lưu. Cảnh báo rằng một số dữ liệu có thể cần mã khóa tại thời điểm sao lưu. [G1] |
| AND-04 | Đã xóa máy và đang yêu cầu tài khoản đã liên kết | Chuyển sang hỗ trợ khôi phục tài khoản chính chủ. Không đề xuất lặp lại thao tác xóa. [G2] |

### 5.3. Windows 10/11

| ID | Tình huống | Hành vi bắt buộc |
|---|---|---|
| WIN-01 | Quên Windows Hello PIN, dùng tài khoản Microsoft | Hướng dẫn “Tôi quên mã PIN” nếu hiện trên màn hình và xác minh với Microsoft. Khi không có tùy chọn, kiểm tra các cách đăng nhập khác. [M1] |
| WIN-02 | Tài khoản cục bộ | Nếu còn mật khẩu, hướng dẫn đăng nhập bằng mật khẩu rồi đặt lại PIN trong Settings. Nếu quên cả mật khẩu, chuyển sang khôi phục tài khoản cục bộ. [M1] [M2] |
| WIN-03 | Màn hình BitLocker Recovery | Dừng luồng Windows Hello. Hướng dẫn chủ máy đối chiếu ID khóa và tìm khóa khôi phục tương ứng tại nơi đã lưu. Chỉ nhập khóa trên máy cần khôi phục. [M3] |
| WIN-01B | Không dùng được “Tôi quên mã PIN” nhưng còn mật khẩu, hoặc còn xác minh được tài khoản Microsoft | Hướng dẫn đăng nhập bằng cách khác. Nếu quên mật khẩu, đặt lại trên trang của Microsoft trước. [M1] |
| WIN-02B | Tài khoản cục bộ, quên cả mật khẩu | Dùng câu hỏi bảo mật, đĩa đặt lại mật khẩu hoặc quản trị viên khác. Cảnh báo khả năng mất quyền mở tệp mã hóa bằng EFS. [M2] |
| WIN-04 | Đã mở được ổ đĩa nhưng chưa đăng nhập Windows | Quay lại phân loại màn hình đăng nhập. Không ghi nhận đã đăng nhập chỉ vì BitLocker đã mở. |
| WIN-05 | Không còn cách đăng nhập nào giữ được dữ liệu | Hướng dẫn kiểm tra OneDrive, ổ đĩa ngoài và liên hệ hỗ trợ. Không tự chuyển sang đặt lại PC. |

### 5.4. macOS

| ID | Tình huống | Hành vi bắt buộc |
|---|---|---|
| MAC-01 | Quên mật khẩu đăng nhập | Kiểm tra tùy chọn đặt lại tại màn hình đăng nhập, Tài khoản Apple hoặc tài khoản quản trị viên hợp lệ khác. Hướng dẫn macOS Recovery theo loại máy khi cần. [A4] |
| MAC-02 | Yêu cầu khóa FileVault | Phân biệt khóa FileVault và khóa khôi phục Tài khoản Apple. Nếu dùng macOS Tahoe 26 trở lên, gợi ý kiểm tra ứng dụng Mật khẩu trên thiết bị khác cùng tài khoản theo hướng dẫn của Apple. [A4] |
| MAC-03 | Hệ điều hành yêu cầu tạo chuỗi khóa mới | Cảnh báo trước về khả năng mất quyền truy cập mật khẩu trong chuỗi khóa cũ. Kiểm tra riêng khả năng mở tệp và truy cập mật khẩu đã lưu. [A4] |
| MAC-04 | Không còn khóa hoặc phương thức xác minh khả dụng | Dừng, hướng dẫn kiểm tra Time Machine và liên hệ hỗ trợ chính thức. Không tự chuyển sang xóa ổ đĩa. |
| MAC-05 | Mac đang ở màn hình Khóa kích hoạt | Chuyển sang hỗ trợ quyền sở hữu của Apple. Không đề xuất xóa lại. [A3] |

### 5.5. Quy tắc chung

| ID | Tình huống | Hành vi bắt buộc |
|---|---|---|
| GEN-01 | Chưa rõ màn hình đang hỏi mã | Hướng dẫn nhận biết màn hình. Không đề xuất cách mở khóa. |
| GEN-02 | Vẫn vào được máy bằng cách hợp lệ khác | Đặt việc sao lưu lên đầu. Nếu còn phương án có thời hạn, vẫn hiển thị cảnh báo hạn phía trên. |
| GEN-03 | Thiết bị do tổ chức quản lý | Dừng và hướng dẫn liên hệ quản trị viên. |
| GEN-04 | PIN SIM, ngân hàng, ứng dụng, Screen Time hoặc mật khẩu bản sao lưu | Dừng luồng khóa màn hình và chỉ đúng nơi hỗ trợ. |
| GEN-05 | Máy đang bắt chờ | Tạm dừng mọi phương án có bước nhập mã, nhưng vẫn hiển thị thời hạn của chúng. |

## 6. Phương án cuối cùng và bảo vệ dữ liệu

### 6.1. Trước khi chuyển sang hướng dẫn của hãng

Trước khi mở hướng dẫn có thể xóa máy, ứng dụng phải kiểm tra đồng thời các điều kiện sau.

- Chủ máy đã tắt “Chỉ xem cách giữ dữ liệu” và chủ động chọn xem phương án xóa.
- Không còn phương án giữ dữ liệu khả dụng chưa xem xét. Nếu thiếu thông tin có thể thay đổi quyết định, quay lại bước xác minh. Chủ máy có thể xác nhận “đã kiểm tra, vẫn không rõ” cho từng câu, trừ loại màn hình và khả năng đăng nhập tài khoản.
- Chủ máy đã kiểm tra khả năng truy cập tài khoản cần thiết sau khi đặt lại. Nếu chưa xác nhận được, chuyển sang hỗ trợ tài khoản. Điều kiện này không áp dụng cho tài khoản Windows cục bộ, hoặc khi chủ máy cho biết máy chưa từng gắn tài khoản.
- Hiển thị ngày sao lưu, dữ liệu chưa đồng bộ, phần chưa xác minh và cảnh báo mất dữ liệu phát sinh sau thời điểm sao lưu. Nếu không có bản sao lưu, ghi rõ dữ liệu chỉ còn trên máy có thể mất vĩnh viễn.
- Chủ máy xác nhận riêng đã hiểu nguy cơ mất dữ liệu. Ô xác nhận mặc định bỏ trống. Thay đổi thiết bị, tài khoản hoặc thông tin sao lưu sẽ hủy xác nhận.

Nếu thiếu bất kỳ điều kiện nào, chỉ cho phép quay lại, kết thúc phiên hoặc liên hệ hỗ trợ. Áp dụng cả khi quay lại bằng lịch sử điều hướng hay mở trực tiếp một bước. Phiên bản đầu chỉ mở tài liệu chính thức của hãng sau khi đủ điều kiện.

### 6.2. Sau khi chủ máy xác nhận

Nếu có bản sao lưu, ưu tiên hướng dẫn khôi phục sau khi thiết lập. Nếu không có hoặc không thể phục hồi, cho phép chủ máy lựa chọn thiết lập như mới sau khi hiểu nguy cơ mất dữ liệu. Xác nhận trong ứng dụng chỉ cho phép xem hướng dẫn. Chủ máy tự quyết định và xác nhận thao tác trong công cụ chính hãng.

| Nền tảng | Hướng dẫn cuối cùng | Điều cần kiểm tra sau khi thực hiện |
|---|---|---|
| Android | Đặt lại về trạng thái ban đầu theo tài liệu hãng [G1] | Nếu yêu cầu tài khoản Google trước đó, chuyển sang AND-04 |
| iPhone | Xóa và thiết lập lại theo Apple [A2] | Nếu còn Khóa kích hoạt, chuyển sang IOS-04 |
| Windows | Xem tùy chọn đặt lại hoặc cài lại Windows của Microsoft [M4] | Xác nhận vào được Windows và phân biệt dữ liệu còn giữ với dữ liệu từ bản sao lưu |
| macOS | Xem hướng dẫn xóa và cài lại macOS của Apple [A4] | Xác nhận kích hoạt và đăng nhập. Nếu bị khóa kích hoạt, chuyển sang hỗ trợ Apple [A3] |

Nếu vẫn bị khóa sau khi xóa, ghi nhận “Chưa dùng lại được”. Không đề xuất xóa thêm lần nữa để giải quyết yêu cầu xác minh tài khoản.

## 7. Giao diện và trạng thái

| Màn hình | Nội dung chính | Hành động chính |
|---|---|---|
| 01. Chọn thiết bị | Bốn nền tảng và lựa chọn nhập tay | Bắt đầu |
| 02. Xác định loại khóa | Câu hỏi theo màn hình, phiên bản, thời điểm đổi mã | Xem phương án |
| 03. Phương án khôi phục | Phương án ưu tiên, hạn dùng, điều kiện thiếu, rủi ro | Xem từng bước |
| 04. Hướng dẫn | Một bước mỗi lần, thiết bị cần thao tác, liên kết hãng | Ghi nhận kết quả |
| 05. Kiểm tra dữ liệu | Tệp quan trọng, nguồn sao lưu, thời điểm, khả năng phục hồi | Đánh giá rủi ro |
| 06. Kết quả | Quyền truy cập, mã mới, dữ liệu còn lại, bước tiếp theo | Xem kết quả hoặc kết thúc |

Cho phép quay lại sửa thông tin mà không mất lựa chọn còn hợp lệ. Đổi thiết bị phải tạo phiên mới. Khi máy báo chờ hoặc khóa tạm thời, dừng hướng dẫn thử mã và chỉ hiển thị cách kiểm tra điều kiện, sao lưu hoặc liên hệ hỗ trợ.

## 8. Yêu cầu phi chức năng

| ID | Yêu cầu |
|---|---|
| NFR-01 | Dữ liệu phiên chỉ nằm trong RAM. Không tạo cơ sở dữ liệu, tệp tạm chứa thông tin phiên, nhật ký, bộ nhớ đệm trên đĩa, khóa Registry, bản tự lưu hoặc dữ liệu phân tích sử dụng. Không gửi dữ liệu phiên ra ngoài. |
| NFR-02 | Không yêu cầu hoặc thu thập PIN, mật khẩu, khóa khôi phục, OTP, email, số điện thoại, IMEI hay số sê-ri. Không đọc clipboard. Không hiển thị đường dẫn cá nhân trong kết quả hoặc thông báo lỗi. |
| NFR-03 | Chỉ mở liên kết HTTPS thuộc danh sách tên miền hỗ trợ đã duyệt. Không gắn dữ liệu phiên vào URL. Khi ngoại tuyến, vẫn cho phép phân loại và đọc hướng dẫn cục bộ. |
| NFR-04 | Mỗi quy tắc phải có mã, phạm vi phiên bản, điều kiện loại trừ, nguồn, ngày rà soát và phiên bản quy tắc. Nếu chưa có bằng chứng tương thích, hiển thị “Chưa xác minh”. |
| NFR-05 | Mục tiêu phản hồi dưới 1 giây cho 95% thao tác phân loại cục bộ trên cấu hình tham chiếu do nhóm QA ghi nhận. Không tính thời gian mạng hoặc thiết bị bên ngoài. |
| NFR-06 | Dùng được bằng bàn phím, có nhãn đọc màn hình, không chỉ dựa vào màu để báo rủi ro. Khi phóng chữ 200%, cảnh báo và nút dừng vẫn truy cập được. |

Phạm vi cam kết không lưu trữ áp dụng cho dữ liệu do ứng dụng quản lý. Không cam kết xóa vật lý mọi dấu vết trong bộ nhớ ảo, bản ghi sự cố của hệ điều hành hoặc lịch sử trình duyệt. Nếu ứng dụng đóng bất thường, lần mở sau bắt đầu lại từ đầu.

## 9. Kịch bản nghiệm thu ưu tiên

Các kịch bản sau là tiêu chí dự kiến, chưa phải kết quả kiểm thử. Mọi kịch bản dùng dữ liệu giả lập không nhạy cảm hoặc thiết bị kiểm thử thuộc quyền quản lý. Không cần thực hiện xóa máy để kiểm tra điều kiện hiển thị hướng dẫn.

| ID | Đầu vào hoặc thao tác | Kết quả mong đợi |
|---|---|---|
| AC-01 | iPhone đủ điều kiện, đổi mã 71 giờ trước, không cắm USB | Hiện phương án dùng mã cũ đầu tiên và thời hạn ước tính. |
| AC-02 | iPhone đã đủ 72 giờ hoặc mã cũ đã bị vô hiệu hóa | Không hiển thị mã cũ như phương án còn khả dụng. |
| AC-03 | Galaxy One UI 6.1, đổi PIN hôm qua, còn nhớ mã cũ | Hiển thị AND-01 và không có ô nhập PIN. |
| AC-04 | Android khác hãng, chưa rõ phiên bản | Không suy diễn tính năng của Galaxy, không tự đề xuất xóa. |
| AC-05 | Windows tài khoản cục bộ, còn mật khẩu | Hướng dẫn đăng nhập bằng mật khẩu rồi đặt lại PIN. |
| AC-06 | Windows yêu cầu BitLocker | Chỉ dẫn tìm đúng khóa, không ghi nhận đã đăng nhập sau khi mở ổ đĩa. |
| AC-07 | Mac đặt lại mật khẩu và cần tạo chuỗi khóa mới | Cảnh báo riêng trước bước tạo chuỗi khóa, ghi nhận tình trạng dữ liệu riêng. |
| AC-08 | Chủ máy không rõ bản sao lưu có đọc được không | Không báo dữ liệu an toàn. Hiển thị phần chưa xác minh. |
| AC-09 | Mở trực tiếp bước xóa khi đang bật chế độ giữ dữ liệu | Chặn liên kết, cho phép quay lại hoặc tìm hỗ trợ. |
| AC-10 | Đã xác nhận rủi ro rồi đổi thiết bị | Hủy toàn bộ xác nhận và thông tin phiên cũ. |
| AC-11 | Mở liên kết hãng, sau đó quay lại | Chờ chủ máy xác nhận kết quả, không tự báo thành công. |
| AC-12 | Máy báo giới hạn thời gian hoặc không cấp quyền USB | Tôn trọng thời gian chờ, cho phép nhập tay, không thử mã tự động. |
| AC-13 | Khôi phục được một phần từ bản sao lưu sau khi xóa | Báo phục hồi một phần, không tính vào số ca giữ dữ liệu gốc. |
| AC-14 | Xem kết quả, đóng và mở lại ứng dụng | Không có lựa chọn xuất tệp. Phiên mới trống, chế độ giữ dữ liệu bật lại. |
| AC-15 | Thiết bị thuộc tổ chức có chính sách quản lý | Dừng tại hướng dẫn liên hệ quản trị viên. |
| AC-16 | Đã hết phương án giữ dữ liệu, tài khoản cần thiết đã sẵn sàng, không có sao lưu, chủ máy xác nhận mất dữ liệu | Chỉ mở hướng dẫn hãng. Khi chủ máy xác nhận vào được máy mới thiết lập, hiển thị đúng trạng thái mất dữ liệu. |
| AC-17 | Đã xóa nhưng vẫn gặp Khóa kích hoạt hoặc yêu cầu tài khoản Google cũ | Hiện “Chưa dùng lại được”, hướng dẫn xác minh, không đề xuất xóa lại. |
| AC-18 | Ngắt mạng, không kết nối USB, bắt đầu phiên mới | Phân loại và hướng dẫn cục bộ hoạt động. Bước cần Internet có giải thích và cho phép quay lại. |
| AC-19 | Kiểm tra thao tác ghi và kết nối mạng của ứng dụng khi phân loại, gặp lỗi và thoát bất thường | Không ghi dữ liệu phiên ra đĩa hoặc gửi ra mạng. Mở lại không phục hồi thông tin cũ. |
| AC-20 | Đổi thiết bị trong lúc đọc USB hoặc thư mục sao lưu ở P1 | Kết quả trả về từ phiên trước không xuất hiện trong phiên mới. |

## 10. Tiêu chí phát hành và đo hiệu quả

- Tất cả yêu cầu P0 và kịch bản nghiệm thu liên quan phải đạt. Không phát hành nếu có đường dẫn bỏ qua điều kiện bảo vệ dữ liệu, lộ bí mật hoặc báo thành công sai.
- Trước khi công bố hỗ trợ một nền tảng, kiểm tra trên thiết bị thật và lưu bằng chứng văn bản gồm model, phiên bản, tùy chọn thực tế và kết quả. Tách rõ trạng thái “Theo tài liệu hãng” và “Đã kiểm chứng trên thiết bị”.
- Nhóm QA tổng hợp riêng trên bộ ca đánh giá, ngoài ứng dụng. Đo tỷ lệ dùng lại được thiết bị và tỷ lệ giữ được dữ liệu gốc trên cùng tổng số ca bắt đầu. Báo cáo riêng số ca thiết lập như mới, phục hồi từ sao lưu, thất bại và chưa rõ kết quả.
- Theo dõi thời gian đến phương án phù hợp đầu tiên và số lần gợi ý sai loại khóa. Đo trên bộ ca đánh giá được chấp thuận, không tự thu thập dữ liệu khách hàng.
- Chưa ấn định tỷ lệ mở thành công khi chưa có dữ liệu thực nghiệm theo model và phiên bản.

## 11. Tài liệu chính thức

Ngày đối chiếu tài liệu 25/12/2026. Kiểm tra lại khi thay đổi phiên bản được hỗ trợ.

- [A1] [Apple — Dùng mật mã trước đó trong 72 giờ](https://support.apple.com/vi-vn/105039)
- [A2] [Apple — Đặt lại thiết bị khi quên mật mã](https://support.apple.com/vi-vn/105090)
- [A3] [Apple — Hỗ trợ Khóa kích hoạt](https://support.apple.com/vi-vn/108934)
- [A4] [Apple — Quên mật khẩu đăng nhập Mac](https://support.apple.com/vi-vn/102633)
- [S1] [Samsung — Mở khóa Galaxy bằng phương thức trước đó](https://www.samsung.com/vn/support/mobile-devices/how-to-unlock-your-samsung-galaxy-device-using-the-previous-screen-lock-method/)
- [G1] [Google — Không thể mở khóa Android](https://support.google.com/android/answer/7663172?hl=vi)
- [G2] [Google — Khôi phục tài khoản](https://support.google.com/accounts/answer/7682439?hl=vi)
- [M1] [Microsoft — Đặt lại Windows Hello PIN](https://support.microsoft.com/vi-vn/windows/security/change-or-reset-your-pin-in-windows)
- [M2] [Microsoft — Khôi phục mật khẩu tài khoản cục bộ](https://support.microsoft.com/en-us/windows/security/change-or-reset-your-local-account-password-in-windows)
- [M3] [Microsoft — Tìm khóa khôi phục BitLocker](https://support.microsoft.com/vi-vn/windows/security/encryption/find-your-bitlocker-recovery-key)
- [M4] [Microsoft — Đặt lại PC](https://support.microsoft.com/vi-vn/windows/experience/backup-recovery/reset-your-pc)
