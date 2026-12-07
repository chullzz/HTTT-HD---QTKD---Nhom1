# [UC-52] Xem hồ sơ chờ khách hàng xử lý (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Mục tiêu**: Hiển thị danh sách các Hồ sơ thuộc Khách hàng đang chờ Khách hàng thao tác (xác nhận, phản hồi hoặc ký điện tử); cho phép mở chi tiết, xem/tải Tệp đính kèm và chuyển sang thao tác phù hợp mà không làm thay đổi dữ liệu Hồ sơ (PB-53).
- **Ràng buộc chính**:
  - **Xác thực & Liên kết Tài khoản khách hàng (ADR 0010, TASK-24.1)**:
    - Phiên Cổng khách hàng dùng scheme xác thực riêng `CustomerPortal` (`user_sessions.user_type = 'CustomerPortal'`). Chưa đăng nhập, token hết hạn hoặc phiên đã bị thu hồi thì trả `401 Unauthorized` và yêu cầu đăng nhập lại (A1).
    - Token của Người dùng nội bộ bị từ chối ở scheme `CustomerPortal`.
    - Tài khoản khách hàng chưa được liên kết 1:1 với Hồ sơ Khách hàng (`ICurrentCustomer.CustomerId == null`) nhận `403 Forbidden` với mã `customer_portal.not_linked` — **không** trả danh sách rỗng để giao diện phân biệt rõ "chưa liên kết" với "không có hồ sơ chờ xử lý" (A2).
  - **Cô lập phạm vi dữ liệu theo phiên (PB-53, ADR 0010)**:
    - Mọi truy vấn đọc `@customerId` trực tiếp từ `ICurrentCustomer.CustomerId`, tuyệt đối không nhận `customerId` từ query string hay request body.
    - Loại bỏ hoàn toàn các Hồ sơ ở trạng thái nội bộ (`Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`).
  - **Phạm vi Hồ sơ chờ Khách hàng xử lý**:
    - **Hợp đồng / Phụ lục** (`contracts`, `IsAddendum = false/true`): đang chờ Khách hàng xác nhận trước khi ký hoặc có Phiên ký (`esign_sessions`) ở trạng thái `InProgress` (trạng thái đề xuất tương ứng "Đang ký" trong `CONTEXT.md`) đang tới lượt Khách hàng ký (ADR 0003, UC-60).
    - **Kỳ sản lượng** (`production_periods` JOIN `contracts`): có `ReconciliationStatus = 'PendingCustomerReconciliation'` đang chờ đối soát (UC-36).
    - **Bảng thanh toán** (`payment_sheets`): có `Status = 'WaitingCustomer'` đang chờ đối soát (UC-40) hoặc có Phiên ký (`esign_sessions`) ở trạng thái `InProgress` (trạng thái đề xuất tương ứng "Đang ký") đang tới lượt Khách hàng ký.
  - **Chỉ đọc & Bảo toàn dữ liệu**: Toàn bộ truy vấn dùng `AsNoTracking`; việc xem danh sách hay mở chi tiết không làm thay đổi nội dung hoặc trạng thái Hồ sơ.
