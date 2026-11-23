---
name: Maritime Freight Settlement
colors:
  surface: '#faf8ff'
  surface-dim: '#d2d9f4'
  surface-bright: '#faf8ff'
  surface-container-lowest: '#ffffff'
  surface-container-low: '#f2f3ff'
  surface-container: '#eaedff'
  surface-container-high: '#e2e7ff'
  surface-container-highest: '#dae2fd'
  on-surface: '#131b2e'
  on-surface-variant: '#3e4947'
  inverse-surface: '#283044'
  inverse-on-surface: '#eef0ff'
  outline: '#6e7977'
  outline-variant: '#bdc9c6'
  surface-tint: '#006a63'
  primary: '#005c55'
  on-primary: '#ffffff'
  primary-container: '#0f766e'
  on-primary-container: '#a3faef'
  inverse-primary: '#80d5cb'
  secondary: '#006398'
  on-secondary: '#ffffff'
  secondary-container: '#5bb8fe'
  on-secondary-container: '#00476e'
  tertiary: '#7d4200'
  on-tertiary: '#ffffff'
  tertiary-container: '#a15600'
  on-tertiary-container: '#ffe6d5'
  error: '#ba1a1a'
  on-error: '#ffffff'
  error-container: '#ffdad6'
  on-error-container: '#93000a'
  primary-fixed: '#9cf2e8'
  primary-fixed-dim: '#80d5cb'
  on-primary-fixed: '#00201d'
  on-primary-fixed-variant: '#00504a'
  secondary-fixed: '#cce5ff'
  secondary-fixed-dim: '#93ccff'
  on-secondary-fixed: '#001d31'
  on-secondary-fixed-variant: '#004b73'
  tertiary-fixed: '#ffdcc3'
  tertiary-fixed-dim: '#ffb77d'
  on-tertiary-fixed: '#2f1500'
  on-tertiary-fixed-variant: '#6e3900'
  background: '#faf8ff'
  on-background: '#131b2e'
  surface-variant: '#dae2fd'
typography:
  headline-xl:
    fontFamily: Plus Jakarta Sans
    fontSize: 2rem
    fontWeight: '700'
    lineHeight: 2.5rem
  headline-lg:
    fontFamily: Plus Jakarta Sans
    fontSize: 1.5rem
    fontWeight: '600'
    lineHeight: 2rem
  headline-md:
    fontFamily: Plus Jakarta Sans
    fontSize: 1.25rem
    fontWeight: '600'
    lineHeight: 1.75rem
  headline-sm:
    fontFamily: Plus Jakarta Sans
    fontSize: 1.125rem
    fontWeight: '600'
    lineHeight: 1.5rem
  body-lg:
    fontFamily: Inter
    fontSize: 1rem
    fontWeight: '400'
    lineHeight: 1.5rem
  body-md:
    fontFamily: Inter
    fontSize: 0.875rem
    fontWeight: '400'
    lineHeight: 1.25rem
  body-sm:
    fontFamily: Inter
    fontSize: 0.8125rem
    fontWeight: '400'
    lineHeight: 1.125rem
  label-lg:
    fontFamily: Inter
    fontSize: 0.875rem
    fontWeight: '600'
    lineHeight: 1.25rem
  label-md:
    fontFamily: Inter
    fontSize: 0.8125rem
    fontWeight: '500'
    lineHeight: 1rem
  label-sm:
    fontFamily: Inter
    fontSize: 0.75rem
    fontWeight: '600'
    lineHeight: 1rem
rounded:
  sm: 0.125rem
  DEFAULT: 0.25rem
  md: 0.375rem
  lg: 0.5rem
  xl: 0.75rem
  full: 9999px
spacing:
  gutter: 1.5rem
  margin: 2rem
  space-xs: 0.25rem
  space-sm: 0.5rem
  space-md: 1rem
  space-lg: 1.5rem
  space-xl: 2rem
---

## Bảng giá (TASK-31)

