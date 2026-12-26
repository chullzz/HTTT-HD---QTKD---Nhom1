# [UC-09] Quản lý vai trò và phân quyền (Sequence Diagram)

- **Actor**: Quản trị hệ thống
- **Mục tiêu**: Tạo, sửa Vai trò cùng danh sách Quyền; bảo đảm mỗi API nội bộ đều kiểm tra Quyền trước khi chạy nghiệp vụ; tài khoản khách hàng dùng bộ chức năng cổng khách hàng cố định và chỉ thấy dữ liệu của Khách hàng đã liên kết.
- **Ràng buộc chính**: PB-09 (tạo/sửa Vai trò và chọn chức năng; người không có Quyền thì không thấy và không dùng được chức năng; có sẵn Vai trò cho 6 Phòng ban); UC-09 A3.1, A3.2, A6.1, A6.2; APR-01 (quyền phê duyệt một hồ sơ cụ thể căn cứ người được phân công ở bước hiện tại); Quyền của tài khoản khách hàng không dùng Vai trò của nhân viên; phạm vi dữ liệu khách hàng lấy từ phiên đăng nhập.
- **Đặc tả**: [UC-09 trong docs/suc/suc01-16.md](../suc/suc01-16.md), [UC-07.1](../suc/suc01-16.md) (tài khoản khách hàng), PB-09.
- **Ghi chú chung**: Vai trò chỉ quyết định phạm vi chức năng được truy cập. Quyền phê duyệt một hồ sơ cụ thể vẫn kiểm tra theo Người duyệt của Bước duyệt hiện tại (APR-01), không chỉ dựa vào Vai trò.

## 1. Xem danh sách và tạo Vai trò, gán Quyền (luồng chính)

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

    QTHT->>UI: 1. Chọn "Vai trò và phân quyền"
    UI->>API: GET /api/v1/roles?q=
    API->>DB: SELECT roles + đếm số Người dùng của mỗi Vai trò
    DB-->>API: Mã, tên, mô tả, số Người dùng, danh sách Quyền
    API-->>UI: 200 OK
    UI-->>QTHT: 2. Hiển thị danh sách Vai trò

    QTHT->>UI: 3. Chọn "Thêm vai trò"
    UI->>API: GET /api/v1/permissions
    API-->>UI: Danh sách Quyền cố định trong code<br/>(phân hệ × thao tác: Khách hàng, Hợp đồng, Bảng giá,<br/>Phê duyệt, Quản trị hệ thống, ...)
    UI-->>QTHT: 4. Form mã, tên, mô tả và ma trận Quyền

    QTHT->>UI: 5. Nhập thông tin, chọn Quyền, nhấn "Lưu"
    UI->>API: POST /api/v1/roles {code, name, description, permissionCodes[]}
    activate API
    API->>API: 6a. Kiểm tra trường bắt buộc, mã Vai trò đúng định dạng
    alt Thiếu dữ liệu hoặc chưa chọn Quyền (A6.1)
        API-->>UI: 400 Bad Request (chi tiết lỗi)
        UI-->>QTHT: Đánh dấu lỗi, giữ dữ liệu, quay lại bước 5
    else Dữ liệu hợp lệ
        API->>DB: 6b. SELECT 1 FROM roles WHERE code = @code
        DB-->>API: Kết quả
        alt Mã Vai trò đã tồn tại (A6.1)
            API-->>UI: 409 Conflict ("Mã vai trò đã tồn tại")
            UI-->>QTHT: Báo lỗi, quay lại bước 5
        else Mã chưa tồn tại
            API->>API: 6c. Đối chiếu permissionCodes với danh sách Quyền cố định
            alt Có mã Quyền không hợp lệ (A6.1)
                API-->>UI: 400 Bad Request ("Quyền không hợp lệ")
                UI-->>QTHT: Báo lỗi, quay lại bước 5
            else Toàn bộ Quyền hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: tạo Vai trò + Nhật ký thao tác
                    API->>DB: INSERT INTO roles (Code, Name, Description, Permissions)
                    API->>DB: INSERT INTO system_audit_logs<br/>(Action='CreateRole', EntityType='Role', ChangesJson={After: danh sách Quyền})
                    DB-->>API: Commit
                end
                API-->>UI: 201 Created
                UI-->>QTHT: 7. Thông báo thành công
                Note over UI,DB: Người dùng thuộc Vai trò mới nhận Quyền ở lần đăng nhập /<br/>làm mới token tiếp theo, phiên đang mở giữ danh sách Quyền cũ
            end
        end
    end
    deactivate API
