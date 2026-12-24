# [UC-60] Khách hàng ký điện tử hồ sơ (Sequence Diagram)

Người đại diện hoặc người được ủy quyền được chỉ định mở Hồ sơ chờ ký qua Cổng Khách hàng (UC-52) hoặc liên kết ký hợp lệ. Họ xem PDF và phiên bản trước khi xác nhận. Phiên ký dùng cùng cơ chế Lượt ký và callback của [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md). Với cấu hình hai bên đề xuất cho Sprint 3, lượt Khách hàng mở sau khi ghi nhận lượt Ban Giám đốc.

Nguồn: [UC-60](../suc/suc49-66.md), [PB-61](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/156), [UC-17](uc-17-director-electronic-signing.md). Quy tắc: APR-06, APR-07, PAY-07 và phân quyền theo ngữ cảnh (mục 5.5).

```mermaid
sequenceDiagram
    autonumber
    actor Customer as Người ký phía Khách hàng
    participant Portal as Cổng Khách hàng / trang ký
    participant Sign as Module Ký điện tử
    participant ES as Dịch vụ ký điện tử
    participant Pay as Module Bảng thanh toán
    participant DB as PostgreSQL

    Customer->>Portal: Mở Hồ sơ chờ ký bằng tài khoản hoặc liên kết ký
    Portal->>Sign: Đọc Phiên ký theo quyền tài khoản hoặc token liên kết
    Sign->>DB: Kiểm phạm vi Khách hàng, người được chỉ định, lượt, hiệu lực và phiên bản
    alt Sai người, sai lượt, phiên hết hạn hoặc liên kết không hợp lệ
        Sign-->>Portal: Từ chối truy cập ký, hướng dẫn UC-61 qua kênh đã xác thực nếu phù hợp
    else Hồ sơ đã ký hoặc phiên bản thay đổi
        Sign-->>Portal: Hiển thị trạng thái và hướng dẫn mở đúng phiên bản
    else Đúng người và đúng Lượt ký
        Sign-->>Portal: PDF cố định, phiên bản, tiến độ và thông tin người ký
        Customer->>Portal: Xem PDF và xác nhận ký
        Portal->>Sign: Yêu cầu ký đúng phiên bản đã xem
        Sign->>Sign: Kiểm lại quyền, hạn, lượt hiện tại và mã băm PDF
        alt Yêu cầu không còn hợp lệ
            Sign-->>Portal: Báo trạng thái mới và yêu cầu tải lại
        else Yêu cầu hợp lệ
            Sign->>ES: Mở thử thách xác thực gắn người ký, Phiên ký và mã băm
            Customer->>ES: Xác thực OTP hoặc token ký rồi xác nhận chữ ký
            alt OTP/token sai hoặc hết hạn, còn có thể thử lại
                ES-->>Portal: Báo xác thực lỗi, cho thử lại hoặc liên hệ hỗ trợ
            else Dịch vụ có kết quả ký cuối cùng
                ES->>Sign: Callback kết quả theo giao dịch, Lượt ký và phiên bản PDF
                Sign->>Sign: Xác thực callback, đối chiếu giao dịch, người ký, lượt và mã băm
                Sign->>DB: Kiểm trùng và khóa cập nhật Phiên ký
                alt Callback đã xử lý hoặc phiên/lượt đã kết thúc
                    Sign-->>ES: Xác nhận tiếp nhận, giữ kết quả đã lưu
                else Ký lỗi kết thúc hoặc phiên hết hạn
                    opt Hồ sơ là Bảng thanh toán
                        Sign->>Pay: Chuyển Yêu cầu sửa trong cùng giao dịch với Phiên ký (PAY-07)
                    end
                    Sign->>DB: Lưu Ký thất bại, lý do, nhật ký và outbox thông báo
                else Ký thành công đúng phiên bản
                    Sign->>DB: Lưu kết quả và thời điểm ký của Lượt ký
                    alt Còn lượt theo cấu hình
                        Sign->>DB: Giữ Đang ký, mở lượt sau và phát sự kiện thông báo
                    else Lượt cuối
                        opt Hồ sơ là Bảng thanh toán
                            Sign->>Pay: Chuyển Ký hoàn tất trong cùng transaction
                        end
                        Sign->>DB: Lưu Ký thành công, nhật ký và outbox thông báo
                    end
                end
                Sign->>DB: Commit kết quả xử lý callback
            end
            Portal->>Sign: Đọc kết quả đã được xác nhận
            Sign-->>Portal: Tiến độ, kết quả hoặc hướng dẫn xử lý lỗi
        end
    end
```

- Token của liên kết ký có phạm vi theo người ký, phiên và lượt. OTP hoặc token xác thực ký có thời hạn và được kiểm tra ở Dịch vụ ký điện tử. Ghi nhận kết quả theo callback đã xác thực, tránh dựa vào kết quả chuyển hướng trình duyệt. Callback sai xác thực hoặc sai giao dịch/lượt bị từ chối trước khi ghi trạng thái. Khách hàng và bộ phận phụ trách nhận thông báo kết quả qua [Outbox Worker](signing-outbox-worker.md).
- Khi Khách hàng phát hiện sai sót, dùng [UC-61](uc-61-customer-decline-request-resend.md) để từ chối hoặc đề nghị gửi lại, hoặc UC-54 để phản hồi nội dung. Khi liên kết không dùng được, Khách hàng có thể đăng nhập Cổng Khách hàng để gửi đề nghị nếu được xác minh quyền trên Phiên ký. Hợp đồng và Phụ lục giữ kết quả duyệt. Bảng thanh toán ở Yêu cầu sửa không được gửi lại qua UC-18.
