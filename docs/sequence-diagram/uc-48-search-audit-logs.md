# [UC-48] Tra cứu nhật ký hệ thống (Sequence Diagram)

- **Actor**: Quản trị hệ thống
- **Mục tiêu**: Tra cứu, lọc danh sách lịch sử thao tác trên toàn hệ thống và xem chi tiết từng bản ghi để kiểm tra ai đã thực hiện thay đổi gì, vào thời điểm nào, với thông tin trước và sau khi thay đổi.
- **Ràng buộc chính**:
  - **Phân quyền (RBAC)**: Chỉ tài khoản Quản trị hệ thống (`SystemAdmin`) mới có quyền truy cập và tra cứu nhật ký (PB-49).
  - **Chỉ xem (Read-only)**: Nhật ký hệ thống là bất biến; giao diện và API chỉ hỗ trợ xem danh sách và xem chi tiết, tuyệt đối không có thao tác sửa hoặc xóa (PB-13, PB-49).
  - **Bộ lọc đa tiêu chí**: Cho phép lọc theo người thực hiện (`userId`), khoảng thời gian (`fromDate`, `toDate`), loại đối tượng/hồ sơ (`entityType`), mã đối tượng (`entityCode`), và loại hành động (`action`).
  - **Kiểm tra thời gian (Validation)**: Từ ngày phải nhỏ hơn hoặc bằng Đến ngày (`fromDate <= toDate`). Nếu vi phạm, hệ thống phải chặn lại và thông báo lỗi (A4).
  - **Phân trang & Sắp xếp**: Danh sách mặc định sắp xếp giảm dần theo thời gian (`CreatedAt DESC`) và hỗ trợ phân trang (`page`, `pageSize`) để tối ưu hiệu năng.
- **Đặc tả liên quan**: [UC-48 trong docs/suc/suc33-48.md](../suc/suc33-48.md), User Story [PB-49](../../README.md), [CONTEXT.md](../../CONTEXT.md).

---

## 1. Sơ đồ trình tự xem danh sách và lọc nhật ký (Luồng chính và Ngoại lệ)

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

    %% Bước 1: Mở màn hình nhật ký
    QTHT->>UI: Chọn menu Nhật ký hệ thống
    UI->>API: GET /api/v1/audit-logs?page=1&pageSize=20
    activate API

    API->>API: Kiểm tra quyền truy cập (RBAC Guard: SystemAdmin)
    alt Không có quyền truy cập
        API-->>UI: 403 Forbidden (Bạn không có quyền truy cập chức năng này)
        deactivate API
        UI-->>QTHT: Thông báo lỗi phân quyền, điều hướng về Dashboard
    else Có quyền truy cập
        activate API
        API->>DB: Truy vấn system_audit_logs phân trang và đếm tổng số bản ghi
        DB-->>API: Danh sách bản ghi và tổng số dòng (TotalCount)
        API-->>UI: 200 OK (Danh sách items, totalCount, page, pageSize)
        deactivate API

        alt Hệ thống chưa có dữ liệu nhật ký (A2)
            UI-->>QTHT: Hiển thị giao diện với bảng rỗng: Chưa có dữ liệu nhật ký nào
        else Đã có dữ liệu
            UI-->>QTHT: Hiển thị bảng nhật ký (Người dùng, Thời gian, Hành động, Đối tượng, Trạng thái trước và sau)
        end
    end

    %% Bước 2: Lọc tìm kiếm
    QTHT->>UI: Nhập tiêu chí lọc (Người dùng, Thời gian, Loại hồ sơ...)<br/>và nhấn Tìm kiếm
    
    alt Khoảng thời gian không hợp lệ: Từ ngày lớn hơn Đến ngày (A4)
        UI-->>QTHT: Cảnh báo: Khoảng thời gian không hợp lệ, Từ ngày phải trước hoặc bằng Đến ngày
        Note over UI,QTHT: Không gửi request lên API, giữ nguyên form lọc để người dùng sửa lại
    else Tiêu chí lọc hợp lệ
        UI->>API: GET /api/v1/audit-logs?userId=...&fromDate=...&toDate=...&entityType=...&entityCode=...&action=...&page=1&pageSize=20
        activate API

        API->>DB: Truy vấn system_audit_logs theo các điều kiện lọc kết hợp và phân trang
        DB-->>API: Kết quả truy vấn và TotalFilteredCount
        API-->>UI: 200 OK (Danh sách items lọc, totalCount, page, pageSize)
        deactivate API

        alt Không có bản ghi phù hợp bộ lọc (A5)
            UI-->>QTHT: Hiển thị thông báo: Không tìm thấy bản ghi nhật ký phù hợp với bộ lọc
        else Có bản ghi phù hợp
            UI-->>QTHT: Cập nhật bảng kết quả tìm kiếm và thông tin phân trang
        end
    end
