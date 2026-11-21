# TASK-30 — Danh mục dịch vụ, đơn vị tính và thuế suất

## Nguồn và phạm vi

- Task: [#92](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/92), Parent: [PB-10 #61](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/61).
- [UC-10](../suc/suc01-16.md), [sequence diagram UC-10](../sequence-diagram/uc-10-manage-service-catalog.md).
- Đối chiếu ban đầu trên `origin/main` tại `97c8589`.
- Thuật ngữ và các quy tắc bổ sung đã chốt trong phiên thiết kế nằm ở [CONTEXT.md](../../CONTEXT.md), mục Danh mục dịch vụ.

## Các quyết định đã chốt với người dùng

- Quản lý ba danh mục riêng: Dịch vụ, Đơn vị tính, Thuế suất. Form Dịch vụ chọn Đơn vị tính và Thuế suất từ hai danh mục dùng chung.
- Thuế suất chưa được Dịch vụ sử dụng được sửa tỷ lệ. Khi đã sử dụng thì khóa tỷ lệ, vẫn sửa được tên và mô tả; tạo mục mới để áp dụng tỷ lệ khác.
- Dịch vụ chưa từng dùng ở bất kỳ Hồ sơ nào được xóa cứng theo UC-10 A3.3. Dịch vụ đã dùng chỉ được Ngừng sử dụng.
- Đơn vị tính được sửa tên khi chưa có Dịch vụ dùng nó phát sinh Bảng giá, sản lượng hoặc Bảng thanh toán. Khi đã phát sinh thì khóa tên, vẫn sửa được mô tả; tạo mục mới để dùng đơn vị khác.
- Đơn vị tính và Thuế suất chỉ có chức năng thêm/sửa trong task này. Không bổ sung ngừng sử dụng cho hai danh mục: chưa có yêu cầu trong PB-10 hoặc UC-10.

Các quy tắc khóa tỷ lệ Thuế suất và tên Đơn vị tính là quyết định bổ sung khi tách danh mục; UC-10 hiện chỉ mô tả sửa giá trị trên Dịch vụ.

## Phương án đã được người dùng xác nhận

- Bổ sung API trong module `Pricing`, dùng `ICurrentUser` và Vai trò `QUAN_TRI` để bảo vệ chức năng quản lý theo actor của UC-10. Dùng cơ chế xác thực hiện có; không triển khai thay PB-07/PB-09.
- Dịch vụ: danh sách, tìm theo từ khóa, lọc nhóm/trạng thái, xem chi tiết, thêm, sửa, Ngừng sử dụng và xóa khi chưa dùng. Nhóm dịch vụ cung cấp danh sách chọn theo bốn nhóm trong UC-10; không thêm chức năng quản lý nhóm.
- Đơn vị tính và Thuế suất: danh sách, thêm, sửa; API kiểm tra các quy tắc khóa đã chốt. Không thêm chức năng xóa hoặc kích hoạt lại ngoài yêu cầu.
- Dịch vụ lưu tham chiếu tới hai danh mục; bảo toàn Đơn vị tính và Thuế suất đã lưu trên hồ sơ cũ. Tỷ lệ trong DB theo khoảng 0..1 và độ chính xác hiện có; UI hiển thị phần trăm.
- Mã Dịch vụ duy nhất; kiểm tra trường bắt buộc, tham chiếu danh mục hợp lệ. Không cho sửa mã hoặc Đơn vị tính nếu đã dùng ở Bảng giá, sản lượng hoặc Bảng thanh toán (UC-10 A3.1).
- Kiểm tra sử dụng từ quan hệ Dịch vụ với Hợp đồng, Bảng giá, sản lượng, Bảng thanh toán trước khi xóa. Không suy luận quan hệ từ nội dung chữ tự do của điều khoản Hợp đồng.
- Ghi Nhật ký thao tác trước/sau trong cùng transaction với thay đổi danh mục, dùng `SystemAuditLog`; không thay đổi nhật ký riêng của Khách hàng.
- Một trang quản lý danh mục theo `DESIGN.md`, chia ba tab; đăng ký qua `routes.jsx`. Hiển thị lỗi theo trường, giữ dữ liệu form khi lỗi, xác nhận trước khi xóa/ngừng.
- Một migration ở cuối khi schema ổn định; chuyển các giá trị Đơn vị tính và thuế hiện có thành mục danh mục tương ứng, giữ dữ liệu nghiệp vụ đã lưu.

## Đối chiếu nghiệm thu và kiểm thử

- Thêm/sửa Dịch vụ, Đơn vị tính, Thuế suất: kiểm thử tích hợp PostgreSQL cho từng loại, dữ liệu hợp lệ và lỗi; kiểm tra tính bền vững sau khi đọc lại.
- Dịch vụ đã dùng chỉ Ngừng sử dụng, không xóa: kiểm thử cho từng loại quan hệ nghiệp vụ; dịch vụ chưa dùng xóa được; Ngừng sử dụng giữ hồ sơ cũ.
- Mã Dịch vụ không trùng; khóa mã/Đơn vị tính khi đã dùng; khóa tỷ lệ Thuế suất và tên Đơn vị tính theo các quyết định trên: kiểm thử API, gồm yêu cầu gửi thẳng vượt qua khóa trên UI.
- Phân quyền và nhật ký: kiểm thử truy cập không hợp lệ, nội dung trước/sau và tính nguyên tử khi thao tác lỗi.
- Kiểm tra UI ba tab, form, tìm kiếm/lọc, thông báo lỗi và các hành động xóa/ngừng theo quyền và trạng thái.
- Chạy toàn bộ lệnh trong README, mục Kiểm tra trước khi mở PR; rebase main, commit, push và mở Draft PR theo template, có `Closes #92`.

## Ranh giới tích hợp

`Contract.ServiceTerms` hiện là nội dung chữ tự do; việc chuyển form Hợp đồng sang chọn Dịch vụ đang nằm trong `docs/deferred.md`. Task này bảo vệ các quan hệ Dịch vụ đã có trong DB, không tự chuyển nội dung chữ tự do thành quan hệ và không xây dựng thay các luồng lập Hợp đồng/Bảng giá/sản lượng/thanh toán.

## Mã và test đối chiếu

- Thêm/sửa ba danh mục: `Pricing/ServicesController.cs`, `Pricing/CatalogsController.cs`; `CatalogTests.Create_update_read_and_filter_services_and_write_before_after_audits`, `Unused_unit_and_tax_can_be_edited_but_tax_remains_locked_after_service_deletion`.
- Dịch vụ đã dùng không xóa: `CatalogOperations.UsedServiceIds`, khóa ngoại `Restrict`; test `Each_usage_blocks_deletion_and_deactivation_preserves_existing_documents` chạy với bốn loại quan hệ. Ngừng sử dụng giữ nguyên các dòng nghiệp vụ và API hỗ trợ lọc `status=Active` cho danh sách chọn hồ sơ mới.
- Khóa mã/Đơn vị tính của Dịch vụ và tên Đơn vị tính dùng chung: `Operational_usage_locks_service_identity_and_shared_unit_name_but_allows_metadata` chạy với Bảng giá, sản lượng, Bảng thanh toán.
- Khóa tỷ lệ Thuế suất đã dùng, giữ khóa sau khi xóa dịch vụ: `Unused_unit_and_tax_can_be_edited_but_tax_remains_locked_after_service_deletion`.
- Mã trùng và gửi đồng thời: `Unknown_references_and_duplicate_codes_are_rejected_and_concurrent_creation_has_one_winner`.
- Phân quyền: `Management_requires_admin_for_every_catalog`; nhật ký cùng transaction: `Audit_failure_rolls_back_service_and_tax_usage_mark_and_clean_retry_succeeds`.
- Chuyển dữ liệu cũ, rollback và áp lại migration: `CatalogMigrationTests.Upgrade_downgrade_and_reapply_preserve_legacy_units_tax_rates_and_service_ids`.
- Giao diện: `tests/e2e/specs/service-catalog.spec.mjs`; ảnh và hướng dẫn chạy tại [kiểm thử Task-30](../testing/task-30/README.md).