- **Đặc tả**: [UC-52 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [ADR 0003](../adr/0003-gop-submitted-va-under-review.md), [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), PB-53 (#151).

---

## 1. Mở danh sách Hồ sơ chờ khách hàng xử lý (Luồng chính bước 1–3 & Ngoại lệ A1, A2)

```mermaid
sequenceDiagram
    autonumber
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant Guard as Auth & Portal Guard
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    KH->>UI: 1. Mở mục "Hồ sơ chờ xử lý" trên Cổng khách hàng
    UI->>API: GET /api/v1/customer-portal/pending-documents?documentType=&actionType=<br/>(kèm Bearer Access Token)
    API->>Guard: Xác thực scheme CustomerPortal, kiểm tra user_sessions và ICurrentCustomer
    activate Guard

    alt Chưa đăng nhập, token hết hạn, phiên đã bị thu hồi hoặc token Người dùng nội bộ (Luồng phụ A1)
        Guard-->>UI: 401 Unauthorized ("Phiên đăng nhập không hợp lệ hoặc không thuộc Cổng khách hàng")
        deactivate Guard
        UI-->>KH: Chuyển hướng về trang Đăng nhập Cổng khách hàng (quay lại bước 1)
    else Tài khoản khách hàng chưa liên kết Hồ sơ Khách hàng (ICurrentCustomer.CustomerId IS NULL)
        Guard-->>UI: 403 Forbidden {code: "customer_portal.not_linked"}
        deactivate Guard
        UI-->>KH: Thông báo tài khoản chưa liên kết Hồ sơ Khách hàng, hướng dẫn liên hệ Bộ phận Kinh doanh
    else Phiên Cổng khách hàng hợp lệ và đã liên kết (@customerId = ICurrentCustomer.CustomerId)
        Guard->>API: Cho qua kèm @customerId và @customerAccountId
        deactivate Guard
        activate API

        API->>DB: 2. Truy vấn chỉ đọc (AsNoTracking) tổng hợp Hồ sơ chờ KH xử lý theo customer_id = @customerId:<br/>- contracts (IsAddendum=false/true) chờ KH xác nhận hoặc có esign_sessions (InProgress, lượt KH)<br/>- production_periods JOIN contracts WHERE reconciliation_status = 'PendingCustomerReconciliation'<br/>- payment_sheets WHERE status = 'WaitingCustomer' hoặc có esign_sessions (InProgress, lượt KH)<br/>(Loại bỏ hoàn toàn Draft / PendingApproval / RevisionRequested / Rejected)
        DB-->>API: Danh sách Hồ sơ chờ xử lý (sắp xếp theo hạn xử lý / ngày gửi mới nhất)

        alt Không có Hồ sơ nào đang chờ Khách hàng xử lý (Luồng phụ A2)
            API-->>UI: 200 OK {items: [], totalCount: 0}
            deactivate API
            UI-->>KH: Hiển thị thông báo "Hiện không có hồ sơ nào đang chờ quý khách xử lý", kết thúc Use Case
        else Có ít nhất một Hồ sơ chờ xử lý
            API-->>UI: 200 OK {items: [{documentType, documentId, documentCode, title, sentAt, status, dueDate, allowedActions}]}
            deactivate API
            UI-->>KH: 3. Hiển thị danh sách gồm: Mã hồ sơ, Loại hồ sơ (Hợp đồng / Phụ lục / Sản lượng / Bảng thanh toán),<br/>Ngày gửi, Trạng thái, Hạn xử lý (nếu có) và Hành động cần làm (Xác nhận / Phản hồi / Ký)
        end
    end
```

---

## 2. Mở chi tiết Hồ sơ chờ xử lý và xem/tải Tệp đính kèm (Luồng chính bước 4–6 & Ngoại lệ A3)

```mermaid
sequenceDiagram
    autonumber
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Storage as Lưu trữ tệp (AttachmentStorage)

    KH->>UI: 4. Chọn một Hồ sơ trong danh sách chờ xử lý
    UI->>API: GET /api/v1/customer-portal/pending-documents/{documentType}/{id}<br/>(kèm Bearer Access Token; documentType = Contract | Addendum | ProductionPeriod | PaymentSheet)
    activate API

    API->>DB: 5. Truy vấn chỉ đọc (AsNoTracking) bản ghi Hồ sơ theo id = @id<br/>và kiểm tra customer_id = @customerId, trạng thái hiện tại vẫn đang chờ Khách hàng thao tác
    DB-->>API: Bản ghi Hồ sơ + phiên bản hiện hành + danh sách Tệp đính kèm (hoặc null)

    alt Hồ sơ đã bị thu hồi, đã hoàn tất xử lý, không còn chờ KH hoặc không thuộc @customerId (Luồng phụ A3)
        API-->>UI: 404 Not Found / 409 Conflict ("Hồ sơ không còn khả dụng hoặc không thuộc quyền truy cập")
        deactivate API
        UI-->>KH: Thông báo không thể mở hồ sơ và tự động tải lại danh sách Hồ sơ chờ xử lý (quay lại bước 3)
    else Hồ sơ hợp lệ và đang chờ Khách hàng xử lý
        API-->>UI: 200 OK {documentType, documentId, documentCode, version, status, dueDate,<br/>content, attachments[], allowedActions: [Confirm, Feedback, Sign]}
        deactivate API
        UI-->>KH: 6. Hiển thị chi tiết Hồ sơ, phiên bản hiện hành, danh sách Tệp đính kèm<br/>và các thao tác được phép thực hiện (Xác nhận -> UC-53, Phản hồi -> UC-54, Ký -> UC-60)

        opt Khách hàng chọn xem hoặc tải một Tệp đính kèm
            KH->>UI: Chọn xem / tải Tệp đính kèm
            UI->>API: GET /api/v1/customer-portal/pending-documents/{documentType}/{id}/attachments/{attachmentId}
            activate API
            API->>DB: Xác minh Hồ sơ thuộc @customerId, trạng thái vẫn đang chờ KH xử lý<br/>(loại trừ Draft / PendingApproval / RevisionRequested / Rejected) và đối chiếu tệp:<br/>- Contract / Addendum / PaymentSheet: tìm attachmentId trong attachments (JSONB)<br/>- ProductionPeriod: lấy tệp bảng kê đối soát từ reconciliation_log / StatementVersion (UC-36)
            DB-->>API: Metadata tệp (storagePath, fileName, contentType) hoặc null
            alt Hồ sơ không thuộc @customerId, không còn chờ xử lý hoặc attachmentId không hợp lệ
                API-->>UI: 404 Not Found ("Tệp đính kèm không còn khả dụng")
                UI-->>KH: Hiển thị thông báo không thể mở Tệp đính kèm
            else Metadata hợp lệ
                API->>Storage: Đọc luồng tệp theo storagePath
                alt Tệp vật lý không tồn tại trên kho lưu trữ
                    Storage-->>API: FileNotFound
                    API-->>UI: 404 Not Found ("Tệp đính kèm không còn khả dụng")
                    UI-->>KH: Hiển thị thông báo không thể mở Tệp đính kèm
                else Đọc tệp thành công
                    Storage-->>API: Nội dung tệp
                    API-->>UI: 200 OK (stream nội dung tệp kèm Content-Type)
                    UI-->>KH: Mở xem trước hoặc tải xuống Tệp đính kèm
                end
            end
            deactivate API
        end
    end

    Note over UI,DB: Thao tác xem danh sách, chi tiết và Tệp đính kèm hoàn toàn chỉ đọc (AsNoTracking).<br/>Không thay đổi nội dung, phiên bản hay trạng thái Hồ sơ (PB-53, UC-52).
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ theo CONTEXT.md**:
  - Sử dụng đúng các khái niệm: **Khách hàng** (`Customer`), **Tài khoản khách hàng** (`CustomerAccount`), **Cổng khách hàng**, **Phiên Cổng khách hàng** (`UserSession`, `UserType = CustomerPortal`), **Hồ sơ** (`Document`), **Hợp đồng** (`Contract`), **Phụ lục** (`Contract.IsAddendum`, `ParentContractId`), **Kỳ sản lượng** (`ProductionPeriod`), **Bảng thanh toán** (`PaymentSheet`), **Phiên ký** (`EsignSession`) và **Tệp đính kèm** (`Attachment`).
- **Phân biệt `customer_portal.not_linked` và danh sách trống (A2)**:
  - Theo [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md) và `CustomerAccountsController.cs`, Tài khoản khách hàng đã kích hoạt nhưng chưa gắn `customer_id` luôn nhận `403 Forbidden` mã `customer_portal.not_linked`; chỉ tài khoản đã liên kết nhưng chưa phát sinh hồ sơ chờ xử lý mới nhận `200 OK` danh sách rỗng theo luồng phụ A2.
- **Đối chiếu trạng thái với code hiện tại**:
  - `ContractStatus` (`Contracts/Contract.cs`): `Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`, `Approved`, `Active`, `Expired`, `Cancelled` — khớp enum hiện có.
  - `PaymentSheet.Status` (`Billing/PaymentSheet.cs`): `WaitingCustomer` khớp danh sách trạng thái trong comment của `PaymentSheet.cs` (`Draft | WaitingCustomer | CustomerAgreed | CustomerDisputed | Reconciled | PendingApproval | Approved | SigningComplete | Published | Expired`); hiện là `string` chưa có enum riêng và sẽ hoàn thiện ở Sprint 4.
  - `ProductionPeriod.ReconciliationStatus` (`Operations/ProductionPeriod.cs`, `CONTEXT.md`): `PendingCustomerReconciliation` khớp `CONTEXT.md`; code hiện mới gán mặc định `"PendingReconciliation"`, các giá trị còn lại triển khai ở TASK-86.
  - `EsignSession.Status` (`System/EsignSession.cs`, `CONTEXT.md`): code hiện mới có giá trị mặc định `"PendingSend"`, còn `CONTEXT.md` mô tả các trạng thái tiếng Việt (`Chờ gửi ký`, `Đang ký`, `Ký thành công`, `Ký thất bại`, `Hủy ký`); giá trị `'InProgress'` trong sơ đồ là đề xuất cho trạng thái "Đang ký" khi triển khai module `Signing/` (Sprint 3).
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-53 (#151) & UC-52**:
  1. Chỉ hiển thị Hồ sơ thuộc Khách hàng đang đăng nhập (`ICurrentCustomer.CustomerId`) và đang ở trạng thái chờ Khách hàng xử lý; loại bỏ hồ sơ nội bộ và hồ sơ của Khách hàng khác.
  2. Hiển thị đầy đủ loại hồ sơ, mã hồ sơ, ngày gửi, trạng thái, hạn xử lý (nếu có) và hành động cần làm (`Confirm` / `Feedback` / `Sign`).
  3. Mở được chi tiết Hồ sơ kèm Tệp đính kèm; xử lý ngoại lệ A3 khi hồ sơ đã thu hồi/hoàn tất bằng cách báo lỗi và tải lại danh sách.
  4. Hiển thị thông báo phù hợp khi không có Hồ sơ chờ xử lý (A2) và không làm thay đổi dữ liệu khi chỉ xem.
