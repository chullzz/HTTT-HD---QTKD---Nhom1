# [UC-39] Chỉnh sửa bảng thanh toán (Sequence Diagram)

- **Actor**: Nhân viên Kế toán (có quyền `Settlement.Create` / quyền sửa Bảng thanh toán thuộc phụ trách).
- **Mục tiêu**: Cho phép Nhân viên Kế toán chỉnh sửa số lượng hoặc đơn giá trên các dòng của **Bảng thanh toán** (`PaymentSheet`) khi bảng chưa gửi duyệt hoặc đang bị yêu cầu sửa, bắt buộc nhập lý do chỉnh sửa, lưu lại số cũ và số mới, tính lại thuế/tổng tiền và ghi Nhật ký hệ thống bất biến (`PB-41`, `PAY-04`, `PAY-05`, `PB-13`).
- **Ràng buộc chính**:
  - **PAY-05 (Chỉ sửa được khi chưa gửi duyệt hoặc bị yêu cầu sửa)**:
    - Chỉ cho phép chỉnh sửa trực tiếp khi `PaymentSheet.Status` thuộc nhóm chưa khóa chỉnh sửa: `Draft`, `RevisionRequested`, `CustomerDisputed` (hoặc `WaitingCustomer` / `CustomerAgreed` trước khi trình duyệt nội bộ — nếu sửa ở các trạng thái đã gửi/đồng ý đối soát thì hủy kết quả đối soát cũ để đối soát lại).
    - Nếu Bảng thanh toán đã gửi duyệt (`PendingApproval`), đã duyệt (`Approved`), đang ký (`Signing`), đã ký hoàn tất (`SigningComplete`) hoặc đã phát hành (`Published`) → **từ chối sửa trực tiếp** (`409 Conflict`), hướng dẫn lập hồ sơ điều chỉnh hoặc hủy theo quy trình (`UC-43`, `PAY-05`).
    - Kiểm tra lại trạng thái trong transaction bằng `SELECT ... FOR UPDATE` trên `payment_sheets` và kiểm tra `Version` (optimistic locking) để tránh xung đột khi gửi duyệt hoặc duyệt đồng thời.
  - **Bắt buộc nhập lý do chỉnh sửa (`UC-39 A7a`)**: `EditReason` không được rỗng hoặc chỉ chứa khoảng trắng.
  - **Kiểm tra dữ liệu hợp lệ & PAY-04 (`UC-39 A7b`)**:
    - Từng dòng: `Quantity > 0`, `UnitPrice >= 0`, `TaxRate >= 0`.
    - Tổng hợp lại toàn bảng: `Subtotal`, `TotalTax`, `GrandTotal >= 0` (chặn tổng tiền âm ngay khi lưu theo `UC-39 A7b` và trước khi gửi duyệt theo `PAY-04`).
    - Không cho phép xóa làm mất dòng dịch vụ bắt buộc đã phát sinh từ kỳ sản lượng trừ khi thay thế hợp lệ (`PAY-04`).
  - **Lưu lại số cũ và số mới ở hai lớp (`PB-41`, `PB-13`, `ADR 0005`)**:
    1. Trên từng `PaymentSheetLine`: khi `Quantity` hoặc `UnitPrice` thay đổi, lưu giá trị trước khi sửa vào `PreviousQuantity` / `PreviousUnitPrice`, rồi cập nhật `Quantity`, `UnitPrice`, `LineTotal`, `TaxAmount`.
    2. Trên `PaymentSheet`: cập nhật `Subtotal`, `TotalTax`, `GrandTotal`, `EditReason`, tăng `Version`, đưa `Status` về `Draft` (nếu trước đó là `RevisionRequested` hoặc `CustomerDisputed` / `WaitingCustomer` / `CustomerAgreed`).
    3. Trong bảng bất biến `system_audit_logs` cùng transaction: ghi `Action = 'EditPaymentSheet'`, `Note = EditReason`, `ChangesJson` chứa cặp `before`/`after` (từng dòng cũ/mới và tổng tiền cũ/mới) để giữ trọn vết khi chỉnh sửa nhiều lần.
