# [UC-22] Khóa / Mở khóa tài khoản (Sequence Diagram)

- **Actor**: Quản trị hệ thống (`SystemAdmin`)
- **Mục tiêu**: Khóa hoặc mở khóa tài khoản của người dùng nội bộ hoặc tài khoản khách hàng. Bảo đảm tính liên tục của quy trình phê duyệt khi khóa tài khoản (cảnh báo và bắt buộc chuyển giao hồ sơ dở dang cho người thay thế trước khi khóa), đồng thời vô hiệu hóa tức thì toàn bộ phiên đăng nhập của tài khoản bị khóa.
- **Ràng buộc chính**:
  - Không cho phép Quản trị viên tự khóa tài khoản của chính mình (A1).
  - Kiểm tra các ràng buộc trách nhiệm phê duyệt (A2): Nếu người dùng đang là Người duyệt ở bước hiện tại của bất kỳ hồ sơ chờ duyệt nào (`ApprovalInstances`), hệ thống bắt buộc Quản trị viên phải phân công người duyệt thay thế hợp lệ trước khi hoàn tất việc khóa tài khoản.
  - Vô hiệu hóa phiên: Ngay khi tài khoản bị khóa, toàn bộ mã thông báo phiên làm việc (`RefreshTokens`) của người dùng bị thu hồi ngay lập tức trên máy chủ.
  - Không xóa cứng người dùng trong cơ sở dữ liệu để duy trì tính toàn vẹn của Nhật ký truy vết (`AuditLog`, mục 4.10).
  - Ghi Nhật ký thao tác đầy đủ thông tin: Người thực hiện, thời điểm, trạng thái trước và sau, lý do thực hiện.

---

## Biểu đồ trình tự Khóa / Mở khóa tài khoản

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Quản trị hệ thống
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Background Outbox Worker
    participant NS as Notification Service

    Admin->>UI: 1. Mở danh sách Người dùng / Khách hàng, chọn một tài khoản
    
    alt Trường hợp 1: Thao tác Khóa tài khoản
        Admin->>UI: 2. Chọn chức năng Khóa tài khoản
        
        alt Quản trị viên tự chọn khóa chính mình (A1)
            UI-->>Admin: Báo lỗi: Bạn không được phép tự khóa tài khoản của chính mình
        else Tài khoản hợp lệ để kiểm tra khóa
            UI->>API: GET /api/v1/users/{id}/lock-precheck
            
            API->>DB: Kiểm tra hồ sơ chờ duyệt mà tài khoản đang giữ và phiên ký đang tham gia
            DB-->>API: Danh sách hồ sơ đang giữ xử lý (nếu có)
            
            alt Tài khoản đang giữ hồ sơ chờ duyệt (A2)
                API-->>UI: 200 OK (HasPendingTasks = true, Danh sách hồ sơ bị ảnh hưởng)
                UI-->>Admin: Hiển thị cảnh báo: Người dùng đang giữ X hồ sơ chờ duyệt, yêu cầu phân công lại
                
                Admin->>UI: 3. Chọn Người duyệt thay thế (cùng vai trò) cho từng hồ sơ và nhập Lý do khóa
                Admin->>UI: 4. Xác nhận chuyển giao hồ sơ và khóa tài khoản
                
                UI->>API: POST /api/v1/users/{id}/lock (Reason, Reassignments)
                
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: Chuyển giao hồ sơ + Khóa tài khoản + Thu hồi phiên
                    API->>DB: Cập nhật người duyệt mới cho các bước hồ sơ dở dang
                    API->>DB: INSERT INTO OutboxEvents (EventType='ReassignApprovalStep_NotifyNewApprover')
                    API->>DB: UPDATE Users SET Status = 'Locked', LockReason = @Reason, UpdatedAt = now()
                    API->>DB: UPDATE RefreshTokens SET IsRevoked = true WHERE UserId = @id
                    API->>DB: INSERT INTO AuditLogs (Action='LockAccount', Reason=@Reason, ReassignedCount)
                    DB-->>API: Giao dịch thành công (Commit)
                end
                
                API-->>UI: 200 OK (Khóa tài khoản và chuyển giao hồ sơ thành công)
                UI-->>Admin: Thông báo khóa tài khoản và chuyển giao hồ sơ thành công
                
                par Gửi thông báo chuyển giao hồ sơ qua Outbox (APR-07)
                    Worker->>DB: Lấy sự kiện ReassignApprovalStep
                    Worker->>NS: Gửi thông báo Có hồ sơ mới được giao tới Người duyệt thay thế
                    Worker->>DB: Đánh dấu OutboxEvents đã xử lý
                end
            else Tài khoản không giữ hồ sơ chờ duyệt nào
                API-->>UI: 200 OK (HasPendingTasks = false)
                UI-->>Admin: Hiển thị hộp thoại xác nhận khóa, yêu cầu nhập lý do
                
                Admin->>UI: Nhập lý do khóa và nhấn Xác nhận
                UI->>API: POST /api/v1/users/{id}/lock (Reason)
                
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: Khóa tài khoản + Thu hồi toàn bộ phiên
                    API->>DB: UPDATE Users SET Status = 'Locked', LockReason = @Reason, UpdatedAt = now()
                    API->>DB: UPDATE RefreshTokens SET IsRevoked = true WHERE UserId = @id
                    API->>DB: INSERT INTO AuditLogs (Action='LockAccount', Reason=@Reason)
                    DB-->>API: Giao dịch thành công (Commit)
                end
                
                API-->>UI: 200 OK (Tài khoản đã chuyển sang trạng thái Đã khóa)
                UI-->>Admin: Thông báo khóa tài khoản thành công, cập nhật trạng thái trên danh sách
            end
        end

    else Trường hợp 2: Thao tác Mở khóa tài khoản
        Admin->>UI: 2. Chọn chức năng Mở khóa tài khoản
        UI-->>Admin: Yêu cầu nhập lý do mở khóa và xác nhận
        
        Admin->>UI: 3. Nhập lý do mở khóa và nhấn Xác nhận
        UI->>API: POST /api/v1/users/{id}/unlock (Reason)
        
        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: Mở khóa tài khoản + Đặt lại bộ đếm đăng nhập sai
            API->>DB: UPDATE Users SET Status = 'Active', LockReason = NULL, FailedLoginAttempts = 0, LockedUntil = NULL, UpdatedAt = now()
            API->>DB: INSERT INTO AuditLogs (Action='UnlockAccount', Reason=@Reason)
            DB-->>API: Giao dịch thành công (Commit)
        end
        
        API-->>UI: 200 OK (Tài khoản đã được kích hoạt lại)
        UI-->>Admin: Thông báo mở khóa tài khoản thành công, người dùng có thể đăng nhập lại bình thường
    end
```
