# Nghiệm thu TASK-37 — Khách hàng

Nguồn yêu cầu: [TASK-37 #99](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/99), [PB-11 #62](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/62), [PB-23 #65](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/65), UC-11 và UC-21. Kiểm tra ngày 22/11/2026.

## Đối chiếu điều kiện nghiệm thu

- **Sửa mọi thông tin trừ mã Khách hàng**: `CustomerLifecycleTests.Sales_can_edit_all_information_except_identity_and_audit_only_changed_fields` kiểm tra cả Khách hàng Đang hoạt động/Tạm ngưng, tám trường được sửa, giữ mã, trạng thái và thông tin người tạo. API `PUT /api/v1/customers/{id}`.
- **Kiểm tra như tạo mới**: `Update_reuses_create_validation_and_preserves_saved_data`, `Duplicate_tax_code_is_checked_after_normalization_excluding_self`; tạo và sửa cùng dùng `CustomerInputRules`. Bộ `CustomerTests` hiện có tiếp tục xanh.
- **Lưu thông tin cũ/mới**: test sửa ở trên đối chiếu `system_audit_logs.ChangesJson`; `Concurrent_edits_allow_one_winner_and_write_one_audit` kiểm tra chỉ ghi trường đổi; `Normalized_no_op_keeps_version_timestamp_and_audit_unchanged` kiểm tra no-op. `Audit_failure_rolls_back_customer_and_allows_retry` kiểm tra transaction cho cả sửa, tạm ngưng và kích hoạt lại.
- **Tạm ngưng bắt buộc lý do**: `Status_change_requires_reason_and_a_valid_version` kiểm tra cả tạm ngưng và kích hoạt lại; `Suspend_and_reactivate_preserve_identity_contracts_and_previous_suspension_reason` kiểm tra lý do trước/sau, người thao tác, trạng thái và metadata mọi Hợp đồng của Khách hàng.
- **Khách hàng Tạm ngưng không được chọn khi tạo Hợp đồng**: `Suspension_blocks_contract_creation_and_reactivation_restores_customer_selection` kiểm tra API lọc, từ chối tạo khi Tạm ngưng và tạo thành công sau kích hoạt lại. Kiểm tra Gửi duyệt khi Tạm ngưng tiếp tục nằm trong `SubmitContractTests`; CTR-02 không thay đổi.
- **Kích hoạt lại dùng tiếp hồ sơ cũ**: test vòng đời giữ nguyên Id, mã, Mã số thuế, thông tin người tạo và toàn bộ trạng thái Hợp đồng. Lý do tạm ngưng gần nhất vẫn được giữ sau khi kích hoạt lại.
- **Mỗi ô logic backend có test**: 28 ca trong `CustomerLifecycleTests`, gồm thêm phân quyền, không tìm thấy, thiếu version, version cũ, hai yêu cầu sửa/tạm ngưng đồng thời và tranh chấp Mã số thuế.

## Kết quả tự động

- `dotnet restore --locked-mode`, `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test`: đạt; **202 test backend**, không bỏ qua test. Dùng PostgreSQL test riêng qua `ConnectionStrings__Test`.
- `npm ci`, `npm run build` tại `frontend`: đạt.
- Playwright Chrome tại `tests/e2e`: **4/4** kịch bản đạt trên API thật với database riêng `qtkd_task37_e2e`:
  - Tìm/mở, sửa, lỗi nhập liệu giữ form, no-op, hủy tạm ngưng, cảnh báo Hợp đồng Chờ duyệt, tạm ngưng và kích hoạt lại cùng hồ sơ.
  - Đồng nghiệp sửa trước gây xung đột; tải dữ liệu mới; Hủy/Ở lại/Bỏ thông tin khi chỉnh sửa.
  - Lọc Khách hàng Tạm ngưng; đổi sang vai Pháp chế không được sửa.
  - Hồi quy PB-01/03: tạo/trùng Khách hàng, mở đúng hồ sơ cũ; thiếu tệp chặn Gửi duyệt Hợp đồng.

Chạy lại ba kịch bản mới khi backend và frontend đang chạy:

```sh
cd tests/e2e
npm test -- customer-lifecycle.spec.mjs
```

Test tự tạo dữ liệu giả qua API. Mặc định URL frontend là `http://127.0.0.1:3000`; dùng database riêng khi chạy E2E. Test mới không xóa database hoặc sửa trực tiếp SQL.

## Bằng chứng giao diện

- [Danh sách tìm kiếm Khách hàng](customer-list.png)
- [Cảnh báo trước khi tạm ngưng](suspend-warning.png)
- [Kích hoạt lại và giữ lý do tạm ngưng gần nhất](reactivated-customer.png)

## Ranh giới đã chốt

Tìm và mở Khách hàng từ danh sách trên màn hình Khách hàng; hỗ trợ mã, tên, Mã số thuế và trạng thái. Chưa phân trang phía server.

Hợp đồng tiếp tục đọc thông tin Khách hàng hiện tại; lưu riêng thông tin lúc lập Hồ sơ được ghi vào `docs/deferred.md`. Không có migration mới. Không hợp nhất bảng nhật ký của TASK-40, không mở rộng Bảng giá/cổng khách hàng. Tạm ngưng không đổi trạng thái Hợp đồng; CTR-02 vẫn chặn Gửi duyệt Nháp/Yêu cầu sửa.
