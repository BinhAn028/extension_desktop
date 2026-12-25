---
name: Bộ công cụ thiết bị
description: Hệ thiết kế chung cho wifi, manage và password. Khung xám pha xanh, một màu nhấn chung, mỗi trang một màu để chỉ đường, còn lại màu dành cho dữ liệu.
colors:
  chrome: "#E8EFFC"
  surface: "#FFFFFF"
  panel: "#F8F9FA"
  line: "#E3E5EA"
  line-strong: "#C9CDD5"
  accent: "#1D4ED8"
  accent-hover: "#1E40AF"
  accent-tint: "#E3ECFE"
  on-accent: "#FFFFFF"
  ink: "#14161A"
  ink2: "#596070"
  hover: "#F3F4F7"
  selected: "#E9EBEF"
  track: "#E3E5EA"
  thumb: "#FFFFFF"
  good: "#147A3D"
  good-tint: "#E5F4EA"
  warn: "#8F5A00"
  warn-tint: "#FCF1DC"
  bad: "#BE2B2B"
  bad-tint: "#FCEAEA"
  band24: "#D4631A"
  band5: "#12A0C4"
  band6: "#6A3FD0"
  field: "#868C98"
  chrome-dark: "#0F1420"
  surface-dark: "#1A1C20"
  panel-dark: "#202328"
  line-dark: "#2D3037"
  line-strong-dark: "#444954"
  accent-dark: "#82AEFF"
  accent-hover-dark: "#A6C6FF"
  accent-tint-dark: "#1D2B4A"
  on-accent-dark: "#0E1116"
  ink-dark: "#F2F3F5"
  ink2-dark: "#A3A9B6"
  hover-dark: "#22252A"
  selected-dark: "#2C3037"
  track-dark: "#31353D"
  thumb-dark: "#3A3F48"
  good-dark: "#5CC98A"
  good-tint-dark: "#1C3326"
  warn-dark: "#E5B454"
  warn-tint-dark: "#382D18"
  bad-dark: "#F28B82"
  bad-tint-dark: "#3D2222"
  band24-dark: "#DF7A33"
  band5-dark: "#36ACD0"
  band6-dark: "#7F58E0"
  field-dark: "#747A88"
typography:
  headline:
    fontFamily: "Segoe UI Variable Display, Segoe UI"
    fontSize: "24px"
    fontWeight: 600
    lineHeight: "32px"
  title:
    fontFamily: "Segoe UI Variable Text, Segoe UI"
    fontSize: "18px"
    fontWeight: 600
  section:
    fontFamily: "Segoe UI Variable Text, Segoe UI"
    fontSize: "16px"
    fontWeight: 600
    lineHeight: "23px"
  body:
    fontFamily: "Segoe UI Variable Text, Segoe UI"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: "21px"
  label:
    fontFamily: "Segoe UI Variable Text, Segoe UI"
    fontSize: "12.5px"
    fontWeight: 400
    lineHeight: "18px"
rounded:
  control: "4px"
  segment: "6px"
  row: "7px"
  menu: "8px"
  panel: "10px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "12px"
  lg: "16px"
  page: "28px"
components:
  button:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.ink}"
    rounded: "{rounded.control}"
  button-primary:
    backgroundColor: "{colors.accent}"
    textColor: "{colors.on-accent}"
    rounded: "{rounded.control}"
  menu-item:
    textColor: "{colors.ink}"
    rounded: "{rounded.menu}"
    padding: "6px 8px"
  menu-item-hover:
    backgroundColor: "{colors.hover}"
  panel:
    backgroundColor: "{colors.panel}"
    rounded: "{rounded.panel}"
    padding: "16px"
  chip:
    backgroundColor: "{colors.selected}"
    rounded: "{rounded.control}"
  chip-warn:
    backgroundColor: "{colors.warn-tint}"
    textColor: "{colors.warn}"
  notice-warn:
    backgroundColor: "{colors.warn-tint}"
    textColor: "{colors.ink}"
    padding: "12px 16px"
  table-row:
    textColor: "{colors.ink}"
    padding: "0 12px"
  table-row-selected:
    backgroundColor: "{colors.accent-tint}"
