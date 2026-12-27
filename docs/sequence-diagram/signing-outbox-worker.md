# Outbox Background Worker cho ký điện tử (Sequence Diagram)

Tác vụ nền chạy trong cùng tiến trình Web API theo [ADR 0001](../adr/0001-modular-monolith.md). `OutboxEvent` được lưu cùng giao dịch của Phiên ký và Nhật ký thao tác theo [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md) và [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md). Quy tắc: APR-06, APR-07, PAY-07 và mục 5.5 về event bị mất.

```mermaid
sequenceDiagram
    autonumber
    participant Sign as Module Ký điện tử
    participant DB as PostgreSQL / outbox_events
    participant Worker as Outbox Background Worker
    participant ES as Dịch vụ ký điện tử
    participant Pay as Module Bảng thanh toán
    participant Notify as Module Thông báo

    Sign->>DB: Commit Phiên ký Chờ gửi ký, nhật ký và sự kiện tạo giao dịch
    loop Mỗi đợt quét sự kiện đến hạn
        Worker->>DB: Nhận sự kiện atomically và giữ quyền xử lý có thời hạn
        alt Sự kiện tạo giao dịch của phiên còn Chờ gửi ký
            Worker->>ES: Tạo giao dịch với Idempotency-Key ổn định theo ID Phiên ký
            alt Dịch vụ trả mã giao dịch
                ES-->>Worker: Mã giao dịch mới hoặc đã có cùng khóa
                Worker->>DB: Khóa và đọc lại trạng thái Phiên ký
                alt Phiên đã Hủy ký trong khi gọi dịch vụ
                    Worker->>DB: Lưu mã giao dịch và bảo đảm có sự kiện hủy đang chờ trong cùng giao dịch
                    Note over Worker,DB: Không chuyển Đang ký hoặc gửi thông báo lượt đầu
                else Vẫn Chờ gửi ký
                    Worker->>DB: Cập nhật Đang ký, ghi nhật ký và outbox lượt đầu, đánh dấu sự kiện xong
                end
            else Lỗi tạm thời và còn lượt thử
                Worker->>DB: Lưu lỗi/lần thử, đặt mốc thử tiếp có giãn cách
                Note over Worker,DB: Phiên giữ Chờ gửi ký và Hồ sơ giữ kết quả duyệt
            else Hết số lần thử hoặc lỗi kết thúc
                opt Hồ sơ là Bảng thanh toán
                    Worker->>Pay: Chuyển Yêu cầu sửa trong cùng giao dịch với Phiên ký (PAY-07)
                end
                Worker->>DB: Lưu Ký thất bại kèm lý do, nhật ký và outbox báo người phụ trách
                Worker->>DB: Ghi sự kiện thất bại để tra cứu
            end
        else Sự kiện hủy giao dịch của Phiên ký đã Hủy ký
            Worker->>ES: Hủy giao dịch theo khóa cố định của Phiên ký
            ES-->>Worker: Kết quả (kể cả đã hủy trước đó)
            Worker->>DB: Đánh dấu xong hoặc lên lịch thử lại / lưu lỗi cuối
        else Sự kiện thông báo
            Worker->>Notify: Gửi cho người nhận với khóa theo sự kiện và người nhận
            Notify-->>Worker: Kết quả gửi
            Worker->>DB: Đánh dấu xong hoặc lên lịch thử lại / lưu lỗi cuối
        else Sự kiện tạo đã cũ, Phiên ký đã đổi trạng thái
            Worker->>DB: Kết thúc sự kiện, giữ nguyên trạng thái hiện tại
        end
    end
```

- Worker có thể nhận lại một sự kiện nếu tiến trình dừng sau khi gửi nhưng trước khi xác nhận lưu kết quả. Khóa gửi ổn định cho phép Dịch vụ ký điện tử trả lại cùng mã giao dịch. Cập nhật trạng thái, ghi nhật ký, phát sự kiện tiếp theo và đánh dấu sự kiện tạo giao dịch đã xử lý trong cùng transaction.
- Chốt lỗi kết thúc, lý do, Nhật ký thao tác, sự kiện thông báo và kết quả xử lý sự kiện cũ trong cùng transaction. Giới hạn số lần thử và khoảng giãn cách theo cấu hình. Hoãn yêu cầu ngoài có lỗi và tiếp tục xử lý các sự kiện đến hạn khác.
- Lỗi hoặc gửi trùng thông báo giữ nguyên kết quả phê duyệt và ký. Khi đã hủy cục bộ do người ký từ chối, chỉ callback còn khớp trạng thái/lượt mới có thể ghi nhận. Worker thử lại việc hủy giao dịch phía dịch vụ độc lập.
- Xem [UC-16](uc-16-send-for-electronic-signing.md), [UC-17](uc-17-director-electronic-signing.md), [UC-18](uc-18-cancel-resend-signing-session.md), [UC-60](uc-60-customer-electronic-signing.md) và [UC-61](uc-61-customer-decline-request-resend.md). TASK-64 (#185) triển khai tác vụ nền.
