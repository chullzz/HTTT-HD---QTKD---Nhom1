# [UC-09] Điều hướng giao diện theo quyền (UI RBAC Navigation) (Sequence Diagram)

- **Actor**: Người dùng nội bộ (thuộc 6 Phòng ban: Kinh doanh, Khai thác, Kế toán, Pháp chế, Ban Giám đốc, Quản trị hệ thống), Khách hàng (trên Cổng khách hàng)
- **Mục tiêu**:
  - Tải thông tin danh tính, Phòng ban, Vai trò và danh sách Quyền (`permissions[]`) của Người dùng ngay sau khi đăng nhập hoặc khởi chạy ứng dụng để dựng thanh điều hướng (`Sidebar`), bộ định tuyến (`Router`) và ẩn/hiện các nút thao tác trên từng màn hình.
  - Bảo đảm nguyên tắc **PB-09**: người không có Quyền thì **không thấy** chức năng trên giao diện (ẩn mục menu trên `Sidebar`, ẩn nút thao tác trên trang, chặn điều hướng URL trực tiếp tại `Route Guard`) **và không dùng được** chức năng khi gọi thẳng API (chặn `403 Forbidden` bởi `RBAC Guard`, xem thêm [uc-09-role-permissions.md](uc-09-role-permissions.md)).
  - Hỗ trợ Quản trị hệ thống thao tác trên màn hình Ma trận Vai trò × Quyền cho 6 Phòng ban và đồng bộ lại giao diện ở lần đăng nhập / làm mới token tiếp theo.
- **Ràng buộc chính**:
  - Mỗi Người dùng nội bộ thuộc đúng 1 Phòng ban và giữ đúng 1 Vai trò; Vai trò cấp trên tự chứa đủ gói Quyền từ danh sách cố định (`Permissions.All`), không kế thừa Vai trò khác (CONTEXT.md, PB-09).
  - Hệ thống khởi tạo sẵn các Vai trò nền cho 6 Phòng ban (`NV_KINH_DOANH`, `TP_KINH_DOANH`, `NV_KHAI_THAC`, `TP_KHAI_THAC`, `NV_KE_TOAN`, `TP_KE_TOAN`, `NV_PHAP_CHE`, `TP_PHAP_CHE`, `GIAM_DOC`, `QUAN_TRI`).
  - Tài khoản khách hàng (`customer_accounts`) không có Vai trò và không thuộc Phòng ban; khi đăng nhập chỉ được điều hướng trong không gian Cổng khách hàng (`/portal/*`), không thấy và không truy cập được các route nội bộ.
  - Cấu hình định tuyến tập trung tại `frontend/src/routes.jsx`: mỗi route gắn với mã Quyền yêu cầu (`requiredPermission`), `Sidebar.jsx` và `App.jsx` tự động lọc menu và bảo vệ route dựa trên cấu hình này.