```

## 2. Sửa hoặc xóa Vai trò (A3.1, A3.2, A6.2)

TASK-26 triển khai luồng sửa. Luồng xóa là phạm vi của issue riêng theo [docs/deferred.md](../deferred.md).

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

    QTHT->>UI: Chọn Vai trò → "Sửa"
    UI->>API: GET /api/v1/roles/{id}
    API->>DB: SELECT role + số Người dùng đang thuộc Vai trò
    DB-->>API: Vai trò, permissions hiện tại, userCount
    API-->>UI: 200 OK
    UI-->>QTHT: Form với dữ liệu hiện tại và ma trận Quyền đã chọn

    QTHT->>UI: Bỏ quyền Phê duyệt / sửa tên, mô tả, Quyền → "Lưu"
    alt Vai trò đang được người giữ hồ sơ sử dụng (A3.1)
        UI-->>QTHT: Cảnh báo kèm danh sách hồ sơ,<br/>Quản trị hệ thống xác nhận hoặc giao lại hồ sơ trước
    end
    QTHT->>UI: Xác nhận lưu
    UI->>API: PUT /api/v1/roles/{id}<br/>{name, description, permissionCodes[], confirmedApprovalInstanceIds[]}
    activate API
    API->>DB: Kiểm tra lại hồ sơ đang chờ của Người dùng thuộc Vai trò<br/>và số người quản trị còn lại
    DB-->>API: Danh sách hồ sơ bị ảnh hưởng, số người quản trị
    alt Có hồ sơ phát sinh chưa xác nhận (A3.1)
        API-->>UI: 409 Conflict (affectedDocuments, yêu cầu xác nhận)
        UI-->>QTHT: Hiển thị danh sách hồ sơ mới, yêu cầu xác nhận lại
    else Hồ sơ sẽ mất Người duyệt hợp lệ cuối cùng
        API-->>UI: 409 Conflict (affectedDocuments, cần xử lý hồ sơ trước)
    else Là thay đổi làm mất quyền quản trị cuối cùng (A6.2)
        API-->>UI: 409 Conflict ("Không được gỡ quyền quản trị cuối cùng")
        UI-->>QTHT: Báo lỗi, giữ form
    else Dữ liệu hoặc mã Quyền không hợp lệ (A6.1)
        API-->>UI: 400 Bad Request
        UI-->>QTHT: Đánh dấu lỗi, giữ form
    else Hợp lệ
        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: cập nhật Vai trò + Nhật ký thao tác (trước/sau)
            API->>DB: UPDATE roles SET Name, Description, Permissions
            API->>DB: INSERT INTO system_audit_logs<br/>(Action='UpdateRole', EntityType='Role', ChangesJson={Before, After})
            DB-->>API: Commit
        end
        API-->>UI: 200 OK
        UI-->>QTHT: Thông báo cập nhật thành công
        Note over UI,DB: Hồ sơ đang xử lý giữ nguyên người xử lý,<br/>Quyền mới có hiệu lực từ lần đăng nhập / làm mới token tiếp theo
    end

    QTHT->>UI: Chọn Vai trò → "Xóa"
    UI->>API: DELETE /api/v1/roles/{id}
    API->>DB: SELECT COUNT(*) FROM users WHERE role_id = @id
    DB-->>API: userCount
    alt Còn Người dùng thuộc Vai trò (A3.2)
        API-->>UI: 409 Conflict ("Phải chuyển Người dùng sang Vai trò khác trước")
        UI-->>QTHT: Hướng dẫn chuyển Vai trò cho Người dùng
    else Không còn Người dùng
        API->>DB: DELETE FROM roles WHERE id = @id
        API->>DB: INSERT INTO system_audit_logs (Action='DeleteRole', EntityType='Role', ChangesJson={Before})
        API-->>UI: 204 No Content
        UI-->>QTHT: Thông báo đã xóa
    end
    deactivate API
    Note over UI,DB: Không xóa được Vai trò "Quản trị hệ thống" khi đây là Vai trò quản trị cuối cùng (A6.2)
```

## 3. RBAC Guard cho API nội bộ (kiểm tra Quyền phía API)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NV as Người dùng nội bộ
    participant UI as Giao diện Web (Frontend)
    participant Auth as Middleware xác thực (JWT)
    participant Guard as Authorization Guard (RBAC)
    participant API as Controller / Use case
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    NV->>UI: Mở một chức năng
    UI->>API: GET /api/v1/... kèm Bearer access token
    API->>Auth: Chuyển request
    activate Auth
    Auth->>Auth: Kiểm tra chữ ký, hạn token và phiên chưa bị thu hồi
    alt Token thiếu, hết hạn hoặc phiên đã bị thu hồi
        Auth-->>UI: 401 Unauthorized
        UI-->>NV: Chuyển về trang đăng nhập
    else Token hợp lệ
        Auth->>Auth: Đọc danh tính: user_id, department_id, role_id,<br/>user_type = InternalUser, session_id
        Auth->>Guard: Chuyển request kèm danh tính
        deactivate Auth
        activate Guard
        Guard->>Guard: Đọc Quyền yêu cầu của endpoint<br/>(metadata [RequirePermission] do lập trình viên khai báo)
        Guard->>Guard: Đối chiếu với danh sách Quyền trong access token<br/>(Quyền lấy từ Vai trò, không lấy từ Phòng ban)
        alt Endpoint công khai (đăng nhập, đăng ký) có [AllowAnonymous]
            Guard->>API: Cho qua không kiểm tra Quyền
        else Không có Quyền yêu cầu
            Guard-->>UI: 403 Forbidden ("Bạn không có quyền dùng chức năng này")
            UI-->>NV: Ẩn / khóa chức năng và báo không có quyền
        else Có Quyền
            Guard->>API: Cho qua
            activate API
            API->>DB: Truy vấn dữ liệu và kiểm tra phạm vi nghiệp vụ<br/>(Người phụ trách, Người duyệt hiện tại — APR-01)
            DB-->>API: Dữ liệu trong phạm vi
            API-->>UI: 200 OK / 201 Created
            deactivate API
        end
        deactivate Guard
    end

    Note over UI,Guard: Giao diện ẩn menu theo danh sách Quyền nhận lúc đăng nhập (PB-09 "không thấy"),<br/>Guard vẫn chặn ở API (PB-09 "không dùng được") kể cả khi gọi thẳng
    Note over Guard,DB: Quyền nằm trong access token nên thay đổi Vai trò / Quyền<br/>chỉ có hiệu lực từ lần đăng nhập hoặc làm mới token tiếp theo
