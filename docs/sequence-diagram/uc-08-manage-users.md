# [UC-08] Quản lý người dùng (Sequence Diagram)

- **Actor**: Quản trị hệ thống (quan hệ mở rộng: UC-22 Khóa / mở khóa tài khoản, UC-23 Đặt lại mật khẩu)
- **Mục tiêu**: Tạo và cập nhật tài khoản Người dùng nội bộ, gán đúng một Phòng ban và đúng một Vai trò; không cho xóa cứng Người dùng để bảo toàn Nhật ký thao tác.
- **Ràng buộc chính**: PB-08 (họ tên, email, phòng ban, vai trò; chặn trùng email; tìm được theo phòng ban); UC-08 A3.1, A3.4, A6, A7; mỗi Người dùng có đúng một Vai trò; không đổi Vai trò của người quản trị cuối cùng (UC-09 A6.2); mật khẩu tạm chỉ gửi qua email, không trả về API và không ghi Nhật ký thao tác; mọi thay đổi ghi Nhật ký thao tác với giá trị trước/sau trong cùng transaction.
- **Đặc tả**: [UC-08 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-08.
- **Ghi chú chung**: Mọi request trong sơ đồ đều đi qua Middleware xác thực và RBAC Guard trước khi tới API (UC-09, mục 3); sơ đồ bỏ qua bước kiểm tra quyền để tập trung vào nghiệp vụ.

## 1. Xem danh sách và tạo Người dùng (luồng chính)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor QTHT as Quản trị hệ thống
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Background Outbox Worker
    participant NS as Notification Service
    end

    QTHT->>UI: 1. Chọn "Quản lý người dùng"
    UI->>API: GET /api/v1/users?departmentId=&q=&status=
    API->>DB: SELECT users JOIN departments JOIN roles<br/>(lọc Phòng ban, trạng thái, từ khóa họ tên/email)
    DB-->>API: Danh sách Người dùng
    API-->>UI: 200 OK (Họ tên, Email, Tên đăng nhập, Phòng ban, Vai trò, Trạng thái)
    UI-->>QTHT: 2. Hiển thị danh sách, ô tìm kiếm và bộ lọc Phòng ban / trạng thái

    QTHT->>UI: 3. Chọn "Thêm người dùng"
    UI->>API: GET /api/v1/users/options
    API->>DB: SELECT departments, roles
    DB-->>API: 6 Phòng ban và danh sách Vai trò
    API-->>UI: 200 OK
    UI-->>QTHT: 4. Form: Họ và tên, Email, Tên đăng nhập, Số điện thoại,<br/>Phòng ban, Chức danh, Vai trò

    QTHT->>UI: 5. Nhập thông tin, nhấn "Lưu"
    UI->>API: POST /api/v1/users<br/>{fullName, email, username, phone, departmentId, jobTitle, roleId}
    activate API
    API->>API: 6a. Kiểm tra trường bắt buộc, định dạng Email và Số điện thoại
    alt Thiếu hoặc sai định dạng (A6)
        API-->>UI: 400 Bad Request (chi tiết từng trường lỗi)
        UI-->>QTHT: Đánh dấu trường lỗi, giữ dữ liệu, quay lại bước 5
    else Dữ liệu hợp lệ
        API->>DB: 6b. SELECT 1 FROM users WHERE lower(email) = lower(@email)
        DB-->>API: Kết quả
        alt Email đã thuộc Người dùng khác (PB-08, A6)
            API-->>UI: 409 Conflict ("Email đã được sử dụng")
            UI-->>QTHT: Báo trùng Email, giữ dữ liệu, quay lại bước 5
        else Email chưa tồn tại
            API->>DB: 6c. SELECT 1 FROM users WHERE lower(username) = lower(@username)
            DB-->>API: Kết quả
            alt Tên đăng nhập đã tồn tại (A6)
                API-->>UI: 409 Conflict ("Tên đăng nhập đã tồn tại")
                UI-->>QTHT: Báo trùng Tên đăng nhập, quay lại bước 5
            else Tên đăng nhập hợp lệ
                API->>DB: 6d. SELECT id, code FROM roles WHERE id = @roleId
                DB-->>API: Vai trò
                alt Vai trò không tồn tại (A6)
                    API-->>UI: 400 Bad Request ("Vai trò không hợp lệ")
                    UI-->>QTHT: Yêu cầu chọn lại Vai trò
                else Vai trò hợp lệ
                    API->>API: 7a. Sinh mật khẩu tạm và băm bằng thuật toán băm mật khẩu
                    rect rgb(240, 248, 255)
                        Note over API,DB: Transaction: tạo Người dùng + Nhật ký thao tác + Outbox
                        API->>DB: INSERT INTO users<br/>(FullName, Email, Username, Phone, DepartmentId, JobTitle, RoleId,<br/>PasswordHash, Status='Active', MustChangePassword=true)
                        API->>DB: INSERT INTO system_audit_logs<br/>(UserId=@currentUserId, Action='CreateUser', EntityType='User',<br/>EntityId=@newUserId, ChangesJson={After}, IpAddress)
                        API->>DB: INSERT INTO outbox_events<br/>(EventType='UserTemporaryPasswordEmail', Payload mã hóa = {email, họ tên, mật khẩu tạm})
                        DB-->>API: Commit
                    end
                    API-->>UI: 201 Created (không trả mật khẩu tạm)
                    UI-->>QTHT: 8. Thông báo thành công, tài khoản "Đang hoạt động"<br/>và bắt buộc đổi mật khẩu ở lần đăng nhập đầu

                    par Gửi email mật khẩu tạm qua Outbox
                        Worker->>DB: Lấy outbox_events đang chờ
                        Worker->>NS: Gửi email chứa mật khẩu tạm
                        alt Gửi email thất bại (A7)
                            Worker->>DB: Ghi nhận lỗi và giữ sự kiện để thử lại
                            Note over Worker,DB: Tài khoản vẫn "Đang hoạt động",<br/>Quản trị hệ thống dùng UC-23 nếu người dùng không nhận được email
                        else Gửi thành công
                            Worker->>DB: Đánh dấu outbox_events đã xử lý
                        end
                    end
                end
            end
        end
    end
    deactivate API
```

## 2. Cập nhật Người dùng và đổi Vai trò / Phòng ban (A3.1)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor QTHT as Quản trị hệ thống
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    QTHT->>UI: Chọn một Người dùng → "Chỉnh sửa"
    UI->>API: GET /api/v1/users/{id}
    API->>DB: SELECT user JOIN department, role
    DB-->>API: Thông tin hiện tại
    API->>DB: SELECT hồ sơ Người dùng đang giữ ở bước hiện tại<br/>(approval_instances.Status='Running' AND approval_instance_steps.Status='InProgress'<br/>và người dùng nằm trong danh sách Người duyệt đã chốt)
    DB-->>API: Danh sách hồ sơ bị ảnh hưởng
    API-->>UI: 200 OK (dữ liệu, affectedDocuments)
    UI-->>QTHT: Form với dữ liệu hiện tại, Tên đăng nhập chỉ đọc,<br/>hiển thị cảnh báo nếu Người dùng đang giữ hồ sơ

    QTHT->>UI: Sửa Họ tên, Số điện thoại, Chức danh, Phòng ban, Vai trò → "Lưu"
    alt Đổi Vai trò / Phòng ban khi đang giữ hồ sơ (A3.1)
        UI-->>QTHT: Cảnh báo "Người dùng này đang giữ X hồ sơ chờ duyệt.<br/>Việc thay đổi KHÔNG tự động chuyển các hồ sơ này" → xác nhận
    end
    QTHT->>UI: Xác nhận lưu
    UI->>API: PUT /api/v1/users/{id}<br/>{fullName, phone, departmentId, jobTitle, roleId, confirmAffectedDocuments}
    activate API
    API->>DB: SELECT user JOIN role. Kiểm tra Email (nếu đổi) và Vai trò hợp lệ
    DB-->>API: Dữ liệu hiện tại
    alt Người dùng đang giữ hồ sơ mà chưa xác nhận (A3.1)
        API-->>UI: 409 Conflict (affectedDocuments)
        UI-->>QTHT: Hiển thị danh sách hồ sơ, yêu cầu xác nhận lại
    else Đổi Vai trò của người quản trị cuối cùng (UC-09 A6.2)
        API-->>UI: 409 Conflict ("Không được gỡ Vai trò quản trị của người quản trị cuối cùng")
        UI-->>QTHT: Báo lỗi, giữ form
    else Dữ liệu không hợp lệ hoặc Email trùng (A6)
        API-->>UI: 400 / 409
        UI-->>QTHT: Đánh dấu lỗi, giữ form
    else Hợp lệ
        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: cập nhật Người dùng + Nhật ký thao tác (trước/sau)
            API->>DB: UPDATE users SET FullName, Phone, DepartmentId, JobTitle, RoleId, UpdatedAt
            API->>DB: INSERT INTO system_audit_logs<br/>(Action='UpdateUser', EntityType='User', ChangesJson={Before, After})
            DB-->>API: Commit
        end
        API-->>UI: 200 OK
        UI-->>QTHT: Thông báo cập nhật thành công
    end
    deactivate API

    Note over API,DB: Quyền mới của Vai trò có hiệu lực từ lần đăng nhập / làm mới token tiếp theo.<br/>Hồ sơ đang xử lý giữ nguyên người xử lý cũ, quy trình phát sinh mới áp dụng Vai trò mới
```

## 3. Không xóa cứng Người dùng (A3.4)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor QTHT as Quản trị hệ thống
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    end

    QTHT->>UI: Chọn Người dùng → "Xóa"
    UI->>API: DELETE /api/v1/users/{id}
    API-->>UI: 409 Conflict ("Không được xóa Người dùng để đảm bảo Nhật ký thao tác.<br/>Vui lòng sử dụng chức năng Khóa tài khoản")
    UI-->>QTHT: Gợi ý chuyển sang Khóa tài khoản (UC-22)
    Note over UI,API: Không có endpoint xóa cứng Người dùng. UC-08 A3.2 chuyển sang UC-22 (Khóa / mở khóa)
```

## Ghi chú đối chiếu đặc tả

- Trạng thái dùng theo CONTEXT.md: "Đang hoạt động" (`Active`), "Đã khóa" (`Locked`). Khóa / mở khóa và Đặt lại mật khẩu thuộc UC-22, UC-23; sơ đồ này chỉ dẫn tới hai use case đó.
- Mật khẩu tạm không bao giờ nằm trong response API và Nhật ký thao tác; chỉ mật khẩu đã băm được lưu ở `users.password_hash`, còn email gửi qua Outbox với payload mã hóa và xóa sau khi gửi.
- "Nhật ký thao tác" của phân hệ Quản trị hệ thống ghi vào `system_audit_logs` (PB-13, TASK-40); giá trị trước/sau nằm trong `ChangesJson`.
- Cảnh báo đổi Vai trò / Phòng ban bám đúng UC-08 A3.1: hồ sơ đang giao giữ nguyên người xử lý, không tự động chuyển sang người khác.
- Phòng ban chỉ là đơn vị tổ chức; quyền truy cập chức năng do Vai trò quyết định (UC-09).
