# Phê duyệt dùng chung: cấu hình là dữ liệu, Hồ sơ cắm vào qua interface, đổi trạng thái trong cùng transaction

Đề bài cấm hard-code quy trình bằng if/else (4.7). Vì vậy ngay từ Sprint 1, phần phê duyệt là một module dùng chung, không biết gì riêng về Hợp đồng. Quy trình phê duyệt và các Bước duyệt là dữ liệu trong DB; Sprint 1 seed sẵn quy trình Hợp đồng (Pháp chế → Ban Giám đốc), màn hình cấu hình làm ở Sprint 2.

Mỗi Loại hồ sơ cài một interface chung (kiểm tra đủ điều kiện Gửi duyệt; xử lý khi Đồng ý ở bước cuối, khi Yêu cầu sửa, khi Từ chối). Module phê duyệt gọi interface này **trong cùng transaction** với việc cập nhật Lượt duyệt, nên trạng thái Hồ sơ và Lượt duyệt không bao giờ lệch nhau. Sự kiện bất đồng bộ (outbox) chỉ dùng cho việc phụ như thông báo và ký điện tử, để lỗi ở đó không làm hỏng dữ liệu đã duyệt (APR-07).

Mỗi Hồ sơ chỉ có tối đa một Lượt duyệt đang chạy, đảm bảo bằng ràng buộc duy nhất có điều kiện trong DB. Gửi duyệt lần hai khi đã có Lượt duyệt đang chạy trả về thành công với Lượt duyệt hiện có (PB-03).

## Considered Options

- Viết cứng luồng Hợp đồng ở Sprint 1 rồi viết lại ở Sprint 2: làm hai lần và trái đề bài.
- Module phê duyệt chỉ phát sự kiện, module Hợp đồng tự cập nhật trạng thái: lỏng hơn nhưng có lúc hai bên lệch nhau và cần cơ chế thử lại.
