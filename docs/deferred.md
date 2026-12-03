# Câu hỏi mở và việc hoãn sau Sprint 1

Sprint 1 chỉ nhắm MVP: chạy xuyên suốt BUC1 "Đăng ký sử dụng dịch vụ" và BUC2 "Thỏa thuận và ký kết hợp đồng" (PB-01..06). Mọi thứ dưới đây đã được bàn, có hướng xử lý, nhưng cố ý để sau. Thuật ngữ xem [CONTEXT.md](../CONTEXT.md), quyết định đã chốt xem [docs/adr/](adr/).

## Câu hỏi mở

- **Postgres chạy bằng Docker hay cài trực tiếp trên máy?** Đang chờ nhóm quyết. Không ảnh hưởng code: walking skeleton chạy được với cả hai, chỉ cần connection string trong `backend/.env`. CI dùng Postgres service của GitHub Actions nên cũng không phụ thuộc lựa chọn này.

## Gửi người làm ERD (TASK-04, #12)

Các đề xuất sửa ERD dưới đây **chưa áp dụng**, chờ người đảm nhận ERD xem và quyết. Trong lúc chờ, Sprint 1 lấy **điều kiện nghiệm thu của PB-01..06** làm chuẩn cho các trường dữ liệu; khi ERD chốt, thêm một migration để khớp lại (xem ADR 0002).

- **USER:** bỏ các cột không thuộc đề tài (`DIEM`, `NGAY_DANG_KY`, `ANH_DAI_DIEN`, `TRANG_THAI_ND` trùng `USER_STATUS`). Giữ `MA_VAI_TRO` (mỗi người đúng 1 vai trò), thêm `DEPARTMENT_ID`.
- **Bảng mới:** `DEPARTMENT`, `ROLE`; Sprint 2 thêm `ROLE_PERMISSION` (vai trò nào dùng quyền nào; danh sách quyền cố định trong code).
- **Bảng phê duyệt (cần cho Sprint 1):** quy trình, bước duyệt, lượt duyệt, bước của lượt, lịch sử hành động.
- **CUSTOMER:** trạng thái chỉ còn Hoạt động / Tạm ngưng (bỏ `BLOCK`); thêm mã khách hàng, chức vụ người đại diện, người liên hệ, SĐT, email; bỏ `TRANG_THAI_ND`.
- **CONTRACT:** thêm tên, giá trị + loại tiền, điều khoản thanh toán, điều khoản dịch vụ, người tạo, thời điểm tạo/sửa; cột version chống sửa đè (cần từ PB-17); sửa chính tả `EFFECTTIVE`.
- **ATTACHMENTS:** thêm cột chỉ tệp thuộc hồ sơ nào (loại hồ sơ + id hồ sơ). Tệp nằm trên đĩa, DB chỉ giữ thông tin mô tả.
- **Khóa và mã:** khóa chính kiểu UUID thống nhất cho mọi bảng; mã nghiệp vụ (`KH-YYYY-NNNN`, `HD-YYYY-NNNN`) do hệ thống sinh, không nhập tay; mã số thuế không trùng.
- **Đặt tên:** ĐÃ CHỐT (TASK-01.4): bảng số nhiều, bảng/cột viết thường có gạch dưới (`users`, `department_id`), cấu hình tự động trong code. ERD không bắt buộc đổi cách viết tên.

## Khách hàng và nhật ký: ngoài TASK-06

