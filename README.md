# ABC Logistics — Maritime Freight Settlement (Frontend)

Hệ thống giao diện quản lý nghiệp vụ **Khách hàng (PB-01)** và **Hợp đồng (PB-02)** được kiến trúc theo mô hình **Component hóa tái sử dụng** (Reusable Layout & UI Components), chuẩn thiết kế **Functional Corporate Minimalism** (`DESIGN.md`).

---

## 1. Cấu trúc Component & Trang tổng hợp (Không Hardcode)

Hệ thống được gộp thành **2 trang nghiệp vụ chính** với vòng đời dữ liệu (Lifecycle & Reactive Validation) hoàn chỉnh:

### A. Layout chung (`src/components/layout/`)

- **`AppLayout.jsx`**: Layout khung bao bọc toàn bộ ứng dụng, quản lý responsive và nhịp lưới chuẩn 8px.
- **`Sidebar.jsx`**: Thanh điều hướng bên trái cố định 260px, tự động nhận diện module đang chọn (`activeModule`) kèm icon và dot chỉ báo.
- **`Header.jsx`**: Thanh breadcrumb động (`Kinh doanh › Khách hàng` hoặc `Kinh doanh › Hợp đồng`), nút chọn ngôn ngữ và chuông thông báo.
- **`Footer.jsx`**: Chân trang hệ thống Maritime Freight Settlement.

### B. Thành phần giao diện dùng chung (`src/components/ui/`)

- **`Card.jsx`**: Khung chứa thông tin phẳng, viền xám Slate 200, phân tách header và body linh hoạt.
- **`InputField.jsx`**: Ô nhập liệu chuẩn hóa, tự động xử lý trạng thái bắt buộc `*`, thông báo lỗi màu đỏ `#BE123C`, hỗ trợ định dạng số cố định cột `tabular-nums` và icon lịch / tìm kiếm.
- **`TextareaField.jsx`**: Ô văn bản nhiều dòng cho các điều khoản thanh toán & dịch vụ.
- **`Button.jsx`**: Nút bấm chuẩn thiết kế gồm Primary (`#0F766E`), Secondary (Outline viền mảnh), Destructive, và Ghost.
- **`Badge.jsx`**: Huy hiệu trạng thái với dot màu (`Đang hoạt động`, `Nháp`, `Chờ duyệt`, `Lỗi`).
- **`AlertBanner.jsx`**: Thanh thông báo trạng thái dạng Banner (`error`, `warning`, `success`, `info`).

### C. 2 Trang nghiệp vụ hợp nhất (`src/pages/`)

1. **`CustomerPage.jsx` (Hợp nhất toàn bộ PB-01)**:
   - **Form tạo & chỉnh sửa**: Nhập thông tin doanh nghiệp và liên hệ.
   - **Xử lý lỗi thiếu thông tin**: Khi bấm lưu mà để trống trường bắt buộc, trang kích hoạt `AlertBanner` lỗi màu đỏ và viền đỏ các ô tương ứng.
   - **Xử lý cảnh báo trùng MST**: Nhận diện MST `0314582796` đã tồn tại, hiển thị card thông tin khách hàng cũ kèm nút _"Mở hồ sơ khách hàng"_, tự động khóa nút lưu.
   - **Trang chi tiết đã lưu**: Khi dữ liệu hợp lệ, trang chuyển sang chế độ View với banner thành công, thẻ ghi nhận người tạo/thời gian, nút _"Chỉnh sửa"_ và nút _"+ Tạo hợp đồng"_.

2. **`ContractPage.jsx` (Hợp nhất toàn bộ PB-02)**:
   - **Form tạo & chỉnh sửa**: Lập mã HĐ, tên HĐ, giá trị, hiệu lực và điều khoản.
   - **Bộ chọn khách hàng (Searchable Dropdown)**: Tìm kiếm nhanh theo tên, mã KH hoặc MST, có badge trạng thái và dấu tích chọn.
   - **Xử lý lỗi ngày hiệu lực**: Báo đỏ và hiển thị `AlertBanner` khi ngày bắt đầu sau ngày kết thúc (`01/11/2027` > `31/10/2027`).
   - **Trang chi tiết hợp đồng nháp**: Chuyển sang chế độ View với badge `Nháp`, hiển thị giá trị tiền tệ kích thước lớn, nút _"Chỉnh sửa"_ và nút _"Gửi duyệt"_.

---

## 2. Hướng dẫn chạy ứng dụng

```powershell
cd "d:\HTTT-HD---QTKD---Nhom1"
npm run dev
```

Mở trình duyệt tại: **`http://localhost:3000`**.

Để bật API C# gửi hồ sơ trình duyệt (UC-03), mở thêm một terminal:

```powershell
cd "D:\HTTT-HD---QTKD---Nhom1"
dotnet run --project server\ContractApprovalApi.csproj
```

API kiểm tra khách hàng, thời gian hiệu lực và điều khoản bắt buộc; đồng thời dùng
`Idempotency-Key` và ràng buộc một tiến trình đang chạy cho mỗi hợp đồng để chặn gửi trùng.

> **Mẹo kiểm thử:** Trên đỉnh mỗi trang có thanh công cụ _"🧪 Kịch bản kiểm thử dữ liệu"_ để bạn bấm 1 chạm điền nhanh các tình huống lỗi hoặc thành công đúng theo từng hình mockup PDF!
