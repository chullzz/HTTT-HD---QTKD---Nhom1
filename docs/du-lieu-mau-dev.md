# Hướng dẫn sử dụng bộ dữ liệu mẫu Development (TASK-82)

Tài liệu này mô tả đầy đủ **tài khoản đăng nhập**, **mật khẩu**, **danh sách bảng được seed**, **sổ tay kịch bản demo** và **cách bật/tắt hoặc làm mới dữ liệu** khi chạy hệ thống ở môi trường `Development` ([ADR 0017](adr/0017-giu-postgresql-local-cho-moi-truong-phat-trien.md)).

---

## 1. Tài khoản đăng nhập & Mật khẩu chung

### 1.1. Tài khoản nội bộ (Ứng dụng Quản trị — `http://localhost:3000`)

- **Mật khẩu chung:** `Admin@123` (seed cố định qua EF Core migration `IdentitySeed`, giữ nguyên không thay đổi).
- Có thể đăng nhập bằng **Tên đăng nhập** hoặc **Email**.

| Tên đăng nhập | Email | Họ tên | Phòng ban | Vai trò | Dùng để demo nhanh |
|---|---|---|---|---|---|
| `admin` | `admin@abc.local` | Quản trị viên Hệ thống | Quản trị hệ thống | Quản trị hệ thống | Quản trị người dùng, vai trò, loại hồ sơ, quy trình phê duyệt, nhật ký |
| `hainam` | `hainam@abc.local` | Đỗ Hải Nam | Quản trị hệ thống | Quản trị hệ thống | Tài khoản quản trị thứ 2 (test khóa tài khoản / không khóa admin cuối) |
| `minhanh` | `minhanh@abc.local` | Nguyễn Minh Anh | Kinh doanh | Nhân viên Kinh doanh | Phụ trách Tân Cảng, Gemadept, Sotrans, Viconship; lập/sửa HĐ, Phụ lục, Bảng giá |
| `vanbinh` | `vanbinh@abc.local` | Trần Văn Bình | Kinh doanh | Nhân viên Kinh doanh | Phụ trách Hải An, Vinafco, Nam Hải, Transimex; sửa HĐ bị Yêu cầu sửa (`HD-2025-0003`) |
| `thuha` | `thuha@abc.local` | Lê Thu Hà | Kinh doanh | Trưởng phòng Kinh doanh | Xem toàn bộ Hợp đồng (`Contract.ViewAll`), quản lý kinh doanh |
| `quocminh` | `quocminh@abc.local` | Phạm Quốc Minh | Pháp chế | Nhân viên Pháp chế | Hộp thư chờ duyệt có sẵn `HD-2025-0002`, `HD-2025-0015`, Phụ lục `HD-2025-0006-PL02` |
| `thitrang` | `thitrang@abc.local` | Võ Thị Trang | Pháp chế | Nhân viên Pháp chế | Đồng thẩm định Pháp chế (ADR 0006 — ai nhận xử lý trước thì bước xong) |
| `duchung` | `duchung@abc.local` | Hoàng Đức Hùng | Ban Giám đốc | Giám đốc | Hộp thư chờ duyệt có sẵn `HD-2025-0014` (bước 2), `BG-2025-0009`, `BG-2025-0010` |
| `minhhoang` | `minhhoang@abc.local` | Vũ Minh Hoàng | Khai thác | Nhân viên Khai thác | Quản lý 12 kỳ sản lượng, xuất bảng kê PDF/Excel và đối soát ý kiến Khách hàng |
| `quanghuy` | `quanghuy@abc.local` | Lê Quang Huy | Khai thác | Trưởng phòng Khai thác | Kiểm tra đối soát và Khóa kỳ sản lượng chuyển Kế toán (`Volume.Lock`), sửa sản lượng sau khóa kỳ (`Volume.AdjustLocked`) |
| `thuhuong` | `thuhuong@abc.local` | Đặng Thu Hương | Kế toán | Nhân viên Kế toán | Quản lý Bảng thanh toán & Công nợ Tân Cảng, Gemadept |
| `baongoc` | `baongoc@abc.local` | Ngô Bảo Ngọc | Kế toán | Trưởng phòng Kế toán | Giám sát Bảng thanh toán & Công nợ quá hạn Hải An (`TT-2025-0004`), Sotrans |

### 1.2. Tài khoản Cổng khách hàng (`customer_accounts`)

- **Mật khẩu chung:** `Khachhang@123` (đạt chính sách `CustomerPasswordPolicy`).