- **Khách hàng có mã định danh thuế nước ngoài:** ngoài phạm vi Sprint 1; TASK-06 chỉ hỗ trợ doanh nghiệp và Đơn vị phụ thuộc có mã số thuế Việt Nam (chốt ngày 08/11/2026).
- **Màn hình tra cứu nhật ký thao tác:** ngoài TASK-06. Task này ghi nhật ký tạo Khách hàng thành công, chưa xây dựng màn hình tra cứu (chốt ngày 08/11/2026).
- **Kích hoạt lại Khách hàng Tạm ngưng (UC-21):** TASK-06 chỉ gợi ý chức năng riêng khi phát hiện Mã số thuế trùng; không thực hiện kích hoạt lại (chốt ngày 08/11/2026).
- **Cập nhật Khách hàng (UC-11):** ngoài TASK-06. Trang chi tiết của task này chỉ đọc, áp dụng cả Khách hàng vừa tạo và hồ sơ cũ được mở khi trùng Mã số thuế (chốt ngày 08/11/2026).
- **Tích hợp tra cứu Mã số thuế tại cơ quan thuế:** ngoài TASK-06. Task chỉ kiểm tra định dạng và trùng trong hệ thống; không xác minh mã đã được cấp hay trạng thái thuế của doanh nghiệp (chốt ngày 08/11/2026).

## Khách hàng: ngoài TASK-37

- **Thông tin Khách hàng tại thời điểm lập Hồ sơ:** TASK-37 giữ cách đọc thông tin Khách hàng hiện tại trên Hợp đồng đã có. Khi sửa tên hoặc Mã số thuế, các màn hình Hợp đồng cũng hiển thị thông tin mới; Nhật ký thao tác giữ giá trị cũ/mới để truy vết. Lưu riêng thông tin tại thời điểm lập từng loại Hồ sơ, bao gồm xử lý dữ liệu cũ, sẽ làm ở task riêng (chốt ngày 22/11/2026).
- **Hợp nhất nhật ký:** TASK-37 ghi chỉnh sửa và chuyển trạng thái vào `system_audit_logs`; giữ nguyên nhật ký tạo trong `customer_audit_logs`. TASK-40 đã xây dựng cơ chế tự động ghi nhật ký chung qua `AuditLogInterceptor` và bảo vệ bất biến (chống sửa xóa) ở cả EF Core và PostgreSQL Trigger; tạo Khách hàng được ghi đồng thời vào `system_audit_logs` dùng chung và `customer_audit_logs` để các nghiệp vụ đọc thông tin người tạo Khách hàng không bị ảnh hưởng.

## Phê duyệt: hoãn sang Sprint 2+

- Màn hình cấu hình quy trình và loại hồ sơ (PB-14/15/16). Sprint 1 seed sẵn quy trình hợp đồng: Pháp chế → Ban Giám đốc.
- Phiên bản quy trình (PB-15/22). Sprint 1 chỉ có phiên bản 1.
- Hai người bấm duyệt cùng lúc (PB-12): theo nghiệm thu TASK-31 #93, kiểm ở Sprint 3, ngoài TASK-31. Đây là xử lý quyết định duyệt, khác với gửi trùng Lượt duyệt vốn phải được chặn ngay trong TASK-31.
- Header Idempotency-Key: Sprint 1 chặn gửi trùng Lượt duyệt bằng ràng buộc duy nhất trong DB. TASK-31 bổ sung Idempotency-Key riêng cho tạo Bảng giá theo UC-29 A3.2; không thay cơ chế gửi Lượt duyệt chung.
- Outbox, Notification.
- **Ghi `system_audit_logs` cho hành động phê duyệt** (UC-05 "ghi nhật ký"): Đã giải quyết ở TASK-40. Mỗi hành động gửi duyệt (SubmitApproval) và quyết định duyệt (Đồng ý / Yêu cầu sửa / Từ chối) đều được lưu vào `system_audit_logs` dùng chung trong cùng transaction của thao tác duyệt, đồng thời vẫn lưu ở `approval_instance_steps` để phục vụ tiến độ giao diện.
- **Đánh dấu thay đổi so với lần trình trước** (UC-05 bước 2): TASK-10 chỉ hiện lịch sử các lượt duyệt trước, chưa so sánh từng trường hay tệp đính kèm.
- **Đồng ý không bắt buộc nhận xét** (chốt ngày 14/11/2026, thay thế yêu cầu "nhập nhận xét khi Đồng ý" trong bản UC-05 cũ; UC-05 trong `docs/suc/suc01-16.md` đã cập nhật theo): bấm Đồng ý chỉ mở popup xác nhận, không có ô nhận xét. Yêu cầu sửa và Từ chối bắt buộc lý do, chỉ cần không rỗng (bỏ ngưỡng 10 ký tự của bản mô phỏng TASK-05). Áp dụng cho mọi Bước duyệt.
- Danh sách thông tin/tệp bắt buộc theo Loại hồ sơ (PB-14). Sprint 1 kiểm tra cứng theo CTR-02.
- Quyền theo chức năng (PB-09) hoãn từ Sprint 1 sang TASK-26. Danh sách mã Quyền được lưu trong `roles.permissions` theo thiết kế TASK-16 và dữ liệu mẫu TASK-23.

