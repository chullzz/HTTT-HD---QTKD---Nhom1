# [UC-54] Phản hồi / đề nghị chỉnh sửa hồ sơ (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Quan hệ**: `«include»` [UC-52 Xem hồ sơ chờ khách hàng xử lý](uc-52-view-customer-pending-documents.md)
- **Mục tiêu**: Cho phép Khách hàng gửi ý kiến phản hồi hoặc đề nghị chỉnh sửa (kèm Tệp đính kèm chứng từ nếu cần) đối với Hồ sơ đang chờ xử lý; hệ thống lưu phản hồi thành bản ghi riêng liên kết với Hồ sơ kèm mã tiếp nhận, chuyển thông báo cho bộ phận phụ trách và hiển thị trạng thái tiếp nhận, đồng thời bảo đảm không sửa trực tiếp Hồ sơ đã được duyệt hoặc đã ký (PB-55, PAY-05).
- **Ràng buộc chính**:
  - **Xác thực & Cô lập phạm vi (ADR 0010, PB-55)**:
    - Xác thực qua scheme `CustomerPortal` và `ICurrentCustomer` (`401 Unauthorized` / `403 Forbidden customer_portal.not_linked`).
    - Chỉ cho phép gửi phản hồi đối với Hồ sơ thuộc `@customerId`, chưa hoàn tất/chưa bị thu hồi và còn ở trạng thái cho phép phản hồi (A3).
  - **Kiểm tra dữ liệu bắt buộc & Tệp đính kèm (UC-54 bước 6, A1, A2)**:
    - Bắt buộc chọn loại phản hồi và nhập nội dung/lý do nêu rõ phần cần giải thích hoặc chỉnh sửa (A1).
    - Tệp đính kèm minh chứng (tùy chọn) phải đạt định dạng cho phép (PDF, PNG, JPG, XLSX, DOCX) và không vượt giới hạn dung lượng (A2).
  - **Lưu phản hồi thành bản ghi riêng & Bảo vệ bất biến Hồ sơ đã duyệt/đã ký (PB-55, PAY-05, ADR 0003, ADR 0014)**:
    - Phản hồi được lưu trong bảng `customer_requests` với `RequestType = 'DocumentFeedback'`, `RelatedEntityType`, `RelatedEntityId`, `CustomerAccountId`, `CustomerId`, `Reason` (loại phản hồi/mục cần sửa), `Content`, `Attachments` (JSONB), `Status = 'Submitted'`, và mã tiếp nhận duy nhất `YC-YYYY-NNNN` (dùng chung chuỗi mã với [UC-51](uc-51-submit-service-registration.md) và [UC-56](uc-56-request-contract-change.md)).
    - **Với Hồ sơ đã trình duyệt, đã duyệt hoặc đã ký** (`Contract`/`Addendum` ở `Approved`/`Active`, `PaymentSheet` ở `PendingApproval`/`Approved`/`SigningComplete`/`Published`): tuyệt đối **không** sửa trực tiếp nội dung và **không** thay đổi trạng thái Hồ sơ gốc (tuyệt đối không đưa về `CustomerDisputed`); bộ phận phụ trách căn cứ bản ghi phản hồi để xử lý theo đúng quy trình (lập Phụ lục ở UC-25, lập Hồ sơ điều chỉnh ở UC-43, hoặc xử lý phiên ký ở UC-18).
    - **Với Hồ sơ chưa duyệt, đang ở bước đối soát chờ Khách hàng**: `ProductionPeriod` (`PendingCustomerReconciliation`) chuyển `ReconciliationStatus = 'Disputed'` kèm ghi `ReconciliationLog` (khớp [UC-36](uc-36-reconcile-production-volume.md) A5a); `PaymentSheet` **chỉ** chuyển `Status = 'CustomerDisputed'`, `ReconciliationStatus = 'Disputed'` khi đang ở `Status = 'WaitingCustomer'` (bước đối soát trước trình duyệt theo UC-40 bước 7 & A9, khớp `PaymentSheet.cs`).
  - **Chống double submit, Nhật ký & Outbox (ADR 0005, APR-07, mục 5.5)**:
    - Gửi phản hồi kèm header `Idempotency-Key` theo scope khóa tổng hợp `(CustomerAccountId, ActionType = 'SubmitDocumentFeedback', DocumentType, DocumentId, IdempotencyKey)` và `RequestHash` (băm `feedbackType`, `targetSection`, `content`, `expectedVersion`, hash/metadata `files`); trùng khóa nhưng khác `RequestHash` thì trả `409 Conflict`. Lưu `customer_requests` + `system_audit_logs` (`Action = 'SubmitDocumentFeedback'`) + `notifications`/`outbox_events` trong cùng transaction.
