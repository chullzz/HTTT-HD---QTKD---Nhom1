# Cấu hình hành vi khi bị Từ chối theo Loại hồ sơ

**Trạng thái — Đã chấp nhận.** Triển khai ở TASK-53 (#174).

## Bối cảnh

[ADR 0004](0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md) quy định hành động **Từ chối** (`Reject`) kết thúc Hồ sơ vĩnh viễn (khớp Hợp đồng, CTR-04), còn **Yêu cầu sửa** (`RequestRevision`) trả Hồ sơ về Người phụ trách. Sau đó, [ADR 0009](0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md) bổ sung ngoại lệ cho Bảng giá (PRC-06): Bảng giá bị Từ chối được sửa về Nháp và Gửi duyệt lại, thông qua thuộc tính viết cứng `IDocumentApprovalHandler.AllowsResubmitAfterRejection` trong code của từng module.

Khi triển khai phân hệ Cấu hình quy trình động ở Sprint 3 (PB-14, PB-15, PB-16, UC-12, UC-13, UC-14), Quản trị hệ thống cần khai báo được các Loại hồ sơ (`DocumentType`) và cấu hình hành vi khi bị Từ chối dưới dạng dữ liệu, thay vì phải sửa code handler. Đồng thời, [UC-14](../sequence-diagram/uc-14-configure-approval-steps.md) (TASK-45) đã chốt không cấu hình hành vi Từ chối trên từng Bước duyệt (`WorkflowStep`).

## Quyết định

- Khái quát hóa [ADR 0009](0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md) thành cấu hình dữ liệu trên **Loại hồ sơ** (`DocumentType`, bảng `document_types`), cột `rejection_behavior` kiểu enum `RejectionBehavior` (lưu dạng chuỗi):
  - **`Terminate` (mặc định)**: Khi một Bước duyệt thực hiện **Từ chối**, Lượt duyệt (`ApprovalInstance`) kết thúc và Hồ sơ kết thúc vĩnh viễn ở trạng thái Từ chối (`Rejected`), không được sửa hay gửi duyệt lại.
  - **`AllowResubmit`**: Khi bị **Từ chối**, Lượt duyệt hiện tại kết thúc và giữ nguyên trong lịch sử; Người phụ trách được phép sửa Hồ sơ về Nháp (`Draft`) rồi Gửi duyệt lại để tạo một Lượt duyệt mới chạy từ bước đầu (giống cơ chế của ADR 0009).
- **Giữ nguyên ADR 0004 cho Hợp đồng**: Dữ liệu seed: Hợp đồng (`Contract`) và Bảng thanh toán (`PaymentSheet`, tiền tố `TT`) đặt `Terminate` để đáp ứng CTR-04; Bảng giá (`PriceList`) đặt `AllowResubmit` để đáp ứng PRC-06 và ADR 0009. Loại hồ sơ do Quản trị hệ thống thêm (ví dụ Phụ lục) mặc định `Terminate`.
- **Không cấu hình theo từng Bước duyệt**: Hành vi khi bị Từ chối là thuộc tính của Loại hồ sơ, áp dụng thống nhất cho mọi Bước duyệt trong Quy trình phê duyệt của Loại hồ sơ đó (khớp ADR 0004 và UC-14).
- **Phạm vi tác động khi thay đổi cấu hình**: Thay đổi cấu hình Từ chối trên Loại hồ sơ không sửa lại dữ liệu hoặc trạng thái của các Lượt duyệt đã kết thúc trước đó; nếu cho phép gửi lại, kiểm tra tại thời điểm Người phụ trách thực hiện thao tác sửa/gửi lại theo cấu hình hiện hành của Loại hồ sơ.
- Module Phê duyệt (`ApprovalService.SubmitAsync`) đọc cấu hình từ Loại hồ sơ trong DB. Thuộc tính `IDocumentApprovalHandler.AllowsResubmitAfterRejection` bị bỏ, không giữ làm giá trị dự phòng. API sửa Bảng giá cũng kiểm tra cấu hình này trước khi cho sửa Bảng giá bị Từ chối.
- Loại hồ sơ (`DocumentType`) thuộc module Phê duyệt (`Approvals/`), không còn nằm trong module Bảng giá.
- Giới hạn hiện tại: Hợp đồng, Phụ lục và Bảng thanh toán chưa có luồng sửa sau khi bị Từ chối, nên đổi các loại này sang `AllowResubmit` chưa có tác dụng ([deferred.md](../deferred.md), mục Phê duyệt).

## Phương án đã cân nhắc

- **Cấu hình hành vi Từ chối trên từng Bước duyệt (`WorkflowStep`)**: Làm phức tạp hóa giao diện và logic điều phối (một bước cho sửa lại, bước khác kết thúc vĩnh viễn dễ gây nhầm lẫn với hành động **Yêu cầu sửa**), đồng thời mâu thuẫn với ADR 0004 và thiết kế UC-14 (TASK-45).
- **Giữ nguyên viết cứng trong `IDocumentApprovalHandler`**: Không cho phép Quản trị hệ thống cấu hình trên giao diện Quản lý Loại hồ sơ (UC-12, PB-14) và không đồng bộ với dữ liệu cấu hình động của quy trình phê duyệt.

## Tài liệu liên quan

- [ADR 0004](0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0005](0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0009](0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md)
- [UC-12 Cấu hình loại hồ sơ](../sequence-diagram/uc-12-configure-document-type.md), [UC-13 Cấu hình quy trình phê duyệt](../sequence-diagram/uc-13-configure-approval-workflow.md), [UC-14 Khai báo bước duyệt](../sequence-diagram/uc-14-configure-approval-steps.md)
- [Bảng truy vết yêu cầu](../requirements-traceability.md) (APR-04, PRC-06, CTR-04)