## Hợp đồng: hoãn sang sprint sau

- **Đã duyệt → Hiệu lực** (CTR-05), và câu hỏi "phải ký xong mới được Hiệu lực không": làm cùng sprint ký điện tử. Demo Sprint 1 dừng ở **Đã duyệt**.
- **Nhật ký tạo và sửa Hợp đồng** (UC-02, UC-15 bước 7): Đã giải quyết ở TASK-40. Cơ chế `AuditLogInterceptor` tự động ghi nhận nhật ký tạo và sửa Hợp đồng (kèm diff trước/sau dạng JSONB) vào `system_audit_logs`.
- **Lịch sử phiên bản nội dung Hợp đồng** (UC-15 ghi chú): TASK-39 chỉ tăng `ContentVersion`, chưa lưu nội dung từng phiên bản để Pháp chế/Ban Giám đốc so với lần duyệt trước.
- **Đổi Người phụ trách** của Hợp đồng (ví dụ khi nhân viên nghỉ).
- **Lưu Nháp khi thiếu thông tin** (UC-02 A4.1): TASK-07 đang bắt buộc đủ tên, ngày, giá trị và điều khoản; nhóm cần chốt có nới cho Nháp hay không.
- **Chọn điều khoản dịch vụ từ danh mục** (UC-02, UC-10): TASK-07 nhập chữ tự do vì chưa có danh mục dịch vụ.
- **Idempotency-Key khi tạo Hợp đồng** (UC-02 A4.3): TASK-07 chỉ khóa nút trên giao diện; hai request gửi thẳng tới API sẽ tạo hai Hợp đồng khác mã.
- **Tạo bản chỉnh sửa từ Hợp đồng bị Từ chối** (UC-15 A2.3): sao chép thành Hợp đồng Nháp mới có liên kết với Hợp đồng cũ. Ngoài nghiệm thu PB-17; sequence diagram UC-15 (TASK-19) chỉ thể hiện việc không cho sửa Hợp đồng Từ chối.
- **Tệp đính kèm dùng cột JSONB hay bảng riêng:** TASK-04 lưu ở cột `attachments` của từng Hồ sơ, TASK-07 làm theo; mục ATTACHMENTS ở trên đề xuất bảng riêng. Người làm ERD cần chốt.

## Bảng giá: ranh giới TASK-31 và câu hỏi mở

Bối cảnh/code đối chiếu và phương án chưa chốt nằm ở [thiết kế TASK-31](design/task-31-pricelists.md). GitHub Issues vẫn là nguồn nghiệm thu; việc ghi ở đây không tự giảm yêu cầu của issue hoặc UC.

