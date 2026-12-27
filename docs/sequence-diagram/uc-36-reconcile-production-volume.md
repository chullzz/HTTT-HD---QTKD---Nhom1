# [UC-36] Đối soát sản lượng với khách hàng (Sequence Diagram)

- **Actor**: Nhân viên Khai thác, Khách hàng (qua Cổng khách hàng - [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md))
- **Mục tiêu**: Tạo bản kê Sản lượng (PDF/Excel), gửi yêu cầu đối soát tới Khách hàng, ghi nhận phản hồi Đồng ý (`Agreed`, qua [UC-53](uc-53-confirm-document.md)) hoặc Báo sai (`Disputed`, qua [UC-54](uc-54-submit-document-feedback.md)) làm căn cứ Khóa kỳ (`UC-37`) hoặc lập Bảng thanh toán sau điều chỉnh kỳ đã khóa (`UC-46`, `PAY-02`).
- **Ràng buộc chính**:
  - Chỉ thực hiện khi kỳ chưa khóa có dữ liệu, hoặc kỳ đã khóa ở trạng thái Chờ đối soát lại (`PendingReReconciliation`) sau `UC-46`.
  - Khách hàng chỉ xem và phản hồi đúng bản kê của Khách hàng gắn với phiên Cổng khách hàng (`ICurrentCustomer`), không nhận `customerId` từ tham số client (ADR 0010).
  - Phản hồi trên bản kê cũ đã bị hủy sau khi sửa sản lượng (`UC-33`/`UC-34`/`UC-46`) phải bị từ chối bằng kiểm tra `expectedVersion = StatementVersion` (A5d).
  - Nếu gửi thông báo/email thất bại sau khi đã lưu yêu cầu đối soát, trạng thái `PendingCustomerReconciliation` vẫn giữ nguyên và cho phép gửi lại hoặc tải file gửi thủ công (A4).
