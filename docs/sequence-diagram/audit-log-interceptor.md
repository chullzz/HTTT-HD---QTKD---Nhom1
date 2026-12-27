# [PB-13] Cơ chế tự động ghi nhật ký hệ thống (Audit Log Interceptor)

- **Mục tiêu**: Tự động ghi nhận mọi thao tác quan trọng trên các đối tượng nghiệp vụ (Khách hàng, Hợp đồng, Bảng giá, Lượt duyệt, Tài khoản nhân viên...) khi lưu dữ liệu vào cơ sở dữ liệu mà không cần gọi ghi log thủ công ở từng Service/Controller.
- **Ràng buộc chính**:
  - **Tự động bắt vết qua DbContext**: Interceptor chặn sự kiện `SaveChangesAsync` trong Entity Framework Core, duyệt qua `ChangeTracker.Entries()` để phát hiện các thực thể được thêm mới (`Added`), chỉnh sửa (`Modified`) hoặc thay đổi trạng thái (PB-13).
  - **Cùng một Transaction (Atomicity)**: Bản ghi nhật ký được lưu trong cùng giao dịch cơ sở dữ liệu với thao tác nghiệp vụ. Thao tác thất bại (Exception/Rollback) thì **không để lại nhật ký** (điều kiện nghiệm thu PB-13).
  - **Bất biến (Immutable / Append-Only)**: Bản ghi nhật ký chỉ được phép tạo mới (`INSERT`), cấm tuyệt đối chỉnh sửa (`UPDATE`) hoặc xóa (`DELETE`), kể cả tài khoản Quản trị hệ thống (PB-13).
  - **Cấu trúc lưu trữ**: Bảng `system_audit_logs` (lớp `SystemAuditLog`), lưu trữ người thực hiện, thời điểm UTC, hành động, loại thực thể, mã thực thể, trạng thái trước/sau, diff thay đổi dạng JSONB (`ChangesJson`), ghi chú lý do và địa chỉ IP client.
- **Đặc tả liên quan**: Hậu điều kiện "ghi nhật ký" của các UC trong [docs/suc/](../suc/), User Story [PB-13](../../README.md), thuật ngữ `AuditLog` trong [CONTEXT.md](../../CONTEXT.md).

---

## 1. Sơ đồ trình tự tự động ghi nhật ký (Luồng chính và Ngoại lệ Transaction)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor User as Người dùng (NVKD, Pháp chế, BGĐ, QTHT)
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API (Controller / Service)
    participant Context as AppDbContext (EF Core)
    participant Interceptor as AuditLogInterceptor
    participant CurrentUser as CurrentUserService
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    User->>UI: Thực hiện thao tác nghiệp vụ (Tạo, sửa Khách hàng, Hợp đồng, duyệt, khóa tài khoản...)
    UI->>API: Gửi HTTP Request kèm JWT Token và dữ liệu thao tác
    activate API

    API->>API: Kiểm tra xác thực, phân quyền và validate nghiệp vụ
    API->>Context: Cập nhật hoặc thêm mới thực thể vào DbContext
    API->>Context: Gọi await dbContext.SaveChangesAsync()
    activate Context

    Context->>Interceptor: Kích hoạt SavingChangesAsync(eventData)
    activate Interceptor

    Interceptor->>CurrentUser: Lấy thông tin ngữ cảnh người dùng hiện tại
    CurrentUser-->>Interceptor: UserId (hoặc CustomerAccountId), ClientIpAddress

    Interceptor->>Context: Lấy danh sách ChangeTracker.Entries() thay đổi
    Context-->>Interceptor: Trả về danh sách EntityEntry (Added, Modified, Deleted)
    Note over Interceptor: Lọc thực thể nghiệp vụ (Customer, Contract, PriceList, User...)<br/>Bỏ qua OutboxEvent và SystemAuditLog

    loop Duyệt từng Entry thay đổi
        Interceptor->>Interceptor: Xác định Action, EntityType, EntityId, EntityCode
        Interceptor->>Interceptor: Trích xuất StatusBefore và StatusAfter nếu có thuộc tính Status
        Interceptor->>Interceptor: So sánh OriginalValues và CurrentValues để tạo ChangesJson (JSONB diff)
        Interceptor->>Context: Thêm bản ghi: Set SystemAuditLog Add(newLogEntry)
    end

    Interceptor-->>Context: Hoàn tất chặn, trả về InterceptionResult
    deactivate Interceptor

    Context->>DB: Mở Database Transaction và thực thi batch lệnh SQL
    Note over Context,DB: Gửi đồng thời lệnh thay đổi nghiệp vụ và lệnh INSERT INTO system_audit_logs

    alt Giao dịch thành công (Commit)
        DB-->>Context: SQL thực thi thành công và Commit Transaction
        Context-->>API: Trả về số dòng bị ảnh hưởng (Saved changes)
        deactivate Context
        API-->>UI: 200 OK hoặc 201 Created (Thao tác thành công, nhật ký đã được lưu)
        deactivate API
        UI-->>User: Hiển thị thông báo thành công
    else Thao tác thất bại hoặc lỗi ràng buộc DB (Rollback)
        activate Context
        DB-->>Context: Ngoại lệ DB (DbUpdateException, ConcurrencyException, Timeout...)
        Context->>DB: ROLLBACK TRANSACTION
        Note over CurrentUser,DB: Toàn bộ thay đổi nghiệp vụ<br/>và bản ghi SystemAuditLog bị hủy bỏ.<br/>Không để lại nhật ký rác (PB-13)
        DB-->>Context: Rollback hoàn tất, giải phóng transaction
        Context-->>API: Ném Exception lên tầng trên
        deactivate Context
        activate API
        API-->>UI: 400 Bad Request, 409 Conflict hoặc 500 Error
        deactivate API
        UI-->>User: Hiển thị thông báo lỗi, giữ nguyên dữ liệu trên form
    end