- **Quy ước đã triển khai cho TASK-31:** phạm vi Khách hàng + Hợp đồng tùy chọn, trùng cùng KH/Dịch vụ, khoảng ngày đóng lưu UTC, retry tạo bằng Idempotency-Key và quyền Kinh doanh theo role seed; lý do và chi tiết nằm trong thiết kế TASK-31. Các điểm này không còn là câu hỏi chưa triển khai.
- **Chỉnh sửa Bảng giá Nháp/Yêu cầu sửa/Từ chối:** đã làm ở TASK-32 #94 (UC-30): `PUT /api/v1/pricelists/{id}` kèm `version`, chặn Bảng giá đã dùng lập Bảng thanh toán (PRC-05), lưu xong về Nháp. **Tạo phiên bản mới:** Đã giải quyết ở TASK-33 #95 (tạo phiên bản mới từ bản Approved/Active, tăng `VersionNumber`, kế thừa phạm vi & liên kết `PreviousVersionId`, bản cũ tự động chuyển sang `Superseded` khi bản mới có hiệu lực theo PRC-04, bảo toàn giá cũ cho Bảng thanh toán theo PAY-03).
- **Quyết định phê duyệt, Approved -> Active, Superseded và tái kiểm trùng khi duyệt:** đã làm ở TASK-34 #96. Đồng ý → `Approved`; `PriceListActivationJob` (mỗi giờ, tắt bằng `Pricing:ActivationJobEnabled=false`) chuyển sang `Active` khi tới ngày bắt đầu, bản trước → `Superseded`. Duyệt mà trùng kỳ với bảng vừa được duyệt → 409, rollback; BGĐ vẫn Yêu cầu sửa/Từ chối được (PRC-03). Yêu cầu sửa → `RevisionRequested`, Từ chối → `Rejected`; bản đang áp dụng không đổi.
- **Hết hiệu lực (`Expired`) khi qua `EffectiveTo`:** chưa tự chuyển; ngoài nghiệm thu TASK-34. Có thể bổ sung vào `PriceListActivationJob`. Trong lúc chờ, Xuất PDF (TASK-35) tự chặn Bảng giá Active đã qua `EffectiveTo`.
- **Gửi Bảng giá cho Khách hàng (UC-49 nhánh gửi):** TASK-35 #97 chỉ làm Xuất PDF theo nghiệm thu PB-50. Chưa làm gửi qua Cổng khách hàng/Email, lịch sử gửi (`PriceListTransmissions`, trạng thái Sent/Failed), gửi lại khi lỗi và API `GET /customers/{id}/applicable-pricelists` trong [sequence UC-49](sequence-diagram/uc-49-send-pricelist.md). Nhóm cần chốt phạm vi UC-49 (câu hỏi mở trong PB-50 #74).
- **Sửa và gửi lại Bảng giá `RevisionRequested`:** đã làm ở TASK-32: sửa xong Bảng giá về Nháp nên `CanSubmitAsync` nhận lại được.
- **Nhật ký đổi trạng thái Bảng giá khi quyết định:** dùng dòng `Approve`/`RequestRevision`/`Reject` của engine (`EntityType = PriceList`, người duyệt, lý do), giống Hợp đồng; không ghi thêm dòng riêng. Kích hoạt/thay thế ghi `ActivatePriceList`/`SupersedePriceList`.
- **Gửi lại sau Từ chối:** đã chốt ở [ADR 0009](adr/0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md): Bảng giá bật `AllowsResubmitAfterRejection`, gửi lại tạo Lượt duyệt mới từ bước đầu; Hợp đồng giữ ADR 0004.
- **Chặn quyết định Bảng giá mới có ở bước cuối (`DecisionNotAvailable`):** `SupportsDecisions=false` chỉ ẩn nút, nên với quy trình nhiều bước (UC-32 A4.1) gọi thẳng API approve vẫn hoàn thành được bước giữa. Hiện quy trình chỉ 1 bước nên chưa lỗi. Đã giải quyết ở TASK-34: Bảng giá hỗ trợ quyết định (`SupportsDecisions` mặc định true, callback không còn `DecisionNotAvailable`); không sửa engine.
- **`Down` của migration `AddPriceListSubmission`** xóa seed Loại hồ sơ/Quy trình đang được `price_lists` và `approval_instances` tham chiếu, nên rollback lỗi khi đã có dữ liệu.
- **Giao diện:** định dạng ngày `dd/MM/yyyy` ở banner trùng kỳ và reader Ban Giám đốc (API đang trả `yyyy-MM-dd`); cảnh báo dòng khác nhóm khi đổi Nhóm dịch vụ; ô đơn giá nhận `.` làm dấu thập phân trong khi hiển thị dùng `.` làm dấu nghìn.
- **Phiên bản mới gắn Phụ lục khi sửa (UC-31 A1):** tạo và sửa phiên bản đều chỉ kiểm ngày bắt đầu sau bản trước, chưa bắt buộc trùng ngày hiệu lực của Phụ lục; giao diện chỉ điền sẵn ngày đó.
- **Quyền động cho API Bảng giá:** TASK-32 kiểm `PriceList.Update` (`[RequirePermission]`) khi sửa. Tạo, gửi duyệt và tạo phiên bản (TASK-31/33) vẫn chỉ kiểm vai trò Kinh doanh qua `PriceListAccess`, chưa theo ma trận phân quyền (TASK-27).
- **Mã `BG-{năm}`** lấy năm theo UTC; chốt năm theo múi giờ nghiệp vụ khi có quy ước mã chung.
- **Mã quy tắc nghiệp vụ trong thông báo cho người dùng:** TASK-32 bỏ mã `PRC-xx`, `UC-xx` khỏi thông báo và chữ trên màn hình Bảng giá (người dùng không hiểu các mã này; mã vẫn giữ trong comment code). Các module khác còn hiện mã `CTR-xx`, `APR-xx`, `PB-xx`, `UC-xx`: `ContractsController`, `ContractSubmissionValidator`, `ApprovalService`, `ReasonModal`, `SubmitApprovalModal`, `ApprovalDetailPage`, `ApprovalReviewPage`, `SystemAuditLogPage`, `approvalStore.js`; người phụ trách bỏ khi sửa các file đó.
- **Outbox/Notification:** tiếp tục theo mục phê duyệt ở trên; sơ đồ gửi Bảng giá chỉ ra phần thông báo về sau. Nghiệm thu #93 là BGĐ nhận thấy Hồ sơ trong inbox dùng chung, không phụ thuộc một service thông báo đã chạy.