- **Đặc tả & Schema**: [UC-36 trong docs/suc/suc33-48.md](../suc/suc33-48.md), [UC-53](uc-53-confirm-document.md), [UC-54](uc-54-submit-document-feedback.md), PB-38, PAY-02, [ProductionPeriod.cs](../../backend/src/Qtkd.Api/Operations/ProductionPeriod.cs).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Ops as Nhân viên Khai thác
    actor Cust as Khách hàng (Portal)
    participant UI as Giao diện Web / Cổng khách hàng
    participant API as Operations & Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Notify as Outbox / Notification & Email
    end

    Ops->>UI: 1. Chọn Hợp đồng & Kỳ sản lượng cần đối soát
    UI->>API: GET /api/v1/production-periods/{periodId}/statement-preview
    API->>DB: SELECT ProductionPeriod, ProductionVolumes, Contract, Customer
    DB-->>API: Dữ liệu tổng hợp sản lượng trong kỳ
    API-->>UI: 200 OK (Bảng tổng hợp sản lượng)
    UI-->>Ops: 2. Hiển thị bảng tổng hợp sản lượng thực tế

    Ops->>UI: 3. Nhấn "Gửi yêu cầu đối soát"
    UI->>API: POST /api/v1/production-periods/{periodId}/reconcile
    activate API

    rect rgb(240, 248, 255)
        Note over API,DB: Transaction: Sinh bản kê + Lưu phiên bản đối soát + Nhật ký
        API->>API: 4. Tạo bản kê sản lượng (PDF/Excel) & tăng StatementVersion
        API->>DB: UPDATE ProductionPeriods SET ReconciliationStatus = 'PendingCustomerReconciliation',<br/>ReconciliationLog = append(phiên bản mới)
        API->>DB: INSERT SystemAuditLogs (Action = 'SendProductionReconciliation')
        DB-->>API: Commit
    end

    API->>Notify: Phát sự kiện Notification & Email kèm bản kê tới Khách hàng
    alt Gửi thông báo / Email thất bại (UC-36 A4)
        Notify-->>API: Lỗi gửi thông báo
        API-->>UI: 200 OK (Trạng thái đã chuyển Chờ đối soát + cảnh báo lỗi gửi mail, nút Tải file / Gửi lại)
    else Gửi thành công
        API-->>UI: 200 OK (Trạng thái Chờ khách hàng đối soát)
    end
    deactivate API

    alt Kênh chính: Khách hàng phản hồi trên Cổng khách hàng (ADR 0010, UC-53 / UC-54)
        Cust->>UI: 5. Đăng nhập Cổng khách hàng, mở bản kê từ danh sách chờ xử lý (UC-52) & chọn "Đồng ý" hoặc "Báo sai"
        alt Chọn "Đồng ý" (Xác nhận hồ sơ — UC-53)
            UI->>API: POST /api/v1/customer-portal/pending-documents/ProductionPeriod/{periodId}/confirm<br/>Headers: Idempotency-Key — Body: {expectedVersion: StatementVersion, note?}
            activate API
            API->>DB: Kiểm tra ICurrentCustomer (đúng Khách hàng), ReconciliationStatus = 'PendingCustomerReconciliation'<br/>và khớp StatementVersion = expectedVersion
            alt Phản hồi trên bản kê cũ đã bị hủy sau UC-33/34/46 (UC-36 A5d)
                API-->>UI: 409 Conflict (Bản kê đã hết hiệu lực, vui lòng chờ bản kê mới)
            else Bản kê hợp lệ
                API->>DB: UPDATE ReconciliationStatus = 'Agreed', ghi ReconciliationLog & SystemAuditLog
                alt Kỳ đã khóa, đối soát lại sau UC-46 (UC-36 A7)
                    API->>Notify: Đánh dấu đủ điều kiện lập Bảng thanh toán & báo Nhân viên Kế toán
                else Kỳ chưa khóa (bước 6-7)
                    API->>Notify: Đánh dấu đủ điều kiện Khóa kỳ (UC-37), báo NV Khai thác & TP Khai thác
                end
                API-->>UI: 200 OK
            end
            deactivate API
        else Chọn "Báo sai" (Phản hồi / đề nghị chỉnh sửa — UC-54)
            UI->>API: POST /api/v1/customer-portal/pending-documents/ProductionPeriod/{periodId}/feedback<br/>Headers: Idempotency-Key — Body: {feedbackType, content, expectedVersion: StatementVersion, files[]}
            activate API
            API->>DB: Kiểm tra ICurrentCustomer (đúng Khách hàng), ReconciliationStatus = 'PendingCustomerReconciliation'<br/>và khớp StatementVersion = expectedVersion
            alt Phản hồi trên bản kê cũ đã bị hủy sau UC-33/34/46 (UC-36 A5d)
                API-->>UI: 409 Conflict (Bản kê đã hết hiệu lực, vui lòng chờ bản kê mới)
            else Bản kê hợp lệ
                API->>DB: INSERT customer_requests (RequestType = 'DocumentFeedback', mã YC-YYYY-NNNN, kèm tệp minh chứng)<br/>và UPDATE ReconciliationStatus = 'Disputed', ghi ReconciliationLog & SystemAuditLog (UC-36 A5a)
                API->>Notify: Thông báo Nhân viên Khai thác (sửa theo UC-34 nếu chưa khóa, hoặc UC-46 nếu đã khóa)
                API-->>UI: 201 Created (mã tiếp nhận YC-YYYY-NNNN)
            end
            deactivate API
        end
    else Kênh phụ: Ghi nhận xác nhận thủ công qua Email/Văn bản ngoài (UC-36 A5b)
        Ops->>UI: Đính kèm tệp xác nhận & chọn "Ghi nhận KH đồng ý" / "Ghi nhận KH báo sai"
        UI->>API: POST /api/v1/production-periods/{periodId}/reconcile-manual {Decision, Note, Attachments}
        API->>DB: Cập nhật ReconciliationStatus, lưu tệp xác nhận, ghi ReconciliationLog & SystemAuditLog
        API-->>UI: 200 OK
    else Quá hạn Khách hàng không phản hồi (UC-36 A5c)
        Notify->>DB: Job kiểm tra kỳ PendingCustomerReconciliation quá hạn
        Notify->>Cust: Gửi nhắc phản hồi đối soát
        Notify->>Ops: Thông báo để liên hệ trực tiếp & ghi nhận theo kênh phụ A5b
    end
```

## Ghi chú đối chiếu đặc tả

- `ProductionPeriod.ReconciliationStatus` trong schema hiện tại mặc định là `PendingReconciliation`; các trạng thái trong sơ đồ (`PendingCustomerReconciliation`, `Agreed`, `Disputed`, `PendingReReconciliation`) đã được ghi nhận trong `CONTEXT.md` và triển khai đầy đủ ở TASK-86.
- Nhánh Khách hàng phản hồi trên Cổng khách hàng dùng thống nhất bộ endpoint `/api/v1/customer-portal/pending-documents/ProductionPeriod/{periodId}/confirm` ([UC-53](uc-53-confirm-document.md)) và `/feedback` ([UC-54](uc-54-submit-document-feedback.md)) khớp với prefix `/api/v1/customer-portal/...` của `CustomerAccountsController.cs`. Phản hồi "Báo sai" lưu bản ghi riêng trong `customer_requests` (`RequestType = 'DocumentFeedback'`, mã `YC-YYYY-NNNN`) để Khách hàng tra cứu được trạng thái tiếp nhận qua `/api/v1/customer-portal/feedbacks`.
- Cơ chế Outbox/Notification dùng lại bảng `outbox_events` và `notifications` theo [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md) (hiện đang hoãn worker gửi đi theo `docs/deferred.md`).
