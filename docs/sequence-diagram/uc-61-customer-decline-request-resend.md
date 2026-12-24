# [UC-61] Khách hàng từ chối ký / đề nghị gửi lại phiên ký (Sequence Diagram)

Khách hàng được chỉ định có thể từ chối ký khi tới lượt, hoặc đề nghị bộ phận phụ trách gửi lại khi phiên đang chờ Khách hàng hoặc phiên đã hết hạn/thất bại và còn đủ điều kiện xử lý. Hệ thống xác minh tài khoản Cổng Khách hàng hoặc liên kết ký còn hợp lệ, cùng quyền theo Hồ sơ và Phiên ký. Khi liên kết không còn hiệu lực, đương sự cần đăng nhập Cổng Khách hàng để xác minh quyền và gửi đề nghị.

Nguồn: [UC-61](../suc/suc49-66.md), [PB-62](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/157), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md). Quy tắc: PAY-07, APR-07 và phân quyền theo ngữ cảnh (mục 5.5).

```mermaid
sequenceDiagram
    autonumber
    actor Customer as Người ký phía Khách hàng
    participant Portal as Cổng Khách hàng / trang ký
    participant Sign as Module Ký điện tử
    participant Doc as Module sở hữu Hồ sơ
    participant DB as PostgreSQL
    participant Worker as Outbox Background Worker
    actor Staff as Người phụ trách Hồ sơ

    Customer->>Portal: Mở Hồ sơ và mục Phiên ký
    Portal->>Sign: Đọc Phiên ký với tài khoản hoặc token liên kết hợp lệ
    Sign->>Doc: Kiểm quyền, tình trạng Hồ sơ và kết quả phê duyệt
    Sign->>DB: Đọc Phiên ký, Lượt ký và tình trạng xử lý lại
    Sign-->>Portal: Hiển thị dữ liệu được phép xem và thao tác tương ứng
    alt Khách hàng đóng biểu mẫu trước khi gửi
        Portal-->>Customer: Hiển thị Phiên ký hiện tại
    else Khách hàng chọn Từ chối ký hoặc Đề nghị gửi lại
        Customer->>Portal: Nhập lý do và gửi yêu cầu
        Portal->>Sign: Gửi loại thao tác, ID Phiên ký, lý do và khóa chống gửi trùng
        Sign->>Doc: Kiểm lại quyền theo Hồ sơ và trạng thái thu hồi
        Sign->>DB: Kiểm người ký, lượt, thời hạn, phiên hiện tại và yêu cầu trùng
        alt Thiếu lý do
            Sign-->>Portal: Yêu cầu bổ sung lý do
        else Sai quyền, phiên không hợp lệ cho thao tác hoặc Hồ sơ đã thu hồi
            Sign-->>Portal: Từ chối và hiển thị trạng thái nếu còn quyền xem
        else Phiên đã ký xong hoặc vừa được thay thế
            Sign-->>Portal: Hiển thị trạng thái hiện tại, dừng yêu cầu
        else Yêu cầu đã tiếp nhận
            Sign-->>Portal: Trả kết quả tiếp nhận đã lưu
        else Từ chối khi đang ở lượt của Khách hàng
            opt Hồ sơ là Bảng thanh toán
                Sign->>Doc: Chuyển Yêu cầu sửa trong cùng giao dịch với Phiên ký (PAY-07)
            end
            Sign->>DB: Chuyển Hủy ký và lưu lý do, nhật ký, outbox hủy giao dịch/thông báo
            Sign-->>Portal: Xác nhận từ chối đã được ghi nhận
        else Đề nghị gửi lại trên phiên đủ điều kiện
            Sign->>DB: Lưu đề nghị và lý do gắn phiên hiện tại, nhật ký và outbox thông báo
            Sign-->>Portal: Hiển thị Đã tiếp nhận đề nghị
        end
        opt Đã commit sự kiện của yêu cầu hợp lệ
            Worker->>DB: Nhận OutboxEvent và gửi sau commit
            Worker-->>Staff: Thông báo lý do và Phiên ký cần xử lý
            Note over Staff: Kiểm tra nội dung và tình trạng ký trước khi xử lý theo UC-18
        end
    end
```

Đề nghị gửi lại không đổi trạng thái. Từ chối giữ kết quả duyệt của Hợp đồng và Phụ lục. Bảng thanh toán phải sửa và duyệt lại trước khi ký. Đề nghị gửi lại lưu riêng với trạng thái Phiên ký. Người phụ trách xử lý qua [UC-18](uc-18-cancel-resend-signing-session.md), gồm hủy phiên còn `Đang ký` trước khi gửi lại. Callback đã đến lượt phải cạnh tranh với thao tác này trên cùng điều kiện cập nhật trạng thái. Nếu thao tác từ chối đã chuyển phiên `Hủy ký`, callback muộn giữ nguyên lịch sử.
