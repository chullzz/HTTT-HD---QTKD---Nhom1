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

## Bảng giá

Form nhiều Dòng giá, trang chi tiết và xác nhận Gửi duyệt có mô tả hành vi tại [thiết kế Bảng giá](docs/design/task-31-pricelists.md#hành-vi-giao-diện). Dùng các component hiện có và bảng dữ liệu bên dưới: cột Đơn giá căn phải, số dạng tabular; Đơn vị tính chỉ đọc theo Dịch vụ. Lỗi gắn đúng trường/dòng và giữ dữ liệu đã nhập. Sau Lưu nháp mở chi tiết; Gửi duyệt là thao tác riêng tại chi tiết, hiển thị Chờ duyệt cùng tiến độ từ API. Nút Chỉnh sửa, Tạo phiên bản và các nút quyết định duyệt chỉ hiện khi người dùng có Quyền tương ứng.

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

### 7. Tự lưu nháp form (`useFormDraft`)
Dùng cho mọi form tạo hoặc sửa hồ sơ. Ba phần dùng chung: hook `useFormDraft`, `FormDraftBanner` đặt ở đầu form, và `UnsavedChangesGuard` đã gắn sẵn ở `App.jsx` (trang không tự gọi `useBlocker` hay `beforeunload`).

```jsx
const formDraft = useFormDraft('contract', contractId, {
  values: form,
  initialValues, // form lúc bắt đầu sửa; tạo mới thì truyền form trống; đang tải hoặc chỉ xem thì truyền null
  onRestore: (draft) => setForm((current) => ({ ...current, ...draft })),
});

<FormDraftBanner formDraft={formDraft} />

const saved = await apiFetch(...);
if (!saved) return;       // hết phiên: apiFetch trả về null và đang chuyển tới trang đăng nhập, nháp được giữ
formDraft.clearDraft();   // lưu hoặc gửi thành công: xóa nháp trước khi chuyển trang
navigate(...);
```

- **Khóa nháp** gồm người dùng, tên form và id Hồ sơ. Form tạo mới để trống `recordId`. Mỗi form dùng một tên riêng. Tạo mới từ một Hồ sơ gốc thì truyền id của Hồ sơ gốc, ví dụ tạo Phụ lục: `useFormDraft('addendum-create', contractId, ...)`, để nháp của hai Hợp đồng không lẫn nhau.
- **Chủ nháp** được chốt lúc mở form. Hết phiên hoặc người khác đăng nhập ở tab khác thì nháp vẫn thuộc người đã nhập và không bị xóa.
- **`initialValues` phải giữ nguyên nội dung giữa các lần render**, chỉ đổi khi dữ liệu gốc đổi. Form có giá trị sinh ngẫu nhiên, ví dụ `key: crypto.randomUUID()` của dòng Bảng giá, thì tạo một lần bằng `useState` hoặc `useMemo`; tạo lại mỗi lần render sẽ gây render vô hạn.
- **Trang vừa xem vừa sửa** chỉ truyền `initialValues` khi đang sửa, còn lại truyền `null`. Nếu không, form trống bị so với Hồ sơ và bị coi là chưa lưu.
- **Trang mở Hồ sơ bằng tham số query** như `/khach-hang?id=...` truyền thêm `recordParam: 'id'` để đổi Hồ sơ cũng hỏi như rời trang. Đưa form về rỗng sau khi id đã đổi, không làm trước khi chuyển: người dùng có thể chọn Ở lại.
- **Cổng khách hàng** truyền thêm `getOwnerId: () => getCustomerAccount()?.id`. Không có người đăng nhập thì không lưu nháp, vẫn hỏi khi rời trang.
- **Nội dung hiển thị:** "Có bản nháp lúc 14:05" với hai nút Khôi phục và Bỏ nháp; "Đã lưu nháp lúc 14:05" khi đang nhập. Bản nháp của ngày khác hiện thêm ngày.
- **Khi còn bản nháp cũ chưa chọn**, nội dung mới nhập chưa được tự lưu để không ghi đè bản cũ.
- **Mật khẩu** không được lưu: hook tự bỏ trường có tên chứa `password`, `pwd`, `matKhau`. Trường nhạy cảm khác thì khai báo trong `excludeFields`.
- **Tệp chưa tải lên** không được lưu, chỉ nhớ tên để nhắc chọn lại cho tới khi chọn đủ. Giữ tệp (`File`) trong `values` để hook nhận ra.
- **Sau khi lưu mà vẫn ở lại form**, cập nhật `initialValues` theo dữ liệu mới từ API.
- **Đóng tab hoặc tải lại trang** hiện hộp thoại của trình duyệt, vì trình duyệt không cho thay bằng hộp thoại riêng.
- **Test component và hook** đặt trong `frontend/tests/vitest/`; `npm test` chạy cả bộ này và bộ hàm thuần `tests/*.test.js`.
- **Hai tab mở cùng một form** dùng chung một bản nháp; tab ghi sau thắng.

### 8. Thông báo kết quả (toast)
`ToastHost` đã gắn sẵn ở `App.jsx`, dùng cho cả trang nội bộ và Cổng khách hàng. Trang chỉ gọi `showToast` của `src/services/feedback.js`, không tạo state thông báo riêng.

```jsx
showToast({ title: 'Đã gửi duyệt hợp đồng.' });                                     // type mặc định là 'success'
showToast({ type: 'error', title: 'Không gửi duyệt được', message: err.message });  // 'info', 'warning', 'error'
```

- **Tự ẩn:** chỉ `success` tự ẩn sau 5 giây. `info`, `warning`, `error` ở lại tới khi người dùng đóng. Mỗi lúc chỉ có một toast, toast mới thay toast cũ.
- **Khi nào dùng:** kết quả của một thao tác như lưu, gửi duyệt, tải tệp; cả thành công lẫn lỗi API. Gọi trước `navigate(...)` thì toast vẫn hiện ở trang mới.
- **Hiện tại chỗ, không dùng toast:** lỗi kiểm tra ô nhập (ngay tại ô), lỗi tải dữ liệu (`ErrorState` hoặc `AlertBanner`), trạng thái của Hồ sơ, và khối có danh sách, link hay nút mà người dùng cần xử lý tiếp (ví dụ các dòng thiếu giá, link mở Hồ sơ đang trùng).

### 9. Hộp thoại xác nhận (`confirmDialog`)
```jsx
if (!await confirmDialog({
  title: 'Xóa quy trình?',
  message: 'Quy trình sẽ không dùng được cho hồ sơ mới.',
  confirmLabel: 'Xóa',
  destructive: true, // nút đỏ, dùng cho thao tác làm mất dữ liệu
})) return;
```

- Trả về `true` khi xác nhận; `false` khi bấm Hủy, `Esc` hoặc chuyển sang trang khác.
- `title` là câu hỏi, `message` nêu hệ quả, `confirmLabel` là động từ của thao tác. Không dùng "OK" hay "Đồng ý" chung chung.
- Cần nhập thêm dữ liệu bắt buộc khi xác nhận (lý do hủy, hạn thanh toán) thì dùng `Modal` riêng.
- Chỉ có ô không bắt buộc (ghi chú) thì dựng `<ConfirmDialog>` trực tiếp, đặt ô nhập trong `children`; `pending` khóa hộp thoại trong lúc gửi.

### 10. Trạng thái danh sách (`ListState`)
Mọi danh sách và bảng tải từ API dùng `LoadingState`, `EmptyState`, `ErrorState` của `components/ui/ListState.jsx`, theo đúng thứ tự dưới đây:

```jsx
{loading ? <LoadingState colSpan={6} message="Đang tải danh sách hợp đồng…" />
  : error ? <ErrorState colSpan={6} message={error} onRetry={load} />
  : items.length === 0 ? <EmptyState colSpan={6} title="Chưa có hợp đồng nào." />
  : items.map(...)}
```

- Trong `<tbody>` thì truyền `colSpan` bằng số cột; ngoài bảng thì bỏ.
- Tải lỗi chỉ hiện `ErrorState`, không hiện kèm "Chưa có dữ liệu". Luôn truyền `onRetry` khi tải lại được.
- `EmptyState` phân biệt chưa có dữ liệu với không có kết quả khớp bộ lọc. `hint` và `action` chỉ ra việc làm tiếp theo nếu có.

## Quy tắc điều hướng & Trang Việc cần làm

Áp dụng thống nhất cho toàn bộ ứng dụng nội bộ và **Cổng khách hàng** (`PB-70`, chốt ở `TASK-115`, làm đầu vào triển khai cho `TASK-116` và `TASK-117`). Thuật ngữ hiển thị theo [CONTEXT.md](CONTEXT.md).

### 1. Mục tiêu số lần nhấp
- **Tối đa 3 lần nhấp** tính từ trang chủ sau khi đăng nhập (**Việc cần làm** `/` ở ứng dụng nội bộ, **Trang của tôi** `/cong-khach-hang` ở Cổng khách hàng) tới màn hình làm việc chính (mở form tạo mới, mở chi tiết hồ sơ cần sửa/duyệt/ký hoặc màn hình thao tác).
- Mọi thao tác lặp lại hằng ngày của từng vai trò (tạo hồ sơ thường dùng, mở hồ sơ chờ duyệt, mở hồ sơ bị Yêu cầu sửa, xác nhận hồ sơ trên Cổng khách hàng) phải đạt **1–2 lần nhấp** từ trang chủ.
- Không điều hướng mặc định sau đăng nhập vào màn hình danh sách có thể trả lỗi `403` cho vai trò không phải Kinh doanh (khắc phục lỗi hiện tại khi Ban Giám đốc, Kế toán và Quản trị hệ thống đều rơi vào `/bang-gia`).

### 2. Quy tắc điều hướng chuẩn

| Hạng mục | Quy tắc bắt buộc |
|---|---|
| **Trang đích sau đăng nhập** | Người dùng nội bộ vào trang **Việc cần làm** (`/`) hiển thị đúng khối việc theo Quyền (trừ khi `mustChangePassword = true` → `/doi-mat-khau` hoặc có `location.state.from` hợp lệ). Tài khoản khách hàng vào `/cong-khach-hang` (hoặc `redirect` hợp lệ trong `/cong-khach-hang/*`). |
| **Breadcrumb** | Bắt buộc **bấm được** ở mọi cấp cha, hiển thị ngay trên `Header` (nội bộ) và đầu trang (Cổng khách hàng) theo cấu trúc `Trang chủ / Phân hệ (hoặc Danh sách) / Mã hồ sơ hoặc hành động`. Mục cuối cùng là trang hiện tại (chữ `#0F172A`, đậm 600, không bấm); các cấp trước là `<Link>` màu `#475569` hover `#0F766E` và giữ query bộ lọc khi quay về danh sách. Không dùng text tĩnh không bấm được như hiện tại ở `Header.jsx`. |
| **Nút Quay lại** | Mọi trang chi tiết / tạo mới / chỉnh sửa có nút **Quay lại** đặt cố định ở góc trên bên trái vùng nội dung. Quay về đúng trang danh sách kèm bộ lọc, từ khóa tìm kiếm và số trang đang xem (đồng bộ qua `useSearchParams` / `location.search`, không hard-code `navigate('/hop-dong')` làm mất bộ lọc và không dùng `navigate(-1)` trần khi có nguy cơ thoát khỏi ứng dụng khi mở link trực tiếp). |
| **Hành vi sau khi lưu / gửi** | Tạo mới xong chuyển sang trang chi tiết bằng `navigate('<detail-path>', { replace: true })` (để bấm Back không quay lại form trống). Sửa, Gửi duyệt, Duyệt, Hủy hoặc Xác nhận xong **ở lại trang chi tiết**, tải lại dữ liệu mới nhất và hiển thị thông báo kết quả rõ ràng; không tự đẩy người dùng về danh sách. |
| **Thông báo kết quả** | Kết quả thao tác báo bằng toast dùng chung ([Components, mục 8](#8-thông-báo-kết-quả-toast)); lỗi ô nhập, lỗi tải và khối cần xử lý tiếp hiện tại chỗ. **Cấm** dùng `window.alert()`. Không chèn mã kỹ thuật (`CTR-xx`, `PRC-xx`, `PAY-xx`, `APR-xx`, `UC-xx`, `PB-xx`) vào thông báo người dùng. |
| **Hộp thoại xác nhận** | Dùng chung **một component `ConfirmDialog`** (xây trên `Modal.jsx`, gọi qua `confirmDialog`, xem [Components, mục 9](#9-hộp-thoại-xác-nhận-confirmdialog)) cho mọi thao tác phá hủy, chuyển trạng thái quan trọng, đăng xuất hoặc rời form chưa lưu: tiêu đề rõ ràng, mô tả hệ quả, 2 nút `Hủy` (Secondary) và nút hành động chính (Primary `#0F766E` hoặc Destructive `#BE123C`), hỗ trợ phím `Esc` để đóng và `Enter` để xác nhận khi hợp lệ. **Cấm** dùng `window.confirm()`. |
| **Đường dẫn sai (404)** | Bổ sung trang **Không tìm thấy** (`NotFoundPage`) cho cả `<Route path="*">` nội bộ (nút "Về trang Việc cần làm" → `/`) và `/cong-khach-hang/*` (nút "Về Trang của tôi" → `/cong-khach-hang`). Không âm thầm redirect khi người dùng gõ sai URL hoặc mở đường dẫn cũ đã hỏng. |
| **Cổng khách hàng** | Áp dụng đầy đủ 7 quy tắc trên trong `CustomerPortalLayout`: giữ thanh điều hướng gọn (`flex-wrap` khi màn hình nhỏ), thêm breadcrumb bấm được ở trang chi tiết, nút Quay lại giữ bộ lọc query, thông báo kết quả và hộp thoại xác nhận dùng chung component với ứng dụng nội bộ, không hiển thị Phòng ban/Vai trò. |

### 3. Đề xuất nội dung trang Việc cần làm theo từng vai trò (đầu vào `TASK-116`)

Trang **Việc cần làm** (`/`) chỉ dựng các khối tương ứng với Quyền thực tế của Người dùng (`hasPermission` / `hasAnyPermission`), kèm thanh **Tạo nhanh** ở góc trên bên phải. Mỗi dòng hồ sơ bấm trực tiếp để mở trang chi tiết trong **1 lần nhấp**.

| Vai trò / Nhóm | Khối 1 (Ưu tiên cao nhất) | Khối 2 | Khối 3 | Nút tạo nhanh (1 nhấp) |
|---|---|---|---|---|
| **Nhân viên Kinh doanh** | **Hồ sơ của tôi bị Yêu cầu sửa** (Hợp đồng, Phụ lục, Bảng giá bị trả về — kèm lý do tóm tắt) | **Bản nháp đang dở** của tôi (Hợp đồng, Phụ lục, Bảng giá ở trạng thái Nháp) | **Yêu cầu đăng ký dịch vụ mới** (`Chờ tiếp nhận`) & Bảng giá sắp hết hạn | `+ Tạo hợp đồng`, `+ Tạo bảng giá`, `+ Tạo khách hàng` |
| **Trưởng phòng Kinh doanh** | **Hồ sơ của phòng bị Yêu cầu sửa / quá hạn xử lý** | **Yêu cầu đăng ký dịch vụ mới** & **Bản nháp đang dở** | **Bảng giá sắp hết hiệu lực / Hợp đồng sắp hết hạn** | `+ Tạo hợp đồng`, `+ Tạo bảng giá`, `+ Tạo khách hàng` |
| **Nhân viên / Trưởng phòng Pháp chế** | **Hồ sơ chờ tôi kiểm tra** (`ApprovalInbox` — Hợp đồng & Phụ lục đang ở bước Pháp chế) | **Hồ sơ đã trả Yêu cầu sửa đang chờ nộp lại** | **Hồ sơ vừa duyệt gần đây** (tra cứu nhanh) | *(Không có nút tạo; nút chính: "Mở hàng đợi chờ duyệt")* |
| **Ban Giám đốc** | **Hồ sơ chờ tôi phê duyệt** (`ApprovalInbox` — Hợp đồng, Phụ lục, Bảng giá, Bảng thanh toán) | **Hồ sơ chờ tôi ký điện tử** (Phiên ký ở lượt Giám đốc, 1 nhấp mở `/ky-dien-tu/:sessionId`) | **Tóm lược số lượng chờ xử lý theo loại hồ sơ** (Metric Strip gọn) | *(Không có nút tạo; lối tắt: "Hàng đợi phê duyệt")* |
| **Nhân viên / Trưởng phòng Khai thác** | **Kỳ sản lượng Khách hàng báo sai / Chờ đối soát lại** | **Kỳ sản lượng chưa đối soát hoặc đã Đồng ý chờ khóa kỳ** (ưu tiên khóa kỳ với Trưởng phòng có `Volume.Lock`) | **Hợp đồng hiệu lực đang ghi nhận sản lượng trong tháng** | `+ Ghi nhận sản lượng`, `Đối soát & khóa kỳ` |
| **Nhân viên / Trưởng phòng Kế toán** | **Bảng thanh toán bị Yêu cầu sửa / Khách hàng báo sai** | **Kỳ sản lượng đã khóa chưa lập Bảng thanh toán** (1 nhấp sang `/bang-thanh-toan/lap-moi`) | **Bảng thanh toán Nháp / Đã duyệt chờ gửi ký** | `+ Lập bảng thanh toán` |
| **Quản trị hệ thống** | **Quy trình phê duyệt Nháp chưa kích hoạt & Loại hồ sơ đang cấu hình** | **Tài khoản bị khóa / chưa đổi mật khẩu tạm** | **Nhật ký hệ thống gần nhất** (lối tắt lọc nhanh) | `+ Tạo người dùng`, `+ Vai trò & phân quyền`, `+ Danh mục dịch vụ` |
| **Khách hàng (Cổng khách hàng — `/cong-khach-hang`)** | **Hồ sơ chờ Quý khách xử lý** (xác nhận Hợp đồng/Phụ lục/Sản lượng hoặc ký điện tử — hiện thẳng danh sách tối đa 5 mục kèm nút hành động 1 nhấp) | **Hợp đồng & Bảng giá đang áp dụng** (rút gọn, bấm mã mở chi tiết) | **Lối tắt Sản lượng theo kỳ & Bảng thanh toán gần nhất** | `Xem tất cả hồ sơ chờ xử lý` |

