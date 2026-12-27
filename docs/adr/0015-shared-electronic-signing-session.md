# Phiên ký điện tử dùng chung theo Hồ sơ

**Trạng thái — Đề xuất.** Nhóm duyệt ADR này trước khi bắt đầu TASK-63 (#184).

## Bối cảnh

Hợp đồng, Phụ lục hợp đồng và Bảng thanh toán dùng chung luồng ký sau khi đã được phê duyệt nội bộ. Đề bài mục 4.8, 5.3 và 5.5 yêu cầu theo dõi trạng thái ký, xử lý bất đồng bộ và giữ được kết quả phê duyệt khi dịch vụ ngoài gặp lỗi. Các use case liên quan là UC-12, UC-16 đến UC-18, UC-60 và UC-61.

## Quyết định đề xuất

- Module `Signing/` của Web API quản lý `EsignSession` và các Lượt ký. Phiên ký tham chiếu Hồ sơ bằng cặp `(DocumentType, DocumentId)`. Với Phụ lục, cặp này dùng Loại hồ sơ và ID của chính Phụ lục. Module sở hữu Hồ sơ cung cấp dữ liệu, kiểm quyền và cập nhật trạng thái nghiệp vụ qua interface công khai, theo [ADR 0001](0001-modular-monolith.md).
- Mỗi phiên lưu phiên bản Hồ sơ, bản PDF cố định và mã băm, mã giao dịch của Dịch vụ ký điện tử, các Lượt ký theo thứ tự, người ký được chỉ định và kết quả/thời điểm ký. Lưu cấu hình Lượt ký vào phiên khi tạo. Theo UC-12, thứ tự lấy từ cấu hình Loại hồ sơ của Hồ sơ. Với luồng hai bên Sprint 3, seed đề xuất **Ban Giám đốc → Khách hàng** theo kịch bản TASK-73 (#197). Sau khi callback của lượt trước được ghi nhận mới mở lượt sau. Lượt của Khách hàng chỉ mở cho người đại diện hoặc người được ủy quyền được chỉ định trong phiên.
- Nhân viên phụ trách chủ động gửi Hồ sơ Đã duyệt. Mỗi cặp `(DocumentType, DocumentId)` có tối đa một phiên đang hoạt động (`Chờ gửi ký` hoặc `Đang ký`). Ràng buộc duy nhất có điều kiện trong DB và khóa chống gửi trùng xử lý yêu cầu đồng thời. Khi gửi lại, phiên mới có ID riêng, liên kết phiên cũ và chụp lại danh sách người ký đã xác nhận. Phiên cũ và kết quả ký của nó được giữ để tra cứu.
- Ghi Phiên ký, Nhật ký thao tác và `OutboxEvent` trong cùng giao dịch CSDL. Tác vụ nền trong cùng tiến trình gửi yêu cầu đến dịch vụ ngoài, áp dụng retry có giãn cách và dùng ID Phiên ký làm `Idempotency-Key` khi tạo giao dịch ký. Khi nhận callback đã xác thực, đối chiếu mã giao dịch, phiên, phiên bản PDF và Lượt ký. Chống xử lý trùng và chỉ cập nhật từ trạng thái/lượt đang chờ, kể cả khi kết quả về đồng thời với yêu cầu hủy. Không ghi OTP, token hoặc dữ liệu xác thực vào nhật ký.

### Trạng thái Phiên ký

| Trạng thái | Khi nào vào trạng thái | Bước tiếp theo |
| --- | --- | --- |
| Chờ gửi ký | Phiên và OutboxEvent đã được lưu, đang chờ tạo giao dịch ký | Đang ký khi có mã giao dịch. Ký thất bại khi hết lượt thử hoặc gặp lỗi không thể thử lại. |
| Đang ký | Dịch vụ đã tạo giao dịch. Phiên đang chờ Lượt ký hiện tại. | Giữ Đang ký khi còn lượt. Ký thành công khi đủ lượt. Ký thất bại khi dịch vụ trả lỗi kết thúc hoặc phiên hết hạn. Hủy ký khi hủy phiên hoặc có từ chối ký hợp lệ. |
| Ký thành công | Dịch vụ xác nhận chữ ký của lượt cuối | Kết thúc. Xử lý thay đổi sau ký theo UC-25 hoặc UC-43. |
| Ký thất bại | Gửi thất bại, ký thất bại hoặc hết hạn | Kết thúc phiên cũ. Chỉ tạo phiên mới qua UC-18 nếu Hồ sơ đủ điều kiện. Bảng thanh toán phải sửa và duyệt lại. |
| Hủy ký | Người phụ trách hủy hoặc người ký từ chối hợp lệ | Kết thúc phiên cũ. Người phụ trách có thể tạo phiên mới nếu Hồ sơ đủ điều kiện UC-18. Bảng thanh toán phải sửa và duyệt lại. |

Đề nghị gửi lại của Khách hàng lưu như yêu cầu xử lý gắn với Phiên ký. Người phụ trách quyết định gửi lại qua UC-18. Xác thực OTP/token thất bại còn có thể thử lại thì lượt vẫn chưa ký. Phiên chuyển `Ký thất bại` khi hết hạn hoặc gặp lỗi kết thúc, kể cả khi hết lượt thử gửi.

### Ảnh hưởng đến Hồ sơ

- Đề nghị gửi lại và lỗi tạm thời còn lượt thử không đổi trạng thái Hồ sơ. Với Hợp đồng và Phụ lục, trạng thái Hồ sơ chỉ thay đổi theo vòng đời nghiệp vụ hiện có ([ADR 0003](0003-gop-submitted-va-under-review.md), [ADR 0013](0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0014](0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)).
- Với Bảng thanh toán, callback ký ở lượt cuối chuyển Bảng thanh toán sang `Ký hoàn tất` theo mục 5.3. Khi Phiên ký chuyển "Ký thất bại" hoặc "Hủy ký", module Bảng thanh toán chuyển Bảng thanh toán sang "Yêu cầu sửa" trong cùng giao dịch, giữ lịch sử Lượt duyệt (5.3, PAY-07). Áp dụng cho lỗi kết thúc, hết hạn, hết lượt thử gửi, hủy thủ công và từ chối của một trong hai bên. UC-18 chặn gửi lại khi đang yêu cầu sửa. Kế toán chỉnh sửa qua UC-39 rồi gửi duyệt lại qua UC-03 trước khi gửi ký. Hai chuyển trạng thái Bảng thanh toán đi qua module sở hữu trong cùng giao dịch với Phiên ký.
- Lỗi gửi thông báo có cơ chế thử lại riêng. Gửi thông báo thất bại vẫn giữ nguyên chữ ký và kết quả duyệt đã lưu, theo [ADR 0005](0005-phe-duyet-dung-chung-cung-transaction.md) và APR-07.

## Phương án đã cân nhắc

- Mỗi Loại hồ sơ có bảng phiên riêng. Phương án này lặp logic Lượt ký, callback, retry và ghi lịch sử ở ba nơi.
- Dùng trạng thái Hồ sơ để biểu diễn mọi bước ký. Một trạng thái sẽ khó phân biệt kết quả duyệt, hiệu lực Hợp đồng và kết quả ký, trái mô hình đã chọn ở ADR 0003.

## Tài liệu liên quan

[UC-16](../sequence-diagram/uc-16-send-for-electronic-signing.md), [UC-17](../sequence-diagram/uc-17-director-electronic-signing.md), [UC-18](../sequence-diagram/uc-18-cancel-resend-signing-session.md), [UC-60](../sequence-diagram/uc-60-customer-electronic-signing.md), [UC-61](../sequence-diagram/uc-61-customer-decline-request-resend.md), [Outbox Worker](../sequence-diagram/signing-outbox-worker.md) và [bảng truy vết](../requirements-traceability.md).
