# [UC-52] Xem hồ sơ chờ khách hàng xử lý (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Mục tiêu**: Hiển thị danh sách các Hồ sơ thuộc Khách hàng đang chờ Khách hàng thao tác (xác nhận, phản hồi hoặc ký điện tử); cho phép mở chi tiết, xem/tải Tệp đính kèm thuộc phạm vi Khách hàng và chuyển sang thao tác phù hợp mà không làm thay đổi dữ liệu Hồ sơ (PB-53).
- **Ràng buộc chính**:
  - **Xác thực & Liên kết Tài khoản khách hàng (ADR 0010, TASK-24.1)**:
    - Phiên Cổng khách hàng dùng scheme xác thực riêng `CustomerPortal` (`user_sessions.user_type = 'CustomerPortal'`). Chưa đăng nhập, token hết hạn hoặc phiên đã bị thu hồi thì trả `401 Unauthorized` và yêu cầu đăng nhập lại (A1).
    - Token của Người dùng nội bộ bị từ chối ở scheme `CustomerPortal`.
    - Tài khoản khách hàng chưa được liên kết 1:1 với Hồ sơ Khách hàng (`ICurrentCustomer.CustomerId == null`) nhận `403 Forbidden` với mã `customer_portal.not_linked` — **không** trả danh sách rỗng để giao diện phân biệt rõ "chưa liên kết" với "không có hồ sơ chờ xử lý" (A2).
  - **Cô lập phạm vi dữ liệu theo phiên (PB-53, ADR 0010)**:
    - Mọi truy vấn đọc `@customerId` trực tiếp từ `ICurrentCustomer.CustomerId`, tuyệt đối không nhận `customerId` từ query string hay request body.
    - Loại bỏ hoàn toàn các Hồ sơ ở trạng thái nội bộ (`Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`) và các Hồ sơ đã kết thúc (`Expired`, `Cancelled`).
  - **Điều kiện xác định Hồ sơ chờ Khách hàng xử lý (whitelist)**:
    - **Hợp đồng / Phụ lục chờ xác nhận trước khi ký** (`contracts`, `IsAddendum = false/true`): `Status IN ('Approved', 'Active')` và `CustomerConfirmationStatus = 'PendingConfirmation'` (do Nhân viên Kinh doanh phụ trách `Contract.CreatedBy` gửi xác nhận sang Cổng khách hàng sau khi hồ sơ Đã duyệt; tách khỏi `ContractStatus` theo ADR 0003 & ADR 0013). Hành động được phép: `Confirm`, `Feedback`.
    - **Hợp đồng / Phụ lục / Bảng thanh toán chờ ký điện tử**: `Status IN ('Approved', 'Active')` (với Hợp đồng/Phụ lục) hoặc `Status = 'Approved'` (với Bảng thanh toán), có Phiên ký (`esign_sessions`) trạng thái `InProgress` ("Đang ký") đang ở lượt của Khách hàng **và** Tài khoản khách hàng đang đăng nhập (`ICurrentCustomer.AccountId` / `Email`) khớp **người ký được chỉ định** của Lượt ký hiện tại (`SignRound`, theo [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md) và [UC-60](uc-60-customer-electronic-signing.md)). Hành động được phép: `Sign`, `Feedback`. Không cấp hành động `Sign` cho tài khoản không khớp người ký được chỉ định.
    - **Kỳ sản lượng chờ đối soát** (`production_periods` JOIN `contracts`): `ReconciliationStatus = 'PendingCustomerReconciliation'` (UC-36). Hành động được phép: `Confirm`, `Feedback`.
    - **Bảng thanh toán chờ đối soát** (`payment_sheets`): `Status = 'WaitingCustomer'` (UC-40). Hành động được phép: `Confirm`, `Feedback`.
  - **Nguồn tính thời hạn (`dueDate`, PB-53)**:
    - Phiên ký (`EsignSession` đang `InProgress`): lấy từ `EsignSession.ExpiresAt` (ADR 0015).
    - Kỳ sản lượng (`PendingCustomerReconciliation`): tính từ thời điểm gửi bản kê đối soát cộng thời hạn phản hồi cấu hình hệ thống (UC-36 A5c, `null` nếu chưa cấu hình).
    - Bảng thanh toán (`WaitingCustomer`): hạn phản hồi đối soát đặt khi gửi đối soát (hoặc tham số cấu hình mặc định, `null` nếu không đặt hạn).
    - Hợp đồng / Phụ lục chờ xác nhận (`PendingConfirmation`): `ConfirmationDueAt` do Nhân viên Kinh doanh đặt khi gửi xác nhận (`null` nếu không đặt hạn).
  - **Phạm vi Tệp đính kèm được phép xem/tải (chống lộ tệp nội bộ)**:
    - Áp dụng cùng quy tắc phạm vi Khách hàng như [UC-55](uc-55-view-customer-contracts.md): với Hợp đồng, Phụ lục và Bảng thanh toán, chỉ trả và cho tải các tệp thuộc phạm vi Khách hàng (`Visibility = Customer` / `IsCustomerVisible = true`), tệp xuất đối soát Bảng thanh toán (khi `WaitingCustomer`) hoặc bản PDF cố định của Phiên ký (`esign_sessions`); loại trừ hoàn toàn tệp nội bộ/thẩm định. Với Kỳ sản lượng, chỉ trả tệp bản kê đối soát (PDF/Excel) của `StatementVersion` hiện hành (UC-36).
  - **Chỉ đọc & Bảo toàn dữ liệu**: Toàn bộ truy vấn dùng `AsNoTracking`; việc xem danh sách, mở chi tiết hay tải Tệp đính kèm không làm thay đổi nội dung hoặc trạng thái Hồ sơ.