---

# Design System: Bộ công cụ thiết bị

## Overview

**Creative North Star: "Mặt đồng hồ đo"**

Mặt đồng hồ tốt gần như không có màu, nên khi kim chạm vạch đỏ ta thấy ngay. Ba ứng dụng theo tinh thần đó: khung nhạt, một màu nhấn xanh dương cho nút chính và lựa chọn, mỗi trang một màu để chỉ đường (xem mục Màu của trang), các màu khác chỉ xuất hiện khi mang thông tin.

Người dùng mở các ứng dụng này để làm xong một việc: tìm kênh Wi-Fi tốt hơn, dọn ổ đĩa, vào lại máy bị khóa. Giao diện vì thế gọn, dễ quét mắt, và luôn nói bằng chữ điều mà màu đang nói.

Khung của ba ứng dụng giống nhau và lấy `manage` làm chuẩn. `manage` và `password` dùng chung `theme/Theme.axaml` và `theme/PageColor.cs`. `wifi` là WPF nên chép lại cùng các quy tắc đó.

| Ứng dụng | Nền tảng | Màu và kiểu dáng nằm ở |
|---|---|---|
| `wifi` | WPF, WPF-UI | `wifi/src/WifiManager.App/Themes/`, `Styles.xaml` và `PageColor.cs` |
| `manage` | Avalonia | `theme/Theme.axaml`, phần riêng trong `App.axaml`, màu riêng trong `Colors.axaml`, biểu tượng trong `Icons.axaml` |
| `password` | Avalonia | Như `manage`: `theme/Theme.axaml`, `App.axaml`, `Colors.axaml`, `Icons.axaml` |

**Key Characteristics:**
- Khung xám pha xanh, màu nhấn xanh dương dùng chung.
- Có bản sáng và bản tối, mỗi bản chọn màu riêng chứ không đảo ngược.
- Phẳng, tách lớp bằng sắc độ và đường mảnh 1px.
- Tiếng Việt, câu ngắn, số căn thẳng cột.

## Colors

Bảng màu là các sắc xám hơi xanh, một màu nhấn, cộng một ít màu có nghĩa cố định. Phần đầu file giữ mã màu; token có đuôi `-dark` là bản tối. Trong XAML, tên token là khóa `W.*`: `line-strong` là `W.LineStrong`.

### Primary
- **Nhấn** (`accent`): nút chính, ô đã chọn, mục menu và thẻ đang chọn. `accent-hover` khi rê chuột, `accent-tint` là nền của dòng đang chọn, `on-accent` là chữ nằm trên màu nhấn.
- **Mực** (`ink`): chữ chính.

### Secondary
Màu trạng thái, luôn đi cùng chữ hoặc biểu tượng.
- **Xanh đạt** (`good`, `good-tint`): kết quả tốt, đang dùng.
- **Vàng nhắc** (`warn`, `warn-tint`): nên đổi, có rủi ro, có thời hạn.
- **Đỏ hỏng** (`bad`, `bad-tint`): lỗi và hành động khó hoàn tác.

### Tertiary
Màu dữ liệu, hiện chỉ `wifi` dùng. Bộ ba đã được kiểm tra với các dạng mù màu trên cả hai nền.
- **Cam 2,4 GHz** (`band24`), **Lam 5 GHz** (`band5`), **Tím 6 GHz** (`band6`).