- **Đặc tả & Schema**: [UC-39 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-41 (#239), PAY-04, PAY-05, [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs), [PaymentSheetLine.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetLine.cs).
- **Liên kết**: Sau khi sửa xong, nếu cần đối soát lại với Khách hàng thì chuyển sang [UC-40](uc-40-reconcile-payment-sheet.md); nếu bảng đã duyệt/ký muốn điều chỉnh thì dùng `UC-43`. Triển khai ở TASK-90 (#285).

```mermaid
sequenceDiagram
    autonumber
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as Billing Controller
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    KT->>UI: 1. Mở chi tiết Bảng thanh toán & chọn "Chỉnh sửa"
    UI->>API: GET /api/v1/payment-sheets/{id}
    activate API
    API->>DB: SELECT PaymentSheet + PaymentSheetLines
    DB-->>API: Dữ liệu Bảng thanh toán & các dòng dịch vụ
    API-->>UI: 200 OK (chi tiết Bảng thanh toán, Status, Version, Lines)
    deactivate API

    alt Status thuộc PendingApproval, Approved, Signing, SigningComplete hoặc Published (UC-39 A4, PAY-05)
        UI-->>KT: 2a. Từ chối sửa trực tiếp, thông báo trạng thái đã khóa sửa & hướng dẫn tạo hồ sơ điều chỉnh (UC-43)
    else Status cho phép sửa (Draft, RevisionRequested, CustomerDisputed, WaitingCustomer, CustomerAgreed)
        UI-->>KT: 2b. Hiển thị biểu mẫu chỉnh sửa các dòng & ô bắt buộc "Lý do chỉnh sửa"

        alt Kế toán chọn "Hủy" (UC-39 A6)
            KT->>UI: Chọn "Hủy"
            UI-->>KT: Không lưu thay đổi, quay lại chế độ chỉ đọc
        else Kế toán sửa dòng, nhập lý do & chọn "Lưu"
            KT->>UI: 3. Sửa số lượng / đơn giá, nhập EditReason → bấm "Lưu"
            UI->>UI: Kiểm tra sơ bộ (EditReason không rỗng, số lượng > 0, đơn giá >= 0) & khóa nút Lưu
            UI->>API: PUT /api/v1/payment-sheets/{id}<br/>{ExpectedVersion, EditReason, Lines: [{LineId, Quantity, UnitPrice}]}
            activate API

            API->>API: 4. Kiểm tra quyền & đầu vào:<br/>- EditReason không rỗng (A7a)<br/>- Quantity > 0, UnitPrice >= 0<br/>- Tính lại LineTotal, TaxAmount, GrandTotal >= 0 (A7b, PAY-04)

            alt Thiếu lý do chỉnh sửa (UC-39 A7a)
                API-->>UI: 400 Bad Request (Bắt buộc nhập lý do chỉnh sửa)
                UI-->>KT: Báo lỗi tại trường Lý do chỉnh sửa, giữ nguyên form
            else Dữ liệu dòng sai hoặc GrandTotal âm (UC-39 A7b, PAY-04)
                API-->>UI: 400 Bad Request (Chi tiết lỗi dòng hoặc tổng tiền không được âm)
                UI-->>KT: Báo lỗi chi tiết theo trường, giữ nguyên form
            else Đầu vào hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction nguyên tử: FOR UPDATE + kiểm trạng thái/Version + lưu số cũ/mới + AuditLog
                    API->>DB: 5. SELECT * FROM payment_sheets WHERE id = @id FOR UPDATE
                    DB-->>API: Bản ghi PaymentSheet & PaymentSheetLines hiện tại

                    alt Không tìm thấy Bảng thanh toán
                        API->>DB: Rollback
                        API-->>UI: 404 Not Found
                        UI-->>KT: Thông báo Bảng thanh toán không còn tồn tại
                    else Trạng thái đã chuyển sang PendingApproval / Approved / Signing / SigningComplete / Published (PAY-05)
                        API->>DB: Rollback
                        API-->>UI: 409 Conflict (Không thể sửa trực tiếp hồ sơ đã gửi duyệt/duyệt/ký — UC-43)
                        UI-->>KT: Thông báo từ chối sửa trực tiếp & tải lại chi tiết mới nhất
                    else Version != ExpectedVersion (xung đột sửa đồng thời)
                        API->>DB: Rollback
                        API-->>UI: 409 Conflict (Dữ liệu vừa bị thay đổi, yêu cầu tải lại)
                        UI-->>KT: Thông báo xung đột & tải lại bản mới nhất
                    else Hợp lệ để cập nhật
                        API->>DB: 6. UPDATE payment_sheet_lines SET<br/>PreviousQuantity = old.Quantity (nếu đổi), PreviousUnitPrice = old.UnitPrice (nếu đổi),<br/>Quantity = @newQty, UnitPrice = @newPrice, LineTotal = @lineTotal, TaxAmount = @taxAmount
                        API->>DB: 7. UPDATE payment_sheets SET Subtotal = @sub, TotalTax = @tax, GrandTotal = @grand,<br/>EditReason = @reason, Status = 'Draft', Version = Version + 1, UpdatedAt = UtcNow<br/>(Reset ReconciliationStatus nếu trước đó đã gửi/đồng ý đối soát)
                        API->>DB: 8. INSERT system_audit_logs (Action = 'EditPaymentSheet', EntityType = 'PaymentSheet',<br/>EntityId = @id, Note = @reason, ChangesJson = before/after số cũ-số mới)
                        DB-->>API: Commit thành công
                        API-->>UI: 200 OK (Chi tiết PaymentSheet sau cập nhật kèm PreviousQuantity, PreviousUnitPrice)
                        UI-->>KT: 9. Thông báo chỉnh sửa thành công & hiển thị số cũ/số mới
                    end
                end
            end
            deactivate API
        end
    end
```
