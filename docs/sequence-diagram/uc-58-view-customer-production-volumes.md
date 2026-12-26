# [UC-58] Xem sản lượng dịch vụ theo kỳ (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Mục tiêu**: Cho phép Khách hàng tra cứu, lọc theo Hợp đồng, Kỳ sản lượng và Dịch vụ, xem chi tiết **Sản lượng** (`ProductionVolume`) theo **Kỳ sản lượng** (`ProductionPeriod`) thuộc doanh nghiệp mình — bao gồm số lượng, đơn vị tính, trạng thái đối soát (thể hiện rõ kỳ đã xác nhận hay còn chờ xác nhận), trạng thái khóa kỳ và chứng từ / bản kê được phép xem — mà không làm thay đổi dữ liệu (PB-59).
- **Ràng buộc chính**:
  - **Xác thực & Cô lập phạm vi dữ liệu theo phiên (ADR 0010, PB-59)**:
    - Phiên Cổng khách hàng dùng scheme xác thực riêng `CustomerPortal` (`user_sessions.user_type = 'CustomerPortal'`) và đọc danh tính qua `ICurrentCustomer`. Chưa đăng nhập, token hết hạn, phiên bị thu hồi hoặc token Người dùng nội bộ → `401 Unauthorized`.
    - Tài khoản khách hàng chưa liên kết 1:1 với Hồ sơ Khách hàng (`ICurrentCustomer.CustomerId == null`) → `403 Forbidden` với mã `customer_portal.not_linked`, tách biệt hoàn toàn với trạng thái chưa có dữ liệu sản lượng (A1).
    - Tuyệt đối không nhận `customerId` từ query string hay request body. Do bảng `production_periods` không có cột `customer_id`, mọi truy vấn bắt buộc `JOIN contracts ON production_periods.contract_id = contracts.id WHERE contracts.customer_id = @customerId AND contracts.is_addendum = false AND contracts.status IN ('Approved', 'Active', 'Expired')` để cô lập tuyệt đối dữ liệu giữa các Khách hàng và không lộ Hợp đồng ở trạng thái nội bộ (`Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`).
  - **Bộ lọc & Thông tin hiển thị (PB-59, UC-58)**:
    - Hỗ trợ lọc theo Hợp đồng (`contractId`), Kỳ sản lượng (`periodId`), Dịch vụ (`serviceId`) và Trạng thái đối soát (`reconciliationStatus`). Mọi tham số lọc `contractId` hoặc `periodId` phải được xác minh thuộc `@customerId`.
    - Hiển thị đầy đủ theo từng dòng Sản lượng: Mã/Tên Dịch vụ (`Service`), Ngày phát sinh (`OccurrenceDate`), Số lượng (`Quantity`), Đơn vị tính (`Unit`), Số & Ngày chứng từ (`DocumentNumber`, `DocumentDate`) và danh sách Chứng từ đính kèm được phép xem; kèm thông tin tổng hợp kỳ (`PeriodName`, `PeriodStart`–`PeriodEnd`, mã Hợp đồng, tổng số lượng theo Dịch vụ).
    - Không trả dữ liệu kiểm tra nội bộ ra Cổng khách hàng (`ProductionPeriod.Warnings` từ [UC-35](uc-35-validate-production-volume.md), `ProductionPeriod.ReconciliationAttachments` lưu ở phạm vi `Internal`, thông tin nhân viên thao tác nội bộ `AdjustedBy`); nếu mở rộng hiển thị `ReconciliationLog` thì chỉ chiếu các trường an toàn cho Khách hàng.
  - **Thể hiện rõ trạng thái đối soát & trạng thái khóa kỳ (PB-59, UC-58 A3, A4, `CONTEXT.md`)**:
    - Phân biệt tường minh kỳ **đã xác nhận**, **còn chờ xác nhận** và **đang cập nhật / đã khóa** dựa trên `ProductionPeriod.ReconciliationStatus` kết hợp `ProductionPeriod.IsLocked`:
      - `PendingCustomerReconciliation` (**Chờ khách hàng đối soát** — kỳ **còn chờ xác nhận**, A3): hiển thị nổi bật trạng thái chờ xác nhận kèm lối tắt chuyển sang [UC-53 Xác nhận hồ sơ](uc-53-confirm-document.md) (hoặc [UC-54 Phản hồi / đề nghị chỉnh sửa](uc-54-submit-document-feedback.md) khi phát hiện sai lệch); sau khi xác nhận xong Khách hàng quay lại UC-58 theo dõi.
      - `Agreed` (**Đã đồng ý** — kỳ **đã xác nhận**): hiển thị rõ nhãn đã xác nhận kèm trạng thái **Khóa kỳ** (`IsLocked = false` Chưa khóa / `IsLocked = true` Đã khóa — căn cứ lập Bảng thanh toán theo `PAY-02`, [UC-37](uc-37-lock-production-period.md)).
      - `PendingReconciliation` (**Chưa đối soát — Đang cập nhật**, A4): kỳ đã ghi nhận dữ liệu nhưng phòng Khai thác chưa gửi bản kê đối soát; chỉ hiển thị trạng thái hiện tại, chưa có bản kê chính thức và chưa mở thao tác xác nhận.
      - `Disputed` (**Khách hàng báo sai**, A4): đang chờ phòng Khai thác kiểm tra, điều chỉnh ([UC-34](uc-34-adjust-production-volume.md) / [UC-46](uc-46-adjust-locked-production-volume.md)); hiển thị liên kết tới lịch sử phản hồi (`/api/v1/customer-portal/feedbacks`).
      - `PendingReReconciliation` (**Chờ đối soát lại**, A4): số liệu vừa được thêm hoặc điều chỉnh sau khi gửi đối soát / sau khóa kỳ (UC-33 A8, UC-34 A8, UC-46); bản kê cũ đã bị hủy và đang chờ bản kê đối soát mới ([UC-36](uc-36-reconcile-production-volume.md)).
  - **Lọc tệp nội bộ & Chứng từ được phép xem (mục Tệp đính kèm trên Cổng khách hàng ở `docs/deferred.md`, `StoredAttachment.Visibility`)**:
    - Chứng từ gắn trên từng bản ghi sản lượng (`production_volumes.attachments`, JSONB lưu `StoredAttachment`) bắt buộc lọc qua `AttachmentVisibilities.IsCustomerVisible(attachment)` (`Visibility != Internal`, tức chỉ trả và chỉ cho tải tệp `Visibility = Customer`); loại bỏ tuyệt đối tệp nội bộ (`Visibility = Internal`, biên bản thẩm định/ghi chú nội bộ) ở cả API chi tiết lẫn API tải tệp (`404 Not Found` nếu yêu cầu `attachmentId` nội bộ hoặc không thuộc `@customerId`).
    - Tệp bản kê đối soát tổng hợp (PDF/Excel tạo ở [UC-36](uc-36-reconcile-production-volume.md)) chỉ cung cấp đúng bản của `StatementVersion` hiện hành khi kỳ ở trạng thái `PendingCustomerReconciliation` hoặc `Agreed`; chặn tải bản kê cũ khi kỳ đang `PendingReconciliation`, `Disputed` hoặc `PendingReReconciliation` (bản kê đã hủy).
  - **Chỉ đọc & Bảo toàn dữ liệu**: Toàn bộ truy vấn dùng `AsNoTracking`; thao tác tra cứu, lọc và tải chứng từ/bản kê không làm thay đổi dữ liệu Sản lượng hay Kỳ sản lượng.
