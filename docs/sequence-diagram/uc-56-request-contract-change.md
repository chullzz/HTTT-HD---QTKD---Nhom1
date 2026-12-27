# [UC-56] Gửi đề nghị thay đổi hợp đồng (Sequence Diagram)

- **Actor**: Khách hàng (Cổng khách hàng). Tác nhân phụ: Nhân viên Kinh doanh.
- **Mục tiêu**: Khách hàng đề nghị thay đổi một Hợp đồng đang Đã duyệt hoặc Hiệu lực. Nhân viên Kinh doanh lập Phụ lục từ đề nghị (UC-25 A1), không sửa trực tiếp Hợp đồng (PB-57).
- **Ràng buộc chính**:
  - Chỉ Hợp đồng của Khách hàng đang đăng nhập.
  - Đề nghị lưu ở Yêu cầu của Khách hàng (`customer_requests`) với `RequestType = ContractChange`, `RelatedEntityType = Contract`, mã `YC-YYYY-NNNN` dùng chung chuỗi với [UC-51](uc-51-submit-service-registration.md) ([ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)).
  - Hợp đồng không đổi.
- **Đặc tả**: [UC-56 trong docs/suc/suc49-66.md](../suc/suc49-66.md), PB-57, tài khoản Khách hàng ([ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md)).
- **Triển khai**: TASK-70 (Cổng khách hàng), TASK-58 (lập Phụ lục từ đề nghị).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    actor NVKD as Nhân viên Kinh doanh
    end

    KH->>UI: 1. Mở Hợp đồng của mình, chọn "Đề nghị thay đổi"
    UI->>API: GET /api/v1/customer-portal/contracts/{id}
    API->>DB: SELECT Contract WHERE Id = @id AND CustomerId = @customerId của tài khoản
    DB-->>API: Hợp đồng hoặc không có
    alt Không thuộc Khách hàng hoặc không Đã duyệt/Hiệu lực (A1)
        API-->>UI: 404 Not Found hoặc 409 Conflict
        UI-->>KH: Không cho tạo đề nghị, kết thúc
    else Được đề nghị
        API-->>UI: 200 OK (thông tin Hợp đồng)
        UI-->>KH: 2. Hiện Hợp đồng và form đề nghị
        alt Khách hàng hủy trước khi gửi (A3)
            KH->>UI: Hủy
            UI-->>KH: Không tạo đề nghị, kết thúc
        else Gửi đề nghị
            KH->>UI: 3-4. Chọn nội dung cần thay đổi, nhập lý do và thông tin đề xuất → "Gửi"
            UI->>API: POST /api/v1/customer-portal/contracts/{id}/change-requests
            activate API
            API->>API: 5. Kiểm tra trường bắt buộc, quyền của tài khoản, trạng thái Hợp đồng
            alt Thiếu nội dung (A2)
                API-->>UI: 400 Bad Request (lỗi theo trường)
                UI-->>KH: Yêu cầu bổ sung, quay lại bước 3
            else Hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: cấp mã + lưu đề nghị + thông báo + Nhật ký thao tác
                    API->>DB: 6. Khóa chuỗi mã, cấp YC-YYYY-NNNN
                    API->>DB: INSERT customer_requests (RequestType = ContractChange, RelatedEntityType = Contract, RelatedEntityId, CustomerId, Content, Reason, Status = Submitted)
                    API->>DB: INSERT notifications cho Người phụ trách Hợp đồng (Contract.CreatedBy)
                    API->>DB: INSERT AuditLogs (Action = 'SubmitContractChangeRequest')
                    DB-->>API: Commit
                end
                API-->>UI: 201 Created (mã yêu cầu, trạng thái)
                UI-->>KH: 7. Thông báo đã tiếp nhận kèm mã và trạng thái
            end
            deactivate API
        end
    end

    NVKD->>API: Mở đề nghị từ thông báo, chọn "Tạo phụ lục" (UC-25 A1)
    Note over NVKD,DB: Hợp đồng không đổi khi gửi đề nghị.<br/>Thay đổi chỉ có hiệu lực qua Phụ lục được duyệt<br/>(CTR-07, ADR 0014)
```

## Ghi chú đối chiếu đặc tả

- UC-56 ghi "chuyển đến Nhân viên Kinh doanh phụ trách". Sơ đồ chọn người nhận là Người phụ trách Hợp đồng (`Contract.CreatedBy`), giống cách TASK-38 gửi thông báo cho Kinh doanh.
- Đường dẫn `/api/v1/customer-portal/...` là đề xuất cho TASK-70, theo tách tài khoản Khách hàng của ADR 0010.
