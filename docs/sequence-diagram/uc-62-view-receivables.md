# UC-62 – Xem công nợ và lịch sử thanh toán

[Đặc tả UC-62](../suc/suc49-66.md) · PB-63 · [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md)

Mỗi lần mở hoặc đổi bộ lọc, Cổng khách hàng đọc số liệu Kế toán đã ghi nhận. Tổng và số dư của khoản phải thu tính trên tất cả lần thu đã ghi nhận, kể cả khi người xem lọc lịch sử giao dịch theo ngày. Luồng chỉ đọc.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng
    participant API as API Công nợ
    participant DB as PostgreSQL
    end
    KH->>UI: Mở Công nợ, chọn khoảng thời gian hoặc Bảng thanh toán
    UI->>API: Yêu cầu danh sách với bộ lọc
    API->>API: Xác thực CustomerPortal, lấy CustomerId từ ICurrentCustomer
    break Phiên không hợp lệ hoặc chưa liên kết Khách hàng
        API-->>UI: 401 hoặc 403 customer_portal.not_linked
    end
    API->>DB: Lọc Công nợ theo CustomerId, kỳ và Bảng thanh toán
    DB-->>API: Tổng và từng khoản phải thu, đã thu, còn nợ, hạn thanh toán
    alt Không có khoản phù hợp (A1)
        API-->>UI: Danh sách rỗng
        UI-->>KH: Chưa có công nợ trong phạm vi đã chọn
    else Có dữ liệu
        API-->>UI: Tổng, danh sách và khoản đến hạn
        UI-->>KH: Hiển thị số liệu và hạn thanh toán
        KH->>UI: Chọn khoản hoặc kỳ thanh toán
        UI->>API: Xem lịch sử, lọc theo ngày ghi nhận
        API->>DB: Kiểm tra lại CustomerId và liên kết Công nợ với giao dịch
        break Khoản không thuộc Khách hàng
            API-->>UI: 404
        end
        DB-->>API: Giao dịch và chứng từ được phép xem
        API-->>UI: Ngày ghi nhận, số tiền, tham chiếu chứng từ
        UI-->>KH: Lịch sử hoặc trạng thái chưa phát sinh giao dịch
        opt Xem chứng từ
            UI->>API: Yêu cầu tải tệp
            API->>DB: Kiểm tra lại chủ sở hữu, giao dịch và phạm vi Customer
            alt Thiếu tệp hoặc không có quyền (A2)
                API-->>UI: 404, không trả tệp hay đường dẫn
            else Được xem
                API-->>UI: Nội dung chứng từ
            end
        end
        opt Có chênh lệch (A3)
            KH->>UI: Mở UC-63 với khoản đã chọn
        end
    end
```

Xem [UC-63](uc-63-reconcile-receivables.md). Mỗi yêu cầu chi tiết và tải tệp đều xác thực lại phiên, không nhận CustomerId từ trình duyệt.
