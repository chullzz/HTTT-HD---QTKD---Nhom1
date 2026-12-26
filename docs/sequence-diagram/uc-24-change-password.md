# [UC-24] Đổi mật khẩu cá nhân (Sequence Diagram)

- **Actor**: Người dùng nội bộ đã đăng nhập
- **Mục tiêu**: Người dùng tự đổi mật khẩu; mật khẩu mới được lưu dạng băm, mật khẩu cũ hết hiệu lực, các phiên đăng nhập khác bị vô hiệu và cờ bắt buộc đổi mật khẩu (nếu có) được bỏ.
- **Ràng buộc chính**: PB-26 (phải nhập đúng mật khẩu cũ; mật khẩu mới đủ mạnh thì lưu được; sai thì có thông báo); UC-24 A1, A3, A4.1, A4.2; không ghi mật khẩu vào Nhật ký thao tác; mật khẩu mới phải khác mật khẩu hiện tại và khớp ô nhập lại.
- **Đặc tả**: [UC-24 trong docs/suc/suc17-32.md](../suc/suc17-32.md), PB-26.
- **Ghi chú chung**: Endpoint đổi mật khẩu chỉ yêu cầu đăng nhập, không yêu cầu Quyền quản trị. Người dùng đang dùng mật khẩu tạm (`must_change_password = true`) chỉ được gọi endpoint này và endpoint đăng xuất cho tới khi đổi xong (UC-24 A1).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NV as Người dùng nội bộ
    participant UI as Giao diện Web (Frontend)
    participant Auth as Middleware xác thực (JWT)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    Note over NV,UI: Đăng nhập bằng mật khẩu tạm: API trả mustChangePassword = true,<br/>giao diện tự chuyển tới form đổi mật khẩu và không cho bỏ qua (A1)
    NV->>UI: 1. Chọn "Đổi mật khẩu"<br/>(hoặc được tự chuyển tới khi đang dùng mật khẩu tạm)
    UI-->>NV: 2. Form: Mật khẩu hiện tại, Mật khẩu mới, Nhập lại mật khẩu mới

    NV->>UI: 3. Nhập thông tin, nhấn "Lưu"
    UI->>API: POST /api/v1/auth/change-password<br/>{currentPassword, newPassword, confirmPassword} + Bearer access token
    API->>Auth: Chuyển request
    activate Auth
    Auth->>Auth: Kiểm tra chữ ký, hạn token, phiên chưa bị thu hồi,<br/>đọc user_id và session_id từ claim
    alt Token không hợp lệ hoặc phiên đã bị thu hồi
        Auth-->>UI: 401 Unauthorized
        UI-->>NV: Chuyển về trang đăng nhập
    else Token hợp lệ
        Auth->>API: Cho qua (không yêu cầu Quyền quản trị)
        deactivate Auth
        activate API
        API->>DB: SELECT password_hash, must_change_password FROM users WHERE id = @currentUserId<br/>FOR UPDATE (khoá hàng người dùng)
        DB-->>API: Mật khẩu đã băm, cờ bắt buộc đổi mật khẩu
        API->>API: 4a. So khớp mật khẩu hiện tại với password_hash
        alt Mật khẩu hiện tại không đúng (A4.1)
            API-->>UI: 400 Bad Request ("Mật khẩu hiện tại không đúng")
            UI-->>NV: Báo lỗi tại ô Mật khẩu hiện tại, giữ dữ liệu, quay lại bước 3
        else Mật khẩu hiện tại đúng
            API->>API: 4b. Kiểm tra mật khẩu mới: khác mật khẩu hiện tại,<br/>đạt chính sách độ mạnh tối thiểu, khớp ô nhập lại
            alt Mật khẩu mới không đạt hoặc không khớp (A4.2)
                API-->>UI: 400 Bad Request (chỉ rõ yêu cầu chưa đạt và trường lỗi)
                UI-->>NV: Hiển thị yêu cầu độ mạnh, giữ dữ liệu, quay lại bước 3
            else Mật khẩu mới hợp lệ
                API->>API: 5a. Băm mật khẩu mới
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: đổi mật khẩu + thu hồi phiên khác + Nhật ký thao tác<br/>Khoá hàng users khiến yêu cầu đổi mật khẩu và làm mới phiên phải xếp hàng
                    API->>DB: UPDATE users SET password_hash = @newHash,<br/>must_change_password = false, updated_at = now()<br/>WHERE id = @currentUserId
                    API->>DB: UPDATE user_sessions SET is_revoked = true<br/>WHERE user_id = @currentUserId AND id khác @currentSessionId
                    API->>DB: INSERT INTO system_audit_logs<br/>(Action='ChangePassword', EntityType='User',<br/>ChangesJson={Before: '••••••', After: '••••••'}, IpAddress)
                    DB-->>API: Commit
                end
                API-->>UI: 200 OK
                UI-->>NV: 6. Thông báo đổi mật khẩu thành công,<br/>giữ phiên hiện tại, các thiết bị khác phải đăng nhập lại
            end
        end
        deactivate API
    end

    Note over UI,DB: Không trả mật khẩu trong response và không ghi mật khẩu (kể cả dạng băm mới) vào Nhật ký thao tác.<br/>Khi must_change_password = true, mọi API khác bị chặn cho tới khi đổi mật khẩu xong (A1).<br/>Trong lúc dùng mật khẩu tạm, giao diện lấy thông tin phiên qua GET /api/me và vẫn làm mới token qua<br/>POST /api/v1/auth/refresh-token. Lượt làm mới này cũng khoá hàng users nên không tạo được phiên sống sót sau khi đổi mật khẩu.
```

## Ghi chú đối chiếu đặc tả

- Chính sách độ mạnh tối thiểu do nhóm quy định (UC-07.1 ghi "chính sách mật khẩu tự quy định"): từ 8 đến 100 ký tự, có chữ hoa, chữ thường, chữ số và ký tự đặc biệt. Kiểm tra ở cả giao diện và API; API là nơi quyết định. Hai bên dùng cùng cách phân loại Unicode: chữ hoa `Lu`, chữ thường `Ll`, chữ số `Nd`, ký tự đặc biệt là ký tự không thuộc `L` và không thuộc `Nd`.
- Chỉ thu hồi các phiên **khác** (`id <> @currentSessionId`) để người dùng không bị đăng xuất ngay sau khi đổi mật khẩu; các phiên còn lại phải đăng nhập lại. `currentSessionId` lấy từ claim `sessionId` của access token qua `ICurrentUser`, không băm lại token ở controller.
- Yêu cầu đổi mật khẩu và yêu cầu làm mới phiên cùng khoá hàng `users` trong transaction, nên không có phiên nào được cấp mới chen giữa bước kiểm tra mật khẩu và bước thu hồi; hai yêu cầu đổi mật khẩu đồng thời cũng chỉ yêu cầu thứ hai bị từ chối vì mật khẩu hiện tại đã đổi.
- Mật khẩu tạm do UC-08 / UC-23 sinh ra được lưu dạng băm; sau khi đổi thành công, cờ `must_change_password` được bỏ (UC-24 hậu điều kiện).
- Huỷ thao tác (A3) không áp dụng khi đang dùng mật khẩu tạm; người dùng chỉ được dùng chức năng đổi mật khẩu cho tới khi hoàn tất.