### Màu của trang
Mỗi ứng dụng có bộ riêng, bản sáng và bản tối: `Colors.axaml` ở `manage` và `password`, `Themes/` ở `wifi`.
- **Màu trang** (`P.{Page}`, `P.{Page}.Tint`): dùng cho ô biểu tượng, mục menu đang chọn, tên mục trong trang và thẻ dẫn tới trang đó. Đặt `PageColor.Of` lên phần tử ngoài cùng, mọi thứ bên trong tự lấy màu.
- `manage`: xanh dương Tổng quan, xanh ngọc Dung lượng, tím Ứng dụng, hồng Điều khiển, cam Hiệu năng, xanh trời Mạng, chàm Phần cứng, tím hồng Đề xuất.
- `password`: xanh dương Chọn thiết bị, tím Xác định loại khóa, hồng Phương án, xanh ngọc Kiểm tra dữ liệu, chàm Kết quả. Trang hướng dẫn và trang xóa máy lấy màu của mục cha.
- `wifi`: xanh dương Mạng xung quanh, hồng Phân tích kênh, xanh ngọc Chất lượng kết nối, tím hồng Mạng đã lưu, xám Cài đặt. Không dùng cam, lam hay tím của ba băng tần.
- Màu trang không báo trạng thái. Trạng thái vẫn là `good`, `warn`, `bad` kèm chữ.

### Neutral
- **Nền khung** (`chrome`): thanh trên và menu.
- **Mặt nội dung** (`surface`): vùng làm việc, ô nhập, nút thường.
- **Khối** (`panel`): nhóm nội dung nằm trên mặt nội dung.
- **Mực nhạt** (`ink2`): mô tả, chú thích, mục menu chưa chọn.
- **Đường** (`line`, `line-strong`): ngăn dòng và viền khối; viền nút.
- **Viền ô nhập** (`field`): đậm hơn viền nút để đạt 3:1. Chỉ có trong theme Avalonia, vì WPF-UI tự vẽ viền ô nhập.
- **Rê chuột** (`hover`) và **nền phụ** (`selected`): dòng bảng, nút khi rê chuột, nhãn, thông báo.
- **Rãnh và núm** (`track`, `thumb`): thanh đo, nhóm nút chọn một.

### Named Rules
**Quy tắc màu là dữ liệu.** Nếu bỏ màu đi mà không mất thông tin nào thì màu đó không nên có ở đấy.

**Quy tắc nói một lần.** Mỗi khối có một số chính và một câu. Không lặp lại điều mà nút, nhãn hoặc dòng bên cạnh đã nói, không viết câu báo rằng "không có gì".

**Quy tắc nói bằng chữ.** Xóa hết màu, người dùng vẫn phải đọc được trạng thái.

**Quy tắc 4,5.** Chữ đạt ít nhất 4,5:1 trên mọi nền nó nằm lên, viền ô nhập đạt 3:1. Trừ nút đang bị tắt.

## Typography

**Display Font:** Segoe UI Variable Display (dự phòng Segoe UI)
**Body Font:** Segoe UI Variable Text (dự phòng Segoe UI, rồi phông mặc định của hệ điều hành)

**Character:** Phông của Windows, dấu tiếng Việt rõ ở cỡ nhỏ. Thứ bậc đến từ cỡ và độ đậm, không từ màu.

### Hierarchy
- **Headline** (600, 24px): tên trang, mỗi trang một lần.
- **Title** (600, 18px): tên đối tượng đang chọn trong khung chi tiết.
- **Section** (600, 16px): tên mục hoặc câu hỏi trong khối.
- **Body** (400, 14px): nội dung. Bản 600 dùng cho nhãn và số cần thấy trước.
- **Label** (400, 12.5px, `ink2`): tiêu đề cột, chú thích, nguồn số liệu.

### Named Rules
**Quy tắc hai độ đậm.** Chỉ dùng 400 và 600. Không viết hoa toàn bộ, không giãn chữ.

## Layout

- **Khung:** menu bên trái trên nền `chrome`; nội dung là một tờ `surface` có viền mảnh và góc trên bo 10px. Ở `password`, các mục menu là các bước; khi chưa chọn thiết bị thì chỉ mở được bước đầu.
- **Lề trang:** 28px hai bên, 22px phía trên. Khối cách nhau 12px, bên trong khối đệm 16px.
- **Menu:** 232px. Thu còn 52px, chỉ có biểu tượng, khi cửa sổ hẹp: dưới 1240px ở `wifi`, dưới 900px (đã chia cho mức phóng chữ) ở `manage` và `password`. Cũng thu gọn được bằng Ctrl+B.
- **Thanh trên:** một khối nền `surface`, chia nhóm có nhãn bằng đường mảnh, nút hành động chung ở mép phải.
  - `manage`: thiết bị, kết nối, quyền, việc đang chạy, nút Dừng. Nút Dừng chỉ là nút chính khi có việc đang chạy.
  - `password`: thiết bị, chế độ, thời hạn 72 giờ nếu có, nút Kết thúc phiên.
  - `wifi`: mạng đang dùng (bấm để mở Chất lượng kết nối), tín hiệu, card Wi-Fi, việc đang chạy, nút Quét lại.
  - Khi hẹp dưới 760px, `manage` và `password` dồn các nhóm phụ vào dòng dưới tên thiết bị.
