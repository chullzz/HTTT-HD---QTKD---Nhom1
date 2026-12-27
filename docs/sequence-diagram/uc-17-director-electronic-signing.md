# [UC-17] Ban Giám đốc ký điện tử hồ sơ (Sequence Diagram)

Thành viên Ban Giám đốc đăng nhập và xem PDF đúng phiên bản từ thông báo hoặc danh sách Hồ sơ chờ ký. Nút ký và từ chối chỉ dành cho người được chỉ định ở Lượt ký hiện tại. Module Ký điện tử kiểm tra lại quyền tại API.

Nguồn: [UC-17](../suc/suc17-32.md), [PB-19](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/143), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md). Quy tắc: APR-06, APR-07, PAY-07.

```mermaid
sequenceDiagram
    autonumber
    actor Director as Thành viên Ban Giám đốc
    participant UI as Giao diện nội bộ
    participant Sign as Module Ký điện tử
    participant ES as Dịch vụ ký điện tử
    participant Pay as Module Bảng thanh toán
    participant DB as PostgreSQL

    Director->>UI: Mở Hồ sơ chờ ký và xem văn bản
    UI->>Sign: Đọc Phiên ký với quyền theo Hồ sơ
    Sign->>DB: Lấy PDF, mã băm, thông tin và tiến độ Lượt ký
    Sign-->>UI: Trả bản xem, quyền thao tác và trạng thái
    alt Có quyền xem nhưng chưa đến lượt hoặc sai người ký
        UI-->>Director: Hiển thị bản xem và tiến độ
    else Ban Giám đốc là người ký của Lượt ký hiện tại
        alt Từ chối vì nội dung chưa đúng
            Director->>UI: Từ chối ký và nhập lý do
            UI->>Sign: Xác nhận từ chối
            Sign->>Sign: Kiểm lý do, phiên Đang ký và người ký hiện tại
            Sign->>DB: Bắt đầu transaction và khóa cập nhật Phiên ký
            opt Hồ sơ là Bảng thanh toán
                Sign->>Pay: Chuyển Yêu cầu sửa qua interface, giữ lịch sử Lượt duyệt
            end
            Sign->>DB: Chuyển Hủy ký, lưu lý do, nhật ký và outbox hủy/thông báo
            DB-->>Sign: Commit
            Sign-->>UI: Hiển thị Hủy ký và lý do
        else Xác nhận Ký
            Director->>UI: Xác nhận ký PDF đã xem
            UI->>Sign: Xin mở trang ký của lượt hiện tại
            Sign->>Sign: Kiểm phiên Đang ký, danh tính, Lượt ký và mã băm
            Sign-->>UI: Mở trang của Dịch vụ ký điện tử
            Director->>ES: Xác thực và ký
            ES->>Sign: Callback gồm kết quả, mã giao dịch và Lượt ký
            Sign->>Sign: Xác thực callback và đối chiếu Phiên ký, Lượt ký, mã băm
            Sign->>DB: Bắt đầu transaction, kiểm tra trùng và trạng thái hiện tại
            alt Callback trùng hoặc phiên đã kết thúc
                Sign-->>ES: Xác nhận tiếp nhận, giữ nguyên dữ liệu
            else Ký thất bại hoặc phiên hết hạn
                opt Hồ sơ là Bảng thanh toán
                    Sign->>Pay: Chuyển Yêu cầu sửa trong cùng giao dịch với Phiên ký (PAY-07)
                end
                Sign->>DB: Lưu Ký thất bại, lý do, nhật ký và outbox báo người phụ trách
            else Dịch vụ xác nhận ký thành công
                Sign->>DB: Lưu kết quả và thời điểm ký của Lượt ký
                alt Còn Lượt ký tiếp theo
                    Sign->>DB: Mở lượt sau, lưu nhật ký và outbox thông báo
                else Đã đủ Lượt ký
                    opt Hồ sơ là Bảng thanh toán
                        Sign->>Pay: Chuyển Ký hoàn tất qua interface trong cùng transaction
                    end
                    Sign->>DB: Lưu Ký thành công, nhật ký và outbox thông báo
                end
            end
            Sign->>DB: Commit kết quả xử lý callback
            UI->>Sign: Đọc kết quả đã lưu
            Sign-->>UI: Hiển thị tiến độ hoặc kết quả cuối
        end
    end
```

Nếu quyền, lý do hoặc mã băm không hợp lệ, dừng trước khi ghi kết quả hoặc mở trang ký và tải lại trạng thái khi cần. Khi dịch vụ chưa xác nhận, UI hiển thị đang chờ kết quả. Với Hợp đồng và Phụ lục, ký lỗi hoặc hết hạn giữ kết quả phê duyệt và cho xử lý qua [UC-18](uc-18-cancel-resend-signing-session.md). Bảng thanh toán khi phiên kết thúc ở Ký thất bại hoặc Hủy ký cần chỉnh sửa và gửi duyệt lại theo UC-39 và UC-03. Thông báo đi qua [Outbox Worker](signing-outbox-worker.md).