- **Đặc tả**: [UC-52 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [ADR 0003](../adr/0003-gop-submitted-va-under-review.md), [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), [ADR 0013](../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md), PB-53 (#151).

---

## 1. Mở danh sách Hồ sơ chờ khách hàng xử lý (Luồng chính bước 1–3 & Ngoại lệ A1, A2)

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

    KH->>UI: 1. Mở mục "Hồ sơ chờ xử lý" trên Cổng khách hàng
    UI->>API: GET /api/v1/customer-portal/pending-documents?documentType=&actionType=<br/>(kèm Bearer Access Token)
    API->>Guard: Xác thực scheme CustomerPortal, kiểm tra user_sessions và ICurrentCustomer

    alt Chưa đăng nhập, token hết hạn, phiên đã bị thu hồi hoặc token Người dùng nội bộ (Luồng phụ A1)
        Guard-->>UI: 401 Unauthorized ("Phiên đăng nhập không hợp lệ hoặc không thuộc Cổng khách hàng")
        UI-->>KH: Chuyển hướng về trang Đăng nhập Cổng khách hàng (quay lại bước 1)
    else Tài khoản khách hàng chưa liên kết Hồ sơ Khách hàng (ICurrentCustomer.CustomerId IS NULL)
        Guard-->>UI: 403 Forbidden {code: "customer_portal.not_linked"}
        UI-->>KH: Thông báo tài khoản chưa liên kết Hồ sơ Khách hàng, hướng dẫn liên hệ Bộ phận Kinh doanh
    else Phiên Cổng khách hàng hợp lệ và đã liên kết (@customerId, @customerAccountId, @email)
        Guard->>API: Cho qua kèm @customerId, @customerAccountId và @email
        activate API

        API->>DB: 2. Truy vấn chỉ đọc (AsNoTracking) theo whitelist Hồ sơ chờ KH xử lý với customer_id = @customerId:<br/>- contracts (IsAddendum=false/true): Status IN ('Approved','Active') AND CustomerConfirmationStatus = 'PendingConfirmation' (dueDate = ConfirmationDueAt)<br/>- esign_sessions (Status = 'InProgress', lượt KH, khớp người ký được chỉ định theo @customerAccountId/@email — ADR 0015, dueDate = ExpiresAt)<br/>- production_periods JOIN contracts: ReconciliationStatus = 'PendingCustomerReconciliation' (dueDate = SentAt + hạn đối soát cấu hình)<br/>- payment_sheets: Status = 'WaitingCustomer' (dueDate = hạn đối soát của bảng)
        DB-->>API: Danh sách Hồ sơ chờ xử lý (sắp xếp theo dueDate tăng dần, kế đến sentAt mới nhất)

        alt Không có Hồ sơ nào đang chờ Khách hàng xử lý (Luồng phụ A2)
            API-->>UI: 200 OK {items: [], totalCount: 0}
            UI-->>KH: Hiển thị thông báo "Hiện không có hồ sơ nào đang chờ quý khách xử lý", kết thúc Use Case
        else Có ít nhất một Hồ sơ chờ xử lý
            API-->>UI: 200 OK {items: [{documentType, documentId, documentCode, title, sentAt, status, dueDate, allowedActions}]}
            UI-->>KH: 3. Hiển thị danh sách gồm: Mã hồ sơ, Loại hồ sơ (Hợp đồng / Phụ lục / Sản lượng / Bảng thanh toán),<br/>Ngày gửi, Trạng thái, Hạn xử lý (nếu có) và Hành động cần làm (Xác nhận / Phản hồi / Ký)
        end
        deactivate API
    end
```

---

## 2. Mở chi tiết Hồ sơ chờ xử lý và xem/tải Tệp đính kèm (Luồng chính bước 4–6 & Ngoại lệ A3)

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

    KH->>UI: 4. Chọn một Hồ sơ trong danh sách chờ xử lý
    UI->>API: GET /api/v1/customer-portal/pending-documents/{documentType}/{id}<br/>(kèm Bearer Access Token, documentType = Contract | Addendum | ProductionPeriod | PaymentSheet)
    activate API

    API->>DB: 5. Truy vấn chỉ đọc (AsNoTracking) bản ghi Hồ sơ theo id = @id<br/>kiểm tra customer_id = @customerId, khớp whitelist trạng thái đang chờ KH xử lý<br/>(với lượt ký kiểm thêm khớp người ký được chỉ định theo ADR 0015)<br/>và chỉ nạp danh sách Tệp đính kèm thuộc phạm vi Khách hàng
    DB-->>API: Bản ghi Hồ sơ + phiên bản hiện hành + danh sách Tệp đính kèm phạm vi Khách hàng (hoặc null)

    alt Hồ sơ đã bị thu hồi, đã hoàn tất xử lý, không còn chờ KH hoặc không thuộc @customerId (Luồng phụ A3)
        API-->>UI: 404 Not Found / 409 Conflict ("Hồ sơ không còn khả dụng hoặc không thuộc quyền truy cập")
        UI-->>KH: Thông báo không thể mở hồ sơ và tự động tải lại danh sách Hồ sơ chờ xử lý (quay lại bước 3)
    else Hồ sơ hợp lệ và đang chờ Khách hàng xử lý
        API-->>UI: 200 OK {documentType, documentId, documentCode, version, contentVersion?, status, dueDate,<br/>content, attachments: [chỉ tệp phạm vi Customer / bản kê / PDF phiên ký], allowedActions}
        UI-->>KH: 6. Hiển thị chi tiết Hồ sơ, phiên bản hiện hành, danh sách Tệp đính kèm được phép xem<br/>và các thao tác được phép thực hiện (Xác nhận -> UC-53, Phản hồi -> UC-54, Ký -> UC-60)

        opt Khách hàng chọn xem hoặc tải một Tệp đính kèm
            KH->>UI: Chọn xem / tải Tệp đính kèm
            UI->>API: GET /api/v1/customer-portal/pending-documents/{documentType}/{id}/attachments/{attachmentId}
            API->>DB: Xác minh Hồ sơ thuộc @customerId, vẫn khớp whitelist đang chờ KH xử lý và đối chiếu tệp phạm vi Khách hàng:<br/>- Contract / Addendum / PaymentSheet: attachmentId thuộc nhóm Visibility = Customer (không trả tệp nội bộ), tệp đối soát BTT hoặc PDF cố định từ esign_sessions<br/>- ProductionPeriod: tệp bản kê đối soát của StatementVersion hiện hành (UC-36)
            DB-->>API: Metadata tệp (storagePath, fileName, contentType) hoặc null
            alt Hồ sơ không thuộc @customerId, không còn chờ xử lý hoặc attachmentId không thuộc phạm vi Khách hàng
                API-->>UI: 404 Not Found ("Tệp đính kèm không còn khả dụng")
                UI-->>KH: Hiển thị thông báo không thể mở Tệp đính kèm
            else Metadata hợp lệ
                API->>Storage: OpenRead(storagePath)
                alt IAttachmentStorage.OpenRead trả null (tệp vật lý không tồn tại hoặc ngoài thư mục lưu trữ)
                    Storage-->>API: null
                    API-->>UI: 404 Not Found ("Tệp đính kèm không còn khả dụng")
                    UI-->>KH: Hiển thị thông báo không thể mở Tệp đính kèm
                else Mở luồng đọc tệp thành công
                    Storage-->>API: Stream nội dung tệp
                    API-->>UI: 200 OK (stream nội dung tệp kèm Content-Type)
                    UI-->>KH: Mở xem trước hoặc tải xuống Tệp đính kèm
                end
            end
        end
    end
    deactivate API

    Note over UI,DB: Thao tác xem danh sách, chi tiết và Tệp đính kèm hoàn toàn chỉ đọc (AsNoTracking).<br/>Không thay đổi nội dung, phiên bản hay trạng thái Hồ sơ và không lộ tệp nội bộ (PB-53, UC-52).
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ theo CONTEXT.md**:
  - Sử dụng đúng các khái niệm: **Khách hàng** (`Customer`), **Tài khoản khách hàng** (`CustomerAccount`), **Cổng khách hàng**, **Phiên Cổng khách hàng** (`UserSession`, `UserType = CustomerPortal`), **Hồ sơ** (`Document`), **Hợp đồng** (`Contract`), **Phụ lục** (`Contract.IsAddendum`, `ParentContractId`), **Kỳ sản lượng** (`ProductionPeriod`), **Bảng thanh toán** (`PaymentSheet`), **Phiên ký** (`EsignSession`), **Lượt ký** (`SignRounds`) và **Tệp đính kèm** (`Attachment`).
- **Phân biệt `customer_portal.not_linked` và danh sách trống (A2)**:
  - Theo [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md) và `CustomerAccountsController.cs`, Tài khoản khách hàng đã kích hoạt nhưng chưa gắn `customer_id` luôn nhận `403 Forbidden` mã `customer_portal.not_linked`; chỉ tài khoản đã liên kết nhưng chưa phát sinh hồ sơ chờ xử lý mới nhận `200 OK` danh sách rỗng theo luồng phụ A2.
- **Đối chiếu trạng thái, tệp đính kèm và việc hoãn (`docs/deferred.md`)**:
  - `ContractStatus` (`Contracts/Contract.cs`): `Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`, `Approved`, `Active`, `Expired`, `Cancelled` — khớp enum hiện có.
  - `CustomerConfirmationStatus` (`None | PendingConfirmation | Confirmed | FeedbackSubmitted`) và `ConfirmationDueAt` cho Hợp đồng/Phụ lục là trường phối hợp tách khỏi `ContractStatus` (ADR 0003); việc bổ sung schema và chốt quan hệ với UC-16 được theo dõi trong [docs/deferred.md](../deferred.md).
  - `PaymentSheet.Status` (`Billing/PaymentSheet.cs`): `WaitingCustomer` khớp danh sách trạng thái trong comment của `PaymentSheet.cs`; hiện là `string` chưa có enum riêng và sẽ hoàn thiện ở Sprint 4.
  - `ProductionPeriod.ReconciliationStatus` (`Operations/ProductionPeriod.cs`, `CONTEXT.md`): `PendingCustomerReconciliation` khớp `CONTEXT.md`; code hiện mới gán mặc định `"PendingReconciliation"`, các giá trị còn lại triển khai ở TASK-86.
  - `EsignSession.Status` (`System/EsignSession.cs`, `CONTEXT.md`): giá trị `'InProgress'` tương ứng trạng thái "Đang ký" khi triển khai module `Signing/` (Sprint 3, ADR 0015).
  - `StoredAttachment` (`Attachments/StoredAttachment.cs`) hiện chưa có trường phân loại phạm vi hiển thị (`Visibility = Customer | Internal` hoặc `IsCustomerVisible`); đã ghi nhận vào [docs/deferred.md](../deferred.md) để bổ sung khi triển khai TASK-70 cho cả UC-52 và UC-55.
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-53 (#151) & UC-52**:
  1. Chỉ hiển thị Hồ sơ thuộc Khách hàng đang đăng nhập (`ICurrentCustomer.CustomerId`) và thỏa whitelist đang chờ xử lý (với lượt ký kiểm thêm người ký được chỉ định theo ADR 0015); loại bỏ hồ sơ nội bộ và hồ sơ của Khách hàng khác.
  2. Hiển thị đầy đủ loại hồ sơ, mã hồ sơ, ngày gửi, trạng thái, hạn xử lý (`dueDate` có nguồn xác định rõ theo từng loại hồ sơ) và hành động cần làm (`Confirm` / `Feedback` / `Sign`).
  3. Mở được chi tiết Hồ sơ kèm Tệp đính kèm thuộc phạm vi Khách hàng (không lộ tệp nội bộ); xử lý ngoại lệ A3 khi hồ sơ đã thu hồi/hoàn tất bằng cách báo lỗi và tải lại danh sách.
  4. Hiển thị thông báo phù hợp khi không có Hồ sơ chờ xử lý (A2) và không làm thay đổi dữ liệu khi chỉ xem.
