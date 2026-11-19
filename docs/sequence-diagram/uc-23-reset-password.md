# [UC-23] Đặt lại mật khẩu (Sequence Diagram)

- **Actor**: Quản trị hệ thống (`SystemAdmin`)
- **Mục tiêu**: Thiết lập lại mật khẩu cho tài khoản người dùng nội bộ hoặc khách hàng bằng cách sinh mật khẩu tạm ngẫu nhiên, lưu dạng băm bảo mật, đánh dấu cờ bắt buộc đổi mật khẩu khi đăng nhập, vô hiệu hóa toàn bộ phiên làm việc cũ và gửi thông tin mật khẩu tạm qua email.
- **Ràng buộc chính**:
  - Tiền điều kiện trạng thái: Tài khoản cần đặt lại mật khẩu phải ở trạng thái Đang hoạt động (`Active`). Nếu tài khoản đang bị Khóa (`Locked`), hệ thống bắt buộc Quản trị viên phải mở khóa tài khoản trước qua UC-22 (A1).
  - Bảo mật mật khẩu: Mật khẩu tạm chỉ được lưu dưới dạng băm (BCrypt / Argon2 / PBKDF2). Hệ thống tuyệt đối không lưu mật khẩu thô trong cơ sở dữ liệu hay trong Nhật ký thao tác (`AuditLog`).
  - Cờ đổi mật khẩu: Đặt cờ `MustChangePassword = true` để bắt buộc người dùng đổi sang mật khẩu riêng ở lần đăng nhập đầu tiên (UC-24, A5 của UC-07.2).
  - Thu hồi phiên: Vô hiệu hóa toàn bộ Refresh Token đang hoạt động của người dùng để ngăn chặn truy cập trái phép từ các phiên đăng nhập cũ.
  - Gửi email tin cậy: Sử dụng `Transactional Outbox Pattern` (lưu sự kiện gửi mail vào `OutboxEvents` cùng giao dịch đặt lại mật khẩu) để việc gửi email thất bại tạm thời (A5) không làm hỏng dữ liệu nghiệp vụ.

---

## Biểu đồ trình tự Đặt lại mật khẩu

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Quản trị hệ thống
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Background Outbox Worker
    participant Email as Dịch vụ Email (SMTP)

    Admin->>UI: 1. Mở danh sách Người dùng / Khách hàng, chọn một tài khoản
    Admin->>UI: 2. Nhấn chọn chức năng Đặt lại mật khẩu (Reset password)

    UI->>API: GET /api/v1/users/{id}/reset-password-preview
    API->>DB: Kiểm tra trạng thái tài khoản User theo Id
    DB-->>API: Trạng thái User (Status, FullName, Email)

    alt Tài khoản đang bị Khóa qua UC-22 (Status = Locked) (A1)
        API-->>UI: 400 Bad Request (Tài khoản đang bị khóa, cần mở khóa trước)
        UI-->>Admin: Báo lỗi: Tài khoản đang bị khóa. Vui lòng mở khóa tài khoản trước khi đặt lại mật khẩu
    else Tài khoản đang hoạt động (Status = Active)
        API-->>UI: 200 OK (Họ tên, Email của tài khoản)
        UI-->>Admin: 3. Hiển thị hộp thoại xác nhận đặt lại mật khẩu cho người dùng

        Admin->>UI: 4. Nhấn nút Xác nhận đặt lại mật khẩu
        UI->>API: POST /api/v1/users/{id}/reset-password

        API->>API: Sinh mật khẩu tạm ngẫu nhiên đạt tiêu chuẩn bảo mật (chữ hoa, số, ký tự đặc biệt)
        API->>API: Băm mật khẩu tạm bằng thuật toán băm một chiều bảo mật (PasswordHash)

        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: Cập nhật mật khẩu băm + Thu hồi phiên cũ + Ghi Outbox
            API->>DB: UPDATE Users SET PasswordHash = @TempPasswordHash, MustChangePassword = true, FailedLoginAttempts = 0, LockedUntil = NULL, UpdatedAt = now()
            API->>DB: UPDATE RefreshTokens SET IsRevoked = true WHERE UserId = @id
            API->>DB: INSERT INTO AuditLogs (Action='ResetPassword', TargetUserId=@id, ExecutorId=@AdminId)
            API->>DB: INSERT INTO OutboxEvents (EventType='SendTemporaryPasswordEmail', RecipientEmail=@Email, Payload=..., Status='Ready')
            DB-->>API: Giao dịch thành công (Commit)
        end

        API-->>UI: 200 OK (Đặt lại mật khẩu thành công)
        UI-->>Admin: 5. Thông báo đặt lại mật khẩu thành công, email chứa mật khẩu tạm đang được gửi đến người dùng

        par Xử lý gửi email mật khẩu tạm qua Background Outbox Worker
            Worker->>DB: Quét OutboxEvents lấy sự kiện SendTemporaryPasswordEmail
            DB-->>Worker: Dữ liệu sự kiện gửi email mật khẩu tạm
            Worker->>Email: Gửi email chứa mật khẩu tạm và hướng dẫn đăng nhập đổi mật khẩu
            
            alt Gửi email thành công
                Worker->>DB: Đánh dấu OutboxEvents = 'Processed'
            else Gửi email thất bại do sự cố mạng hoặc máy chủ thư (A5)
                Worker->>DB: Đánh dấu OutboxEvents = 'Failed', lưu nhật ký lỗi để thử lại định kỳ
                Note over Worker: Mật khẩu tạm đã lưu an toàn, Quản trị viên có thể thực hiện lại use case nếu cần
            end
        end
    end
```
