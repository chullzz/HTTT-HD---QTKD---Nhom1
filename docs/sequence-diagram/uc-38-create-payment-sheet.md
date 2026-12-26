# [UC-38] Lập bảng thanh toán (Sequence Diagram)

- **Actor**: Nhân viên Kế toán (có quyền `Settlement.Create`)
- **Mục tiêu**: Tự động tổng hợp dữ liệu từ Hợp đồng, các Bảng giá phù hợp theo ngày phát sinh (`OccurrenceDate`) và Sản lượng của Kỳ sản lượng đã khóa để tạo **Bảng thanh toán** (`PaymentSheet`) ở trạng thái **Nháp** (`Draft`), chụp cứng (snapshot) đơn giá, đơn vị tính và thuế suất tại thời điểm tính (`PAY-01`, `PAY-02`, `PAY-03`, `PB-40`).
- **Ràng buộc chính**:
  - **Quyền & Người phụ trách**: Cần quyền `Settlement.Create` (`Identity/Permissions.cs`); người lập (`PaymentSheet.CreatedBy`) đồng thời là **Người phụ trách** (`Owner`) của Bảng thanh toán ([ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md)).
  - **PAY-01 (Hợp đồng & Bảng giá phù hợp tại kỳ tính phí)**:
    - Hợp đồng gốc (`!IsAddendum`) phải đang ở trạng thái **Hiệu lực** (`Active`), không Hết hạn (`Expired`), Đã hủy (`Cancelled`) hoặc chưa hiệu lực (`UC-38 A2a`).
    - Một Bảng thanh toán có thể sử dụng **nhiều Bảng giá** gắn với Hợp đồng (theo từng Nhóm dịch vụ/Dịch vụ theo [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md), hoặc đổi phiên bản Bảng giá giữa kỳ theo [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)).
    - Động cơ tra Bảng giá đã qua phê duyệt của Hợp đồng (`Active`, `Superseded`, `Expired`, hoặc `Approved` đã tới `EffectiveFrom`) theo từng bản ghi `ProductionVolume(ServiceId, OccurrenceDate)` và chọn phiên bản có `EffectiveFrom` lớn nhất mà vẫn `<= OccurrenceDate` (ví dụ ngày `01–14/12` áp giá cũ, từ `15/12` trở đi áp giá mới — [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md)).
    - Nếu bất kỳ bản ghi sản lượng nào thiếu Bảng giá phù hợp tại `OccurrenceDate` → từ chối lập và nêu rõ Dịch vụ, ngày phát sinh thiếu đơn giá (`UC-38 A2b`).
  - **PAY-02 (Sản lượng đã khóa & đã đối soát)**:
    - Kỳ sản lượng phải đã **Khóa kỳ** (`ProductionPeriod.IsLocked = true`) **và** có trạng thái đối soát **Đã đồng ý** (`ReconciliationStatus = 'Agreed'`) — chặn cả kỳ đã khóa nhưng đang `PendingReReconciliation` sau `UC-46` (`UC-38 A2c`).
  - **Chống lập trùng kỳ (`UC-38 A2d`) & Double submit (đề bài mục 5.5)**:
    - Mỗi Kỳ sản lượng chỉ có tối đa một Bảng thanh toán gốc (`!IsAdjustment`). Nếu kỳ đã có Bảng thanh toán → thông báo và mở bảng hiện có thay vì tạo mới (`A2d`).
    - Thao tác Lưu (`POST /api/v1/payment-sheets`) dùng header `Idempotency-Key` (UUID) và kiểm tra lại trong transaction để bấm Lưu nhiều lần không sinh trùng hồ sơ.
  - **PAY-03 & PRC-05 (Dữ liệu lịch sử & khóa sửa Bảng giá)**:
    - Theo [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), liên kết `PriceListId` được đặt trên từng `PaymentSheetLine` (unique `(PaymentSheetId, ServiceId, PriceListId)`), bỏ `PaymentSheet.PriceListId`.
    - Mỗi `PaymentSheetLine` lưu cứng `PriceListId`, `Unit`, `Quantity`, `UnitPrice`, `LineTotal`, `TaxRate`, `TaxAmount` tại thời điểm tính; bảng giá phiên bản mới hoặc thuế suất mới tạo sau không làm thay đổi Bảng thanh toán đã lập.
    - Mọi Bảng giá có `PriceListId` nằm trong `payment_sheet_lines` không được sửa trực tiếp (`PRC-05`, `UC-30`).
