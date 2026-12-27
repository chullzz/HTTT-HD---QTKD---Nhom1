# [UC-40] Đối soát bảng thanh toán với khách hàng & Kiểm tra PAY-04 (Sequence Diagram)

- **Actor**: Nhân viên Kế toán (tác nhân phụ: Khách hàng trên Cổng khách hàng theo `UC-53`/`UC-54` hoặc kênh Email ngoài hệ thống).
- **Mục tiêu**: Xuất **Bảng thanh toán** (`PaymentSheet`) ra tệp **PDF** (tái sử dụng `PaymentSheetPdf.Render(...)` trong [PaymentSheetPdf.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetPdf.cs)) hoặc **Excel** (`.xlsx`), gửi đối soát với Khách hàng và ghi nhận kết quả **Đồng ý** hoặc **Báo sai** (`ReconciliationStatus`); đồng thời khóa điều kiện **PAY-04** tại `PaymentSheetApprovalHandler.CanSubmitAsync` (chặn gửi duyệt khi tổng tiền âm hoặc thiếu dòng dịch vụ bắt buộc) (`PB-42`, `PAY-04`).
- **Phân quyền & sở hữu (`403 Forbidden`)**: Các thao tác xuất tệp, gửi đối soát, ghi nhận kết quả thủ công và trình duyệt của Kế toán yêu cầu quyền `Settlement.Create` và `PaymentSheet.CreatedBy == currentUser.Id` ([deferred.md](../deferred.md)). Phía Khách hàng thực hiện qua `CustomerPortalDocumentsController` (`CustomerPortalModule.AuthenticationScheme`, `ADR 0010`) và kiểm tra `customer_id == currentCustomerId`.
- **Định nghĩa dòng dịch vụ bắt buộc (`PAY-04`) & ngoại lệ Bảng hủy**:
  - **Ngoại lệ Bảng hủy (`IsAdjustment == true && AdjustmentKind == "Cancellation"`)**: Theo [deferred.md](../deferred.md) (giao cho TASK-90) và [UC-43](uc-43-create-payment-sheet-adjustment.md), Bảng hủy có `Lines.Count == 0` và `GrandTotal == 0`, nên được **miễn** điều kiện `Lines.Count > 0` và điều kiện đủ dòng dịch vụ bắt buộc.
  - **Bảng thanh toán thông thường / bảng điều chỉnh không phải Bảng hủy**:
    1. Bảng thanh toán phải có ít nhất một `PaymentSheetLine` (`Lines.Count > 0`).
    2. **Nguồn sự thật dịch vụ bắt buộc**: Vì model `Contract` không lưu danh sách dịch vụ bắt buộc riêng, tập dịch vụ bắt buộc của kỳ là tập `(ServiceId, PriceListId)` theo [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md) phát sinh từ `ProductionVolume` thuộc `PeriodId` đã khóa & `Agreed` (tất cả đều phải có mặt trong `PaymentSheetLines`).
    3. Không có dòng nào có `LineTotal < 0` và tổng tiền thanh toán phải không âm (`GrandTotal >= 0`, `Subtotal >= 0`).
  - Khi vi phạm bất kỳ điều kiện nào ở trên: **chặn gửi duyệt** tại `PaymentSheetsController.Submit` (`POST /api/v1/payment-sheets/{id}/submit`, `UC-03`, `400 Bad Request` kèm thông báo chi tiết, đồng thời kiểm tra lại ở `PaymentSheetApprovalHandler.CanSubmitAsync(documentId, submittedByUserId, ct) -> Task<bool>` như lớp bảo vệ thứ hai) và cảnh báo ngay trên giao diện trước khi xuất/gửi đối soát.
  - Kiểm tra thêm trạng thái `ProductionPeriod`: nếu kỳ sản lượng vừa bị `UC-46` đưa về `PendingReReconciliation` thì chặn gửi đối soát / trình duyệt (`409 Conflict`).

---

## Đối chiếu `PaymentSheet.Status` và `ReconciliationStatus` trong code với đề bài mục 5.3

