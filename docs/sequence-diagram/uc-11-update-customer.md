# [UC-11] Cập nhật hồ sơ khách hàng (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh. Trưởng phòng Kinh doanh cũng được thực hiện vì dữ liệu Khách hàng được phòng Kinh doanh quản lý chung và Vai trò cấp trên chứa đủ quyền cần thiết (CONTEXT.md, quyết định 5 của UC-01).
- **Mục tiêu**: Sửa mọi thông tin của Khách hàng trừ Mã khách hàng; các màn hình Hợp đồng đọc thông tin Khách hàng hiện tại. Thông tin tại thời điểm lập Hồ sơ chưa được lưu riêng (xem docs/deferred.md).
- **Ràng buộc chính**: Kiểm tra dữ liệu như khi tạo mới (UC-01). Nếu Mã số thuế thay đổi thì mã mới, sau khi chuẩn hóa, chưa thuộc Khách hàng khác. Chống sửa đè bằng cột `Version` (optimistic locking). Cập nhật Khách hàng và ghi Nhật ký thao tác (các trường thay đổi, giá trị trước/sau) trong cùng transaction. Không có thay đổi thì không ghi nhật ký.
- **Đặc tả**: [UC-11 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-11 (#62), quy tắc nhập liệu tại [Làm rõ UC-01 cho TASK-06](../design/task-06-customers-module.md#quyết-định-làm-rõ-uc-01), thuật ngữ Khách hàng trong [CONTEXT.md](../../CONTEXT.md).
- **Trạng thái tài liệu**: đã triển khai ở TASK-37; endpoint `PUT` dùng chung quy tắc nhập liệu với tạo mới.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKD as Nhân viên / Trưởng phòng Kinh doanh
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    NVKD->>UI: 1. Tìm và mở chi tiết hồ sơ Khách hàng
    UI->>API: GET /api/v1/customers/{id}
    API->>API: Xác thực, kiểm tra Vai trò Kinh doanh
    API->>DB: SELECT Customer (các trường thông tin, Status, Version)
    DB-->>API: Khách hàng
    API-->>UI: 200 OK (CustomerDetails kèm version)

    NVKD->>UI: 2. Chọn "Chỉnh sửa"
    UI-->>NVKD: 3. Form với dữ liệu hiện tại, Mã khách hàng chỉ xem

    alt Hủy thao tác (A4.2)
        NVKD->>UI: Chọn "Hủy"
        UI-->>NVKD: Không lưu, quay về trang chi tiết
    else Lưu
        NVKD->>UI: 4. Sửa tên, Mã số thuế, địa chỉ, Người đại diện, Thông tin liên hệ → "Lưu"
        UI->>UI: Chuẩn hóa và kiểm tra sơ bộ theo quy tắc UC-01
        alt Dữ liệu không hợp lệ tại giao diện
            UI-->>NVKD: Đánh dấu trường lỗi, giữ dữ liệu đã nhập
        else Gửi yêu cầu lưu
            UI->>UI: Khóa nút Lưu
            UI->>API: PUT /api/v1/customers/{id} (thông tin Khách hàng + version đã đọc)
            activate API
            API->>API: Xác thực, kiểm tra Vai trò Kinh doanh
            API->>API: 5. Chuẩn hóa và kiểm tra trường bắt buộc, định dạng như UC-01

            alt Dữ liệu không hợp lệ (A5)
                API-->>UI: 400 Bad Request (customer.validation_failed, lỗi theo từng trường)
                UI-->>NVKD: Báo lỗi tại trường tương ứng, giữ dữ liệu, quay lại bước 4
            else Dữ liệu hợp lệ
                API->>DB: SELECT Customer WHERE Id = @id
                DB-->>API: Khách hàng hiện tại hoặc không có kết quả
                alt Không tìm thấy Khách hàng
                    API-->>UI: 404 Not Found (customer.not_found)
                    UI-->>NVKD: Báo hồ sơ không còn tồn tại
                else Không có trường nào thay đổi so với dữ liệu đã lưu (A4.1)
                    API-->>UI: 200 OK (không thay đổi, version giữ nguyên)
                    UI-->>NVKD: Thông báo "Không có thay đổi"
                    Note over API,DB: Không cập nhật, không ghi Nhật ký thao tác
                else Có thay đổi
                    opt Mã số thuế thay đổi
                        API->>DB: SELECT Customer WHERE TaxCode = @taxCodeĐãChuẩnHóa AND Id <> @id
                        DB-->>API: Khách hàng khác hoặc không có kết quả
                    end
                    alt Mã số thuế đã thuộc Khách hàng khác (A5)
                        API-->>UI: 409 Conflict (customer.tax_code_exists, Khách hàng đang giữ mã)
                        UI-->>NVKD: Báo lỗi tại trường Mã số thuế, giữ dữ liệu, quay lại bước 4
                    else Mã số thuế không trùng
                        rect rgb(240, 248, 255)
                            Note over API,DB: Transaction: cập nhật Khách hàng + Nhật ký thao tác
                            API->>DB: 6. UPDATE Customers SET ..., Version = Version + 1, UpdatedAt = now() WHERE Id = @id AND Version = @version
                            DB-->>API: Số dòng cập nhật
                            alt 0 dòng: người khác đã sửa từ lúc mở (A6)
                                API->>DB: Rollback
                                API-->>UI: 409 Conflict (customer.version_conflict)
                                UI->>API: GET /api/v1/customers/{id}
                                API-->>UI: Dữ liệu mới nhất kèm version mới
                                UI-->>NVKD: Thông báo xung đột, hiển thị dữ liệu mới nhất để sửa lại
                            else Vi phạm ràng buộc duy nhất Mã số thuế (yêu cầu khác vừa lưu)
                                API->>DB: Rollback
                                API-->>UI: 409 Conflict (customer.tax_code_exists)
                                UI-->>NVKD: Báo lỗi tại trường Mã số thuế
                            else 1 dòng
                                API->>DB: 7. INSERT Nhật ký thao tác (UpdateCustomer, người sửa, thời điểm, các trường thay đổi: trước/sau)
                                DB-->>API: Commit
                                API-->>UI: 200 OK (CustomerDetails, version mới)
                                UI-->>NVKD: Thông báo lưu thành công, hiển thị chi tiết đã cập nhật
                            end
                        end
                    end
                end
            end
            deactivate API
            UI->>UI: Mở lại nút Lưu
        end
    end
```

## Các điểm cần giữ khi triển khai

- **Mã khách hàng không sửa được**: payload của `PUT` không có `code`; backend giữ nguyên `Code`, `Status`, `CreatedBy`, `CreatedAt` dù client gửi gì. Việc đổi trạng thái thuộc UC-21.
- **Kiểm tra như khi tạo mới** (PB-11): dùng lại đúng quy tắc chuẩn hóa và kiểm tra của UC-01 (thông tin bắt buộc, Mã số thuế 10 số hoặc `10 số-3 số`, số điện thoại, email tùy chọn). Sơ đồ không định nghĩa bộ quy tắc khác.
- **Kiểm tra trùng Mã số thuế** dùng giá trị đã chuẩn hóa và loại trừ chính Khách hàng đang sửa. Ràng buộc duy nhất `TaxCode` trong cơ sở dữ liệu vẫn là lớp bảo vệ cuối khi hai yêu cầu lưu cùng lúc.
- **Không có thay đổi** được xác định ở backend, bằng cách so sánh giá trị sau chuẩn hóa với dữ liệu đã lưu. Khi đó không tăng `Version` và không ghi Nhật ký thao tác.
- **Optimistic locking**: `Version` đã là concurrency token trên bảng `customers`. `CustomerDetails` cần trả thêm `version` để giao diện gửi lại khi lưu.
- **Lưu lại thông tin cũ và mới** (PB-11): Nhật ký thao tác chỉ chứa các trường thực sự thay đổi, mỗi trường kèm giá trị trước và sau, cùng người sửa và thời điểm. Nhật ký được ghi trong cùng transaction với cập nhật; lưu thất bại thì không để lại nhật ký.
- **Nhật ký thao tác dùng chung**: TASK-40 hợp nhất `Customers/AuditLog` và `System/SystemAuditLog`. Bảng `customer_audit_logs` hiện có unique index trên `CustomerId` và được dùng để đọc người tạo trong `GET /api/v1/customers/{id}`, nên không được ghi thêm dòng thứ hai vào bảng này. Nhật ký `UpdateCustomer` ghi vào Nhật ký thao tác dùng chung (`system_audit_logs`, trường `ChangesJson`).
- **Khách hàng Tạm ngưng** vẫn sửa được thông tin; UC-11 không giới hạn theo trạng thái.
- **Điểm vào giao diện**: danh sách trên màn hình Khách hàng tìm theo mã, tên hoặc Mã số thuế và lọc trạng thái; dùng API danh sách hiện có, chưa phân trang phía server.