- **Cuối menu:** một khối riêng gồm Hiển thị (giao diện, cỡ chữ) và Thu gọn. Ở `wifi`, chỗ của Hiển thị là trang Cài đặt. Bảng xổ phải tự phóng theo cỡ chữ.
- **Bề rộng đọc:** `password` giới hạn 760px, `manage` 1000px. `wifi` dùng hết bề ngang.
- **Danh sách và chi tiết:** ở `wifi`, danh sách bên trái, chi tiết và hành động bên phải (khung 308px), giống nhau ở các trang.
- **Phóng chữ:** `manage` và `password` có mức 100%, 150%, 200%. Ở 200%, không nút nào được tràn khỏi cửa sổ.

## Elevation & Depth

Không đổ bóng trong nội dung. Độ sâu đến từ ba lớp sắc độ `chrome`, `surface`, `panel` và đường viền 1px. Chỉ danh sách xổ xuống và hộp thoại nổi lên trên, theo mặc định của thư viện.

### Named Rules
**Quy tắc ba lớp.** Không đặt khối trong khối. Cần chia nhỏ bên trong khối thì dùng đường mảnh.

## Shapes

Góc bo nhỏ dần theo cấp: khối và tờ nội dung 10px, mục menu và thông báo 8px, dòng đang chọn trong bảng của `wifi` 7px, thẻ chọn và ô biểu tượng 6px, nút, ô nhập và nhãn 4px. Viền luôn 1px và đều bốn phía. Biểu tượng là Fluent UI System Icons cỡ 20px: nét mảnh khi thường, bản đặc khi đang chọn.

Biểu tượng ứng dụng (`Assets/app.ico`, đủ cỡ 16, 24, 32, 48, 64, 256) là hình Fluent màu trắng trên ô vuông bo góc khoảng 20%, sáng hơn một chút ở phía trên: `wifi` sóng Wi-Fi trên nền xanh, `manage` máy tính và điện thoại trên nền màu nhấn, `password` chìa khóa trên nền xám mực. Nền của `password` nhạt hơn `ink` để không chìm vào thanh tác vụ tối.

## Components

### Buttons
- **Thường:** nền `surface`, viền `line-strong`. Rê chuột chuyển sang `selected`, nhấn chuyển sang `track`.
- **Chính:** nền `accent`, chữ `on-accent`. Mỗi nhóm hành động có nhiều nhất một nút chính.
- **Khó hoàn tác:** chữ `bad`, không tô nền. Luôn có bước xác nhận.
- **Chỉ có biểu tượng:** phải có chú thích khi rê chuột và tên cho trình đọc màn hình.

### Chips
- **Thường:** nền `selected`, chữ `ink`.
- **Cảnh báo:** nền `warn-tint`, chữ `warn`. **Tốt:** nền `good-tint`, chữ `good`. **Hỏng:** nền `bad-tint`, chữ `bad`.

