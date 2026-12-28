# Câu hỏi mở và việc cố ý hoãn

File này chỉ giữ việc đã bàn nhưng chưa làm, nợ kỹ thuật và câu hỏi chưa chốt. Việc đã làm xong thì xóa dòng trong PR làm xong việc đó (CONTRIBUTING.md, mục "Duy trì tài liệu bối cảnh"). Dòng gắn **[Nợ kỹ thuật]** là hạn chế của code đang chạy. Thuật ngữ xem [CONTEXT.md](../CONTEXT.md), quyết định đã chốt xem [docs/adr/](adr/).

## Khách hàng

- **Khách hàng có mã định danh thuế nước ngoài:** chưa hỗ trợ; hiện chỉ nhận doanh nghiệp và Đơn vị phụ thuộc có mã số thuế Việt Nam (chốt ngày 08/11/2026).
- **Tích hợp tra cứu Mã số thuế tại cơ quan thuế:** chưa làm. Hệ thống chỉ kiểm tra định dạng và trùng trong hệ thống; không xác minh mã đã được cấp hay trạng thái thuế của doanh nghiệp (chốt ngày 08/11/2026).
- **Thông tin Khách hàng tại thời điểm lập Hồ sơ:** TASK-37 giữ cách đọc thông tin Khách hàng hiện tại trên Hợp đồng đã có. Khi sửa tên hoặc Mã số thuế, các màn hình Hợp đồng cũng hiển thị thông tin mới; Nhật ký thao tác giữ giá trị cũ/mới để truy vết. Lưu riêng thông tin tại thời điểm lập từng loại Hồ sơ, bao gồm xử lý dữ liệu cũ, sẽ làm ở task riêng (chốt ngày 22/11/2026).
- **[Nợ kỹ thuật] Giới hạn độ dài trường khi tạo/sửa Khách hàng** (UC-01, UC-11): TASK-38 chỉ giới hạn trang đăng ký công khai. `CustomerInputRules.Validate` chưa kiểm độ dài; dùng lại các hằng số `*MaxLength` khi bổ sung.

## Yêu cầu đăng ký sử dụng dịch vụ

Sơ đồ [UC-51](sequence-diagram/uc-51-submit-service-registration.md) mô tả thiết kế đầy đủ. Code TASK-38 khác sơ đồ ở các mục dưới đây, và lưu thêm `address`, `representative` vào `customer_requests` (bước 6b của sơ đồ chưa liệt kê hai cột này).

- **Outbox và worker gửi thông báo** (UC-51 bước 6c): TASK-38 ghi thẳng `notifications` cho từng nhân viên Kinh doanh đang hoạt động trong cùng transaction; chưa dùng `outbox_events` và chưa có worker, theo mục "Outbox, Notification" ở phần Phê duyệt. Người dùng nội bộ đọc ở trang Thông báo (`/thong-bao`).
- **Chuyển trạng thái yêu cầu sau khi tiếp nhận** (đã liên hệ, đã tạo Khách hàng, từ chối) và gắn `customer_id` khi tạo Khách hàng từ yêu cầu: PB-52 chưa yêu cầu; yêu cầu giữ trạng thái Chờ tiếp nhận.
- **Điền sẵn thông tin khi Khách hàng đang đăng nhập Cổng khách hàng** (sơ đồ UC-51): TASK-24.1 đã có Cổng khách hàng nhưng trang đăng ký dịch vụ chưa đọc phiên khách hàng để điền sẵn.
- **[Nợ kỹ thuật] Chống spam trang đăng ký công khai** (giới hạn tần suất, CAPTCHA): chưa có. Đã có giới hạn độ dài từng trường (`CustomerInputRules.*MaxLength`, kiểm ở API và `maxLength` trên form); cột trong database vẫn là `text`.
- **Email xác nhận cho Khách hàng** (UC-51 hậu điều kiện "Khách hàng nhận thông báo gửi yêu cầu thành công"): hiện Khách hàng nhận thông báo tiếp nhận kèm Mã yêu cầu ngay trên màn hình sau khi gửi. Gửi email cần Outbox/worker và dịch vụ email, làm cùng mục Outbox ở phần Phê duyệt.

## Phê duyệt

