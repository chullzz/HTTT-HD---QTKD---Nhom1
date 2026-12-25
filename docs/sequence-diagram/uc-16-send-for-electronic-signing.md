# [UC-16] Gửi hồ sơ ký điện tử (Sequence Diagram)

Nhân viên Kinh doanh phụ trách Hợp đồng hoặc Phụ lục hợp đồng, hoặc Nhân viên Kế toán phụ trách Bảng thanh toán, gửi Hồ sơ Đã duyệt sang Dịch vụ ký điện tử. Phê duyệt bước cuối tạo điều kiện gửi ký (APR-05). Người phụ trách chủ động xác nhận gửi theo UC-16.

Nguồn: [UC-12 và UC-16](../suc/suc01-16.md), [PB-18](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/142), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md). Quy tắc: APR-05, APR-06, APR-07, PAY-06.

```mermaid
sequenceDiagram
    autonumber
    actor Staff as Người phụ trách Hồ sơ
    participant UI as Giao diện nội bộ
    participant Sign as Module Ký điện tử
    participant Doc as Module sở hữu Hồ sơ
    participant DB as PostgreSQL
    participant Worker as Outbox Background Worker
    participant ES as Dịch vụ ký điện tử

    Staff->>UI: Mở Hồ sơ và chọn Gửi ký điện tử
    UI->>Sign: Lấy bản xem trước và cấu hình Lượt ký
    Sign->>Doc: Kiểm quyền theo Hồ sơ, kết quả duyệt và cấu hình Loại hồ sơ
    Doc-->>Sign: Phiên bản Hồ sơ, PDF và thứ tự Lượt ký
    Sign-->>UI: Bản PDF và danh sách người ký theo lượt
    Staff->>UI: Chọn và kiểm tra người ký, xác nhận gửi
    UI->>Sign: Gửi phiên bản đã xem, người ký và khóa chống gửi trùng
    Sign->>Doc: Kiểm lại quyền, Đã duyệt, phiên bản và cấu hình ký
    Sign->>DB: Tìm yêu cầu trùng hoặc Phiên ký đang hoạt động
    alt Hồ sơ chưa Đã duyệt, sai quyền hoặc phiên bản đã đổi
        Sign-->>UI: Từ chối và hiển thị trạng thái hiện tại
    else Thiếu người ký hoặc họ tên, email không hợp lệ
        Sign-->>UI: Yêu cầu sửa thông tin người ký
    else Yêu cầu trùng hoặc đã có Phiên ký đang hoạt động
        Sign-->>UI: Hiển thị Phiên ký hiện có
    else Hồ sơ đủ điều kiện
        Sign->>DB: Lưu Phiên ký Chờ gửi ký, PDF và mã băm, Lượt ký, nhật ký, OutboxEvent cùng transaction
        DB-->>Sign: Commit, duy nhất một phiên hoạt động theo loại và ID Hồ sơ
        Sign-->>UI: Hiển thị Chờ gửi ký và mã Phiên ký
        Worker->>DB: Nhận sự kiện tạo giao dịch sau commit
        Worker->>ES: Gửi PDF, mã băm và Lượt ký với Idempotency-Key là ID Phiên ký
        alt Nhận được mã giao dịch
            ES-->>Worker: Mã giao dịch ký
            Worker->>DB: Chuyển Đang ký, lưu mã giao dịch, nhật ký và sự kiện thông báo lượt đầu
            Note over Staff,ES: Kết quả từng lượt về bất đồng bộ qua callback, xem UC-17 và UC-60
        else Timeout hoặc dịch vụ lỗi
            ES-->>Worker: Lỗi hoặc chưa nhận được kết quả
            Worker->>DB: Ghi lần thử và lịch thử lại theo sơ đồ Outbox
        end
        UI->>Sign: Đọc trạng thái Phiên ký
        Sign-->>UI: Trạng thái hiện tại và lý do lỗi nếu có
    end
```

Nếu thiếu thông tin người ký phía Khách hàng, Nhân viên Kinh doanh cập nhật thông tin liên hệ qua UC-11. Phiên giữ `Chờ gửi ký` khi còn lịch thử lại. Khi hết lượt thử, [Outbox Background Worker](signing-outbox-worker.md) ghi `Ký thất bại` và thông báo để người phụ trách xử lý qua [UC-18](uc-18-cancel-resend-signing-session.md). Hợp đồng và Phụ lục giữ kết quả duyệt. Khi hết lượt thử, Bảng thanh toán chuyển Yêu cầu sửa trong cùng giao dịch, không được gửi lại trực tiếp.


## Nhánh Bảng thanh toán

Triển khai ở TASK-91 (#286): `GET /api/v1/signing/payment-sheets/{id}/preview` và `POST /api/v1/signing/payment-sheets/{id}/send`. Khác Hợp đồng và Phụ lục ở ba điểm:

- **Trạng thái:** transaction lưu Phiên ký đồng thời chuyển Bảng thanh toán từ `Đã duyệt` sang `Đang ký` (sơ đồ 5.3 của đề bài). Trạng thái và phiên bản được kiểm tra lại sau khi khóa dòng.
- **Tệp ký:** PDF luôn được tạo từ các dòng và tổng tiền đã duyệt, không lấy tệp đính kèm.
- **Gửi trùng:** yêu cầu lặp lại cùng `Idempotency-Key` nhận về Phiên ký cũ, dù Bảng thanh toán đã ở `Đang ký`.
