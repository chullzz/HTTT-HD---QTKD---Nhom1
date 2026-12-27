# [UC-02] Tạo hợp đồng (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh
- **Mục tiêu**: Tạo hợp đồng mới ở trạng thái Nháp (`Draft`) gắn với khách hàng đang hoạt động, có số hợp đồng duy nhất (`HD-YYYY-NNNN`).
- **Ràng buộc chính**: Khách hàng phải ở trạng thái `Active`, ngày bắt đầu <= ngày kết thúc, giá trị > 0, tệp đính kèm hợp lệ (PDF/DOCX), Idempotency-Key bắt buộc dạng UUID. Giao diện sinh khóa mỗi lần mở form và giữ nguyên khi thử lưu lại; hai request song song cùng khóa bị chặn bởi ràng buộc duy nhất `(created_by, create_key)`.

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

    NVKD->>UI: 1. Chọn "Quản lý hợp đồng" → "Tạo hợp đồng mới"
    UI->>API: GET /api/v1/customers?status=Active & GET /api/v1/services
    API->>DB: Truy vấn KH đang hoạt động và danh mục dịch vụ
    DB-->>API: Trả về danh sách dữ liệu
    API-->>UI: 200 OK (Danh sách KH và dịch vụ)
    UI-->>NVKD: 2. Hiển thị Form tạo hợp đồng & danh sách KH khả dụng

    NVKD->>UI: 3. Chọn Khách hàng, nhập hiệu lực, giá trị, điều khoản, upload tệp & nhấn "Lưu nháp"

    UI->>UI: Kiểm tra dung lượng & định dạng tệp (PDF/DOCX)
    alt Tệp đính kèm sai định dạng hoặc vượt dung lượng
        UI-->>NVKD: Từ chối tệp, báo lỗi và giữ nguyên form
    else Tệp hợp lệ
        UI->>API: POST /api/v1/contracts (Payload + File đính kèm + Idempotency-Key)
        activate API

        API->>DB: Tìm hợp đồng theo (người tạo, Idempotency-Key)
        DB-->>API: Hợp đồng đã tạo (nếu có) kèm hash nội dung
        opt Khóa đã dùng: bấm "Lưu nháp" nhiều lần (A4.3)
            API-->>UI: 200 OK (hợp đồng đã tạo) nếu cùng nội dung, 409 Conflict nếu khác nội dung
            Note over UI,API: Kết thúc, không tạo hợp đồng thứ hai
        end

        API->>DB: SELECT Id, Status FROM Customers WHERE Id = @CustomerId
        DB-->>API: Thông tin trạng thái Khách hàng

        alt Khách hàng không tồn tại hoặc ở trạng thái Tạm ngưng (Suspended)
            API-->>UI: 400 Bad Request (Khách hàng không khả dụng để lập HĐ)
            UI-->>NVKD: Thông báo lỗi trạng thái khách hàng
        else Khách hàng hợp lệ (Active)
            API->>API: Kiểm tra logic (Ngày bắt đầu <= Ngày kết thúc, Giá trị > 0)
            alt Dữ liệu không hợp lệ
                API-->>UI: 400 Bad Request (Chi tiết các trường lỗi)
                UI-->>NVKD: Đánh dấu lỗi, yêu cầu chỉnh sửa lại form
            else Dữ liệu hợp lệ
                API->>API: Sinh Mã hợp đồng tự động (HD-YYYY-NNNN)
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: Tạo hợp đồng Nháp + Tệp đính kèm + Audit Log
                    API->>DB: INSERT INTO Contracts (Code, CustomerId, Status='Draft', Value, EffectiveDates, ...)
                    API->>DB: INSERT INTO Attachments (ContractId, FilePath, FileSize, ...)
                    API->>DB: INSERT INTO AuditLogs (UserId, Action='CreateContract', Status='Draft', ...)
                    DB-->>API: Giao dịch thành công (Commit)
                end

                API-->>UI: 201 Created (Thông tin hợp đồng nháp vừa lưu)
                deactivate API
                UI-->>NVKD: Thông báo lưu nháp thành công, hiển thị trang chi tiết kèm nút "Gửi trình duyệt"
            end
        end
    end
```