```

## 4. Kiểm tra tài khoản khách hàng tại Cổng khách hàng

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant Auth as Middleware xác thực (JWT)
    participant Guard as Portal Authorization Guard
    participant API as Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KH->>UI: Mở một chức năng trên cổng (xem bảng giá, gửi yêu cầu đăng ký dịch vụ, ...)
    UI->>API: GET /api/v1/portal/... kèm Bearer access token
    API->>Auth: Chuyển request
    activate Auth
    Auth->>Auth: Kiểm tra chữ ký, hạn token và phiên chưa bị thu hồi
    alt Token không hợp lệ
        Auth-->>UI: 401 Unauthorized
    else Token hợp lệ
        Auth->>Auth: Đọc danh tính: customer_account_id, customer_id,<br/>user_type = CustomerPortal, session_id
        Auth->>Guard: Chuyển request kèm danh tính
        deactivate Auth
        activate Guard
        alt Token nội bộ gọi API cổng, hoặc token cổng gọi API nội bộ
            Guard-->>UI: 403 Forbidden (sai loại chủ thể)
            UI-->>KH: Thông báo không có quyền truy cập
        else Đúng loại chủ thể
            Guard->>Guard: Chức năng thuộc bộ quyền cổng khách hàng cố định trong code<br/>(không đọc Vai trò / Quyền của nhân viên)
            alt Chức năng không có trong bộ quyền cổng
                Guard-->>UI: 403 Forbidden
                UI-->>KH: Ẩn chức năng, báo không có quyền
            else Hợp lệ
                Guard->>API: Cho qua
                activate API
                alt Tài khoản chưa liên kết Khách hàng (customer_id null)
                    API-->>UI: 403 Forbidden ("Tài khoản chưa được liên kết với Khách hàng")
                    UI-->>KH: Hướng dẫn liên hệ Bộ phận Kinh doanh
                else Đã liên kết
                    API->>DB: SELECT ... WHERE customer_id = @customerIdFromSession
                    DB-->>API: Chỉ dữ liệu của Khách hàng đã liên kết
                    API-->>UI: 200 OK
                    UI-->>KH: Hiển thị dữ liệu của chính Khách hàng
                end
                deactivate API
            end
            deactivate Guard
        end
    end

    Note over Guard,DB: Mã Khách hàng lấy từ phiên đăng nhập (claim), không lấy từ query/body,<br/>tham số customerId do giao diện gửi lên bị bỏ qua
    Note over Auth,DB: Tài khoản khách hàng nằm ở bảng customer_accounts,<br/>không thuộc Phòng ban và không có Vai trò, dùng chung user_sessions với nhân viên
```

## Ghi chú đối chiếu đặc tả

- Thuật ngữ theo CONTEXT.md: **Vai trò** (`Role`) là gói **Quyền** (`Permission`) đầy đủ; Vai trò cấp trên tự chứa đủ Quyền cần thiết, không kế thừa Vai trò khác. Vì vậy khi tạo Vai trò "Trưởng phòng", Quản trị hệ thống chọn lại đầy đủ Quyền thay vì dựa vào kế thừa.
- Hệ thống có sẵn Vai trò nền cho 6 Phòng ban (PB-09); Quản trị hệ thống có thể tạo thêm Vai trò cấp trên. Phòng ban là đơn vị tổ chức, không cấp Quyền.
- Danh sách Quyền cố định trong code; Vai trò chọn từ danh sách đó. `roles.permissions` lưu danh sách mã Quyền của Vai trò.
- Thay đổi Quyền có hiệu lực từ lần đăng nhập / làm mới token tiếp theo (UC-09 hậu điều kiện). Giao diện ẩn menu theo danh sách Quyền; API vẫn kiểm tra độc lập.
- Tài khoản khách hàng không có Vai trò: quyền cổng cố định trong code và phạm vi dữ liệu theo mã Khách hàng lấy từ phiên (TASK-24.1, `customer_accounts`). Tài khoản khách hàng không gọi được API nội bộ và ngược lại.
- Việc giao lại hồ sơ khi đổi Vai trò / xóa Vai trò bám UC-09 A3.1 và A3.2; nếu cần giao lại thì thực hiện theo UC-22 A2 trước khi hoàn tất thay đổi.