## Yêu cầu đăng ký sử dụng dịch vụ (TASK-38): chưa làm

Sơ đồ [UC-51](sequence-diagram/uc-51-submit-service-registration.md) (TASK-22) mô tả thiết kế đầy đủ. Code TASK-38 khác sơ đồ ở các mục dưới đây, và lưu thêm `address`, `representative` vào `customer_requests` (bước 6b của sơ đồ chưa liệt kê hai cột này).

- **Outbox và worker gửi thông báo** (UC-51 bước 6c): TASK-38 ghi thẳng `notifications` cho từng nhân viên Kinh doanh đang hoạt động trong cùng transaction; chưa có `outbox_events` và worker, theo mục "Outbox, Notification" ở trên. Chưa có màn hình đọc thông báo.
- **Idempotency-Key khi gửi yêu cầu** (UC-51 bước 4): TASK-38 chỉ khóa nút trên giao diện; hai request gửi thẳng tới API tạo hai Yêu cầu khác mã.
- **Chuyển trạng thái yêu cầu sau khi tiếp nhận** (đã liên hệ, đã tạo Khách hàng, từ chối) và gắn `customer_id` khi tạo Khách hàng từ yêu cầu: PB-52 chưa yêu cầu; yêu cầu giữ trạng thái Chờ tiếp nhận.
- **Điền sẵn thông tin khi Khách hàng đang đăng nhập Cổng khách hàng** (sơ đồ UC-51): TASK-24.1 đã có Cổng khách hàng nhưng trang đăng ký dịch vụ chưa đọc phiên khách hàng để điền sẵn.
- **Đưa trang `/dang-ky-dich-vu` sang giao diện khách hàng**: UC-51 có actor là Khách hàng, nhưng chưa có khung giao diện riêng cho khách hàng. TASK-38 đặt trang thành route công khai (`publicRoutes` trong `frontend/src/routes.jsx`), không cần đăng nhập, không nằm trong khung ứng dụng nội bộ và không có trên sidebar nhân viên. TASK-24.1 đã đặt trang trong khung Cổng khách hàng (`CustomerPortalLayout`); trang vẫn là route công khai, API `POST /api/v1/service-registrations` giữ nguyên.
- **Chống spam trang đăng ký công khai** (giới hạn tần suất, CAPTCHA): chưa có. Đã có giới hạn độ dài từng trường (`CustomerInputRules.*MaxLength`, kiểm ở API và `maxLength` trên form); cột trong database vẫn là `text`.
- **Email xác nhận cho Khách hàng** (UC-51 hậu điều kiện "Khách hàng nhận thông báo gửi yêu cầu thành công"): hiện Khách hàng nhận thông báo tiếp nhận kèm Mã yêu cầu ngay trên màn hình sau khi gửi. Gửi email cần Outbox/worker và dịch vụ email, làm cùng mục Outbox ở trên.
- **Giới hạn độ dài trường khi tạo/sửa Khách hàng** (UC-01, UC-11): TASK-38 chỉ giới hạn trang đăng ký công khai. `CustomerInputRules.Validate` chưa kiểm độ dài; dùng lại các hằng số `*MaxLength` khi bổ sung.
- **Mã Vai trò viết cứng ngoài module Khách hàng**: TASK-38 thêm `Identity/RoleCodes.cs` (seed, `[Authorize(Roles = RoleCodes.KinhDoanh)]`, truy vấn theo vai trò) và chỉ áp dụng trong module Khách hàng. Còn viết cứng hoặc đọc từ seed ở `ContractsController`, `ContractApprovalDocumentReader`, `CatalogsController`, `ServicesController`, `PriceListOperations`/`PriceListsController` (TASK-31) và frontend (`approvalStore.js`, `ApprovalReviewPage.jsx`); chuyển sang `RoleCodes` khi sửa các module đó.

