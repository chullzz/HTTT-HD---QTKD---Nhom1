# Kết quả kiểm thử E2E TASK-101: toàn hệ thống

[TASK-101 (#296)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/296) chạy một Khách hàng mới qua trọn vòng đời: Hợp đồng → Phê duyệt → Ký điện tử → Phụ lục → Bảng giá → Sản lượng → Bảng thanh toán → Công nợ → Thu tiền → Cổng khách hàng. Chạy ngày 28/12/2026 trên `main` tại `ff8840a` cộng hai thay đổi của nhánh này: bản sửa L4 và cấu hình chu kỳ tác vụ đổi trạng thái Hợp đồng.

Đánh giá từng PB: [danh-gia-sprint-4.md](danh-gia-sprint-4.md). Kịch bản demo: [demo.md](demo.md).

## Kết quả

- Playwright `full-system.spec.mjs` đạt **1/1**, 87 giây, trên database seed sạch. Chạy lại trên database đã có dữ liệu cũng đạt. `sprint-three.spec.mjs` và `sprint-two.spec.mjs` vẫn đạt.
- **Sáu ràng buộc kỹ thuật mục 5.5: 4 đạt, 2 đạt một phần.** Phần thiếu là L1 (quyết định duyệt gửi trễ) và L3 (lối vào ký trên giao diện), xem [bảng](#sáu-ràng-buộc-kỹ-thuật-mục-55).
- **Tổng duyệt demo đạt**, đủ 27 bước, lượt cuối không phát sinh lỗi mới. L4 được phát hiện ở lượt đầu.
- **Tìm được 2 lỗi mới:** L4 làm hỏng nút Gửi duyệt Hợp đồng, đã sửa; L5 chờ nhóm quyết định.
- Test tự động: 1.099/1.099 test backend, 108 test Node và 120 test Vitest đều đạt; `dotnet build`, `dotnet format --verify-no-changes` và `npm run build` không có lỗi.

## Chuỗi đã chạy

"UI" là thao tác trên trình duyệt, "API" là gọi HTTP thật.

| Bước | Đã làm | Ca bị chặn đã kiểm |
|---|---|---|
| 1. Khách hàng | UI: tạo Khách hàng. API: đăng ký và kích hoạt tài khoản Cổng khách hàng, tự liên kết theo Mã số thuế | |
| 2. Hợp đồng | UI: lập Hợp đồng kèm PDF, lưu Nháp | |
| 3. Phê duyệt | UI: gửi duyệt. API: Pháp chế rồi Ban Giám đốc Đồng ý; gửi ký ngay sau khi duyệt | Nhân viên khác gửi duyệt: 403. Giám đốc duyệt trước lượt, Người phụ trách tự duyệt: 403. Hai Pháp chế duyệt cùng lúc: một 204, một 409 |
| 4. Ký Hợp đồng | UI: Ban Giám đốc ký trên Dịch vụ ký mô phỏng, Khách hàng ký bằng OTP | Khách hàng khác mở phiên ký: 403 |
| 5. Phụ lục | UI: hủy một Phụ lục lập nhầm; lập và gửi duyệt Phụ lục đổi điều khoản thanh toán, thêm dịch vụ. API: duyệt hai bước. Tới ngày hiệu lực, Hợp đồng gốc nhận điều khoản mới | |
| 6. Bảng giá | UI: lập hai dòng giá, gửi duyệt. API: Ban Giám đốc duyệt, kích hoạt | |
| 7. Sản lượng, khóa kỳ | UI: ghi nhận sản lượng, Khách hàng xác nhận bảng kê. API: dòng thứ hai, gửi đối soát, khóa kỳ | Khóa kỳ hai lần cùng lúc: một 200, một 409 |
| 8. Bảng thanh toán | UI: tính bảng từ kỳ đã khóa. API: lưu. 24 × 1.250.000 (thuế 8%) + 3,5 × 2.000.000 (thuế 10%) = **40.100.000 đồng** | Lưu lại cho cùng kỳ: 409 |
| 9. Bảng giá mới | API: phiên bản 2 tăng giá, hiệu lực từ giữa kỳ, được duyệt và áp dụng | Bảng thanh toán đã lập giữ nguyên đơn giá cũ |
| 10. Đối soát, duyệt | UI: gửi đối soát, Khách hàng xác nhận, Ban Giám đốc Đồng ý. API: Kế toán gửi duyệt | Gửi duyệt khi Khách hàng chưa đồng ý: 409. Kế toán khác gửi duyệt: 403. Phát hành khi chưa ký: 409 |
| 11. Ký, phát hành | UI: gửi ký, hai bên ký, phát hành và tạo Công nợ | Phát hành lần hai: 409 |
| 12. Thu tiền | UI: ghi nhận 15.000.000 đồng; Khách hàng thấy còn nợ 25.100.000 đồng. API: Khách hàng đề nghị đối chiếu, Kế toán trả lời, thu nốt | Hai Kế toán cùng ghi khoản còn lại: một 201, một 400 |
| 13. Tra cứu | API: Khách hàng xem được Hợp đồng kèm Phụ lục, kỳ sản lượng, Bảng thanh toán và Công nợ. Nhật ký Bảng thanh toán có một lần lập, một lần gửi ký, một lần phát hành và đúng hai lần thu tiền | Khách hàng khác xem: 404 cả bốn |

![Khách hàng ký Hợp đồng xong](evidence/task-101/01-ky-hop-dong.png)

![Hợp đồng nhận điều khoản từ Phụ lục](evidence/task-101/02-hop-dong-va-phu-luc.png)

![Ghi nhận sản lượng](evidence/task-101/03-ghi-nhan-san-luong.png)

![Ban Giám đốc duyệt Bảng thanh toán](evidence/task-101/04-duyet-bang-thanh-toan.png)

![Phát hành và tạo Công nợ](evidence/task-101/05-phat-hanh-va-cong-no.png)

![Công nợ trên Cổng khách hàng](evidence/task-101/06-cong-no-tren-cong-khach-hang.png)

![Đã thu đủ](evidence/task-101/07-da-thu-du.png)

## Sáu ràng buộc kỹ thuật mục 5.5

| Ràng buộc | Cách kiểm trong chuỗi | Kết quả |
|---|---|---|
| Double submit | Gửi duyệt Hợp đồng ba lần cùng lúc: một Lượt duyệt. Lưu Bảng thanh toán hai lần cùng khóa: một bảng. Gửi lại đúng Khoản thanh toán: không ghi thêm | ✅ Đạt |
| Race condition khi duyệt | Hai Pháp chế duyệt cùng lúc: người đến sau nhận "đã được xử lý". Khóa kỳ và thu tiền đồng thời cũng chỉ một yêu cầu thắng | ⚠️ Đạt khi hai bước khác người duyệt. Cùng một người duyệt hai bước liền nhau thì còn L1 |
| Event bị mất | Sự kiện ký chuyển sang Đã xử lý ở bước 4. Kiểm riêng ngoài spec: tắt hẳn backend ngay sau khi gửi ký, sự kiện thông báo vẫn Chờ xử lý trong database; bật lại thì được xử lý, Hợp đồng vẫn Đã duyệt ([ghi chép](evidence/task-101/outbox-tat-backend.txt)) | ✅ Đạt cho Ký điện tử; module khác còn hoãn |
| Phân quyền theo ngữ cảnh | Giám đốc có quyền duyệt nhưng chưa tới lượt: 403. Kế toán khác, Kinh doanh khác, Khách hàng khác đều bị chặn | ✅ Đạt |
| Dữ liệu lịch sử đơn giá | Bước 9 và 13: Bảng thanh toán giữ 1.250.000 và 2.000.000 đồng dù phiên bản giá mới đã áp dụng cho kỳ đó | ✅ Đạt |
| Tích hợp ký điện tử | Hợp đồng và Bảng thanh toán đều qua hai lượt ký và callback; nhật ký cho thấy ký xong không đổi trạng thái Hợp đồng | ⚠️ Luồng ký đạt. Ban Giám đốc phải mở phiên ký bằng địa chỉ (L3) |

Lỗi Dịch vụ ký và gửi lại tự động không dựng trong chuỗi, đã có `SigningOutboxWorkerTests`. L1 và L3 mô tả ở [kết quả TASK-73](../sprint-3/task-73-ket-qua.md#lỗi).

## Tổng duyệt demo

Đã diễn đủ các bước của [demo.md](demo.md) trên database seed sạch với cấu hình mặc định. Trình duyệt được điều khiển tự động, mọi thao tác nghiệp vụ đều bấm trên giao diện. Riêng trang ký của Giám đốc phải mở bằng địa chỉ (L3). Theo dõi console và phản hồi HTTP của mọi vai: chỉ có `403` ở `/pricelists` ngay sau khi Giám đốc và Kế toán đăng nhập, là lỗi PB-09 đã biết.

Máy chạy hết khoảng 2 phút nên không cho biết thời lượng trình bày. Nhóm cần tự diễn một lượt để đo giờ.

## Lỗi

### L4. Không gửi duyệt và không hủy được Hợp đồng trên giao diện (PB-03, PB-21, PB-28), đã sửa

- **Thao tác:** mở Hợp đồng hoặc Phụ lục ở Nháp, bấm **Gửi duyệt** hoặc **Hủy hợp đồng**.
- **Thực tế:** hộp thoại không mở, trang không báo gì. Console ghi `setSubmitError is not defined` hoặc `setCancelError is not defined`.
- **Nguyên nhân:** TASK-118 ([#321](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/pull/321)) chuyển thông báo lỗi sang toast và xóa hai biến trạng thái, nhưng `ContractPage.jsx` còn ba chỗ gọi. E2E các sprint trước gửi duyệt Hợp đồng qua API nên không phát hiện.
- **Đã sửa:** bỏ ba lời gọi thừa. `contractPageActions.test.jsx` kiểm cả bốn nút trong CI, và E2E gửi duyệt Hợp đồng, gửi duyệt và hủy Phụ lục qua giao diện. Quét tên chưa khai báo trên toàn bộ `frontend/src` không còn chỗ nào khác.

### L5. Hợp đồng đã tới ngày hiệu lực có thể không gửi ký được (PB-18)

- **Thao tác:** duyệt một Hợp đồng có ngày bắt đầu là hôm nay hoặc trước đó, chờ tác vụ nền chạy (tối đa một giờ, hoặc khi khởi động lại backend), rồi gửi ký.
- **Thực tế:** Hợp đồng đã sang Hiệu lực nên nút Gửi ký điện tử ẩn và API trả 409. Lần gửi đầu chỉ nhận trạng thái Đã duyệt.
- **Nguyên nhân:** Hợp đồng sang Hiệu lực theo ngày, không chờ ký ([ADR 0013](../../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md)).
- **Chưa sửa** vì đổi quy tắc cần nhóm chốt: cho gửi ký cả khi Hiệu lực, hoặc bắt ký xong mới Hiệu lực. Khi demo, gửi ký ngay sau khi duyệt.

## Cách chạy và môi trường

.NET SDK 10.0.405, PostgreSQL 17.5, Node.js 24.18.1, Chrome qua Playwright 1.65.1. Mỗi lượt dùng database riêng, nạp seed Development. Các bước chạy lại: [tests/e2e/README.md](../../../tests/e2e/README.md#toàn-hệ-thống).

E2E đặt `Contracts__LifecycleJobIntervalSeconds=30` để không phải chờ một giờ cho Hợp đồng sang Hiệu lực. Mặc định vẫn là một giờ.
