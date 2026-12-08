# Bảng thanh toán gắn nhiều Bảng giá theo Dòng thanh toán và đóng UC-50 phân công Kế toán trên hệ thống

**Trạng thái — Đề xuất.** Nhóm duyệt ADR này trước khi bắt đầu TASK-89 (Sprint 4).

## Bối cảnh

1. **Một Bảng thanh toán cần dùng nhiều Bảng giá:** Theo [ADR 0012](0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md), một Hợp đồng có thể có nhiều Bảng giá (chẳng hạn tách theo Nhóm dịch vụ) và nhiều phiên bản nối tiếp nhau. Theo đề bài mục 4.3 và [ADR 0014](0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), khi một phiên bản Bảng giá mới có hiệu lực giữa Kỳ sản lượng (ví dụ từ ngày 15/12 áp dụng giá mới, còn ngày 01–14/12 áp dụng giá cũ), sản lượng phát sinh ở mỗi giai đoạn phải tính theo đúng đơn giá có hiệu lực tại ngày phát sinh (`ProductionVolume.OccurrenceDate`). Tuy nhiên, schema hiện tại (`PaymentSheet.cs`, `BillingModelConfiguration.cs`) chỉ có một cột `PriceListId` bắt buộc trên header `payment_sheets`, chưa có `PriceListId` trên `payment_sheet_lines`, và ràng buộc duy nhất `(payment_sheet_id, service_id)` chỉ cho phép mỗi Dịch vụ tối đa một dòng. Đồng thời module Bảng giá đang kiểm tra `PRC-05` bằng `PaymentSheet.PriceListId`.
2. **Phân công Kế toán (`UC-50`, `PB-51`):** Đặc tả `UC-50` trước đây và ghi chú `PB-51` trong `docs/deferred.md` mô tả màn hình để Trưởng phòng Kế toán phân công hồ sơ/kỳ cho Nhân viên Kế toán trên hệ thống. Khi chốt thiết kế ở TASK-76 (#172), nhóm thống nhất việc phân công nhân viên lập Bảng thanh toán là bước điều phối nghiệp vụ ngoài hệ thống (trao đổi trực tiếp); Nhân viên Kế toán chủ động mở chức năng lập Bảng thanh toán (`UC-38`) và nhập/chọn Hợp đồng, Kỳ sản lượng đã khóa.

## Quyết định đề xuất

### 1. Dời liên kết Bảng giá từ `PaymentSheet` xuống `PaymentSheetLine`

Áp dụng bằng EF Core migration tại TASK-89 (Sprint 4), không thay đổi code C# hay migration trong TASK-76:

- **Bảng `payment_sheets` (`PaymentSheet`):** bỏ cột `price_list_id` và khóa ngoại tương ứng.
- **Bảng `payment_sheet_lines` (`PaymentSheetLine`):** thêm cột bắt buộc `price_list_id` (`uuid NOT NULL`, `FK → price_lists.id`, `OnDelete = Restrict`).
- **Ràng buộc duy nhất của Dòng thanh toán:** đổi unique index trên `payment_sheet_lines` từ `(payment_sheet_id, service_id)` thành `(payment_sheet_id, service_id, price_list_id)`.
- **Kiểm tra `PRC-05` trong module `Pricing`:** cập nhật truy vấn kiểm tra Bảng giá đã dùng sinh Bảng thanh toán (`PriceListOperations.DetailAsync`, `PriceListsController.Update` và các test liên quan) từ `PaymentSheet.PriceListId == id` sang `PaymentSheetLine.PriceListId == id` để bảo vệ mọi Bảng giá đã tham gia tính tiền.

### 2. Quy tắc tra Bảng giá theo ngày phát sinh (`OccurrenceDate`) và gom dòng (`UC-38`, `PAY-01`, `PAY-03`)

- Với mỗi bản ghi `ProductionVolume` thuộc Kỳ sản lượng đã khóa, động cơ tính tiền tìm các Bảng giá gắn với `ContractId` đã qua phê duyệt (`Status` thuộc `Active`, `Superseded`, `Expired`, hoặc `Approved` đã tới `EffectiveFrom`) có chứa `ServiceId` tương ứng và có khoảng hiệu lực bao phủ `OccurrenceDate` (`EffectiveFrom <= OccurrenceDate` và `EffectiveTo == null || OccurrenceDate <= EffectiveTo`, so sánh theo ngày UTC nhất quán với [ADR 0013](0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md)).
- Vì `PriceListOperations.ActivateVersionAsync` khi chuyển bản cũ sang `Superseded` không cắt ngắn `EffectiveTo` gốc của bản cũ, nếu tại cùng `OccurrenceDate` có nhiều phiên bản cùng phủ ngày đó thì chọn **phiên bản có `EffectiveFrom` lớn nhất mà vẫn `<= OccurrenceDate`**. Ví dụ: bản v1 hiệu lực từ `01/12`, bản v2 hiệu lực từ `15/12` thì sản lượng phát sinh `01–14/12` áp dụng v1, sản lượng từ `15/12` trở đi áp dụng v2.
- Nếu bất kỳ bản ghi sản lượng nào không có Bảng giá phù hợp tại `OccurrenceDate`, động cơ từ chối lập Bảng thanh toán và liệt kê rõ Dịch vụ cùng ngày phát sinh thiếu giá (`UC-38 A2b`, `PAY-01`).
- Gom các bản ghi sản lượng theo cặp `(ServiceId, PriceListId)` thành từng `PaymentSheetLine`: cộng tổng `Quantity`, lưu cứng (snapshot) `PriceListId`, `Unit`, `UnitPrice`, `TaxRate` (tỷ lệ thuế hiện hành của `Service` tại thời điểm lập), tính `LineTotal = Quantity * UnitPrice` và `TaxAmount = LineTotal * TaxRate` (`PAY-03`). Khi cả kỳ không đổi giá, mỗi Dịch vụ vẫn gom thành đúng một dòng.

### 3. Đóng `UC-50` trên hệ thống (`PB-51`)

- Không xây dựng màn hình, API hay bảng dữ liệu phân công cho `UC-50`. Việc Trưởng phòng Kế toán phân công nhân viên lập Bảng thanh toán thực hiện ngoài hệ thống.
- Trong `UC-38`, Nhân viên Kế toán có quyền `Settlement.Create` trực tiếp chọn Khách hàng, Hợp đồng và Kỳ sản lượng đã khóa (và đã được Khách hàng đồng ý — `PAY-02`) để lập Bảng thanh toán; người lập (`PaymentSheet.CreatedBy`) đồng thời là **Người phụ trách** (`Owner`) của Bảng thanh toán.
- Cột `PaymentSheet.AssignedTo` (`Guid?`, nullable) sẵn có trong bảng `payment_sheets` được giữ nguyên ở mức schema để tránh phát sinh thay đổi không cần thiết, không bắt buộc gán trong luồng lập mới.
- Đặc tả `UC-50` trong [docs/suc/suc49-66.md](../suc/suc49-66.md) được đánh dấu **Đóng (ngoài hệ thống)** và không vẽ Sequence Diagram hệ thống.

## Hệ quả

- Xử lý trọn vẹn cả hai trường hợp một Bảng thanh toán dùng nhiều Bảng giá: nhiều Bảng giá theo từng Nhóm dịch vụ/Dịch vụ (ADR 0012) và đổi phiên bản Bảng giá giữa kỳ theo Phụ lục hoặc gia hạn (ADR 0014), kể cả khi Kế toán lập Bảng thanh toán vào đầu tháng sau lúc bản giá cũ đã chuyển `Expired` hoặc `Superseded`.
- Mỗi `PaymentSheetLine` giữ nguyên `PriceListId`, `Unit`, `UnitPrice`, `TaxRate` tại thời điểm tính (`PAY-03`), không bị ảnh hưởng khi có phiên bản Bảng giá hay Thuế suất mới.
- Tại TASK-89 (Sprint 4), cần một EF Core migration cập nhật `payment_sheets` và `payment_sheet_lines`, đồng thời cập nhật 2 vị trí kiểm tra `PRC-05` trong module `Pricing` và các bài test cũ (`PriceListEditTests`, `PriceListVersionTests`, `CatalogTests`).
- `docs/deferred.md` bỏ mục hoãn `Phân công (PB-51)` vì đã chốt đóng `UC-50` ngoài hệ thống; nghiệm thu liên quan `UC-50` / `PB-51` trên issue `#172` được đối chiếu theo quyết định này.

## Phương án đã cân nhắc

- **Giữ `PaymentSheet.PriceListId` (nullable) song song với `PaymentSheetLine.PriceListId`:** tạo hai nguồn sự thật giữa bảng cha và bảng dòng, dễ lệch dữ liệu và làm phức tạp mọi truy vấn `PRC-05`.
- **Giữ unique `(PaymentSheetId, ServiceId)` (mỗi Dịch vụ tối đa một dòng trên Bảng thanh toán):** không tách được hai mức đơn giá khi Bảng giá mới có hiệu lực giữa kỳ, trái yêu cầu áp dụng thông tin mới từ ngày hiệu lực của đề bài mục 4.3.
- **Tạo bảng nối N-N `payment_sheet_price_lists` nhưng không gắn `PriceListId` vào dòng:** không truy vết được từng Dòng thanh toán lấy đơn giá từ Bảng giá nào.
- **Xây màn hình phân công `UC-50` kèm bảng `payment_sheet_assignments` trong module `Billing`:** tăng phạm vi UI/API/migration ở Sprint 4 trong khi quy trình nghiệp vụ của nhóm điều phối phân công trực tiếp ngoài hệ thống.

## Tài liệu liên quan

- [ADR 0001](0001-modular-monolith.md), [ADR 0002](0002-ef-core-migrations-la-nguon-chuan-schema.md), [ADR 0006](0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), [ADR 0012](0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md), [ADR 0013](0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0014](0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)
- [UC-38 Lập bảng thanh toán (Sequence Diagram)](../sequence-diagram/uc-38-create-payment-sheet.md)
- [Đặc tả UC-38](../suc/suc33-48.md), [Đặc tả UC-50 (đã đóng)](../suc/suc49-66.md)
- [Bảng truy vết yêu cầu](../requirements-traceability.md) (`PAY-01`, `PAY-02`, `PAY-03`, `PRC-05`)
