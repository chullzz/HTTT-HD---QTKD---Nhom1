# Hướng dẫn nghiệm thu Sprint 3: duyệt động, Phụ lục và ký điện tử

Kịch bản nghiệm thu cho các PB của Sprint 3, viết ở [TASK-71 (#195)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/195). TASK-72 và TASK-73 dùng file này khi kiểm thử cuối sprint.

Nội dung nghiệp vụ không chép lại ở đây. Mỗi kịch bản dẫn link tới UC, sequence diagram và dòng tương ứng trong [bảng truy vết](../../requirements-traceability.md).

## Cách viết kịch bản

Mỗi kịch bản là một dòng trong bảng, theo các cột cố định sau:

| Cột | Nội dung |
| --- | --- |
| Mã KB | Mã theo nhóm, ví dụ `KB-DD-01` |
| PB / ô nghiệm thu | PB và ô nghiệm thu mà kịch bản đáp ứng |
| Rule | Mã rule hoặc mục đề bài |
| Vai trò, tài khoản seed | Vai trò thực hiện và tài khoản có sẵn trong seed |
| Điều kiện trước | Dữ liệu và trạng thái cần có trước khi chạy |
| Các bước | Các bước thao tác, dẫn link UC và sequence |
| Kết quả mong đợi | Kết quả phải thấy được trên giao diện hoặc dữ liệu |
| Ca âm (phải bị chặn) | Thao tác sai và cách hệ thống phải chặn |

Quy tắc:

- Mọi ô nghiệm thu của PB trong nhóm phải có ít nhất một kịch bản.
- Dùng seed có sẵn: [TASK-52 (#173)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/173) cho Loại hồ sơ và quy trình Phụ lục; [TASK-62 (#183)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/183) cho phiên ký và Outbox. Không tạo seed mới.
- Mỗi người chỉ viết dưới heading của nhóm mình.

## KB-DD: Cấu hình duyệt động

[TASK-71.1 (#227)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/227). PB-14 (#139), PB-15 (#140), PB-16 (#141), PB-22 (#146). Rule APR-04, mục 4.7, mục 5.5 "Race condition khi duyệt".

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |

## KB-HD: Hủy Hợp đồng, lập Phụ lục

[TASK-71.2 (#228)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/228). PB-21 (#145), PB-27 (#147), PB-28 (#148). Rule CTR-06, CTR-07, mục 4.3.

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |

## KB-DP: Duyệt Phụ lục, Gửi ký

[TASK-71.3 (#229)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/229). PB-29 (#149), PB-30 (#150), PB-18 (#142). Rule APR-04, APR-05, PAY-06.

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |

## KB-KY: Ký điện tử, Outbox, Khách hàng ký

[TASK-71.4 (#230)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/230). PB-19 (#143), PB-20 (#144), PB-61 (#156), PB-62 (#157). Rule APR-06, APR-07, PAY-07, mục 4.8, mục 5.5 "Event bị mất" và "Tích hợp ký điện tử".

Tài liệu: [UC-17, UC-18](../../suc/suc17-32.md), [UC-60, UC-61](../../suc/suc49-66.md); sequence [UC-17](../../sequence-diagram/uc-17-director-electronic-signing.md), [UC-18](../../sequence-diagram/uc-18-cancel-resend-signing-session.md), [UC-60](../../sequence-diagram/uc-60-customer-electronic-signing.md), [UC-61](../../sequence-diagram/uc-61-customer-decline-request-resend.md), [Outbox Worker](../../sequence-diagram/signing-outbox-worker.md); [ADR 0015 (đề xuất)](../../adr/0015-shared-electronic-signing-session.md).

Dữ liệu dùng chung:

- Seed TASK-62 (`EsignDevSeed`, chỉ chạy ở Development) có 5 Phiên ký trên Hợp đồng, luồng hai lượt Ban Giám đốc → Khách hàng, người phụ trách `minhanh`:

  | Phiên ký | Hợp đồng, Khách hàng | Trạng thái | Ghi chú |
  | --- | --- | --- | --- |
  | `…0001` | HD-2025-0005, Hải An | Chờ gửi ký | `OutboxEvent` tạo giao dịch đang `Pending` |
  | `…0002` | HD-2025-0006, Tân Cảng | Ký thất bại | Hết 3 lần thử gửi; `OutboxEvent` `Failed` |
  | `…0003` | HD-2025-0006, Tân Cảng | Đang ký | Gửi lại từ `…0002`; Ban Giám đốc đã ký, chờ lượt Khách hàng |
  | `…0004` | HD-2025-0007, Tân Cảng | Hủy ký | Hủy để đổi người ký phía Khách hàng |
  | `…0005` | HD-2025-0007, Tân Cảng | Ký thành công | Gửi lại từ `…0004`, đủ hai lượt |

  ID đầy đủ có dạng `51000000-0000-0000-0000-00000000000x`.
- Tài khoản nội bộ dùng mật khẩu seed `Admin@123`: `duchung` (Giám đốc), `minhanh` và `vanbinh` (Nhân viên Kinh doanh), `thuha` (Trưởng phòng Kinh doanh).
- Seed chưa có Tài khoản khách hàng. Trước các kịch bản phía Khách hàng, đăng ký Tài khoản khách hàng trên Cổng khách hàng ([UC-07.1](../../suc/suc01-16.md)) với Mã số thuế của Tân Cảng `0315800101` (hoặc Hải An `0201900202` cho ca âm) rồi kích hoạt; hệ thống tự liên kết theo Mã số thuế ([ADR 0010](../../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md)).
- Kết quả ký đến từ Dịch vụ ký điện tử mô phỏng của TASK-63 (#184). Khi cần tạo callback chủ động, dùng mock webhook Development của TASK-62: `POST /api/v1/dev/esign/mock-webhook/build-payload` với `sessionId`, `roundOrder`, `outcome` (`Signed`, `Declined`, `Failed`, `Expired`), rồi gửi `rawPayload` tới `callbackPath` kèm header `X-Esign-Signature` mà endpoint trả về.
- Outbox retry theo mục `Outbox` của `appsettings.Development.json`: tối đa 3 lần thử, chờ 5 giây, nhân 2 mỗi lần, tối đa 60 giây.
- Seed không reset dữ liệu đã đổi. Kịch bản làm đổi trạng thái phiên (KB-KY-03, 04, 08, 10) chạy trên database vừa tạo lại.
- Bảng thanh toán ký lỗi hoặc bị hủy chưa có kịch bản: chờ [#232](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/232) thống nhất tài liệu với đề bài 5.3.

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |
| KB-KY-01 | PB-19: xem lại văn bản trước khi ký; kết quả ký được lưu lại | APR-06 | Giám đốc `duchung` | Phiên `…0001` đã sang Đang ký sau khi Outbox Worker tạo giao dịch (KB-KY-06, nhánh 3a), lượt 1 thuộc `duchung` | 1) Mở Hồ sơ chờ ký HD-2025-0005. 2) Xem PDF, phiên bản và tiến độ Lượt ký. 3) Chọn Ký, xác thực trên Dịch vụ ký điện tử. 4) Dịch vụ gửi callback `Signed` cho lượt 1. 5) Mở lại Phiên ký. ([UC-17](../../suc/suc17-32.md) luồng chính) | Bước 2 hiển thị đúng PDF đã gửi ký. Sau callback: lượt 1 lưu kết quả và thời điểm ký, phiên giữ Đang ký và mở lượt 2 cho Khách hàng, có nhật ký và thông báo. Trạng thái Hợp đồng không đổi | Gửi lại callback cùng `eventId`: phản hồi `duplicate`, dữ liệu không đổi |
| KB-KY-02 | PB-19: chỉ người được chỉ định mới ký được | APR-06, 5.5 Phân quyền theo ngữ cảnh | `thuha`, `minhanh`, `duchung` | Phiên `…0003` (Đang ký, lượt hiện tại là Khách hàng) | 1) `thuha` mở Hồ sơ HD-2025-0006. 2) `duchung` mở cùng Hồ sơ. 3) Gọi thẳng API ký của lượt hiện tại bằng phiên đăng nhập của `duchung` và `minhanh`. ([UC-17](../../suc/suc17-32.md) A4.1) | Bước 1–2 chỉ xem được tài liệu và tiến độ, không có nút Ký hay Từ chối ký | **Ký sai quyền:** người không phải người ký của lượt hiện tại gọi API ký bị từ chối, Phiên ký và Lượt ký không đổi |
| KB-KY-03 | PB-19: kết quả ký được lưu lại; PB-20: hồ sơ vẫn giữ kết quả đã duyệt | APR-06, PAY-07, APR-07 | `minhanh` (xem kết quả) | Phiên ở Đang ký như sau KB-KY-01 | 1) Gửi callback `Failed` (hoặc `Expired`) cho lượt hiện tại kèm lý do. 2) `minhanh` mở mục Phiên ký của Hồ sơ. ([UC-17](../../suc/suc17-32.md) A7.1) | Phiên chuyển Ký thất bại, hiện lý do và gợi ý gửi lại; người phụ trách nhận thông báo. Hợp đồng giữ trạng thái `Approved`, không phải duyệt lại | Callback sai chữ ký (sửa header `X-Esign-Signature`) bị từ chối, không ghi trạng thái |
| KB-KY-04 | PB-20: hủy được yêu cầu ký đang chờ (có lý do); hồ sơ vẫn giữ kết quả đã duyệt | PAY-07, APR-07 | `minhanh` (người phụ trách), `vanbinh` | Phiên `…0003` Đang ký | 1) `minhanh` mở mục Phiên ký của HD-2025-0006. 2) Chọn Hủy phiên ký, nhập lý do, xác nhận. ([UC-18](../../suc/suc17-32.md) bước 3–4) | Phiên chuyển Hủy ký kèm lý do, lượt còn lại không ký được nữa, có nhật ký và thông báo người ký. Hợp đồng giữ kết quả duyệt | Hủy không nhập lý do: bị chặn. `vanbinh` (không phụ trách Hồ sơ) hủy: bị chặn |
| KB-KY-05 | PB-20: gửi lại được khi hết hạn hoặc lỗi; đổi được người ký | PAY-07, APR-07, 5.5 Double submit | `minhanh` | Phiên `…0003` đã Hủy ký ở KB-KY-04 | 1) Chọn Gửi lại, đổi người ký phía Khách hàng (họ tên, email), xác nhận. 2) Bấm Gửi lại hai lần liên tiếp. 3) Chờ Outbox Worker xử lý. ([UC-18](../../suc/suc17-32.md) bước 5–8, A5.1, A7) | Tạo đúng một phiên mới Chờ gửi ký, liên kết phiên cũ, Lượt ký dùng người ký mới. Phiên cũ giữ nguyên lịch sử. Worker tạo giao dịch thì phiên mới sang Đang ký | Gửi lại từ phiên `…0002` (Ký thất bại) khi Hồ sơ đang có phiên hoạt động: bị chặn, hiển thị phiên hiện có. Gửi lại từ phiên Ký thành công `…0005`: bị chặn, hướng dẫn lập Phụ lục |
| KB-KY-06 | PB-20: gửi lại được khi lỗi; hồ sơ vẫn giữ kết quả đã duyệt | APR-07, 5.5 Event bị mất | `minhanh` (xem kết quả) | Phiên `…0001` Chờ gửi ký có `OutboxEvent` `Pending`. Dịch vụ ký điện tử mô phỏng đang lỗi tạm thời | 1) Để Outbox Worker chạy qua các lần thử. 2) Theo dõi `outbox_events` và Phiên ký. 3a) Khôi phục dịch vụ trước lần thử cuối. 3b) Chạy lại từ đầu, giữ dịch vụ lỗi đến hết lượt thử. ([Outbox Worker](../../sequence-diagram/signing-outbox-worker.md)) | Mỗi lần lỗi: `RetryCount` tăng, mốc thử tiếp giãn cách; phiên giữ Chờ gửi ký, Hợp đồng giữ `Approved`. 3a: phiên sang Đang ký, sự kiện xong, không tạo giao dịch trùng (cùng `Idempotency-Key`). 3b: phiên Ký thất bại kèm lý do, sự kiện `Failed`, người phụ trách được báo và gửi lại được theo KB-KY-05 | **E-Sign lỗi rồi retry:** lỗi dịch vụ không làm đổi kết quả duyệt và không làm mất sự kiện; worker không gửi lại sự kiện đã xong |
| KB-KY-07 | PB-20: hồ sơ vẫn giữ kết quả đã duyệt | APR-07, 5.5 Event bị mất | `minhanh` (người nhận thông báo) | Có sự kiện thông báo chờ gửi sau khi phiên đổi trạng thái (KB-KY-03 hoặc KB-KY-04). Module Thông báo lỗi tạm thời | 1) Để worker gửi thông báo khi Thông báo đang lỗi. 2) Khôi phục, chờ lần thử tiếp. ([Outbox Worker](../../sequence-diagram/signing-outbox-worker.md)) | Lỗi gửi thông báo không đổi trạng thái Phiên ký và kết quả duyệt; sự kiện được thử lại, người nhận nhận đúng một thông báo | Lỗi thông báo làm rollback kết quả ký hoặc duyệt: không được xảy ra |
| KB-KY-08 | PB-61: chỉ ký được phiên gửi cho đúng người ký; xem lại hồ sơ trước khi ký; ký thành công cập nhật trạng thái và lưu kết quả/thời điểm ký; trạng thái phiên ký tách khỏi trạng thái phê duyệt | APR-06, 5.5 Tích hợp ký điện tử | Tài khoản khách hàng của Tân Cảng | Phiên `…0003` Đang ký, lượt 2 của Khách hàng; Tài khoản khách hàng Tân Cảng đã kích hoạt | 1) Đăng nhập Cổng khách hàng, mở Hồ sơ chờ ký HD-2025-0006. 2) Xem PDF và phiên bản. 3) Xác nhận ký, xác thực OTP/token. 4) Dịch vụ gửi callback `Signed` cho lượt 2. ([UC-60](../../suc/suc49-66.md) luồng chính) | Lượt 2 lưu kết quả và thời điểm ký, phiên sang Ký thành công; Khách hàng và người phụ trách nhận thông báo. Trạng thái phê duyệt của Hợp đồng không đổi, trạng thái ký xem ở Phiên ký | Tài khoản khách hàng của Hải An mở Phiên ký của Tân Cảng: bị từ chối. OTP sai: báo lỗi, lượt chưa ký, cho thử lại. Liên kết ký hết hạn: không ký được, hướng dẫn đề nghị gửi lại (UC-61) |
| KB-KY-09 | PB-61: xem lại hồ sơ trước khi ký | 5.5 Tích hợp ký điện tử | Tài khoản khách hàng Tân Cảng | Phiên `…0005` Ký thành công | 1) Mở Hồ sơ HD-2025-0007 trên Cổng khách hàng. ([UC-60](../../suc/suc49-66.md) A4) | Hiển thị đã ký, không có thao tác ký | Ký lại Hồ sơ đã ký hoặc ký trên phiên bản PDF cũ: không ghi nhận |
| KB-KY-10 | PB-62: chỉ thao tác trên phiên đang chờ ký; từ chối phải nhập lý do; ghi nhận từ chối; hồ sơ giữ kết quả phê duyệt và được xử lý tiếp | PAY-07, APR-07 | Tài khoản khách hàng Tân Cảng; `minhanh` | Phiên `…0003` Đang ký, lượt 2 của Khách hàng | 1) Khách hàng mở Phiên ký, chọn Từ chối ký. 2) Gửi không có lý do. 3) Nhập lý do, gửi. 4) `minhanh` mở thông báo và mục Phiên ký. ([UC-61](../../suc/suc49-66.md)) | Bước 2 bị yêu cầu bổ sung lý do. Bước 3: phiên chuyển Hủy ký, lưu lý do và nhật ký, có sự kiện hủy giao dịch và thông báo. Bước 4: `minhanh` thấy lý do và gửi lại được theo KB-KY-05. Hợp đồng giữ kết quả duyệt | **Khách hàng từ chối ký:** từ chối trên phiên Ký thành công `…0005` hoặc gửi trùng yêu cầu: không đổi trạng thái, hiển thị trạng thái hiện tại |
| KB-KY-11 | PB-62: ghi nhận yêu cầu gửi lại; hồ sơ giữ kết quả phê duyệt và được xử lý tiếp | PAY-07, APR-07 | Tài khoản khách hàng Tân Cảng; `minhanh` | Phiên `…0002` Ký thất bại (hoặc phiên Đang ký đã hết hạn) | 1) Khách hàng chọn Đề nghị gửi lại, nhập lý do, gửi. 2) Gửi lại cùng yêu cầu lần nữa. 3) `minhanh` mở thông báo. ([UC-61](../../suc/suc49-66.md), [UC-18](../../suc/suc17-32.md) A5.2) | Đề nghị và lý do được lưu gắn phiên, Khách hàng thấy Đã tiếp nhận; trạng thái phiên không đổi; lần gửi thứ hai trả kết quả đã lưu. `minhanh` nhận thông báo và xử lý qua UC-18 | Đề nghị gửi lại trên phiên Ký thành công: không nhận yêu cầu |
