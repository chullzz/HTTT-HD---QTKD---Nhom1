# **Extension cần cài đặt**

PlantUML, Mermaid Markdown Syntax Highlighting, Markdown Preview Mermaid Support

# Danh sách Sequence Diagram

Thư mục này chứa các sơ đồ trình tự (Mermaid Sequence Diagram) cho các Use Case của hệ thống Công ty ABC (bao gồm phân hệ Khách hàng, Cổng khách hàng, Hợp đồng, Phụ lục, Bảng giá, Sản lượng, Bảng thanh toán, Danh mục dịch vụ, Xác thực / Phiên làm việc và Quy trình phê duyệt nội bộ).

## Quy ước viết sơ đồ

Mở đầu mỗi khối `mermaid` theo mẫu này để sơ đồ đọc được trên cả nền sáng và nền tối:

```text
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor User as Người dùng
    participant API as Backend API
    end
```

- Mọi `actor` và `participant` nằm trong `box`: khung này tạo nền trắng cho toàn sơ đồ. Khung `rect rgb(240, 248, 255)` vẫn dùng để đánh dấu transaction.
- Không dùng dấu `;` trong nội dung: Mermaid hiểu là hết câu lệnh và sơ đồ không vẽ được. Dùng dấu phẩy, dấu chấm hoặc `<br/>`; khi bắt buộc phải có thì viết `#59;`.
- Mỗi `activate` chỉ có một `deactivate`, kể cả khi các nhánh `alt` cùng kết thúc.
- Ghi chú dài thì ngắt bằng `<br/>` để không tràn ra ngoài khung: khung trắng rộng theo các cột, không giãn theo ghi chú. Ghi chú ở cột cuối (thường là `DB`) nên đặt trên hai cột, ví dụ `Note over API,DB:`.

## Danh mục tài liệu