| Email đăng nhập | Doanh nghiệp liên kết | Mã KH | Trạng thái | Dùng để demo |
|---|---|---|---|---|
| `portal@tancang-demo.vn` | Công ty CP Tiếp vận Tân Cảng Sài Gòn | `KH-2025-0001` | `Active` | Khách hàng trọng điểm: HĐ Hiệu lực, Phụ lục, Bảng giá, Ký lượt 2 (`HD-2025-0006`), Thanh toán & Công nợ |
| `portal@haian-demo.vn` | Công ty TNHH Vận tải Biển Hải An | `KH-2025-0002` | `Active` | Xác nhận HĐ trước khi ký (`HD-2025-0005`, `HD-2025-0009-PL01`), xem Công nợ quá hạn (`TT-2025-0004`) |
| `portal@gemadept-demo.vn` | Công ty CP Gemadept Logistics | `KH-2025-0004` | `Active` | Xem HĐ container lạnh (`HD-2025-0010`), Bảng giá, Công nợ trả một phần (`TT-2025-0005`) |
| `portal@sotrans-demo.vn` | Công ty CP Kho vận Miền Nam (Sotrans) | `KH-2025-0008` | `Active` | Xem HĐ kho ngoại quan (`HD-2025-0011`), Bảng thanh toán chưa đến hạn (`TT-2025-0006`) |
| `portal@viconship-demo.vn` | Công ty CP Container Việt Nam (Viconship) | `KH-2025-0010` | `Active` | Hợp đồng đã gửi phản hồi trước khi ký (`HD-2025-0012` — `FeedbackSubmitted`) |
| `portal@transimex-demo.vn` | Công ty CP Transimex | `KH-2025-0011` | `Active` | Hợp đồng đã xác nhận và đang chờ KH ký điện tử lượt 2 (`HD-2025-0013`) |
| `portal@vinafco-demo.vn` | Công ty CP Vinafco | — | `PendingVerification` | Demo tài khoản chưa kích hoạt email (chặn đăng nhập theo UC-07.1) |
| `portal@namhai-demo.vn` | Công ty CP Cảng và Tiếp vận Nam Hải | — | `PendingVerification` | Demo tài khoản chờ kích hoạt thứ 2 |
| `portal@mekong-demo.vn` | Công ty CP Kho vận Mê Kông | `KH-2025-0003` | `Locked` | Demo tài khoản khách hàng bị khóa (trả `403` khi đăng nhập) |
| `portal@phumy-demo.vn` | Công ty TNHH Kho bãi Cảng Phú Mỹ | `KH-2025-0012` | `Locked` | Demo tài khoản khách hàng bị khóa thứ 2 |

---

## 2. Danh sách bảng được seed & Quy mô dữ liệu

### 2.1. Bảng nền cố định (seed qua EF Core migration `HasData` — giữ nguyên)
`departments` (6), `roles` (9), `users` (12), `document_types` (4), `service_groups` (4), `workflow_definitions` (4), `workflow_steps` (6).

### 2.2. Bảng nghiệp vụ (seed lúc khởi động ở `Development` qua `DevBusinessSeedRunner`)

