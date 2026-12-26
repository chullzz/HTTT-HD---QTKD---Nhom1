# [UC-04] Xem hồ sơ chờ xử lý (Sequence Diagram)

- **Actor**: Người duyệt (`Approver` - Nhân viên Pháp chế, Ban Giám đốc, Trưởng phòng Kế toán)
- **Mục tiêu**: Xem danh sách các hồ sơ được giao đích danh cho mình ở bước hiện tại theo nguyên tắc phân quyền APR-01, mở xem chi tiết hồ sơ, tiến độ và lịch sử xử lý.
- **Ràng buộc chính**: APR-01 (giao đích danh theo người xử lý cụ thể), APR-02 (kiểm soát race condition / hồ sơ đã xử lý), phân quyền theo ngữ cảnh.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Approver as Người duyệt (Pháp chế / BGĐ / Kế toán)
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    Approver->>UI: 1. Chọn menu "Hồ sơ chờ xử lý" (hoặc nhấn từ Notification)
    UI->>API: GET /api/v1/approvals/pending (Kèm Bearer Token của Approver)
    activate API

    API->>DB: SELECT ai.Id, c.Code, c.DocumentType, cust.Name, ai.SubmittedAt, s.StepOrder<br/>FROM ApprovalInstances ai<br/>JOIN ApprovalSteps s ON ai.Id = s.InstanceId<br/>WHERE s.ApproverId = @CurrentUserId AND s.Status = 'Pending' (Tuân thủ APR-01)
    DB-->>API: Trả về danh sách hồ sơ được giao đích danh
    API-->>UI: 200 OK (Danh sách hồ sơ chờ xử lý)
    deactivate API

    alt Danh sách rỗng
        UI-->>Approver: Hiển thị thông báo "Không có hồ sơ cần xử lý"
    else Có hồ sơ chờ xử lý
        UI-->>Approver: 3. Hiển thị danh sách: Mã hồ sơ, Khách hàng, Ngày gửi, Bước hiện tại, Thời gian chờ
        
        Approver->>UI: 4. Lọc / Tìm kiếm và click chọn 01 hồ sơ
        UI->>API: GET /api/v1/approvals/{instanceId}/details
        activate API

        API->>DB: Truy vấn chi tiết hợp đồng, file đính kèm, lịch sử các bước đã qua, nhận xét
        DB-->>API: Trả về chi tiết hồ sơ & bước xử lý
        
        API->>API: Kiểm tra phân quyền theo ngữ cảnh (Contextual authorization)
        alt Người dùng không có quyền truy cập hồ sơ
            API-->>UI: 403 Forbidden
            UI-->>Approver: Từ chối truy cập
        else Hồ sơ đã được duyệt bởi người khác trong lúc xem (APR-02)
            API-->>UI: 200 OK (IsReadOnly = true, StatusMessage = "Hồ sơ đã được xử lý")
            UI-->>Approver: Hiển thị chế độ chỉ đọc (Read-only), ẩn các nút duyệt
        else Người dùng là Người duyệt hợp lệ tại bước hiện tại
            API-->>UI: 200 OK (Chi tiết hồ sơ, Tiến độ, History, IsActionable = true)
            deactivate API
            UI-->>Approver: 6. Hiển thị đầy đủ thông tin, lịch sử thay đổi & các nút thao tác ("Đồng ý", "Từ chối", "Yêu cầu chỉnh sửa")
        end
    end
```
