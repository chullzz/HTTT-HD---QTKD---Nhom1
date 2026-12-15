# Giữ PostgreSQL local cho môi trường phát triển, đồng bộ dữ liệu mẫu bằng seed Development

Bước sang Giai đoạn 2 (Sprint 3–4), các luồng nghiệp vụ nối tiếp nhau chặt chẽ: Phụ lục, Ký điện tử, Kỳ sản lượng và Bảng thanh toán đều cần sẵn Khách hàng đang hoạt động, Hợp đồng Hiệu lực và Bảng giá đã duyệt. Nhóm cân nhắc giữa việc thuê/dùng chung một PostgreSQL trên cloud cho cả 8 thành viên với việc tiếp tục để mỗi thành viên chạy PostgreSQL local trên máy.

## Quyết định

Giữ **PostgreSQL local** cho môi trường phát triển của từng thành viên (cài trực tiếp trên máy hoặc chạy bằng Docker local, kết nối qua `ConnectionStrings__Default` trong `backend/.env`):

- **Schema** tiếp tục đồng bộ duy nhất qua EF Core migrations ([ADR 0002](0002-ef-core-migrations-la-nguon-chuan-schema.md)).
- **Dữ liệu nền cố định của hệ thống** (Phòng ban, Vai trò, Người dùng mẫu, Loại hồ sơ, Quy trình phê duyệt mặc định, Nhóm dịch vụ) giữ trong migration (`HasData`).
- **Dữ liệu nghiệp vụ dùng chung cho phát triển** (toàn bộ các bảng nghiệp vụ: Danh mục dịch vụ, Khách hàng, Tài khoản Cổng khách hàng, Yêu cầu khách hàng, Hợp đồng đủ 8 trạng thái và Phụ lục, Bảng giá đủ 8 trạng thái, Lượt duyệt, Phiên ký điện tử, Kỳ sản lượng, Sản lượng, Bảng thanh toán, Công nợ, Thông báo và Outbox — chi tiết tại [docs/du-lieu-mau-dev.md](../du-lieu-mau-dev.md)) được nạp lúc khởi động qua `DevBusinessSeedRunner` và các `IDevBusinessSeeder` theo từng module ([ADR 0001](0001-modular-monolith.md)).
- Bộ seed nghiệp vụ **chỉ chạy khi `ASPNETCORE_ENVIRONMENT=Development`** (và cờ `Seed:BusinessDataEnabled` bật mặc định), kiểm tra theo từng bảng (`AnyAsync()`) để bỏ qua bảng đã có dữ liệu và bỏ qua an toàn bản ghi con khi thiếu bản ghi cha, chạy lại nhiều lần không sinh bản ghi trùng; tuyệt đối không chạy ở môi trường `Testing` hoặc `Production`.

## Hệ quả

- Mỗi thành viên chủ động tạo/xóa dữ liệu, thử nghiệm migration mới trên `qtkd_dev` và chạy kiểm thử tích hợp trên `qtkd_test` mà không làm hỏng dữ liệu hoặc chặn công việc của 7 thành viên còn lại.
- Không phụ thuộc kết nối mạng khi code offline, không vướng giới hạn kết nối/ngủ đông của gói cloud miễn phí và không có rủi ro lộ chuỗi kết nối dùng chung.
- Các task mở rộng dữ liệu mẫu ở tầng sau (`TASK-52`, `TASK-62`, `TASK-82`) chỉ cần đăng ký thêm `IDevBusinessSeeder` trong module của mình và tham chiếu các `Guid` cố định đã công bố, hạn chế xung đột merge.
- Khi dữ liệu thử nghiệm trên máy bị rối, thành viên chỉ cần xóa `qtkd_dev` và chạy lại backend là về đúng bộ dữ liệu chuẩn của nhóm.

## Considered Options

- **Dùng chung một database PostgreSQL trên cloud cho môi trường dev:** không cần nạp lại dữ liệu ở từng máy, nhưng khi một thành viên thử migration chưa hoàn chỉnh (ADR 0002) hoặc sửa/hủy Hồ sơ mẫu thì cả nhóm bị ảnh hưởng ngay; đồng thời tốn công quản lý tài khoản, mạng và giới hạn kết nối.
- **Đưa toàn bộ dữ liệu nghiệp vụ mẫu vào `HasData` của EF Core migration:** tự có ngay sau `Migrate()`, nhưng dữ liệu giả (Khách hàng, Hợp đồng, Bảng giá mẫu) sẽ lọt vào cả môi trường `Production` và database `qtkd_test`, làm sai lệch các kiểm thử tích hợp cần database sạch; ngoài ra ngày hiệu lực cố định trong migration sẽ nhanh chóng bị tác vụ nền chuyển hết sang Hết hạn theo thời gian thực ([ADR 0013](0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md)).