Bảng ánh xạ giữa sơ đồ trạng thái ở [đề bài mục 5.3](../de-bai.md#53-trạng-thái-bảng-thanh-toán) và `PaymentSheet.Status` đang có trong [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs), [BillingDevSeed.cs](../../backend/src/Qtkd.Api/Billing/BillingDevSeed.cs), [PaymentSheetSigningDocumentHandler.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetSigningDocumentHandler.cs):

| Trạng thái đề bài 5.3 | Trạng thái trong code (`PaymentSheet.Status`) | Ghi chú đối chiếu |
| --- | --- | --- |
| `Draft` / `Calculated` | `Draft` | Gộp `Draft` và `Calculated`: `UC-38` tính tiền xong lưu thẳng `Draft` (`Subtotal`, `TotalTax`, `GrandTotal` đã tính sẵn). |
| `Reconciled` | `WaitingCustomer`, `CustomerAgreed`, `CustomerDisputed`, `Reconciled` | Code tách chi tiết các bước đối soát (`WaitingCustomer` → `CustomerAgreed` / `CustomerDisputed`); giá trị `Reconciled` chỉ giữ để tương thích dữ liệu cũ. Cột `ReconciliationStatus` chuẩn hóa dùng một bộ hằng số duy nhất theo `Operations.ReconciliationStatuses` (`PendingCustomerReconciliation`, `Agreed`, `Disputed`, `PendingReReconciliation`; dọn chuỗi `"CustomerAgreed"` lẫn trong `BillingDevSeed.cs` ở TASK-90). |
| `Submitted` | `PendingApproval` | Theo [ADR 0003](../adr/0003-gop-submitted-va-under-review.md): dùng thống nhất `PendingApproval` trên toàn hệ thống. |
| `Revision` | `RevisionRequested` | Nhất quán tên enum phê duyệt (`ContractStatus.RevisionRequested`). |
| `Rejected` | `Rejected` | Khớp 1-1. |
| `Approved` | `Approved` | Khớp 1-1 (`PAY-06`: điều kiện gửi ký điện tử). |
| `Signing` | `Signing` | Đang chờ các lượt ký điện tử (Ban Giám đốc → Khách hàng). |
| `Signed` | `SigningComplete` | Callback lượt ký cuối thành công cập nhật `SigningComplete` (`PaymentSheetSigningDocumentHandler`). |
| `Issued` | `Published` | Phát hành bảng thanh toán đã ký và ghi nhận công nợ (`TASK-79`). |
| *(Vòng đời điều chỉnh)* | `Expired` | **Hết hiệu lực**: `PaymentSheetSigningDocumentHandler.ExpireOriginalAsync` đánh dấu bảng gốc đã bị Hồ sơ điều chỉnh / hủy Ký hoàn tất thay thế (`ExpireAdjustedPaymentSheet`, [UC-43](uc-43-create-payment-sheet-adjustment.md)). Ngoài ra `PaymentSheetSigningDocumentHandler` có kiểm tra `"Cancelled"` trong nhóm `isRevoked`. |

---

## 1. Xuất PDF/Excel và Gửi đối soát Bảng thanh toán (UC-40 bước 1–6 & A6)

> Endpoint đã có: `GET /api/v1/payment-sheets/{id}`. Endpoint đề xuất mới cho TASK-90: `GET /api/v1/payment-sheets/{id}/export`, `POST /api/v1/payment-sheets/{id}/send-reconciliation`. Chỉ cho phép gửi đối soát khi `Status` thuộc `(Draft, RevisionRequested, CustomerDisputed)` (trả `409 Conflict` nếu đang `WaitingCustomer` để tránh phát hành trùng tệp đối soát).

```mermaid
sequenceDiagram
    autonumber
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as PaymentSheetsController (Billing)
    participant Export as PaymentSheetPdf / Excel Exporter
    participant Storage as Lưu trữ tệp (IAttachmentStorage)
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    KT->>UI: 1. Mở chi tiết Bảng thanh toán → chọn "Xuất tệp"
    UI->>API: GET /api/v1/payment-sheets/{id}/export?format=pdf|xlsx (đề xuất TASK-90)
    activate API
    API->>DB: SELECT PaymentSheet + Lines + Customer + Contract
    alt Không có quyền Settlement.Create hoặc CreatedBy != currentUser.Id
        API-->>UI: 403 Forbidden
        UI-->>KT: Thông báo không có quyền xuất tệp
    else Không tìm thấy
        API-->>UI: 404 Not Found
        UI-->>KT: Thông báo không tìm thấy Bảng thanh toán
    else Hợp lệ
        API->>Export: Kết xuất PDF qua PaymentSheetPdf.Render(...) hoặc Excel (.xlsx)
        alt Lỗi kết xuất
            Export-->>API: Exception
            API-->>UI: 500 / 503 (Không thể kết xuất tệp, vui lòng thử lại)
            UI-->>KT: Báo lỗi xuất tệp
        else Thành công
            Export-->>API: Luồng tệp kết xuất
            API-->>UI: 200 OK (tải tệp PDF/Excel về máy Kế toán)
        end
    end
    deactivate API

    opt Kế toán chọn "Gửi đối soát cho Khách hàng" (UC-40 bước 3–6)
        KT->>UI: 2. Chọn định dạng gửi (PDF/Excel), nhập ghi chú → bấm "Gửi đối soát"
        UI->>API: POST /api/v1/payment-sheets/{id}/send-reconciliation (đề xuất TASK-90)<br/>{Format: "pdf"|"xlsx", Note, ExpectedVersion}
        activate API

        API->>DB: SELECT PaymentSheet, Lines, ProductionPeriod & ProductionVolumes của PeriodId
        DB-->>API: Dữ liệu Bảng thanh toán, trạng thái kỳ & dịch vụ bắt buộc

        API->>API: 3. Kiểm tra quyền (Settlement.Create, CreatedBy), Status thuộc (Draft, RevisionRequested, CustomerDisputed),<br/>kỳ không ở PendingReReconciliation, và PAY-04 (miễn đủ dòng nếu là Bảng hủy)

        alt Dữ liệu / PAY-04 không hợp lệ
            API-->>UI: 400 Bad Request (chi tiết lỗi, không kèm mã rule nội bộ trên UI)
            UI-->>KT: Báo lỗi, yêu cầu chỉnh sửa trước khi gửi
        else Trạng thái bảng / trạng thái kỳ không hợp lệ
            API-->>UI: 409 Conflict (Trạng thái hiện tại không cho phép gửi đối soát)
            UI-->>KT: Thông báo xung đột & tải lại trạng thái mới nhất
        else Đủ điều kiện gửi đối soát
            API->>Export: 4. Kết xuất tệp đối soát (PaymentSheetPdf.Render hoặc Excel)
            alt Xuất tệp thất bại (UC-40 A6)
                Export-->>API: Lỗi kết xuất
                API-->>UI: 500 / 503 (Xuất tệp thất bại, cho phép thử lại)
                UI-->>KT: Báo lỗi và giữ nguyên trạng thái cũ để thử lại
            else Xuất tệp thành công
                API->>Storage: Lưu tệp đối soát (Visibility = Customer)
                Storage-->>API: Metadata StoredAttachment
                rect rgba(59, 130, 246, 0.12)
                    Note over API,DB: Transaction: FOR UPDATE + kiểm Version + cập nhật Status, Attachments, Notification, AuditLog
                    API->>DB: SELECT * FROM payment_sheets WHERE id = @id FOR UPDATE
                    alt Version != ExpectedVersion hoặc Status/Period đã thay đổi
                        API->>DB: Rollback
                        API->>Storage: Cleanup tệp vật lý vừa lưu
                        API-->>UI: 409 Conflict (Dữ liệu vừa thay đổi, yêu cầu tải lại)
                        UI-->>KT: Thông báo xung đột & tải lại
                    else Hợp lệ để lưu
                        API->>DB: 5. UPDATE payment_sheets SET Status = 'WaitingCustomer',<br/>ReconciliationStatus = 'PendingCustomerReconciliation',<br/>Attachments = append(StoredAttachment), Version = Version + 1, UpdatedAt = UtcNow
                        API->>DB: INSERT notifications (RecipientCustomerAccountId = @customerAccountId)<br/>(ghi chú: màn hình đọc thông báo / email đang hoãn theo deferred.md)
                        API->>DB: INSERT system_audit_logs (UserId, EntityType = 'PaymentSheet', EntityId = @id,<br/>EntityCode, StatusBefore, StatusAfter = 'WaitingCustomer',<br/>Action = 'SendPaymentSheetReconciliation', Note, ChangesJson)
                        DB-->>API: Commit
                        API-->>UI: 200 OK (Status = WaitingCustomer, ReconciliationStatus = PendingCustomerReconciliation)
                        UI-->>KT: 6. Thông báo đã gửi đối soát thành công & hiển thị tệp đã phát hành
                    end
                end
            end
        end
        deactivate API
    end
```

---

## 2. Khách hàng phản hồi (Cổng KH) / Kế toán ghi nhận thủ công & Submit theo PAY-04 (UC-40 bước 7–10, A8, A9)

> Tách rõ ranh giới xác thực (`ADR 0010`):
> - **Cổng khách hàng (`CustomerPortalDocumentsController`, `CustomerPortalModule.AuthenticationScheme`)**: Khách hàng gọi `POST /api/v1/customer-portal/pending-documents/PaymentSheet/{id}/confirm` (`UC-53`) hoặc `.../feedback` (`UC-54`), truyền HTTP header `Idempotency-Key`, `expectedVersion` (trong body/form) và kiểm tra `customer_id == @customerId`. Đã triển khai ở TASK-90.1 (#324), `CustomerPortalDocumentService.PaymentSheets.cs`; Kế toán đọc phản hồi và tải tệp minh chứng ở chi tiết Bảng thanh toán (`customerFeedbacks`). Kỳ đang `PendingReReconciliation` thì xác nhận trả `409`, phản hồi vẫn nhận.
> - **Nội bộ Kế toán**: Endpoint đề xuất mới `POST /api/v1/payment-sheets/{id}/reconcile-manual` (quyền `Settlement.Create` & `CreatedBy == currentUser.Id`) để Kế toán ghi nhận kết quả đối soát qua kênh Email/ngoài hệ thống.
> - **Trình duyệt (`POST /api/v1/payment-sheets/{id}/submit`, endpoint đã có)**: `PaymentSheetsController.Submit` kiểm tra `CreatedBy == currentUser.Id` (`403`), `Status == CustomerAgreed` (`409`), kỳ không ở `PendingReReconciliation` (`409`), và `PAY-04` (`400` kèm message chi tiết, miễn cho Bảng hủy) trước khi gọi `approvals.SubmitAsync(...)`; `PaymentSheetApprovalHandler.CanSubmitAsync(documentId, submittedByUserId, ct) -> Task<bool>` kiểm tra lại `PAY-04` làm lớp bảo vệ thứ hai.

```mermaid
sequenceDiagram
    autonumber
    actor KH as Khách hàng (Cổng KH)
    actor KT as Nhân viên Kế toán
    participant Portal as CustomerPortalDocumentsController
    participant Billing as PaymentSheetsController (Billing)
    participant Handler as PaymentSheetApprovalHandler
    participant Storage as IAttachmentStorage
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    alt Khách hàng chưa phản hồi (UC-40 A8)
        Note over Portal,DB: Status giữ WaitingCustomer / ReconciliationStatus = PendingCustomerReconciliation.<br/>Chưa cho phép gửi duyệt nội bộ (UC-03).
    else Nhánh A: Khách hàng phản hồi trực tiếp trên Cổng KH (ADR 0010, UC-53 / UC-54)
        alt Khách hàng "Đồng ý" (UC-53)
            KH->>Portal: POST /api/v1/customer-portal/pending-documents/PaymentSheet/{id}/confirm<br/>Header: Idempotency-Key | Body: {expectedVersion}
            activate Portal
            Portal->>DB: Kiểm tra customer_id == @customerId<br/>+ SELECT ... FOR UPDATE + kiểm tra Status == WaitingCustomer & Version
            alt Xung đột Version / sai trạng thái
                Portal-->>KH: 409 Conflict
            else Hợp lệ
                Portal->>DB: UPDATE payment_sheets SET Status = 'CustomerAgreed',<br/>ReconciliationStatus = 'Agreed', Version = Version + 1, UpdatedAt = UtcNow<br/>+ INSERT system_audit_logs (CustomerAccountId, EntityCode, StatusBefore, StatusAfter, Action, ChangesJson)
                Portal-->>KH: 200 OK (Đã xác nhận đồng ý)
            end
            deactivate Portal
        else Khách hàng "Báo sai" (UC-54)
            KH->>Portal: POST /api/v1/customer-portal/pending-documents/PaymentSheet/{id}/feedback<br/>Header: Idempotency-Key | Multipart: {feedbackType, content, expectedVersion, files[]}
            activate Portal
            Portal->>Storage: Lưu tệp đính kèm phản hồi (nếu có)
            Portal->>DB: Kiểm tra customer_id == @customerId + SELECT ... FOR UPDATE + kiểm tra Version
            alt Lỗi / xung đột
                Portal->>Storage: Cleanup tệp vật lý nếu rollback
                Portal-->>KH: 400 / 409
            else Hợp lệ
                Portal->>DB: INSERT customer_requests + UPDATE payment_sheets SET Status = 'CustomerDisputed',<br/>ReconciliationStatus = 'Disputed', Version = Version + 1<br/>+ INSERT notifications cho PaymentSheet.CreatedBy<br/>+ INSERT system_audit_logs (CustomerAccountId, EntityCode, StatusBefore, StatusAfter, Action, Note, ChangesJson)
                Portal-->>KH: 201 Created (Đã gửi phản hồi báo sai)
            end
            deactivate Portal
        end
    else Nhánh B: Kế toán ghi nhận kết quả thủ công từ Email / ngoài hệ thống
        KT->>Billing: POST /api/v1/payment-sheets/{id}/reconcile-manual (đề xuất TASK-90)<br/>{Outcome: "Agreed"|"Disputed", Note, ExpectedVersion, files[]}
        activate Billing
        Billing->>Billing: Kiểm tra quyền (Settlement.Create, CreatedBy)<br/>& bắt buộc Note không rỗng khi Outcome == "Disputed" (400)
        Billing->>Storage: Lưu tệp xác nhận (nếu có)
        rect rgba(59, 130, 246, 0.12)
            Note over Billing,DB: Transaction: FOR UPDATE + kiểm Status == WaitingCustomer & Version + AuditLog
            Billing->>DB: SELECT * FROM payment_sheets WHERE id = @id FOR UPDATE
            alt Không đúng quyền / sai trạng thái / Version != ExpectedVersion
                Billing->>DB: Rollback
                Billing->>Storage: Cleanup tệp vật lý
                Billing-->>KT: 403 / 404 / 409
            else Hợp lệ
                Billing->>DB: UPDATE payment_sheets SET Status = ('CustomerAgreed' | 'CustomerDisputed'),<br/>ReconciliationStatus = ('Agreed' | 'Disputed'), Version = Version + 1, UpdatedAt = UtcNow<br/>+ INSERT system_audit_logs (UserId, EntityCode, StatusBefore, StatusAfter, Action, Note, ChangesJson)
                Billing-->>KT: 200 OK (CustomerAgreed hoặc CustomerDisputed)
            end
        end
        deactivate Billing
    end

    opt Sau khi đạt CustomerAgreed → Kế toán bấm "Gửi trình duyệt" (UC-03)
        KT->>Billing: POST /api/v1/payment-sheets/{id}/submit (endpoint đã có)
        activate Billing
        Billing->>DB: Kiểm tra CreatedBy == currentUser.Id, Status == CustomerAgreed,<br/>kỳ không ở PendingReReconciliation, và PAY-04 (miễn đủ dòng nếu Bảng hủy)
        alt Thiếu quyền hoặc sai trạng thái / kỳ chưa đối soát lại
            Billing-->>KT: 403 / 409 Conflict (Thông báo lỗi quyền hoặc trạng thái không hợp lệ)
        else Tổng tiền âm hoặc thiếu dòng dịch vụ bắt buộc
            Billing-->>KT: 400 Bad Request (Tổng tiền không được âm hoặc thiếu dịch vụ phát sinh trong kỳ)
        else Đạt điều kiện controller → gọi approvals.SubmitAsync(...)
            Billing->>Handler: PaymentSheetApprovalHandler.CanSubmitAsync(documentId, submittedByUserId, ct) -> Task&lt;bool&gt;
            Handler->>DB: Bảo vệ lớp thứ hai: xác minh lại PAY-04
            Billing->>DB: Khởi tạo ApprovalInstance (ADR 0005), chuyển PaymentSheet.Status = 'PendingApproval'
            Billing-->>KT: 200 OK (PendingApproval)
        end
        deactivate Billing
    end
```

## Ghi chú đối chiếu đặc tả

- **Đặc tả & Rule**: [UC-38](uc-38-create-payment-sheet.md), [UC-39](uc-39-edit-payment-sheet.md), [UC-40 trong docs/suc/suc33-48.md](../suc/suc33-48.md), [UC-43](uc-43-create-payment-sheet-adjustment.md), [UC-53](uc-53-confirm-document.md), [UC-54](uc-54-submit-document-feedback.md), PB-41 (#239), PB-42 (#240), PAY-04, PAY-05, [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md).
- **Triển khai**: TASK-90 (#285, Sprint 4); phần Cổng khách hàng ở TASK-90.1 (#324).
