# Kết quả kiểm thử E2E TASK-73: chuỗi Sprint 3

[TASK-73 (#197)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/197) chạy chuỗi Cấu hình quy trình → Tạo Phụ lục → Nhập sản lượng → Khóa kỳ → Duyệt → Ban Giám đốc ký → Khách hàng ký trên Cổng khách hàng. Chạy ngày 28/12/2026 trên `main` tại `7f13ad9`. Task này không sửa mã nguồn ứng dụng.

Kiểm thử chức năng từng PB nằm ở TASK-72 ([PR #322](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/pull/322)). Kịch bản demo: [demo.md](demo.md).

## Kết quả

- Playwright `sprint-three.spec.mjs` đạt **1/1**, 67 giây, trên database seed sạch. Chạy lại trên database đã có dữ liệu cũng đạt.
- **Tìm được 3 lỗi**, xem [Lỗi](#lỗi).
- **19/24 User Story Sprint 3 đủ điều kiện đóng.** Năm US chưa đủ: PB-12 (L1), PB-19 và PB-20 (L3), PB-55 và PB-57 (O1 của TASK-72).
- Test tự động: 1.098/1.098 test backend, 108 test Node và 116 test Vitest đều đạt tại `7f13ad9`; `dotnet build`, `dotnet format --verify-no-changes` và `npm run build` không có lỗi. Test backend chia ba phần, mỗi phần một database riêng.

## Chuỗi đã chạy

Hợp đồng `HD-2025-0006` (Tân Cảng) là Hồ sơ gốc xuyên suốt. "UI" là thao tác trên trình duyệt, "API" là gọi HTTP thật.

| Bước | Đã làm | Ca bị chặn đã kiểm |
|---|---|---|
| 1. Cấu hình quy trình | UI: tạo và kích hoạt phiên bản mới của quy trình Phụ lục. API: thêm ba bước Pháp chế, Rà soát rủi ro, Ban Giám đốc | Thêm bước vào phiên bản đang kích hoạt: 409 |
| 2. Hồ sơ đang duyệt | API: Phụ lục gửi trước khi đổi quy trình vẫn theo phiên bản cũ, sau đó bị Từ chối; Hợp đồng gốc không đổi | Từ chối thiếu lý do: 400 |
| 3. Tạo Phụ lục | UI: đổi Thời hạn và Điều khoản thanh toán, đính kèm PDF, lưu Nháp | |
| 4. Nhập sản lượng | API: ghi nhận một dòng kèm chứng từ | Kinh doanh nhập: 403. Kỳ trước ngày hiệu lực Hợp đồng: 400 |
| 5. Đối soát và khóa kỳ | API: gửi đối soát kèm hạn. UI: Khách hàng xác nhận, Trưởng phòng Khai thác khóa kỳ; Kế toán được báo; kỳ đã khóa tính được Bảng thanh toán | Khóa khi khách hàng chưa đồng ý: 409. Nhân viên Khai thác khóa: 403. Lập Bảng thanh toán trước khi khóa: 400. Sửa sản lượng sau khi khóa: 409 |
| 6. Duyệt Phụ lục | API: hai bước đầu. UI: Pháp chế xem so sánh, Ban Giám đốc Đồng ý | Người gửi (Kinh doanh, không có quyền duyệt) gọi duyệt: 403. Ban Giám đốc duyệt trước lượt: 403. Hai Pháp chế duyệt cùng lúc: một 204, một 409. Gửi ký khi chưa duyệt: 409 |
| 7. Ký lần một | UI: Kinh doanh gửi ký, Ban Giám đốc ký trên Dịch vụ ký mô phỏng. API: Khách hàng từ chối | Người khác ký thay: 403. Khách hàng khác mở phiên: 403. Từ chối thiếu lý do: 400. Từ chối hai lần: 409 |
| 8. Gửi lại | API: gửi lại với người ký khác, hủy phiên, gửi lại đúng người. UI: Ban Giám đốc ký lại | Người không phụ trách gửi lại: 403. Hủy thiếu lý do: 400 |
| 9. Khách hàng ký | UI: mở từ Hồ sơ chờ xử lý, trang tải PDF, tích đã xem, nhập OTP, ký xong. Phụ lục vẫn Đã duyệt, Phiên ký là Ký thành công | OTP sai: 400, phiên giữ nguyên. Gửi lại phiên đã ký: 409 |
| 10. Tra cứu và đề nghị | API: Khách hàng thấy Phụ lục dưới Hợp đồng gốc, gửi đề nghị thay đổi và nhận mã `YC-…` | Khách hàng khác xem Hợp đồng: 404 |

![Kích hoạt quy trình mới](evidence/task-73/01-kich-hoat-quy-trinh.png)

![Khóa kỳ sản lượng](evidence/task-73/02-khoa-ky-san-luong.png)

![Pháp chế so sánh Phụ lục với Hợp đồng gốc](evidence/task-73/03-phap-che-so-sanh-phu-luc.png)

![Ban Giám đốc ký](evidence/task-73/04-ban-giam-doc-ky.png)

![Khách hàng ký xong](evidence/task-73/05-khach-hang-ky-xong.png)

Khung PDF màu đen trong ảnh là do trình duyệt chạy tự động không vẽ PDF.

## Lỗi

### L1. Quyết định duyệt gửi trễ được tính cho bước kế tiếp (PB-12, APR-02)

- **Khi nào xảy ra:** một người là Người duyệt của hai bước liền nhau.
- **Cách tái hiện:**
  1. Quy trình có bước 1 theo Vai trò Nhân viên Pháp chế, bước 2 chỉ định `quocminh`.
  2. `quocminh` mở Hồ sơ khi đang ở bước 1.
  3. `thitrang` Đồng ý bước 1.
  4. `quocminh`, vẫn ở màn hình cũ, bấm Đồng ý.
- **Mong đợi:** 409, báo "Bước duyệt này đã được xử lý".
- **Thực tế:** 204, bước 2 được ghi là `quocminh` đã duyệt dù người này chưa xem Hồ sơ ở bước 2. Tái hiện được bằng API ở cả hai lần thử, lần sau tại `7f13ad9`.
- **Nguyên nhân:** `POST /api/v1/approvals/{instanceId}/decision` chỉ nhận quyết định và lý do, không nhận bước mà người dùng đang xem. `ApprovalService.ActAsync` luôn áp cho bước hiện tại.
- **Hướng sửa:** gửi kèm bước đang xem, trả 409 khi khác bước hiện tại.
- **Quy trình seed không gặp lỗi này**, vì Pháp chế và Ban Giám đốc là hai nhóm người khác nhau.

### L2. Khung kiểm tra số liệu hiện số của kỳ khác (PB-37)

- **Thực tế:** trong ảnh khóa kỳ, kỳ E2E có 1 dòng nhưng khung Kiểm tra tính hợp lệ ghi 4 dòng, là số của kỳ được chọn trước đó.
- **Nguyên nhân (theo code):** `ProductionValidationPanel.jsx` không hủy yêu cầu cũ khi đổi kỳ, nên phản hồi về muộn của kỳ trước ghi đè kỳ đang xem. `ProductionReconciliationPage.jsx` (`loadStatementDetail`) có cùng cách viết, nên bảng kê cũng có thể bị ghi đè.
- **Cách tránh tạm:** bấm Làm mới, hoặc đợi trang tải xong rồi mới chọn kỳ.

### L3. Giao diện nội bộ thiếu lối vào ký và nút hủy phiên ký (PB-19, PB-20)

- **Giám đốc:** không có menu, danh sách hay nút nào dẫn tới `/ky-dien-tu/{mã phiên}`. Màn hình ký chạy đúng, nhưng phải gõ địa chỉ. Khách hàng thì có nút "Mở trang ký điện tử" trên Cổng khách hàng.
- **Người phụ trách:** không có nút Hủy phiên ký đang chờ. API `cancel` chạy đúng (E2E bước 8) nhưng giao diện chưa gọi. Khi phiên đã bị hủy, từ chối hoặc thất bại thì nút Gửi ký điện tử dùng lại được, nên vẫn gửi lại và đổi người ký được trên giao diện.
- **Cách tránh tạm khi demo:** lấy địa chỉ phiên ký bằng lệnh trong [demo.md](demo.md#lấy-địa-chỉ-phiên-ký).

## Đối chiếu User Story Sprint 3

Mọi task con đang gắn với các US đã đóng. Scrum Master đóng US theo cột cuối.

| US | Điều kiện nghiệm thu | Bằng chứng | Đủ điều kiện đóng |
|---|---|---|---|
| PB-12 (#138) | Chỉ đến người duyệt khi bước trước đã Đồng ý; đúng người bước hiện tại; người gửi không tự duyệt | E2E bước 6; người gửi có quyền duyệt vẫn bị chặn: `Submitter_cannot_approve_or_act_on_their_own_submitted_instance` | ❌ Chưa |
| | Hai người cùng xử lý thì chỉ ghi nhận người đầu | E2E bước 6 đạt khi hai bước khác người duyệt; sai khi trùng người (L1) | |
| PB-14 (#139) | Toàn bộ | TASK-72 | ✅ |
| PB-15 (#140), PB-16 (#141) | Toàn bộ | TASK-72; E2E bước 1 | ✅ |
| PB-18 (#142) | Chỉ gửi hồ sơ đã duyệt; chọn được người ký | E2E bước 6, 7; đổi người ký ở bước 8 | ✅ |
| | Dịch vụ ký lỗi thì tự gửi lại, hồ sơ giữ Đã duyệt | `Send_keeps_session_pending_with_outbox_retry_and_contract_approved_when_provider_fails`, `Processor_retries_with_exponential_backoff_and_succeeds_without_changing_approved_contract` | |
| PB-19 (#143) | Chỉ người được chỉ định ký; xem lại văn bản; lưu kết quả | E2E bước 7 đạt khi mở thẳng địa chỉ phiên ký; giao diện chưa có lối vào (L3) | ❌ Chưa |
| PB-20 (#144) | Hủy có lý do; đổi người ký; giữ kết quả duyệt | E2E bước 8 đạt; giao diện chưa có nút hủy (L3) | ❌ Chưa |
| | Gửi lại khi hết hạn hoặc lỗi | E2E gửi lại phiên bị từ chối và bị hủy; phiên lỗi: `Processor_marks_session_failed_with_clear_reason_and_notifies_owner_when_retries_exhausted` và trạng thái được gửi lại trong `InternalSigningApiTests` | |
| PB-21 (#145) | Hợp đồng Hiệu lực không xóa được, chỉ chuyển Đã hủy | E2E: `DELETE` trả 405. Hủy: `Active_contract_cannot_be_hard_deleted_and_cancels_to_cancelled_with_audit_log_and_outbox`, và một lần gọi API tay ngoài spec trên `HD-2025-0010` | ✅ |
| | Bắt buộc lý do; hết hạn thì không hủy được | E2E: 400 và 409 | |
| PB-22 (#146) | Hồ sơ mới theo quy trình mới, hồ sơ đang duyệt theo quy trình cũ | E2E bước 1, 2, 6 | ✅ |
| PB-27 (#147) | Toàn bộ | E2E bước 3; đủ bốn loại thay đổi ở TASK-72 | ✅ |
| PB-28 (#148) | Toàn bộ | TASK-72 | ✅ |
| PB-29 (#149) | Toàn bộ | E2E bước 2, 6; Yêu cầu sửa ở TASK-72 | ✅ |
| PB-30 (#150) | Toàn bộ | E2E bước 6; Từ chối và Yêu cầu sửa ở TASK-72 | ✅ |
| PB-35 (#158) | Nhập tay; chỉ nhập khi Hợp đồng hiệu lực | E2E bước 4; nhập Excel ở TASK-72 | ✅ |
| PB-36 (#159) | Toàn bộ | TASK-72; E2E bước 5 chặn sửa sau khóa | ✅ |
| PB-38 (#160) | Toàn bộ | E2E bước 5; xuất bảng kê và báo sai ở TASK-72 | ✅ |
| PB-39 (#161) | Toàn bộ | E2E bước 5 | ✅ |
| PB-53 (#151) | Toàn bộ | E2E bước 9; danh sách rỗng ở TASK-72 | ✅ |
| PB-54 (#152) | Toàn bộ | E2E bước 5; TASK-72 | ✅ |
| PB-55 (#153) | Các ô còn lại | TASK-72 | ❌ Chưa |
| | Phản hồi chuyển đến bộ phận phụ trách | Đã lưu và giao đúng người, nhưng chưa có màn hình nội bộ để đọc (O1, TASK-72) | |
| PB-56 (#154) | Toàn bộ | E2E bước 10; TASK-72 | ✅ |
| PB-57 (#155) | Các ô còn lại | TASK-72 | ❌ Chưa |
| | Yêu cầu chuyển cho nhân viên Kinh doanh | E2E bước 10 tạo được mã; chưa có màn hình nội bộ để đọc (O1, TASK-72) | |
| PB-61 (#156) | Toàn bộ | E2E bước 7, 9; chặn người không được chỉ định: `Customer_cannot_sign_before_director_round_or_when_not_designated_signer_or_on_non_signing_sessions` | ✅ |
| PB-62 (#157) | Toàn bộ | E2E bước 7, 8; đề nghị gửi lại: `Customer_resend_request_requires_reason_works_on_failed_session_preserves_approval_and_is_idempotent` | ✅ |

## Cách chạy và môi trường

.NET SDK 10.0.405, PostgreSQL 17.5, Node.js 24.18.1, Chrome qua Playwright 1.65.1. Mỗi lượt dùng database riêng, nạp seed Development. Các bước chạy lại: [tests/e2e/README.md](../../../tests/e2e/README.md#sprint-3).

Spec Sprint 2 cũng chạy lại và đạt 1/1 tại `14218d6`, sau khi chuyển hàm gọi API dùng chung sang `tests/e2e/support/api.mjs`.
