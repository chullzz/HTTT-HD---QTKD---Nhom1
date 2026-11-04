# [UC-03] Gửi hồ sơ trình duyệt (Sequence Diagram)

- **Actor**: Người phụ trách (`Owner` - Nhân viên Kinh doanh, Nhân viên Kế toán)
- **Mục tiêu**: Khởi tạo Lượt duyệt (`ApprovalInstance`) mới theo phiên bản Quy trình phê duyệt đang kích hoạt, chuyển trạng thái hồ sơ sang Chờ duyệt (`PendingApproval`), khóa chỉnh sửa và thông báo cho Người duyệt bước 1.
- **Ràng buộc chính**: CTR-02 (đủ điều kiện gửi duyệt), Idempotency-Key, kiểm tra không có lượt duyệt đang chạy, Transactional Outbox Pattern cho Notification Service (APR-07).

```mermaid
sequenceDiagram
    autonumber
    actor Owner as Người phụ trách (NVKD / Kế toán)
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Background Outbox Worker
    participant NS as Notification Service

    Owner->>UI: 1. Mở chi tiết hồ sơ & nhấn "Gửi trình duyệt"
    UI->>API: GET /api/v1/workflows/preview?documentType=Contract
    API->>DB: Truy vấn quy trình phê duyệt đang kích hoạt (Active WorkflowDefinition)
    DB-->>API: Danh sách các bước duyệt cấu hình
    API-->>UI: 200 OK (Tóm tắt các bước duyệt sắp tới)
    UI-->>Owner: 2. Hiển thị Popup xác nhận quy trình duyệt & ô ghi chú

    Owner->>UI: 3. Nhập ghi chú (tùy chọn) & xác nhận gửi
    UI->>API: POST /api/v1/contracts/{id}/submit (Notes + Idempotency-Key)
    activate API

    API->>DB: SELECT Contract, Customer, Attachments, ActiveApprovalInstances
    DB-->>API: Dữ liệu hồ sơ và trạng thái hiện tại

    alt Hồ sơ không ở trạng thái "Draft" hoặc "RevisionRequested"
        API-->>UI: 400 Bad Request (Hồ sơ không ở trạng thái được phép gửi duyệt)
        UI-->>Owner: Báo lỗi và khóa nút gửi duyệt
    else Đang có một Lượt duyệt (ApprovalInstance) khác đang chạy (Double submit)
        API-->>UI: 409 Conflict (Hồ sơ đang trong tiến trình phê duyệt khác)
        UI-->>Owner: Cảnh báo hồ sơ đã được gửi duyệt trước đó
    else Chưa cấu hình quy trình phê duyệt kích hoạt cho loại hồ sơ
        API-->>UI: 422 Unprocessable Entity (Chưa có quy trình duyệt đang kích hoạt)
        UI-->>Owner: Thông báo liên hệ Quản trị hệ thống cấu hình quy trình
    else Không đạt điều kiện gửi duyệt CTR-02 (Thiếu file bắt buộc / KH không hợp lệ / Hiệu lực sai)
        API-->>UI: 400 Bad Request (Danh sách điều kiện CTR-02 chưa đạt)
        UI-->>Owner: Liệt kê chi tiết các điều kiện bắt buộc còn thiếu
    else Đạt toàn bộ điều kiện gửi duyệt
        API->>API: Xác định Người duyệt đích danh ở Bước 1 (theo cấu hình quy trình)
        alt Không xác định được người xử lý Bước 1 (Tài khoản bị khóa / xóa)
            API-->>UI: 500 Internal Error (Lỗi phân bổ người xử lý Bước 1)
            UI-->>Owner: Thông báo lỗi cấu hình phân quyền người duyệt
        else Xác định được người xử lý Bước 1
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: Khởi tạo Lượt duyệt + Khóa hồ sơ + Outbox Event
                API->>DB: INSERT INTO ApprovalInstances (DocumentId, Status='InProgress', CurrentStep=1)
                API->>DB: INSERT INTO ApprovalSteps (InstanceId, StepOrder=1, ApproverId, Status='Pending')
                API->>DB: UPDATE Contracts SET Status = 'PendingApproval' WHERE Id = @Id (Khóa chỉnh sửa)
                API->>DB: INSERT INTO AuditLogs (UserId, Action='SubmitDocument', ...)
                API->>DB: INSERT INTO OutboxEvents (EventType='DocumentSubmitted', Payload=..., Status='Ready')
                DB-->>API: Giao dịch thành công (Commit)
            end

            API-->>UI: 200 OK (Trạng thái mới: PendingApproval + Tiến độ các bước)
            deactivate API
            UI-->>Owner: Thông báo gửi duyệt thành công, hiển thị người đang xử lý và tiến trình

            par Xử lý gửi thông báo bất đồng bộ qua Outbox Pattern (APR-07)
                Worker->>DB: Quét OutboxEvents chưa gửi
                DB-->>Worker: Lấy sự kiện DocumentSubmitted
                Worker->>NS: Gửi thông báo "Có hồ sơ cần xử lý" tới Người duyệt Bước 1
                alt Notification Service phản hồi thành công
                    Worker->>DB: Đánh dấu OutboxEvents = 'Processed'
                else Notification Service gặp sự cố
                    Worker->>Worker: Giữ sự kiện trong Outbox để Retry định kỳ sau
                end
            end
        end
    end
```
