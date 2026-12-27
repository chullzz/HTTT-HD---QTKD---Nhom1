# [UC-42] Phát hành bảng thanh toán (Sequence Diagram)

- **Actor**: Nhân viên Kế toán lập bảng (có quyền `Settlement.Create`)
- **Quan hệ**: Tiếp nối [UC-17](uc-17-director-electronic-signing.md) và [UC-60](uc-60-customer-electronic-signing.md) khi Bảng thanh toán đã **Ký hoàn tất** (`SigningComplete`). Công nợ tạo ra được theo dõi ở [UC-44](uc-44-track-receivables.md), ghi nhận tiền ở [UC-45](uc-45-record-customer-payment.md) và Khách hàng xem ở [UC-62](uc-62-view-receivables.md).
- **Mục tiêu**: **Phát hành** Bảng thanh toán đã ký: lưu bản PDF đã ký, tạo đúng một khoản **Công nợ** (`Receivable`) và chuyển bảng sang **Đã phát hành** (`Published`) trong cùng một transaction.
- **Ràng buộc chính**:
  - **Ai được phát hành**: có quyền `Settlement.Create` và là người lập bảng (`PaymentSheet.CreatedBy`), giống Gửi duyệt ([UC-03](uc-03-submit-document.md)) và gửi ký ([UC-16](uc-16-send-for-electronic-signing.md)). Không đủ thì 403. Xem bảng và tải bản PDF đã ký chỉ cần `Settlement.View`.
  - **Chỉ phát hành bảng Ký hoàn tất** (PB-44, PAY-06). Trạng thái khác trả 409 và nêu trạng thái hiện tại (UC-42 A4a).
  - **Không phát hành trùng** (UC-42 A4b): khóa dòng Bảng thanh toán (`FOR UPDATE`) rồi mới kiểm tra trạng thái. Unique index `ix_receivables_payment_sheet_id` là lớp chặn cuối.
  - **Bảng có Hồ sơ điều chỉnh / hủy** (PAY-05, [UC-43](uc-43-create-payment-sheet-adjustment.md)): bảng gốc đang có hồ sơ chưa kết thúc thì không phát hành (409), vì số tiền có thể sai. Hồ sơ bị Từ chối thì phát hành lại được. Bảng hủy (`AdjustmentKind = Cancellation`) không phát hành vì không phát sinh Công nợ. Bảng điều chỉnh đã ký phát hành như Bảng thanh toán thường.
  - **Bản PDF đã ký**: bản PDF cố định của Phiên ký ở trạng thái Ký thành công (`Signed`), mở lại từ kho tệp và đối chiếu mã băm SHA-256 với `EsignSession.PdfHash`. Bản sao được lưu thành Tệp đính kèm (`StoredAttachment`) trong `PaymentSheet.Attachments`, tệp gốc của Phiên ký giữ nguyên.
    - `Visibility = Internal`: Cổng khách hàng ([UC-59](uc-59-view-customer-payment-sheets.md)) đã hiển thị bản này từ Phiên ký, để `Customer` thì Khách hàng thấy hai tệp trùng nhau.
    - `Attachments` còn chứa tệp đối soát của [UC-40](uc-40-reconcile-payment-sheet.md). Bản PDF đã ký là tệp có `ChecksumSha256` bằng `EsignSession.PdfHash` của Phiên ký `Signed`, không nhận theo tên tệp hay thứ tự.
  - **Hạn thanh toán**: Kế toán xác nhận khi phát hành. Điều khoản thanh toán của Hợp đồng (`Contract.PaymentTerms`) là chữ tự do nên hệ thống hiển thị để đối chiếu, không tự suy ra ngày. Biểu mẫu điền sẵn ngày phát hành cộng 30 ngày; hạn không được trước ngày phát hành (giờ Việt Nam). `DueDate` lưu theo quy ước ở [UC-44](uc-44-track-receivables.md).
  - **Công nợ ban đầu**: `TotalAmount = GrandTotal`, `PaidAmount = 0`, `RemainingAmount = GrandTotal`, `Status = 'Outstanding'`. Bảng có tổng tiền bằng 0 tạo Công nợ `Settled` ngay.
  - **`Version`** là concurrency token của Bảng thanh toán: phát hành cập nhật bảng bằng một lệnh `UPDATE`, tăng `Version` một lần và ghi `UpdatedAt`.