| Thứ tự | Bảng | Số lượng | Nội dung chính |
|---:|---|---:|---|
| 10 | `customers` | 12 | 10 `Active` (gồm 1 đơn vị phụ thuộc MST 13 số `0315800101-001`), 2 `Suspended` (`KH-2025-0001..0012`) |
| 10 | `customer_audit_logs` | 12 | Nhật ký tạo khớp 1-1 với 12 Khách hàng |
| 15 | `customer_accounts` | 10 | 6 `Active`, 2 `PendingVerification`, 2 `Locked` (mật khẩu chung `Khachhang@123`) |
| 20 | `units_of_measure` | 10 | Container 20ft/40ft, Tấn, Container-ngày, Container lạnh-ngày, m³-ngày, Chuyến, Giờ thiết bị, Lượt nâng hạ, Ngày neo đậu |
| 20 | `tax_rates` | 6 | VAT 0%, VAT 5%, VAT 8%, VAT 10%, Không chịu thuế, VAT 8% kho ngoại quan |
| 20 | `services` | 14 | Phủ đủ 4 Nhóm dịch vụ: 12 `Active` + 2 `Inactive` |
| 30 | `contracts` | 22 | **18 Hợp đồng gốc** (`HD-2025-0001..0018`, đủ 8 trạng thái + đủ 4 trạng thái xác nhận KH) + **4 Phụ lục** (`HD-2025-0006-PL01/PL02`, `HD-2025-0009-PL01`, `HD-2025-0010-PL01`), kèm tệp PDF thật trên đĩa |
| 30 | `contract_services` | 34 | Dịch vụ đăng ký gắn theo từng Hợp đồng và Phụ lục |
| 40 | `price_lists` | 16 | Phủ đủ **8/8 trạng thái** (`Active` ×4, `Approved` ×2, `Draft` ×2, `PendingApproval` ×2, `RevisionRequested` ×2, `Rejected` ×2, `Superseded` ×1, `Expired` ×1), gắn Hợp đồng theo ADR 0012 |
| 40 | `price_list_lines` | 43 | Đơn giá chi tiết khớp đơn vị tính của từng dịch vụ |
| 50, 80 | `approval_instances` | 33 | Lượt duyệt khớp toàn bộ Hợp đồng, Phụ lục, Bảng giá đã gửi duyệt; lượt của Bảng thanh toán `TT-2025-0008` nạp ở bước 80 |
| 50 | `approval_instance_steps` | 51 | Đầy đủ bước `Pending`, `InProgress`, `Completed` kèm nhận xét/lý do |
| 50 | `approval_step_approvers` | 74 | Danh sách Người duyệt đã chốt tại thời điểm vào bước (ADR 0006) |
| 60 | `esign_sessions` | 10 | Phủ đủ **5/5 trạng thái** (`PendingSend`, `Failed`, `Signing`, `Cancelled`, `Signed`) cho Hợp đồng & Phụ lục, tối đa 1 phiên đang hoạt động mỗi Hồ sơ |
| 60 | `outbox_events` | 10 | Phủ đủ `Pending`, `Failed` (retry), `Processed` cho ký điện tử & email thông báo |
| 65 | `customer_requests` | 12 | Mã `YC-2025-0001..0012`: 4 `ServiceRegistration`, 4 `DocumentFeedback`, 4 `ContractChange` |
| 70 | `production_periods` | 12 | Kỳ sản lượng T-2, T-1, T0 của 4 Hợp đồng Hiệu lực (có cả đã khóa/đang mở và `Agreed`, `PendingReconciliation`, `Disputed`; riêng kỳ `T-2 (Gemadept)` đã khóa & `Agreed` chưa có Bảng thanh toán để demo UC-38; các kỳ của cùng một Hợp đồng không chồng lấn ngày) |
| 70 | `production_volumes` | 42 | Sản lượng chi tiết có số vận đơn/chứng từ và 3 dòng lịch sử điều chỉnh số lượng |
| 80 | `payment_sheets` | 11 | Mã `TT-2025-0001..0011`, phủ `Draft`, `CustomerDisputed`, `CustomerAgreed` (`TT-2025-0011`, `baongoc` Gửi duyệt được ngay), `PendingApproval`, `Published`, cộng trừ khớp 100% từng dòng |
| 80 | `payment_sheet_lines` | 33 | Tính tự động từ số lượng × đơn giá Bảng giá × thuế suất |
| 80 | `receivables` | 7 | Gắn 7 Bảng thanh toán đã `Published`, phủ đủ **4/4 trạng thái công nợ**: `Settled` (×2), `PartiallyPaid` (×2), `Outstanding` (×1), `Overdue` (×2) kèm lịch sử chuyển khoản JSONB |
| 90 | `notifications` | 24 | 16 thông báo cho nhân viên nội bộ + 8 thông báo cho tài khoản Cổng khách hàng |

### 2.3. Bảng không seed tĩnh
- `user_sessions` (và `customer_portal_idempotency_keys`): không seed tĩnh, chỉ phát sinh khi đăng nhập/gọi API thật.
- `system_audit_logs`: đồng bộ tự động qua `AuditLogInterceptor` khi seed chạy trên DB sạch; nếu các bảng nghiệp vụ đã có dữ liệu thì không sinh thêm log.

---

## 3. Nguyên tắc hoạt động, cách bật/tắt và làm mới DB

- **Chỉ chạy ở `Development`**: tắt hoàn toàn ở `Testing` (`ApiFactory`) và `Production`.
- **Bỏ qua bảng đã có dữ liệu**: trước khi nạp mỗi bảng, seeder kiểm tra `AnyAsync()`. Nếu bảng đã có sẵn dữ liệu (kể cả dữ liệu thành viên tự nhập), seeder bỏ qua toàn bộ bảng đó, không chèn thêm và không ghi đè.
- **An toàn khóa ngoại (FK)**: nếu bảng cha chứa dữ liệu tự tạo (không có Id mẫu của bộ seed), các bảng con phụ thuộc sẽ tự bỏ qua bản ghi thiếu cha và ghi `Warning` vào log, không làm lỗi khởi động ứng dụng.
- **Không trùng mã khi tạo mới**: toàn bộ mã nghiệp vụ mẫu dùng tiền tố năm `2025` (`KH-2025-NNNN`, `YC-2025-NNNN`, `HD-2025-NNNN`, `BG-2025-NNNN`, `TT-2025-NNNN`), nhất quán định dạng với API nên tạo mới ở năm hiện tại không bao giờ đụng mã.

### Bật / tắt seed trên máy cá nhân

Mặc định bật khi `ASPNETCORE_ENVIRONMENT=Development`. Muốn tắt, thêm dòng sau vào `backend/.env`:

```env
Seed__BusinessDataEnabled=false
```

### Làm mới `qtkd_dev` về đúng bộ dữ liệu mẫu gốc

```powershell
cd backend
dotnet ef database drop --project src/Qtkd.Api --force
dotnet run --project src/Qtkd.Api
```
