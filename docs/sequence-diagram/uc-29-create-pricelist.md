# [UC-29] Tạo Bảng giá (Sequence Diagram)

Actor: Nhân viên Kinh doanh. Kết quả: Bảng giá Nháp, `VersionNumber = 1`, mã `BG-YYYY-NNNN`, Dòng giá và Nhật ký thao tác cùng giao dịch.

Cập nhật ngữ cảnh TASK-31 ngày 23/11/2026: [thiết kế và câu hỏi mở](../design/task-31-pricelists.md), [UC-29](../suc/suc17-32.md), [ma trận test](../testing/task-31/README.md). Sơ đồ đối chiếu API đã triển khai. Lookup cho Kinh doanh dùng `GET /api/v1/pricelists/lookups`; không gọi GET quản lý danh mục bị giới hạn Quản trị.

Ràng buộc: PRC-01 phạm vi/đối tượng hợp lệ; PRC-02 ngày hợp lệ; ít nhất một Dòng giá, Dịch vụ Active, đơn giá > 0, không lặp Dịch vụ; UC-29 bước 5 kiểm trùng với Approved/Active. Khách hàng và Hợp đồng bắt buộc; kỳ Bảng giá nằm trong kỳ Hợp đồng theo [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md). Phạm vi, khoảng ngày đóng, quyền Owner/Trưởng phòng và Idempotency-Key được mô tả trong thiết kế TASK-31.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Owner as Nhân viên Kinh doanh
    participant UI as Form Bảng giá
    participant API as API Bảng giá
    participant DB as PostgreSQL
    end
    Owner->>UI: Chọn Tạo bảng giá
    UI->>API: Đọc phạm vi và Dịch vụ được phép chọn
    API->>DB: Lọc theo quyền và trạng thái nghiệp vụ
    DB-->>API: Khách hàng/Hợp đồng/Dịch vụ khả dụng
    API-->>UI: Dữ liệu lookup, đơn vị theo Dịch vụ
    Owner->>UI: Nhập phạm vi, ngày, nhiều Dòng giá, Lưu nháp
    UI->>UI: Kiểm tra sơ bộ, khóa nút trong lúc gửi
    UI->>API: POST /api/v1/pricelists + Idempotency-Key
    API->>API: Xác thực người gọi và quyền tạo
    alt Retry của lần tạo đã thành công
        API-->>UI: 200, trả đúng Bảng giá đã tạo (khóa trùng khác nội dung: 409)
    else Lần tạo mới
        API->>DB: Đọc lại phạm vi, quan hệ, trạng thái, Đơn vị tính
        API->>API: Kiểm PRC-01/02, dòng giá dương, Dịch vụ không lặp
        alt Dữ liệu không hợp lệ
            API-->>UI: 400, lỗi theo trường/dòng, không ghi dữ liệu
        else Dữ liệu hợp lệ
            API->>DB: Tìm Approved/Active cùng phạm vi và Dịch vụ giao kỳ
            alt Có xung đột
                API-->>UI: 409, mã/phạm vi/kỳ bị trùng trong quyền xem
            else Không trùng
                rect rgb(240,248,255)
                    Note over API,DB: Giao dịch tạo nguyên tử, sinh mã xử lý va chạm unique
                    API->>DB: Lưu price_lists (Draft, VersionNumber=1)
                    API->>DB: Lưu price_list_lines (Unit từ danh mục)
                    API->>DB: Lưu Nhật ký tạo thành công
                    API->>DB: Commit hoặc rollback toàn bộ khi lỗi
                end
                API-->>UI: 201, chi tiết Bảng giá vừa tạo
            end
        end
    end
    UI-->>Owner: Thành công mở chi tiết. Lỗi giữ form và chỉ rõ trường
    Note over UI,API: Gửi duyệt là thao tác riêng ở chi tiết (UC-03), không tự gửi khi Lưu nháp
```

Tên trong schema: `PriceListLine`, `EffectiveFrom/EffectiveTo`, `VersionNumber`, `PreviousVersionId`; `Version` là concurrency token. Sơ đồ không tạo các cột `ScopeType`, `TargetId`, `ParentPriceListId` hay bảng `PriceListItems` mới. Chi tiết biên kỳ và dữ liệu ngày kết thúc null ở thiết kế TASK-31.