- **Đặc tả & Schema**: [UC-42 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-44, PAY-05, PAY-06, [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md), [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs), [Receivable.cs](../../backend/src/Qtkd.Api/Billing/Receivable.cs), [EsignSession.cs](../../backend/src/Qtkd.Api/System/EsignSession.cs).
- **Triển khai**: TASK-92 (#287), `PaymentSheetPublishingService`, `PaymentSheetPublishingTests`.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as API Bảng thanh toán
    participant File as Kho tệp
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KT->>UI: 1. Chọn Bảng thanh toán đã ký cần phát hành
    UI->>API: GET /api/v1/payment-sheets/{id}
    API->>DB: SELECT PaymentSheet, dòng thanh toán, Phiên ký,<br/>Contract.PaymentTerms, Công nợ (nếu có)
    DB-->>API: Chi tiết bảng và kết quả ký
    API-->>UI: 200 OK
    UI-->>KT: 2. Hiển thị chi tiết bảng, kết quả ký và nút "Phát hành" khi đủ điều kiện

    KT->>UI: 3. Chọn "Phát hành"
    UI-->>KT: Hiển thị số phải thu, điều khoản thanh toán<br/>của Hợp đồng và hạn thanh toán điền sẵn
    KT->>UI: Xác nhận hạn thanh toán
    UI->>API: POST /api/v1/payment-sheets/{id}/publish {DueDate}
    activate API
    break Thiếu quyền Settlement.Create
        API-->>UI: 403 Forbidden
    end

    API->>DB: BEGIN, SELECT PaymentSheet FOR UPDATE
    DB-->>API: Bảng thanh toán đã khóa dòng
    break Không tìm thấy bảng
        API->>DB: ROLLBACK
        API-->>UI: 404 Not Found
    end
    break Không phải người lập bảng (CreatedBy)
        API->>DB: ROLLBACK
        API-->>UI: 403 Forbidden
    end
    API->>API: 4. Kiểm tra bảng đã ký xong, chưa phát hành<br/>và không vướng Hồ sơ điều chỉnh / hủy
    break Bảng đã phát hành trước đó - Status = Published (UC-42 A4b)
        API->>DB: ROLLBACK
        API-->>UI: 409 Conflict (kèm Công nợ đã có)
        UI-->>KT: Báo đã phát hành, không tạo thêm công nợ
    end
    break Bảng chưa ký xong - Status != SigningComplete (UC-42 A4a)
        API->>DB: ROLLBACK
        API-->>UI: 409 Conflict (nêu trạng thái hiện tại)
        UI-->>KT: Báo chưa phát hành được
    end
    break Bảng hủy, hoặc bảng gốc có Hồ sơ điều chỉnh / hủy chưa kết thúc (PAY-05)
        API->>DB: ROLLBACK
        API-->>UI: 409 Conflict (kèm mã hồ sơ đang xử lý nếu có)
        UI-->>KT: Nêu lý do không phát hành
    end
    break Hạn thanh toán trống, sai định dạng hoặc trước ngày phát hành
        API->>DB: ROLLBACK
        API-->>UI: 400 Bad Request (lỗi tại ô hạn thanh toán)
        UI-->>KT: Báo lỗi, giữ biểu mẫu
    end

    API->>DB: SELECT EsignSession Ký thành công của bảng
    API->>File: 5. Mở bản PDF của Phiên ký, đối chiếu mã băm
    break Không có Phiên ký thành công, thiếu tệp hoặc mã băm không khớp (UC-42 A5)
        API->>DB: ROLLBACK
        API-->>UI: 409 Conflict (chưa lấy được bản PDF đã ký)
        UI-->>KT: Báo lỗi, bảng giữ Ký hoàn tất, cho thử lại sau
    end
    API->>File: Lưu bản sao PDF đã ký

    rect rgb(240, 248, 255)
        Note over API,DB: Cùng transaction: PDF đã ký + Công nợ + trạng thái + Nhật ký thao tác
        API->>DB: 6. INSERT receivables (PaymentSheetId, CustomerId, TotalAmount = GrandTotal,<br/>PaidAmount = 0, RemainingAmount = GrandTotal, DueDate, Status)
        API->>DB: 7. UPDATE payment_sheets SET Status = 'Published',<br/>Attachments = thêm PDF đã ký (Visibility = Internal),<br/>Version = Version + 1, UpdatedAt = UtcNow
        API->>DB: INSERT system_audit_logs (Action = 'PublishPaymentSheet',<br/>StatusBefore = 'SigningComplete', StatusAfter = 'Published')
        alt Lưu Công nợ hoặc bước khác thất bại (UC-42 A6)
            API->>DB: ROLLBACK
            API->>File: Xóa bản sao PDF vừa lưu<br/>(không xóa tệp gốc ở EsignSession.PdfFilePath)
            API-->>UI: 500 Internal Server Error, bảng giữ Ký hoàn tất, không có Công nợ
            UI-->>KT: Thông báo chưa phát hành, cho thử lại
        else Mất kết nối khi đang COMMIT, chưa rõ đã lưu hay chưa
            API->>API: Giữ bản sao PDF, ghi log để kiểm tra
            API-->>UI: 500 Internal Server Error (chưa xác nhận được kết quả)
            UI->>API: Tải lại chi tiết bảng
            UI-->>KT: Báo trạng thái mới nhất, đã phát hành thì không cho gửi lại
        else Thành công
            API->>DB: COMMIT
            API-->>UI: 200 OK (bảng Đã phát hành, Công nợ vừa tạo)
            UI-->>KT: Thông báo thành công, liên kết sang khoản Công nợ
        end
    end
    deactivate API

    opt Tra cứu bản PDF đã ký sau phát hành
        KT->>UI: Chọn tải bản PDF đã ký
        UI->>API: GET /api/v1/payment-sheets/{id}/signed-pdf
        break Thiếu quyền Settlement.View
            API-->>UI: 403 Forbidden
        end
        API->>DB: SELECT Attachments và Phiên ký Signed của bảng
        break Không có bảng, bảng chưa phát hành<br/>hoặc không có tệp khớp mã băm
            API-->>UI: 404 Not Found
        end
        API->>File: Mở tệp có ChecksumSha256 = PdfHash
        API-->>UI: 200 OK (tệp PDF)
        UI-->>KT: Tải bản PDF
    end
```

## Ghi chú đối chiếu đặc tả

- **Hạn thanh toán**: đặc tả bước 6 chỉ ghi "số phải thu, hạn thanh toán", không nêu cách xác định. Sơ đồ để Kế toán xác nhận vì điều khoản Hợp đồng chưa có cấu trúc.
- **Bản PDF đã ký**: Dịch vụ ký điện tử hiện trả kết quả ký, không trả tệp có chữ ký nhúng. Bản lưu là đúng văn bản hai bên đã ký, kèm kết quả từng Lượt ký ở Phiên ký (xem `docs/deferred.md`, mục Bảng thanh toán).
- **Liên kết sang Công nợ**: `GET /api/v1/payment-sheets/{id}` trả kèm khoản Công nợ của bảng, thông báo thành công liên kết tới khối Công nợ trên cùng trang cho tới khi có màn hình Công nợ (TASK-94 #289, xem `docs/deferred.md`, mục Bảng thanh toán).
- **Dữ liệu mẫu**: bảng `Published` trong `BillingDevSeed.cs` chưa có Phiên ký và bản PDF đã ký nên tải PDF trả 404. Công nợ mẫu xem ghi chú ở [UC-44](uc-44-track-receivables.md).
- **Bảng Đã phát hành bị sai**: chưa lập được Hồ sơ điều chỉnh / hủy (xem `docs/deferred.md`, mục Bảng thanh toán).
