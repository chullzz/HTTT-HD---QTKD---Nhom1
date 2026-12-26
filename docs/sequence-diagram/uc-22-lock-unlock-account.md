# [UC-22] Khóa / Mở khóa tài khoản (Sequence Diagram)

- **Actor**: Quản trị hệ thống (`SystemAdmin`, Quyền `User.Manage`)
- **Mục tiêu**: Khóa hoặc mở khóa tài khoản người dùng nội bộ (tài khoản khách hàng thuộc TASK-24.1). Khóa thu hồi tức thì mọi Phiên đăng nhập của tài khoản. Đã triển khai ở TASK-28; phần chưa làm nằm trong [deferred.md](../deferred.md).
- **Ràng buộc chính**:
  - Lý do bắt buộc (tối đa 500 ký tự), ghi vào `system_audit_logs.note`; không có cột `LockReason`.
  - Không tự khóa chính mình (A1): 409 `user.self_lock`. Không khóa người quản trị cuối cùng: 409 `user.last_admin`.
  - Hồ sơ chờ duyệt (A2): nếu người này là Người duyệt hợp lệ cuối cùng của một bước đang xử lý hoặc bước chưa tới thì chặn khóa, 409 `user.last_approver` kèm danh sách Hồ sơ. Nếu còn Người duyệt khác (danh sách chốt theo ADR 0006) thì cho khóa; precheck cảnh báo. Luồng giao lại người xử lý được hoãn.
  - Khóa chạy trong một transaction có khóa bảng `roles` (`RolePermissionAccess.LockForEditAsync`) để hai Quản trị hệ thống không cùng khóa hai Người duyệt cuối.
  - Khóa đặt `user_sessions.is_revoked = true` cho mọi phiên của tài khoản; mở khóa không khôi phục phiên cũ.
  - Không xóa cứng người dùng; mọi thao tác ghi Nhật ký thao tác (`LockUser`, `UnlockUser`) với người thực hiện, thời điểm, trạng thái trước/sau và lý do.

---

## Biểu đồ trình tự Khóa / Mở khóa tài khoản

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

    Admin->>UI: 1. Mở danh sách Người dùng, chọn một tài khoản

    alt Trường hợp 1: Khóa tài khoản (nút Khóa ẩn với chính mình)
        Admin->>UI: 2. Chọn Khóa
        UI->>API: GET /api/v1/users/{id}/lock-precheck
        API->>DB: Tìm Hồ sơ chờ duyệt mà người này là Người duyệt của bước đang xử lý hoặc bước chưa tới (suy ra từ Bước quy trình), và Bước quy trình chỉ định đích danh
        API-->>UI: 200 OK (pendingApprovals[hasOtherApprover], workflowSteps)
        alt Có Hồ sơ mà người này là Người duyệt cuối cùng
            UI-->>Admin: Báo đỏ, khóa nút xác nhận (A2)
        else Có Hồ sơ nhưng còn Người duyệt khác
            UI-->>Admin: Cảnh báo vàng, vẫn cho khóa
        end

        Admin->>UI: 3. Nhập lý do và xác nhận
        UI->>API: POST /api/v1/users/{id}/lock { reason }
        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: khóa bảng roles + kiểm tra + khóa tài khoản + thu hồi phiên + ghi nhật ký
            API->>DB: LOCK TABLE roles IN SHARE ROW EXCLUSIVE MODE
            alt Không có người dùng
                API-->>UI: 404 user.not_found
            else Thiếu lý do hoặc quá 500 ký tự
                API-->>UI: 400 user.validation_failed
            else Tự khóa / đã khóa / quản trị cuối / Người duyệt cuối
                API-->>UI: 409 user.self_lock | user.already_locked | user.last_admin | user.last_approver
            else Hợp lệ
                API->>DB: UPDATE users SET status = 'Locked', updated_at = now()
                API->>DB: UPDATE user_sessions SET is_revoked = true WHERE user_id = @id
                API->>DB: INSERT INTO system_audit_logs (action='LockUser', note=@reason, status_before, status_after)
                DB-->>API: Commit
                API-->>UI: 200 OK (UserDetails, status = Locked)
            end
        end
        UI-->>Admin: Thông báo kết quả, tải lại danh sách

    else Trường hợp 2: Mở khóa tài khoản
        Admin->>UI: 2. Chọn Mở khóa, nhập lý do và xác nhận
        UI->>API: POST /api/v1/users/{id}/unlock { reason }
        alt Tài khoản chưa bị khóa
            API-->>UI: 409 user.not_locked
        else Hợp lệ
            API->>DB: UPDATE users SET status = 'Active', failed_login_count = 0, locked_until = NULL
            API->>DB: INSERT INTO system_audit_logs (action='UnlockUser', note=@reason)
            API-->>UI: 200 OK (UserDetails, status = Active)
            UI-->>Admin: Người dùng đăng nhập lại được, phiên cũ không dùng lại
        end
    end
```
