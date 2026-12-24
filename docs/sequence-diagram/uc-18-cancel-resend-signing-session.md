# [UC-18] Hủy / gửi lại phiên ký (Sequence Diagram)

Nhân viên Kinh doanh hoặc Nhân viên Kế toán phụ trách Hồ sơ xem trạng thái, các Lượt ký, lý do và lịch sử các Phiên ký trước khi xử lý. Hủy cần lý do. Với Hợp đồng và Phụ lục, người phụ trách có thể gửi lại sau khi phiên bị hủy, hết hạn hoặc thất bại, kể cả khi nhận đề nghị hợp lệ từ Khách hàng.

Nguồn: [UC-18](../suc/suc17-32.md), [PB-20](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/144), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md). Quy tắc: APR-07, PAY-05, PAY-07, CTR-07.

```mermaid
sequenceDiagram
    autonumber
    actor Staff as Người phụ trách Hồ sơ
    participant UI as Giao diện nội bộ
    participant Sign as Module Ký điện tử
    participant Doc as Module sở hữu Hồ sơ
    participant DB as PostgreSQL
    participant Worker as Outbox Worker
    participant ES as Dịch vụ ký điện tử

    Staff->>UI: Mở mục Phiên ký
    UI->>Sign: Đọc Phiên ký hiện tại và lịch sử
    Sign->>Doc: Kiểm quyền người phụ trách Hồ sơ
    Sign->>DB: Lấy trạng thái, Lượt ký, lý do và các phiên trước
    Sign-->>UI: Hiển thị lịch sử và các thao tác hợp lệ
    opt Hủy Phiên ký đang Chờ gửi ký hoặc Đang ký
        Staff->>UI: Nhập lý do và xác nhận hủy
        UI->>Sign: Yêu cầu hủy Phiên ký
        Sign->>Sign: Kiểm quyền, lý do và trạng thái hiện tại
        alt Đủ điều kiện hủy
            opt Hồ sơ là Bảng thanh toán
                Sign->>Doc: Chuyển Yêu cầu sửa trong cùng giao dịch với Phiên ký (PAY-07)
            end
            Sign->>DB: Lưu Hủy ký, lý do, nhật ký, outbox thông báo và outbox hủy giao dịch cùng transaction
            Sign-->>UI: Hiển thị Hủy ký, vô hiệu các lượt còn lại
            Worker->>DB: Sau commit, nhận OutboxEvent hủy của phiên đã Hủy ký
            Note over Worker,DB: Nếu tạo giao dịch chưa rõ kết quả, giữ yêu cầu hủy chờ đối chiếu theo khóa tạo phiên
            opt Có giao dịch ngoài
                Worker->>ES: Hủy theo khóa cố định của Phiên ký
                ES-->>Worker: Đã hủy, đã xử lý trước đó hoặc lỗi
            end
            Worker->>DB: Đánh dấu xong hoặc lên lịch retry theo APR-07
            Note over Worker,DB: Lỗi dịch vụ không mở lại phiên hoặc cho phép ký tiếp
        else Thiếu lý do hoặc phiên không còn Chờ gửi ký / Đang ký
            Sign-->>UI: Yêu cầu bổ sung hoặc tải lại trạng thái
        end
    end
    opt Người phụ trách chọn Gửi lại
        Staff->>UI: Kiểm tra hoặc đổi người ký, rồi xác nhận gửi lại
        UI->>Sign: Gửi ID phiên cũ, danh sách người ký và khóa chống gửi trùng
        Sign->>Doc: Kiểm quyền, Hồ sơ Đã duyệt và phiên bản hiện tại
        Sign->>DB: Kiểm trạng thái phiên cũ, yêu cầu trùng và phiên đang hoạt động
        alt Phiên cũ Ký thành công
            Sign-->>UI: Hướng dẫn tạo Phụ lục hoặc Hồ sơ điều chỉnh theo loại Hồ sơ
        else Bảng thanh toán Yêu cầu sửa
            Sign-->>UI: Hướng dẫn chỉnh sửa và gửi duyệt lại
        else Chưa Đã duyệt, sai quyền, thông tin ký sai hoặc phiên cũ chưa kết thúc
            Sign-->>UI: Báo lý do và hiển thị trạng thái hiện tại
        else Gửi lại đã được tiếp nhận hoặc có phiên hoạt động
            Sign-->>UI: Hiển thị Phiên ký hiện có
        else Phiên cũ Ký thất bại hoặc Hủy ký và Hồ sơ đủ điều kiện
            Sign->>DB: Tạo phiên Chờ gửi ký liên kết phiên cũ, lưu PDF, mã băm, Lượt ký, nhật ký và OutboxEvent
            Sign-->>UI: Hiển thị phiên mới và trạng thái chờ gửi
            Note over Sign,ES: Outbox tạo giao dịch và chuyển Đang ký như UC-16
        end
    end
```

Nếu người chịu trách nhiệm phía Khách hàng thay đổi, cập nhật thông tin liên hệ theo UC-11 trước khi xác nhận người ký mới. Nếu dịch vụ báo phiên đã hết hạn, ghi nhận `Ký thất bại` qua luồng xử lý kết quả trước khi cho gửi lại. Đề nghị gửi lại chỉ chuyển việc đến người phụ trách, kể cả khi Khách hàng đề nghị trong lúc phiên còn `Đang ký`. Trong trường hợp đó, người phụ trách phải hủy phiên cũ trước khi gửi lại.

Hủy thủ công giữ kết quả duyệt của Hợp đồng và Phụ lục. Phiên `Ký thành công` kết thúc, điều chỉnh qua UC-25 hoặc UC-43 nếu áp dụng. Bảng thanh toán ở `Yêu cầu sửa` do Ký thất bại hoặc Hủy ký phải đi qua UC-39 và UC-03. Xem [UC-16](uc-16-send-for-electronic-signing.md) để biết cách gửi phiên mới.