| Mã UC | Tên Use Case | File Sequence Diagram | Actor chính | Ghi chú |
| :--- | :--- | :--- | :--- | :--- |
| **UC-01** | Tạo hồ sơ khách hàng | [uc-01-create-customer.md](uc-01-create-customer.md) | Nhân viên Kinh doanh | Sinh mã `KH-YYYY-NNNN`, kiểm tra MST |
| **UC-02** | Tạo hợp đồng | [uc-02-create-contract.md](uc-02-create-contract.md) | Nhân viên Kinh doanh | Lưu nháp, kiểm tra KH Active, hiệu lực, giá trị |
| **UC-03** | Gửi hồ sơ trình duyệt (Hợp đồng) | [uc-03-submit-document.md](uc-03-submit-document.md) | Người phụ trách (NVKD / Kế toán) | Kiểm tra CTR-02, khởi tạo lượt duyệt, chốt người duyệt Bước 1 trừ người gửi (ADR 0006) |
| **UC-03** | Gửi hồ sơ trình duyệt (Bảng giá) | [uc-03-submit-pricelist.md](uc-03-submit-pricelist.md) | Người phụ trách (NVKD) | Kiểm tra PRC-01, PRC-02, PRC-03; giao Ban Giám đốc |
| **UC-04** | Xem hồ sơ chờ xử lý | [uc-04-view-pending-documents.md](uc-04-view-pending-documents.md) | Người duyệt (Pháp chế, BGĐ, Kế toán) | APR-01 lọc theo người duyệt đích danh |
| **UC-05** | Kiểm tra hợp đồng | [uc-05-review-contract.md](uc-05-review-contract.md) | Nhân viên Pháp chế | Đồng ý, Yêu cầu sửa, Từ chối; chốt bước kế tiếp trừ người gửi (ADR 0006), duyệt đồng thời (PB-12) |
| **UC-06** | Phê duyệt hợp đồng | [uc-06-approve-contract.md](uc-06-approve-contract.md) | Ban Giám đốc | Bước cuối, chuyển Approved (CTR-03, APR-05), duyệt đồng thời (PB-12), tác vụ CTR-05 (hoãn) |
| **UC-07.2** | Đăng nhập & Phiên làm việc JWT | [uc-07.2-login.md](uc-07.2-login.md) | Người dùng (Nội bộ / Khách hàng) | Tạm khóa 15 phút sau 5 lần sai, mật khẩu tạm, gia hạn Refresh Token |
| **UC-07.3** | Đăng xuất | [uc-07.3-logout.md](uc-07.3-logout.md) | Người dùng (Nội bộ / Khách hàng) | Thu hồi token trên server, xóa token client, tự động đăng xuất sau 30 phút |
| **UC-08** | Quản lý người dùng | [uc-08-manage-users.md](uc-08-manage-users.md) | Quản trị hệ thống | Tạo/sửa tài khoản, chặn trùng Email, tìm theo Phòng ban; không xóa cứng để giữ Nhật ký thao tác (PB-08) |
| **UC-09** | Quản lý vai trò và phân quyền | [uc-09-role-permissions.md](uc-09-role-permissions.md) | Quản trị hệ thống | Vai trò chọn Quyền từ danh sách cố định, không kế thừa; giữ người quản trị cuối cùng (PB-09) |
| **UC-09** | Điều hướng giao diện theo quyền | [uc-09-ui-rbac-navigation.md](uc-09-ui-rbac-navigation.md) | Người dùng (Nội bộ / Khách hàng) | Ẩn menu Sidebar, nút thao tác và chặn Route Guard theo Quyền; ma trận Vai trò × Quyền 6 Phòng ban (PB-09) |
| **UC-10** | Quản lý danh mục dịch vụ | [uc-10-manage-service-catalog.md](uc-10-manage-service-catalog.md) | Quản trị hệ thống | Mã dịch vụ duy nhất, không xóa dịch vụ đã dùng (PB-10) |
| **UC-11** | Cập nhật hồ sơ khách hàng | [uc-11-update-customer.md](uc-11-update-customer.md) | Nhân viên Kinh doanh | Không sửa mã KH, kiểm tra như UC-01, lưu trước/sau, optimistic locking (PB-11) |
| **UC-12** | Cấu hình loại hồ sơ | [uc-12-configure-document-type.md](uc-12-configure-document-type.md) | Quản trị hệ thống | Mã & tiền tố duy nhất, thông tin & tệp bắt buộc, cấu hình Từ chối (ADR 0016 đề xuất), lượt ký, ngừng sử dụng (PB-14) |
| **UC-13** | Cấu hình quy trình phê duyệt | [uc-13-configure-approval-workflow.md](uc-13-configure-approval-workflow.md) | Quản trị hệ thống | Tạo mới/sao chép, chỉ sửa/xóa bản Nháp, include UC-14, chuyển tiếp UC-20; sửa không ảnh hưởng hồ sơ đang duyệt (PB-15) |
| **UC-14** | Khai báo bước duyệt và người xử lý | [uc-14-configure-approval-steps.md](uc-14-configure-approval-steps.md) | Quản trị hệ thống | Chỉ sửa phiên bản Nháp; mỗi bước chọn Vai trò hoặc Người dùng (ADR 0006); Từ chối theo Loại hồ sơ (PB-16) |
| **UC-15** | Chỉnh sửa hợp đồng | [uc-15-update-contract.md](uc-15-update-contract.md) | Nhân viên Kinh doanh | Chỉ người phụ trách sửa khi Draft hoặc RevisionRequested (CTR-01, PB-17) |
| **UC-16** | Gửi hồ sơ ký điện tử | [uc-16-send-for-electronic-signing.md](uc-16-send-for-electronic-signing.md) | Nhân viên Kinh doanh, Nhân viên Kế toán | Hồ sơ Đã duyệt, chọn người ký, PDF cố định và gửi qua Outbox (PB-18, APR-05, PAY-06) |
| **UC-17** | Ban Giám đốc ký điện tử hồ sơ | [uc-17-director-electronic-signing.md](uc-17-director-electronic-signing.md) | Ban Giám đốc | Đúng người và Lượt ký, xem PDF trước khi ký, nhận kết quả qua callback (PB-19, APR-06) |
| **UC-18** | Hủy / gửi lại phiên ký | [uc-18-cancel-resend-signing-session.md](uc-18-cancel-resend-signing-session.md) | Nhân viên Kinh doanh, Nhân viên Kế toán | Hủy có lý do, đổi người ký và tạo phiên mới liên kết phiên cũ (PB-20, PAY-07) |
| **UC-19** | Hủy hợp đồng | [uc-19-cancel-contract.md](uc-19-cancel-contract.md) | Nhân viên Kinh doanh | Chuyển `Cancelled` (không xóa cứng), bắt buộc lý do, đóng Lượt duyệt nếu đang Chờ duyệt, optimistic locking (CTR-06, PB-21) |
| **UC-20** | Kích hoạt phiên bản quy trình | [uc-20-activate-workflow-version.md](uc-20-activate-workflow-version.md) | Quản trị hệ thống | Kích hoạt bản Nháp, ngừng bản cũ cùng transaction; hồ sơ mới theo bản mới, đang duyệt giữ bản cũ (PB-22) |
| **UC-21** | Tạm ngưng / kích hoạt lại khách hàng | [uc-21-suspend-reactivate-customer.md](uc-21-suspend-reactivate-customer.md) | Nhân viên Kinh doanh | Bắt buộc lý do, KH Tạm ngưng không chọn được khi tạo HĐ, kích hoạt lại dùng hồ sơ cũ (PB-23) |
| **UC-22** | Khóa / Mở khóa tài khoản | [uc-22-lock-unlock-account.md](uc-22-lock-unlock-account.md) | Quản trị hệ thống | Kiểm tra hồ sơ chờ duyệt, chặn khóa Người duyệt hợp lệ cuối cùng, thu hồi phiên |
| **UC-23** | Đặt lại mật khẩu | [uc-23-reset-password.md](uc-23-reset-password.md) | Quản trị hệ thống | Mật khẩu tạm dạng băm hiện một lần (ADR 0011), cờ bắt buộc đổi mật khẩu, thu hồi phiên |
| **UC-24** | Đổi mật khẩu cá nhân | [uc-24-change-password.md](uc-24-change-password.md) | Người dùng nội bộ | Bắt buộc đổi ở lần đăng nhập đầu tiên; mật khẩu không vào Nhật ký thao tác (PB-26) |
| **UC-25** | Tạo phụ lục hợp đồng | [uc-25-create-addendum.md](uc-25-create-addendum.md) | Nhân viên Kinh doanh | Chỉ từ HĐ Đã duyệt/Hiệu lực, mã `[mã HĐ]-PLnn`, Idempotency-Key, HĐ gốc giữ nguyên (CTR-07, PB-27, ADR 0014) |
| **UC-26** | Chỉnh sửa / hủy dự thảo phụ lục | [uc-26-edit-cancel-addendum.md](uc-26-edit-cancel-addendum.md) | Nhân viên Kinh doanh | Sửa khi Nháp/Yêu cầu sửa, optimistic locking, hủy bắt buộc lý do, Từ chối thì tạo bản chỉnh sửa (PB-28) |
| **UC-27** | Kiểm tra phụ lục hợp đồng | [uc-27-review-addendum.md](uc-27-review-addendum.md) | Nhân viên Pháp chế | So sánh song song với Hợp đồng gốc, Đồng ý/Yêu cầu sửa/Từ chối, chốt bước kế tiếp (PB-29, ADR 0006, ADR 0014) |
| **UC-28** | Phê duyệt phụ lục hợp đồng | [uc-28-approve-addendum.md](uc-28-approve-addendum.md) | Ban Giám đốc | Duyệt qua module dùng chung, chuyển `Approved`, Từ chối giữ nguyên HĐ gốc, nhắc tạo Bảng giá mới nếu đổi giá (PB-30, ADR 0014) |
| **UC-29** | Tạo bảng giá | [uc-29-create-pricelist.md](uc-29-create-pricelist.md) | Nhân viên Kinh doanh | Lưu nháp phiên bản 1, kiểm tra PRC-01, PRC-02, PRC-03 |
| **UC-30** | Chỉnh sửa bảng giá | [uc-30-edit-pricelist.md](uc-30-edit-pricelist.md) | Người phụ trách (NVKD) | Kiểm tra chưa lập bảng thanh toán (PRC-05), sửa Rejected/RevisionRequested về Draft |
| **UC-31** | Tạo phiên bản mới bảng giá | [uc-31-create-pricelist-version.md](uc-31-create-pricelist-version.md) | Nhân viên Kinh doanh | Tạo Version mới từ bản Approved/Active, tăng Version + 1, giữ giá cũ cho bảng thanh toán (PB-33, PRC-04) |
| **UC-32** | Phê duyệt bảng giá | [uc-32-approve-pricelist.md](uc-32-approve-pricelist.md) | Ban Giám đốc | Duyệt/Từ chối/Yêu cầu sửa; tác vụ tự động chuyển Active và Superseded bản cũ khi đến ngày hiệu lực (PB-34) |
| **UC-33** | Ghi nhận sản lượng thực tế | [uc-33-record-production-volume.md](uc-33-record-production-volume.md) | Nhân viên Khai thác | Nhập tay & Import Excel theo dòng (Preview → Confirm), kiểm tra HĐ Hiệu lực (ADR 0014) và kỳ chưa khóa, hủy đối soát nếu đang đối soát/đã đồng ý (PB-35) |
| **UC-34** | Điều chỉnh sản lượng (kỳ chưa khóa) | [uc-34-adjust-production-volume.md](uc-34-adjust-production-volume.md) | Nhân viên Khai thác | Chỉ sửa khi kỳ chưa khóa, bắt buộc lý do, lưu số cũ/mới và nhật ký bất biến, hủy đối soát nếu cần (PB-36) |
| **UC-35** | Kiểm tra dữ liệu sản lượng | [uc-35-validate-production-volume.md](uc-35-validate-production-volume.md) | Nhân viên Khai thác | Thuật toán kiểm tra trùng chứng từ, ngoài hạn HĐ/Phụ lục (ADR 0014), dịch vụ ngoài phạm vi, dị thường % kỳ trước (PB-37) |
| **UC-36** | Đối soát sản lượng với khách hàng | [uc-36-reconcile-production-volume.md](uc-36-reconcile-production-volume.md) | Nhân viên Khai thác, Khách hàng | Sinh bản kê PDF/Excel, gửi đối soát qua Cổng khách hàng (ADR 0010), ghi nhận Đồng ý/Báo sai (PB-38, PAY-02) |
| **UC-37** | Khóa kỳ sản lượng | [uc-37-lock-production-period.md](uc-37-lock-production-period.md) | Trưởng phòng Khai thác | Chỉ khóa khi Khách hàng đã Đồng ý; chặn sửa luồng thường và báo Kế toán lập Bảng thanh toán (PB-38, PB-39, PAY-02) |
| **UC-38** | Lập bảng thanh toán | [uc-38-create-payment-sheet.md](uc-38-create-payment-sheet.md) | Nhân viên Kế toán | Động cơ tính tiền từ HĐ Hiệu lực, nhiều Bảng giá theo `OccurrenceDate` và Sản lượng đã khóa/đồng ý; lưu cứng đơn giá/thuế trên từng dòng (PB-40, PAY-01, PAY-02, PAY-03, ADR 0018 đề xuất; UC-50 đóng ngoài hệ thống) |
| **UC-39** | Chỉnh sửa bảng thanh toán | [uc-39-edit-payment-sheet.md](uc-39-edit-payment-sheet.md) | Nhân viên Kế toán | Chỉ sửa khi chưa gửi duyệt / bị yêu cầu sửa, bắt buộc lý do, lưu số cũ/số mới và nhật ký; chặn sửa trực tiếp bản đã duyệt/ký (PB-41, PAY-04, PAY-05) |
| **UC-40** | Đối soát bảng thanh toán với khách hàng | [uc-40-reconcile-payment-sheet.md](uc-40-reconcile-payment-sheet.md) | Nhân viên Kế toán | Xuất PDF/Excel, gửi đối soát và ghi nhận Đồng ý/Báo sai; chặn gửi duyệt nếu tổng tiền âm hoặc thiếu dòng dịch vụ bắt buộc; đối chiếu `PaymentSheet.Status` với mục 5.3 (PB-42, PAY-04) |
| **UC-41** | Phê duyệt bảng thanh toán | [uc-41-approve-payment-sheet.md](uc-41-approve-payment-sheet.md) | Ban Giám đốc | Duyệt qua module dùng chung, đúng người duyệt (APR-01), duyệt đồng thời 409 (APR-02), lý do bắt buộc (APR-03); Đã duyệt đủ điều kiện gửi ký (PB-43, PAY-06, APR-05, ADR 0016) |
| **UC-42** | Phát hành bảng thanh toán | [uc-42-publish-payment-sheet.md](uc-42-publish-payment-sheet.md) | Nhân viên Kế toán | Chỉ phát hành bảng Ký hoàn tất, lưu PDF đã ký và tạo một khoản Công nợ trong cùng transaction, chặn phát hành trùng và bảng có hồ sơ điều chỉnh / hủy đang xử lý (PB-44, PAY-05, PAY-06) |
| **UC-43** | Lập hồ sơ điều chỉnh / hủy bảng thanh toán | [uc-43-create-payment-sheet-adjustment.md](uc-43-create-payment-sheet-adjustment.md) | Nhân viên Kế toán | Chỉ từ bảng Đã duyệt / Ký hoàn tất, một hồ sơ đang xử lý, giữ bảng gốc, giá chép từ bảng gốc, Idempotency-Key; bảng gốc Hết hiệu lực khi hồ sơ Ký hoàn tất (PB-45, PAY-05) |
| **UC-44** | Theo dõi công nợ khách hàng | [uc-44-track-receivables.md](uc-44-track-receivables.md) | Nhân viên Kế toán | Số phải thu, đã thu, còn nợ, hạn thanh toán theo Khách hàng và Bảng thanh toán; khoản Quá hạn tính lúc đọc (PB-46) |
| **UC-45** | Ghi nhận thanh toán của khách hàng | [uc-45-record-customer-payment.md](uc-45-record-customer-payment.md) | Nhân viên Kế toán | Trả một phần nhiều lần, không vượt số còn nợ, khóa dòng Công nợ, Idempotency-Key, cập nhật số còn nợ ngay (PB-47) |
| **UC-46** | Điều chỉnh sản lượng sau khóa kỳ | [uc-46-adjust-locked-production-volume.md](uc-46-adjust-locked-production-volume.md) | Trưởng phòng Khai thác | Quyền đặc biệt sửa kỳ đã khóa, lưu số cũ/lý do, chuyển Chờ đối soát lại và cảnh báo Bảng thanh toán (PB-48, PAY-02, PAY-05) |
| **UC-49** | Gửi khách hàng bảng giá / Xuất file bảng giá | [uc-49-send-pricelist.md](uc-49-send-pricelist.md) | Nhân viên Kinh doanh | Xuất bảng giá hiệu lực ra PDF ghi rõ phiên bản và thời gian áp dụng (PB-50); gửi qua Portal/Email lưu vết |
| **UC-51** | Gửi yêu cầu đăng ký sử dụng dịch vụ | [uc-51-submit-service-registration.md](uc-51-submit-service-registration.md) | Khách hàng / Nhân viên Kinh doanh | Khách hàng gửi yêu cầu trực tuyến, kiểm tra trường bắt buộc, cấp mã tiếp nhận và chuyển NVKD xử lý (PB-52) |
| **UC-52** | Xem hồ sơ chờ khách hàng xử lý | [uc-52-view-customer-pending-documents.md](uc-52-view-customer-pending-documents.md) | Khách hàng | Tổng hợp hồ sơ chờ xác nhận/phản hồi/ký theo `ICurrentCustomer`, phân biệt `customer_portal.not_linked` và danh sách trống (PB-53, ADR 0010) |
| **UC-53** | Xác nhận hồ sơ | [uc-53-confirm-document.md](uc-53-confirm-document.md) | Khách hàng | Xác nhận Hợp đồng, Phụ lục, Sản lượng (`Agreed`) và Bảng thanh toán (`CustomerAgreed`), kiểm tra phiên bản & `Idempotency-Key` (PB-54, PAY-02) |
| **UC-54** | Phản hồi / đề nghị chỉnh sửa hồ sơ | [uc-54-submit-document-feedback.md](uc-54-submit-document-feedback.md) | Khách hàng | Lưu phản hồi riêng trong `customer_requests` (`DocumentFeedback`, mã `YC-YYYY-NNNN`), không sửa trực tiếp hồ sơ đã duyệt/ký (PB-55, PAY-05) |
| **UC-55** | Tra cứu hợp đồng và phụ lục của tôi | [uc-55-view-customer-contracts.md](uc-55-view-customer-contracts.md) | Khách hàng | Tra cứu Hợp đồng và Phụ lục (`IsAddendum`, `ParentContractId`) thuộc Khách hàng, xem/tải tệp được phép xem (PB-56, ADR 0010, ADR 0014) |
| **UC-56** | Gửi đề nghị thay đổi hợp đồng | [uc-56-request-contract-change.md](uc-56-request-contract-change.md) | Khách hàng / Nhân viên Kinh doanh | Lưu Yêu cầu `ContractChange` mã `YC-YYYY-NNNN`, báo Người phụ trách HĐ, HĐ không đổi (PB-57, ADR 0014) |
| **UC-57** | Xem bảng giá đang áp dụng và lịch sử phiên bản | [uc-57-view-customer-pricelists.md](uc-57-view-customer-pricelists.md) | Khách hàng | Tra cứu bảng giá hiệu lực và lịch sử phiên bản trên Cổng khách hàng, cô lập dữ liệu theo `customer_id` (PB-58) |
| **UC-58** | Xem sản lượng dịch vụ theo kỳ | [uc-58-view-customer-production-volumes.md](uc-58-view-customer-production-volumes.md) | Khách hàng | Lọc theo Hợp đồng, Kỳ, Dịch vụ; xem số lượng, ĐVT, trạng thái đối soát/khóa kỳ và chứng từ phạm vi `Customer` theo `ICurrentCustomer` (PB-59, ADR 0010) |
| **UC-59** | Xem bảng thanh toán | [uc-59-view-customer-payment-sheets.md](uc-59-view-customer-payment-sheets.md) | Khách hàng | Xem dòng dịch vụ, đơn giá snapshot (`PAY-03`, ADR 0018), thuế, tổng tiền, trạng thái đối soát/phê duyệt/ký điện tử và tài liệu phạm vi `Customer`; không sửa trực tiếp bảng đã duyệt/ký (PB-60, PAY-05) |
| **UC-60** | Khách hàng ký điện tử hồ sơ | [uc-60-customer-electronic-signing.md](uc-60-customer-electronic-signing.md) | Người ký phía Khách hàng | Xem PDF, xác thực OTP/token và ghi nhận kết quả ký theo đúng phiên bản (PB-61) |
| **UC-61** | Khách hàng từ chối ký / đề nghị gửi lại phiên ký | [uc-61-customer-decline-request-resend.md](uc-61-customer-decline-request-resend.md) | Người ký phía Khách hàng | Lưu lý do, báo người phụ trách và chuyển Bảng thanh toán sang Yêu cầu sửa khi từ chối (PB-62, PAY-07) |
| **PB-13** | Tự động ghi nhật ký hệ thống | [audit-log-interceptor.md](audit-log-interceptor.md) | Hệ thống / Mọi Actor | Bắt vết tự động qua DbContext Interceptor, cùng transaction, bất biến không sửa/xóa (PB-13) |
| **UC-48** | Tra cứu nhật ký hệ thống | [uc-48-search-audit-logs.md](uc-48-search-audit-logs.md) | Quản trị hệ thống | Lọc đa tiêu chí, phân trang, xem chi tiết trước/sau ở chế độ chỉ đọc (PB-49) |
| **UC-62** | Xem công nợ và lịch sử thanh toán | [uc-62-view-receivables.md](uc-62-view-receivables.md) | Khách hàng | Lọc theo thời gian hoặc Bảng thanh toán, kiểm tra quyền xem chứng từ (PB-63) |
| **UC-63** | Đề nghị đối chiếu công nợ / bổ sung chứng từ | [uc-63-reconcile-receivables.md](uc-63-reconcile-receivables.md) | Khách hàng | Chuyển đề nghị đến Kế toán, chống gửi trùng và theo dõi kết quả (PB-64) |
| **Outbox** | Tác vụ nền cho ký điện tử | [signing-outbox-worker.md](signing-outbox-worker.md) | Hệ thống | Gửi sự kiện sau commit, retry có giãn cách, chống xử lý trùng (APR-07) |

## Ràng buộc kỹ thuật chung áp dụng

Sáu ràng buộc kỹ thuật của đề bài (mục 5.5: double submit, race condition khi duyệt, event bị mất, phân quyền theo ngữ cảnh, dữ liệu lịch sử, tích hợp ký điện tử) cùng ADR, task và test đáp ứng từng ràng buộc nằm ở [bảng truy vết yêu cầu, mục 2](../requirements-traceability.md#2-ràng-buộc-kỹ-thuật-đề-bài-mục-55). Sơ đồ nào áp dụng ràng buộc nào thì ghi ngay trong sơ đồ đó.