- **Đặc tả**: [UC-54 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [UC-52](uc-52-view-customer-pending-documents.md), [UC-36](uc-36-reconcile-production-volume.md), [UC-56](uc-56-request-contract-change.md), [ADR 0003](../adr/0003-gop-submitted-va-under-review.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), PB-55 (#153), PAY-05.

---

## 1. Gửi phản hồi / đề nghị chỉnh sửa hồ sơ kèm Tệp đính kèm (Luồng chính bước 1–8 & Ngoại lệ A1, A2, A3)

```mermaid
sequenceDiagram
    autonumber
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant Guard as Auth & Portal Guard
    participant API as Customer Portal API
    participant Storage as Lưu trữ tệp (AttachmentStorage)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Outbox / Notification Worker
    actor Dept as Bộ phận phụ trách (KD / KT / KT-TC)

    KH->>UI: 1. Mở Hồ sơ cần phản hồi từ danh sách chờ xử lý («include» UC-52)
    UI-->>KH: 2. Hiển thị nội dung Hồ sơ và biểu mẫu "Phản hồi / Đề nghị chỉnh sửa"

    KH->>UI: 3-4. Chọn loại phản hồi, nhập nội dung/phần cần giải thích hoặc chỉnh sửa,<br/>đính kèm chứng từ (nếu cần)
    KH->>UI: 5. Nhấn "Gửi phản hồi" (UI khóa nút gửi chống double submit)
    UI->>API: POST /api/v1/customer-portal/pending-documents/{documentType}/{id}/feedback<br/>Headers: Authorization Bearer, Idempotency-Key<br/>Body (multipart/form-data): {feedbackType, targetSection?, content, expectedVersion?, files[]}

    API->>Guard: Kiểm tra phiên CustomerPortal và ICurrentCustomer
    activate Guard
    alt Chưa đăng nhập / phiên hết hạn / token nội bộ hoặc chưa liên kết Khách hàng
        Guard-->>UI: 401 Unauthorized hoặc 403 Forbidden (customer_portal.not_linked)
        deactivate Guard
        UI-->>KH: Yêu cầu đăng nhập lại hoặc thông báo tài khoản chưa liên kết
    else Phiên hợp lệ (@customerId, @customerAccountId)
        Guard->>API: Cho qua
        deactivate Guard
        activate API

        API->>API: 6a. Kiểm tra loại phản hồi, nội dung bắt buộc, định dạng & dung lượng Tệp đính kèm

        alt Thiếu loại phản hồi hoặc nội dung chưa rõ / rỗng (Luồng phụ A1)
            API-->>UI: 400 Bad Request (Chi tiết lỗi theo từng trường)
            UI-->>KH: Đánh dấu trường thiếu, giữ nguyên dữ liệu đã nhập để bổ sung (quay lại bước 3)
        else Tệp đính kèm sai định dạng hoặc vượt giới hạn dung lượng (Luồng phụ A2)
            API-->>UI: 400 Bad Request ("Định dạng tệp không hỗ trợ hoặc vượt dung lượng cho phép")
            UI-->>KH: Thông báo lỗi Tệp đính kèm và yêu cầu thay tệp khác (quay lại bước 4)
        else Dữ liệu đầu vào và tệp hợp lệ
            API->>DB: 6b. Kiểm tra Idempotency-Key theo scope (@customerAccountId, ActionType='SubmitDocumentFeedback', @documentType, @id, @idempotencyKey) & RequestHash;<br/>đồng thời xác minh Hồ sơ thuộc @customerId (ProductionPeriod JOIN contracts), chưa hoàn tất / chưa thu hồi và còn cho phép phản hồi<br/>(loại trừ Draft / RevisionRequested / Rejected / Expired / Cancelled)
            DB-->>API: Kết quả Idempotency-Key (nếu trùng) hoặc trạng thái hiện tại của Hồ sơ (hoặc null)

            alt Trùng khóa Idempotency-Key nhưng khác RequestHash (payload/tệp khác)
                API-->>UI: 409 Conflict ("Idempotency-Key đã được dùng cho yêu cầu khác")
                UI-->>KH: Thông báo xung đột yêu cầu, không lưu phản hồi
            else Yêu cầu lặp lại với Idempotency-Key đã xử lý thành công và khớp RequestHash (chống double submit)
                API-->>UI: 201 Created / 200 OK (trả lại requestCode & kết quả đã lưu, không tạo bản ghi trùng)
                UI-->>KH: Hiển thị mã tiếp nhận (YC-YYYY-NNNN) và trạng thái tiếp nhận
            else Hồ sơ không thuộc @customerId, đã hoàn tất, đã thu hồi hoặc không còn cho phép phản hồi (Luồng phụ A3)
                API-->>UI: 409 Conflict / 404 Not Found ("Hồ sơ không còn cho phép gửi phản hồi")
                UI-->>KH: Thông báo trạng thái hiện tại, không lưu phản hồi, kết thúc Use Case
            else Hồ sơ hợp lệ để gửi phản hồi
                opt Khách hàng có đính kèm chứng từ
                    API->>Storage: Lưu Tệp đính kèm minh chứng và tạo metadata (id, fileName, contentType, sizeBytes, storagePath)
                    Storage-->>API: Danh sách metadata attachments JSONB
                end

                rect rgb(240, 248, 255)
                    Note over API,DB: 7. Transaction nguyên tử (ADR 0005): Khóa Idempotency-Key theo scope + Cấp mã + Lưu phản hồi riêng + Bảo vệ bất biến + Nhật ký + Outbox
                    API->>DB: Ghi nhận Idempotency-Key theo UNIQUE (CustomerAccountId, ActionType='SubmitDocumentFeedback', DocumentType, DocumentId, IdempotencyKey) kèm RequestHash
                    API->>DB: Khóa chuỗi mã (advisory lock dùng chung với UC-51/UC-56), sinh RequestCode (YC-YYYY-NNNN)
                    API->>DB: INSERT INTO customer_requests<br/>(RequestCode, RequestType='DocumentFeedback', CustomerAccountId=@customerAccountId,<br/>CustomerId=@customerId, RelatedEntityType=@documentType, RelatedEntityId=@id,<br/>Reason=feedbackType/targetSection, Content=content, Attachments=attachmentsJson, Status='Submitted')

                    alt Hồ sơ đã trình duyệt, đã duyệt hoặc đã ký (Contract/Addendum: Approved/Active; PaymentSheet: PendingApproval/Approved/SigningComplete/Published)
                        Note over API,DB: PB-55 & PAY-05: KHÔNG chỉnh sửa trực tiếp nội dung và KHÔNG thay đổi trạng thái Hồ sơ gốc<br/>(không chuyển về CustomerDisputed). Chỉ lưu bản ghi phản hồi riêng để bộ phận phụ trách xử lý theo quy trình.
                    else Kỳ sản lượng đang chờ đối soát (ProductionPeriod.ReconciliationStatus = 'PendingCustomerReconciliation')
                        API->>DB: UPDATE production_periods SET reconciliation_status = 'Disputed',<br/>reconciliation_log = append({action:'Disputed', requestCode, by:@customerAccountId, at:UTC_NOW})<br/>WHERE id = @id AND reconciliation_status = 'PendingCustomerReconciliation' (UC-36 A5a)
                    else Bảng thanh toán đang ở bước đối soát chờ KH (PaymentSheet.Status = 'WaitingCustomer', trước trình duyệt)
                        API->>DB: UPDATE payment_sheets SET status = 'CustomerDisputed', reconciliation_status = 'Disputed',<br/>version = version + 1 WHERE id = @id AND customer_id = @customerId<br/>AND status = 'WaitingCustomer' AND version = @expectedVersion (UC-40 A9)
                    end

                    API->>DB: INSERT INTO system_audit_logs (bản ghi thủ công để AuditLogInterceptor không sinh trùng):<br/>Action = 'SubmitDocumentFeedback', CustomerAccountId = @customerAccountId,<br/>EntityType = 'CustomerRequest', EntityId = @requestId, ChangesJson = {After}
                    API->>DB: INSERT INTO notifications / outbox_events tới bộ phận phụ trách tương ứng:<br/>(HĐ/Phụ lục -> NV Kinh doanh CreatedBy; Sản lượng -> phòng Khai thác; BTT -> NV Kế toán AssignedTo/CreatedBy)
                    DB-->>API: Commit
                end

                alt Xung đột ghi đồng thời (0 dòng cập nhật trên ProductionPeriod/PaymentSheet) hoặc lỗi CSDL
                    DB-->>API: Rollback toàn bộ transaction
                    opt Đã ghi tệp lên AttachmentStorage ở bước trên
                        API->>Storage: DeleteFiles (dọn tệp rác tránh lưu thừa khi rollback)
                    end
                    API-->>UI: 409 Conflict / 500 Internal Server Error ("Hồ sơ vừa đổi trạng thái, vui lòng tải lại")
                    UI-->>KH: Thông báo không lưu được phản hồi và yêu cầu tải lại hồ sơ
                else Commit thành công
                    API-->>UI: 201 Created {id, requestCode, status: 'Submitted', createdAt, attachments[]}
                    UI-->>KH: 8. Hiển thị thông báo gửi phản hồi thành công kèm Mã tiếp nhận (YC-YYYY-NNNN)<br/>và trạng thái "Đã tiếp nhận — Chờ bộ phận phụ trách xử lý"

                    par Thông báo bất đồng bộ tới Bộ phận phụ trách (APR-07)
                        Worker->>DB: Đọc sự kiện DocumentFeedbackSubmitted từ outbox_events
                        Worker-->>Dept: Gửi thông báo kèm Mã tiếp nhận (YC-YYYY-NNNN) và liên kết tới Hồ sơ
                        Worker->>DB: Cập nhật outbox_events.status = 'Processed'
                    end
                end
            end
            deactivate API
        end
    end
```

---

## 2. Tra cứu lịch sử phản hồi và trạng thái tiếp nhận của Hồ sơ (Hậu điều kiện UC-54 & PB-55)

```mermaid
sequenceDiagram
    autonumber
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    KH->>UI: Mở mục "Lịch sử phản hồi" ngay trong chi tiết Hồ sơ trên Cổng khách hàng
    UI->>API: GET /api/v1/customer-portal/pending-documents/{documentType}/{id}/feedbacks<br/>(kèm Bearer Access Token)
    activate API

    API->>DB: Truy vấn chỉ đọc (AsNoTracking):<br/>SELECT request_code, reason, content, attachments, status, created_at, updated_at<br/>FROM customer_requests<br/>WHERE customer_id = @customerId AND request_type = 'DocumentFeedback'<br/>AND related_entity_type = @documentType AND related_entity_id = @id<br/>ORDER BY created_at DESC
    DB-->>API: Danh sách bản ghi phản hồi gắn với Hồ sơ
    API-->>UI: 200 OK {items: [{id, requestCode, feedbackType, content, attachments[], status, createdAt}]}
    deactivate API

    UI-->>KH: Hiển thị lịch sử các phản hồi đã gửi, Mã tiếp nhận (YC-YYYY-NNNN),<br/>Tệp đính kèm minh chứng và trạng thái tiếp nhận / xử lý hiện tại
```

## Ghi chú đối chiếu đặc tả

- **Phân biệt UC-54 và UC-56**:
  - **UC-54** xử lý phản hồi / đề nghị chỉnh sửa trên Hồ sơ đang chờ Khách hàng xử lý (bao gồm đối soát Sản lượng/Bảng thanh toán hoặc phản hồi nội dung trước/trong quá trình ký), lưu ở `customer_requests` với `RequestType = 'DocumentFeedback'`.
  - [UC-56](uc-56-request-contract-change.md) xử lý riêng yêu cầu thay đổi điều khoản Hợp đồng Đã duyệt/Hiệu lực để Kinh doanh lập Phụ lục (`RequestType = 'ContractChange'`). Cả hai đều dùng chung bảng `customer_requests` và chuỗi mã `YC-YYYY-NNNN` để truy vết tập trung.
- **Đối chiếu trạng thái `PaymentSheet` và bảo vệ bất biến (UC-40, PB-55, PAY-05)**:
  - `PaymentSheet.Status` (`WaitingCustomer`, `CustomerDisputed`, `PendingApproval`, `Approved`, `SigningComplete`, `Published`) khớp danh sách trạng thái trong `Billing/PaymentSheet.cs`; chuyển sang `CustomerDisputed` **chỉ** xảy ra khi Bảng thanh toán đang ở bước đối soát trước trình duyệt (`WaitingCustomer`, theo UC-40 bước 7 & A9). Khi Bảng thanh toán đã vào trình duyệt (`PendingApproval`), đã duyệt (`Approved`) hoặc đã ký/phát hành (`SigningComplete`/`Published`), phản hồi chỉ tạo bản ghi riêng trong `customer_requests` và giữ nguyên trạng thái Bảng thanh toán (PB-55, PAY-05).
  - `PaymentSheet.ReconciliationStatus` hiện là `string?` chưa có enum cố định trong `PaymentSheet.cs`; `'Disputed'` là giá trị đề xuất đồng bộ với `ProductionPeriod.ReconciliationStatus` cho Sprint 4.
- **Bổ sung schema khi triển khai (ADR 0002)**:
  - `CustomerRequest.cs` hiện chưa có cột `IdempotencyKey`; khi triển khai TASK-70 bổ sung bảng/cột lưu `Idempotency-Key` với `UNIQUE (CustomerAccountId, ActionType, DocumentType, DocumentId, IdempotencyKey)` và `RequestHash` qua EF Core migration theo [ADR 0002](../adr/0002-ef-core-migrations-la-nguon-chuan-schema.md).
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-55 (#153), UC-54 & PAY-05**:
  1. Chỉ cho phép phản hồi Hồ sơ thuộc Khách hàng đang đăng nhập và đang còn chờ Khách hàng xử lý; từ chối khi hồ sơ đã hoàn tất/thu hồi (A3).
  2. Bắt buộc nhập loại phản hồi và nội dung/lý do (A1); hỗ trợ đính kèm chứng từ kèm kiểm tra định dạng/dung lượng (A2).
  3. Phản hồi được lưu thành bản ghi riêng trong lịch sử Hồ sơ (`customer_requests`, mã `YC-YYYY-NNNN`), Khách hàng tra cứu được trạng thái tiếp nhận và bộ phận phụ trách nhận thông báo xử lý.
  4. Tuyệt đối không chỉnh sửa trực tiếp nội dung hoặc thay đổi trạng thái của Hồ sơ đã được duyệt hoặc đã ký (PB-55, PAY-05, ADR 0003, ADR 0014).
