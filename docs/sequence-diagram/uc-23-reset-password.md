# [UC-23] Đặt lại mật khẩu (Sequence Diagram)

- **Actor**: Quản trị hệ thống (`SystemAdmin`, Quyền `User.Manage`)
- **Mục tiêu**: Cấp Mật khẩu tạm ngẫu nhiên cho tài khoản người dùng nội bộ, lưu dạng băm, bắt buộc đổi mật khẩu ở lần đăng nhập kế tiếp và thu hồi mọi Phiên đăng nhập cũ. Đã triển khai ở TASK-28.
- **Ràng buộc chính**:
  - Tài khoản đang bị Khóa (`Locked`) thì không đặt lại được (A1): 409 `user.locked`, cần mở khóa trước qua UC-22.
  - Quản trị hệ thống không tự đặt lại mật khẩu của chính mình (A1.1): 409 `user.self_reset`, dùng Đổi mật khẩu (UC-24).
  - Mật khẩu tạm 12 ký tự, đạt `PasswordPolicy`, sinh bằng bộ sinh số ngẫu nhiên mật mã. Chỉ lưu bản băm; không ghi vào log hay Nhật ký thao tác.
  - Đặt `must_change_password = true`, xóa `failed_login_count` và `locked_until`, đặt `user_sessions.is_revoked = true` cho mọi phiên của tài khoản.
  - Chưa có Outbox/email: API trả mật khẩu tạm đúng một lần cho Quản trị hệ thống với `Cache-Control: no-store` ([ADR 0011](../adr/0011-mat-khau-tam-hien-mot-lan-cho-quan-tri.md)); gửi email (bước 5, A5) được hoãn.
  - Nhật ký thao tác ghi `ResetPassword` (người thực hiện, thời điểm, đối tượng).

---

## Biểu đồ trình tự Đặt lại mật khẩu

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Admin as Quản trị hệ thống
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    Admin->>UI: 1. Mở danh sách Người dùng, chọn Đặt lại mật khẩu cho một tài khoản đang hoạt động
    UI-->>Admin: 2. Hộp thoại xác nhận (họ tên, email)
    Admin->>UI: 3. Xác nhận
    UI->>API: POST /api/v1/users/{id}/reset-password

    alt Không có người dùng
        API-->>UI: 404 user.not_found
    else Tự đặt lại mật khẩu của chính mình (A1.1)
        API-->>UI: 409 user.self_reset
        UI-->>Admin: Hướng dẫn dùng Đổi mật khẩu (UC-24)
    else Tài khoản đang bị Khóa (A1)
        API-->>UI: 409 user.locked
        UI-->>Admin: Báo cần mở khóa tài khoản trước
    else Tài khoản đang hoạt động
        API->>API: Sinh Mật khẩu tạm, băm một chiều (IPasswordHasher)
        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: cập nhật mật khẩu + thu hồi phiên + ghi nhật ký
            API->>DB: UPDATE users SET password_hash = @hash, must_change_password = true, failed_login_count = 0, locked_until = NULL
            API->>DB: UPDATE user_sessions SET is_revoked = true WHERE user_id = @id
            API->>DB: INSERT INTO system_audit_logs (action='ResetPassword', không chứa mật khẩu)
            DB-->>API: Commit
        end
        API-->>UI: 200 OK { temporaryPassword } (Cache-Control: no-store)
        UI-->>Admin: 4. Hiển thị mật khẩu tạm một lần, có nút sao chép. Đóng hộp thoại thì xóa khỏi state
        Note over Admin: Admin chuyển mật khẩu<br/>cho nhân viên,<br/>nhân viên đăng nhập<br/>bị ép sang màn<br/>đổi mật khẩu (UC-24)
    end
```
