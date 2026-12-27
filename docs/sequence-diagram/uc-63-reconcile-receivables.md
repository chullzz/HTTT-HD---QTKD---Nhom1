# UC-63 – Đề nghị đối chiếu công nợ / bổ sung chứng từ thanh toán

[Đặc tả UC-63](../suc/suc49-66.md) · PB-64 · [UC-62](uc-62-view-receivables.md) · [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md)

Dùng lại `customer_requests` và chuỗi mã của [UC-56](uc-56-request-contract-change.md) theo [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md). Phân biệt bằng `RequestType = ReceivableReconciliation`. Lưu liên kết với Công nợ kể cả khi chọn từ Bảng thanh toán. Tệp và trao đổi thuộc đề nghị, không sửa Bảng thanh toán hay tự ghi nhận tiền.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng
    participant API as API Yêu cầu
    participant DB as PostgreSQL
    actor KT as Nhân viên Kế toán
    end
    KH->>UI: Chọn Công nợ, Bảng thanh toán hoặc giao dịch liên quan
    KH->>UI: Nhập nội dung, đính kèm chứng từ nếu có
    UI->>API: Gửi đề nghị với Idempotency-Key của lần gửi
    API->>API: Xác thực CustomerPortal, lấy CustomerId từ ICurrentCustomer
    break Thiếu phiên hoặc chưa liên kết
        API-->>UI: 401 hoặc 403
    end
    break Thiếu đối tượng hoặc nội dung (A1)
        API-->>UI: 400, yêu cầu bổ sung tại ô lỗi
    end
    API->>DB: Tìm Công nợ thuộc CustomerId, đối chiếu Bảng thanh toán và giao dịch
    break Khác chủ sở hữu hoặc tham chiếu không khớp
        API-->>UI: 404, không tiết lộ dữ liệu
    end
    break Tệp sai định dạng hoặc vượt giới hạn (A2)
        API-->>UI: 400, cho chọn lại tệp
    end
    API->>DB: BEGIN, giữ khóa duy nhất theo CustomerId, loại yêu cầu và Idempotency-Key
    alt Khóa đã dùng
        DB-->>API: Đọc kết quả sau khi giao dịch đầu commit
        API-->>UI: Trả mã và trạng thái cũ nếu cùng nội dung và tệp, khác thì 409
    else Lần đầu
        API->>DB: Cấp YC-YYYY-NNNN, lưu Submitted, nội dung, Receivable và tệp
        API->>DB: Lưu nhật ký và Outbox thông báo cho Kế toán
        alt Lỗi ghi (A3)
            API->>DB: ROLLBACK
            API-->>UI: Báo lỗi, cho gửi lại cùng khóa
        else Thành công
            API->>DB: COMMIT
            API-->>UI: Mã yêu cầu, Chờ tiếp nhận
            UI-->>KH: Xác nhận tiếp nhận và mở trang theo dõi
            DB-->>KT: Worker chuyển thông báo sau commit
        end
    end
    opt Theo dõi yêu cầu đã lưu
        KT->>API: Tiếp nhận, trao đổi và ghi kết quả xử lý
        API->>DB: Kiểm tra quyền Kế toán, lưu lịch sử trao đổi, kết quả và trạng thái
        KH->>UI: Tra cứu theo Mã yêu cầu
        UI->>API: Xem tiến độ
        API->>DB: Lọc theo CustomerId của phiên, loại yêu cầu và mã
        API-->>UI: Trạng thái, trao đổi và kết quả được phép xem hoặc 404
        UI-->>KH: Hiển thị tiến độ
    end
```

Nếu mất phản hồi sau commit, gửi lại cùng khóa và cùng dữ liệu trả về yêu cầu cũ. Chỉ tạo khóa mới khi lập đề nghị khác. Khóa và kết quả được lưu bền vững trong cùng giao dịch để hai lần bấm đồng thời chỉ phát sinh một mã và một thông báo.