```

---

## 2. Sơ đồ cơ chế chống sửa hoặc xóa nhật ký (Immutability Enforcement)

Nhật ký hệ thống là bất biến (`Append-Only`). Không ai được quyền sửa hay xóa nhật ký, kể cả Quản trị hệ thống. Hệ thống thiết lập cơ chế bảo vệ đa lớp (Defense-in-Depth):

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor User as Người dùng / QTHT (hoặc Kẻ tấn công)
    actor Dev as Lập trình viên (Code Backend)
    actor DBA as Quản trị viên DB (hoặc Kẻ có quyền truy cập CSDL)
    participant API as Backend API
    participant Context as AppDbContext (EF Core)
    participant Interceptor as AuditLogInterceptor
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    alt Trường hợp 1: Người dùng / Kẻ tấn công cố gọi API chỉnh sửa hoặc xóa
        User->>API: Gửi PUT hoặc DELETE /api/v1/audit-logs/{id}
        API-->>User: 405 Method Not Allowed (Hệ thống không cung cấp endpoint sửa hoặc xóa AuditLog)
    else Trường hợp 2: Lập trình viên vô tình viết code EF Core cập nhật hoặc xóa SystemAuditLog
        Dev->>Context: Gọi db.SystemAuditLogs.Remove(log) hoặc sửa thuộc tính rồi SaveChangesAsync()
        Context->>Interceptor: Kích hoạt SavingChangesAsync
        Interceptor->>Interceptor: Kiểm tra: Phát hiện EntityState khác Added trên thực thể SystemAuditLog
        Interceptor-->>Context: Ném InvalidOperationException (Nhật ký hệ thống là bất biến, không thể sửa hoặc xóa)
        Context-->>Dev: Ném InvalidOperationException ra tầng gọi hàm (Chặn đứng thao tác)
    else Trường hợp 3: Thao tác can thiệp trực tiếp tại CSDL (Cấp độ CSDL)
        DBA->>DB: Chạy trực tiếp: UPDATE hoặc DELETE FROM system_audit_logs WHERE id = ...
        DB->>DB: Kích hoạt Database Trigger:<br/>BEFORE UPDATE OR DELETE<br/>ON system_audit_logs
        Note over Context,DB: Trigger chặn đứng thao tác:<br/>RAISE EXCEPTION 'Bảng system_audit_logs là bất biến<br/>(append-only), không được phép sửa hoặc xóa!'<br/>Đồng thời App DB Role chỉ có quyền SELECT, INSERT<br/>(thu hồi UPDATE, DELETE)
        DB-->>DBA: ERROR: Bảng system_audit_logs là bất biến (append-only), không được phép sửa hoặc xóa!
    end
```

---

## 3. Cấu trúc dữ liệu thực thể `SystemAuditLog`

Bản ghi nhật ký được lưu tại bảng `system_audit_logs` với các trường chi tiết:

| Tên trường | Kiểu dữ liệu | Bắt buộc | Diễn giải nghiệp vụ |
| :--- | :--- | :---: | :--- |
| `Id` | `Guid` (UUID) | Có | Khóa chính của bản ghi nhật ký. |
| `UserId` | `Guid?` | Không | ID nhân viên nội bộ thực hiện (null nếu là khách hàng hoặc tác vụ tự động). |
| `CustomerAccountId` | `Guid?` | Không | ID tài khoản khách hàng thực hiện qua Cổng khách hàng (null nếu là nhân viên). |
| `Action` | `varchar(50)` | Có | Tên hành động nghiệp vụ: `CreateCustomer`, `UpdateContract`, `SubmitContract`, `ApproveContract`, `LockUser`... |
| `EntityType` | `varchar(50)` | Có | Loại đối tượng: `Customer`, `Contract`, `PriceList`, `User`, `ApprovalInstance`... |
| `EntityId` | `Guid` | Có | ID của đối tượng bị tác động. |
| `EntityCode` | `varchar(50)` | Không | Mã định danh nghiệp vụ dễ đọc: số HĐ (`HD-2026-0001`), mã KH (`KH-2026-0002`)... |
| `StatusBefore` | `varchar(50)` | Không | Trạng thái của đối tượng trước khi thực hiện thao tác. |
| `StatusAfter` | `varchar(50)` | Không | Trạng thái của đối tượng sau khi hoàn tất thao tác. |
| `ChangesJson` | `jsonb` | Không | JSON lưu chi tiết các trường dữ liệu thay đổi (diff thuộc tính cũ vs mới). |
| `Note` | `text` | Không | Ghi chú bổ sung hoặc lý do (ví dụ: lý do yêu cầu sửa, lý do từ chối, lý do hủy). |
| `IpAddress` | `varchar(45)` | Không | Địa chỉ IP của máy khách gửi yêu cầu (hỗ trợ cả IPv4 và IPv6). |
| `CreatedAt` | `timestamptz` | Có | Thời điểm ghi nhận nhật ký (UTC). |
