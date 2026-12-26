# [UC-54] Phản hồi / đề nghị chỉnh sửa hồ sơ (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Quan hệ**: `«include»` [UC-52 Xem hồ sơ chờ khách hàng xử lý](uc-52-view-customer-pending-documents.md)
- **Mục tiêu**: Cho phép Khách hàng gửi ý kiến phản hồi hoặc đề nghị chỉnh sửa (kèm Tệp đính kèm minh chứng nếu cần) đối với Hồ sơ đang chờ Khách hàng xử lý; hệ thống lưu phản hồi thành bản ghi riêng liên kết với Hồ sơ kèm mã tiếp nhận, chuyển thông báo cho bộ phận phụ trách và cho phép Khách hàng tra cứu trạng thái tiếp nhận ngay cả sau khi Hồ sơ rời danh sách chờ xử lý, đồng thời bảo đảm không sửa trực tiếp Hồ sơ đã được duyệt hoặc đã ký (PB-55, PAY-05).
- **Ràng buộc chính**:
  - **Xác thực & Cô lập phạm vi (ADR 0010, PB-55)**:
    - Xác thực qua scheme `CustomerPortal` và `ICurrentCustomer` (`401 Unauthorized` / `403 Forbidden customer_portal.not_linked`).
  - **Whitelist Hồ sơ được phép phản hồi (khớp tuyệt đối [UC-52](uc-52-view-customer-pending-documents.md), PB-55)**:
    - Chỉ chấp nhận phản hồi cho Hồ sơ thuộc `@customerId` và đang nằm trong tập trạng thái chờ Khách hàng xử lý:
      1. **Hợp đồng / Phụ lục** (`contracts`): `Status IN ('Approved', 'Active')` và (`CustomerConfirmationStatus = 'PendingConfirmation'` **hoặc** có `esign_sessions` trạng thái `InProgress` đang ở lượt Khách hàng khớp người ký được chỉ định theo ADR 0015). Loại trừ hoàn toàn `Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`, `Expired`, `Cancelled` và các Hợp đồng/Phụ lục không đang chờ Khách hàng xử lý (muốn đề nghị sửa HĐ đang hiệu lực thì dùng [UC-56](uc-56-request-contract-change.md)).
      2. **Kỳ sản lượng** (`production_periods` JOIN `contracts`): `ReconciliationStatus = 'PendingCustomerReconciliation'` và **bắt buộc khớp `StatementVersion` hiện hành** (UC-36 A5d). Loại trừ hoàn toàn `PendingReconciliation`, `PendingReReconciliation` (bản kê đã hủy), `Agreed`, `Disputed`.
      3. **Bảng thanh toán** (`payment_sheets`): `Status = 'WaitingCustomer'` (bước đối soát trước trình duyệt theo UC-40 A9) **hoặc** (`Status = 'Approved'` và có `esign_sessions` trạng thái `InProgress` đang ở lượt Khách hàng theo UC-60 A1). Loại trừ hoàn toàn `Draft`, `PendingApproval`, `CustomerAgreed`, `CustomerDisputed`, `SigningComplete`, `Published`, `Expired`.
  - **Kiểm tra dữ liệu bắt buộc, Phiên bản & Tệp đính kèm (UC-54 bước 6, A1, A2, UC-36 A5d)**:
    - Bắt buộc chọn loại phản hồi (`feedbackType`), nhập nội dung/lý do nêu rõ phần cần giải thích hoặc chỉnh sửa (`content`) và truyền **`expectedVersion` bắt buộc** (`StatementVersion` với Kỳ sản lượng, `PaymentSheet.Version` với Bảng thanh toán, `Contract.Version` kèm `contentVersion` với Hợp đồng/Phụ lục) để chặn phản hồi trên phiên bản hoặc bản kê cũ đã bị hủy (A1, UC-36 A5d).
    - Tệp đính kèm minh chứng (tùy chọn) kiểm tra đúng theo `AttachmentRules` (`backend/src/Qtkd.Api/Attachments/AttachmentStorage.cs`): tối đa `10` tệp (`MaxFilesPerUpload = 10`), mỗi tệp `1 byte` đến `10 MB` (`MaxFileSizeBytes = 10 MB`), định dạng `.pdf`, `.doc`, `.docx`, `.xls`, `.xlsx`, `.png`, `.jpg`, `.jpeg` (A2).
  - **Lưu phản hồi thành bản ghi riêng, Ảnh hưởng tới Xác nhận/Ký & Bảo vệ bất biến (PB-55, PAY-05, ADR 0003, ADR 0014, ADR 0015)**:
    - Phản hồi được lưu trong bảng `customer_requests` với `RequestType = 'DocumentFeedback'`, `RelatedEntityType`, `RelatedEntityId`, `CustomerAccountId`, `CustomerId`, `Reason` (loại phản hồi/mục cần sửa), `Content`, `Attachments` (JSONB), `Status = 'Submitted'`, và mã tiếp nhận duy nhất `YC-YYYY-NNNN` (dùng chung chuỗi mã với [UC-51](uc-51-submit-service-registration.md) và [UC-56](uc-56-request-contract-change.md)).
    - **Với Hợp đồng / Phụ lục đang chờ xác nhận trước khi ký (`CustomerConfirmationStatus = 'PendingConfirmation'`)**: tuyệt đối **không** sửa nội dung (`ContentVersion` giữ nguyên) và **không** đổi trạng thái phê duyệt nội bộ (`ContractStatus` giữ nguyên `Approved`/`Active` theo ADR 0003 & PB-55); chỉ chuyển trạng thái phối hợp riêng `CustomerConfirmationStatus = 'FeedbackSubmitted'` và tăng concurrency token `Contract.Version = Version + 1`. Nhờ vậy hồ sơ rời trạng thái chờ xác nhận và [UC-53](uc-53-confirm-document.md) **chặn không cho xác nhận** nội dung vừa báo sai cho tới khi Nhân viên Kinh doanh giải quyết (lập Phụ lục mới theo UC-25 hoặc giải đáp và gửi lại yêu cầu xác nhận).
    - **Với Hồ sơ đã duyệt đang ở lượt Khách hàng ký (`Contract`/`Addendum` hoặc `PaymentSheet` trạng thái `Approved` có `esign_sessions.Status = 'InProgress'`)**: tuyệt đối **không** sửa nội dung và **không** đổi `ContractStatus` hay `PaymentSheet.Status` (không đưa `PaymentSheet` về `CustomerDisputed` theo PB-55 & PAY-05); chỉ lưu bản ghi `customer_requests` gắn với hồ sơ, báo Người phụ trách kiểm tra và hướng dẫn Khách hàng dùng [UC-61](uc-61-customer-decline-request-resend.md) nếu muốn từ chối/dừng phiên ký hiện tại.
    - **Với Hồ sơ chưa duyệt đang ở bước đối soát chờ Khách hàng**: `ProductionPeriod` (`PendingCustomerReconciliation` khớp `StatementVersion`) chuyển `ReconciliationStatus = 'Disputed'` kèm ghi `ReconciliationLog` (khớp [UC-36](uc-36-reconcile-production-volume.md) A5a); `PaymentSheet` (`Status = 'WaitingCustomer'`) chuyển `Status = 'CustomerDisputed'`, `ReconciliationStatus = 'Disputed'`, tăng `Version = Version + 1` (khớp UC-40 A9 và `PaymentSheet.cs`).
  - **Chống double submit, Nhật ký & Outbox (ADR 0005, APR-07, mục 5.5)**:
    - Gửi phản hồi kèm header `Idempotency-Key` (UUID) theo mẫu `PriceListsController.cs`: ràng buộc `UNIQUE (CustomerAccountId, IdempotencyKey)` kèm `RequestHash = SHA256(ActionType = 'SubmitDocumentFeedback', DocumentType, DocumentId, feedbackType, targetSection?, content, expectedVersion, contentVersion?, fileHashes)`; trùng khóa nhưng khác `RequestHash` (khác nội dung, tệp, hồ sơ hoặc thao tác) thì trả `409 Conflict`. Lưu `customer_requests` + `system_audit_logs` (`Action = 'SubmitDocumentFeedback'`) + `notifications`/`outbox_events` trong cùng transaction. Nếu rollback thì gọi `IAttachmentStorage.Delete(storagePath)` cho từng tệp đã ghi.
  - **Tra cứu lịch sử phản hồi độc lập trạng thái chờ xử lý (Hậu điều kiện UC-54)**:
    - Sau khi gửi phản hồi, Hồ sơ có thể rời danh sách chờ xử lý (`Disputed`, `CustomerDisputed`, `FeedbackSubmitted`). Vì vậy lịch sử phản hồi dùng endpoint riêng `/api/v1/customer-portal/feedbacks` lọc theo `customer_requests.customer_id = @customerId` mà **không** phụ thuộc vào việc Hồ sơ gốc còn ở trạng thái chờ xử lý hay không.
