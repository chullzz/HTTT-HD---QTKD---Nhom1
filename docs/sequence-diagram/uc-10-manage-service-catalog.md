# [UC-10] Quản lý danh mục dịch vụ (Sequence Diagram)

- **Actor**: Quản trị hệ thống
- **Mục tiêu**: Thêm, sửa, ngừng sử dụng hoặc xóa Dịch vụ trong danh mục dùng chung khi lập Hợp đồng, Bảng giá, sản lượng và Bảng thanh toán.
- **Ràng buộc chính**: Mã dịch vụ duy nhất; Dịch vụ đã được dùng ở Bảng giá, sản lượng hoặc Bảng thanh toán thì không đổi được mã và đơn vị tính, không xóa được mà chỉ ngừng sử dụng (PB-10); mọi thay đổi ghi Nhật ký thao tác với giá trị trước/sau trong cùng transaction.
- **Đặc tả**: [UC-10 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-10.

## 1. Xem danh sách và thêm dịch vụ (luồng chính)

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

    QTHT->>UI: 1. Chọn "Danh mục dịch vụ"
    UI->>API: GET /api/v1/services?group=&status=&q=
    API->>DB: SELECT Services JOIN ServiceGroups (lọc nhóm, trạng thái, từ khóa)
    DB-->>API: Danh sách dịch vụ
    API-->>UI: 200 OK
    UI-->>QTHT: 2. Hiển thị danh sách theo nhóm, ô tìm kiếm, lọc trạng thái

    QTHT->>UI: 3. Chọn "Thêm dịch vụ"
    UI->>API: GET /api/v1/service-groups
    API->>DB: SELECT ServiceGroups
    DB-->>API: Nhóm dịch vụ (vận chuyển, lưu kho, bốc xếp, vận hành thiết bị)
    API-->>UI: 200 OK
    UI-->>QTHT: 4. Form: mã, tên, nhóm, đơn vị tính, thuế suất mặc định, cờ "bắt buộc trên bảng thanh toán", mô tả

    QTHT->>UI: 5. Nhập thông tin, nhấn "Lưu"
    UI->>API: POST /api/v1/services
    activate API
    API->>API: 6a. Kiểm tra trường bắt buộc, thuế suất hợp lệ
    alt Thiếu hoặc sai dữ liệu (A6)
        API-->>UI: 400 Bad Request (chi tiết trường lỗi)
        UI-->>QTHT: Đánh dấu trường lỗi, giữ dữ liệu, quay lại bước 5
    else Dữ liệu hợp lệ
        API->>DB: 6b. SELECT 1 FROM Services WHERE Code = @Code
        DB-->>API: Kết quả
        alt Mã dịch vụ đã tồn tại (A6)
            API-->>UI: 409 Conflict (mã đã tồn tại)
            UI-->>QTHT: Báo trùng mã, quay lại bước 5
        else Mã chưa tồn tại
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: Dịch vụ + Nhật ký thao tác
                API->>DB: INSERT INTO Services (Code, Name, ServiceGroupId, Unit, DefaultTaxRate, IsMandatoryOnPayment, Status='Active')
                API->>DB: INSERT INTO AuditLogs (UserId, Action='CreateService', After=..., Result='Success')
                DB-->>API: Commit
            end
            API-->>UI: 201 Created
            UI-->>QTHT: 7. Thông báo thành công, dịch vụ ở trạng thái "Đang sử dụng"
        end
    end
    deactivate API
```

## 2. Sửa dịch vụ (A3.1)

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

    QTHT->>UI: Chọn dịch vụ → "Sửa"
    UI->>API: GET /api/v1/services/{id}
    API->>DB: SELECT Service + kiểm tra đã được dùng (PriceListLines, ProductionVolumes, PaymentSheetLines)
    DB-->>API: Dịch vụ, cờ isInUse
    API-->>UI: 200 OK
    UI-->>QTHT: Form với dữ liệu hiện tại, khóa mã và đơn vị tính nếu isInUse

    QTHT->>UI: Sửa tên, mô tả, thuế suất mặc định, cờ bắt buộc → "Lưu"
    UI->>API: PUT /api/v1/services/{id}
    activate API
    API->>DB: SELECT Service + kiểm tra đã được dùng
    DB-->>API: Giá trị hiện tại, isInUse
    alt Đổi mã hoặc đơn vị tính khi dịch vụ đã được dùng
        API-->>UI: 409 Conflict (không đổi được mã/đơn vị tính)
        UI-->>QTHT: Báo lỗi, giữ form
    else Dữ liệu không hợp lệ hoặc mã mới bị trùng (A6)
        API-->>UI: 400 / 409
        UI-->>QTHT: Đánh dấu lỗi, giữ form
    else Hợp lệ
        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: cập nhật + Nhật ký thao tác (trước/sau)
            API->>DB: UPDATE Services SET Name, Description, DefaultTaxRate, IsMandatoryOnPayment, ...
            API->>DB: INSERT INTO AuditLogs (Action='UpdateService', Before=..., After=...)
            DB-->>API: Commit
        end
        API-->>UI: 200 OK
        UI-->>QTHT: Thông báo cập nhật thành công
    end
    deactivate API
    Note over UI,DB: Thuế suất trên danh mục chỉ là mặc định, Bảng thanh toán đã lập giữ thuế tại thời điểm lập
```

## 3. Ngừng sử dụng dịch vụ (A3.2)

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

    QTHT->>UI: Chọn dịch vụ → "Ngừng sử dụng" → xác nhận
    UI->>API: POST /api/v1/services/{id}/deactivate
    activate API
    API->>DB: SELECT Status FROM Services WHERE Id = @id
    DB-->>API: Trạng thái hiện tại
    alt Dịch vụ đã ngừng sử dụng
        API-->>UI: 409 Conflict
        UI-->>QTHT: Báo dịch vụ đã ở trạng thái "Ngừng sử dụng"
    else Đang sử dụng
        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: đổi trạng thái + Nhật ký thao tác
            API->>DB: UPDATE Services SET Status='Inactive'
            API->>DB: INSERT INTO AuditLogs (Action='DeactivateService', Before='Active', After='Inactive')
            DB-->>API: Commit
        end
        API-->>UI: 200 OK
        UI-->>QTHT: Thông báo thành công
    end
    deactivate API
    Note over UI,DB: Dịch vụ ngừng sử dụng không hiện khi tạo hồ sơ mới, hồ sơ đã có giữ nguyên, hợp đồng đang hiệu lực vẫn ghi nhận được sản lượng của dịch vụ này
```

## 4. Xóa dịch vụ (A3.3)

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

    QTHT->>UI: Chọn dịch vụ → "Xóa" → xác nhận
    UI->>API: DELETE /api/v1/services/{id}
    activate API
    API->>DB: Kiểm tra dịch vụ đã được dùng ở Hợp đồng, Bảng giá, sản lượng, Bảng thanh toán
    DB-->>API: isInUse
    alt Đã được dùng
        API-->>UI: 409 Conflict (gợi ý "Ngừng sử dụng")
        UI-->>QTHT: Không xóa, đề nghị chuyển sang "Ngừng sử dụng"
    else Chưa được dùng
        rect rgb(240, 248, 255)
            Note over API,DB: Transaction: xóa + Nhật ký thao tác
            API->>DB: DELETE FROM Services WHERE Id = @id
            API->>DB: INSERT INTO AuditLogs (Action='DeleteService', Before=...)
            DB-->>API: Commit
        end
        API-->>UI: 204 No Content
        UI-->>QTHT: Thông báo đã xóa
    end
    deactivate API
```