- **Giới hạn hành động cho phép theo Bước duyệt** (UC-14 bước 4): mọi bước đang cho đủ Đồng ý, Yêu cầu sửa, Từ chối. Làm thì cần thêm cột vào `workflow_steps` và chặn trong `ApprovalService`.
- **Đặc tả UC-14 lệch ADR 0006:** UC-14 cho chọn "một người dùng cụ thể hoặc người đứng đầu phòng ban", mỗi bước đúng một người; ADR 0006 và code chọn Vai trò hoặc Người dùng, ai trong danh sách xử lý trước thì bước xong. UC-20 bước 4 cũng ghi "mỗi bước xác định được đúng một người xử lý". Sequence UC-14 (TASK-45) và UC-20 (TASK-46) theo ADR 0006; nhóm cần sửa UC-14, UC-20 cho khớp. UC-14 cũng ghi hành vi khi Từ chối không phải tùy chọn, trong khi PB-16 yêu cầu chọn được: đặt ở Loại hồ sơ theo TASK-44.
- Danh sách thông tin/tệp bắt buộc theo Loại hồ sơ (PB-14): TASK-53 đã khai báo được nhưng chưa áp dụng khi Gửi duyệt; hiện vẫn kiểm tra cứng theo CTR-02.
- **Xóa cứng Loại hồ sơ** (UC-12 A3): chưa có; chỉ chuyển Ngừng sử dụng qua PUT.
- **Chặn tạo Hồ sơ thuộc Loại hồ sơ Ngừng sử dụng** (UC-12 A3): `Status = Inactive` lưu được nhưng các module chưa kiểm tra.
- **Khai báo ký điện tử và lượt ký trên Loại hồ sơ** (UC-12 bước 4, ADR 0015): cột `requires_esign`, `sign_rounds` đã có, chưa có giao diện và API.
- **Sửa Hợp đồng, Phụ lục, Bảng thanh toán sau khi bị Từ chối:** ADR 0016 cho đặt `AllowResubmit` theo Loại hồ sơ, nhưng chỉ Bảng giá có luồng sửa về Nháp; đặt cho các loại khác chưa có tác dụng.
- **Đánh dấu thay đổi so với lần trình trước** (UC-05 bước 2): hiện chỉ có lịch sử các lượt duyệt trước, chưa so sánh từng trường hay tệp đính kèm.
- Góc nhìn "Hồ sơ của tôi" cho Kinh doanh và "Toàn bộ hồ sơ": PB-04 chỉ yêu cầu danh sách của người duyệt.
- **Đặc tả UC-27 A4.3 lệch APR-03 và `CONTEXT.md`:** UC-27 A4.3 bắt buộc nhập nhận xét cả khi Đồng ý, trong khi `CONTEXT.md` (Đồng ý) và code (`ApprovalService`) chỉ bắt buộc lý do khi Yêu cầu sửa hoặc Từ chối (đã ghi chú trong [sequence UC-27](sequence-diagram/uc-27-review-addendum.md); nhóm cần sửa UC-27 cho khớp, phát hiện ở TASK-71.3, #229).
- **Outbox, Notification:** TASK-64 đã bổ sung tác vụ nền `SigningOutboxWorker` cho 3 sự kiện ký điện tử (`CreateTransaction`, `CancelTransaction`, `SendNotification`) và ghi thông báo ký vào `notifications` chống trùng theo sự kiện/người nhận. Người dùng nội bộ đã đọc và đánh dấu đã đọc được ở trang Thông báo. Tác vụ nền gửi email/sự kiện của các module khác vẫn còn hoãn.
- **Thông báo chưa được sinh ra** (đề bài mục 4.9): hồ sơ chờ duyệt; kết quả duyệt Hợp đồng, Phụ lục và Bảng giá; Hợp đồng, Bảng giá sắp hết hạn. Hiện chỉ kết quả duyệt Bảng thanh toán, ký điện tử, sản lượng, công nợ và phản hồi của Khách hàng có ghi `notifications`; Bảng giá sắp hết hạn chỉ hiện trong trang Bảng giá.
- **Màn hình thông báo trên Cổng khách hàng:** `notifications` của Tài khoản khách hàng đã được ghi nhưng Cổng khách hàng chưa có nơi đọc.
- **[Nợ kỹ thuật] Nhật ký Gửi duyệt luôn ghi trạng thái trước là Nháp:** `ApprovalService.SubmitAsync` ghi cứng `StatusBefore = "Draft"`, kể cả khi gửi lại từ Yêu cầu sửa. Engine không đọc trạng thái Hồ sơ; muốn ghi đúng cần thêm vào `IDocumentApprovalHandler`, chạm mọi Loại hồ sơ. Phát hiện ở TASK-58.1.
- **[Lỗi] Quyết định duyệt gửi trễ được tính cho bước kế tiếp** (PB-12, APR-02): xảy ra khi một người duyệt hai bước liền nhau, vì `POST /approvals/{instanceId}/decision` không nhận bước đang xem. Phát hiện ở TASK-73 ([L1](testing/sprint-3/task-73-ket-qua.md)).

## Hợp đồng

- **Liên kết Phụ lục với Đề nghị thay đổi hợp đồng** (UC-25 A1, UC-26 A1): ADR 0014 lưu đề nghị ở `customer_requests` nhưng chưa có cột nối Phụ lục về đề nghị để báo Khách hàng khi Phụ lục bị hủy. TASK-58 chỉ tạo Phụ lục từ chi tiết Hợp đồng; chốt cột nối khi làm luồng Đề nghị thay đổi (UC-56).
- **So dòng giá Bảng giá khi duyệt Phụ lục** (UC-27 bước 2): TASK-60 so Đơn giá và Bổ sung dịch vụ bằng điều khoản dịch vụ (`ServiceTerms`) của Hợp đồng gốc và Phụ lục, chưa đọc dòng giá của Bảng giá đang áp dụng. Theo ADR 0014, đơn giá đổi qua phiên bản Bảng giá mới (UC-31 A1).
- **Lịch sử phiên bản nội dung Hợp đồng** (UC-15 ghi chú): TASK-39 chỉ tăng `ContentVersion`, chưa lưu nội dung từng phiên bản để Pháp chế/Ban Giám đốc so với lần duyệt trước.
- **Đổi Người phụ trách** của Hợp đồng (ví dụ khi nhân viên nghỉ).
- **Lưu Nháp khi thiếu thông tin** (UC-02 A4.1): TASK-07 đang bắt buộc đủ tên, ngày, giá trị và điều khoản; nhóm cần chốt có nới cho Nháp hay không.
- **Chọn điều khoản dịch vụ từ danh mục** (UC-02, UC-10): form Hợp đồng vẫn nhập chữ tự do; danh mục Dịch vụ nay đã có (TASK-30).
- **Tạo bản chỉnh sửa từ Hợp đồng / Phụ lục bị Từ chối** (UC-15 A2.3, UC-26 A2.3): sao chép thành bản Nháp mới có liên kết với bản cũ. Ngoài nghiệm thu PB-17 và PB-28; TASK-39 và TASK-59 chặn sửa trực tiếp bản bị Từ chối.
- **Tên trạng thái `Approved` của Hợp đồng:** đề bài mục 5.1 ghi Hợp đồng là "Đã phê duyệt" (Bảng giá, Bảng thanh toán ở mục 5.2, 5.3 là "Đã duyệt"), còn `CONTEXT.md` mục "Trạng thái hợp đồng" và nhãn giao diện (`frontend/src/data/contractStatus.js`, `ContractPage.jsx`, `ApprovalDetailPage.jsx`, `CustomerDashboardPage.jsx`, `SystemAuditLogPage.jsx`) ghi "Đã duyệt"; UC về Hợp đồng và Phụ lục trong `docs/suc/` dùng "Đã phê duyệt". Nhóm cần chốt có đổi `CONTEXT.md` và nhãn giao diện theo đề bài hay không (phát hiện ở TASK-71.4, #230).
- **Đặc tả UC-26 A2.4 dùng "Phụ lục đã ký" lệch ADR 0003:** UC-26 A2.4 (`docs/suc/suc17-32.md`) ghi "Phụ lục đã ký hoặc 'Hủy': Chỉ được xem", trộn trạng thái ký vào trạng thái Phụ lục và bỏ sót trạng thái `Hiệu lực`, `Hết hạn` ([ADR 0003](adr/0003-gop-submitted-va-under-review.md) chốt "Đã ký" không phải trạng thái Hợp đồng/Phụ lục). Sequence [UC-26](sequence-diagram/uc-26-edit-cancel-addendum.md) đã chỉnh thành `Hiệu lực, Hết hạn hoặc Đã hủy`; nhóm cần sửa UC-26 cho khớp (phát hiện ở TASK-71.2, #228).
- **Phạm vi trạng thái được Hủy Phụ lục chưa thống nhất giữa UC-26/PB-28 và `ContractsController.Cancel` (TASK-59):** UC-26 (tiền điều kiện + A1 + A2.2) chỉ mô tả hủy Phụ lục ở `Nháp`, `Yêu cầu sửa` và `Đã duyệt` chưa ký, không nêu hủy khi `Chờ duyệt` (A2.1) và chỉ cho xem khi `Hiệu lực` (A2.4). Trong khi đó, `ContractsController.Cancel` và `ContractPage.jsx` (TASK-59) dùng chung 5 trạng thái hủy của Hợp đồng (`Draft`, `PendingApproval`, `RevisionRequested`, `Approved`, `Active`) cho cả Phụ lục — làm phát sinh rủi ro hủy Phụ lục đang `Hiệu lực` sau khi đã áp thay đổi vào Hợp đồng gốc theo [ADR 0014](adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md) mà không hoàn tác. Nhóm cần chốt (đề xuất issue riêng) có chặn hủy Phụ lục `Active` và có cho hủy Phụ lục `PendingApproval` như Hợp đồng (UC-19) hay chặn theo PB-28 (phát hiện ở TASK-71.2, #228).
- **Cảnh báo Kỳ sản lượng chưa khóa và Bảng thanh toán chưa phát hành khi Hủy Hợp đồng** (UC-19 bước 3): TASK-59 mới cảnh báo Phụ lục chưa kết thúc và Bảng giá đã duyệt/đang áp dụng (`relatedWarnings`); bổ sung hai loại hồ sơ còn lại khi triển khai Sản lượng và Bảng thanh toán ở Sprint 4 (phát hiện ở TASK-71.2, #228).
- **[Nợ kỹ thuật] Hạn xác nhận Hợp đồng/Phụ lục chưa đổi sang UTC** (UC-53): `ContractConfirmationController` lưu thẳng `request.DueDate` như lỗi đã sửa ở TASK-86.1 (#323), nên gọi API kèm giờ `+07:00` sẽ trả 500. Giao diện hiện chưa gửi trường này; cần đổi sang UTC khi thêm ô chọn hạn.
- **Tệp đính kèm dùng cột JSONB hay bảng riêng:** hiện lưu ở cột `attachments` của từng Hồ sơ; đề xuất bảng riêng `ATTACHMENTS` chưa được chốt.
- **[Nợ kỹ thuật] Phân tách `EntityType` của Phụ lục trong Nhật ký hệ thống:** `ApprovalService` ghi `EntityType = "Addendum"` (từ mã Loại hồ sơ) cho các bước phê duyệt, trong khi `ContractsController` và `ContractLifecycle` ghi `EntityType = "Contract"` cho `CreateAddendum`, `UpdateAddendum`, `CancelAddendum`, `ActivateContract`, `ExpireContract`, `ApplyAddendum`; cần chuẩn hóa về một `EntityType` thống nhất khi rà soát màn hình tra cứu nhật ký để lọc theo `Addendum` không bỏ sót thao tác ngoài luồng phê duyệt.
- **[Nợ kỹ thuật] Phụ lục gia hạn có `EffectiveDate` sau ngày kết thúc hiện tại của Hợp đồng gốc:** `AddendumRules.ValidateTerms` (TASK-58, có test trong `AddendumRulesTests` và `CreateAddendumTests`) đang cho phép `EffectiveDate` nằm trong khoảng `(parent.ExpiryDate, newEndDate]`, nhưng `ContractLifecycle` sẽ chuyển Hợp đồng gốc sang `Expired` vào ngày `parent.ExpiryDate + 1` trước khi Phụ lục gia hạn kịp tới ngày hiệu lực và kéo Phụ lục `Expired` theo. Cần tách issue riêng để nhóm chốt: hoặc cấm `EffectiveDate > parent.ExpiryDate`, hoặc hoãn hết hạn Hợp đồng gốc khi đã có Phụ lục gia hạn `Approved`.
- **[Nợ kỹ thuật] Nhãn ô nhiều dòng chưa gắn với ô nhập:** `TextareaField.jsx` thiếu `htmlFor`/`id`, nên bấm vào nhãn không vào ô và trình đọc màn hình không đọc được tên ô. Phát hiện ở TASK-101.

## Bảng giá

Quy ước và bản đồ code nằm ở [thiết kế Bảng giá](design/task-31-pricelists.md).

- **Gửi Bảng giá cho Khách hàng (UC-49 nhánh gửi):** TASK-35 #97 chỉ làm Xuất PDF theo nghiệm thu PB-50. Chưa làm gửi qua Cổng khách hàng/Email, lịch sử gửi (`PriceListTransmissions`, trạng thái Sent/Failed), gửi lại khi lỗi và API `GET /customers/{id}/applicable-pricelists` trong [sequence UC-49](sequence-diagram/uc-49-send-pricelist.md). Nhóm cần chốt phạm vi UC-49 (câu hỏi mở trong PB-50 #74).
- **Phiên bản mới gắn Phụ lục khi sửa (UC-31 A1):** tạo và sửa phiên bản đều chỉ kiểm ngày bắt đầu sau bản trước, chưa bắt buộc trùng ngày hiệu lực của Phụ lục; giao diện chỉ điền sẵn ngày đó.
- **[Nợ kỹ thuật] Quyền động cho API Bảng giá:** sửa kiểm `PriceList.Update`, tạo phiên bản/gia hạn kiểm `PriceList.Create` và cảnh báo hết hạn kiểm `PriceList.View`. Tạo mới và gửi duyệt vẫn chỉ kiểm vai trò Kinh doanh qua `PriceListAccess`, chưa theo ma trận phân quyền (TASK-27).
- **Mã `BG-{năm}`** lấy năm theo UTC; chốt năm theo múi giờ nghiệp vụ khi có quy ước mã chung.
- **[Nợ kỹ thuật] `Down` của migration `AddPriceListSubmission`** xóa seed Loại hồ sơ/Quy trình đang được `price_lists` và `approval_instances` tham chiếu, nên rollback lỗi khi đã có dữ liệu.
- **[Nợ kỹ thuật] Giao diện:** cảnh báo dòng khác nhóm khi đổi Nhóm dịch vụ.
- **[Nợ kỹ thuật] Dữ liệu mẫu `BG-2025-0009` vượt thời hạn Hợp đồng:** `PricingDevSeed` đặt thời hạn từ ngày 246 đến 365, trong khi `HD-2025-0006` kết thúc ở ngày 245 (trái ADR 0012). Sửa Bảng giá này phải đổi ngày thì mới lưu được (phát hiện ở TASK-72, #196).

## Người dùng, vai trò và phân quyền

- **Sinh mật khẩu tạm và gửi email cho tài khoản mới** (UC-08 bước 7, A7): TASK-25 tạo tài khoản ở trạng thái Đang hoạt động với `must_change_password = true` nhưng chưa sinh mật khẩu tạm, nên tài khoản mới chưa đăng nhập được. Trong lúc chờ email, Quản trị hệ thống dùng Đặt lại mật khẩu (TASK-28) để cấp mật khẩu tạm cho tài khoản mới. Sinh mật khẩu tạm và gửi email làm cùng Outbox/Notification.
- **Giao lại Hồ sơ khi đổi Vai trò / Phòng ban** (UC-08 A3.1): API trả về thông tin người dùng sau khi lưu nhưng chưa liệt kê Hồ sơ đang giữ và chưa có bước xác nhận `confirmAffectedDocuments`; việc giao lại thuộc UC-22 A2.
- **Danh sách Người dùng phân trang**: API trả toàn bộ kết quả theo bộ lọc Phòng ban / từ khóa / trạng thái; dữ liệu demo chỉ vài chục người dùng nên chưa cần phân trang.
- **Giao lại người xử lý khi khóa** (UC-22 A2): hiện chặn khóa (409 `user.last_approver`) khi người này là Người duyệt hợp lệ cuối cùng của bước đang xử lý hoặc bước chưa tới (Người duyệt suy ra từ Bước quy trình) của một Hồ sơ đang chờ duyệt; nếu còn Người duyệt khác (ADR 0006) thì cho khóa kèm cảnh báo. Chưa có luồng chọn người thay thế và giao lại.
- **[Nợ kỹ thuật] Sửa Vai trò chỉ xét bước đang xử lý** (TASK-26, `RoleManagement`): gỡ quyền duyệt của một Vai trò mới được kiểm tra với bước đang xử lý, chưa xét các bước chưa tới như Khóa tài khoản.
- **Phiên ký đang hoạt động** (UC-22 A2): chưa có module ký điện tử nên precheck chỉ xét Hồ sơ chờ duyệt và Bước quy trình chỉ định đích danh.
- **Gửi email mật khẩu tạm** (UC-23 bước 5, A5): mật khẩu tạm trả về một lần cho Quản trị hệ thống theo [ADR 0011](adr/0011-mat-khau-tam-hien-mot-lan-cho-quan-tri.md); chuyển sang email khi có Outbox.
- **Khóa và đặt lại mật khẩu cho tài khoản khách hàng**: chưa làm; TASK-28 chỉ làm tài khoản nội bộ.
- **Xóa Vai trò** (UC-09 A3.2): để sang issue riêng. TASK-26 xử lý tạo và sửa Vai trò, bao gồm bảo vệ người quản trị cuối cùng (UC-09 A6.2).
- **[Nợ kỹ thuật] Vai trò tùy chỉnh cho Bảng giá và Yêu cầu đăng ký dịch vụ**: UI ẩn/hiện menu theo mã Quyền (`PriceList.View`, `Customer.View`), nhưng backend `PriceListsController` (`PriceListAccess.IsSales`) và `ServiceRegistrationsController` (`[Authorize(Roles = RoleCodes.KinhDoanh)]`) vẫn kiểm tra cứng theo mã Vai trò. Chỉ vai trò Kinh doanh (`NV_KINH_DOANH`, `TP_KINH_DOANH`) khớp; vai trò seed Kế toán, Giám đốc, Quản trị (có `PriceList.View`) và vai trò tùy chỉnh được cấp hai quyền này thấy menu Bảng giá nhưng gọi API vẫn nhận `403`, và đăng nhập xong được chuyển về `/bang-gia` với thông báo từ chối, cho tới khi backend chuyển sang `[RequirePermission]` (kiểm thử: [TASK-42, PB09-07](testing/task-42/README.md)).
- **[Nợ kỹ thuật] Mã Vai trò viết cứng ngoài module Khách hàng**: TASK-38 thêm `Identity/RoleCodes.cs` (seed, `[Authorize(Roles = RoleCodes.KinhDoanh)]`, truy vấn theo vai trò) và chỉ áp dụng trong module Khách hàng. Còn viết cứng hoặc đọc từ seed ở `ContractsController`, `ContractApprovalDocumentReader`, `CatalogsController`, `ServicesController`, `PriceListOperations`/`PriceListsController` (TASK-31); chuyển sang `RoleCodes` khi sửa các module đó.

## Đăng nhập và Cổng khách hàng

- **Tự đăng xuất sau 30 phút không thao tác** (UC-07.3 A1): Theo [ADR 0019](adr/0019-ghi-nho-dang-nhap-va-tu-dang-xuat-30-phut.md), quy tắc này chỉ áp dụng cho phiên không ghi nhớ (`RememberMe = false`). Backend đã hỗ trợ `rememberMe` (TASK-110); phần bộ đếm không thao tác 30 phút và tách nơi lưu token (`sessionStorage` / `localStorage`) thuộc task frontend của PB-68.
- **Gửi email thật cho Tài khoản khách hàng** (UC-07.1 bước 6, A6): TASK-24.1 ghi log qua `LoggingActivationEmailSender` và trả đường dẫn kích hoạt về giao diện ở môi trường Development; chưa có SMTP/Outbox + worker, làm cùng mục "Outbox, Notification".
- **Một Khách hàng có nhiều tài khoản**: TASK-24.1 giữ quan hệ 1:1 (`customer_accounts.customer_id` duy nhất); nhiều người liên hệ dùng chung một Tài khoản khách hàng.
- **Quên mật khẩu và đổi mật khẩu Tài khoản khách hàng** (UC-23, UC-24): chưa làm; Cổng khách hàng hiện chưa có luồng đặt lại mật khẩu.
- **Liên kết do nhân viên Kinh doanh xác nhận** (UC-07.1 A5.3): TASK-24.1 tự liên kết 1:1 theo Mã số thuế khi kích hoạt nếu Hồ sơ Khách hàng đã có và chưa gắn tài khoản khác; chưa có màn hình xác nhận liên kết cho nhân viên Kinh doanh.
- **Lưu token ở `localStorage`**: chấp nhận cho giai đoạn phát triển; cân nhắc cookie HttpOnly khi triển khai thật.
- **[Nợ kỹ thuật] Bộ E2E Sprint 1 (`tests/e2e`)** còn dùng header `X-Dev-User` và ô "Đang đóng vai", cần chuyển sang đăng nhập bằng token khi chạy lại nghiệm thu.
- **Hiển thị Hợp đồng Đã hủy (`Cancelled`) trên Cổng khách hàng** (UC-55): TASK-70 đã xong nhưng câu hỏi chưa chốt; `CustomerPortalContractsService` hiện chỉ trả `Approved`, `Active`, `Expired`. Nhóm cần chốt có hiển thị thêm `Cancelled` hay không.
- **Thời hạn đối soát (`dueDate`) cho Bảng thanh toán** (UC-40, UC-52): Hợp đồng, Phụ lục và Kỳ sản lượng đã có hạn phản hồi; gửi đối soát Bảng thanh toán (TASK-90) chưa có tham số này nên Hồ sơ chờ xử lý hiện "Không giới hạn".
- **[Nợ kỹ thuật] Kế toán ghi nhận đồng ý thủ công khi kỳ đang đối soát lại** (UC-40): `reconcile-manual` chưa chặn kỳ `PendingReReconciliation` như Cổng khách hàng (TASK-90.1); bước gửi duyệt vẫn chặn.
- **Bảng thanh toán đang ở lượt Khách hàng ký chưa có trong Hồ sơ chờ xử lý** (UC-52, UC-54): TASK-90.1 (#324) chỉ làm bước đối soát (`WaitingCustomer`). Khách hàng đang mở trang ký từ màn hình Bảng thanh toán; phản hồi ở bước ký chưa có.
- **Quan hệ giữa bước Khách hàng xác nhận trước khi ký (UC-53) và Gửi ký điện tử (UC-16)**: Hiện UC-16 và [ADR 0015 (đề xuất)](adr/0015-shared-electronic-signing-session.md) chỉ kiểm Hợp đồng/Phụ lục ở trạng thái `Approved` mà chưa kiểm `CustomerConfirmationStatus = Confirmed`. TASK-63, TASK-66 và TASK-70 đã xong mà câu hỏi chưa chốt; E2E TASK-73 gửi ký được Phụ lục khi Khách hàng chưa xác nhận. Nhóm cần chốt xác nhận trước ký là điều kiện bắt buộc để gửi ký hay là bước phối hợp tùy chọn/cảnh báo. Ảnh hưởng nghiệm thu PB-18 (phát hiện ở TASK-71.3, #229): nếu chốt bắt buộc thì cần cập nhật UC-16, ADR 0015 và bổ sung điều kiện/ca âm vào [kịch bản KB-DP](testing/sprint-3/huong-dan-nghiem-thu.md#kb-dp-duyệt-phụ-lục-gửi-ký); nếu giữ là bước phối hợp tùy chọn thì không ảnh hưởng PB-18.
- **[Nợ kỹ thuật] Nhãn "Chờ xác nhận" còn hiện sau khi Khách hàng đã xác nhận** (UC-53): trang chi tiết Hồ sơ chờ xử lý báo xác nhận thành công nhưng thẻ hồ sơ bên dưới giữ nhãn cũ, kể cả Bảng thanh toán (phát hiện ở TASK-72, #196).
- **Màn hình nội bộ đọc phản hồi và đề nghị thay đổi của Khách hàng** (PB-55, PB-57): yêu cầu `DocumentFeedback` (Hợp đồng, Phụ lục) và `ContractChange` được lưu, giao Người phụ trách và sinh thông báo, nhưng Nhân viên Kinh doanh chưa có màn hình hay API để đọc (phát hiện ở TASK-72, #196). Trang Thông báo hiện nội dung tin của loại này nhưng không có nút Mở vì chưa có trang đích.

## Sản lượng

- **Sửa hoặc xóa dòng sản lượng đã ghi nhận:** TASK-83 (UC-33) chỉ thêm và xem; chỉnh sửa khi kỳ chưa khóa thuộc UC-34 (TASK-84). Sau khi khóa kỳ, TASK-87 (UC-46) chỉ cho sửa số lượng; chưa cho xóa dòng, đổi Dịch vụ, ngày phát sinh hay chứng từ.
- **Giới hạn import Excel:** chỉ đọc trang tính đầu tiên của tệp `.xlsx`, tối đa 2.000 dòng dữ liệu và 10 MB; chưa hỗ trợ `.xls`, import chạy nền cho tệp lớn hay đính kèm chứng từ theo từng dòng.
- **Phạm vi xem Hợp đồng khi ghi nhận sản lượng:** Nhân viên Khai thác thấy mọi Hợp đồng gốc đang Hiệu lực, chưa lọc theo Người phụ trách hay Khách hàng. Chốt nếu phòng Khai thác cần phân công theo Khách hàng.
- **[Nợ kỹ thuật] Dọn bản ghi chống gửi trùng:** bảng `production_entry_requests` chưa có tác vụ nền xóa bản ghi cũ; cần quy định thời hạn giữ khi dữ liệu lớn.
- **Nhắc Khách hàng quá hạn đối soát sản lượng** (UC-36 A5c): `ReconciliationDueAt` đã lưu và hiển thị nhưng chưa có tác vụ nền tự gửi nhắc cho Khách hàng và báo Nhân viên Khai thác (phát hiện ở TASK-99, #294).
- **[Nợ kỹ thuật] Dữ liệu mẫu ghi sai người khóa kỳ:** `OperationsDevSeed` ghi `LockedBy` là `minhhoang` (Nhân viên Khai thác, không có quyền `Volume.Lock`); đúng phải là `quanghuy` (phát hiện ở TASK-99, #294).
- **[Lỗi] Khung kiểm tra số liệu hiện số của kỳ khác** (PB-37): `ProductionValidationPanel.jsx` và `ProductionReconciliationPage.jsx` không bỏ phản hồi cũ khi đổi kỳ. Phát hiện ở TASK-73 ([L2](testing/sprint-3/task-73-ket-qua.md)).

## Bảng thanh toán

- **Điều chỉnh / hủy Bảng thanh toán đã phát hành** (`Published`): TASK-93 chỉ lập hồ sơ từ bảng Đã duyệt hoặc Ký hoàn tất (PAY-05), bảng Đã phát hành trả 409 vì đã sinh Công nợ (UC-42). Ví dụ chưa chốt: bảng đã phát hành 100 triệu, Khách hàng đã trả 40 triệu, bảng đúng chỉ 80 triệu; cần quyết định sửa Công nợ cũ hay tạo Công nợ bù trừ, và chuyển 40 triệu đã trả sang đâu. Làm cùng phân hệ Công nợ (UC-44, UC-45).
- **Danh sách Công nợ phân trang:** `GET /api/v1/receivables` (UC-44, TASK-94 #289) trả toàn bộ khoản theo bộ lọc, giống danh sách Bảng thanh toán; dữ liệu demo chỉ vài khoản nên chưa cần phân trang. Khi thêm, tổng và tổng hợp theo Khách hàng vẫn phải tính trên mọi khoản khớp bộ lọc.
- **Hạn thanh toán tự tính từ Hợp đồng:** `Contract.PaymentTerms` là chữ tự do nên Kế toán xác nhận hạn khi Phát hành (UC-42). Muốn tự tính cần thêm số ngày thanh toán có cấu trúc trên Hợp đồng và Phụ lục.
- **Bản PDF có chữ ký nhúng:** Dịch vụ ký điện tử giả lập chỉ trả kết quả ký, nên bản PDF lưu khi Phát hành (UC-42) là đúng văn bản đã ký, chưa có chữ ký số nhúng trong tệp. Làm khi tích hợp nhà cung cấp thật.
- **Hủy hoặc sửa Khoản thanh toán đã ghi nhầm:** UC-45 chưa có luồng này; cần chốt cách ghi bút toán đảo trước khi làm.
- **Chỉnh sửa hoặc bỏ hồ sơ điều chỉnh / hủy:** TASK-90 đã miễn điều kiện đủ dòng dịch vụ cho Bảng hủy (PAY-04) và chặn sửa tay số lượng, đơn giá khi `IsAdjustment = true` (PAY-02, PAY-03). Hồ sơ ở Yêu cầu sửa (bị yêu cầu sửa hoặc ký thất bại) chưa có cách tính lại hay bỏ, hồ sơ Nháp lập nhầm cũng chưa có cách bỏ, nên bảng gốc bị giữ theo cho tới khi bổ sung đường xử lý tiếp.
- **Tệp đính kèm của hồ sơ điều chỉnh / hủy** (UC-43 bước 5, tùy chọn): chưa hỗ trợ; cột `PaymentSheet.Attachments` đã có.
- **Lập lại Bảng thanh toán cho kỳ đã hủy:** unique index theo `PeriodId` (`is_adjustment = false`) vẫn tính bảng gốc đã Hết hiệu lực, nên hủy xong chưa lập được bảng mới cho cùng kỳ. Cần chốt nghiệp vụ trước khi nới index.
- **Điều chỉnh tiếp một Bảng điều chỉnh đã ký:** chưa hỗ trợ (409).
- **Câu hỏi: Chặn Bảng thanh toán mang số cũ khi kỳ đang Chờ đối soát lại ở bước nào?** Sau khi Điều chỉnh sản lượng sau khóa kỳ (UC-46, TASK-87), bảng Chờ duyệt vẫn duyệt được; bước gửi ký và Phát hành cũng không kiểm tra trạng thái đối soát của kỳ. Thiết kế UC-40 mới giao việc chặn cho bước gửi đối soát và gửi duyệt (TASK-90, #285); nhóm cần chốt có chặn ở duyệt, gửi ký và Phát hành không (phát hiện khi review PR #311).
- **Điều chỉnh tiếp một bảng điều chỉnh đã duyệt hoặc đã ký:** `PaymentSheetAdjustments` từ chối lập hồ sơ từ bảng điều chỉnh / hủy khác, còn bảng gốc đã Hết hiệu lực khi bảng điều chỉnh ký xong. Nếu sản lượng của kỳ lại sai sau đó, UC-46 chỉ báo Kế toán rà soát thủ công.
- **Người phụ trách Bảng thanh toán là `CreatedBy` hay `AssignedTo`:** Gửi duyệt, gửi ký và Phát hành theo thiết kế UC-42 (TASK-92 #287) kiểm theo `CreatedBy`; `PaymentSheetSigningDocumentHandler.CanManageSigning` (hủy, gửi lại phiên ký) chấp nhận cả hai. Khi làm chức năng Phân công, đổi sang `AssignedTo` và sửa `CONTEXT.md` cho khớp (TASK-91).
- **Email kết quả duyệt Bảng thanh toán:** TASK-91 ghi `notifications` cho Nhân viên Kế toán lập bảng trong cùng transaction với quyết định duyệt; người lập đọc ở trang Thông báo. Gửi email chưa có, làm cùng mục Outbox, Notification ở phần Phê duyệt.
- **Đặc tả UC-43 cần sửa cho khớp sơ đồ:** hậu điều kiện ghi bảng gốc "chuyển thành Hết hạn" ngay khi tạo hồ sơ; sơ đồ giữ nguyên bảng gốc tới khi hồ sơ Ký hoàn tất. A9 chuyển thẳng sang UC-03; sơ đồ đi qua đối soát UC-40 trước theo sơ đồ trạng thái 5.3.
- **Phân hợp đồng cho Nhân viên Kế toán** (UC-65): có đặc tả nhưng chưa có PB, task và sequence. ADR 0018 đã đóng UC-50 (giao hồ sơ lập bảng) và lấy người lập (`CreatedBy`) làm Người phụ trách; cột `PaymentSheet.AssignedTo` chưa dùng. Nhóm cần chốt đóng UC-65 theo ADR 0018 hay lập PB riêng (phát hiện ở TASK-99, #294).
- **[Nợ kỹ thuật] Dữ liệu mẫu Bảng thanh toán trái quy tắc nghiệp vụ** (`BillingDevSeed`): `TT-2025-0007` đến `TT-2025-0010` gắn Kỳ sản lượng chưa khóa (trái PAY-02); `TT-2025-0005`, `0007`, `0008` thiếu một Dịch vụ và `TT-2025-0009` thiếu hai Dịch vụ có sản lượng trong kỳ (trái PAY-04 theo sequence UC-40). Khi TASK-90 (#285) bật kiểm tra PAY-04, các bảng này không gửi đối soát hoặc gửi duyệt lại được (phát hiện ở TASK-99, #294).
- **Hiển thị thông báo lý do ký không thành công của Bảng thanh toán** (PAY-07; KB-TT-10): API `PaymentSheetDetail` đã trả `editReason` và `PaymentSheetPage.jsx` đã hiển thị dưới nhãn `"Lý do chỉnh sửa gần nhất:"` (xác nhận ở TASK-100, #295). Phần "Phiên ký điện tử" trên trang chi tiết hiện "Lý do dừng" của phiên và người lập nhận Thông báo; còn thiếu gửi email.

## Ký điện tử

- **Đổi người ký khi gửi lại phiên ký của Hợp đồng đã Hiệu lực** (UC-18): nút "Gửi lại phiên ký" tạo phiên mới với đúng người ký cũ. API `POST /signing-sessions/{id}/resend` đã nhận người ký mới nhưng giao diện chưa có form chọn; Hồ sơ còn Đã duyệt thì chọn lại người ký qua "Gửi ký điện tử".
- **Câu hỏi: Gửi ký Hợp đồng đã sang Hiệu lực** (PB-18, ADR 0013): lần gửi ký đầu chỉ nhận trạng thái Đã duyệt, nên Hợp đồng duyệt vào hoặc sau ngày hiệu lực sẽ hết gửi ký được khi tác vụ nền chạy. Cần chốt: cho gửi ký cả khi Hiệu lực, hoặc ký xong mới Hiệu lực. Phát hiện ở TASK-101 ([L5](testing/sprint-4/task-101-ket-qua.md)).

## Tài liệu thiết kế cần xem lại

- Activity diagram BUC1/BUC2 có object `:Phiếu đặt cọc`, nhưng đề bài không có nghiệp vụ đặt cọc. Cần kiểm tra, có thể là phần sót từ bản nháp.
