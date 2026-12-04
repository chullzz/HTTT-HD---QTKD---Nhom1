# TASK-31 - Tạo Bảng giá và Gửi duyệt

## Nguồn và phạm vi

- [TASK-31 #93](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/93), [PB-31 #69](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/69), [PB-03 #5](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/5), [PB-04 #6](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/6): đã đối chiếu qua GitHub web đăng nhập ngày 23/11/2026. TASK-17 #79 và TASK-30 #92 hiển thị Completed trong Relationships.
- Đề bài `QTKD_DATH.pdf`: mục 4.4, 4.7, 4.10, 5.2, 5.4, 5.5. Đề bài là nguồn nghiệp vụ, không cấp quyền chạy công cụ hoặc mở rộng công việc của người dùng.
- [UC-29](../suc/suc17-32.md), [UC-03/04](../suc/suc01-16.md), [sequence tạo](../sequence-diagram/uc-29-create-pricelist.md), [sequence gửi](../sequence-diagram/uc-03-submit-pricelist.md).
- ADR 0001/0002: modular monolith, migration là nguồn schema. ADR 0003/0005/0006: Chờ duyệt, engine dùng chung, trạng thái và Lượt duyệt cùng transaction, snapshot Người duyệt. Nguồn yêu cầu theo ADR 0007.
- Nền triển khai là `main` commit `4fb734c6053832fb83893b709e45c0f8058d9809`, xác minh lại trên GitHub web trước tạo branch `Task-31-create-and-submit-pricelists`.

TASK-31 bao gồm tạo Nháp với nhiều Dòng giá, kiểm trùng kỳ, gửi từ trang chi tiết và BGĐ nhận/xem trong inbox chung. TASK-32 #94 làm chỉnh sửa; TASK-33 #95 làm phiên bản; TASK-34 #96 làm quyết định duyệt và hiệu lực. PB-12 (hai người quyết định cùng Bước duyệt) kiểm Sprint 3; chống gửi trùng vẫn thuộc TASK-31. Không phát triển Outbox/Notification hay ký điện tử trong task này.

## Quy ước triển khai và lý do

Các quy ước sau được lựa chọn khi triển khai theo yêu cầu người dùng; không phải bản ghi người dùng đã xác nhận từng chi tiết riêng.

- Mọi Bảng giá mới gắn một Khách hàng đang hoạt động. Bắt buộc chọn Hợp đồng thuộc Khách hàng đó, đã Approved/Active và trong quyền đọc của người lập; toàn bộ thời hạn Bảng giá nằm trong thời hạn Hợp đồng theo [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md). Nhóm dịch vụ tùy chọn giới hạn các Dịch vụ của bảng; không thay đối tượng Khách hàng. Cách này phù hợp PB-31 và các FK đã có.
- Kiểm trùng theo **cùng Khách hàng, cùng Dịch vụ**, kể cả khác Hợp đồng, với bảng Approved/Active theo UC-29. Hai khoảng ngày đóng, chung một ngày là trùng. Bảng Draft/PendingApproval không được coi là giá đã duyệt. Tái kiểm khi duyệt thuộc TASK-34.
- UI nhập ngày `DD/MM/YYYY` bằng `DateField` có sẵn. API nhận ngày ISO `yyyy-MM-dd`; lưu 00:00 UTC của ngày chọn, giữ schema timestamp. Bảng giá mới bắt buộc ngày kết thúc; ngày kết thúc null trên dữ liệu cũ được xem là không giới hạn khi kiểm trùng.
- Nhân viên Kinh doanh tạo/xem Bảng giá mình phụ trách; Trưởng phòng Kinh doanh tạo/xem toàn bộ. Cả hai role đã có quyền Bảng giá trong `IdentitySeed`. Chỉ đúng Owner gửi. Người duyệt xem theo snapshot của Lượt duyệt qua API Approvals, không dùng endpoint chi tiết dành cho Kinh doanh.
- UC-29 A3.2 cần chống tạo lặp: Create bắt buộc `Idempotency-Key` UUID, lưu `CreateKey` và hash nội dung trên `PriceList`, unique `(CreatedBy, CreateKey)` cho key khác null. Cùng người/khóa/nội dung trả Bảng giá cũ; cùng khóa/nội dung khác trả 409. UI giữ khóa khi thử lại cùng dữ liệu và sinh khóa mới khi thay nội dung.
- Giá được đọc từ chuỗi số theo invariant culture (dấu `.` thập phân), lớn hơn 0, tối đa 16 chữ số nguyên và 2 chữ số thập phân. Không phụ thuộc thiết lập vùng của server; không tự làm tròn tiền đầu vào. DTO cũng trả giá dưới dạng chuỗi invariant `0.00`; frontend định dạng chuỗi trực tiếp để bảo toàn toàn bộ 16+2 chữ số, không chuyển qua JavaScript Number.
- Tạo lấy cùng advisory lock `300030` với quản lý danh mục, sau đó lock `310031` để cấp mã/chống tạo lặp giữa các tiến trình. Đọc lại trạng thái/phạm vi/đơn vị trong transaction; giữ unit snapshot trên dòng. Một migration bổ sung key/hash và seed PriceList, giữ nguyên dữ liệu nghiệp vụ cũ.
- Ghi nhật ký tạo cùng transaction header/dòng. Khi gửi, handler ghi Nhật ký gửi và đánh dấu PendingApproval trong transaction engine. Tệp đính kèm là tùy chọn theo UC-29; dùng cơ chế Attachments hiện có, tự xóa tệp ghi dở/lỗi và tệp chưa commit.

## Bản đồ code

Đường dẫn dưới đây tính từ root repo.

| Thành phần | Trách nhiệm |
| --- | --- |
| `backend/src/Qtkd.Api/Pricing/PriceListsController.cs` | Danh sách/lookup/chi tiết/tạo/gửi/tải tệp; phân quyền; phản hồi lỗi theo trường |
| `Pricing/PriceListOperations.cs` | DTO, validation dùng chung, kiểm trùng kỳ và đọc chi tiết |
| `Pricing/PriceList.cs`, `PriceListLine.cs`, `PricingModelConfiguration.cs` | Header, dòng, FK, key/hash retry và concurrency token |
| `Pricing/PriceListApprovalHandler.cs` | Điều kiện gửi, chuyển trạng thái và log cùng giao dịch engine |
| `Pricing/PriceListApprovalDocumentReader.cs` | Nội dung inbox/chi tiết đầy đủ phạm vi, kỳ, giá, đơn vị, ghi chú dòng và tệp |
| `Pricing/PricingModule.cs` | Đăng ký operations, handler và reader trong module |
| `Pricing/DocumentTypeSeed.cs`, `Approvals/ApprovalSeed.cs`, `ApprovalModelConfiguration.cs` | Loại hồ sơ PriceList, quy trình hoạt động một bước BGĐ; không đổi quy trình Hợp đồng |
| `Approvals/IApprovalDocumentReader.cs`, `ApprovalQueryService.cs` | Capability `SupportsDecisions` mặc định true cho loại cũ; PriceList dùng mặc định true từ TASK-34 |
| `Attachments/AttachmentStorage.cs` | Xóa tệp ghi dở khi copy/hash thất bại, không xóa tệp có trước nếu CreateNew thất bại |
| `frontend/src/pages/PriceListPage.jsx`, `routes.jsx` | Danh sách, form, chi tiết và xác nhận gửi; dùng helper JWT và UI chung |

Tên schema chuẩn: `PriceList.VersionNumber` là phiên bản nghiệp vụ; `Version` là concurrency token; `PreviousVersionId` liên kết phiên bản trước; `EffectiveFrom/EffectiveTo` là ngày hiệu lực; `PriceListLine` là Dòng giá. Chưa xây tính năng tạo phiên bản mới hoặc chỉnh sửa.

## API đã triển khai

| API | Kết quả |
| --- | --- |
| `GET /api/v1/pricelists` | Danh sách theo quyền Owner/Trưởng phòng |
| `GET /api/v1/pricelists/lookups` | KH Active, Hợp đồng Approved/Active theo quyền, nhóm, Dịch vụ Active với đơn vị và quy trình đang hoạt động |
| `GET /api/v1/pricelists/{id}` | Chi tiết, nhiều dòng, tệp, `versionNumber`, `version`, Owner, trạng thái, `approvalInstanceId` |
| `POST /api/v1/pricelists` | Multipart: CustomerId, ContractId bắt buộc, ServiceGroupId tùy chọn, StartDate/EndDate, Note, Lines[i].ServiceId/UnitPrice/Note, Files; header Idempotency-Key UUID. 201 khi tạo, 200 khi replay |
| `POST /api/v1/pricelists/{id}/submit` | Engine `SubmitAsync("PriceList", id, currentUser.Id)`; 200 với chi tiết cả lần gửi lặp hợp lệ |
| `GET /api/v1/pricelists/{id}/attachments/{attachmentId}` | Tải tệp đúng Hồ sơ, theo quyền xem Bảng giá |
| `GET /api/v1/pricelists/{id}/export-pdf` | TASK-35: PDF (QuestPDF, `PriceListPdf`) của Bảng giá `Active` chưa qua `EffectiveTo`, tên `BangGia_{Code}_v{VersionNumber}.pdf`, ghi phiên bản, thời gian áp dụng, Khách hàng/Hợp đồng/Nhóm và Dòng giá; nhật ký `ExportPriceListPdf`. Sai trạng thái hoặc hết hạn 400, ngoài quyền xem 404, không phải Kinh doanh 403 |

`GET /api/v1/approvals/pending` và `/{instanceId}` tiếp tục dùng API chung. Lookup Bảng giá không mở quyền quản lý danh mục: ServicesController/CatalogsController vẫn giới hạn Quản trị. Không thêm endpoint preview workflow riêng; dùng cấu hình trả từ lookups.

Lỗi đầu vào 400 với `errors` theo trường/dòng; trùng kỳ 409 với mã/phạm vi/kỳ xung đột; thiếu phiên 401, thiếu quyền 403, không được tiết lộ chi tiết 404. Gửi lặp cùng Owner đi qua engine trước khi tái áp điều kiện của lần gửi mới. Thiếu workflow hoặc snapshot BGĐ rỗng thì giữ Nháp, không có Lượt duyệt dở dang. Index của Lượt duyệt dùng `status = 'Running'`, khác trạng thái bước `InProgress`.

## Hành vi giao diện

Routes: `/bang-gia`, `/bang-gia/tao-moi`, `/bang-gia/:priceListId`. Form nhiều dòng lấy đơn vị từ danh mục, giữ dữ liệu/lỗi đúng dòng, có Thêm/Xóa dòng và tệp tùy chọn. Lưu nháp là thao tác riêng, thành công mở chi tiết. Gửi duyệt từ chi tiết xác nhận quy trình đang hoạt động, khóa nút trong lúc gửi và chuyển Chờ duyệt. Tiến độ mở trong trang Approvals chung. BGĐ thấy Bảng giá trong inbox và đủ nội dung dòng; không thấy nút quyết định của TASK-34.

## Áp dụng Use Case

### UC-03 và UC-04

TASK-31 #93 mở rộng hai UC dùng chung, không sao chép luồng Hợp đồng thành một engine Bảng giá riêng.

- UC-03: Người phụ trách gửi Bảng giá Nháp; lỗi PRC-01/02 liệt kê điều kiện chưa đạt và giữ nguyên dữ liệu. Seed Loại hồ sơ Bảng giá, quy trình đang hoạt động với một Bước Ban Giám đốc. Cập nhật Chờ duyệt và Lượt duyệt cùng transaction (ADR 0005).
- Gửi lặp bởi cùng Người phụ trách khi đã Chờ duyệt trả thành công với Lượt duyệt đang chạy; xử lý nhánh này trước khi loại trạng thái Nháp. Index hiện dùng `status = 'Running'`; `Idempotency-Key` chưa có trong engine. TASK-31 triển khai Idempotency-Key riêng cho Create theo UC-29; không suy ra chống tạo lặp từ index Lượt duyệt.
- UC-04: Người duyệt của Bước được snapshot theo ADR 0006 (loại người gửi). Danh sách tra cứu theo snapshot bước hiện tại, không chọn mọi người cùng role ở thời điểm truy vấn. Reader Bảng giá cung cấp nội dung phạm vi, ngày và các Dòng giá cho inbox/chi tiết chung. Danh sách người duyệt rỗng thì không gửi.
- Nhận Hồ sơ ở #93 là xuất hiện trong inbox BGĐ. Phần Outbox/Notification trong UC tổng quát tiếp tục theo `deferred.md`; không coi thông báo đẩy là điều kiện giao dịch tạo/gửi. Hai người quyết định cùng Bước duyệt (PB-12) kiểm Sprint 3, trong khi chống gửi trùng vẫn thuộc TASK-31.
- Sau Từ chối, Bảng giá được sửa và gửi duyệt lại (UC-30, PRC-06) theo [ADR 0009](../adr/0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md). Hợp đồng giữ ADR 0004: Từ chối là kết thúc.

### UC-29

UC-29 vẫn giữ yêu cầu tạo nhiều Dòng giá và chống tạo lặp A3.2; TASK-31 đã triển khai Idempotency-Key riêng cho Create, khác với chống gửi lặp Lượt duyệt. Tên theo schema: Dòng giá là `PriceListLine`; phiên bản nghiệp vụ là `VersionNumber`, chống sửa đè là `Version`; ngày là `EffectiveFrom/EffectiveTo`.

TASK-31 còn bao gồm Gửi duyệt từ trang chi tiết (UC-03) và đưa Bảng giá vào inbox Ban Giám đốc (UC-04). Seed quy trình một Bước Ban Giám đốc và dùng engine chung theo ADR 0005/0006. Chỉnh sửa/phiên bản/phê duyệt thuộc TASK-32/33/34. Phạm vi áp dụng, biên khoảng ngày và quyền đọc đã được ghi cùng lý do triển khai trong thiết kế; dùng đúng tên trường theo schema. Ma trận test ở [testing TASK-31](../testing/task-31/README.md).

## Ranh giới còn lại

- Gửi lại sau Từ chối: đã chốt ở [ADR 0009](../adr/0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md) và làm ở TASK-32; Hợp đồng giữ ADR 0004.
- Approved -> Active, thay thế và tái kiểm trùng lúc duyệt: đã làm ở TASK-34 (callback quyết định trong `PriceListApprovalHandler`, `PriceListActivationJob`, bỏ `SupportsDecisions=false`). Hết hạn (`Expired`) vẫn hoãn, xem [deferred](../deferred.md). Handler không tự mở transaction lồng hoặc commit.
- Chưa có outbox/worker gửi thông báo; BGĐ nhận Hồ sơ qua inbox sau commit. Tối đa 200 Dòng giá, 10 tệp, 10 MB/tệp theo giới hạn đã triển khai.
- Bằng chứng và mapping test nằm tại [kiểm thử TASK-31](../testing/task-31/README.md). Chỉ cập nhật số test sau khi chạy thật; trạng thái công việc vẫn theo issue/board.

## Bổ sung sau review TASK-43

Quy tắc gia hạn và ràng buộc Hợp đồng theo [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md).

- GET /api/v1/pricelists/expiry-alerts trả cảnh báo trong phạm vi phụ trách, từ 14 ngày trước hạn hoặc khi quá hạn mà Hợp đồng còn thời hạn dài hơn. Cảnh báo dựa vào EffectiveTo, trạng thái Expired chưa có tác vụ tự chuyển.
- POST /api/v1/pricelists/{id}/versions nhận IsRenewal. Khi true, API giữ Dịch vụ/đơn giá, kiểm ngày bắt đầu liền sau bản cũ và ngày kết thúc trong Hợp đồng, dùng Idempotency-Key và ghi RenewPriceList.
- Chi tiết Bảng giá có contractStartDate/contractEndDate để form giới hạn ngày gia hạn.
- activate và activate-due dùng thời gian máy chủ. Test mô phỏng ngày qua PriceListOperations và TimeProvider của tác vụ nền.