## Kế toán: hoãn

- **Phân công** (PB-51): Trưởng phòng Kế toán chọn nhân viên Kế toán làm Người phụ trách bảng thanh toán. Nhân viên Kế toán không tự chọn Hồ sơ và chỉ thấy Hồ sơ mình phụ trách.

## Tài liệu thiết kế cần xem lại

- Activity diagram BUC1/BUC2 có object `:Phiếu đặt cọc`, nhưng đề bài không có nghiệp vụ đặt cọc. Cần kiểm tra, có thể là phần sót từ bản nháp.
- `:Phiếu đăng ký` là giấy tờ ngoài hệ thống. Trong hệ thống, BUC1 kết thúc bằng việc tạo Khách hàng.

## Ảnh hưởng tới các task Sprint 1

- TASK-08, 09, 10, 11 đều dựa trên cùng phần phê duyệt (ADR 0005, 0006). Nên có một task dựng khung phần phê duyệt làm trước, và 4 task kia đặt "Blocked by" vào task đó. Sprint plan hiện chưa có task này.
- Danh sách Hợp đồng: nhân viên Kinh doanh chỉ thấy Hợp đồng mình phụ trách, còn Trưởng phòng Kinh doanh thấy tất cả. Bổ sung local trên nhánh TASK-13 ngày 16/11/2026 theo yêu cầu của người dùng: danh sách, tìm kiếm/lọc trạng thái và mở chi tiết theo URL. Seed đã có 1 Trưởng phòng Kinh doanh.
- Seed người dùng cho demo: ít nhất 2 nhân viên Kinh doanh, 1 Trưởng phòng Kinh doanh, 1 Pháp chế, 1 Ban Giám đốc. Thêm 1 Pháp chế thứ hai nếu muốn demo "người xử lý trước thì bước hoàn thành".
- Frontend khóa nút "Gửi duyệt" ngay sau lần bấm đầu tiên. Backend vẫn chặn gửi trùng (ADR 0005).
- Đăng nhập giả của Sprint 1 (ô "Đang đóng vai", header `X-Dev-User`) **đã được thay bằng đăng nhập thật ở TASK-24 (PB-07)**. Code nghiệp vụ vẫn lấy người dùng hiện tại qua `ICurrentUser` (`backend/src/Qtkd.Api/Shared/CurrentUser.cs`). Bộ tài khoản mẫu trong `IdentitySeed` được giữ cho dev (mật khẩu chung `Admin@123`).