### Cards / Containers
- **Khối:** nền `panel`, viền `line`, bo 10px, đệm 16px, không bóng.
- **Thẻ số liệu** (chỉ `manage`, trang Tổng quan): cả thẻ là một nút dẫn tới trang liên quan. Trên cùng là ô biểu tượng theo màu trang, tên và nhãn trạng thái; giữa là số chính 600; dưới là một câu giải thích. Thanh đo chỉ dùng khi số là phần trăm có trần 100. Chưa đọc được thì ghi rõ, không để trống hay điền 0. Hai cột, còn một cột khi hẹp dưới 560px.
- **Thẻ đề xuất** (chỉ `manage`): chia nhóm theo mức độ, mỗi nhóm có tên. Trong thẻ, từ trên xuống là ô biểu tượng theo màu của trang có số đo, tên việc 16px màu `ink`; một số lớn 24px và cạnh nó một câu ngắn; thanh đo nếu số có trần 100%; tối đa 8 dòng cho biết thứ gì làm nên con số đó; các bước làm đánh số; các nút. Nhãn chỉ dùng cho việc cần xử lý sớm. Danh sách chọn hiện 6 mục đầu. Số đo đầy đủ, ảnh hưởng và cách khôi phục nằm sau nút Chi tiết, và luôn hiện đủ ở bản xem trước.
- **Dòng số đo** (chỉ `manage`): tên `ink2`, giá trị 600, trung vị và giới hạn ở dòng nhỏ bên dưới. Nguồn và giờ đọc ghi một lần ở cuối khối. Nhãn trạng thái chỉ hiện khi không đo được đầy đủ.
- **Thông báo:** nền `warn-tint` cho cảnh báo, `selected` cho thông tin. Chữ `ink`, không viền.

### Inputs / Fields
- Nền `surface`, viền `field`, cao 36px ở Avalonia. Focus đổi viền sang `accent`.
- Chữ gợi ý dùng `ink2`, không làm mờ thêm.

### Navigation
- Mục được gom thành khối nền `surface` bo 10px, cách nhau 8px; nhóm từ hai mục trở lên có tên 12.5px. Bấm vào tên nhóm không mở trang.
- Mỗi mục có ô biểu tượng 32px theo màu trang, tên và một dòng thông tin `ink2`. Đang chọn: nền nhạt của trang, tên 600, ô biểu tượng nền màu trang, biểu tượng đặc.
- Dòng thông tin là điều đã đọc được, nếu chưa có thì nói trang để làm gì; không ghi số cũ hay số ước đoán. Lời nhắc dùng chữ màu `warn`; ở `wifi`, khi menu thu gọn, lời nhắc thành một chấm.
- Đầu mỗi trang là ô biểu tượng nền màu trang và tên trang.
- Khi thu gọn, mỗi mục vẫn giữ tên cho trình đọc màn hình và hiện tên khi rê chuột.

### Tables
- Có dòng tiêu đề cột cỡ 12.5px. Các dòng ngăn bằng `line`, không kẻ dọc, không tô xen kẽ.
- Số căn phải và dùng chữ số đều bề rộng. Dòng hai tầng: tên ở trên, chi tiết `ink2` ở dưới.

### Charts
- Chỉ có ở `wifi`. Đường của mạng đang chọn dày 2px, các đường khác mảnh hơn, tô nhạt bên dưới, lưới bằng `line`, nhãn đặt thẳng trên hình.
- Chuyển động 400ms, chậm dần về cuối, và tắt khi Windows tắt hiệu ứng.

## Do's and Don'ts

### Do:
- **Do** dùng khóa `W.*` trong XAML. Mã màu chỉ nằm trong file theme.
- **Do** xem cả nền sáng lẫn nền tối trước khi xong một màn hình.
- **Do** ghi rõ đơn vị, nguồn và lý do khi thiếu số đo.
- **Do** đổi màu ở cả ba nơi: file này, `wifi/.../Themes/` và `theme/Theme.axaml`. Một test trong `manage` báo đỏ nếu chúng lệch nhau.

### Don't:
- **Don't** thêm màu nhấn thứ hai. Màu theo trang chỉ để chỉ đường, không dùng cho nút hay lựa chọn.
- **Don't** dùng `good`, `warn`, `bad` để trang trí, hoặc tô xanh cho điều chưa chắc chắn.
- **Don't** dùng vạch màu một bên, dải chuyển màu trang trí hay nền kính mờ.
- **Don't** thêm style cho `TextBox` vào theme chung. `password` có test cấm tham chiếu tới ô nhập chữ; hãy đổi màu bằng khóa `TextControl*`.
