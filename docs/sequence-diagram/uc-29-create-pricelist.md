# [UC-29] Tạo bảng giá (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh (`SalesStaff`)
- **Mục tiêu**: Tạo bảng giá dịch vụ mới cho khách hàng hoặc hợp đồng ở trạng thái Nháp (`Draft`), phiên bản 1 (`Version = 1`), với mã bảng giá duy nhất và phạm vi áp dụng rõ ràng.
- **Ràng buộc nghiệp vụ & kỹ thuật chính**:
  - `PRC-01`: Bắt buộc có phạm vi áp dụng rõ ràng (gắn với Khách hàng đang hoạt động hoặc Hợp đồng đã duyệt/có hiệu lực).
  - `PRC-02`: Thời gian hiệu lực hợp lệ, ngày bắt đầu phải trước hoặc trùng ngày kết thúc (`EffectiveStartDate <= EffectiveEndDate`).
  - Dòng giá: Dịch vụ đang hoạt động trong danh mục (UC-10), đơn giá lớn hơn 0, không trùng dịch vụ trong cùng một bảng giá.
  - `PRC-03`: Không trùng/chồng lấn thời gian hiệu lực với bảng giá đã duyệt (`Approved`) hoặc đang áp dụng (`Active`) cho cùng đối tượng và loại dịch vụ.
  - Chống gửi trùng / double submit bằng `Idempotency-Key` (mục 5.5).
  - Ghi nhật ký thao tác (`AuditLog`).

```mermaid
sequenceDiagram
    autonumber
    actor NVKD as Nhân viên Kinh doanh
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    NVKD->>UI: 1. Chọn "Quản lý bảng giá" → "Tạo bảng giá"
    UI->>API: GET /api/v1/customers?status=Active & GET /api/v1/contracts?status=Approved,Active & GET /api/v1/services?status=Active
    activate API
    API->>DB: Truy vấn KH đang hoạt động, HĐ đã duyệt/hiệu lực và danh mục dịch vụ
    DB-->>API: Trả về danh sách đối tượng & dịch vụ khả dụng
    API-->>UI: 200 OK (Dữ liệu danh mục khả dụng)
    deactivate API
    UI-->>NVKD: 2. Hiển thị Form tạo bảng giá (Phạm vi, Thời hạn, Dòng giá, Tệp đính kèm)

    NVKD->>UI: 3. Chọn phạm vi (Khách hàng/Hợp đồng), nhập ngày hiệu lực, thêm các dòng giá (Dịch vụ, Đơn giá) & nhấn "Lưu nháp"
    
    UI->>UI: Kiểm tra dữ liệu sơ bộ tại client (Client-side validation)
    alt Dữ liệu client không hợp lệ (Trống trường bắt buộc / Ngày sai / Đơn giá <= 0)
        UI-->>NVKD: Đánh dấu các trường lỗi, giữ nguyên dữ liệu đã nhập
    else Dữ liệu hợp lệ tại client
        UI->>API: POST /api/v1/pricelists (Payload + Idempotency-Key)
        activate API
        
        API->>API: Kiểm tra Idempotency-Key (Chống double submit)
        alt Yêu cầu đã được xử lý trước đó (Trùng Idempotency-Key)
            API-->>UI: 200 OK (Trả về dữ liệu Bảng giá đã tạo trước đó)
            UI-->>NVKD: Hiển thị chi tiết bảng giá đã tạo
        else Yêu cầu mới
            API->>DB: Kiểm tra trạng thái đối tượng áp dụng (Customer / Contract)
            DB-->>API: Trả về trạng thái của đối tượng áp dụng
            
            alt Khách hàng đang Tạm ngưng (Suspended) hoặc Hợp đồng chưa duyệt
                API-->>UI: 400 Bad Request (Đối tượng áp dụng không hợp lệ theo PRC-01)
                UI-->>NVKD: Báo lỗi: Khách hàng đang tạm ngưng hoặc Hợp đồng chưa được duyệt
            else Đối tượng áp dụng hợp lệ
                API->>API: Kiểm tra điều kiện dữ liệu (PRC-01, PRC-02, Đơn giá > 0, Không trùng dịch vụ)
                alt Dữ liệu không hợp lệ (Ngày bắt đầu > kết thúc hoặc trùng dịch vụ)
                    API-->>UI: 400 Bad Request (Chi tiết các trường vi phạm)
                    UI-->>NVKD: Hiển thị thông báo lỗi chi tiết, yêu cầu điều chỉnh
                else Dữ liệu hợp lệ cơ bản
                    API->>DB: Kiểm tra chồng lấn thời gian hiệu lực (PRC-03)<br/>SELECT Id, Code, EffectiveStartDate, EffectiveEndDate FROM PriceLists<br/>WHERE TargetId = @TargetId AND Status IN ('Approved', 'Active')<br/>AND (EffectiveStartDate <= @EndDate AND EffectiveEndDate >= @StartDate)
                    DB-->>API: Trả về danh sách bảng giá trùng (nếu có)
                    
                    alt Bị trùng thời gian hiệu lực với bảng giá khác (Vi phạm PRC-03)
                        API-->>UI: 409 Conflict (Bảng giá bị trùng thời gian hiệu lực kèm Mã & Thời hạn trùng)
                        UI-->>NVKD: Hiển thị cảnh báo trùng hiệu lực với bảng giá đã có, gợi ý điều chỉnh ngày hoặc tạo phiên bản mới (UC-31)
                    else Không trùng thời gian hiệu lực (Hợp lệ)
                        API->>API: Sinh Mã bảng giá tự động (BG-YYYY-NNNN)
                        
                        rect rgb(240, 248, 255)
                            Note over API,DB: Transaction: Tạo Bảng giá Nháp + Dòng giá + Ghi Audit Log
                            API->>DB: INSERT INTO PriceLists (Code, Status='Draft', Version=1, ScopeType, TargetId, EffectiveStartDate, EffectiveEndDate, ...)
                            API->>DB: INSERT INTO PriceListItems (PriceListId, ServiceId, Unit, UnitPrice, ...)
                            API->>DB: INSERT INTO AuditLogs (UserId, Action='CreatePriceList', Status='Draft', RecordId=...)
                            DB-->>API: Giao dịch thành công (Commit)
                        end
                        
                        API-->>UI: 201 Created (Thông tin Bảng giá Nháp phiên bản 1 vừa tạo)
                        deactivate API
                        UI-->>NVKD: 7. Thông báo tạo thành công, hiển thị chi tiết bảng giá kèm nút "Chỉnh sửa" và "Gửi trình duyệt"
                    end
                end
            end
        end
    end
```
