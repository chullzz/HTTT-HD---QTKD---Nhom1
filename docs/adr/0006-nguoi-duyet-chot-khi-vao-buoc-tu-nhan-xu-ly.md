# Người duyệt là danh sách chốt khi vào bước; người duyệt tự Nhận xử lý

APR-01 yêu cầu chỉ người được phép ở bước hiện tại mới xử lý, kiểm tra Vai trò là chưa đủ. Khi Lượt duyệt vào một Bước duyệt, hệ thống chốt danh sách Người duyệt: mọi Người dùng đang giữ Vai trò của bước (hoặc đúng Người dùng được chỉ định), **trừ người đã Gửi duyệt**. Danh sách rỗng thì không cho Gửi duyệt. Mọi Người duyệt trong danh sách thấy Hồ sơ; người xử lý trước thì bước hoàn thành, người sau nhận báo "bước đã được xử lý" (APR-02).

Cách này khớp đặc tả Pháp chế ("nhân viên chọn phụ lục cần kiểm tra") và áp dụng cho cả Ban Giám đốc. Nó khác với **Phân công** (Trưởng phòng chọn Người phụ trách, PB-51): Phân công quyết định ai lập Hồ sơ, không quyết định ai duyệt.

## Considered Options

- Người gửi tự chọn người duyệt cho từng bước lúc Gửi duyệt.
- Hệ thống tự chia xoay vòng cho một người.