- **Đặc tả**: [UC-54 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [UC-52](uc-52-view-customer-pending-documents.md), [UC-36](uc-36-reconcile-production-volume.md), [UC-56](uc-56-request-contract-change.md), [UC-61](uc-61-customer-decline-request-resend.md), [ADR 0003](../adr/0003-gop-submitted-va-under-review.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md), [ADR 0018 (đề xuất)](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), PB-55 (#153), PAY-05.

---

## 1. Gửi phản hồi / đề nghị chỉnh sửa hồ sơ kèm Tệp đính kèm (Luồng chính bước 1–8 & Ngoại lệ A1, A2, A3)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant Guard as Auth & Portal Guard
    participant API as Customer Portal API
    participant Storage as Lưu trữ tệp (IAttachmentStorage)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Outbox / Notification Worker
    actor Dept as Bộ phận phụ trách (KD / KT / KT-TC)
    end

    KH->>UI: 1. Mở Hồ sơ cần phản hồi từ danh sách chờ xử lý («include» UC-52)
    UI-->>KH: 2. Hiển thị nội dung Hồ sơ (kèm phiên bản hiện hành) và biểu mẫu "Phản hồi / Đề nghị chỉnh sửa"

    KH->>UI: 3-4. Chọn loại phản hồi, nhập nội dung/phần cần giải thích hoặc chỉnh sửa,<br/>đính kèm chứng từ (nếu cần)
    KH->>UI: 5. Nhấn "Gửi phản hồi" (UI khóa nút gửi chống double submit)
    UI->>API: POST /api/v1/customer-portal/pending-documents/{documentType}/{id}/feedback<br/>Headers: Authorization Bearer, Idempotency-Key<br/>Body (multipart/form-data): {feedbackType, targetSection?, content, expectedVersion, contentVersion?, files[]}

    API->>Guard: Kiểm tra phiên CustomerPortal và ICurrentCustomer
    alt Chưa đăng nhập / phiên hết hạn / token nội bộ hoặc chưa liên kết Khách hàng
        Guard-->>UI: 401 Unauthorized hoặc 403 Forbidden (customer_portal.not_linked)
        UI-->>KH: Yêu cầu đăng nhập lại hoặc thông báo tài khoản chưa liên kết
    else Phiên hợp lệ (@customerId, @customerAccountId, @email)
        Guard->>API: Cho qua
        activate API

        API->>API: 6a. Kiểm tra loại phản hồi, nội dung, expectedVersion bắt buộc (cùng contentVersion với HĐ/Phụ lục)<br/>và kiểm tra files[] theo AttachmentRules (tối đa 10 tệp, 10 MB/tệp, .pdf/.doc/.docx/.xls/.xlsx/.png/.jpg/.jpeg)

        alt Thiếu loại phản hồi, thiếu expectedVersion hoặc nội dung chưa rõ / rỗng (Luồng phụ A1)
            API-->>UI: 400 Bad Request (Chi tiết lỗi theo từng trường)
            UI-->>KH: Đánh dấu trường thiếu, giữ nguyên dữ liệu đã nhập để bổ sung (quay lại bước 3)
        else Tệp đính kèm sai định dạng hoặc vượt giới hạn theo AttachmentRules (Luồng phụ A2)
            API-->>UI: 400 Bad Request ("Tối đa 10 tệp, mỗi tệp 1 byte đến 10 MB, đúng định dạng cho phép")
            UI-->>KH: Thông báo lỗi Tệp đính kèm và yêu cầu thay tệp khác (quay lại bước 4)
        else Dữ liệu đầu vào và tệp hợp lệ
            API->>DB: 6b. Kiểm tra khóa chống gửi trùng (@customerAccountId, @idempotencyKey) & RequestHash,<br/>đồng thời xác minh Hồ sơ thuộc @customerId (ProductionPeriod JOIN contracts), khớp whitelist chờ KH xử lý của UC-52<br/>(HĐ/Phụ lục: PendingConfirmation hoặc esign_sessions InProgress lượt KH — Sản lượng: PendingCustomerReconciliation — BTT: WaitingCustomer hoặc Approved + esign_sessions InProgress lượt KH)<br/>và khớp đúng expectedVersion (StatementVersion với Sản lượng, Version + ContentVersion với HĐ/Phụ lục, Version với BTT)
            DB-->>API: Kết quả Idempotency-Key (nếu trùng) hoặc trạng thái & phiên bản hiện tại của Hồ sơ (hoặc null)

            alt Trùng (CustomerAccountId, IdempotencyKey) nhưng khác RequestHash (payload, tệp, hồ sơ hoặc thao tác khác)
                API-->>UI: 409 Conflict ("Idempotency-Key đã được dùng cho yêu cầu khác")
                UI-->>KH: Thông báo xung đột yêu cầu, không lưu phản hồi
            else Yêu cầu lặp lại với (CustomerAccountId, IdempotencyKey) đã xử lý thành công và khớp RequestHash
                API-->>UI: 201 Created / 200 OK (trả lại requestCode & kết quả đã lưu, không tạo bản ghi trùng)
                UI-->>KH: Hiển thị mã tiếp nhận (YC-YYYY-NNNN) và trạng thái tiếp nhận
            else Hồ sơ không thuộc @customerId, ngoài whitelist chờ KH xử lý (kể cả PendingApproval / PendingReconciliation / PendingReReconciliation)<br/>hoặc lệch phiên bản / bản kê sản lượng cũ đã bị hủy (Luồng phụ A3, UC-36 A5d)
                API-->>UI: 409 Conflict / 404 Not Found ("Hồ sơ không còn chờ phản hồi hoặc phiên bản/bản kê đã hết hiệu lực")
                UI-->>KH: Thông báo trạng thái hiện tại, không lưu phản hồi, kết thúc Use Case
            else Hồ sơ hợp lệ và khớp phiên bản
                opt Khách hàng có đính kèm chứng từ
                    API->>Storage: SaveAsync(attachmentId, file) cho từng tệp minh chứng
                    Storage-->>API: Danh sách StoredAttachment (id, fileName, contentType, sizeBytes, checksumSha256, storagePath)
                end

                rect rgb(240, 248, 255)
                    Note over API,DB: 7. Transaction nguyên tử (ADR 0005): Khóa UNIQUE (CustomerAccountId, IdempotencyKey) + Cấp mã + Lưu phản hồi riêng + Bảo vệ bất biến + Nhật ký + Outbox
                    API->>DB: Ghi nhận Idempotency-Key theo UNIQUE (CustomerAccountId, IdempotencyKey) kèm RequestHash
                    API->>DB: Khóa chuỗi mã (advisory lock dùng chung với UC-51/UC-56), sinh RequestCode (YC-YYYY-NNNN)
                    API->>DB: INSERT INTO customer_requests<br/>(RequestCode, RequestType='DocumentFeedback', CustomerAccountId=@customerAccountId,<br/>CustomerId=@customerId, RelatedEntityType=@documentType, RelatedEntityId=@id,<br/>Reason=feedbackType/targetSection, Content=content, Attachments=attachmentsJson, Status='Submitted')

                    alt Hợp đồng / Phụ lục đang chờ KH xác nhận trước khi ký (CustomerConfirmationStatus = 'PendingConfirmation')
                        API->>DB: UPDATE contracts SET customer_confirmation_status = 'FeedbackSubmitted', version = version + 1<br/>WHERE id = @id AND customer_id = @customerId AND status IN ('Approved','Active')<br/>AND customer_confirmation_status = 'PendingConfirmation' AND version = @expectedVersion AND content_version = @contentVersion<br/>(Giữ nguyên ContractStatus và ContentVersion theo PB-55 & ADR 0003, chặn UC-53 xác nhận khi phản hồi chưa xử lý)
                    else Hồ sơ đã duyệt đang ở lượt Khách hàng ký (Contract/Addendum hoặc PaymentSheet Approved có esign_sessions InProgress)
                        Note over API,DB: PB-55, PAY-05 & ADR 0015: KHÔNG sửa nội dung và KHÔNG đổi ContractStatus / PaymentSheet.Status.<br/>Chỉ lưu bản ghi phản hồi riêng và báo Người phụ trách (khách muốn dừng/từ chối phiên ký thì dùng UC-61).
                    else Kỳ sản lượng đang chờ đối soát (ProductionPeriod.ReconciliationStatus = 'PendingCustomerReconciliation')
                        API->>DB: SELECT ... FROM production_periods JOIN contracts ON contract_id = contracts.id<br/>WHERE production_periods.id = @id AND contracts.customer_id = @customerId FOR UPDATE
                        API->>DB: UPDATE production_periods SET reconciliation_status = 'Disputed',<br/>reconciliation_log = append({action:'Disputed', requestCode, statementVersion:@expectedVersion, by:@customerAccountId, at:UTC_NOW})<br/>WHERE id = @id AND reconciliation_status = 'PendingCustomerReconciliation' AND statement_version = @expectedVersion (UC-36 A5a, A5d)
                    else Bảng thanh toán đang ở bước đối soát chờ KH (PaymentSheet.Status = 'WaitingCustomer', trước trình duyệt)
                        API->>DB: UPDATE payment_sheets SET status = 'CustomerDisputed', reconciliation_status = 'Disputed',<br/>version = version + 1 WHERE id = @id AND customer_id = @customerId<br/>AND status = 'WaitingCustomer' AND version = @expectedVersion (UC-40 A9)
                    end

                    API->>DB: INSERT INTO system_audit_logs (bản ghi thủ công để AuditLogInterceptor không sinh trùng):<br/>Action = 'SubmitDocumentFeedback', CustomerAccountId = @customerAccountId,<br/>EntityType = 'CustomerRequest', EntityId = @requestId, ChangesJson = {After}
                    API->>DB: INSERT INTO notifications / outbox_events tới bộ phận phụ trách tương ứng<br/>(HĐ/Phụ lục -> NV Kinh doanh Contract.CreatedBy, Sản lượng -> phòng Khai thác, BTT -> NV Kế toán PaymentSheet.CreatedBy)
                    DB-->>API: Commit
                end

                alt Xung đột ghi đồng thời (0 dòng cập nhật / lệch StatementVersion hoặc Version) hoặc lỗi CSDL
                    DB-->>API: Rollback toàn bộ transaction
                    opt Đã ghi tệp lên IAttachmentStorage ở bước trên
                        API->>Storage: Delete(storagePath) cho từng tệp đã lưu (dọn tệp rác khi rollback)
                    end
                    API-->>UI: 409 Conflict / 500 Internal Server Error ("Hồ sơ vừa đổi trạng thái hoặc phiên bản, vui lòng tải lại")
                    UI-->>KH: Thông báo không lưu được phản hồi và yêu cầu tải lại hồ sơ
                else Commit thành công
                    API-->>UI: 201 Created {id, requestCode, status: 'Submitted', createdAt, attachments[]}
                    UI-->>KH: 8. Hiển thị thông báo gửi phản hồi thành công kèm Mã tiếp nhận (YC-YYYY-NNNN),<br/>trạng thái "Đã tiếp nhận — Chờ bộ phận phụ trách xử lý" và lối tắt mở "Lịch sử phản hồi"

                    par Thông báo bất đồng bộ tới Bộ phận phụ trách (APR-07)
                        Worker->>DB: Đọc sự kiện DocumentFeedbackSubmitted từ outbox_events
                        Worker-->>Dept: Gửi thông báo kèm Mã tiếp nhận (YC-YYYY-NNNN) và liên kết tới Hồ sơ
                        Worker->>DB: Cập nhật outbox_events.status = 'Processed'
                    end
                end
            end
        end
        deactivate API
    end
```

---

## 2. Tra cứu lịch sử phản hồi và trạng thái tiếp nhận (độc lập trạng thái chờ xử lý — Hậu điều kiện UC-54 & PB-55)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Storage as Lưu trữ tệp (IAttachmentStorage)
    end

    KH->>UI: Mở mục "Lịch sử phản hồi" trên menu Cổng khách hàng (hoặc từ liên kết sau khi gửi phản hồi)
    UI->>API: GET /api/v1/customer-portal/feedbacks?documentType=&documentId=&status=<br/>(kèm Bearer Access Token, không phụ thuộc Hồ sơ gốc còn ở trạng thái chờ xử lý)
    activate API

    API->>DB: Truy vấn chỉ đọc (AsNoTracking):<br/>SELECT id, request_code, related_entity_type, related_entity_id, reason, content, attachments, status, created_at, updated_at<br/>FROM customer_requests<br/>WHERE customer_id = @customerId AND request_type = 'DocumentFeedback'<br/>ORDER BY created_at DESC
    DB-->>API: Danh sách bản ghi phản hồi của Khách hàng (kể cả khi Hồ sơ đã sang Disputed / CustomerDisputed / FeedbackSubmitted)
    API-->>UI: 200 OK {items: [{id, requestCode, documentType, documentId, documentCode, feedbackType, content, attachments[], status, createdAt}]}
    UI-->>KH: Hiển thị danh sách phản hồi đã gửi, Mã tiếp nhận (YC-YYYY-NNNN), Hồ sơ liên quan và trạng thái xử lý hiện tại

    opt Khách hàng mở chi tiết phản hồi hoặc tải Tệp đính kèm minh chứng đã gửi
        KH->>UI: Chọn một phản hồi hoặc chọn tải Tệp minh chứng
        UI->>API: GET /api/v1/customer-portal/feedbacks/{requestId}/attachments/{attachmentId}
        API->>DB: Xác minh customer_requests.id = @requestId thuộc @customerId, request_type = 'DocumentFeedback'<br/>và attachmentId tồn tại trong attachments (JSONB) của phản hồi này
        DB-->>API: Metadata tệp (storagePath, fileName, contentType) hoặc null
        alt Phản hồi không thuộc @customerId hoặc attachmentId không hợp lệ
            API-->>UI: 404 Not Found ("Tệp minh chứng không khả dụng")
            UI-->>KH: Thông báo không thể mở Tệp minh chứng
        else Metadata hợp lệ
            API->>Storage: OpenRead(storagePath)
            alt IAttachmentStorage.OpenRead trả null
                Storage-->>API: null
                API-->>UI: 404 Not Found ("Tệp minh chứng không khả dụng")
                UI-->>KH: Thông báo không thể mở Tệp minh chứng
            else Mở luồng đọc tệp thành công
                Storage-->>API: Stream nội dung tệp
                API-->>UI: 200 OK (stream nội dung tệp kèm Content-Type)
                UI-->>KH: Mở xem trước hoặc tải xuống Tệp minh chứng
            end
        end
    end
    deactivate API
```

## Ghi chú đối chiếu đặc tả

- **Phân biệt UC-54, UC-56 và UC-61**:
  - **UC-54** xử lý phản hồi / đề nghị chỉnh sửa trên Hồ sơ đang chờ Khách hàng xử lý (khớp whitelist [UC-52](uc-52-view-customer-pending-documents.md)), lưu ở `customer_requests` với `RequestType = 'DocumentFeedback'`.
  - [UC-56](uc-56-request-contract-change.md) xử lý riêng yêu cầu thay đổi điều khoản Hợp đồng Đã duyệt/Hiệu lực không ở trạng thái chờ xử lý để Kinh doanh lập Phụ lục (`RequestType = 'ContractChange'`).
  - [UC-61](uc-61-customer-decline-request-resend.md) xử lý việc Khách hàng từ chối ký / đề nghị gửi lại Phiên ký điện tử đang diễn ra (chuyển Phiên ký sang `Hủy ký` mà vẫn giữ kết quả phê duyệt nội bộ theo ADR 0015).
- **Đồng bộ API với UC-36 và đối chiếu `AttachmentRules` / `IAttachmentStorage`**:
  - Nhánh Kỳ sản lượng trong [UC-36](uc-36-reconcile-production-volume.md) đã được đồng bộ cùng PR này sang endpoint `POST /api/v1/customer-portal/pending-documents/ProductionPeriod/{periodId}/feedback`, bắt buộc truyền `expectedVersion = StatementVersion` để chặn phản hồi trên bản kê cũ đã hủy (UC-36 A5d).
  - Ràng buộc định dạng và dung lượng tệp đính kèm tham chiếu trực tiếp `AttachmentRules` (`Attachments/AttachmentStorage.cs`: tối đa 10 tệp, 10 MB/tệp, `.pdf`, `.doc`, `.docx`, `.xls`, `.xlsx`, `.png`, `.jpg`, `.jpeg`); dọn tệp khi rollback dùng `IAttachmentStorage.Delete(storagePath)` và đọc tệp dùng `IAttachmentStorage.OpenRead(storagePath)` trả `null` khi không tồn tại.
- **Đối chiếu trạng thái `PaymentSheet` và bảo vệ bất biến (UC-40, PB-55, PAY-05, ADR 0018)**:
  - Chuyển `PaymentSheet.Status` sang `CustomerDisputed` **chỉ** xảy ra khi Bảng thanh toán đang ở bước đối soát trước trình duyệt (`WaitingCustomer`, UC-40 A9). Khi Bảng thanh toán đã `Approved` và đang ở lượt Khách hàng ký (`esign_sessions.Status = 'InProgress'`), phản hồi chỉ lưu bản ghi riêng trong `customer_requests` và giữ nguyên `PaymentSheet.Status` (PB-55, PAY-05). Các trạng thái `PendingApproval`, `CustomerAgreed`, `CustomerDisputed`, `SigningComplete`, `Published`, `Expired` bị chặn ngay từ bước whitelist (A3).
  - Người phụ trách Bảng thanh toán nhận thông báo là `PaymentSheet.CreatedBy` theo [ADR 0018 (đề xuất)](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md).
- **Bổ sung schema khi triển khai (ADR 0002)**:
  - Bảng/cột lưu `Idempotency-Key` (`UNIQUE (CustomerAccountId, IdempotencyKey)` kèm `RequestHash`) và cột `CustomerConfirmationStatus` trên Hợp đồng/Phụ lục đã được ghi nhận vào [docs/deferred.md](../deferred.md) để bổ sung qua EF Core migration khi triển khai TASK-70 / TASK-86.
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-55 (#153), UC-54 & PAY-05**:
  1. Chỉ cho phép phản hồi Hồ sơ thuộc Khách hàng đang đăng nhập khớp whitelist đang chờ Khách hàng xử lý và đúng phiên bản/bản kê hiện hành; từ chối khi hồ sơ ngoài whitelist, đã thu hồi hoặc bản kê đã hủy (A3, UC-36 A5d).
  2. Bắt buộc nhập loại phản hồi, nội dung/lý do và `expectedVersion` (A1); hỗ trợ đính kèm minh chứng kiểm tra đúng `AttachmentRules` (A2).
  3. Phản hồi được lưu thành bản ghi riêng (`customer_requests`, mã `YC-YYYY-NNNN`), bộ phận phụ trách nhận thông báo và Khách hàng luôn tra cứu được trạng thái tiếp nhận qua `/api/v1/customer-portal/feedbacks` kể cả sau khi Hồ sơ rời danh sách chờ xử lý.
  4. Tuyệt đối không chỉnh sửa trực tiếp nội dung hoặc thay đổi trạng thái phê duyệt/hiệu lực của Hồ sơ đã được duyệt hoặc đã ký; đồng thời chặn xác nhận lại Hợp đồng/Phụ lục khi phản hồi chưa được xử lý (`FeedbackSubmitted`).
