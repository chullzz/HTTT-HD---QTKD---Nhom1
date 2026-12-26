# [UC-21] Tạm ngưng / kích hoạt lại khách hàng (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh. Trưởng phòng Kinh doanh cũng được thực hiện vì dữ liệu Khách hàng được phòng Kinh doanh quản lý chung (như UC-11).
- **Mục tiêu**: Chuyển Khách hàng Đang hoạt động (`Active`) sang Tạm ngưng (`Suspended`) để chặn lập Hồ sơ mới, hoặc kích hoạt lại Khách hàng Tạm ngưng để dùng tiếp hồ sơ cũ, không tạo Khách hàng mới.
- **Ràng buộc chính**: Bắt buộc nhập lý do cho cả hai thao tác (UC-21 bước 4, PB-23). Tạm ngưng không đổi trạng thái các Hợp đồng đã có. Khách hàng Tạm ngưng không chọn được khi tạo Hợp đồng. Đổi trạng thái và ghi Nhật ký thao tác (trạng thái trước/sau, lý do) trong cùng transaction, chống ghi đè bằng `Version`.
- **Đặc tả**: [UC-21 trong docs/suc/suc17-32.md](../suc/suc17-32.md), PB-23 (#65), trạng thái **Tạm ngưng** và trạng thái Hợp đồng trong [CONTEXT.md](../../CONTEXT.md).
- **Trạng thái tài liệu**: đã triển khai ở TASK-37; các endpoint `suspend` và `reactivate` nhận lý do cùng version đã đọc.

## 1. Tạm ngưng Khách hàng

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

    NVKD->>UI: 1. Mở hồ sơ Khách hàng từ danh sách Khách hàng
    UI->>API: GET /api/v1/customers/{id}
    API->>API: Xác thực, kiểm tra Vai trò Kinh doanh
    API->>DB: SELECT Customer (Status, SuspensionReason, Version) + Hợp đồng của Khách hàng (mã, tên, trạng thái)
    DB-->>API: Khách hàng và danh sách Hợp đồng
    API-->>UI: 200 OK (CustomerDetails, version, contracts)
    UI-->>NVKD: 2. Thông tin, trạng thái Đang hoạt động, lý do tạm ngưng gần nhất (nếu có), các Hợp đồng kèm trạng thái

    NVKD->>UI: 3. Chọn "Tạm ngưng"
    UI-->>NVKD: Hộp thoại nhập lý do (bắt buộc)
    opt 5. Còn Hợp đồng Chờ duyệt, Đã duyệt hoặc Hiệu lực (A5)
        UI-->>NVKD: Cảnh báo danh sách Hợp đồng đó: trạng thái giữ nguyên, chỉ chặn lập Hồ sơ mới
    end

    alt Hủy thao tác (A6)
        NVKD->>UI: Chọn "Hủy"
        UI-->>NVKD: Đóng hộp thoại, không có thay đổi
    else Xác nhận
        NVKD->>UI: 4. Nhập lý do → 6. "Xác nhận"
        alt Lý do để trống (A4)
            UI-->>NVKD: Không cho xác nhận, yêu cầu nhập lý do
        else Có lý do
            UI->>UI: Khóa nút Xác nhận
            UI->>API: POST /api/v1/customers/{id}/suspend (reason, version đã đọc)
            activate API
            API->>API: Xác thực, kiểm tra Vai trò Kinh doanh
            alt Lý do rỗng hoặc chỉ có khoảng trắng
                API-->>UI: 400 Bad Request (customer.validation_failed, lỗi trường reason)
                UI-->>NVKD: Yêu cầu nhập lý do
            else Có lý do
                API->>DB: SELECT Customer WHERE Id = @id
                DB-->>API: Khách hàng hiện tại hoặc không có kết quả
                alt Không tìm thấy
                    API-->>UI: 404 Not Found (customer.not_found)
                    UI-->>NVKD: Báo hồ sơ không còn tồn tại
                else Đã ở trạng thái Tạm ngưng
                    API-->>UI: 409 Conflict (customer.status_changed, trạng thái hiện tại)
                    UI-->>NVKD: Báo Khách hàng đã Tạm ngưng, tải lại chi tiết
                else Đang hoạt động
                    rect rgb(240, 248, 255)
                        Note over API,DB: Transaction: đổi trạng thái + Nhật ký thao tác
                        API->>DB: 7. UPDATE Customers SET Status = 'Suspended', SuspensionReason = @reason, Version = Version + 1, UpdatedAt = now() WHERE Id = @id AND Version = @version
                        DB-->>API: Số dòng cập nhật
                        alt 0 dòng: hồ sơ vừa được người khác thay đổi
                            API->>DB: Rollback
                            API-->>UI: 409 Conflict (customer.version_conflict)
                            UI-->>NVKD: Thông báo xung đột, tải lại dữ liệu mới nhất
                        else 1 dòng
                            API->>DB: INSERT Nhật ký thao tác (SuspendCustomer, người thực hiện, thời điểm, trước = Active, sau = Suspended, lý do)
                            DB-->>API: Commit
                            API-->>UI: 200 OK (CustomerDetails, version mới)
                            UI-->>NVKD: Thông báo tạm ngưng thành công, hiển thị trạng thái Tạm ngưng và nút "Kích hoạt lại"
                        end
                    end
                end
            end
            deactivate API
        end
    end

    Note over NVKD,DB: Hợp đồng đang có giữ nguyên trạng thái và vẫn xử lý bình thường, mọi Hồ sơ đã có vẫn tra cứu được.<br/>Nháp / Yêu cầu sửa chưa được gửi duyệt khi Khách hàng Tạm ngưng
```

## 2. Kích hoạt lại Khách hàng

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

    NVKD->>UI: 1. Mở hồ sơ Khách hàng Tạm ngưng
    Note over NVKD,UI: Có thể mở từ danh sách Khách hàng, hoặc từ nút "Mở hồ sơ cũ"<br/>khi Mã số thuế đăng ký mới trùng Khách hàng<br/>Tạm ngưng (UC-01 A5, UC-51)
    UI->>API: GET /api/v1/customers/{id}
    API->>DB: SELECT Customer (Status, SuspensionReason, Version) + Hợp đồng của Khách hàng
    DB-->>API: Khách hàng và danh sách Hợp đồng
    API-->>UI: 200 OK (CustomerDetails, version, contracts)
    UI-->>NVKD: 2. Trạng thái Tạm ngưng, lý do tạm ngưng gần nhất, các Hợp đồng kèm trạng thái

    alt Không đủ điều kiện hoạt động trở lại (A3)
        Note over NVKD,DB: Khi xử lý yêu cầu đăng ký mới, Nhân viên Kinh doanh từ chối yêu cầu và ghi lý do theo UC-51. Trạng thái Khách hàng giữ nguyên
    else Hủy thao tác (A6)
        NVKD->>UI: 3. Chọn "Kích hoạt lại" → "Hủy"
        UI-->>NVKD: Đóng hộp thoại, không có thay đổi
    else Kích hoạt lại
        NVKD->>UI: 3. Chọn "Kích hoạt lại" → 4. Nhập lý do → 6. "Xác nhận"
        alt Lý do để trống (A4)
            UI-->>NVKD: Không cho xác nhận, yêu cầu nhập lý do
        else Có lý do
            UI->>UI: Khóa nút Xác nhận
            UI->>API: POST /api/v1/customers/{id}/reactivate (reason, version đã đọc)
            activate API
            API->>API: Xác thực, kiểm tra Vai trò, kiểm tra lý do không rỗng
            API->>DB: SELECT Customer WHERE Id = @id
            DB-->>API: Khách hàng hiện tại
            alt Đã ở trạng thái Đang hoạt động
                API-->>UI: 409 Conflict (customer.status_changed, trạng thái hiện tại)
                UI-->>NVKD: Báo Khách hàng đã Đang hoạt động, tải lại chi tiết
            else Tạm ngưng
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: đổi trạng thái + Nhật ký thao tác, dùng lại đúng bản ghi Khách hàng
                    API->>DB: 7. UPDATE Customers SET Status = 'Active', Version = Version + 1, UpdatedAt = now() WHERE Id = @id AND Version = @version
                    DB-->>API: Số dòng cập nhật
                    alt 0 dòng: hồ sơ vừa được người khác thay đổi
                        API->>DB: Rollback
                        API-->>UI: 409 Conflict (customer.version_conflict)
                        UI-->>NVKD: Thông báo xung đột, tải lại dữ liệu mới nhất
                    else 1 dòng
                        API->>DB: INSERT Nhật ký thao tác (ReactivateCustomer, người thực hiện, thời điểm, trước = Suspended, sau = Active, lý do)
                        DB-->>API: Commit
                        API-->>UI: 200 OK (CustomerDetails, version mới)
                        UI-->>NVKD: Thông báo kích hoạt lại thành công, Khách hàng chọn được khi tạo Hợp đồng
                    end
                end
            end
            deactivate API
        end
    end
```

## 3. Chặn chọn Khách hàng Tạm ngưng khi tạo Hợp đồng

Sơ đồ này cho thấy điều kiện nghiệm thu "Khách hàng tạm ngưng không chọn được khi tạo hợp đồng" (PB-23) được bảo đảm ở cả giao diện và backend. Phần lập Hợp đồng thuộc [UC-02](uc-02-create-contract.md).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKD as Nhân viên Kinh doanh
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    NVKD->>UI: Mở form tạo Hợp đồng
    UI->>API: GET /api/v1/customers?status=Active
    API->>DB: SELECT Customers WHERE Status = 'Active'
    DB-->>API: Khách hàng Đang hoạt động
    API-->>UI: 200 OK (danh sách không có Khách hàng Tạm ngưng)
    UI-->>NVKD: Ô chọn Khách hàng chỉ gồm Khách hàng Đang hoạt động

    NVKD->>UI: Lưu Hợp đồng
    UI->>API: POST /api/v1/contracts (customerId, ...)
    API->>DB: SELECT Customer WHERE Id = @customerId
    DB-->>API: Khách hàng
    alt Khách hàng Tạm ngưng (ví dụ vừa bị tạm ngưng sau khi mở form)
        API-->>UI: 400 Bad Request (lỗi trường customerId)
        UI-->>NVKD: Báo Khách hàng không còn hoạt động, cần kích hoạt lại (UC-21) trước khi tạo Hợp đồng
    else Đang hoạt động
        API-->>UI: Tiếp tục luồng UC-02
    end
```

## Các điểm cần giữ khi triển khai

- **Lý do bắt buộc** cho cả tạm ngưng và kích hoạt lại; backend từ chối lý do rỗng hoặc chỉ có khoảng trắng, độc lập với giao diện.
- **Lý do tạm ngưng gần nhất** lưu ở `Customer.SuspensionReason` và vẫn được giữ sau khi kích hoạt lại, để hiển thị ở bước 2 lần sau. Lý do kích hoạt lại chỉ ghi trong Nhật ký thao tác.
- **Kích hoạt lại dùng tiếp hồ sơ cũ**: cập nhật đúng bản ghi Khách hàng hiện có, giữ nguyên `Id`, `Code` và Mã số thuế. Không tạo Khách hàng mới.
- **Cảnh báo Hợp đồng** ở bước 5 chỉ để thông tin, không chặn thao tác (A5). Danh sách Hợp đồng trong chi tiết Khách hàng lấy mọi Hợp đồng của Khách hàng, không lọc theo Người phụ trách, vì nếu lọc thì cảnh báo có thể bỏ sót Hợp đồng. Các trạng thái cần cảnh báo: Chờ duyệt (`PendingApproval`), Đã duyệt (`Approved`), Hiệu lực (`Active`).
- **Trạng thái Hợp đồng không đổi** khi tạm ngưng Khách hàng; transaction chỉ chạm bảng `customers` và Nhật ký thao tác.
- **Chặn tạo Hợp đồng** đã có trong code: giao diện lấy danh sách `?status=Active` và backend kiểm tra `customer.Status != CustomerStatus.Active` khi tạo Hợp đồng và khi Gửi duyệt (`ContractsController`, `ContractSubmissionValidator`). TASK-37 thêm test cho trường hợp Khách hàng bị Tạm ngưng.
- **Nhật ký thao tác**: `SuspendCustomer` và `ReactivateCustomer` ghi trạng thái trước/sau và lý do vào Nhật ký thao tác dùng chung (`system_audit_logs`: `StatusBefore`, `StatusAfter`, `Note`), không ghi vào `customer_audit_logs` (xem ghi chú tương ứng ở [UC-11](uc-11-update-customer.md)). TASK-40 hợp nhất hai bảng này.
- **Ngoài phạm vi sơ đồ**: chặn chọn Khách hàng Tạm ngưng khi lập Bảng giá (UC-29) thuộc task bảng giá. Hành vi của tài khoản cổng khách hàng khi Khách hàng Tạm ngưng (vẫn đăng nhập, không gửi được yêu cầu mới, UC-56) thuộc các task cổng khách hàng. Từ chối yêu cầu đăng ký ở A3 thuộc UC-51.
- **CTR-02 khi Gửi duyệt**: Khách hàng Tạm ngưng vẫn chặn Gửi duyệt Hợp đồng Nháp / Yêu cầu sửa. Các Lượt duyệt đã chạy tiếp tục bình thường; kích hoạt lại Khách hàng trước khi Gửi duyệt mới (chốt TASK-37 ngày 22/11/2026).
