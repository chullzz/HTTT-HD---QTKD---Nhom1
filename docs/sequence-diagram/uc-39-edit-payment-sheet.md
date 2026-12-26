# [UC-39] Chỉnh sửa bảng thanh toán (Sequence Diagram)

- **Actor**: Nhân viên Kế toán (có quyền `Settlement.Create` và là người lập bảng `PaymentSheet.CreatedBy == currentUser.Id`, xem [deferred.md](../deferred.md)).
- **Mục tiêu**: Cho phép Nhân viên Kế toán chỉnh sửa số lượng hoặc đơn giá trên các dòng của **Bảng thanh toán** (`PaymentSheet`) khi bảng đang ở trạng thái cho phép sửa, bắt buộc nhập lý do chỉnh sửa, lưu lại số cũ và số mới, tính lại thuế/tổng tiền và ghi Nhật ký hệ thống bất biến (`PB-41`, `PAY-04`, `PAY-05`, `PB-13`).
- **Ràng buộc chính**:
  - **Phân quyền & sở hữu (`403 Forbidden`)**: Chỉ người có quyền `Settlement.Create` và đúng `PaymentSheet.CreatedBy == currentUser.Id` mới được chỉnh sửa.
  - **Chặn sửa tay hồ sơ điều chỉnh (`IsAdjustment == true`)**: Theo [deferred.md](../deferred.md) mục Bảng thanh toán (giao cho TASK-90), khi `IsAdjustment == true` (`PAY-02`, `PAY-03`), **không cho sửa tay** `Quantity` hoặc `UnitPrice` (trả `409 Conflict` / chế độ chỉ đọc; hiện chưa hỗ trợ lập điều chỉnh tiếp từ bảng `IsAdjustment == true` hoặc bỏ hồ sơ điều chỉnh lập nhầm — xem [deferred.md](../deferred.md)).
  - **PAY-05 (Whitelist trạng thái được sửa)**:
    - Chỉ cho phép chỉnh sửa trực tiếp khi `PaymentSheet.Status` thuộc whitelist: **`Draft`**, **`RevisionRequested`**, **`CustomerDisputed`** (theo đặc tả `UC-39`, `PB-41` và `UC-40 A9`). *(Nếu về sau mở rộng cho phép sửa ở `WaitingCustomer` / `CustomerAgreed`, cần reset `ReconciliationStatus` về `PendingReReconciliation`, thu hồi/đánh dấu tệp đối soát cũ `Visibility = Customer` và thông báo lại cho Khách hàng).*
    - Mọi trạng thái còn lại đều bị **từ chối sửa trực tiếp** (`409 Conflict`), tách rõ 2 nhóm thông báo cho người dùng:
      - `Approved`, `SigningComplete`: không cho sửa trực tiếp, hướng dẫn lập hồ sơ điều chỉnh hoặc hủy ([UC-43](uc-43-create-payment-sheet-adjustment.md)).
      - `PendingApproval`, `Signing`, `Published`, `Rejected`, `Expired`: không cho sửa trực tiếp (lưu ý `Published` chưa hỗ trợ điều chỉnh theo [deferred.md](../deferred.md); `Rejected` và `Expired` bị chặn lập điều chỉnh trong `PaymentSheetAdjustments.cs`).
    - Kiểm tra lại trạng thái trong transaction bằng `SELECT ... FOR UPDATE` trên `payment_sheets` và kiểm tra `Version == ExpectedVersion` (optimistic locking) để tránh xung đột khi gửi duyệt hoặc duyệt đồng thời.
  - **Bắt buộc nhập lý do chỉnh sửa (`UC-39 A7a`)**: `EditReason` không được rỗng hoặc chỉ chứa khoảng trắng.
  - **Kiểm tra dữ liệu hợp lệ, bảo toàn dòng & PAY-04 (`UC-39 A7b`, `PAY-03`)**:
    - `PUT /api/v1/payment-sheets/{id}` *(endpoint đề xuất mới cho TASK-90; `GET /api/v1/payment-sheets/{id}` đã có sẵn)* chỉ cập nhật các `LineId` hiện có (không thêm/xóa dòng để bảo toàn đủ dịch vụ bắt buộc của kỳ), giữ nguyên `TaxRate` đã snapshot trên `PaymentSheetLine` (`PAY-03`).
    - Khi sửa tay trên bảng thông thường (`IsAdjustment == false`): từng dòng phải có `Quantity > 0`, `UnitPrice >= 0`, `TaxRate >= 0`. *(Ghi chú: check constraint `quantity >= 0` trong `BillingModelConfiguration.cs` là để hỗ trợ dòng `Quantity = 0` do hệ thống sinh tự động ở hồ sơ điều chỉnh `UC-43` trong `PaymentSheetAdjustments.cs`).*
    - Tính lại từng dòng với `MidpointRounding.AwayFromZero` làm tròn 2 chữ số thập phân (lưu ý `TaxRate` lưu dạng thập phân như `0.08`, `0.10`, `HasPrecision(5, 4)` ở `BillingModelConfiguration.cs`): `LineTotal = Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero)`, `TaxAmount = Math.Round(LineTotal * TaxRate, 2, MidpointRounding.AwayFromZero)`.
    - Tổng hợp toàn bảng: `Subtotal`, `TotalTax`, `GrandTotal >= 0` (chặn tổng tiền âm ngay khi lưu theo `UC-39 A7b` và khi trình duyệt theo `PAY-04`).
  - **Lưu lại số cũ và số mới ở hai lớp (`PB-41`, `PB-13`, `ADR 0005`)**:
    1. Trên từng `PaymentSheetLine`: khi `Quantity` hoặc `UnitPrice` thay đổi, lưu giá trị liền kề trước lần sửa gần nhất vào `PreviousQuantity` / `PreviousUnitPrice`, rồi cập nhật `Quantity`, `UnitPrice`, `LineTotal`, `TaxAmount`.
    2. Trên `PaymentSheet`: cập nhật `Subtotal`, `TotalTax`, `GrandTotal`, `EditReason`, tăng `Version`, đưa `Status` về `Draft` (nếu trước đó là `RevisionRequested` hoặc `CustomerDisputed`). *(Lưu ý: cột `PaymentSheet.EditReason` đang dùng chung với `OnSigningStoppedAsync` ở `PAY-07`, nên lịch sử lý do sửa đầy đủ qua nhiều lần chỉnh sửa phải đọc từ `system_audit_logs.ChangesJson`).*
    3. Trong bảng bất biến `system_audit_logs` cùng transaction: ghi đủ `UserId`, `EntityType = 'PaymentSheet'`, `EntityId`, `EntityCode`, `StatusBefore`, `StatusAfter`, `Action = 'EditPaymentSheet'`, `Note = EditReason`, `ChangesJson` chứa cặp `before`/`after` (từng dòng cũ/mới và tổng tiền cũ/mới) để `UC-48` tra cứu được.
