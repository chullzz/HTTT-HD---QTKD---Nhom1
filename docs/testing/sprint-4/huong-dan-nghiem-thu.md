# Hướng dẫn nghiệm thu Sprint 4: Sản lượng, Bảng thanh toán, Công nợ

Kịch bản nghiệm thu cho PB-35 đến PB-48, PB-59, PB-60, PB-63, PB-64, viết ở [TASK-99 (#294)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/294). [TASK-100 (#295)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/295) dùng file này để chạy và ghi kết quả.

Nội dung nghiệp vụ không chép lại ở đây. Mỗi kịch bản dẫn link tới UC, sequence diagram và dòng tương ứng trong [bảng truy vết](../../requirements-traceability.md). Các cột dùng đúng quy ước của [Sprint 3](../sprint-3/huong-dan-nghiem-thu.md#cách-viết-kịch-bản).

## Quy ước chung

- **Chờ TASK-xx**: chức năng chưa có trên `main` khi viết file này. Kịch bản viết theo UC và sequence, chạy được khi task đó đã merge; khi đó đối chiếu lại endpoint và thông báo lỗi với code. Kịch bản không ghi "Chờ" chạy được ngay.
- **Database**: kịch bản đổi trạng thái dữ liệu chạy trên database vừa tạo lại (README, mục "Bộ dữ liệu nghiệp vụ mẫu"). Kịch bản nối tiếp nhau ghi rõ ở cột Điều kiện trước.
- **Ngày trong seed** tính theo ngày nạp dữ liệu (`D`): kỳ T-2 kết thúc `D-61`, kỳ T-1 từ `D-60` đến `D-31`, kỳ T0 từ `D-30` đến `D`.
- **Tài khoản nội bộ** (mật khẩu `Admin@123`): `minhhoang` (Nhân viên Khai thác), `quanghuy` (Trưởng phòng Khai thác), `thuhuong` (Nhân viên Kế toán), `baongoc` (Trưởng phòng Kế toán), `duchung` (Giám đốc), `admin` (Quản trị hệ thống), `minhanh` (Nhân viên Kinh doanh, dùng cho ca âm phân quyền).
- **Tài khoản Cổng khách hàng** (mật khẩu `Khachhang@123`): `portal@tancang-demo.vn`, `portal@haian-demo.vn`, `portal@gemadept-demo.vn`, `portal@sotrans-demo.vn`.
- **Hợp đồng**: `HD-2025-0006` Tân Cảng, `HD-2025-0009` Hải An, `HD-2025-0010` Gemadept, `HD-2025-0011` Sotrans đang Hiệu lực; `HD-2025-0007` Hết hạn; `HD-2025-0008` Đã hủy.
- Seed có vài điểm trái quy tắc nghiệp vụ, đã ghi ở [deferred.md](../../deferred.md), mục Sản lượng và Bảng thanh toán. Không ghi các điểm đó thành lỗi mới khi chạy kịch bản.

## KB-SL: Sản lượng

PB-35 (#158), PB-36 (#159), PB-37 (#237), PB-38 (#160), PB-39 (#161), PB-48 (#246). Rule PAY-02, mục 4.5, mục 5.5 "Double submit".

Tài liệu: [UC-33 đến UC-37, UC-46](../../suc/suc33-48.md); sequence [UC-33](../../sequence-diagram/uc-33-record-production-volume.md), [UC-34](../../sequence-diagram/uc-34-adjust-production-volume.md), [UC-35](../../sequence-diagram/uc-35-validate-production-volume.md), [UC-36](../../sequence-diagram/uc-36-reconcile-production-volume.md), [UC-37](../../sequence-diagram/uc-37-lock-production-period.md), [UC-46](../../sequence-diagram/uc-46-adjust-locked-production-volume.md); [ADR 0013](../../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0014](../../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md).

Dữ liệu dùng chung:

- Màn hình: **Ghi nhận sản lượng** (`/san-luong`), **Đối soát và khóa kỳ** (`/doi-soat-san-luong`), **Nhật ký hệ thống** (`/nhat-ky-he-thong`).
- Kỳ T-2 và T-1 đã khóa, khách hàng đã đồng ý. Kỳ T0 chưa khóa: Hải An đang Báo sai, ba khách hàng còn lại Chờ đối soát.
- Số lượng: ghi nhận mới phải lớn hơn 0; điều chỉnh (KB-SL-04, KB-SL-09) cho phép bằng 0, chặn số âm.

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |
| KB-SL-01 | PB-35: nhập được hợp đồng, kỳ, dịch vụ, số lượng, chứng từ | 4.5, 5.5 Double submit | `minhhoang` | Kỳ T0 của `HD-2025-0006` chưa khóa | 1) Mở Ghi nhận sản lượng, chọn `HD-2025-0006`, nhập từ ngày, đến ngày của kỳ T0 → Kiểm tra kỳ. 2) Ở tab Nhập tay, chọn `DV-BX-01`, nhập ngày phát sinh trong kỳ, số lượng, số và ngày chứng từ, đính kèm một tệp PDF. 3) Lưu. ([UC-33](../../suc/suc33-48.md) luồng chính) | Dòng mới hiện trong danh sách của kỳ, đơn vị tính lấy từ danh mục Dịch vụ, có nhật ký. Test: `Records_volume_for_active_contract_period_service_quantity_and_document`, `Records_a_voucher_attachment_with_the_volume` | Số lượng 0 hoặc âm: 400 (`Rejects_a_quantity_that_is_not_a_positive_number`). Gửi lại cùng `Idempotency-Key`: trả kết quả cũ, không thêm dòng; cùng khóa khác nội dung: 409. `minhanh` không có quyền ghi: 403 |
| KB-SL-02 | PB-35: nhập được từ file Excel | 4.5 | `minhhoang` | Như KB-SL-01 | 1) Chọn tab nhập Excel → Tải tệp mẫu. 2) Điền 3 dòng hợp lệ và 1 dòng có số lượng âm → Kiểm tra tệp. 3) Xem kết quả từng dòng. 4) Xác nhận lưu 3 dòng hợp lệ. ([UC-33](../../suc/suc33-48.md)) | Bước 3 chỉ ra số dòng Excel bị lỗi và lý do, chưa lưu gì. Bước 4 chỉ lưu 3 dòng hợp lệ. Test: `Preview_saves_nothing`, `Confirm_saves_only_the_valid_rows` | Tệp không phải `.xlsx`, thiếu cột bắt buộc hoặc không có dòng hợp lệ: báo lỗi, không lưu. Kỳ bị khóa giữa lúc xem trước và xác nhận: bị chặn (`Confirm_is_rejected_when_the_period_has_been_locked_since_the_preview`) |
| KB-SL-03 | PB-35: chỉ nhập cho hợp đồng đang hiệu lực trong kỳ | PAY-01, 4.5 | `minhhoang` | Seed `HD-2025-0007` Hết hạn, `HD-2025-0008` Đã hủy | 1) Mở ô chọn Hợp đồng. 2) Gọi thẳng API ghi sản lượng cho `HD-2025-0007` và `HD-2025-0008`. 3) Với `HD-2025-0006`, nhập kỳ nằm trước ngày hiệu lực. ([UC-33](../../suc/suc33-48.md) A4a) | Bước 1 chỉ liệt kê Hợp đồng gốc đang Hiệu lực. Test: `Lookups_list_only_active_root_contracts` | **Ca âm bắt buộc, hợp đồng không hiệu lực:** bước 2 trả 400 `ContractNotActiveInPeriod`; bước 3 bị từ chối. Kỳ chồng lấn kỳ đã có: 409 `PeriodOverlap`. Test: `Rejects_a_contract_that_is_not_active`, `Rejects_a_period_that_does_not_overlap_the_contract_term` |
| KB-SL-04 | PB-36: chỉ sửa được khi kỳ chưa khóa; bắt buộc ghi lý do; lưu lại số cũ và số mới; PB-39: khóa xong thì không sửa được sản lượng của kỳ | 4.5 | `minhhoang`; `admin` xem nhật ký | Có một dòng Sản lượng trong kỳ T0 của `HD-2025-0006`. **Chờ TASK-84 (#193)** | 1) Tìm dòng Sản lượng, chọn Điều chỉnh. 2) Đổi số lượng, để trống lý do → Lưu. 3) Nhập lý do → Lưu. 4) Điều chỉnh lần nữa về 0 kèm lý do. 5) `admin` mở Nhật ký hệ thống. ([UC-34](../../suc/suc33-48.md), [sequence UC-34](../../sequence-diagram/uc-34-adjust-production-volume.md)) | Bước 3–4 lưu được, dòng vẫn còn trong kỳ. Bước 5 thấy số cũ, số mới, lý do và người sửa. Nếu bản kê đã gửi hoặc đã được đồng ý, đối soát chuyển Chờ đối soát lại (A8) | Bước 2 trả 400 vì thiếu lý do. Số lượng âm hoặc không đổi gì: 400. Sửa dòng của kỳ T-1 đã khóa: 409, hướng dẫn dùng điều chỉnh sau khóa kỳ. Dữ liệu vừa bị người khác sửa: 409 |
| KB-SL-05 | PB-37: cảnh báo khi trùng chứng từ, ngày ngoài thời hạn hợp đồng, dịch vụ không có trong hợp đồng hoặc số lượng bất thường | 4.5 | `minhhoang` | Kỳ T0 của `HD-2025-0006` | 1) Ghi một dòng dùng lại số chứng từ `BL-TC-2025-0301`. 2) Ghi một dòng `DV-LK-03` (không thuộc phạm vi Hợp đồng). 3) Ghi một dòng `DV-BX-01` có số lượng gấp nhiều lần kỳ trước. 4) Chạy kiểm tra dữ liệu của kỳ. 5) Xác nhận đã xem xét một cảnh báo kèm ghi chú. ([UC-35](../../suc/suc33-48.md)) | Bước 4 có cảnh báo Trùng số chứng từ, Dịch vụ ngoài phạm vi và Số lượng bất thường (lệch quá 50% so với kỳ trước), gắn đúng dòng. Bước 5 lưu ghi chú và người xác nhận. Ngày ngoài thời hạn Hợp đồng bị chặn ngay khi nhập nên không dựng được trên giao diện; loại cảnh báo này kiểm bằng test `Detects_occurrence_date_outside_contract_term_and_applies_active_addenda_per_adr_0014` | Xác nhận cảnh báo không có ghi chú: 400. Xác nhận cảnh báo của kỳ đã khóa: 409. Test: `Acknowledge_warning_requires_note_persists_across_revalidation_blocks_locked_period_and_enforces_permissions` |
| KB-SL-06 | PB-38: xuất được bảng kê theo khách hàng và kỳ; ghi được khách hàng đồng ý hoặc báo sai | 4.5 | `minhhoang` | Kỳ T0 của `HD-2025-0010` (Gemadept), Chờ đối soát | 1) Mở Đối soát và khóa kỳ, lọc theo Gemadept, chọn kỳ T0. 2) Xuất bảng kê PDF rồi Excel. 3) Phát hành & Gửi đối soát. 4) Lưu ý kiến khách hàng: Báo sai kèm nội dung. 5) Phát hành lại, lưu ý kiến Đồng ý kèm tệp xác nhận. ([UC-36](../../suc/suc33-48.md) A5b) | Hai tệp đúng khách hàng, kỳ và tổng số lượng từng Dịch vụ. Bước 4 chuyển Báo sai, bước 5 chuyển Đã đồng ý; lịch sử đối soát giữ cả hai lần. Test: `Filters_periods_by_customer_and_exports_pdf_and_excel_statements_with_audit_logs`, `Manual_reconciliation_records_customer_disputed_and_agreed_with_evidence_and_notifies_manager` | Báo sai không có nội dung: 400. Xuất bảng kê của kỳ chưa có sản lượng hoặc bằng tài khoản không có quyền đối soát: bị chặn (`Rejects_exporting_empty_period_and_forbids_users_without_reconcile_permission`) |
| KB-SL-07 | PB-38: ghi được khách hàng đồng ý hoặc báo sai (khách hàng tự phản hồi trên Cổng khách hàng) | 4.5 | `minhhoang`; `portal@tancang-demo.vn` | Kỳ T0 của `HD-2025-0006`, chưa gửi đối soát | 1) `minhhoang` Phát hành & Gửi đối soát. 2) Khách hàng mở Hồ sơ chờ xử lý, xem bản kê, chọn Báo sai kèm nội dung. 3) `minhhoang` phát hành lại bản kê. 4) Khách hàng chọn Đồng ý trên bản mới. ([UC-36](../../suc/suc33-48.md) bước 5–7, [UC-53, UC-54](../../suc/suc49-66.md)) | Bước 2 chuyển Báo sai, Nhân viên Khai thác thấy nội dung. Bước 4 chuyển Đã đồng ý, kỳ đủ điều kiện khóa. Test: `Customer_portal_reconciliation_handles_dispute_version_invalidation_and_confirmation` | Phản hồi trên bản kê cũ: 409 `customer_portal.version_mismatch`. Báo sai không có nội dung: 400 |
| KB-SL-08 | PB-38: kỳ chỉ khóa được khi khách hàng đã đồng ý; PB-39: khóa xong thì không sửa được sản lượng của kỳ; Kế toán nhận được thông báo | PAY-02, 4.5 | `quanghuy`; `minhhoang` | Kỳ T0 của `HD-2025-0010` đã Đồng ý (sau KB-SL-06) | 1) `quanghuy` mở kỳ T0 của Gemadept, chọn khóa kỳ → Xác nhận khóa kỳ. 2) `minhhoang` thử ghi thêm và nhập Excel vào kỳ này. 3) Kiểm tra `notifications` của Nhân viên Kế toán và Nhật ký hệ thống. ([UC-37](../../suc/suc33-48.md)) | Kỳ chuyển Đã khóa, có người và thời điểm khóa. Bước 3 có thông báo cho Kế toán và nhật ký. Test: `Locking_a_period_notifies_accountants_and_records_audit_and_outbox_events` | **Ca âm bắt buộc:** khóa kỳ T0 của Hải An (đang Báo sai) trả 409 (`Rejects_locking_a_period_when_customer_has_not_agreed`). Bước 2 trả 409 `PeriodLocked`. `minhhoang` khóa kỳ: 403. Khóa lần hai: 409 |
| KB-SL-09 | PB-48: chỉ người có quyền đặc biệt sửa được; bắt buộc ghi lý do; cảnh báo nếu kỳ đã dùng để lập bảng thanh toán | PAY-02, PAY-05 | `quanghuy`; `minhhoang` | Kỳ T-2 của `HD-2025-0010` (chưa có Bảng thanh toán) và kỳ T-1 của `HD-2025-0006` (đã có `TT-2025-0002`), đều đã khóa. **Chờ TASK-87 (#284)** | 1) `quanghuy` chọn một dòng của kỳ T-2 Gemadept, nhập số mới và lý do → Lưu. 2) Chọn một dòng của kỳ T-1 Tân Cảng, nhập số mới và lý do → Lưu. 3) Đọc cảnh báo, chọn dừng. 4) Làm lại, chọn tiếp tục. ([UC-46](../../suc/suc33-48.md), [sequence UC-46](../../sequence-diagram/uc-46-adjust-locked-production-volume.md)) | Bước 1 lưu số cũ, số mới, lý do; kỳ vẫn khóa, đối soát chuyển Chờ đối soát lại. Bước 2 hiện cảnh báo kèm mã và trạng thái Bảng thanh toán bị ảnh hưởng (409 khi chưa xác nhận). Bước 3 không đổi dữ liệu. Bước 4 lưu được, `TT-2025-0002` giữ nguyên | **Ca âm bắt buộc, sửa kỳ đã khóa:** `minhhoang` sửa trả 403. Thiếu lý do hoặc số lượng âm: 400. Lập Bảng thanh toán cho kỳ T-2 Gemadept ngay sau bước 1, khi khách hàng chưa đồng ý lại: bị chặn 400 |

## KB-TT: Bảng thanh toán

PB-40 (#238), PB-41 (#239), PB-42 (#240), PB-43 (#241), PB-44 (#242), PB-45 (#243). Rule PAY-01 đến PAY-07, APR-03, APR-05, mục 4.6.

Tài liệu: [UC-38 đến UC-43](../../suc/suc33-48.md); sequence [UC-38](../../sequence-diagram/uc-38-create-payment-sheet.md), [UC-39](../../sequence-diagram/uc-39-edit-payment-sheet.md), [UC-40](../../sequence-diagram/uc-40-reconcile-payment-sheet.md), [UC-41](../../sequence-diagram/uc-41-approve-payment-sheet.md), [UC-42](../../sequence-diagram/uc-42-publish-payment-sheet.md), [UC-43](../../sequence-diagram/uc-43-create-payment-sheet-adjustment.md); [ADR 0004](../../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0005](../../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0018](../../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md).

Dữ liệu dùng chung:

- Màn hình: **Bảng thanh toán** (`/bang-thanh-toan`), **Hồ sơ chờ duyệt** (`/ho-so-cho-duyet`).
- Kỳ duy nhất lập được bảng ngay là T-2 của Gemadept (`HD-2025-0010`). Mọi kỳ seed khác đã có bảng.

  | Bảng | Khách hàng, kỳ | Trạng thái | Người lập |
  | --- | --- | --- | --- |
  | `TT-2025-0001` đến `0007` | Nhiều khách hàng | Đã phát hành | `thuhuong`, `baongoc` |
  | `TT-2025-0008` | Gemadept, T0 | Chờ duyệt ở bước Ban Giám đốc | `thuhuong` |
  | `TT-2025-0009` | Hải An, T0 | Khách hàng báo sai, thiếu hai Dịch vụ của kỳ | `baongoc` |
  | `TT-2025-0010` | Sotrans, T0 | Nháp | `baongoc` |
  | `TT-2025-0011` | Sotrans, T-2 | Khách hàng đồng ý | `baongoc` |

- Seed chưa có bảng Đã duyệt hay Ký hoàn tất. KB-TT-08, 10, 11, 12 đi tiếp từ `TT-2025-0011`; mỗi nhánh ký thành công hoặc thất bại cần một database mới.
- Kết quả ký tạo bằng mock webhook Development, cách dùng ở [KB-KY của Sprint 3](../sprint-3/huong-dan-nghiem-thu.md#kb-ky-ký-điện-tử-outbox-khách-hàng-ký). Thứ tự ký: Ban Giám đốc, sau đó Khách hàng.

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |
| KB-TT-01 | PB-40: mỗi dòng có dịch vụ, đơn giá, số lượng, thành tiền; tính thuế và tổng tiền | PAY-01, PAY-02, 4.6 | `thuhuong` | Kỳ T-2 của `HD-2025-0010` đã khóa, khách hàng đã đồng ý, chưa có bảng | 1) Mở Bảng thanh toán → Lập bảng thanh toán. 2) Chọn Gemadept, `HD-2025-0010`, kỳ T-2. 3) Xem bản tính trước → Lưu. ([UC-38](../../suc/suc33-48.md) luồng chính) | Bốn dòng: 30 × 2.100.000; 150 × 420.000; 16 × 3.600.000; 150 × 120.000. Cộng 201.600.000, thuế 17.280.000, tổng 218.880.000 đồng. Bảng ở trạng thái Nháp. Test: `Preview_and_create_payment_sheet_calculates_lines_taxes_totals_and_snapshots_prices` | Lập lại cho cùng kỳ: 409 kèm bảng hiện có. Cùng `Idempotency-Key` khác nội dung: 409. `minhanh` lập bảng: 403 |
| KB-TT-02 | PB-40: chỉ lập khi hợp đồng còn hiệu lực, có bảng giá phù hợp và sản lượng đã khóa kỳ; PB-39: chỉ kỳ đã khóa mới dùng để lập bảng thanh toán | PAY-01, PAY-02 | `minhhoang`; `thuhuong` | `minhhoang` ghi một dòng Sản lượng cho `HD-2025-0006` vào kỳ mới từ `D-110` đến `D-91`, không khóa | 1) `thuhuong` lập bảng cho kỳ vừa tạo. 2) Gọi API lập bảng cho `HD-2025-0007` và `HD-2025-0008`. 3) Lập bảng cho kỳ có Dịch vụ không có đơn giá (kiểm bằng test). ([UC-38](../../suc/suc33-48.md) A2a–A2c) | Không tạo Bảng thanh toán nào. Thông báo nêu đúng điều kiện chưa đạt | **Ca âm bắt buộc:** kỳ chưa khóa 400 (`Rejects_unlocked_or_not_agreed_period`); hợp đồng không hiệu lực 400 (`Rejects_non_active_contract`); thiếu đơn giá 400, nêu Dịch vụ và ngày thiếu (`Rejects_missing_price_list_for_service_or_date_with_details`) |
| KB-TT-03 | PB-40: lưu lại đơn giá lúc tính | PAY-03, [ADR 0018](../../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md) | `thuhuong` | Bảng Gemadept vừa lập ở KB-TT-01 | 1) Ghi lại đơn giá các dòng. 2) Sửa đơn giá của `BG-2025-0004` trực tiếp trong database (Bảng giá mới chồng thời gian bị chặn theo PRC-03 nên không dựng được trên giao diện). 3) Mở lại Bảng thanh toán. ([UC-38](../../suc/suc33-48.md) bước 8) | Đơn giá, thuế suất và tổng tiền không đổi. Khi giá đổi giữa kỳ, sản lượng tách dòng theo ngày phát sinh. Test: `Mid_period_price_list_change_and_multiple_price_lists_split_lines_by_occurrence_date` | Bảng thanh toán đã lập tự tính lại theo giá mới: không được xảy ra |
| KB-TT-04 | PB-41: chỉ sửa được khi chưa gửi duyệt hoặc bị yêu cầu sửa; bắt buộc ghi lý do; lưu lại số cũ và số mới | 4.6 | `baongoc`; `admin` xem nhật ký | `TT-2025-0010` Nháp. **Chờ TASK-90 (#285)** | 1) `baongoc` mở `TT-2025-0010` → Chỉnh sửa. 2) Sửa số lượng một dòng, để trống lý do → Lưu. 3) Nhập lý do → Lưu. 4) `admin` mở Nhật ký hệ thống. 5) Làm lại với bảng đang Yêu cầu sửa (sau KB-TT-09). ([UC-39](../../suc/suc33-48.md), [sequence UC-39](../../sequence-diagram/uc-39-edit-payment-sheet.md)) | Thành tiền, thuế và tổng tính lại đúng; bảng ở Nháp. Nhật ký có số cũ, số mới, lý do | Bước 2 trả 400. Người không lập bảng (`thuhuong`) sửa: 403. Hai người cùng sửa: người lưu sau nhận 409 |
| KB-TT-05 | PB-41: chỉ sửa được khi chưa gửi duyệt hoặc bị yêu cầu sửa; PB-42: tổng tiền âm thì không gửi duyệt được; PB-45: bảng đã duyệt hoặc đã ký thì không sửa trực tiếp được | PAY-04, PAY-05 | `thuhuong`; `baongoc` | `TT-2025-0008` Chờ duyệt; `TT-2025-0011` đã duyệt (sau KB-TT-08); `TT-2025-0010` Nháp. **Chờ TASK-90 (#285)** | 1) Mở từng bảng đã gửi duyệt, đã duyệt, đã phát hành và tìm nút Chỉnh sửa. 2) Gọi thẳng `PUT /api/v1/payment-sheets/{id}` cho các bảng đó. 3) Với `TT-2025-0010`, nhập số lượng hoặc đơn giá âm để tổng tiền âm. ([UC-39](../../suc/suc33-48.md) A4, A7b) | Bước 1 không có nút Chỉnh sửa; bảng đã duyệt hoặc Ký hoàn tất được hướng dẫn lập hồ sơ điều chỉnh | **Ca âm bắt buộc:** bước 2 trả 409, dữ liệu giữ nguyên. Bước 3 trả 400, không lưu tổng âm |
| KB-TT-06 | PB-42: xuất được bảng thanh toán ra PDF hoặc Excel; ghi được khách hàng đồng ý hoặc báo sai | 4.6 | `thuhuong`; `portal@gemadept-demo.vn` | Bảng Gemadept Nháp lập ở KB-TT-01. **Chờ TASK-90 (#285)** | 1) Xuất PDF rồi Excel. 2) Gửi đối soát. 3) Khách hàng mở Hồ sơ chờ xử lý, chọn Báo sai kèm nội dung. 4) `thuhuong` sửa bảng (KB-TT-04), gửi đối soát lại. 5) Ghi nhận thủ công khách hàng Đồng ý kèm tệp xác nhận. ([UC-40](../../suc/suc33-48.md), [sequence UC-40](../../sequence-diagram/uc-40-reconcile-payment-sheet.md)) | Hai tệp khớp số liệu trên màn hình. Trạng thái lần lượt: Chờ khách hàng, Khách hàng báo sai, Nháp, Chờ khách hàng, Khách hàng đồng ý | Báo sai không có nội dung: 400. Gửi đối soát bảng đã duyệt: 409. Người không lập bảng gửi đối soát: 403. Gửi duyệt khi khách hàng chưa đồng ý: 409 (đã có trên `main`, test `Submit_is_blocked_unless_customer_agreed`) |
| KB-TT-07 | PB-42: tổng tiền âm hoặc thiếu dịch vụ bắt buộc thì không gửi duyệt được | PAY-04 | `baongoc` | `TT-2025-0009` thiếu hai Dịch vụ có sản lượng trong kỳ. `TT-2025-0011` đang Khách hàng đồng ý, xóa một dòng trực tiếp trong database để tạo trường hợp thiếu Dịch vụ. **Chờ TASK-90 (#285)** | 1) Gửi đối soát `TT-2025-0009`. 2) Gửi duyệt `TT-2025-0011` đã bị xóa một dòng. 3) Thử lưu tổng tiền âm trực tiếp vào database. ([UC-40](../../suc/suc33-48.md), [sequence UC-40](../../sequence-diagram/uc-40-reconcile-payment-sheet.md)) | Trạng thái hai bảng không đổi, không tạo Lượt duyệt. Bảng hủy không có dòng và tổng 0 được miễn kiểm tra Dịch vụ bắt buộc | **Ca âm bắt buộc:** bước 1 và 2 trả 400, nêu tên Dịch vụ còn thiếu. Bước 3 bị ràng buộc database chặn. Dòng có số lượng 0 đã đủ hay chưa: chờ nhóm chốt, xem [deferred.md](../../deferred.md) |
| KB-TT-08 | PB-43: duyệt thì bảng chuyển sang Đã duyệt và gửi ký được | PAY-06, APR-01, APR-02, APR-05 | `baongoc`; `duchung` | `TT-2025-0011` Khách hàng đồng ý | 1) `baongoc` mở `TT-2025-0011` → Gửi duyệt. 2) `duchung` mở Hồ sơ chờ duyệt, xem các dòng, thuế, tổng và lịch sử đối soát → Đồng ý. 3) `baongoc` chọn Gửi ký điện tử, xác nhận người ký. ([UC-41](../../suc/suc33-48.md), [UC-16](../../suc/suc01-16.md)) | Bước 1 chuyển Chờ duyệt. Bước 2 chuyển Đã duyệt, người lập có thông báo. Bước 3 tạo đúng một Phiên ký, bảng chuyển Đang ký. Test: `Approve_moves_sheet_to_approved_and_a_finished_step_cannot_be_decided_again`, `Send_creates_session_and_moves_sheet_to_signing_and_replay_returns_the_same_session` | `thuhuong` gửi duyệt bảng của `baongoc`: 403. Người không được giao bước duyệt: 403. Duyệt lại: 409. Gửi ký `TT-2025-0010` chưa duyệt: 409 (`Unapproved_sheet_cannot_be_sent_for_signing`) |
| KB-TT-09 | PB-43: Từ chối hoặc Yêu cầu sửa phải có lý do | APR-03, [ADR 0004](../../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md) | `duchung`; `thuhuong` | `TT-2025-0008` Chờ duyệt. Hai nhánh, mỗi nhánh một database mới | 1) `duchung` mở `TT-2025-0008`, chọn Yêu cầu sửa, để trống lý do. 2a) Nhập lý do → Xác nhận. 2b) Nhánh khác: Từ chối kèm lý do. 3) `thuhuong` mở lại bảng. ([UC-41](../../suc/suc33-48.md) A5a–A5c) | 2a: bảng về Yêu cầu sửa, người lập thấy lý do. 2b: bảng Từ chối, là trạng thái kết thúc. Test: `Revision_request_returns_sheet_to_accountant_with_the_reason`, `Rejected_sheet_is_final_and_cannot_be_submitted_again` | Bước 1 trả 400; lý do quá 1000 ký tự: 400 (`Reject_and_revision_require_a_reason_of_at_most_1000_characters`). Gửi duyệt lại bảng bị Từ chối: bị chặn |
| KB-TT-10 | PB-44: chỉ phát hành được bảng đã ký xong (nhánh ký không thành công) | PAY-07 | `baongoc`; `duchung`; `portal@sotrans-demo.vn` | `TT-2025-0011` Đang ký (sau KB-TT-08) | 1) Tạo kết quả ký `Failed` cho lượt Ban Giám đốc; hoặc nhánh khác: Ban Giám đốc ký, Khách hàng từ chối ký kèm lý do. 2) `baongoc` mở lại bảng. 3) Thử Gửi lại phiên ký cũ. ([UC-18](../../suc/suc17-32.md), [UC-61](../../suc/suc49-66.md)) | Bảng chuyển Yêu cầu sửa kèm lý do, phải sửa, đối soát và duyệt lại từ đầu. Không có Công nợ mới | **Ca âm bắt buộc, ký thất bại:** bước 3 trả 409 `esign.resend.payment_sheet_revision_requested`. Test cho nhánh hết lượt gửi: `Exhausted_dispatch_returns_the_sheet_for_revision` |
| KB-TT-11 | PB-44: chỉ phát hành được bảng đã ký xong; lưu bản PDF đã ký; tạo khoản công nợ tương ứng | PAY-06 | `baongoc` | `TT-2025-0011` Ký hoàn tất: sau KB-TT-08, tạo kết quả `Signed` cho lượt Ban Giám đốc rồi lượt Khách hàng. **Chờ TASK-92 (#287)** | 1) Mở `TT-2025-0011`, xem kết quả ký → Phát hành. 2) Nhập hạn thanh toán → Xác nhận. 3) Tải bản PDF đã ký. 4) Mở danh sách Công nợ. ([UC-42](../../suc/suc33-48.md), [sequence UC-42](../../sequence-diagram/uc-42-publish-payment-sheet.md)) | Bảng chuyển Đã phát hành. PDF tải được là văn bản hai bên đã ký. Có đúng một Công nợ, số phải thu bằng tổng tiền của bảng, đúng hạn đã nhập | **Ca âm bắt buộc:** phát hành bảng Đã duyệt hoặc Đang ký: 409, nêu trạng thái hiện tại. Phát hành lần hai hoặc bấm hai lần: 409, không tạo thêm Công nợ. Thiếu hạn hoặc hạn trước hôm nay (giờ Việt Nam): 400. Người không lập bảng: 403 |
| KB-TT-12 | PB-45: bảng đã duyệt hoặc đã ký thì không sửa trực tiếp được; hồ sơ điều chỉnh gắn với bảng gốc và cũng phải duyệt, ký; bảng gốc vẫn được giữ lại | PAY-03, PAY-05 | `baongoc`; `duchung` | `TT-2025-0011` Đã duyệt, chưa gửi ký (KB-TT-08, bước 1–2). Nhánh điều chỉnh cần sản lượng của kỳ đã sửa và khách hàng đã đồng ý lại, nên **chờ TASK-87 (#284)**; nhánh hủy chạy được ngay | 1) Mở `TT-2025-0011` → Lập hồ sơ điều chỉnh / hủy. 2) Chọn Hủy, nhập lý do → Lưu. 3) Mở hồ sơ vừa tạo và bảng gốc. 4) Đưa hồ sơ qua Gửi duyệt, Đồng ý, ký đủ hai lượt. 5) Với nhánh điều chỉnh, kiểm số lượng mới và đơn giá. ([UC-43](../../suc/suc33-48.md), [sequence UC-43](../../sequence-diagram/uc-43-create-payment-sheet-adjustment.md)) | Bước 3: hồ sơ liên kết bảng gốc, Bảng hủy không có dòng và tổng 0; bảng gốc giữ nguyên. Bước 4: bảng gốc chuyển Hết hiệu lực nhưng vẫn xem được, không phát sinh Công nợ. Bước 5: số lượng mới, đơn giá của bảng gốc. Test: `Creates_from_approved_or_signed_and_leaves_the_original_unchanged`, `Full_approval_and_signing_expires_the_original_without_receivable`, `Adjustment_recomputes_quantity_and_keeps_original_prices` | Thiếu lý do: 400. Lập hồ sơ thứ hai khi còn hồ sơ đang mở: 409. Lập cho bảng Chờ duyệt hoặc Đã phát hành: 409 (`Rejects_other_original_statuses`). Gửi ký bảng gốc khi còn hồ sơ đang mở: 409. Điều chỉnh khi sản lượng không đổi: 400 |

## KB-CN: Công nợ

PB-46 (#244), PB-47 (#245). Vai trò Kế toán (đề bài mục 2), mục 5.5 "Double submit".

Tài liệu: [UC-44, UC-45](../../suc/suc33-48.md); sequence [UC-44](../../sequence-diagram/uc-44-track-receivables.md), [UC-45](../../sequence-diagram/uc-45-record-customer-payment.md).

Dữ liệu dùng chung, hạn tính từ ngày nạp dữ liệu `D`:

| Công nợ của bảng | Khách hàng | Đã thu | Hạn | Trạng thái |
| --- | --- | --- | --- | --- |
| `TT-2025-0001`, `TT-2025-0003` | Tân Cảng, Hải An | 100% | Đã qua | Đã thanh toán |
| `TT-2025-0002` | Tân Cảng | 60% | `D+5` | Thanh toán một phần |
| `TT-2025-0004` | Hải An | 0% | `D-11` | Quá hạn |
| `TT-2025-0005` | Gemadept | 50% | `D+7` | Thanh toán một phần |
| `TT-2025-0006` | Sotrans | 0% | `D+10` | Chưa thanh toán |
| `TT-2025-0007` | Tân Cảng | 25% | `D-3` | Quá hạn |

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |
| KB-CN-01 | PB-46: xem được số phải thu, đã thu, còn lại, hạn thanh toán theo khách hàng | Mục 2 | `thuhuong` | Seed Công nợ. **Chờ TASK-94 (#289)** | 1) Mở Theo dõi công nợ. 2) Lọc theo Tân Cảng. 3) Lọc theo trạng thái và khoảng hạn thanh toán. 4) Mở chi tiết khách hàng Tân Cảng. ([UC-44](../../suc/suc33-48.md)) | Bước 2 có ba khoản `TT-2025-0001`, `0002`, `0007`; ở mỗi khoản, còn lại bằng phải thu trừ đã thu. Bước 4 có bảng thanh toán, hạn và lịch sử trả tiền | `minhhoang` không có quyền xem Công nợ: 403. Khoảng ngày lọc không hợp lệ: 400. Công nợ không tồn tại: 404 |
| KB-CN-02 | PB-46: đánh dấu khoản quá hạn | Mục 2 | `baongoc` | Seed Công nợ. **Chờ TASK-94 (#289)** | 1) Lọc trạng thái Quá hạn. 2) Sửa hạn của `TT-2025-0006` trong database thành hôm nay, tải lại. 3) Sửa thành hôm qua, tải lại. ([sequence UC-44](../../sequence-diagram/uc-44-track-receivables.md)) | Bước 1 có `TT-2025-0004` và `TT-2025-0007`. Bước 2 vẫn Chưa thanh toán. Bước 3 thành Quá hạn mà không cần tác vụ nền, tính theo giờ Việt Nam | **Ca âm bắt buộc, quá hạn:** đúng ngày đến hạn không bị đánh dấu Quá hạn. Khoản Đã thanh toán có hạn đã qua (`TT-2025-0001`, `0003`) cũng không bị đánh dấu |
| KB-CN-03 | PB-47: nhập được số tiền, ngày, chứng từ và bảng thanh toán được trả; trả một phần vẫn ghi được; số còn nợ cập nhật ngay | Mục 2 | `baongoc` | Công nợ của `TT-2025-0006` Chưa thanh toán. **Chờ TASK-95 (#290)** | 1) Chọn khoản của `TT-2025-0006` → Ghi nhận thanh toán. 2) Nhập một nửa số còn nợ, ngày, phương thức, số chứng từ, tệp → Lưu. 3) Ghi tiếp đúng số còn lại. ([UC-45](../../suc/suc33-48.md), [sequence UC-45](../../sequence-diagram/uc-45-record-customer-payment.md)) | Bước 2: Thanh toán một phần, số còn nợ giảm ngay. Bước 3: số còn nợ 0, Đã thanh toán. Lịch sử có hai lần trả kèm chứng từ và người ghi | Ghi thêm tiền vào khoản Đã thanh toán: bị chặn. Tài khoản không có quyền ghi nhận: 403 |
| KB-CN-04 | PB-47: nhập được số tiền, ngày, chứng từ; số còn nợ cập nhật ngay (không ghi sai, không ghi trùng) | 5.5 Double submit | `thuhuong` | Công nợ của `TT-2025-0002` còn 40%. **Chờ TASK-95 (#290)** | 1) Nhập số tiền 0, số âm, rồi số lớn hơn số còn nợ. 2) Bỏ trống ngày hoặc số chứng từ. 3) Nhập số hợp lệ, bấm Lưu hai lần liên tiếp. ([UC-45](../../suc/suc33-48.md) A6a, A6b) | Bước 3 chỉ ghi một khoản, số còn nợ giảm một lần | **Ca âm bắt buộc, trả vượt và bấm hai lần:** bước 1 và 2 trả 400 theo từng ô, kèm số còn nợ hiện tại khi trả vượt. Thiếu `Idempotency-Key`: 400; cùng khóa khác nội dung: 409 |

## KB-KH: Cổng khách hàng

PB-59 (#247), PB-60 (#248), PB-63 (#249), PB-64 (#250). Mục 5.5 "Phân quyền theo ngữ cảnh".

Tài liệu: [UC-58, UC-59, UC-62, UC-63](../../suc/suc49-66.md); sequence [UC-58](../../sequence-diagram/uc-58-view-customer-production-volumes.md), [UC-59](../../sequence-diagram/uc-59-view-customer-payment-sheets.md), [UC-62](../../sequence-diagram/uc-62-view-receivables.md), [UC-63](../../sequence-diagram/uc-63-reconcile-receivables.md); [ADR 0010](../../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md).

Dữ liệu dùng chung:

- Màn hình Cổng khách hàng: Sản lượng (`/cong-khach-hang/san-luong`), Bảng thanh toán (`/cong-khach-hang/bang-thanh-toan`), Hồ sơ chờ xử lý (`/cong-khach-hang/ho-so-cho-xu-ly`).
- Xác nhận hoặc báo sai Bảng thanh toán trên Cổng chưa có trên `main`, kiểm ở KB-TT-06.
- Bảng Đã phát hành trong seed chưa có bản PDF đã ký, tải về trả 404.

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |
| KB-KH-01 | PB-59: lọc được theo hợp đồng, kỳ và dịch vụ; hiển thị số lượng, đơn vị tính, trạng thái đối soát và chứng từ liên quan được phép xem; thể hiện rõ kỳ đã xác nhận hoặc còn chờ xác nhận | 4.5 | `portal@tancang-demo.vn` | Seed ba kỳ của `HD-2025-0006`; các kỳ mẫu chưa có tệp bản kê | 1) Mở Sản lượng. 2) Lọc theo Hợp đồng, kỳ, rồi Dịch vụ `DV-BX-01`. 3) Mở kỳ T-1 và kỳ T0. 4) Sau khi `minhhoang` gửi đối soát kỳ T0 (KB-SL-07, bước 1), tải bản kê của kỳ T0. ([UC-58](../../suc/suc49-66.md)) | Kỳ T-1 hiện đã xác nhận, kỳ T0 hiện còn chờ. Chi tiết có số lượng, đơn vị tính, số chứng từ, không có thông tin nội bộ. Bước 4 tải được tệp đã gửi. Test: `List_filters_by_contract_period_service_status_and_isolates_customers`, `Detail_returns_volumes_summary_confirmation_state_and_hides_internal_fields_and_attachments` | Tải bản kê của kỳ T0 khi chưa gửi đối soát: 409 `customer_portal.statement_not_available` |
| KB-KH-02 | PB-60: hiển thị các dòng dịch vụ, đơn giá tại thời điểm tính phí, sản lượng tính phí, thành tiền, thuế và tổng tiền; xem được trạng thái đối soát, phê duyệt và ký; bảng đã duyệt/ký không cho sửa trực tiếp | PAY-03, PAY-05 | `portal@sotrans-demo.vn` | `TT-2025-0006` Đã phát hành, `TT-2025-0010` Nháp | 1) Mở Bảng thanh toán. 2) Mở `TT-2025-0006`. 3) Đối chiếu các dòng với màn hình nội bộ. 4) Tìm thao tác sửa. ([UC-59](../../suc/suc49-66.md)) | Đủ dòng, thuế, tổng tiền và ba trạng thái riêng. Không có thao tác sửa. Test: `Detail_returns_snapshot_lines_across_multiple_price_lists_and_three_status_axes`, `Approved_and_signed_payment_sheets_reject_direct_modification_and_record_view_audit` | Mở `TT-2025-0010` đang Nháp bằng đường dẫn trực tiếp: 409 `customer_portal.payment_sheet_unavailable`. Gọi API sửa bảng từ Cổng: bị từ chối |
| KB-KH-03 | PB-63: xem được các khoản phải thu, số đã thanh toán, số còn nợ, hạn thanh toán và lịch sử giao dịch; có thể lọc theo thời gian hoặc bảng thanh toán; số liệu cập nhật theo các khoản thanh toán đã ghi nhận | Mục 2 | `portal@tancang-demo.vn`; `thuhuong` | Seed Công nợ Tân Cảng. **Chờ TASK-97 (#292)**; bước 3 cần TASK-95 (#290) | 1) Mở Công nợ trên Cổng. 2) Lọc theo khoảng thời gian, rồi theo `TT-2025-0002`. 3) `thuhuong` ghi nhận một khoản trả cho `TT-2025-0002` (KB-CN-03), khách hàng tải lại. ([UC-62](../../suc/suc49-66.md)) | Số liệu khớp KB-CN-01. Sau bước 3, số đã trả, số còn nợ và lịch sử cập nhật | Tài khoản chưa liên kết Khách hàng: 403 `customer_portal.not_linked`. Khoảng ngày không hợp lệ: 400 |
| KB-KH-04 | PB-64: gửi được nội dung đề nghị, khoản công nợ/bảng thanh toán liên quan và tệp chứng từ; gửi thành công thì có mã yêu cầu và trạng thái theo dõi; yêu cầu được chuyển cho nhân viên Kế toán xử lý; nội dung trao đổi và kết quả xử lý được lưu lại | 5.5 Double submit | `portal@haian-demo.vn`; `baongoc` | Công nợ của `TT-2025-0004`. **Chờ TASK-97 (#292)** | 1) Mở khoản `TT-2025-0004` → Đề nghị đối chiếu. 2) Nhập nội dung, đính kèm tệp → Gửi, bấm hai lần. 3) Nhân viên Kế toán mở yêu cầu, phản hồi và ghi kết quả. 4) Khách hàng mở lại yêu cầu. ([UC-63](../../suc/suc49-66.md)) | Bước 2 tạo đúng một yêu cầu, mã `YC-YYYY-NNNN`, trạng thái Chờ tiếp nhận. Bước 4 thấy đủ trao đổi, kết quả và trạng thái mới. Số Công nợ không tự đổi | Bỏ trống nội dung: 400. Tệp sai định dạng hoặc quá dung lượng: 400. Gắn Công nợ của khách hàng khác: 404 |
| KB-KH-05 | PB-59, PB-60, PB-63: chỉ xem dữ liệu của khách hàng mình | 5.5 Phân quyền theo ngữ cảnh | `portal@tancang-demo.vn`; `portal@haian-demo.vn`; `thuhuong` | Lấy ID kỳ T-1 và `TT-2025-0002` của Tân Cảng. Phần Công nợ **chờ TASK-97 (#292)** | 1) Hải An mở danh sách Sản lượng, Bảng thanh toán, Công nợ. 2) Hải An mở thẳng đường dẫn chi tiết và tệp của Tân Cảng. 3) Gọi API Cổng khi chưa đăng nhập, rồi bằng token của `thuhuong`. | Bước 1 không có dòng nào của Tân Cảng. Test: `Cross_customer_detail_and_internal_attachment_download_return_404`, `Cross_customer_revoked_and_internal_attachment_rules_enforced` | **Ca âm bắt buộc, cô lập dữ liệu:** bước 2 trả 404, không để lộ dữ liệu có tồn tại. Bước 3 trả 401 |

## Đối chiếu ô nghiệm thu của PB

Mỗi dòng là một ô nghiệm thu, chép nguyên văn từ issue của PB.

| PB | Ô nghiệm thu | Kịch bản |
| --- | --- | --- |
| PB-35 | Nhập được hợp đồng, kỳ, dịch vụ, số lượng, chứng từ | KB-SL-01 |
| PB-35 | Nhập được từ file Excel | KB-SL-02 |
| PB-35 | Chỉ nhập cho hợp đồng đang hiệu lực trong kỳ | KB-SL-03 |
| PB-36 | Chỉ sửa được khi kỳ chưa khóa | KB-SL-04 |
| PB-36 | Bắt buộc ghi lý do | KB-SL-04 |
| PB-36 | Lưu lại số cũ và số mới | KB-SL-04 |
| PB-37 | Cảnh báo khi trùng chứng từ, ngày ngoài thời hạn hợp đồng, dịch vụ không có trong hợp đồng hoặc số lượng bất thường | KB-SL-05 |
| PB-38 | Xuất được bảng kê theo khách hàng và kỳ | KB-SL-06 |
| PB-38 | Ghi được khách hàng đồng ý hoặc báo sai | KB-SL-06, KB-SL-07 |
| PB-38 | Kỳ chỉ khóa được khi khách hàng đã đồng ý | KB-SL-08 |
| PB-39 | Khóa xong thì không sửa được sản lượng của kỳ | KB-SL-08, KB-SL-04 |
| PB-39 | Kế toán nhận được thông báo | KB-SL-08 |
| PB-39 | Chỉ kỳ đã khóa mới dùng để lập bảng thanh toán | KB-TT-02 |
| PB-40 | Chỉ lập khi hợp đồng còn hiệu lực, có bảng giá phù hợp và sản lượng đã khóa kỳ | KB-TT-02 |
| PB-40 | Mỗi dòng có dịch vụ, đơn giá, số lượng, thành tiền | KB-TT-01 |
| PB-40 | Tính thuế và tổng tiền | KB-TT-01 |
| PB-40 | Lưu lại đơn giá lúc tính | KB-TT-03 |
| PB-41 | Chỉ sửa được khi chưa gửi duyệt hoặc bị yêu cầu sửa | KB-TT-04, KB-TT-05 |
| PB-41 | Bắt buộc ghi lý do | KB-TT-04 |
| PB-41 | Lưu lại số cũ và số mới | KB-TT-04 |
| PB-42 | Xuất được bảng thanh toán ra PDF hoặc Excel | KB-TT-06 |
| PB-42 | Ghi được khách hàng đồng ý hoặc báo sai | KB-TT-06 |
| PB-42 | Tổng tiền âm hoặc thiếu dịch vụ bắt buộc thì không gửi duyệt được | KB-TT-07, KB-TT-05 |
| PB-43 | Duyệt thì bảng chuyển sang Đã duyệt và gửi ký được | KB-TT-08 |
| PB-43 | Từ chối hoặc Yêu cầu sửa phải có lý do | KB-TT-09 |
| PB-44 | Chỉ phát hành được bảng đã ký xong | KB-TT-10, KB-TT-11 |
| PB-44 | Lưu bản PDF đã ký | KB-TT-11 |
| PB-44 | Tạo khoản công nợ tương ứng | KB-TT-11 |
| PB-45 | Bảng đã duyệt hoặc đã ký thì không sửa trực tiếp được | KB-TT-05, KB-TT-12 |
| PB-45 | Hồ sơ điều chỉnh gắn với bảng gốc và cũng phải duyệt, ký | KB-TT-12 |
| PB-45 | Bảng gốc vẫn được giữ lại | KB-TT-12 |
| PB-46 | Xem được số phải thu, đã thu, còn lại, hạn thanh toán theo khách hàng | KB-CN-01 |
| PB-46 | Đánh dấu khoản quá hạn | KB-CN-02 |
| PB-47 | Nhập được số tiền, ngày, chứng từ và bảng thanh toán được trả | KB-CN-03, KB-CN-04 |
| PB-47 | Trả một phần vẫn ghi được | KB-CN-03 |
| PB-47 | Số còn nợ cập nhật ngay | KB-CN-03 |
| PB-48 | Chỉ người có quyền đặc biệt sửa được | KB-SL-09 |
| PB-48 | Bắt buộc ghi lý do | KB-SL-09 |
| PB-48 | Cảnh báo nếu kỳ đã dùng để lập bảng thanh toán | KB-SL-09 |
| PB-59 | Lọc được theo hợp đồng, kỳ và dịch vụ | KB-KH-01 |
| PB-59 | Hiển thị số lượng, đơn vị tính, trạng thái đối soát và chứng từ liên quan được phép xem | KB-KH-01 |
| PB-59 | Chỉ xem dữ liệu thuộc khách hàng của mình | KB-KH-05 |
| PB-59 | Thể hiện rõ kỳ đã xác nhận hoặc còn chờ xác nhận | KB-KH-01 |
| PB-60 | Hiển thị các dòng dịch vụ, đơn giá tại thời điểm tính phí, sản lượng tính phí, thành tiền, thuế và tổng tiền | KB-KH-02 |
| PB-60 | Xem được trạng thái đối soát, phê duyệt và ký | KB-KH-02 |
| PB-60 | Chỉ xem bảng thanh toán của khách hàng mình | KB-KH-05 |
| PB-60 | Bảng đã duyệt/ký không cho sửa trực tiếp | KB-KH-02 |
| PB-63 | Xem được các khoản phải thu, số đã thanh toán, số còn nợ, hạn thanh toán và lịch sử giao dịch | KB-KH-03 |
| PB-63 | Có thể lọc theo thời gian hoặc bảng thanh toán | KB-KH-03 |
| PB-63 | Dữ liệu chỉ thuộc khách hàng đang đăng nhập | KB-KH-05 |
| PB-63 | Số liệu cập nhật theo các khoản thanh toán đã ghi nhận | KB-KH-03 |
| PB-64 | Gửi được nội dung đề nghị, khoản công nợ/bảng thanh toán liên quan và tệp chứng từ | KB-KH-04 |
| PB-64 | Gửi thành công thì có mã yêu cầu và trạng thái theo dõi | KB-KH-04 |
| PB-64 | Yêu cầu được chuyển cho nhân viên Kế toán xử lý | KB-KH-04 |
| PB-64 | Nội dung trao đổi và kết quả xử lý được lưu lại | KB-KH-04 |
