# Bảng giá bị Từ chối được sửa và gửi duyệt lại; Hợp đồng giữ ADR 0004

> Được khái quát bởi [ADR 0016](0016-cau-hinh-tu-choi-theo-loai-ho-so.md): cờ viết cứng `AllowsResubmitAfterRejection` thay bằng cấu hình `RejectionBehavior` trên Loại hồ sơ. Quyết định cho Bảng giá giữ nguyên.

ADR 0004 quy định Từ chối kết thúc Hồ sơ vĩnh viễn, đúng với Hợp đồng (CTR-04). Bảng giá thì khác. PRC-06 cho phép "Bảng giá Rejected có thể chỉnh sửa lại và submit lại nếu nhóm thiết kế cho phép", và UC-30 viết rõ: Bảng giá Từ chối sau khi sửa chuyển về Nháp và gửi duyệt lại được (UC-03). Nhóm chọn cho phép.

Engine phê duyệt vẫn dùng chung. Mỗi Loại hồ sơ tự khai báo có cho gửi lại sau Từ chối hay không, qua thuộc tính `IDocumentApprovalHandler.AllowsResubmitAfterRejection`. Mặc định là không, nên Hợp đồng không đổi. Bảng giá bật thuộc tính này. Gửi lại tạo một **Lượt duyệt mới chạy từ bước đầu**, giống gửi lại sau Yêu cầu sửa (ADR 0004). Lượt duyệt bị Từ chối vẫn được giữ làm lịch sử.

Bảng giá chỉ gửi lại được khi đang ở Nháp. Vì vậy Người phụ trách phải sửa trước (UC-30, TASK-32); lưu xong Bảng giá Từ chối hoặc Yêu cầu sửa chuyển về Nháp.

## Considered Options

- Sửa Bảng giá Từ chối thì tạo một Bảng giá mới (mã mới), bản cũ giữ Từ chối: không đổi engine, nhưng trái hậu điều kiện UC-30 (chính Bảng giá đó về Nháp) và tách lịch sử của cùng một Bảng giá ra hai mã.
- Cho sửa nhưng chưa cho gửi lại: ít code nhất, nhưng Bảng giá đã sửa về Nháp mà không bao giờ gửi duyệt được, trái PRC-06 và UC-30.