## Quản lý người dùng (TASK-25): hoãn

- **Sinh mật khẩu tạm và gửi email cho tài khoản mới** (UC-08 bước 7, A7): TASK-25 tạo tài khoản ở trạng thái Đang hoạt động với `must_change_password = true` nhưng chưa sinh mật khẩu tạm, nên tài khoản mới chưa đăng nhập được (TASK-24 chưa chặn API khi cờ này bật). Trong lúc chờ email, Quản trị hệ thống dùng Đặt lại mật khẩu (TASK-28) để cấp mật khẩu tạm cho tài khoản mới. Sinh mật khẩu tạm và gửi email làm cùng Outbox/Notification.
- **Giao lại Hồ sơ khi đổi Vai trò / Phòng ban** (UC-08 A3.1): API trả về thông tin người dùng sau khi lưu nhưng chưa liệt kê Hồ sơ đang giữ và chưa có bước xác nhận `confirmAffectedDocuments`; việc giao lại thuộc UC-22 A2.
- **Danh sách Người dùng phân trang**: API trả toàn bộ kết quả theo bộ lọc Phòng ban / từ khóa / trạng thái; dữ liệu demo chỉ vài chục người dùng nên chưa cần phân trang.
- **Khóa tài khoản** (UC-22, PB-24) và **Đặt lại mật khẩu** (UC-23, PB-25): đã làm ở TASK-28, xem mục bên dưới.

## Khóa tài khoản và Đặt lại mật khẩu (TASK-28): hoãn

- **Giao lại người xử lý khi khóa** (UC-22 A2): hiện chặn khóa (409 `user.last_approver`) khi người này là Người duyệt hợp lệ cuối cùng của bước đang xử lý hoặc bước chưa tới (Người duyệt suy ra từ Bước quy trình) của một Hồ sơ đang chờ duyệt; nếu còn Người duyệt khác (ADR 0006) thì cho khóa kèm cảnh báo. Chưa có luồng chọn người thay thế và giao lại.
- **Sửa Vai trò chỉ xét bước đang xử lý** (TASK-26, `RoleManagement`): gỡ quyền duyệt của một Vai trò mới được kiểm tra với bước đang xử lý, chưa xét các bước chưa tới như Khóa tài khoản.
- **Phiên ký đang hoạt động** (UC-22 A2): chưa có module ký điện tử nên precheck chỉ xét Hồ sơ chờ duyệt và Bước quy trình chỉ định đích danh.
- **Gửi email mật khẩu tạm** (UC-23 bước 5, A5): mật khẩu tạm trả về một lần cho Quản trị hệ thống theo [ADR 0011](adr/0011-mat-khau-tam-hien-mot-lan-cho-quan-tri.md); chuyển sang email khi có Outbox.
- **Khóa và đặt lại mật khẩu cho tài khoản khách hàng**: thuộc TASK-24.1; TASK-28 chỉ làm tài khoản nội bộ.

## Danh sách hồ sơ chờ xử lý (TASK-09): chưa làm

- Góc nhìn "Hồ sơ của tôi" cho Kinh doanh và "Toàn bộ hồ sơ": PB-04 chỉ yêu cầu danh sách của người duyệt.
- Đánh dấu trường dữ liệu thay đổi so với lần trình trước (UC-05). Sprint 1 chỉ hiện lịch sử các lần duyệt.
- Các nút Đồng ý / Yêu cầu sửa / Từ chối thuộc TASK-10 và TASK-11; API chi tiết đã trả `isActionable` để hai task này dùng. Trang `/phe-duyet-ho-so` (mô phỏng của TASK-05) vẫn dùng dữ liệu giả cho tới khi hai task đó nối backend.

