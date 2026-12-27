# [UC-45] Ghi nhận thanh toán của khách hàng (Sequence Diagram)

- **Actor**: Nhân viên Kế toán (có quyền `Settlement.Create`)
- **Quan hệ**: Mở từ [UC-44](uc-44-track-receivables.md) (A6). Khoản Công nợ sinh từ [UC-42](uc-42-publish-payment-sheet.md). Khách hàng xem lịch sử ở [UC-62](uc-62-view-receivables.md); đề nghị ở [UC-63](uc-63-reconcile-receivables.md) không tự ghi nhận tiền.
- **Mục tiêu**: Ghi một **Khoản thanh toán của khách hàng** cho đúng một Bảng thanh toán, cập nhật ngay số đã thu, số còn nợ và trạng thái Công nợ trong cùng transaction.
- **Ràng buộc chính**:
  - **Quyền**: xem danh sách Công nợ cần `Settlement.View`, ghi nhận cần `Settlement.Create`.
  - **Bắt buộc**: Bảng thanh toán được trả (qua khoản Công nợ), số tiền, ngày thanh toán, phương thức (`BankTransfer` hoặc `Cash`), chứng từ (số chứng từ; tệp chứng từ tùy chọn). Ngày thanh toán không ở tương lai theo giờ Việt Nam, `paidAt` lưu theo quy ước ngày ở [UC-44](uc-44-track-receivables.md).
  - **Tệp chứng từ**: gửi `multipart/form-data`, giới hạn theo `AttachmentRules`: `.pdf`, `.doc`, `.docx`, `.xls`, `.xlsx`, `.png`, `.jpg`, `.jpeg`, tối đa 10 MB mỗi tệp và 10 tệp mỗi lần. Tệp chỉ được lưu sau khi đã qua kiểm tra trùng khóa và số còn nợ. Khách hàng xem được tệp, số chứng từ và ghi chú ở [UC-62](uc-62-view-receivables.md); biểu mẫu báo rõ điều này. Kế toán tải tệp qua `GET /api/v1/receivables/{receivableId}/payments/attachments/{attachmentId}` (quyền `Settlement.View`).
  - **Số tiền**: lớn hơn 0, tối đa 2 chữ số thập phân và **không vượt số còn nợ** của khoản (UC-45 A6b). Trả nhiều Bảng thanh toán bằng một lần chuyển tiền thì ghi từng khoản riêng.
  - **Trả một phần** được phép, nhiều lần (UC-45 A7). `PaidAmount` tăng, `RemainingAmount = TotalAmount - PaidAmount`; còn nợ bằng 0 thì `Settled`, ngược lại `PartiallyPaid`. Trạng thái Quá hạn tính lúc đọc theo UC-44.
  - **Lưu trữ**: thêm một phần tử vào `Receivable.PaymentRecords` (JSONB) gồm `id`, `paidAt`, `amount`, `method`, `documentNumber`, `note`, `attachments`, `recordedBy`, `recordedAt`, `idempotencyKey`, `requestHash`. Khoản đã ghi không sửa hoặc xóa. Dữ liệu mẫu thiếu một số trường, xem ghi chú ở [UC-44](uc-44-track-receivables.md).
  - **Hai người ghi đồng thời**: khóa dòng Công nợ (`FOR UPDATE`) rồi mới kiểm tra số còn nợ, nên tổng đã thu không vượt số phải thu.
  - **Double submit (đề bài mục 5.5)**: header `Idempotency-Key` bắt buộc và phải là UUID, sai thì 400. Cùng khóa và cùng nội dung thì trả khoản đã ghi kèm số còn nợ hiện tại; cùng khóa khác nội dung thì 409.
    - Phạm vi khóa: trong một khoản Công nợ (`receivableId`). Khóa được tìm trong `PaymentRecords` sau khi đã khóa dòng Công nợ nên hai lần gửi đồng thời không cùng lọt qua.
    - `requestHash`: SHA-256 của số tiền, ngày thanh toán, phương thức, số chứng từ, ghi chú và danh sách tên kèm SHA-256 của từng tệp chứng từ, giống `AddendumRequestHashAsync` trong `ContractsController.cs`. Đổi tệp cũng là đổi nội dung.