- **Đặc tả & Schema**: [UC-38 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-40, PAY-01, PAY-02, PAY-03, PRC-05, [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md), [ADR 0013](../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs), [PaymentSheetLine.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetLine.cs), [ProductionPeriod.cs](../../backend/src/Qtkd.Api/Operations/ProductionPeriod.cs), [ProductionVolume.cs](../../backend/src/Qtkd.Api/Operations/ProductionVolume.cs), [PriceList.cs](../../backend/src/Qtkd.Api/Pricing/PriceList.cs).
- **Triển khai**: Đã triển khai ở TASK-89 (PB-40, Sprint 4) với [PaymentSheetsController.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetsController.cs), [PaymentSheetOperations.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetOperations.cs) và migration `MovePriceListIdToPaymentSheetLines`.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as Billing Controller /<br/>Calculation Engine
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KT->>UI: 1. Chọn "Lập bảng thanh toán"
    UI->>API: GET /api/v1/payment-sheets/lookups
    Note over API: Kiểm tra quyền Settlement.Create (403 nếu thiếu)
    API->>DB: SELECT Khách hàng, Hợp đồng gốc, Kỳ sản lượng
    DB-->>API: Danh sách Khách hàng, Hợp đồng, Kỳ sản lượng
    API-->>UI: 200 OK (dữ liệu chọn lọc)
    UI-->>KT: Hiển thị biểu mẫu chọn Khách hàng, Hợp đồng, Kỳ sản lượng

    KT->>UI: Chọn Khách hàng, Hợp đồng, Kỳ → bấm "Tính bảng thanh toán"
    UI->>API: POST /api/v1/payment-sheets/preview<br/>{CustomerId, ContractId, PeriodId}
    activate API

    API->>DB: 2. SELECT Contract, ProductionPeriod & kiểm tra PaymentSheet gốc (!IsAdjustment) của PeriodId
    DB-->>API: Thông tin Hợp đồng, Kỳ sản lượng, Bảng thanh toán hiện có (nếu có)

    alt Kỳ sản lượng đã có Bảng thanh toán gốc (UC-38 A2d)
        API-->>UI: 409 Conflict (kèm existingPaymentSheetId)
        UI-->>KT: Thông báo kỳ đã có Bảng thanh toán & mở bảng hiện có
    else Hợp đồng không ở trạng thái Hiệu lực - Status != Active (UC-38 A2a, PAY-01)
        API-->>UI: 400 Bad Request (Hợp đồng hết hạn, đã hủy hoặc chưa có hiệu lực)
        UI-->>KT: Báo lỗi không thể lập Bảng thanh toán, kết thúc
    else Kỳ chưa khóa IsLocked = false hoặc ReconciliationStatus != Agreed (UC-38 A2c, PAY-02)
        API-->>UI: 400 Bad Request (Kỳ sản lượng chưa khóa hoặc chưa được Khách hàng đồng ý)
        UI-->>KT: Báo lỗi, yêu cầu hoàn tất đối soát & khóa kỳ trước (UC-36, UC-37)
    else Đủ điều kiện Hợp đồng & Kỳ sản lượng
        API->>DB: 3. SELECT ProductionVolumes của PeriodId,<br/>PriceLists & PriceListLines đã duyệt của ContractId,<br/>Services & TaxRates
        DB-->>API: Dữ liệu Sản lượng (kèm OccurrenceDate), các Bảng giá của Hợp đồng, Thuế suất

        Note over API: Động cơ đối chiếu từng bản ghi ProductionVolume(ServiceId, OccurrenceDate):<br/>tìm Bảng giá (Active/Superseded/Expired/Approved đã tới hạn) có EffectiveFrom ≤ OccurrenceDate ≤ EffectiveTo,<br/>nếu nhiều phiên bản cùng phủ ngày đó → chọn phiên bản có EffectiveFrom lớn nhất ≤ OccurrenceDate (ADR 0018)

        alt Kỳ không có sản lượng hoặc có Dịch vụ/ngày phát sinh thiếu Bảng giá phù hợp (UC-38 A2b, PAY-01)
            API-->>UI: 400 Bad Request (Danh sách Dịch vụ & ngày phát sinh thiếu đơn giá)
            UI-->>KT: Báo lỗi và nêu rõ từng Dịch vụ thiếu đơn giá, kết thúc
        else Đủ đơn giá cho mọi bản ghi sản lượng
            API->>API: 4. Gom tổng Quantity theo cặp (ServiceId, PriceListId)<br/>(tách dòng nếu đổi phiên bản Bảng giá giữa kỳ) → tính LineTotal = Quantity * UnitPrice
            API->>API: 5. Tra TaxRate của từng Dịch vụ → tính TaxAmount = LineTotal * TaxRate,<br/>cộng Subtotal, TotalTax, GrandTotal
            API-->>UI: 200 OK (Bản xem trước Bảng thanh toán Nháp, chưa lưu DB)
            deactivate API
            UI-->>KT: 6. Hiển thị Bảng thanh toán nháp<br/>(Dịch vụ, Mã/Phiên bản Bảng giá, ĐVT, Số lượng, Đơn giá, Thành tiền, Thuế, Tổng tiền)

            alt Nhân viên chọn "Hủy" (UC-38 A7)
                KT->>UI: 7. Chọn "Hủy"
                UI-->>KT: Đóng biểu mẫu, không lưu dữ liệu
            else Nhân viên xem lại và chọn "Lưu" (bước 7–8)
                KT->>UI: 7. Chọn "Lưu"
                UI->>API: POST /api/v1/payment-sheets<br/>{CustomerId, ContractId, PeriodId} + Header Idempotency-Key (UUID)
                activate API

                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: Chống double submit + Tái kiểm tra & tái tính từ nguồn + Lưu Nháp + Nhật ký thao tác
                    API->>DB: BeginTransaction & khóa theo PeriodId
                    API->>DB: Kiểm tra Idempotency-Key và kiểm tra lại PaymentSheet gốc của PeriodId
                    alt Trùng Idempotency-Key cùng nội dung (Double submit - mục 5.5)
                        API->>DB: Rollback (không ghi trùng)
                        API-->>UI: 200 OK (Trả Bảng thanh toán đã tạo trước đó)
                    else Kỳ vừa có Bảng thanh toán bởi phiên khác (A2d race condition)
                        API->>DB: Rollback
                        API-->>UI: 409 Conflict (kèm existingPaymentSheetId)
                    else Hợp lệ
                        API->>DB: Tái đọc Contract (Active), ProductionPeriod (IsLocked & Agreed),<br/>ProductionVolumes, PriceLists & TaxRates để tính lại chính xác
                        API->>DB: 8. Cấp mã TT-YYYY-NNNN & INSERT payment_sheets<br/>(CustomerId, ContractId, PeriodId, DocumentTypeId, Subtotal, TotalTax, GrandTotal,<br/>Status = 'Draft', CreatedBy = currentUser.Id)
                        API->>DB: INSERT payment_sheet_lines cho từng cặp (ServiceId, PriceListId)<br/>(Snapshot PriceListId, Unit, Quantity, UnitPrice, LineTotal, TaxRate, TaxAmount - PAY-03)
                        API->>DB: INSERT system_audit_logs (Action = 'CreatePaymentSheet',<br/>EntityType = 'PaymentSheet', StatusAfter = 'Draft')
                        DB-->>API: Commit
                        API-->>UI: 201 Created (Chi tiết Bảng thanh toán Nháp)
                    end
                end
                deactivate API

                UI-->>KT: Thông báo lập Bảng thanh toán thành công & mở chi tiết bảng Nháp
            end
        end
    end

    Note over KT,DB: Đơn giá, đơn vị tính, thuế suất và nguồn PriceListId được lưu cứng trên từng PaymentSheetLine (PAY-03).<br/>Phiên bản Bảng giá mới tạo sau không ảnh hưởng Bảng thanh toán đã lập, các Bảng giá đã dùng bị khóa sửa trực tiếp (PRC-05).
```

## Ghi chú đối chiếu đặc tả

- **Đóng `UC-50` (`PB-51`)**: Theo [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), `UC-50` được đánh dấu đóng trong [docs/suc/suc49-66.md](../suc/suc49-66.md); Nhân viên Kế toán có quyền `Settlement.Create` trực tiếp chọn Hợp đồng và Kỳ sản lượng đã khóa để thực hiện `UC-38`.
- **Nhiều Bảng giá và đổi giá giữa kỳ**: Sơ đồ thiết kế theo [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md): dời `PriceListId` xuống `PaymentSheetLine`, đổi unique index thành `(PaymentSheetId, ServiceId, PriceListId)` và tra Bảng giá theo `OccurrenceDate` của từng bản ghi Sản lượng.
- **Kỳ sản lượng điều chỉnh sau khóa kỳ (`UC-46`)**: Khi kỳ đã khóa nhưng vừa bị điều chỉnh ở `UC-46`, trạng thái đối soát chuyển sang `PendingReReconciliation`; bước 2 của `UC-38` chặn lập mới cho tới khi Khách hàng đồng ý lại (`ReconciliationStatus = 'Agreed'` qua `UC-36`, khớp `PAY-02`).
- **Tái tính từ nguồn khi bấm Lưu**: Bước `POST /api/v1/payment-sheets` không tin tưởng số tiền/đơn giá gửi từ client mà đọc lại Sản lượng, Bảng giá và Thuế suất trong transaction để đảm bảo toàn vẹn số liệu và tránh sai lệch nếu dữ liệu vừa thay đổi giữa bước xem trước và bước lưu.
- **Endpoint đã triển khai**: `GET /api/v1/payment-sheets/lookups`, `POST /api/v1/payment-sheets/preview` và `POST /api/v1/payment-sheets` (cùng `GET /api/v1/payment-sheets` và `GET /api/v1/payment-sheets/{id}`) đã triển khai ở TASK-89 (Sprint 4), sinh mã theo `DocumentTypeSeed.PaymentSheet.NumberPrefix` (`TT-YYYY-NNNN`).