## Vai trò và phân quyền (TASK-26, TASK-27)

- **Xóa Vai trò** (UC-09 A3.2): để sang issue riêng. TASK-26 xử lý tạo và sửa Vai trò, bao gồm bảo vệ người quản trị cuối cùng (UC-09 A6.2).
- **Ma trận Quyền, ẩn menu và nút thao tác**: đã triển khai ở TASK-27 (màn hình `/vai-tro-phan-quyen` theo 6 Phòng ban, ẩn mục menu và nút thao tác không đủ Quyền, chặn truy cập trực tiếp qua URL). Backend TASK-26 cung cấp Quyền của Phiên đăng nhập qua `GET /api/me` và kiểm tra Quyền khi gọi API.
- **Vai trò tùy chỉnh cho Bảng giá và Yêu cầu đăng ký dịch vụ**: UI ẩn/hiện menu theo mã Quyền (`PriceList.View`, `Customer.View`), nhưng backend `PriceListsController` (`PriceListAccess.IsSales`) và `ServiceRegistrationsController` (`[Authorize(Roles = RoleCodes.KinhDoanh)]`) vẫn kiểm tra cứng theo mã Vai trò (xem nợ kỹ thuật mục TASK-38 ở trên). Với 10 vai trò seed mặc định thì khớp; vai trò tùy chỉnh được cấp hai quyền này sẽ thấy menu nhưng gọi API vẫn nhận `403` cho tới khi backend chuyển sang `[RequirePermission]`.

## Đăng nhập (TASK-24): hoãn

- **Tự đăng xuất sau 30 phút không thao tác** (UC-07.3 A1): TASK-24 chưa làm; phiên chỉ hết hạn theo access token 60 phút và refresh token 7 ngày. Làm khi có task giao diện phiên làm việc.
- **Đặt lại mật khẩu tạm** (UC-23): đã làm ở TASK-28 (API và màn hình Quản lý người dùng), dùng cờ `MustChangePassword` mà UC-24 chặn các API khác cho tới khi đổi xong. Gửi email mật khẩu tạm vẫn hoãn, xem mục TASK-28.
- **Gửi email thật cho Tài khoản khách hàng** (UC-07.1 bước 6, A6): TASK-24.1 ghi log qua `LoggingActivationEmailSender` và trả đường dẫn kích hoạt về giao diện ở môi trường Development; chưa có SMTP/Outbox + worker, làm cùng mục "Outbox, Notification".
- **Một Khách hàng có nhiều tài khoản**: TASK-24.1 giữ quan hệ 1:1 (`customer_accounts.customer_id` duy nhất); nhiều người liên hệ dùng chung một Tài khoản khách hàng.
- **Quên mật khẩu và đổi mật khẩu Tài khoản khách hàng** (UC-23, UC-24): chưa làm; Cổng khách hàng hiện chưa có luồng đặt lại mật khẩu.
- **Liên kết do nhân viên Kinh doanh xác nhận** (UC-07.1 A5.3): TASK-24.1 tự liên kết 1:1 theo Mã số thuế khi kích hoạt nếu Hồ sơ Khách hàng đã có và chưa gắn tài khoản khác; chưa có màn hình xác nhận liên kết cho nhân viên Kinh doanh.
- **Bộ E2E Sprint 1 (`tests/e2e`)** còn dùng header `X-Dev-User` và ô "Đang đóng vai", cần chuyển sang đăng nhập bằng token khi chạy lại nghiệm thu.
- **Lưu token ở `localStorage`**: chấp nhận cho giai đoạn phát triển; cân nhắc cookie HttpOnly khi triển khai thật.
