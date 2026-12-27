# [UC-44] Theo dõi công nợ khách hàng (Sequence Diagram)

- **Actor**: Nhân viên Kế toán. Vai trò khác có quyền `Settlement.View` (Trưởng phòng Kế toán, Ban Giám đốc) cũng xem được.
- **Quan hệ**: Dữ liệu sinh từ [UC-42](uc-42-publish-payment-sheet.md) và cập nhật ở [UC-45](uc-45-record-customer-payment.md). Khách hàng xem phần của mình qua [UC-62](uc-62-view-receivables.md).
- **Mục tiêu**: Xem số phải thu, đã thu, còn nợ và hạn thanh toán theo từng Khách hàng và từng Bảng thanh toán, đánh dấu khoản **Quá hạn**. Luồng chỉ đọc.
- **Ràng buộc chính**:
  - **Quyền**: mọi endpoint đọc Công nợ cần `Settlement.View`, thiếu thì 403.
  - **Quá hạn** (`Overdue`): `RemainingAmount > 0` và ngày hiện tại (giờ Việt Nam) sau `DueDate`. Đúng ngày hạn thì chưa quá hạn. Hệ thống tính lúc đọc nên không cần tác vụ nền và không bị trễ khi qua ngày.
  - **Trạng thái hiển thị** lấy điều kiện đúng đầu tiên theo thứ tự: **Đã thanh toán** (`Settled`, còn nợ bằng 0), **Quá hạn** (`Overdue`), **Thanh toán một phần** (`PartiallyPaid`, đã thu > 0), **Chưa thanh toán** (`Outstanding`). Bộ lọc dùng cùng quy tắc nên mỗi khoản thuộc đúng một trạng thái. Khoản quá hạn đã thu một phần vẫn hiện số đã thu.
  - **Quy ước `DueDate`**: hạn thanh toán là một ngày, không có giờ. Cột kiểu `DateTimeOffset` lưu 00:00 UTC của đúng ngày đó (hạn 15/07 lưu `2026-07-15T00:00:00Z`), giống `ToUtcMidnight` ở Sản lượng, không lùi 7 giờ khi lưu. Đọc lại lấy phần ngày UTC. **Ngày hiện tại** lấy theo UTC+7 (`Asia/Ho_Chi_Minh`) rồi mới so với ngày hạn. Không so `DueDate` với `UtcNow`: từ 00:00 đến 07:00 giờ Việt Nam, ngày UTC còn chậm một ngày. UC-42 và UC-45 (`paidAt`) dùng cùng quy ước.
  - **Khoảng thời gian** lọc theo hạn thanh toán, gồm cả hai đầu.
  - **Tổng hợp theo Khách hàng** tính trên các khoản khớp bộ lọc: tổng phải thu, đã thu, còn nợ, số tiền quá hạn và hạn gần nhất còn nợ.
  - **Danh sách Khách hàng cho ô lọc** trả kèm trong cùng response: mọi Khách hàng có Công nợ, không phụ thuộc bộ lọc, vì Kế toán không có quyền gọi API Khách hàng. Danh sách này rỗng nghĩa là chưa có Công nợ nào, khác với bộ lọc không có kết quả.
- **Đặc tả & Schema**: [UC-44 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-46, [Receivable.cs](../../backend/src/Qtkd.Api/Billing/Receivable.cs).
- **Triển khai**: TASK-94 (#289), `ReceivablesController.cs`, `ReceivableQueries.cs`, `ReceivablesPage.jsx`, `ReceivableDetailPage.jsx`.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as API Công nợ
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KT->>UI: 1. Chọn "Theo dõi công nợ"
    UI->>API: GET /api/v1/receivables
    activate API
    break Thiếu quyền Settlement.View
        API-->>UI: 403 Forbidden
    end
    API->>DB: SELECT receivables, payment_sheets, customers
    DB-->>API: Các khoản Công nợ
    API->>API: Xác định trạng thái và khoản Quá hạn theo ngày hiện tại (UTC+7),<br/>tổng hợp theo Khách hàng
    API-->>UI: 200 OK (tổng, tổng hợp theo Khách hàng, danh sách khoản,<br/>Khách hàng cho ô lọc)
    deactivate API
    alt Chưa có dữ liệu công nợ (UC-44 A2)
        UI-->>KT: Hiển thị "Chưa có công nợ"
    else Có dữ liệu
        UI-->>KT: 2. Hiển thị số phải thu, đã thu, còn nợ, hạn thanh toán,<br/>đánh dấu khoản Quá hạn
    end

    opt Lọc danh sách
        KT->>UI: 3. Chọn Khách hàng, trạng thái, khoảng hạn thanh toán
        UI->>API: GET /api/v1/receivables?customerId=&status=&dueFrom=&dueTo=
        activate API
        break Từ ngày sau đến ngày, hoặc tham số không hợp lệ (UC-44 A3)
            API-->>UI: 400 Bad Request (lỗi tại ô lọc)
            UI-->>KT: Báo lỗi, giữ bộ lọc để sửa
        end
        API->>DB: SELECT theo bộ lọc
        DB-->>API: Các khoản phù hợp
        API-->>UI: 200 OK
        deactivate API
        alt Không có kết quả (UC-44 A4)
            UI-->>KT: Báo không có khoản phù hợp, cho đổi bộ lọc
        else Có kết quả
            UI-->>KT: 4. Hiển thị kết quả và tổng theo bộ lọc
        end
    end

    KT->>UI: 5. Chọn một Khách hàng
    UI->>API: GET /api/v1/receivables?customerId={id}
    API-->>UI: Các khoản Công nợ của Khách hàng
    KT->>UI: Chọn một khoản Công nợ
    UI->>API: GET /api/v1/receivables/{receivableId}
    activate API
    API->>DB: SELECT Receivable, PaymentSheet, Contract, PaymentRecords
    break Không tìm thấy khoản
        API-->>UI: 404 Not Found
    end
    DB-->>API: Chi tiết và lịch sử thanh toán
    API-->>UI: 200 OK
    deactivate API
    UI-->>KT: 6. Hiển thị Bảng thanh toán, số đã thu, còn nợ, hạn thanh toán<br/>và lịch sử thanh toán (hoặc "Chưa có lần thanh toán nào")

    opt Chọn "Ghi nhận thanh toán" (UC-44 A6)
        KT->>UI: Chuyển sang UC-45
    end
```

## Ghi chú đối chiếu đặc tả

- **Bộ lọc trạng thái**: đặc tả bước 3 ghi "còn nợ, quá hạn, đã thanh toán". TASK-94 (#289) tách "còn nợ" thành Chưa thanh toán và Thanh toán một phần. "Đã thanh toán" là `Settled`.
- **`Receivable.Status` trong cơ sở dữ liệu** chỉ ghi `Outstanding`, `PartiallyPaid`, `Settled`. Dữ liệu mẫu cũ có giá trị `Overdue`; khi đọc, trạng thái luôn tính lại từ số tiền và hạn thanh toán.
- **`PaymentRecords` của dữ liệu mẫu**: `BillingDevSeed.cs` chỉ ghi `paidAt`, `amount`, `method`, `note`, chưa có `id`, `documentNumber`, `attachments`, `recordedBy`, `recordedAt`, `idempotencyKey`, `requestHash` như [UC-45](uc-45-record-customer-payment.md). TASK-94 (#289) và TASK-95 (#290) phải coi các trường này là có thể vắng: hiển thị trống, không báo lỗi, và giữ nguyên phần tử cũ khi thêm khoản mới.