- **Đặc tả & Schema**: [UC-45 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-47, PB-13, [Receivable.cs](../../backend/src/Qtkd.Api/Billing/Receivable.cs).
- **Triển khai**: TASK-95 (#290).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as API Công nợ
    participant File as Kho tệp
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KT->>UI: 1. Chọn Khách hàng cần ghi nhận thanh toán
    UI->>API: GET /api/v1/receivables?customerId={id}
    break Thiếu quyền Settlement.View
        API-->>UI: 403 Forbidden
    end
    API->>DB: SELECT Công nợ của Khách hàng
    DB-->>API: Các khoản Công nợ
    API-->>UI: 200 OK
    break Không còn khoản nào có RemainingAmount > 0 (UC-45 A2)
        UI-->>KT: Thông báo Khách hàng không còn nợ
    end
    UI-->>KT: 2. Hiển thị các Bảng thanh toán còn nợ

    KT->>UI: 3. Chọn "Ghi nhận thanh toán"
    KT->>UI: 4. Chọn Bảng thanh toán được trả, nhập số tiền, ngày và chứng từ
    break Chọn "Hủy" (UC-45 A5)
        KT->>UI: 5. Chọn "Hủy"
        UI-->>KT: Đóng biểu mẫu, không lưu
    end
    KT->>UI: 5. Chọn "Lưu"
    UI->>API: POST /api/v1/receivables/{receivableId}/payments (multipart/form-data)<br/>{Amount, PaidAt, Method, DocumentNumber, Note, Files} + Idempotency-Key
    activate API
    break Thiếu quyền Settlement.Create
        API-->>UI: 403 Forbidden
    end
    break Thiếu Idempotency-Key hoặc không phải UUID
        API-->>UI: 400 Bad Request
    end
    break 6. Thiếu thông tin bắt buộc, ngày ở tương lai, số tiền <= 0<br/>hoặc tệp sai định dạng, quá 10 MB, quá 10 tệp (UC-45 A6a, A6b)
        API-->>UI: 400 Bad Request (lỗi theo từng ô)
        UI-->>KT: Báo lỗi, quay lại bước 4
    end
    API->>API: Tính requestHash (gồm SHA-256 từng tệp)

    rect rgb(240, 248, 255)
        Note over API,DB: Transaction: khoản thanh toán + số dư + trạng thái + Nhật ký thao tác
        API->>DB: BEGIN, SELECT Receivable FOR UPDATE
        DB-->>API: Số còn nợ hiện tại và PaymentRecords
        alt Không tìm thấy khoản Công nợ
            API->>DB: ROLLBACK
            API-->>UI: 404 Not Found
        else Trùng Idempotency-Key, cùng nội dung
            API->>DB: ROLLBACK
            API-->>UI: 200 OK (khoản đã ghi trước đó, số còn nợ hiện tại)
        else Trùng Idempotency-Key, khác nội dung
            API->>DB: ROLLBACK
            API-->>UI: 409 Conflict
        else Số tiền lớn hơn số còn nợ (UC-45 A6b)
            API->>DB: ROLLBACK
            API-->>UI: 400 Bad Request (kèm số còn nợ hiện tại)
            UI-->>KT: Báo lỗi, quay lại bước 4
        else Hợp lệ
            opt Có tệp chứng từ
                API->>File: Lưu tệp
            end
            API->>DB: 7. UPDATE receivables (thêm phần tử PaymentRecords,<br/>PaidAmount += Amount, RemainingAmount -= Amount,<br/>Status = PartiallyPaid hoặc Settled, UpdatedAt)
            API->>DB: INSERT system_audit_logs (Action = 'RecordCustomerPayment',<br/>EntityType = 'Receivable', số đã thu / còn nợ trước và sau)
            API->>DB: COMMIT
            break Lưu tệp hoặc lưu dữ liệu thất bại trước khi COMMIT
                API->>DB: ROLLBACK
                API->>File: Xóa tệp vừa lưu
                API-->>UI: 500 Internal Server Error
                UI-->>KT: Báo chưa ghi nhận, giữ biểu mẫu<br/>và Idempotency-Key để thử lại
            end
            break Mất kết nối khi chờ xác nhận COMMIT
                API-->>UI: 500 Internal Server Error (chưa rõ kết quả, giữ tệp)
                UI-->>KT: Giữ biểu mẫu và Idempotency-Key,<br/>gửi lại không ghi trùng
            end
            API-->>UI: 201 Created (khoản thanh toán, số đã thu, số còn nợ, trạng thái)
            UI-->>KT: Thông báo thành công, cập nhật ngay số còn nợ
        end
    end
    deactivate API
```

## Ghi chú đối chiếu đặc tả

- **Trả thừa hoặc trả trước**: đặc tả A6b chặn số tiền lớn hơn số còn nợ, nên hệ thống không giữ số dư trả trước.
- **Ghi nhầm khoản thanh toán**: đặc tả chưa có luồng hủy hoặc sửa khoản đã ghi (xem `docs/deferred.md`, mục Bảng thanh toán).
- **Mất kết nối khi chờ xác nhận COMMIT**: PostgreSQL có thể đã lưu khoản thanh toán, nên API giữ tệp chứng từ thay vì xóa, giống [UC-42](uc-42-publish-payment-sheet.md). Gửi lại cùng `Idempotency-Key` sẽ trả khoản đã ghi hoặc ghi mới nếu lần trước chưa lưu.
- **Trùng số chứng từ**: không chặn, vì một lần chuyển tiền có thể trả nhiều Bảng thanh toán.
