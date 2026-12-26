# [UC-03] Gửi Bảng giá đi duyệt (Sequence Diagram)

Actor: Người phụ trách (`PriceList.CreatedBy`). TASK-31 #93 đưa Nháp -> Chờ duyệt (`PendingApproval`); một Lượt duyệt đang chạy, một Bước Ban Giám đốc. Đọc [thiết kế TASK-31](../design/task-31-pricelists.md), [UC-03/04](../suc/suc01-16.md) và [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md).

Endpoint submit Bảng giá, adapter, seed và reader đã triển khai. Preview quy trình trong UI lấy từ `GET /api/v1/pricelists/lookups`, không thêm `/api/v1/workflows/preview`. Thứ tự nhánh dưới đây giữ retry hợp lệ khi Hồ sơ đã PendingApproval; không chặn ngay chỉ vì Hồ sơ không còn Draft.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Owner as Người phụ trách
    participant UI as Chi tiết Bảng giá
    participant API as API Bảng giá
    participant Engine as IApprovalService
    participant Handler as IDocumentApprovalHandler Bảng giá
    participant DB as PostgreSQL
    actor Director as Ban Giám đốc
    participant Inbox as API inbox/reader Bảng giá
    end
    Owner->>UI: Mở chi tiết, bấm Gửi duyệt
    UI-->>Owner: Xác nhận quy trình đang hoạt động
    Owner->>UI: Xác nhận
    UI->>API: POST /api/v1/pricelists/{id}/submit
    API->>API: Xác thực và kiểm quyền/Owner
    API->>DB: Đọc Bảng giá và Lượt duyệt đang chạy
    alt Đã có Lượt duyệt của cùng người gửi
        API->>Engine: SubmitAsync (đường retry chung)
        Engine-->>API: Lượt duyệt hiện có
        API-->>UI: 200, cùng Lượt duyệt và PendingApproval
    else Lần gửi mới
        API->>API: Kiểm trạng thái và liệt kê điều kiện chưa đạt
        API->>DB: Tái kiểm phạm vi/ngày/Dòng giá và trùng kỳ
        alt Không đủ điều kiện
            API-->>UI: Lỗi chi tiết, giữ nguyên Hồ sơ
        else Đủ điều kiện
            API->>Engine: SubmitAsync(PriceList, id, currentUser.Id)
            Engine->>Handler: CanSubmitAsync(id, userId)
            Handler-->>Engine: Điều kiện đặc thù Bảng giá
            Engine->>DB: Đọc definition PriceList và các bước từ seed
            Engine->>DB: Snapshot người duyệt bước BGĐ, loại người gửi
            alt Thiếu quy trình/bước hoặc không có Người duyệt
                Engine-->>API: Lỗi cấu hình, không ghi Lượt duyệt
                API-->>UI: Báo lỗi có thể xử lý, không đổi trạng thái
            else Cấu hình hợp lệ
                rect rgb(240,248,255)
                    Note over Engine,DB: Cùng transaction theo ADR 0005
                    Engine->>DB: Lưu ApprovalInstance Status=Running và bước/snapshot
                    Note over Engine,DB: Unique filter status = 'Running' chặn gửi trùng ở DB
                    Engine->>Handler: OnSubmittedAsync
                    Handler->>DB: Đánh dấu Bảng giá PendingApproval qua DbContext chung
                    Engine->>DB: SaveChanges + Commit (lỗi thì rollback toàn bộ)
                end
                Engine-->>API: Lượt duyệt thành công
                API-->>UI: 200, trạng thái và tham chiếu tiến độ
            end
        end
    end
    UI-->>Owner: Chờ duyệt, chi tiết chỉ đọc, tiến độ từ API
    Director->>Inbox: GET /api/v1/approvals/pending
    Inbox->>DB: Truy vấn snapshot Người duyệt bước hiện tại
    Inbox-->>Director: Có Bảng giá đang chờ
    Director->>Inbox: GET /api/v1/approvals/{instanceId}
    Inbox-->>Director: Reader trả phạm vi, ngày, các Dòng giá và tiến độ
```

- Gửi đồng thời: engine bắt unique violation, rollback lần thua rồi đọc Lượt duyệt hiện có; kiểm thử không tạo hai `Running` và không mở đường retry trái quyền. `ApprovalInstanceStatus.Running` khác `ApprovalStepStatus.InProgress`.
- `IDocumentApprovalHandler` trả bool nên controller/validator Bảng giá cần cung cấp danh sách lỗi PRC-01/02 theo nghiệm thu; không để UI chỉ nhận thông báo chung.
- Seed Bảng giá có một bước BGĐ dùng role code từ `IdentitySeed`, không chọn/hard-code người cụ thể ở UI. Reader đăng ký trong Pricing, inbox không truy cập trực tiếp bảng Pricing để rẽ nhánh theo loại.
- Chống gửi trùng dựa engine/index theo ADR 0005; Idempotency-Key đã triển khai riêng cho Create theo UC-29. Outbox/Notification tiếp tục hoãn. Push/email theo `deferred.md`, BGĐ nhận Hồ sơ qua inbox sau commit.
- TASK-31 dừng ở nhận Hồ sơ. Quyết định phê duyệt/hiệu lực thuộc TASK-34, sửa/gửi lại sau Rejected thuộc câu hỏi TASK-32/34 vì UC và ADR 0004 hiện chưa thống nhất. PB-12 kiểm hai quyết định đồng thời ở Sprint 3; không hoãn chống gửi trùng.
