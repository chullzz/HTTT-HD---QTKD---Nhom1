# [UC-53] Xác nhận hồ sơ (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Quan hệ**: `«include»` [UC-52 Xem hồ sơ chờ khách hàng xử lý](uc-52-view-customer-pending-documents.md)
- **Mục tiêu**: Cho phép Khách hàng kiểm tra nội dung, Tệp đính kèm thuộc phạm vi Khách hàng và xác nhận đúng phiên bản của các Hồ sơ đang chờ xác nhận (**Hợp đồng**, **Phụ lục**, **Kỳ sản lượng**, **Bảng thanh toán**); hệ thống lưu vết người xác nhận, thời điểm, phiên bản và kết quả, đồng thời chuyển sang bước xử lý tiếp theo và thông báo cho bộ phận phụ trách tương ứng (PB-54, PAY-02).
- **Ràng buộc chính**:
  - **Xác thực & Cô lập dữ liệu (ADR 0010, PB-54)**:
    - Dùng scheme `CustomerPortal` và `ICurrentCustomer`. Chưa đăng nhập/phiên hết hạn → `401 Unauthorized`; tài khoản chưa liên kết Khách hàng → `403 Forbidden (customer_portal.not_linked)`.
    - Chỉ cho phép xác nhận Hồ sơ thuộc `@customerId` và đang ở đúng trạng thái chờ Khách hàng xác nhận (whitelist khớp [UC-52](uc-52-view-customer-pending-documents.md)):
      - **Hợp đồng / Phụ lục**: `Status IN ('Approved', 'Active')` và `CustomerConfirmationStatus = 'PendingConfirmation'` (do Nhân viên Kinh doanh phụ trách `Contract.CreatedBy` gửi xác nhận sang Cổng khách hàng sau khi duyệt nội bộ). Nếu đã có phản hồi mở từ [UC-54](uc-54-submit-document-feedback.md) (`CustomerConfirmationStatus = 'FeedbackSubmitted'`), từ chối xác nhận với `409 Conflict` cho tới khi Nhân viên Kinh doanh xử lý phản hồi và gửi lại yêu cầu xác nhận (hoặc lập Phụ lục mới theo UC-25).
      - **Kỳ sản lượng**: `ReconciliationStatus = 'PendingCustomerReconciliation'` và khớp `StatementVersion` hiện hành (khớp [UC-36](uc-36-reconcile-production-volume.md)).
      - **Bảng thanh toán**: `Status = 'WaitingCustomer'` (khớp UC-40).
  - **Kiểm tra phiên bản & Chống double submit (UC-53 bước 5, A3, mục 5.5)**:
    - Yêu cầu xác nhận bắt buộc mang `expectedVersion` (cột chống sửa đè `Contract.Version` / `PaymentSheet.Version`, hoặc `StatementVersion` đối với `ProductionPeriod`), kèm `contentVersion` (bắt buộc với Hợp đồng/Phụ lục) và header `Idempotency-Key` (UUID).
    - Theo `CONTEXT.md` và `ContractModelConfiguration.cs`, `Contract.Version` là EF Core concurrency token (`IsConcurrencyToken()`), tăng `+ 1` cả khi đổi trạng thái/xác nhận để chống sửa đè đồng thời; còn `Contract.ContentVersion` chỉ tăng khi sửa nội dung nên **giữ nguyên** khi Khách hàng xác nhận.
    - `Idempotency-Key` áp dụng theo mẫu `PriceListsController.cs`: ràng buộc duy nhất `UNIQUE (CustomerAccountId, IdempotencyKey)` trong CSDL kèm `RequestHash = SHA256(ActionType = 'ConfirmDocument', DocumentType, DocumentId, expectedVersion, contentVersion?, note?)`. Nếu trùng `(CustomerAccountId, IdempotencyKey)` và khớp `RequestHash` thì replay kết quả `200 OK` đã lưu; nếu trùng khóa nhưng khác `RequestHash` (khác payload/phiên bản, hoặc tái sử dụng cùng khóa cho hồ sơ/thao tác khác) thì từ chối `409 Conflict` để chống replay sai kết quả.
    - Nếu Hồ sơ đã đổi phiên bản, bản kê sản lượng cũ đã bị hủy do chỉnh sửa (UC-33/34/46), đang có phản hồi mở (`FeedbackSubmitted`), đã thu hồi hoặc không còn chờ xác nhận → từ chối bằng `409 Conflict`, giữ nguyên dữ liệu và yêu cầu tải lại phiên bản mới (A3).
  - **Xử lý theo 4 loại Hồ sơ trong cùng giao dịch nguyên tử (UC-53 bước 7, ADR 0005)**:
    - **Hợp đồng / Phụ lục** (`Contract` / `Addendum`, bảng `contracts` theo ADR 0014): chuyển `CustomerConfirmationStatus` từ `PendingConfirmation` sang `Confirmed`, lưu người xác nhận, thời điểm, `ContentVersion` đã xác nhận, tăng `Contract.Version = Version + 1` và **giữ nguyên** `Contract.ContentVersion` cùng trạng thái phê duyệt nội bộ (`Approved`/`Active`, ADR 0003 & ADR 0013); thông báo Nhân viên Kinh doanh phụ trách (`Contract.CreatedBy`) để khởi tạo Phiên ký điện tử theo [UC-16](uc-16-send-for-electronic-signing.md).
    - **Kỳ sản lượng** (`ProductionPeriod`): cập nhật `ReconciliationStatus = 'Agreed'`, bổ sung `ReconciliationLog` (khớp [UC-36](uc-36-reconcile-production-volume.md)); nếu kỳ chưa khóa thì đánh dấu đủ căn cứ để Trưởng phòng Khai thác Khóa kỳ ([UC-37](uc-37-lock-production-period.md), PB-38, PAY-02); nếu kỳ đã khóa (đối soát lại sau [UC-46](uc-46-adjust-locked-production-volume.md)) thì thông báo Nhân viên Kế toán lập Bảng thanh toán ([UC-38](uc-38-create-payment-sheet.md)).
    - **Bảng thanh toán** (`PaymentSheet`): cập nhật `Status = 'CustomerAgreed'`, `ReconciliationStatus = 'Agreed'`, tăng `Version = Version + 1` (khớp UC-40 và `PaymentSheet.cs`), thông báo Nhân viên Kế toán phụ trách (`PaymentSheet.CreatedBy` theo [ADR 0018 (đề xuất)](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md)) để trình duyệt Ban Giám đốc (UC-64).
  - **Nhật ký thao tác & Thông báo tin cậy (ADR 0005, APR-07)**:
    - Ghi `system_audit_logs` (`Action = 'ConfirmDocument'`, `CustomerAccountId`, phiên bản, kết quả) và chèn `notifications`/`outbox_events` trong cùng transaction. Lỗi gửi thông báo/email bất đồng bộ không làm hỏng kết quả xác nhận đã lưu.
