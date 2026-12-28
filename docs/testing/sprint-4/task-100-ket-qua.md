# Kết quả kiểm thử chức năng TASK-100: Sản lượng, Bảng thanh toán, Công nợ và Cổng đối soát khách hàng

Nguồn yêu cầu: [TASK-100 (#295)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/295) và 18 PB liên kết (`PB-35` đến `PB-48`, `PB-59`, `PB-60`, `PB-63`, `PB-64`). Kịch bản lấy từ [hướng dẫn nghiệm thu Sprint 4](huong-dan-nghiem-thu.md). Chạy ngày 28/12/2026 trên `main` tại commit `14218d6` (sau TASK-90.1). Task này không sửa mã nguồn.

## Kết quả

- **58 kịch bản** (47 kịch bản API + đối chiếu database, 11 kịch bản giao diện): **58 đạt**, 0 lỗi chặn nghiệm thu.
- **55 ô nghiệm thu của 18 PB: 55 đạt.**
- **Các business rule `PAY-01` đến `PAY-07`: 7/7 đạt** qua API, kiểm tra ràng buộc database, giao diện (những màn hình có trong `UI-01`–`UI-11`) và test tự động (cho hai ca không dựng được trực tiếp trên seed/UI như ghi rõ ở bảng bên dưới).
- Bộ kiểm thử tự động nền trên `14218d6`:
  - Backend: `dotnet restore --locked-mode`, `dotnet build`, `dotnet format --verify-no-changes` xanh; `dotnet test` đạt **1086/1086** (0 lỗi, 0 bỏ qua).
  - Frontend: `npm ci`, `npm run build` xanh; `npm test` đạt **108/108** test Node và **116/116** test Vitest.

| PB | Tên | Kịch bản nghiệm thu | API/UI đạt | Kết luận |
|---|---|---|---:|---|
| [PB-35](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/158) | Ghi nhận sản lượng thực tế | KB-SL-01, KB-SL-02, KB-SL-03 | 10/10 + UI-01 | ✅ Đạt |
| [PB-36](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/159) | Sửa sản lượng khi kỳ chưa khóa | KB-SL-04 | 2/2 | ✅ Đạt |
| [PB-37](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/237) | Kiểm tra tính hợp lệ dữ liệu sản lượng | KB-SL-05 | 2/2 + UI-01 | ✅ Đạt |
| [PB-38](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/160) | Xuất bảng kê sản lượng và ghi ý kiến khách hàng | KB-SL-06, KB-SL-07, KB-SL-08 | 4/4 + UI-02 | ✅ Đạt |
| [PB-39](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/161) | Khóa kỳ sản lượng | KB-SL-04, KB-SL-08, KB-TT-02 | 3/3 + UI-02 | ✅ Đạt |
| [PB-40](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/238) | Tự động lập bảng thanh toán từ sản lượng và bảng giá | KB-TT-01, KB-TT-02, KB-TT-03 | 3/3 + UI-04 | ✅ Đạt |
| [PB-41](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/239) | Sửa bảng thanh toán chưa duyệt | KB-TT-04, KB-TT-05 | 3/3 + UI-04 | ✅ Đạt |
| [PB-42](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/240) | Xuất bảng thanh toán và đối soát khách hàng | KB-TT-05, KB-TT-06, KB-TT-07 | 3/3 + UI-04 | ✅ Đạt |
| [PB-43](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/241) | Phê duyệt bảng thanh toán | KB-TT-08, KB-TT-09 | 3/3 + UI-05 | ✅ Đạt |
| [PB-44](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/242) | Phát hành bảng thanh toán đã ký và tạo công nợ | KB-TT-10, KB-TT-11 | 3/3 + UI-06 | ✅ Đạt |
| [PB-45](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/243) | Lập hồ sơ điều chỉnh / hủy bảng thanh toán đã duyệt hoặc đã ký | KB-TT-05, KB-TT-12 | 6/6 + UI-07 | ✅ Đạt |
| [PB-46](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/244) | Theo dõi công nợ phải thu theo khách hàng | KB-CN-01, KB-CN-02 | 2/2 + UI-08 | ✅ Đạt |
| [PB-47](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/245) | Ghi nhận thanh toán từ khách hàng | KB-CN-03, KB-CN-04 | 2/2 + UI-08 | ✅ Đạt |
| [PB-48](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/246) | Điều chỉnh sản lượng sau khóa kỳ | KB-SL-09 | 1/1 + UI-03 | ✅ Đạt |
| [PB-59](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/247) | Khách hàng xem sản lượng và trạng thái đối soát | KB-KH-01, KB-KH-05 | 3/3 | ✅ Đạt |
| [PB-60](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/248) | Khách hàng xem bảng thanh toán và trạng thái ký | KB-KH-02, KB-KH-05 | 2/2 + UI-09 | ✅ Đạt |
| [PB-63](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/249) | Khách hàng xem công nợ và lịch sử thanh toán | KB-KH-03, KB-KH-05 | 3/3 + UI-11 | ✅ Đạt |
| [PB-64](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/250) | Khách hàng gửi đề nghị đối chiếu công nợ / bổ sung chứng từ | KB-KH-04 | 1/1 + UI-10, UI-11 | ✅ Đạt |

*Ghi chú:* tổng số lượt đếm theo từng PB lớn hơn 47 vì một số kịch bản dùng chung kiểm chứng nhiều PB cùng lúc (`SL07-01`, `SL08-01`, `TT02-01`, `TT05-01`, `TT08-01`, `TT09-01`, `TT11-01`, `KH05-01`).

## Kiểm chứng Business Rule `PAY-01` → `PAY-07`

| Rule | Tóm tắt yêu cầu | Kịch bản API / DB / UI đã chạy | Test tự động liên quan | Kết luận |
|---|---|---|---|---|
| PAY-01 | Chỉ lập Bảng thanh toán khi Hợp đồng còn Hiệu lực và có Bảng giá phù hợp tại kỳ tính phí | `SL03-02`, `SL03-03`, `TT01-01`, `TT02-01`, `UI-01` | `PaymentSheetCreationTests` (`Rejects_non_active_contract`, `Rejects_missing_price_list_for_service_or_date_with_details`) | ✅ Đạt |
| PAY-02 | Sản lượng tính phí thuộc kỳ thanh toán và đã được đối soát đồng ý, khóa kỳ | `SL06-02`, `SL07-01`, `SL08-01`, `SL09-01`, `TT02-01`, `UI-02`, `UI-03` | `ProductionReconciliationAndLockTests`, `PaymentSheetCreationTests`, `LockedVolumeAdjustmentTests` | ✅ Đạt |
| PAY-03 | Lưu cứng đơn giá tại thời điểm tính phí, không đổi khi Bảng giá thay đổi hoặc tạo Hồ sơ điều chỉnh | `TT03-01`, `TT12-02`, `KH02-01`, `UI-04`, `UI-09` | `PriceListVersionTests`, `PaymentSheetCreationTests`, `PaymentSheetAdjustmentTests` | ✅ Đạt |
| PAY-04 | Không cho gửi đối soát / gửi duyệt Bảng thanh toán nếu tổng tiền âm hoặc thiếu dòng dịch vụ bắt buộc | `TT05-01`, `TT07-01` (API + ràng buộc DB chặn `grand_total < 0`; chưa chụp riêng modal sửa) | `PaymentSheetEditAndReconcileTests` | ✅ Đạt (xem O1) |
| PAY-05 | Sau khi Đã duyệt hoặc Ký hoàn tất, không cho sửa trực tiếp; sửa qua Hồ sơ điều chỉnh / hủy | `TT08-01`, `TT11-01`, `TT12-01`, `TT12-02`, `TT12-03`, `KH02-01`, `UI-07`, `UI-09` | `PaymentSheetEditAndReconcileTests`, `PaymentSheetAdjustmentTests`, `PaymentSheetPublishingTests` | ✅ Đạt |
| PAY-06 | Chỉ gửi ký điện tử sau khi Đã duyệt nội bộ; phát hành chỉ sau khi Ký hoàn tất | `TT08-01`, `TT11-01`, `UI-05`, `UI-06` | `PaymentSheetSigningTests`, `PaymentSheetApprovalTests`, `PaymentSheetPublishingTests` | ✅ Đạt |
| PAY-07 | Ký thất bại hoặc bị từ chối/hủy phản ánh rõ trạng thái để xử lý lại | `TT10-01` (lượt Giám đốc `Failed`), `TT10-02` (lượt Khách hàng `Declined`); chưa chụp riêng UI sau ký thất bại | `SigningOutboxWorkerTests`, `InternalSigningApiTests`, `CustomerSigningApiTests`, `PaymentSheetSigningTests` | ✅ Đạt (xem O2) |

## Lỗi

Không phát sinh lỗi chặn nghiệm thu ở lượt chạy trên commit `14218d6`.

## Quan sát

- **O1. Thông báo lỗi thiếu dịch vụ bắt buộc (PAY-04, `TT07-01`):** `POST /api/v1/payment-sheets/{id}/send-reconciliation` và `/submit` đều chặn đúng với HTTP `400`, nhưng trả thông báo chung `"Bảng thanh toán còn thiếu dịch vụ phát sinh sản lượng bắt buộc của kỳ."` thay vì liệt kê tên từng Dịch vụ còn thiếu như kỳ vọng chi tiết trong hướng dẫn KB-TT-07. Hành vi chặn đúng điều kiện nghiệm thu PB-42 và PAY-04.
- **O2. Hiển thị lý do khi Bảng thanh toán bị trả về do ký thất bại / từ chối (PAY-07, `TT10-01`, `TT10-02`):** kiểm chứng thực tế cho thấy `PaymentSheetDetail` đã trả trường `editReason` (ví dụ `'Khách hàng chưa thống nhất số thuế'`) và `PaymentSheetPage.jsx` hiển thị ngay dưới nhãn **"Lý do chỉnh sửa gần nhất:"**, đồng thời bảng ở `RevisionRequested` sửa lại được qua UC-39 (TASK-90). Đã cập nhật lại hai ghi chú cũ trong [docs/deferred.md](../../deferred.md).
- **O3. Dữ liệu mẫu (`DevBusinessSeed`) trong môi trường Development:** các điểm đã ghi trước trong `docs/deferred.md` (`TT-2025-0007..0010` gắn kỳ chưa khóa, `TT-2025-0005/0007/0008/0009` thiếu dịch vụ, bảng `Published` mẫu chưa có tệp PDF đã ký hoặc phiên ký nên trên [UI-09](evidence/task-100/ui-09-cong-kh-btt.png) hiển thị trạng thái ký là `Chưa gửi ký`, còn `LockedBy` trong `OperationsDevSeed` ghi `minhhoang`) không được tính là lỗi mới. Luồng phát hành thật từ `TT-2025-0011` ([UI-06](evidence/task-100/ui-06-phat-hanh-va-cong-no.png)) hiển thị đủ 2 lượt ký, liên kết Công nợ và tải PDF đã ký.
- **O4. Phản hồi trùng `Idempotency-Key` trên đề nghị đối chiếu công nợ (`KH04-01`):** gửi lại cùng khóa và cùng nội dung trả HTTP `201` kèm đúng mã `YC-2026-0002` đã lưu (không tạo bản ghi mới, tương tự hành vi `PB55-03` ở Sprint 3).
- **O5. Cảnh báo ngày phát sinh ngoài thời hạn Hợp đồng (`KB-SL-05`):** bị chặn ngay khi nhập ở UC-33 nên không dựng trực tiếp trên giao diện; đã xác nhận qua bộ test backend tự động (`ProductionVolumeValidationTests.Detects_occurrence_date_outside_contract_term_and_applies_active_addenda_per_adr_0014`).

## Cách chạy và môi trường

- **Commit kiểm thử:** `14218d6` (`main`, nhánh `Task-100-functional-test-sprint-4`).
- **Công cụ local:** `.NET SDK 10.0.402`, `Node.js v22.16.0`, `npm 10.9.2`, `PostgreSQL 18.6`, `Python 3.9.6`, `Playwright` (Chrome hệ thống, viewport `1440×1000`, `Asia/Ho_Chi_Minh`).
- **Cô lập database:** chạy backend ở `ASPNETCORE_ENVIRONMENT=Development` với khóa ký `Esign__MockWebhook__SigningKey` chỉ đặt trong biến môi trường tiến trình, trên 6 database tạm riêng biệt (không chạm `qtkd_dev` hay `qtkd_test`), tất cả đã xóa sau khi kiểm thử xong:
  - `qtkd_task100_sl_cn_kh`: KB-SL (trừ Excel), KB-CN, KB-KH.
  - `qtkd_task100_tt_main`: KB-TT-01 → KB-TT-08, KB-TT-11.
  - `qtkd_task100_tt_fail_rev`: KB-TT-09a (Yêu cầu sửa + sửa lại), KB-TT-10 (Giám đốc ký `Failed`).
  - `qtkd_task100_tt_reject_adj`: KB-TT-09b (Từ chối kết thúc), KB-TT-12 (nhánh Hủy và nhánh Điều chỉnh giữ đơn giá gốc).
  - `qtkd_task100_extras`: Excel import (`SL02-01`, `SL02-02`, `SL02-04`), Khách hàng từ chối ký (`TT10-02`), chặn điều chỉnh bảng Chờ duyệt (`TT12-03`), tài khoản Cổng KH chưa liên kết (`KH03-02`).
  - `qtkd_task100_ui`: dữ liệu sạch kèm kịch bản chuẩn bị để chụp 11 ảnh giao diện.
- **Mô phỏng webhook ký điện tử:** gọi `POST /api/v1/dev/esign/mock-webhook/build-payload` lấy payload + chữ ký `X-Esign-Signature`, sau đó gửi tới `POST /api/v1/esign/webhook/callback`.

Chạy lại ứng dụng local để tự đối chiếu từng mã KB:

```bash
cd backend
dotnet run --project src/Qtkd.Api --urls http://127.0.0.1:5080
```

```bash
cd frontend
npm run dev -- --port 3000
```

## Ma trận bao phủ điều kiện nghiệm thu

Đủ 55/55 ô nghiệm thu của 18 PB trong [hướng dẫn nghiệm thu Sprint 4](huong-dan-nghiem-thu.md#đối-chiếu-ô-nghiệm-thu-của-pb):

| PB | Điều kiện nghiệm thu | Kịch bản đã chạy | Kết quả |
|---|---|---|---|
| PB-35 | Nhập được hợp đồng, kỳ, dịch vụ, số lượng, chứng từ | SL01-01, SL01-02, SL01-03, UI-01 | ✅ |
| PB-35 | Nhập được từ file Excel | SL02-01, SL02-02, SL02-03, SL02-04 | ✅ |
| PB-35 | Chỉ nhập cho hợp đồng đang hiệu lực trong kỳ | SL03-01, SL03-02, SL03-03, UI-01 | ✅ |
| PB-36 | Chỉ sửa được khi kỳ chưa khóa | SL04-01, SL04-02, SL04-03 | ✅ |
| PB-36 | Bắt buộc ghi lý do | SL04-01 | ✅ |
| PB-36 | Lưu lại số cũ và số mới | SL04-02 | ✅ |
| PB-37 | Cảnh báo khi trùng chứng từ, ngày ngoài thời hạn hợp đồng, dịch vụ không có trong hợp đồng hoặc số lượng bất thường | SL05-01, SL05-02, UI-01, `ProductionVolumeValidationTests` | ✅ |
| PB-38 | Xuất được bảng kê theo khách hàng và kỳ | SL06-01, UI-02 | ✅ |
| PB-38 | Ghi được khách hàng đồng ý hoặc báo sai | SL06-02, SL07-01 | ✅ |
| PB-38 | Kỳ chỉ khóa được khi khách hàng đã đồng ý | SL08-01, UI-02 | ✅ |
| PB-39 | Khóa xong thì không sửa được sản lượng của kỳ | SL04-03, SL08-01 | ✅ |
| PB-39 | Kế toán nhận được thông báo | SL08-01 | ✅ |
| PB-39 | Chỉ kỳ đã khóa mới dùng để lập bảng thanh toán | TT02-01 | ✅ |
| PB-40 | Chỉ lập khi hợp đồng còn hiệu lực, có bảng giá phù hợp và sản lượng đã khóa kỳ | TT02-01, `PaymentSheetCreationTests` | ✅ |
| PB-40 | Mỗi dòng có dịch vụ, đơn giá, số lượng, thành tiền | TT01-01, UI-04 | ✅ |
| PB-40 | Tính thuế và tổng tiền | TT01-01, UI-04 | ✅ |
| PB-40 | Lưu lại đơn giá lúc tính | TT03-01, TT12-02, UI-04 | ✅ |
| PB-41 | Chỉ sửa được khi chưa gửi duyệt hoặc bị yêu cầu sửa | TT04-01, TT05-01, TT09-01, TT10-01 | ✅ |
| PB-41 | Bắt buộc ghi lý do | TT04-01 | ✅ |
| PB-41 | Lưu lại số cũ và số mới | TT04-01 | ✅ |
| PB-42 | Xuất được bảng thanh toán ra PDF hoặc Excel | TT06-01, UI-04 | ✅ |
| PB-42 | Ghi được khách hàng đồng ý hoặc báo sai | TT06-01 | ✅ |
| PB-42 | Tổng tiền âm hoặc thiếu dịch vụ bắt buộc thì không gửi duyệt được | TT05-01, TT07-01 | ✅ |
| PB-43 | Duyệt thì bảng chuyển sang Đã duyệt và gửi ký được | TT08-01, UI-05 | ✅ |
| PB-43 | Từ chối hoặc Yêu cầu sửa phải có lý do | TT09-01, TT09-02, UI-05 | ✅ |
| PB-44 | Chỉ phát hành được bảng đã ký xong | TT10-01, TT10-02, TT11-01 | ✅ |
| PB-44 | Lưu bản PDF đã ký | TT11-01, UI-06 | ✅ |
| PB-44 | Tạo khoản công nợ tương ứng | TT11-01, UI-06 | ✅ |
| PB-45 | Bảng đã duyệt hoặc đã ký thì không sửa trực tiếp được | TT05-01, TT08-01, TT11-01 | ✅ |
| PB-45 | Hồ sơ điều chỉnh gắn với bảng gốc và cũng phải duyệt, ký | TT12-01, TT12-02, TT12-03, UI-07 | ✅ |
| PB-45 | Bảng gốc vẫn được giữ lại | TT12-01, TT12-02, UI-07 | ✅ |
| PB-46 | Xem được số phải thu, đã thu, còn lại, hạn thanh toán theo khách hàng | CN01-01, UI-08 | ✅ |
| PB-46 | Đánh dấu khoản quá hạn | CN02-01, UI-08 | ✅ |
| PB-47 | Nhập được số tiền, ngày, chứng từ và bảng thanh toán được trả | CN03-01, CN04-01 | ✅ |
| PB-47 | Trả một phần vẫn ghi được | CN03-01 | ✅ |
| PB-47 | Số còn nợ cập nhật ngay | CN03-01, CN04-01 | ✅ |
| PB-48 | Chỉ người có quyền đặc biệt sửa được | SL09-01 | ✅ |
| PB-48 | Bắt buộc ghi lý do | SL09-01 | ✅ |
| PB-48 | Cảnh báo nếu kỳ đã dùng để lập bảng thanh toán | SL09-01, UI-03 | ✅ |
| PB-59 | Lọc được theo hợp đồng, kỳ và dịch vụ | KH01-02 | ✅ |
| PB-59 | Hiển thị số lượng, đơn vị tính, trạng thái đối soát và chứng từ liên quan được phép xem | KH01-01, KH01-02, SL07-01 | ✅ |
| PB-59 | Chỉ xem dữ liệu thuộc khách hàng của mình | KH05-01 | ✅ |
| PB-59 | Thể hiện rõ kỳ đã xác nhận hoặc còn chờ xác nhận | KH01-02 | ✅ |
| PB-60 | Hiển thị các dòng dịch vụ, đơn giá tại thời điểm tính phí, sản lượng tính phí, thành tiền, thuế và tổng tiền | KH02-01, UI-09 | ✅ |
| PB-60 | Xem được trạng thái đối soát, phê duyệt và ký | KH02-01, UI-09 | ✅ |
| PB-60 | Chỉ xem bảng thanh toán của khách hàng mình | KH05-01 | ✅ |
| PB-60 | Bảng đã duyệt/ký không cho sửa trực tiếp | KH02-01, UI-09 | ✅ |
| PB-63 | Xem được các khoản phải thu, số đã thanh toán, số còn nợ, hạn thanh toán và lịch sử giao dịch | KH03-01, UI-11 | ✅ |
| PB-63 | Có thể lọc theo thời gian hoặc bảng thanh toán | KH03-01 | ✅ |
| PB-63 | Dữ liệu chỉ thuộc khách hàng đang đăng nhập | KH03-02, KH05-01 | ✅ |
| PB-63 | Số liệu cập nhật theo các khoản thanh toán đã ghi nhận | KH03-01 | ✅ |
| PB-64 | Gửi được nội dung đề nghị, khoản công nợ/bảng thanh toán liên quan và tệp chứng từ | KH04-01 | ✅ |
| PB-64 | Gửi thành công thì có mã yêu cầu và trạng thái theo dõi | KH04-01, UI-11 | ✅ |
| PB-64 | Yêu cầu được chuyển cho nhân viên Kế toán xử lý | KH04-01, UI-10 | ✅ |
| PB-64 | Nội dung trao đổi và kết quả xử lý được lưu lại | KH04-01 | ✅ |

## Chi tiết kịch bản API

### KB-SL · Sản lượng (`PB-35` → `PB-39`, `PB-48`)

| Mã | PB | Kịch bản | Kết quả | Bằng chứng khi chạy |
|---|---|---|---|---|
| SL01-01 | PB-35 | Nhập tay sản lượng kèm tệp PDF cho kỳ T0 `HD-2025-0006` | ✅ | HTTP `201`; `unit=Container 20ft` từ danh mục; `system_audit_logs` = 1 bản ghi `CreateProductionVolume` |
| SL01-02 | PB-35 | Gửi lại cùng `Idempotency-Key` và cùng/khác nội dung | ✅ | Cùng nội dung: `200`, cùng ID; khác nội dung: `409` (`Khóa lưu đã dùng cho nội dung khác`) |
| SL01-03 | PB-35 | Số lượng `0`, `-5` và `minhanh` ghi trái quyền | ✅ | `qty0=400`; `qty-5=400`; `minhanh=403` |
| SL02-01 | PB-35 | Tải mẫu Excel và xem trước 3 dòng hợp lệ + 1 dòng số âm | ✅ | Tải mẫu `200`; xem trước `200`, `valid=3`, `err=1` (dòng 5, trường `quantity`), DB giữ nguyên `4 -> 4` |
| SL02-02 | PB-35 | Xác nhận lưu import Excel | ✅ | HTTP `201`; `saved=3`, `skipped=1`, DB tăng `4 -> 7` |
| SL02-03 | PB-35 | Tệp sai định dạng `.txt` và tệp toàn dòng lỗi | ✅ | `.txt`: `400` (`Tệp phải có định dạng .xlsx.`); toàn lỗi: `422` |
| SL02-04 | PB-35 | Xác nhận import Excel vào kỳ T-1 đã khóa | ✅ | HTTP `409` (`reason=PeriodLocked`) |
| SL03-01 | PB-35 | `GET /api/v1/production-volumes/lookups` | ✅ | HTTP `200`; chỉ trả `['HD-2025-0006', 'HD-2025-0009', 'HD-2025-0010', 'HD-2025-0011']` |
| SL03-02 | PB-35 | Ghi sản lượng cho `HD-2025-0007` (Hết hạn) và `HD-2025-0008` (Đã hủy) | ✅ | Cả hai `400` (`reason=ContractNotActiveInPeriod`) |
| SL03-03 | PB-35 | Kỳ trước ngày hiệu lực và kỳ chồng lấn kỳ T0 | ✅ | Trước ngày hiệu lực: `400` (`ContractNotActiveInPeriod`); chồng lấn: `409` (`PeriodOverlap`) |
| SL04-01 | PB-36 | Điều chỉnh thiếu lý do, số âm, không thay đổi | ✅ | `emptyReason=400`; `neg=400`; `noChange=400` |
| SL04-02 | PB-36 | Điều chỉnh `12 -> 15 -> 0`, kiểm ghi đè cũ và nhật ký | ✅ | Lần 1: `200`; bản cũ: `409`; về `0`: `200` (`previousQuantity=15`); audit JSON có `before/after` |
| SL04-03 | PB-39 | Sửa trực tiếp dòng sản lượng ở kỳ T-1 đã khóa | ✅ | HTTP `409` (`reason=PeriodLocked`, hướng dẫn UC-46) |
| SL05-01 | PB-37 | Chạy kiểm tra dữ liệu kỳ T0 `HD-2025-0006` | ✅ | HTTP `200`; 4 cảnh báo thuộc 3 loại `AbnormalQuantity`, `DuplicateDocumentNumber`, `ServiceOutOfScope` |
| SL05-02 | PB-37 | Xác nhận cảnh báo thiếu ghi chú và hợp lệ | ✅ | Ghi chú rỗng: `400`; hợp lệ: `200` |
| SL06-01 | PB-38 | Xuất bảng kê sản lượng PDF/Excel cho Gemadept T0; `minhanh` thử xuất | ✅ | PDF `200` (70.580B), XLSX `200` (8.492B); `minhanh=403` |
| SL06-02 | PB-38 | Gửi đối soát -> Báo sai -> Gửi lại -> Đồng ý kèm tệp | ✅ | `send=200`; `dBad=400`; `dOk=200`; `resend=200`; `agreed=200`; `status=Agreed`; `history=5` |
| SL07-01 | PB-38/PB-54 | Đối soát qua Cổng KH (báo sai, gửi lại, chặn bản cũ, đồng ý bản mới) | ✅ | `send=200`; `stmt=200`; `fbBad=400`; `fbOk=201`; `stale=409` (`customer_portal.version_mismatch`); `confirm=200`; `dbStatus=Agreed` |
| SL08-01 | PB-38/PB-39 | Khóa kỳ Gemadept T0 (`Agreed`); chặn Hải An (`Disputed`), `minhhoang`, khóa lần 2, ghi thêm/import | ✅ | `ha=409`; `mh=403`; `lock=200`; `lock2=409`; `add=409`; `imp=409`; `acctNotif=3` |
| SL09-01 | PB-48 | Sửa kỳ đã khóa: phân quyền, thiếu lý do/âm, chặn lập BTT khi chờ đối soát lại, cảnh báo `TT-2025-0002` | ✅ | `mh=403`; `bad=400`; `gm=200` (`true|PendingReReconciliation`); `psBlk=400`; `warn=409` (`['TT-2025-0002']`); `ack=200`; `TT-2025-0002` giữ nguyên `263060000.00|1` |

### KB-TT · Bảng thanh toán (`PB-40` → `PB-45`)

| Mã | PB | Kịch bản | Kết quả | Bằng chứng khi chạy |
|---|---|---|---|---|
| TT01-01 | PB-40 | Xem trước và lập BTT Gemadept T-2; chặn trùng kỳ, khác payload, trái quyền | ✅ | `prev=200`; `cr=201` (`TT-2026-0001`, 4 dòng, cộng `201.600.000`, thuế `17.280.000`, tổng `218.880.000`); `dup=409`; `kconf=409`; `minhanh=403` |
| TT02-01 | PB-39/PB-40 | Chặn lập BTT kỳ chưa khóa và HĐ Hết hạn/Đã hủy | ✅ | `unlocked=400`; `exp=400`; `can=400` |
| TT03-01 | PB-40 | PAY-03: sửa đơn giá `BG-2025-0004` trong DB không đổi BTT đã lập | ✅ | Tổng tiền giữ nguyên `218.880.000`, `pricesSame=True` |
| TT04-01 | PB-41 | Sửa BTT Nháp `TT-2025-0010` | ✅ | Thiếu lý do `400`; sai người lập `403`; lưu `200` (`newTot=156.368.400`, audit có `before/after`); version cũ `409` |
| TT05-01 | PB-41/42/45 | Chặn số lượng/đơn giá âm và chặn sửa `TT-2025-0008` Chờ duyệt | ✅ | `negQty=400`; `negPrice=400`; `pending=409` |
| TT06-01 | PB-42 | Xuất PDF/Excel, chặn gửi duyệt sớm, KH báo sai -> sửa -> gửi lại -> ghi nhận Đồng ý | ✅ | `pdf=200`; `xlsx=200`; `early=409`; `sr1=200`; `sr403=403`; `fb=400/201` (`CustomerDisputed`); `edit=200`; `sr2=200`; `agree=200` (`CustomerAgreed`) |
| TT07-01 | PB-42 | PAY-04: chặn gửi đối soát `TT-2025-0009` thiếu DV, chặn gửi duyệt thiếu DV, DB chặn `grand_total < 0` | ✅ | `tt9Rec=400`; `sub=400`; `dbNegBlocked=True` (xem O1) |
| TT08-01 | PB-43/45 | Gửi duyệt -> GĐ duyệt -> Gửi ký `TT-2025-0011`; chặn trái quyền, duyệt lại, sửa/đối soát sau duyệt, gửi ký chưa duyệt | ✅ | `sub403=403`; `signUnapp=409`; `sub=200`; `app=403/204/409`; `editApp=409`; `recApp=409`; `send=201/200`; `notif=1` |
| TT09-01 | PB-43/41 | Yêu cầu sửa `TT-2025-0008`: lý do rỗng/quá 1000 ký tự, sửa lại về Nháp | ✅ | `empty=400`; `long=400`; `rev=204` (`RevisionRequested`); `edit=200` (`Draft`) |
| TT09-02 | PB-43 | Từ chối `TT-2025-0008` (`Rejected` kết thúc), chặn gửi duyệt lại & điều chỉnh bảng Đã phát hành | ✅ | `rej=204`; `status=Rejected`; `resub=409`; `adjPub=409` |
| TT10-01 | PB-44 | PAY-07: Giám đốc ký `Failed` trên `TT-2025-0011` | ✅ | Webhook `200`; `RevisionRequested`; `rec=0`; gửi lại phiên cũ `409` (`esign.resend.payment_sheet_revision_requested`); sửa UC-39 `200`; `editReasonReturned=True` |
| TT10-02 | PB-44 | PAY-07: Khách hàng `Declined` ở lượt 2 trên `TT-2025-0011` | ✅ | Webhook `200/200`; `RevisionRequested`; `rec=0`; gửi lại phiên cũ `409`; `editReason='Khách hàng chưa thống nhất số thuế'` |
| TT11-01 | PB-44/45 | Ký đủ 2 lượt -> Phát hành tạo 1 Công nợ & PDF đã ký; chặn phát hành sớm/trùng/hạn quá khứ/trái quyền/sửa sau phát hành | ✅ | `early=409`; `wh=200/200` (`SigningComplete`); `neg=403/400/400`; `pub=200` (`Published`); `dup=409`; `recCnt=1`; `spdf=200` (42.218B); `editPub=409` |
| TT12-01 | PB-45 | Bảng hủy từ `TT-2025-0011`: 0 dòng, tổng 0; ký xong gốc `Expired`, không sinh Công nợ | ✅ | `noRsn=400`; `noChg=400`; `can=201` (`TT-2026-0001`); `can2=409`; `signBlk=409`; `orig=Expired`; `rec=0/0`; `pubCan=409` |
| TT12-02 | PB-45 | Hồ sơ điều chỉnh Gemadept T-2: số lượng mới, giữ nguyên đơn giá bảng gốc (PAY-03) | ✅ | `adjVol=200`; `adj=201` (`TT-2026-0003`); `pricesSame=True`; tổng `218.880.000 -> 241.560.000` |
| TT12-03 | PB-45 | Chặn lập hồ sơ điều chỉnh / hủy cho bảng đang Chờ duyệt (`TT-2025-0008`) | ✅ | HTTP `409` (`Bảng thanh toán đang chờ duyệt nên chưa lập được hồ sơ điều chỉnh / hủy.`) |

### KB-CN · Công nợ (`PB-46`, `PB-47`)

| Mã | PB | Kịch bản | Kết quả | Bằng chứng khi chạy |
|---|---|---|---|---|
| CN01-01 | PB-46 | Lọc công nợ Tân Cảng (`TT-2025-0001`, `0002`, `0007`), kiểm `còn lại = phải thu - đã thu`, chặn 403/400/404 | ✅ | HTTP `200`; `mathOk=True`; `minhhoang=403`; khoảng ngày đảo `400`; ID lạ `404` |
| CN02-01 | PB-46 | Đánh dấu quá hạn động theo giờ Việt Nam | ✅ | Seed `Overdue=['TT-2025-0004', 'TT-2025-0007']`; hạn hôm nay `Outstanding`; hạn hôm qua `Overdue` |
| CN03-01 | PB-47 | Ghi nhận trả một phần rồi thanh toán đủ `TT-2025-0006`; chặn ghi thêm và trái quyền | ✅ | Đợt 1: `201` (`PartiallyPaid`); đợt 2: `201` (`Settled`, còn nợ `0`); ghi thêm `400`; `minhhoang=403` |
| CN04-01 | PB-47 | Chặn số tiền 0/âm/vượt dư (kèm `remainingAmount`), thiếu trường/key; chống gửi trùng | ✅ | `0/neg/over/miss/nokey=400`; `ok1=201`; `ok2=200` (trừ đúng 1.000.000); khác nội dung `409` |

### KB-KH · Cổng khách hàng (`PB-59`, `PB-60`, `PB-63`, `PB-64`)

| Mã | PB | Kịch bản | Kết quả | Bằng chứng khi chạy |
|---|---|---|---|---|
| KH01-01 | PB-59 | Tải bản kê kỳ T0 khi chưa gửi đối soát | ✅ | HTTP `409` (`customer_portal.statement_not_available`) |
| KH01-02 | PB-59 | Lọc sản lượng theo HĐ/dịch vụ, xem chi tiết kỳ T-1 không lộ trường nội bộ | ✅ | `list=200`; `det=200`; `leakedInternal=False` |
| KH02-01 | PB-60 | Xem `TT-2025-0006` (`Published`), chặn Nháp `TT-2025-0010`, chặn gọi API sửa nội bộ | ✅ | `ok=200`; `draft=409` (`customer_portal.payment_sheet_unavailable`); `edit=401` |
| KH03-01 | PB-63 | Công nợ trên Cổng Tân Cảng đồng bộ ngay sau khi thu tiền ở CN04; chặn khoảng ngày đảo | ✅ | `list=200`; `det=200`; `portalRem=104224000.0`; `badDate=400` |
| KH03-02 | PB-63 | Tài khoản Cổng KH chưa liên kết Khách hàng | ✅ | HTTP `403` (`customer_portal.not_linked`) |
| KH04-01 | PB-64 | Gửi đề nghị đối chiếu công nợ (mã `YC-`, chống trùng), Kế toán xử lý `InProgress -> Resolved` | ✅ | `bad=400/400`; chéo KH `404`; `ok=201/201` (`YC-2026-0002`); khác nội dung `409`; Kế toán `200/400/200`; gửi thêm sau đóng `409`; số dư không đổi `215424000.00` |
| KH05-01 | PB-59/60/63 | Cô lập dữ liệu chéo khách hàng và tách scheme xác thực | ✅ | Hải An mở kỳ/BTT/công nợ Tân Cảng đều `404`; anonymous và token nội bộ đều `401` |

## Chi tiết kịch bản giao diện

| Mã | PB | Màn hình & tài khoản | Kết quả quan sát | Ảnh bằng chứng |
|---|---|---|---|---|
| UI-01 | PB-35, PB-37 | `/san-luong` (`minhhoang`) | Ô chọn Hợp đồng chỉ có 4 HĐ Hiệu lực; hiển thị đủ 4 cảnh báo kiểm tra dữ liệu và danh sách sản lượng kỳ T0 Tân Cảng | [ui-01](evidence/task-100/ui-01-san-luong-nhap-va-kiem-tra.png) |
| UI-02 | PB-38, PB-39 | `/doi-soat-san-luong` (`quanghuy`) | Hiển thị đủ trạng thái đối soát, khóa kỳ, nút xuất PDF/Excel, gửi đối soát, khóa kỳ và bảng cảnh báo chi tiết | [ui-02](evidence/task-100/ui-02-doi-soat-khoa-ky.png) |
| UI-03 | PB-48 | `/doi-soat-san-luong` modal UC-46 (`quanghuy`) | Khi chọn dòng ở kỳ T-1 Tân Cảng đã khóa, hộp thoại cảnh báo rõ `TT-2025-0002 (Đã phát hành)` với hai nút `Dừng` / `Tiếp tục điều chỉnh` | [ui-03](evidence/task-100/ui-03-sua-ky-da-khoa-canh-bao.png) |
| UI-04 | PB-40, PB-41, PB-42 | `/bang-thanh-toan/{id}` (`baongoc`, `TT-2025-0010`) | Bảng Nháp hiển thị dòng dịch vụ, Bảng giá áp dụng, đơn giá, thuế, tổng tiền và nút `Chỉnh sửa`, `Xuất PDF`, `Xuất Excel`, `Gửi đối soát` | [ui-04](evidence/task-100/ui-04-bang-thanh-toan-chi-tiet.png) |
| UI-05 | PB-43 | `/ho-so-cho-duyet/{id}` (`duchung`, `TT-2025-0008`) | Ban Giám đốc thấy nội dung, dòng dịch vụ, lịch sử đối soát và 3 nút `Đồng ý`, `Yêu cầu sửa`, `Từ chối` kèm lưu ý bắt buộc lý do | [ui-05](evidence/task-100/ui-05-duyet-bang-thanh-toan.png) |
| UI-06 | PB-44 | `/bang-thanh-toan/{id}` (`baongoc`, `TT-2025-0011`) | Sau khi ký 2 lượt và phát hành: hiện trạng thái `Đã phát hành`, khối `Công nợ` liên kết sang chi tiết, nút `Tải bản PDF đã ký` và 2 lượt ký `Đã ký` | [ui-06](evidence/task-100/ui-06-phat-hanh-va-cong-no.png) |
| UI-07 | PB-45 | `/bang-thanh-toan/{id}` (`baongoc`, `TT-2026-0002`) | Hồ sơ hủy hiển thị rõ liên kết về bảng gốc `TT-2026-0001`, lý do hủy, 0 dòng dịch vụ và tổng tiền `0,00 đ` | [ui-07](evidence/task-100/ui-07-ho-so-dieu-chinh.png) |
| UI-08 | PB-46, PB-47 | `/cong-no` (`baongoc`) | Tổng hợp phải thu/đã thu/còn nợ/quá hạn theo Khách hàng và 8 khoản Công nợ (gồm `TT-2025-0011` mới phát hành), nhãn `Quá hạn` rõ ràng | [ui-08](evidence/task-100/ui-08-theo-doi-cong-no-va-thanh-toan.png) |
| UI-09 | PB-60 | `/cong-khach-hang/bang-thanh-toan/{id}` (`portal@sotrans-demo.vn`, `TT-2025-0006`) | Chế độ chỉ đọc, hiển thị 3 trục trạng thái (đối soát, phê duyệt, ký), đơn giá tại thời điểm tính, không có nút sửa trực tiếp | [ui-09](evidence/task-100/ui-09-cong-kh-btt.png) |
| UI-10 | PB-64 | `/doi-chieu-cong-no` (`baongoc`) | Kế toán thấy đề nghị `YC-2026-0001` (`Chờ tiếp nhận`) của Hải An gắn `TT-2025-0004` kèm tệp đính kèm | [ui-10](evidence/task-100/ui-10-doi-chieu-cong-no-noi-bo.png) |
| UI-11 | PB-63, PB-64 | `/cong-khach-hang/cong-no` (`portal@haian-demo.vn`) | Hiển thị tổng hợp công nợ, trạng thái `Quá hạn` của `TT-2025-0004`, nhãn `1 đề nghị đối chiếu đang xử lý` và nút gửi đề nghị | [ui-11](evidence/task-100/ui-11-cong-kh-cong-no.png) |