- **Đặc tả & Schema**: [UC-39 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-41 (#239), PAY-04, PAY-05, [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs), [PaymentSheetLine.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetLine.cs).
- **Liên kết**: Sau khi sửa xong, chuyển sang [UC-40](uc-40-reconcile-payment-sheet.md) để xuất tệp và đối soát lại với Khách hàng; nếu bảng đã duyệt/ký muốn điều chỉnh thì dùng [UC-43](uc-43-create-payment-sheet-adjustment.md). Triển khai ở TASK-90 (#285).

```mermaid
sequenceDiagram
    autonumber
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as PaymentSheetsController (Billing)
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    KT->>UI: 1. Mở chi tiết Bảng thanh toán
    UI->>API: GET /api/v1/payment-sheets/{id} (endpoint đã có, quyền Settlement.View)
    activate API
    API->>DB: SELECT PaymentSheet + PaymentSheetLines
    DB-->>API: Dữ liệu Bảng thanh toán & các dòng dịch vụ
    alt Không có quyền Settlement.View
        API-->>UI: 403 Forbidden
        UI-->>KT: Thông báo không có quyền xem Bảng thanh toán
    else Không tìm thấy
        API-->>UI: 404 Not Found
        UI-->>KT: Thông báo không tìm thấy Bảng thanh toán
    else Hợp lệ
        API-->>UI: 200 OK (chi tiết Bảng thanh toán, Status, IsAdjustment, CreatedBy, Version, Lines)
    end
    deactivate API

    alt Thiếu quyền Settlement.Create hoặc CreatedBy != currentUser.Id
        UI-->>KT: 2a. Hiển thị chế độ chỉ đọc (ẩn nút Chỉnh sửa)
    else IsAdjustment == true (hồ sơ điều chỉnh / hủy)
        UI-->>KT: 2b. Khóa sửa tay số lượng/đơn giá (chế độ chỉ đọc — xem deferred.md)
    else Status không thuộc whitelist (Draft, RevisionRequested, CustomerDisputed)
        UI-->>KT: 2c. Từ chối sửa trực tiếp:<br/>- Nếu Approved / SigningComplete: hướng dẫn lập hồ sơ điều chỉnh hoặc hủy<br/>- Nếu PendingApproval / Signing / Published / Rejected / Expired: thông báo trạng thái đã khóa
    else Status thuộc whitelist (Draft, RevisionRequested, CustomerDisputed) & IsAdjustment == false
        UI-->>KT: 2d. Hiển thị biểu mẫu chỉnh sửa các dòng hiện có & ô bắt buộc "Lý do chỉnh sửa"

        alt Kế toán chọn "Hủy" (UC-39 A6)
            KT->>UI: Chọn "Hủy"
            UI-->>KT: Không lưu thay đổi, quay lại chế độ chỉ đọc
        else Kế toán sửa dòng, nhập lý do & chọn "Lưu"
            KT->>UI: 3. Sửa số lượng / đơn giá, nhập EditReason → bấm "Lưu"
            UI->>UI: Kiểm tra sơ bộ (EditReason không rỗng, số lượng > 0, đơn giá >= 0) & khóa nút Lưu
            UI->>API: PUT /api/v1/payment-sheets/{id} (đề xuất TASK-90)<br/>{ExpectedVersion, EditReason, Lines: [{LineId, Quantity, UnitPrice}]}
            activate API

            API->>API: 4. Kiểm tra quyền (Settlement.Create), đầu vào & tính toán:<br/>- EditReason không rỗng (A7a)<br/>- Danh sách LineId khớp bảng hiện tại, Quantity > 0, UnitPrice >= 0<br/>- Giữ nguyên TaxRate snapshot, làm tròn AwayFromZero 2 chữ số thập phân<br/>- Tổng hợp Subtotal, TotalTax, GrandTotal >= 0 (A7b)

            alt Thiếu lý do chỉnh sửa (UC-39 A7a)
                API-->>UI: 400 Bad Request (Bắt buộc nhập lý do chỉnh sửa)
                UI-->>KT: Báo lỗi tại trường Lý do chỉnh sửa, giữ nguyên form
            else Dữ liệu dòng sai hoặc GrandTotal âm (UC-39 A7b)
                API-->>UI: 400 Bad Request (Chi tiết lỗi dòng hoặc tổng tiền thanh toán không được âm)
                UI-->>KT: Báo lỗi chi tiết theo trường, giữ nguyên form
            else Đầu vào hợp lệ
                rect rgba(59, 130, 246, 0.12)
                    Note over API,DB: Transaction nguyên tử: FOR UPDATE + kiểm quyền/IsAdjustment/Status/Version + lưu số cũ/mới + AuditLog
                    API->>DB: 5. SELECT * FROM payment_sheets WHERE id = @id FOR UPDATE
                    DB-->>API: Bản ghi PaymentSheet & PaymentSheetLines hiện tại

                    alt Không tìm thấy Bảng thanh toán
                        API->>DB: Rollback
                        API-->>UI: 404 Not Found
                        UI-->>KT: Thông báo Bảng thanh toán không còn tồn tại
                    else CreatedBy != currentUser.Id
                        API->>DB: Rollback
                        API-->>UI: 403 Forbidden
                        UI-->>KT: Thông báo chỉ người lập bảng mới được chỉnh sửa
                    else IsAdjustment == true hoặc Status không thuộc (Draft, RevisionRequested, CustomerDisputed)
                        API->>DB: Rollback
                        API-->>UI: 409 Conflict (Không thể sửa trực tiếp ở trạng thái hiện tại)
                        UI-->>KT: Thông báo từ chối sửa trực tiếp & tải lại chi tiết mới nhất
                    else Version != ExpectedVersion (xung đột sửa đồng thời)
                        API->>DB: Rollback
                        API-->>UI: 409 Conflict (Dữ liệu vừa bị thay đổi, yêu cầu tải lại)
                        UI-->>KT: Thông báo xung đột & tải lại bản mới nhất
                    else Hợp lệ để cập nhật
                        API->>DB: 6. UPDATE payment_sheet_lines SET<br/>PreviousQuantity = old.Quantity (nếu đổi), PreviousUnitPrice = old.UnitPrice (nếu đổi),<br/>Quantity = @newQty, UnitPrice = @newPrice, LineTotal = @lineTotal, TaxAmount = @taxAmount
                        API->>DB: 7. UPDATE payment_sheets SET Subtotal = @sub, TotalTax = @tax, GrandTotal = @grand,<br/>EditReason = @reason, Status = 'Draft', Version = Version + 1, UpdatedAt = UtcNow
                        API->>DB: 8. INSERT system_audit_logs (UserId, EntityType = 'PaymentSheet', EntityId = @id,<br/>EntityCode, StatusBefore, StatusAfter = 'Draft', Action = 'EditPaymentSheet',<br/>Note = @reason, ChangesJson = before/after số cũ-số mới & tổng tiền)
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
