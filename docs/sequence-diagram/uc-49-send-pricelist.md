# [UC-49] Gửi khách hàng bảng giá / Xuất file bảng giá (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh (`SalesStaff`)
- **Mục tiêu**: 
  - Xuất bảng giá đang có hiệu lực ra tệp PDF chính thức có ghi rõ phiên bản và thời gian áp dụng để lưu trữ hoặc cung cấp cho đối tác (nghiệm thu PB-50).
  - Gửi bảng giá đúng phiên bản đang hiệu lực đến khách hàng qua các kênh hỗ trợ (Cổng khách hàng / Email) và lưu vết lịch sử gửi (đặc tả UC-49).
- **Ràng buộc nghiệp vụ & kỹ thuật chính**:
  - **Tiền điều kiện**: 
    - Nhân viên Kinh doanh đã đăng nhập và được phân quyền gửi / xuất bảng giá.
    - Hồ sơ khách hàng đã tồn tại, ở trạng thái Đang hoạt động (`Active`).
    - Tồn tại bảng giá đã được phê duyệt và đang còn hiệu lực (`Active`) cho dịch vụ / khách hàng tương ứng.
  - **Quy cách tệp PDF xuất ra (PB-50)**:
    - Tệp PDF sinh tự động từ dữ liệu hệ thống, ghi rõ: Mã bảng giá (`Code`), Số phiên bản (`Version`), Thời gian áp dụng (`EffectiveStartDate` - `EffectiveEndDate`), Tên khách hàng / Hợp đồng áp dụng, Danh sách dịch vụ và Đơn giá tương ứng, Thông tin doanh nghiệp Công ty ABC.
  - **Lưu vết gửi bảng giá (Audit & Transmission History)**:
    - Lưu lại thông tin lịch sử gửi: Khách hàng nhận, Phiên bản bảng giá gửi đi, Người thực hiện, Thời điểm gửi và Trạng thái gửi (`Sent`, `Failed`).
    - Cho phép NVKD gửi lại nếu việc truyền tin qua kênh khách hàng gặp lỗi tạm thời.
  - **Kiểm soát tính hợp lệ trước khi gửi**: Nếu bảng giá vừa bị thay thế bởi phiên bản mới (`Superseded`) hoặc hết hạn (`Expired`), hệ thống từ chối và yêu cầu làm mới danh sách để chọn phiên bản hợp lệ.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKD as Nhân viên Kinh doanh
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant PDF as Dịch vụ sinh PDF (PDF Generator)
    participant Portal as Cổng khách hàng / Email Service
    end

    NVKD->>UI: 1. Mở hồ sơ Khách hàng hoặc Quản lý bảng giá, chọn chức năng Báo giá
    UI->>API: GET /api/v1/customers/{customerId}/applicable-pricelists
    
    API->>DB: Truy vấn Khách hàng và các Bảng giá đang hiệu lực (Status = 'Active')
    DB-->>API: Dữ liệu Khách hàng và danh sách Bảng giá đang áp dụng
    API-->>UI: 200 OK (Danh sách Bảng giá hiệu lực, phiên bản hiện hành, danh mục dịch vụ)
    UI-->>NVKD: 2. Hiển thị thông tin Khách hàng, danh sách Bảng giá đang hiệu lực và phiên bản

    alt Không tìm thấy bảng giá nào đã duyệt hoặc đang hiệu lực cho khách hàng (Ngoại lệ A2)
        UI-->>NVKD: Hiển thị thông báo: "Chưa có bảng giá hiệu lực cho khách hàng/dịch vụ này", không cho xuất/gửi
    else Có bảng giá đang hiệu lực hợp lệ
        NVKD->>UI: 3. Chọn Bảng giá đang áp dụng, kiểm tra số phiên bản

        alt Nhánh A: Nhân viên Kinh doanh chọn "Xuất file PDF" (Nghiệm thu PB-50)
            NVKD->>UI: 4a. Nhấn "Xuất file PDF"
            UI->>API: GET /api/v1/pricelists/{id}/export-pdf
            activate API

            API->>DB: Đọc chi tiết Bảng giá, Dòng giá và kiểm tra trạng thái hiệu lực
            DB-->>API: Dữ liệu Bảng giá đang áp dụng

            alt Bảng giá đã hết hạn hoặc bị thay thế ngay trước khi xuất (Ngoại lệ A4)
                API-->>UI: 400 Bad Request ("Bảng giá đã hết hạn hoặc bị thay thế bởi phiên bản mới")
                UI-->>NVKD: Báo lỗi, yêu cầu làm mới danh sách để chọn bảng giá mới nhất
            else Bảng giá hợp lệ
                API->>PDF: Yêu cầu sinh tài liệu PDF (Mã, Version, Thời gian hiệu lực, Bảng đơn giá, Đóng dấu công ty)
                activate PDF
                PDF-->>API: Trả về luồng nhị phân (Binary Stream / File Bytes) của tệp PDF
                deactivate PDF

                API->>DB: INSERT INTO AuditLogs (UserId, Action='ExportPriceListPdf', DocumentId=@PriceListId, Version=@Version, ...)
                API-->>UI: 200 OK (Content-Type: application/pdf, Content-Disposition: attachment#59; filename="BangGia_{Code}_v{Version}.pdf")
                deactivate API
                UI-->>NVKD: 5a. Tải tệp PDF bảng giá về máy thành công
            end

        else Nhánh B: Nhân viên Kinh doanh chọn "Gửi bảng giá cho khách hàng" (Đặc tả UC-49)
            NVKD->>UI: 4b. Nhấn "Gửi bảng giá", chọn kênh gửi (Cổng khách hàng / Email) và nhập ghi chú
            UI->>API: POST /api/v1/pricelists/{id}/send<br/>{CustomerId, Channel, Notes}
            activate API

            API->>DB: Kiểm tra trạng thái Khách hàng và Bảng giá
            DB-->>API: Khách hàng Active, Bảng giá Status = 'Active'

            alt Bảng giá không còn hiệu lực
                API-->>UI: 400 Bad Request ("Bảng giá không còn hiệu lực để gửi")
                UI-->>NVKD: Yêu cầu tải lại danh sách phiên bản
            else Đủ điều kiện gửi
                API->>PDF: Sinh tệp PDF bảng giá đính kèm
                PDF-->>API: Trả về tệp PDF bảng giá chuẩn
                
                API->>Portal: Gửi thông báo bảng giá kèm tệp PDF đến Cổng khách hàng / Email
                activate Portal
                alt Kênh gửi tin báo lỗi hoặc quá thời gian phản hồi (Ngoại lệ A3)
                    Portal-->>API: Gửi thất bại (Connection Timeout / Error)
                    
                    API->>DB: INSERT INTO PriceListTransmissions (PriceListId, CustomerId, Version, Status='Failed', ErrorMessage, SentAt=NOW())
                    API-->>UI: 502 Bad Gateway ("Gửi bảng giá thất bại qua kênh truyền thông")
                    UI-->>NVKD: Thông báo gửi lỗi, ghi nhận trạng thái và cho phép bấm "Gửi lại"
                else Kênh gửi tin thành công
                    Portal-->>API: 200 OK (Gửi thông báo thành công đến khách hàng)
                    deactivate Portal

                    rect rgb(240, 248, 255)
                        Note over API,DB: Ghi nhận lịch sử gửi thành công & Audit Log
                        API->>DB: INSERT INTO PriceListTransmissions (PriceListId, CustomerId, Version, Status='Sent', Channel, SentAt=NOW())
                        API->>DB: INSERT INTO AuditLogs (UserId, Action='SendPriceListToCustomer', CustomerId=@CustomerId, Version=@Version, ...)
                        DB-->>API: Commit thành công
                    end

                    API-->>UI: 200 OK ("Bảng giá đã được gửi thành công đến khách hàng")
                    deactivate API
                    UI-->>NVKD: 5b. Thông báo gửi bảng giá thành công, hiển thị lịch sử gửi và mã tiếp nhận
                end
            end
        end
    end
```