- **Đặc tả & Schema**: [UC-58 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [UC-36](uc-36-reconcile-production-volume.md), [UC-37](uc-37-lock-production-period.md), [UC-46](uc-46-adjust-locked-production-volume.md), [UC-52](uc-52-view-customer-pending-documents.md), [UC-53](uc-53-confirm-document.md), [UC-54](uc-54-submit-document-feedback.md), [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), PB-59 (#247), [ProductionPeriod.cs](../../backend/src/Qtkd.Api/Operations/ProductionPeriod.cs), [ProductionVolume.cs](../../backend/src/Qtkd.Api/Operations/ProductionVolume.cs), [StoredAttachment.cs](../../backend/src/Qtkd.Api/Attachments/StoredAttachment.cs).
- **Triển khai**: Các endpoint `/api/v1/customer-portal/production-periods...` là thiết kế dự kiến cho Sprint 4, thống nhất prefix với `CustomerAccountsController.cs` và `CustomerPortalDocumentsController.cs`.

---

## 1. Mở mục Sản lượng dịch vụ và lọc danh sách Kỳ sản lượng (Luồng chính bước 1–2 & Ngoại lệ Auth, A1)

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

    KH->>UI: 1. Mở mục "Sản lượng dịch vụ" trên Cổng khách hàng<br/>(có thể chọn bộ lọc Hợp đồng, Kỳ sản lượng, Dịch vụ, Trạng thái đối soát)
    UI->>API: GET /api/v1/customer-portal/production-periods?contractId=&periodId=&serviceId=&reconciliationStatus=<br/>(kèm Bearer Access Token)
    API->>Guard: Xác thực scheme CustomerPortal, kiểm tra user_sessions và ICurrentCustomer

    alt Chưa đăng nhập, token hết hạn, phiên đã bị thu hồi hoặc token Người dùng nội bộ
        Guard-->>UI: 401 Unauthorized ("Phiên đăng nhập không hợp lệ hoặc không thuộc Cổng khách hàng")
        UI-->>KH: Chuyển hướng về trang Đăng nhập Cổng khách hàng
    else Tài khoản khách hàng chưa liên kết Hồ sơ Khách hàng (ICurrentCustomer.CustomerId IS NULL)
        Guard-->>UI: 403 Forbidden {code: "customer_portal.not_linked"}
        UI-->>KH: Thông báo tài khoản chưa liên kết Hồ sơ Khách hàng, hướng dẫn liên hệ Bộ phận Kinh doanh
    else Phiên Cổng khách hàng hợp lệ và đã liên kết (@customerId = ICurrentCustomer.CustomerId)
        Guard->>API: Cho qua kèm @customerId
        activate API

        API->>DB: 2. Truy vấn chỉ đọc (AsNoTracking):<br/>SELECT pp.id, pp.contract_id, c.code AS contract_code, pp.period_name, pp.period_start, pp.period_end,<br/>pp.reconciliation_status, pp.reconciliation_due_at, pp.is_locked, tổng hợp dịch vụ & số lượng từ production_volumes (truy vấn riêng theo period_id)<br/>FROM production_periods pp<br/>JOIN contracts c ON pp.contract_id = c.id<br/>WHERE c.customer_id = @customerId AND c.is_addendum = false AND c.status IN ('Approved', 'Active', 'Expired')<br/>AND EXISTS (SELECT 1 FROM production_volumes pv WHERE pv.period_id = pp.id AND (@serviceId IS NULL OR pv.service_id = @serviceId))<br/>AND (@contractId IS NULL OR pp.contract_id = @contractId)<br/>AND (@periodId IS NULL OR pp.id = @periodId)<br/>AND (@reconciliationStatus IS NULL OR pp.reconciliation_status = @reconciliationStatus)<br/>(Dùng EXISTS để không nhân bản dòng khi kỳ có nhiều sản lượng, không trả pp.warnings và pp.reconciliation_attachments)
        DB-->>API: Danh sách Kỳ sản lượng có dữ liệu + bộ lọc Hợp đồng & Dịch vụ thuộc @customerId

        alt Không có Kỳ sản lượng nào thuộc Khách hàng hoặc không khớp bộ lọc (Luồng phụ A1)
            API-->>UI: 200 OK {items: [], totalCount: 0, filterOptions: {contracts[], services[]}}
            UI-->>KH: Hiển thị thông báo "Không có dữ liệu sản lượng cho lựa chọn hiện tại", kết thúc Use Case
        else Có dữ liệu Kỳ sản lượng
            API-->>UI: 200 OK {items: [{periodId, contractId, contractCode, periodName, periodStart, periodEnd,<br/>reconciliationStatus, reconciliationDueAt, isLocked, confirmationState, serviceSummaries[]}], totalCount, filterOptions}
            UI-->>KH: Hiển thị danh sách Kỳ sản lượng kèm bộ lọc (Hợp đồng, Kỳ, Dịch vụ)<br/>và nhãn phân biệt rõ: Đã xác nhận (Agreed, kèm Đã khóa/Chưa khóa),<br/>Chờ xác nhận (PendingCustomerReconciliation), Đang cập nhật / Báo sai / Chờ đối soát lại
        end
        deactivate API
    end
```

---

## 2. Chọn kỳ xem chi tiết Sản lượng, tải Chứng từ / Bản kê và điều hướng UC-53 / UC-54 (Luồng chính bước 3–6 & Ngoại lệ A1–A4)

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

    KH->>UI: 3. Chọn một Kỳ sản lượng cần xem (có thể kèm bộ lọc Dịch vụ serviceId)

    alt Chưa chọn kỳ hoặc mã kỳ trên giao diện không hợp lệ (Luồng phụ A2)
        UI-->>KH: Thông báo yêu cầu chọn kỳ hợp lệ (quay lại bước 3)
    else Đã chọn Kỳ sản lượng (@periodId)
        UI->>API: GET /api/v1/customer-portal/production-periods/{periodId}?serviceId=<br/>(kèm Bearer Access Token)
        activate API

        API->>DB: 4a. Truy vấn chỉ đọc (AsNoTracking) Kỳ sản lượng:<br/>SELECT pp.*, c.code AS contract_code, c.name AS contract_name<br/>FROM production_periods pp<br/>JOIN contracts c ON pp.contract_id = c.id<br/>WHERE pp.id = @periodId AND c.customer_id = @customerId<br/>AND c.is_addendum = false AND c.status IN ('Approved', 'Active', 'Expired')
        DB-->>API: Bản ghi Kỳ sản lượng (hoặc null)

        alt Kỳ không tồn tại, thuộc Khách hàng khác hoặc gắn Hợp đồng nội bộ (Luồng phụ A2)
            API-->>UI: 404 Not Found / 400 Bad Request ("Kỳ sản lượng không tồn tại hoặc không thuộc quyền truy cập")
            UI-->>KH: Thông báo kỳ không hợp lệ và yêu cầu chọn lại kỳ khác (quay lại bước 3)
        else Kỳ hợp lệ thuộc Khách hàng đang đăng nhập
            API->>DB: 4b. Truy vấn chỉ đọc (AsNoTracking) các dòng Sản lượng:<br/>SELECT pv.id, pv.service_id, s.code AS service_code, s.name AS service_name,<br/>pv.occurrence_date, pv.quantity, pv.unit, pv.document_number, pv.document_date, pv.attachments<br/>FROM production_volumes pv<br/>JOIN services s ON pv.service_id = s.id<br/>WHERE pv.period_id = @periodId AND (@serviceId IS NULL OR pv.service_id = @serviceId)<br/>ORDER BY pv.occurrence_date ASC, s.code ASC
            DB-->>API: Danh sách dòng Sản lượng của kỳ

            alt Không có dữ liệu Sản lượng cho kỳ / dịch vụ được chọn (Luồng phụ A1)
                API-->>UI: 200 OK {period, volumes: [], summaryByService: []}
                UI-->>KH: Thông báo "Không có dữ liệu sản lượng cho kỳ/dịch vụ đã chọn", kết thúc Use Case
            else Có dữ liệu Sản lượng
                API->>API: Lọc tệp nội bộ trên từng pv.attachments (JSONB):<br/>chỉ giữ StoredAttachment thỏa AttachmentVisibilities.IsCustomerVisible (Visibility = 'Customer'),<br/>loại bỏ tuyệt đối tệp Visibility = 'Internal'. Ẩn pp.warnings, pp.reconciliation_attachments & thông tin nhân viên nội bộ.<br/>Xác định statementDownloadable = (reconciliationStatus IN ('PendingCustomerReconciliation', 'Agreed'))
                API-->>UI: 200 OK {period: {id, contractCode, periodName, periodStart, periodEnd, reconciliationStatus,<br/>reconciliationDueAt, isLocked, statementVersion, statementAttachments, statementDownloadable}, summaryByService[],<br/>volumes: [{id, serviceCode, serviceName, occurrenceDate, quantity, unit,<br/>documentNumber, documentDate, attachments: [chỉ tệp Visibility = Customer]}]}

                UI-->>KH: 5. Hiển thị chi tiết sản lượng theo Dịch vụ & Ngày phát sinh (số lượng, đơn vị tính,<br/>số/ngày chứng từ, chứng từ được phép xem), bảng tổng hợp theo Dịch vụ<br/>và nhãn trạng thái đối soát / khóa kỳ ở chế độ chỉ đọc

                alt Kỳ đang chờ Khách hàng xác nhận — ReconciliationStatus = 'PendingCustomerReconciliation' (Luồng phụ A3)
                    UI-->>KH: Hiển thị nổi bật trạng thái "Chờ khách hàng xác nhận"<br/>kèm lối tắt chuyển sang [UC-53] Xác nhận hồ sơ hoặc [UC-54] Phản hồi / đề nghị chỉnh sửa<br/>(sau khi hoàn tất xác nhận, quay lại UC-58 để theo dõi trạng thái mới)
                else Kỳ đã xác nhận (Agreed — Chưa khóa / Đã khóa) hoặc đang cập nhật (PendingReconciliation / Disputed / PendingReReconciliation) (Luồng phụ A4)
                    UI-->>KH: Hiển thị rõ trạng thái hiện tại ở chế độ chỉ đọc (Đã xác nhận — Chưa khóa / Đã khóa, hoặc Chưa đối soát / Báo sai / Chờ đối soát lại).<br/>Nếu phát hiện sai lệch, hướng dẫn liên hệ bộ phận Khai thác theo quy trình liên quan (UC-54 chỉ mở khi kỳ đang Chờ khách hàng đối soát)
                end

                opt 6a. Khách hàng chọn xem hoặc tải một Chứng từ đính kèm của dòng Sản lượng
                    KH->>UI: Chọn xem / tải chứng từ (volumeId, attachmentId)
                    UI->>API: GET /api/v1/customer-portal/production-periods/{periodId}/volumes/{volumeId}/attachments/{attachmentId}
                    API->>DB: Xác minh production_periods JOIN contracts thuộc @customerId,<br/>volumeId thuộc periodId, và đối chiếu attachmentId trong pv.attachments (JSONB)<br/>phải thỏa AttachmentVisibilities.IsCustomerVisible (Visibility = 'Customer')
                    DB-->>API: Metadata tệp (storagePath, fileName, contentType) hoặc null

                    alt Kỳ không thuộc @customerId, tệp là Visibility = 'Internal' hoặc không tồn tại
                        API-->>UI: 404 Not Found ("Chứng từ không khả dụng hoặc không thuộc phạm vi hiển thị")
                        UI-->>KH: Thông báo không thể mở chứng từ và không cung cấp tệp
                    else Metadata hợp lệ thuộc phạm vi Khách hàng
                        API->>Storage: OpenRead(storagePath)
                        alt IAttachmentStorage.OpenRead trả null (tệp vật lý không tồn tại hoặc ngoài thư mục lưu trữ)
                            Storage-->>API: null
                            API-->>UI: 404 Not Found ("Chứng từ không còn khả dụng")
                            UI-->>KH: Thông báo chứng từ không còn khả dụng
                        else Mở luồng đọc tệp thành công
                            Storage-->>API: Stream nội dung tệp
                            API-->>UI: 200 OK (stream nội dung tệp kèm Content-Type và Content-Disposition)
                            UI-->>KH: Mở xem trước hoặc tải xuống chứng từ
                        end
                    end
                end

                opt 6b. Khách hàng chọn tải Bản kê sản lượng đối soát của kỳ (PDF / Excel)
                    KH->>UI: Chọn "Tải bản kê sản lượng" (chọn attachmentId hoặc format=pdf|xlsx)
                    UI->>API: GET /api/v1/customer-portal/production-periods/{periodId}/statement?attachmentId=&format=pdf|xlsx
                    API->>DB: Xác minh Kỳ sản lượng thuộc @customerId và reconciliation_status IN ('PendingCustomerReconciliation', 'Agreed')<br/>đọc metadata bản kê (PDF/Excel) từ cột pp.statement_attachments (JSONB) của StatementVersion hiện hành
                    DB-->>API: Metadata bản kê hiện hành trong pp.statement_attachments (hoặc null)

                    alt Kỳ không tồn tại, không thuộc @customerId, chưa gửi đối soát (PendingReconciliation) hoặc bản kê cũ đã hủy (PendingReReconciliation / Disputed)
                        API-->>UI: 404 Not Found / 409 Conflict ("Kỳ không hợp lệ hoặc chưa có bản kê đối soát hiệu lực")
                        UI-->>KH: Thông báo bản kê không khả dụng hoặc đang được cập nhật
                    else Có bản kê hiệu lực
                        API->>Storage: OpenRead(statementStoragePath)
                        alt IAttachmentStorage.OpenRead trả null
                            Storage-->>API: null
                            API-->>UI: 404 Not Found ("Bản kê không còn khả dụng")
                            UI-->>KH: Thông báo không thể tải bản kê
                        else Mở luồng đọc bản kê thành công
                            Storage-->>API: Stream bản kê PDF / Excel
                            API-->>UI: 200 OK (stream tệp bản kê)
                            UI-->>KH: Tải xuống bản kê sản lượng của kỳ
                        end
                    end
                end
            end
        end
        deactivate API
    end

    Note over UI,DB: Mọi truy vấn UC-58 lọc cứng theo @customerId từ ICurrentCustomer (ADR 0010), chỉ đọc (AsNoTracking),<br/>lọc bỏ tuyệt đối tệp Visibility = 'Internal' (StoredAttachment) và không thay đổi dữ liệu sản lượng (PB-59).
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ theo `CONTEXT.md`**:
  - Dùng đúng các khái niệm: **Khách hàng** (`Customer`), **Tài khoản khách hàng** (`CustomerAccount`), **Cổng khách hàng**, **Phiên Cổng khách hàng** (`UserSession`, `UserType = CustomerPortal`), **Hợp đồng** (`Contract`), **Dịch vụ** (`Service`), **Đơn vị tính** (`UnitOfMeasure`), **Kỳ sản lượng** (`ProductionPeriod`), **Sản lượng** (`ProductionVolume`), **Khóa kỳ** (`ProductionPeriod.IsLocked`), **Tệp đính kèm** (`Attachment`), và đủ 5 trạng thái đối soát: **Chưa đối soát** (`PendingReconciliation`), **Chờ khách hàng đối soát** (`PendingCustomerReconciliation`), **Đã đồng ý** (`Agreed`), **Khách hàng báo sai** (`Disputed`), **Chờ đối soát lại** (`PendingReReconciliation`).
- **Đối chiếu schema & lọc tệp nội bộ (`docs/deferred.md`, `StoredAttachment.cs`)**:
  - `ProductionPeriod.cs` không có cột `CustomerId` trực tiếp nên sơ đồ luôn bắt buộc `JOIN contracts ON production_periods.contract_id = contracts.id` kèm `contracts.is_addendum = false` để lọc theo `ICurrentCustomer.CustomerId` (ADR 0010); bản kê đối soát PDF/Excel đọc từ cột `StatementAttachments` (JSONB) và hạn đối soát từ `ReconciliationDueAt` (đã có từ TASK-86). Cột `ReconciliationAttachments` lưu bằng chứng nội bộ (`AttachmentVisibilities.Internal`) nên không được trả ra Cổng khách hàng.
  - `ProductionVolume.cs` lưu cột `Attachments` dạng JSONB (`"[]"`). Áp dụng nhất quán cơ chế `StoredAttachment.Visibility` (`Customer` | `Internal`) và `AttachmentVisibilities.IsCustomerVisible` đã có từ TASK-69 (`Attachments/StoredAttachment.cs`) để lọc bỏ tệp nội bộ ở cả API chi tiết và API tải tệp.
  - Kỳ `PendingReconciliation` đã có bản ghi sản lượng được hiển thị kèm nhãn "Chưa đối soát (Đang cập nhật)" nhưng chưa mở nút xác nhận và chặn tải bản kê chính thức để khớp ngoại lệ A4 của UC-58 (*"Kỳ đang cập nhật hoặc đã khóa: hệ thống hiển thị trạng thái hiện tại"*).
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-59 (#247) & đặc tả UC-58**:
  1. **Lọc được theo hợp đồng, kỳ và dịch vụ**: hỗ trợ lọc `contractId`, `periodId`, `serviceId` (và `reconciliationStatus`) trên danh sách kỳ và lọc `serviceId` ngay trong chi tiết kỳ.
  2. **Hiển thị số lượng, đơn vị tính, trạng thái đối soát và chứng từ liên quan được phép xem**: trả đầy đủ `Quantity`, `Unit`, `OccurrenceDate`, `DocumentNumber`, `DocumentDate`, `ReconciliationStatus`, `IsLocked`, chứng từ đã lọc `Visibility = Customer` và bản kê đối soát hiện hành (khi đủ điều kiện).
  3. **Chỉ xem dữ liệu thuộc khách hàng của mình**: xác thực scheme `CustomerPortal`, kiểm tra `ICurrentCustomer.CustomerId` (phân biệt `403 customer_portal.not_linked` và A1), cô lập mọi truy vấn qua `contracts.customer_id = @customerId`.
  4. **Thể hiện rõ kỳ đã xác nhận hoặc còn chờ xác nhận**: phân biệt tường minh `Agreed` (Đã xác nhận, kèm trạng thái Khóa kỳ) với `PendingCustomerReconciliation` (Chờ xác nhận — hướng dẫn sang UC-53/UC-54 theo A3) và các trạng thái đang cập nhật / báo sai / chờ đối soát lại (A4), đồng thời bảo toàn dữ liệu chỉ đọc.