- **Đặc tả**: [UC-53 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [UC-52](uc-52-view-customer-pending-documents.md), [UC-36](uc-36-reconcile-production-volume.md), [UC-37](uc-37-lock-production-period.md), [UC-16](uc-16-send-for-electronic-signing.md), [ADR 0003](../adr/0003-gop-submitted-va-under-review.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), [ADR 0013](../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0018 (đề xuất)](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), PB-54 (#152), PAY-02.

---

## 1. Kiểm tra nội dung, điều kiện xác nhận và các nhánh ngoại lệ (Luồng chính bước 1–5 & Ngoại lệ A1, A2, A3)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant Guard as Auth & Portal Guard
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KH->>UI: 1. Mở Hồ sơ cần xác nhận từ danh sách Hồ sơ chờ xử lý («include» UC-52)
    UI->>API: GET /api/v1/customer-portal/pending-documents/{documentType}/{id}
    API->>DB: Truy vấn chỉ đọc (AsNoTracking) nội dung, Tệp đính kèm phạm vi Khách hàng và phiên bản hiện hành
    DB-->>API: Chi tiết Hồ sơ (expectedVersion, contentVersion?, status, attachments[])
    API-->>UI: 200 OK
    UI-->>KH: 2. Hiển thị loại Hồ sơ, nội dung chi tiết, Tệp đính kèm được phép xem và phiên bản hiện hành

    KH->>UI: 3. Kiểm tra nội dung Hồ sơ và Tệp đính kèm

    alt Khách hàng phát hiện thông tin chưa đúng (Luồng phụ A1)
        KH->>UI: Không xác nhận, chọn "Phản hồi / Đề nghị chỉnh sửa"
        UI-->>KH: Chuyển sang luồng [UC-54] Phản hồi / đề nghị chỉnh sửa hồ sơ, kết thúc UC-53
    else Khách hàng chọn "Xác nhận" nhưng nhấn "Hủy" ở hộp thoại xác nhận lại (Luồng phụ A2)
        KH->>UI: Nhấn "Xác nhận" -> Chọn "Hủy" trên hộp thoại xác nhận
        UI-->>KH: Đóng hộp thoại, giữ nguyên trạng thái Hồ sơ (không gọi API ghi), kết thúc UC-53
    else Khách hàng chọn "Xác nhận" và xác nhận lại thao tác (Bước 4)
        KH->>UI: 4. Xác nhận thao tác (UI khóa nút gửi chống bấm đúp)
        UI->>API: POST /api/v1/customer-portal/pending-documents/{documentType}/{id}/confirm<br/>Headers: Authorization Bearer, Idempotency-Key<br/>Body: {expectedVersion, contentVersion?, note?}
        API->>Guard: Kiểm tra phiên CustomerPortal và ICurrentCustomer

        alt Chưa đăng nhập / phiên hết hạn / token nội bộ hoặc chưa liên kết Khách hàng
            Guard-->>UI: 401 Unauthorized hoặc 403 Forbidden (customer_portal.not_linked)
            UI-->>KH: Yêu cầu đăng nhập lại hoặc thông báo tài khoản chưa liên kết
        else Phiên hợp lệ (@customerId, @customerAccountId)
            Guard->>API: Cho qua
            activate API

            API->>DB: Kiểm tra khóa chống gửi trùng theo (@customerAccountId, @idempotencyKey)<br/>và đối chiếu RequestHash = SHA256(ConfirmDocument, @documentType, @id, expectedVersion, contentVersion?, note?)
            DB-->>API: Bản ghi đã lưu (nếu trùng) hoặc null

            alt Trùng (CustomerAccountId, IdempotencyKey) nhưng khác RequestHash (payload, phiên bản, hồ sơ hoặc thao tác khác)
                API-->>UI: 409 Conflict ("Idempotency-Key đã được dùng cho yêu cầu khác")
                UI-->>KH: Thông báo xung đột yêu cầu, không ghi nhận xác nhận
            else Yêu cầu lặp lại với (CustomerAccountId, IdempotencyKey) đã xử lý thành công và khớp RequestHash
                API-->>UI: 200 OK (replay kết quả đã lưu: {documentType, documentId, confirmedVersion, confirmedAt, result: 'Confirmed', nextStep})
                UI-->>KH: Hiển thị lại kết quả xác nhận thành công trước đó (không ghi trùng)
            else Idempotency-Key mới
                API->>DB: 5. Đọc Hồ sơ theo id = @id (với ProductionPeriod phải JOIN contracts ON contract_id = contracts.id)<br/>kiểm tra customer_id = @customerId, khớp whitelist trạng thái chờ KH xác nhận<br/>(HĐ/Phụ lục: CustomerConfirmationStatus = 'PendingConfirmation', Sản lượng: PendingCustomerReconciliation, BTT: WaitingCustomer)<br/>và khớp expectedVersion (cùng contentVersion với Hợp đồng/Phụ lục)
                DB-->>API: Trạng thái & phiên bản hiện hành của Hồ sơ (hoặc null)

                alt Hồ sơ không thuộc @customerId, đang có phản hồi mở (FeedbackSubmitted), đã thu hồi, không còn chờ xác nhận<br/>hoặc phiên bản đã thay đổi (lệch expectedVersion / bản kê cũ bị hủy) (Luồng phụ A3)
                    API-->>UI: 409 Conflict / 404 Not Found ("Hồ sơ đã thay đổi phiên bản, đang có phản hồi hoặc không còn chờ xác nhận")
                    UI-->>KH: Thông báo từ chối xác nhận (giữ nguyên dữ liệu) và yêu cầu tải lại phiên bản mới (quay lại bước 2)
                else Điều kiện hợp lệ, khớp phiên bản
                    Note over API,DB: Chuyển sang Sơ đồ 2 để ghi nhận xác nhận kèm UNIQUE (CustomerAccountId, IdempotencyKey) trong 1 transaction (bước 6–8)
                end
            end
            deactivate API
        end
    end
```

---

## 2. Ghi nhận xác nhận và xử lý kết quả theo từng loại Hồ sơ (Luồng chính bước 6–8)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Outbox / Notification Worker
    actor Dept as Bộ phận phụ trách (KD / KT / KT-TC)
    end

    activate API
    rect rgb(240, 248, 255)
        Note over API,DB: Transaction nguyên tử (ADR 0005): Khóa UNIQUE (CustomerAccountId, IdempotencyKey) + Lưu xác nhận + Cập nhật Hồ sơ + Nhật ký + Outbox
        API->>DB: Kiểm tra / chèn khóa theo UNIQUE (CustomerAccountId, IdempotencyKey) kèm RequestHash

        alt Yêu cầu lặp lại (race đồng thời vừa commit) khớp RequestHash
            DB-->>API: Bản ghi kết quả đã lưu trước đó
        else Yêu cầu mới
            API->>DB: 6. Ghi nhận kết quả xác nhận:<br/>ConfirmedBy = @customerAccountId, ConfirmedAt = UTC_NOW,<br/>ConfirmedVersion = @contentVersion hoặc @expectedVersion, Result = 'Confirmed'

            alt 7a. Hợp đồng hoặc Phụ lục (Contract / Addendum — bảng contracts, ADR 0014)
                API->>DB: UPDATE contracts SET customer_confirmation_status = 'Confirmed', confirmed_by = @customerAccountId,<br/>confirmed_at = UTC_NOW, confirmed_version = @contentVersion, version = version + 1 (giữ nguyên content_version)<br/>WHERE id = @id AND customer_id = @customerId AND status IN ('Approved','Active')<br/>AND customer_confirmation_status = 'PendingConfirmation' AND version = @expectedVersion AND content_version = @contentVersion<br/>(giữ nguyên trạng thái phê duyệt nội bộ theo ADR 0003)
                API->>DB: INSERT notifications / outbox_events tới Nhân viên Kinh doanh phụ trách (Contract.CreatedBy)<br/>("KH đã xác nhận nội dung — sẵn sàng gửi ký điện tử theo UC-16")
            else 7b. Kỳ sản lượng (ProductionPeriod — PB-38, PAY-02, UC-36)
                API->>DB: SELECT ... FROM production_periods JOIN contracts ON contract_id = contracts.id<br/>WHERE production_periods.id = @id AND contracts.customer_id = @customerId FOR UPDATE<br/>(Xác minh reconciliation_status = 'PendingCustomerReconciliation' và khớp StatementVersion = @expectedVersion)
                API->>DB: UPDATE production_periods<br/>SET reconciliation_status = 'Agreed',<br/>reconciliation_log = append({action:'Confirmed', by:@customerAccountId, statementVersion:@expectedVersion, at:UTC_NOW})<br/>WHERE id = @id AND reconciliation_status = 'PendingCustomerReconciliation' AND statement_version = @expectedVersion
                alt Kỳ chưa khóa (IsLocked = false)
                    API->>DB: INSERT notifications / outbox_events tới NV Khai thác & TP Khai thác<br/>("KH đã đồng ý sản lượng — đủ điều kiện Khóa kỳ theo UC-37")
                else Kỳ đã khóa, đối soát lại sau UC-46 (IsLocked = true)
                    API->>DB: INSERT notifications / outbox_events tới Nhân viên Kế toán<br/>("KH đã đồng ý sản lượng sau điều chỉnh — đủ điều kiện lập Bảng thanh toán theo UC-38")
                end
            else 7c. Bảng thanh toán (PaymentSheet — UC-40, UC-64, ADR 0018)
                API->>DB: UPDATE payment_sheets<br/>SET status = 'CustomerAgreed', reconciliation_status = 'Agreed', version = version + 1<br/>WHERE id = @id AND customer_id = @customerId AND status = 'WaitingCustomer' AND version = @expectedVersion
                API->>DB: INSERT notifications / outbox_events tới Nhân viên Kế toán phụ trách (PaymentSheet.CreatedBy)<br/>("KH đã xác nhận đối soát Bảng thanh toán — đủ điều kiện trình duyệt UC-64")
            end

            API->>DB: INSERT INTO system_audit_logs (bản ghi thủ công để AuditLogInterceptor không sinh trùng):<br/>Action = 'ConfirmDocument', CustomerAccountId = @customerAccountId,<br/>EntityType = @documentType, EntityId = @id, ChangesJson = {Before, After, ConfirmedVersion}
            API->>DB: Lưu phản hồi thành công gắn với Idempotency-Key
            DB-->>API: Commit
        end
    end

    alt Xung đột ghi đồng thời (Optimistic Lock 0 dòng cập nhật / lệch trạng thái hoặc StatementVersion)
        DB-->>API: Rollback toàn bộ transaction
        API-->>UI: 409 Conflict ("Hồ sơ vừa được cập nhật đồng thời, vui lòng tải lại")
        UI-->>KH: Thông báo không ghi nhận xác nhận, giữ nguyên trạng thái Hồ sơ và yêu cầu tải lại
    else Lỗi hệ thống / CSDL không mong muốn
        DB-->>API: Rollback toàn bộ transaction
        API-->>UI: 500 Internal Server Error ("Không thể lưu xác nhận, vui lòng thử lại")
        UI-->>KH: Thông báo lỗi hệ thống, giữ nguyên trạng thái Hồ sơ
    else Commit thành công (hoặc replay Idempotency-Key)
        API-->>UI: 200 OK {documentType, documentId, confirmedVersion, confirmedAt, result: 'Confirmed', nextStep}
        UI-->>KH: 8. Hiển thị thông báo xác nhận thành công kèm thời điểm, phiên bản và bước tiếp theo

        par Thông báo bất đồng bộ tới Bộ phận phụ trách (APR-07)
            Worker->>DB: Đọc sự kiện DocumentConfirmed từ outbox_events
            Worker-->>Dept: Gửi thông báo kết quả xác nhận tương ứng với loại Hồ sơ
            Worker->>DB: Cập nhật outbox_events.status = 'Processed'
            Note over Worker,Dept: Nếu dịch vụ thông báo/email tạm lỗi thì retry theo lịch,<br/>không làm hỏng kết quả xác nhận đã lưu trong CSDL (APR-07).
        end
    end
    deactivate API
```

## Ghi chú đối chiếu đặc tả

- **Thống nhất đường dẫn API Cổng khách hàng (đồng bộ UC-36)**:
  - Sơ đồ dùng prefix `/api/v1/customer-portal/...` khớp với `CustomerAccountsController.cs` trên `main` và [UC-56](uc-56-request-contract-change.md). Ở nhánh Kỳ sản lượng (`ProductionPeriod`), [UC-36](uc-36-reconcile-production-volume.md) đã được cập nhật cùng PR này để dùng chung endpoint `POST /api/v1/customer-portal/pending-documents/ProductionPeriod/{periodId}/confirm` cho nhánh Khách hàng Đồng ý trên Cổng khách hàng.
- **Tách `Contract.Version` và `Contract.ContentVersion` & Đối chiếu trạng thái**:
  - `Contract.Version` là EF Core concurrency token (`ContractModelConfiguration.cs`), luôn tăng `+ 1` khi đổi trạng thái hoặc xác nhận để bảo vệ optimistic locking (giống `ContractApprovalHandler.cs`), còn `Contract.ContentVersion` giữ nguyên vì xác nhận không sửa nội dung.
  - `PaymentSheet.Status` (`WaitingCustomer` → `CustomerAgreed`) khớp danh sách trạng thái trong `Billing/PaymentSheet.cs`; `PaymentSheet.ReconciliationStatus` (`Agreed` / `Disputed`) được chuẩn hóa trong `CONTEXT.md`. Người phụ trách Bảng thanh toán là `PaymentSheet.CreatedBy` theo [ADR 0018 (đề xuất)](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md).
- **Cơ chế kích hoạt bước "Chờ Khách hàng xác nhận" và quan hệ với UC-16 (ADR 0003, ADR 0013, `docs/deferred.md`)**:
  - Nhân viên Kinh doanh phụ trách (`Contract.CreatedBy`) chủ động gửi Hợp đồng/Phụ lục Đã duyệt (`Approved`/`Active`) sang Cổng khách hàng để Khách hàng rà soát và xác nhận trước khi ký (`CustomerConfirmationStatus = 'PendingConfirmation'`). Trạng thái này tách riêng khỏi `ContractStatus`, không làm đổi kết quả phê duyệt nội bộ hay cơ chế tự động chuyển `Active` theo ngày của `ContractLifecycleJob`.
  - Việc [UC-16](uc-16-send-for-electronic-signing.md) có bắt buộc `CustomerConfirmationStatus = 'Confirmed'` trước khi gửi ký hay chỉ cảnh báo/tùy chọn (vì hiện UC-16 & ADR 0015 chỉ kiểm `Approved`) đã được ghi vào [docs/deferred.md](../deferred.md) để nhóm chốt trước khi triển khai TASK-63 / TASK-70.
- **Bổ sung schema khi triển khai (ADR 0002)**:
  - Các cột/bảng lưu vết xác nhận của Khách hàng (`CustomerConfirmationStatus`, `ConfirmationDueAt`, `ConfirmedBy`, `ConfirmedAt`, `ConfirmedVersion`) và bảng lưu `Idempotency-Key` (`UNIQUE (CustomerAccountId, IdempotencyKey)` kèm `RequestHash`) hiện chưa có trong `AppDbContextModelSnapshot.cs`; đã ghi nhận vào [docs/deferred.md](../deferred.md) để bổ sung qua EF Core migration khi triển khai TASK-70 / TASK-86 theo [ADR 0002](../adr/0002-ef-core-migrations-la-nguon-chuan-schema.md).
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-54 (#152) & UC-53**:
  1. Chỉ xác nhận được Hồ sơ thuộc Khách hàng đang đăng nhập và đang khớp whitelist chờ Khách hàng xác nhận (chặn nếu đang có phản hồi mở `FeedbackSubmitted`); kiểm tra khớp phiên bản và từ chối nếu hồ sơ thay đổi/hết hiệu lực (A3).
  2. Khách hàng xem được đầy đủ nội dung và Tệp đính kèm phạm vi Khách hàng qua `«include» UC-52` trước khi xác nhận; có thể hủy (A2) hoặc chuyển sang UC-54 nếu phát hiện sai sót (A1).
  3. Lưu đầy đủ người xác nhận (`CustomerAccountId`), thời điểm, phiên bản hồ sơ và kết quả trong cùng transaction kèm `system_audit_logs`.
  4. Xác nhận Kỳ sản lượng (`Agreed`) mở điều kiện Khóa kỳ (UC-37, PAY-02) và xác nhận Bảng thanh toán (`CustomerAgreed`) mở điều kiện gửi duyệt Ban Giám đốc (UC-64), đồng thời thông báo đúng bộ phận phụ trách.
