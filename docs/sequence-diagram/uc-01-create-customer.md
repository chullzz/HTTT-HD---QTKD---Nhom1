# [UC-01] Tạo hồ sơ khách hàng (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh
- **Mục tiêu**: Tạo mới một hồ sơ khách hàng trong hệ thống với mã khách hàng tự sinh (`KH-YYYY-NNNN`) và trạng thái `Active`.
- **Ràng buộc chính**: Idempotency-Key chống double submit, kiểm tra trùng MST, ghi Audit Log.

```mermaid
sequenceDiagram
    autonumber
    actor NVKD as Nhân viên Kinh doanh
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    NVKD->>UI: 1. Chọn "Quản lý khách hàng" → "Tạo khách hàng mới"
    UI-->>NVKD: 2. Hiển thị Form tạo khách hàng (Mã KH tự động sinh)
    NVKD->>UI: 3. Nhập Tên KH, Mã số thuế (MST), Địa chỉ, Đại diện, Liên hệ & nhấn "Lưu"

    UI->>UI: Kiểm tra định dạng sơ bộ tại client (Client-side validation)
    alt Dữ liệu client không hợp lệ (Trống trường bắt buộc / Sai định dạng)
        UI-->>NVKD: Đánh dấu trường lỗi, giữ nguyên dữ liệu đã nhập
    else Dữ liệu hợp lệ tại client
        UI->>API: POST /api/v1/customers (Payload + Idempotency-Key)
        activate API

        API->>API: Validate nghiệp vụ & định dạng (Server-side validation)
        alt Vi phạm định dạng / thiếu dữ liệu bắt buộc
            API-->>UI: 400 Bad Request (Danh sách trường lỗi)
            UI-->>NVKD: Hiển thị thông báo lỗi chi tiết
        else Kiểm tra trùng lặp MST
            API->>DB: SELECT Id, Code, Status FROM Customers WHERE TaxCode = @TaxCode
            DB-->>API: Trả về thông tin khách hàng nếu tồn tại

            alt MST đã tồn tại
                alt Khách hàng đang ở trạng thái Tạm ngưng (Suspended)
                    API-->>UI: 409 Conflict (Gợi ý kích hoạt lại khách hàng qua UC-21)
                    UI-->>NVKD: Thông báo MST đã tồn tại (Tạm ngưng) & gợi ý kích hoạt
                else Khách hàng đang Hoạt động (Active)
                    API-->>UI: 409 Conflict (MST đã tồn tại kèm thông tin KH trùng)
                    UI-->>NVKD: Báo lỗi trùng MST, hiển thị thông tin khách hàng hiện tại
                end
            else MST chưa tồn tại (Hợp lệ)
                API->>API: Sinh Mã khách hàng mới (Định dạng KH-YYYY-NNNN)

                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: Tạo khách hàng + Ghi Audit Log
                    API->>DB: INSERT INTO Customers (Code, Name, TaxCode, Status='Active', ...)
                    API->>DB: INSERT INTO AuditLogs (UserId, Action='CreateCustomer', RecordId, ...)
                    DB-->>API: Giao dịch thành công (Commit)
                end

                API-->>UI: 201 Created (Chi tiết hồ sơ khách hàng vừa tạo)
                deactivate API
                UI-->>NVKD: Thông báo tạo thành công, điều hướng đến trang chi tiết KH
            end
        end
    end
```