```

---

## 2. Sơ đồ trình tự xem chi tiết bản ghi nhật ký

Quản trị hệ thống chọn một dòng để kiểm tra chi tiết các trường thay đổi (visual diff) ở chế độ chỉ đọc:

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

    QTHT->>UI: Nhấp chọn một dòng bản ghi nhật ký trên bảng (hoặc nhấn Xem chi tiết)
    
    alt Dữ liệu chi tiết đã có sẵn trong danh sách tải trước
        UI->>UI: Đọc chi tiết đối tượng từ bộ nhớ cache của trang
    else Cần tải chi tiết bản ghi đầy đủ từ API
        UI->>API: GET /api/v1/audit-logs/{id}
        activate API
        API->>DB: Truy vấn chi tiết SystemAuditLog theo Id
        DB-->>API: Chi tiết bản ghi SystemAuditLog
        API-->>UI: 200 OK (Dữ liệu chi tiết bản ghi)
        deactivate API
    end

    UI->>UI: Parse ChangesJson (JSONB) thành bảng so sánh Giá trị cũ vs Giá trị mới
    UI-->>QTHT: Hiển thị Drawer hoặc Modal chi tiết ở chế độ CHỈ XEM (Read-only):<br/>- Người thực hiện (Tên, Email, ID, IP Client)<br/>- Thời điểm (UTC và giờ địa phương)<br/>- Hành động và Loại đối tượng / Mã đối tượng<br/>- Trạng thái: Trước thao tác -> Sau thao tác<br/>- Bảng so sánh chi tiết các thuộc tính bị thay đổi (diff)<br/>- Ghi chú hoặc lý do nếu có<br/>(Không hiển thị bất kỳ nút Sửa hoặc Xóa nào)

    QTHT->>UI: Đóng Drawer hoặc Modal chi tiết sau khi xem xong
    UI-->>QTHT: Quay lại màn hình danh sách nhật ký
```

---

## 3. Danh mục API phục vụ UC-48

| Method | Endpoint | Quyền (RBAC) | Mô tả |
| :--- | :--- | :---: | :--- |
| `GET` | `/api/v1/audit-logs` | `SystemAdmin` | Lấy danh sách nhật ký hệ thống kèm bộ lọc đa tiêu chí và phân trang. |
| `GET` | `/api/v1/audit-logs/{id}` | `SystemAdmin` | Lấy thông tin chi tiết một bản ghi nhật ký (kèm JSON diff đầy đủ). |
| `GET` | `/api/v1/audit-logs/metadata` | `SystemAdmin` | Lấy danh sách danh mục phục vụ bộ lọc: danh sách Actions, EntityTypes. |

> **Lưu ý**: Tuyệt đối không cung cấp các phương thức `POST`, `PUT`, `PATCH`, `DELETE` trên tài nguyên `/api/v1/audit-logs` để đảm bảo tính bất biến toàn vẹn của dữ liệu nhật ký hệ thống (PB-13, PB-49).