- **Đặc tả**: [UC-09 trong docs/suc/suc01-16.md](../suc/suc01-16.md), [UC-07.2](../suc/suc01-16.md), PB-09 (#60), TASK-27 (#89).

---

## 1. Khởi tạo phiên giao diện, lọc menu Sidebar và ẩn/hiện nút thao tác theo Quyền

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor User as Người dùng (Nội bộ / Khách hàng)
    participant Router as App Router & AuthContext (Frontend)
    participant Sidebar as Sidebar & Screen UI (Frontend)
    participant API as Backend API (/api/me)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    User->>Router: 1. Mở ứng dụng hoặc hoàn tất Đăng nhập (UC-07.2)
    Router->>API: GET /api/me (kèm Bearer Access Token)
    activate API
    API->>DB: Truy vấn danh tính theo chủ thể trong Token<br/>(users JOIN departments JOIN roles, hoặc customer_accounts)
    DB-->>API: Thông tin danh tính, Phòng ban, Vai trò
    alt Token không hợp lệ hoặc phiên đã bị thu hồi
        API-->>Router: 401 Unauthorized
        Router-->>User: Xóa phiên tại trình duyệt, chuyển hướng về trang Đăng nhập (/dang-nhap)
    else Đang dùng mật khẩu tạm (mustChangePassword = true)
        API-->>Router: 200 OK (mustChangePassword = true)
        Router-->>User: Bắt buộc khóa điều hướng tại trang Đổi mật khẩu cá nhân (UC-24)
    else Phiên hợp lệ và đủ điều kiện vào hệ thống
        API-->>Router: 200 OK {userId, userType, departmentCode, roleCode, roleName, permissions[], customerId}
        deactivate API
        Router->>Router: 2. Lưu AuthContext (userType, roleCode, permissions Set)

        alt Chủ thể là Người dùng nội bộ (userType = InternalUser)
            Router->>Sidebar: 3a. Cung cấp tập Quyền (permissions) từ Vai trò của Người dùng
            Sidebar->>Sidebar: Lọc danh sách routes trong routes.jsx:<br/>Chỉ giữ các mục có requiredPermission nằm trong permissions và hidden != true
            Sidebar-->>User: Hiển thị Sidebar theo nhóm Phòng ban và thông tin Vai trò ở chân Sidebar
            Router->>Sidebar: Điều hướng tới trang mặc định được phép (ví dụ /ho-so-cho-duyet hoặc route đầu tiên có Quyền)
            Sidebar->>Sidebar: Trên màn hình nghiệp vụ: kiểm tra hasPermission(code)<br/>để ẩn các nút Tạo / Sửa / Gửi duyệt / Phê duyệt nếu thiếu Quyền
            Sidebar-->>User: 4a. Hiển thị màn hình chỉ gồm các chức năng và nút thao tác được cấp Quyền
        else Chủ thể là Khách hàng (userType = CustomerPortal)
            Router->>Sidebar: 3b. Kích hoạt bố cục Cổng khách hàng (Portal Layout)
            Sidebar->>Sidebar: Chỉ hiển thị menu Cổng khách hàng cố định<br/>(Bảng giá, Hợp đồng & Phụ lục, Sản lượng, Bảng thanh toán, Hồ sơ chờ xác nhận)
            Router-->>User: 4b. Chuyển hướng vào trang chủ Cổng khách hàng (/portal)
        end
    end
```

---

## 2. Chặn truy cập trực tiếp qua URL (Frontend Route Guard & Backend RBAC Guard)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor User as Người dùng
    participant Browser as Trình duyệt (Address Bar)
    participant Guard as Frontend Route Guard
    participant Screen as Component Màn hình
    participant API as Backend API (RBAC Guard)
    end

    User->>Browser: 1. Nhập trực tiếp URL của chức năng trên thanh địa chỉ<br/>(ví dụ Nhân viên Kinh doanh mở /vai-tro-phan-quyen hoặc /portal/bang-gia)
    Browser->>Guard: Yêu cầu kích hoạt route đích
    activate Guard
    Guard->>Guard: 2. Kiểm tra trạng thái đăng nhập, loại chủ thể (userType)<br/>và đối chiếu route.requiredPermission với AuthContext.permissions

    alt Chưa đăng nhập
        Guard-->>Browser: Redirect về /dang-nhap?returnUrl=...
        Browser-->>User: Hiển thị màn hình Đăng nhập
    else Sai không gian chủ thể (Nhân viên mở route /portal/* hoặc Khách hàng mở route nội bộ)
        Guard-->>Browser: Chặn render component, điều hướng về trang mặc định của chủ thể
        Browser-->>User: Hiển thị thông báo "Bạn không có quyền truy cập khu vực này"
    else Thiếu Quyền yêu cầu của route (requiredPermission không có trong permissions)
        Guard-->>Browser: 3a. Không render Component màn hình (không gọi API nghiệp vụ)
        Guard-->>User: Hiển thị trang 403 / Thông báo "Bạn không có quyền truy cập chức năng này"<br/>kèm nút quay về trang được phép
    else Có đủ Quyền trên giao diện
        Guard->>Screen: 3b. Cho phép mount Component màn hình
        deactivate Guard
        activate Screen
        Screen->>API: 4. Gọi API tải dữ liệu hoặc thực hiện thao tác (kèm Bearer Access Token)
        alt Quyền vừa bị Quản trị hệ thống thu hồi hoặc gọi thẳng API vượt qua UI
            API-->>Screen: 403 Forbidden ("Bạn không có quyền dùng chức năng này")
            Screen-->>User: Ẩn thao tác, hiển thị cảnh báo không có quyền
        else Token và Quyền hợp lệ tại Backend
            API-->>Screen: 200 OK (Dữ liệu nghiệp vụ trong phạm vi được phép)
            Screen-->>User: 5. Hiển thị nội dung màn hình
        end
        deactivate Screen
    end
```

---

## 3. Tương tác trên màn hình Ma trận Vai trò × Quyền cho 6 Phòng ban (TASK-27)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor QTHT as Quản trị hệ thống
    participant UI as Màn hình Ma trận Phân quyền (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    QTHT->>UI: 1. Chọn menu "Quản trị hệ thống" → "Vai trò và phân quyền" (yêu cầu Role.View)
    UI->>API: GET /api/v1/roles & GET /api/v1/permissions
    activate API
    API->>DB: SELECT roles (kèm số lượng Người dùng) + đọc danh sách Quyền cố định (Permissions.All)
    DB-->>API: Danh sách Vai trò của 6 Phòng ban và danh mục Phân hệ × Thao tác
    API-->>UI: 200 OK {roles[], permissionCatalog[]}
    deactivate API
    UI-->>QTHT: 2. Hiển thị danh sách Vai trò (có sẵn Vai trò cho 6 Phòng ban)<br/>và Ma trận Phân hệ × Thao tác (Xem, Tạo, Sửa, Gửi duyệt, Phê duyệt, Quản trị...)

    alt Quản trị hệ thống chỉ có quyền Role.View (không có Role.Manage)
        UI->>UI: Khóa toàn bộ ô tích (checkbox) ở chế độ chỉ đọc, ẩn nút "Thêm vai trò", "Lưu", "Xóa"
    else Quản trị hệ thống có quyền Role.Manage
        QTHT->>UI: 3. Chọn một Vai trò (hoặc nhấn "Thêm vai trò"), tích chọn các Quyền trên ma trận và nhấn "Lưu"
        UI->>UI: Kiểm tra client: Mã/Tên Vai trò không rỗng, có ít nhất 1 Quyền được chọn
        alt Chưa chọn Quyền nào hoặc thiếu trường bắt buộc (UC-09 A6.1)
            UI-->>QTHT: Báo lỗi trên form, giữ nguyên các ô đã chọn
        else Dữ liệu form hợp lệ
            UI->>API: POST /api/v1/roles hoặc PUT /api/v1/roles/{id}<br/>{code, name, description, permissionCodes[], confirmAffectedDocuments}
            activate API
            API->>DB: Kiểm tra trùng mã, bảo vệ quyền quản trị cuối cùng (A6.2),<br/>kiểm tra người giữ hồ sơ chờ duyệt bị mất quyền Phê duyệt (A3.1)
            alt Cần xác nhận danh sách hồ sơ đang chờ duyệt bị ảnh hưởng (A3.1)
                API-->>UI: 409 Conflict {code: 'role.affected_documents', affectedDocuments[]}
                UI-->>QTHT: Hiển thị hộp thoại cảnh báo danh sách hồ sơ đang giữ để xác nhận tiếp tục
            else Vi phạm quy tắc quản trị cuối cùng (A6.2) hoặc trùng mã (A6.1)
                API-->>UI: 409 Conflict (Chi tiết lỗi)
                UI-->>QTHT: Hiển thị thông báo lỗi, giữ nguyên trạng thái ma trận
            else Lưu hợp lệ
                API->>DB: Lưu Vai trò + danh sách Quyền và ghi system_audit_logs trong cùng transaction
                DB-->>API: Commit
                API-->>UI: 200 OK / 201 Created
                deactivate API
                UI-->>QTHT: 4. Thông báo lưu thành công và cập nhật lại ma trận Vai trò × Quyền
            end
        end
    end

    Note over UI,DB: Quyền mới áp dụng cho Người dùng thuộc Vai trò từ lần đăng nhập hoặc làm mới token tiếp theo.<br/>Khi AuthContext nhận danh sách permissions mới, Sidebar và Route Guard tự động cập nhật menu được phép thấy
```

## Ghi chú đối chiếu đặc tả

- **Đáp ứng PB-09 & TASK-27**:
  - Giao diện kiểm tra quyền ở 3 tầng: (1) **Thanh điều hướng (`Sidebar`)** ẩn hoàn toàn mục menu không có quyền; (2) **Bộ định tuyến (`Route Guard`)** chặn truy cập khi người dùng nhập trực tiếp đường dẫn URL; (3) **Nút thao tác trong trang** ẩn/khóa các hành động Tạo, Sửa, Gửi duyệt, Phê duyệt, Quản trị nếu thiếu mã Quyền tương ứng.
  - Kiểm tra trên giao diện chỉ nhằm đảm bảo trải nghiệm "không thấy"; mọi request gửi về máy chủ đều được `RBAC Guard` kiểm tra lại độc lập để đảm bảo "không dùng được" (xem [uc-09-role-permissions.md](uc-09-role-permissions.md)).
- **Quyền của phiên**: TASK-26 trả `{id, fullName, email, departmentName, roleCode, roleName, permissions[]}` từ `GET /api/me` cho Người dùng nội bộ. Mã Quyền lấy từ access token đã xác thực. Gọi lại sau khi làm mới token để cập nhật Quyền trên giao diện.
- **6 Phòng ban và Vai trò**: Phòng ban (`KINH_DOANH`, `KHAI_THAC`, `KE_TOAN`, `PHAP_CHE`, `BAN_GIAM_DOC`, `QUAN_TRI`) là đơn vị tổ chức hiển thị nhóm chức năng; quyền truy cập chức năng do gói Quyền trong **Vai trò** (`Role`) quyết định.
- **Quyền phê duyệt theo ngữ cảnh (APR-01)**: Có quyền `Approval.View` / `Approval.Review` / `Approval.Approve` giúp Người dùng thấy menu "Hồ sơ chờ duyệt", nhưng quyền bấm Đồng ý / Yêu cầu sửa / Từ chối trên một Hồ sơ cụ thể vẫn phụ thuộc việc người đó có nằm trong danh sách **Người duyệt đã chốt** (`ApprovalStepApprover`) của Bước duyệt hiện tại hay không.