Khi thiết kế form nhiều Dòng giá, trang chi tiết và xác nhận Gửi duyệt, đọc [thiết kế TASK-31](docs/design/task-31-pricelists.md#hành-vi-giao-diện). Dùng các component hiện có và bảng dữ liệu bên dưới: cột Đơn giá căn phải, số dạng tabular; Đơn vị tính chỉ đọc theo Dịch vụ. Lỗi gắn đúng trường/dòng và giữ dữ liệu đã nhập. Sau Lưu nháp mở chi tiết; Gửi duyệt là thao tác riêng tại chi tiết, hiển thị Chờ duyệt cùng tiến độ từ API. Các nút của task chỉnh sửa/phiên bản/phê duyệt chỉ xuất hiện khi phần tương ứng được triển khai và có quyền.

## Brand & Style

Hệ thống tập trung vào việc quản trị chứng từ thanh toán, biểu phí cước tàu, công nợ lưu bãi (demurrage/detention) và giải ngân đối tác cảng biển. Thiết kế hướng tới sự chính xác, minh bạch, giảm thiểu căng thẳng thị giác khi đối soát bảng biểu lớn trong môi trường văn phòng giao nhận vận tải.

Phong cách định hình: **Chủ nghĩa tối giản chức năng (Functional Corporate Minimalism)**. 
- Loại bỏ triệt để các hiệu ứng trang trí không tạo ra giá trị nghiệp vụ (không đổ bóng dày, không dùng dải màu gradient đa sắc, không sử dụng card thông số KPI cồng kềnh với đồ họa dư thừa).
- Tận dụng khoảng trắng có kiểm soát để tạo cảm giác thoáng đãng, cấu trúc lưới nghiêm ngặt nhằm sắp xếp dày đặc dữ liệu kế toán - tài vận mà vẫn dễ quét mắt đọc thông tin.
- Tạo dựng niềm tin qua đường nét dứt khoát, độ tương phản văn bản cao và các nhãn trạng thái trực quan, tường minh.

## Colors

Bảng màu được tối ưu hóa cho độ tương phản cao, xử lý tài liệu tài chính kéo dài mà không gây mỏi mắt:

- **Nền & Bề mặt:** 
  - Nền tổng thể: `#F8FAFC` (Slate 50) tạo nền tảng êm dịu, ấm áp nhẹ thay vì trắng gắt.
  - Nền bảng biểu, thẻ nội dung và sidebar: `#FFFFFF` (White).
  - Viền phân định cấu trúc: `#E2E8F0` (Slate 200).
- **Văn bản & Nhãn:**
  - Tiêu đề, dữ liệu tiền tệ chính: `#0F172A` (Slate 900) với độ sắc nét tuyệt đối.
  - Nội dung thường nhật: `#1E293B` (Slate 800).
  - Nhãn phụ, tiêu đề cột bảng, mô tả mã cước: `#475569` (Slate 600). Tuyệt đối không dùng sắc xám mờ hơn `#64748B` cho văn bản nhằm duy trì chuẩn tiếp cận WCAG AAA.
- **Màu sắc thương hiệu & Hành động:**
  - Primary (Màu nhấn chính - Deep Teal): `#0F766E` mang cảm giác tin cậy, thâm niên hàng hải, dùng cho nút thao tác chính (Xác nhận bảng kê, Ký số). Hover: `#115E59`.
  - Secondary (Ocean Blue): `#0284C7` biểu trưng cho logistics biển, dùng cho liên kết mã vận đơn (Bill of Lading), số container, bộ lọc đang hoạt động. Hover: `#0369A1`.
- **Màu trạng thái nghiệp vụ (Badge & Indicator):** Áp dụng cấu trúc nền nhạt (Tint 50/100) kết hợp chữ và viền đậm nét:
  - *Hoàn tất / Đã ký (Signed):* Nền `#F0FDF4`, chữ `#15803D`, viền `#BBF7D0`.
  - *Chờ duyệt / Chờ ký / Sắp đến hạn:* Nền `#FFFBEB`, chữ `#B45309`, viền `#FDE68A`.
  - *Quá hạn / Từ chối / Tranh chấp:* Nền `#FFF1F2`, chữ `#BE123C`, viền `#FECDD3`.
  - *Bản nháp / Lưu tạm:* Nền `#F1F5F9`, chữ `#475569`, viền `#CBD5E1`.

## Typography

Hệ số kiểu chữ kết hợp giữa tính hiện đại, sắc nét của **Plus Jakarta Sans** cho tiêu đề tài chính và tính kỹ thuật, trung tính cao độ của **Inter** cho dữ liệu bảng biểu, con số tiền tệ:

- **Giới hạn kích thước:** Tuyệt đối không dùng cỡ chữ dưới `0.75rem` (12px) trong bất kỳ tình huống nào để đảm bảo chứng từ không bị nhầm lẫn giữa các số hiệu 0, 8, 3, 6, 9.
- **Định dạng số:** Toàn bộ cột số dư, mã cước, số lượng TEU, mã vận đơn B/L phải sử dụng thuộc tính `font-feature-settings: 'tnum' on, 'zero' on` (Tabular Numbers) để các con số thẳng hàng hoàn hảo theo phương dọc khi đối soát.
- **Cấp độ tiêu đề:** Phân cấp rõ ràng, sắc nét với trọng lượng bán đậm (600) hoặc đậm (700), không dùng kiểu chữ hoa toàn bộ (uppercase) tràn lan gây cản trở tốc độ đọc, chỉ dùng chữ hoa cho mã tiền tệ (VND, USD) hoặc mã container tiêu chuẩn ISO.

## Layout & Spacing

Hệ thống xây dựng trên cơ sở chuẩn nhịp **8px (8-point grid)**, đảm bảo tính liên kết chặt chẽ giữa các thành phần giao diện văn phòng:

- **Bố cục khung chính (Desktop 1440px):**
  - **Sidebar:** Độ rộng cố định `260px` hoặc `280px`, neo tĩnh bên trái, nền trắng, phân tách bằng đường biên đơn sắc `1px` màu `#E2E8F0`. 
  - **Khu vực làm việc (Main Canvas):** Mở rộng linh hoạt (fluid grid) với khoảng đệm an toàn `2rem` (32px), bề rộng tối đa của các khối dữ liệu là `1600px` để tránh kéo giãn mắt quá mức trên màn hình siêu rộng (Ultra-wide).
  - **Cấu trúc chân Sidebar (User Anchor):** Khu vực hồ sơ người dùng đặt ở đáy sidebar với chiều cao cố định `64px` hoặc `72px`, đệm trong `space-md`, hiển thị ảnh đại diện vuông bo nhẹ góc (36x36px), tên nhân viên, vai trò (ví dụ: *Chuyên viên Kế toán Cảng* / *Admin*) và nút chuyển trạng thái/đăng xuất bố trí tinh tế không chiếm dụng diện tích.
- **Nhịp độ khoảng cách:**
  - `space-xs` (4px): Khoảng cách giữa icon và văn bản nội tại nhãn.
  - `space-sm` (8px): Khoảng cách giữa các nhãn lọc, đệm giữa các hàng bảng biểu nén.
  - `space-md` (16px): Khoảng cách mặc định giữa các phần tử form, padding tiêu chuẩn của bảng kê.
  - `space-lg` (24px): Khoảng cách giữa các khối chức năng, bộ lọc tìm kiếm và bảng dữ liệu.
  - `space-xl` (32px): Khoảng cách giữa tiêu đề trang và vùng nội dung chính.

## Elevation & Depth

Thiết kế tối giản loại bỏ bóng đổ mờ dày đặc, thay thế bằng kỹ thuật **Phân lớp ranh giới phẳng (Flat Layering & Crisp Borders)**:

- **Bề mặt & Chiều sâu:**
  - Không sử dụng các tầng bóng lớn kiểu thả nổi (drop-shadow).
  - Độ sâu cấp thấp (Cards, Bảng dữ liệu): Sử dụng nền `#FFFFFF` nổi bật trên nền canvas `#F8FAFC` được viền tinh tế bằng `1px solid #E2E8F0`. Không dùng bóng cho các container thông thường.
  - Chiều sâu tương tác (Dropdown menu, Bộ lọc ngày tháng, Dialog ký số): Sử dụng bóng siêu nhẹ, khuếch tán rộng để phân biệt lớp ngữ cảnh: `box-shadow: 0 4px 12px -2px rgba(15, 23, 42, 0.08), 0 2px 4px -2px rgba(15, 23, 42, 0.04)`.
- **Trạng thái trỏ chuột (Hover):**
  - Hàng bảng biểu: Đổi màu nền từ `#FFFFFF` sang `#F1F5F9` với quá trình chuyển màu mềm mại (`transition: background-color 150ms ease`).
  - Nút bấm và thẻ: Nâng nhẹ đường viền lên gam màu đậm hơn một tông (từ Slate 200 lên Slate 300) thay vì đẩy bóng lên cao.

## Shapes

Hệ thống sử dụng mức độ bo góc **Mềm (Soft - Level 1)**:

- Các thành phần vi mô (Buttons, Input, Badge trạng thái, Checkbox): Bo góc `0.25rem` (4px). Giữ cấu trúc vuông vắn, đem lại cảm giác trang trọng, tin cậy của tài liệu kế toán cảng.
- Thẻ khối (Cards), Bảng tổng hợp công nợ, Modal: Bo góc `0.375rem` - `0.5rem` (6px - 8px).
- Tuyệt đối tránh phong cách bo tròn mềm mại quá mức (Pill-shaped) cho các ô nhập liệu và card chức năng, vì độ tròn lớn làm mất đi diện tích hiển thị của các chuỗi số liệu tài chính dài. Chỉ cho phép các thẻ trạng thái cực nhỏ có bo góc tròn nhẹ để tạo nhịp điệu nhận diện nhanh.

## Components

### 1. Bảng dữ liệu đối soát cước & công nợ (Data Grid)
- Trục xương sống của hệ thống. Dòng tiêu đề cột dùng nền `#F8FAFC`, chữ `#475569`, kiểu chữ `label-md`, viền đáy `2px solid #CBD5E1`.
- Các hàng dữ liệu có chiều cao tối ưu `48px` cho chế độ chuẩn và `40px` cho chế độ thu gọn (Compact View).
- Cột số liệu căn phải hoàn toàn; cột trạng thái và mã văn bản căn trái; thao tác (Action buttons) gom nhóm ở cột cuối cùng căn phải.

### 2. Nút bấm (Buttons)
- **Primary:** Nền `#0F766E`, chữ trắng, không viền, bo góc 4px. Trạng thái rê chuột đổi sang `#115E59`. Dành cho hành động tối cao: "Xác nhận đối soát", "Ký duyệt lệnh chi".
- **Secondary:** Nền trắng, viền `1px solid #CBD5E1`, chữ `#0F172A`. Rê chuột: nền `#F8FAFC`, viền `#94A3B8`. Dành cho "Xuất file Excel", "In bảng tính", "Lọc nâng cao".
- **Destructive:** Nền trắng, viền `1px solid #FECDD3`, chữ `#BE123C`. Dành cho "Hủy bảng kê", "Từ chối thanh toán".

### 3. Nhãn trạng thái (Status Badges)
- Chiều cao cố định `24px`, đệm ngang `8px`, bán kính bo `4px`.
- Kèm icon chấm tròn nhỏ (Status dot) kích thước `6px` phía trước nhãn để hỗ trợ người dùng nhận diện nhanh:
  - *Signed / Hoàn tất:* Nền xanh nhạt, chấm xanh lá `#16A34A`.
  - *Chờ duyệt / Chờ ký:* Nền hổ phách nhạt, chấm vàng cam `#D97706`.
  - *Quá hạn / Tranh chấp:* Nền hồng nhạt, chấm đỏ đậm `#E11D48`.
  - *Nháp:* Nền xám nhạt, chấm xám `#64748B`.

### 4. Ô nhập liệu & Bộ lọc (Inputs & Filters)
- Chiều cao `36px` hoặc `40px`. Nền `#FFFFFF`, viền `1px solid #CBD5E1`.
- Trạng thái tập trung (Focus): Viền đổi màu sang `#0284C7`, tỏa viền mỏng ngoài `0 0 0 3px rgba(2, 132, 199, 0.15)`, không có shadow đen mờ.

### 5. Checkbox & Radio
- Kích thước `16x16px`, bo góc nhẹ `3px` cho checkbox.
- Trạng thái chưa chọn: Viền `#94A3B8`, nền trắng. Khi được chọn: Nền `#0F766E`, viền `#0F766E`, icon dấu tích màu trắng rõ ràng.

### 6. Khối tóm lược số dư (Condensed Metric Strip)
- Thay thế các khối Card KPI đồ sộ bằng dải thanh tóm lược (Metric Strip) thanh mảnh, trải ngang trên đỉnh bảng công nợ. 
- Mỗi số liệu được chia tách bằng đường kẻ dọc `1px solid #E2E8F0`, hiển thị ngắn gọn: Tên chỉ số (`label-sm`), Giá trị tiền tệ lớn rõ ràng (`headline-md`) kèm mã đồng tiền nhỏ màu Slate 500 phía sau. Không dùng icon trang trí nền to bản hay đồ thị mini gây nhiễu.
