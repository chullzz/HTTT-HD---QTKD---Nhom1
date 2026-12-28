# Báo cáo bổ sung chức năng 4.1, 4.8, 4.9

Ngày 28/12/2026. Phạm vi: ba nhóm chức năng của [đề bài](de-bai.md) đang ở mức "Một phần".

## Tóm tắt

| Mục | Trước đây thiếu | Đã bổ sung | Nghiệp vụ | Vai trò sử dụng |
|---|---|---|---|---|
| 4.1 Khách hàng | Nhân viên không có trang tra cứu mọi hồ sơ theo khách hàng | Trang **Hồ sơ theo khách hàng** | Hợp đồng, Phụ lục, Bảng giá, Bảng thanh toán | Nhân viên và Trưởng phòng Kinh doanh; Kế toán, Pháp chế, Khai thác, Giám đốc xem phần được phép |
| 4.8 Ký điện tử | Giám đốc không có lối vào ký | Trang **Hồ sơ chờ ký** | Hợp đồng, Phụ lục, Bảng thanh toán | Giám đốc |
| 4.8 Ký điện tử | Không có nút hủy phiên ký | Phần **Phiên ký điện tử** trên trang chi tiết, có nút Hủy và Gửi lại | Hợp đồng, Phụ lục | Nhân viên Kinh doanh phụ trách hồ sơ |
| 4.8 Ký điện tử | Như trên | Như trên, chỉ có nút Hủy | Bảng thanh toán | Nhân viên Kế toán lập bảng |
| 4.9 Thông báo | Thông báo đã lưu nhưng không có nơi đọc | Chuông có số chưa đọc và trang **Thông báo** | Mọi nghiệp vụ có sinh thông báo | Mọi người dùng nội bộ |

Không đổi cấu trúc cơ sở dữ liệu, không có migration.

## 4.1 Tra cứu hồ sơ theo khách hàng

Chọn một khách hàng để thấy ba bảng: hợp đồng và phụ lục, bảng giá, bảng thanh toán. Có ô lọc theo mã, tên, hợp đồng, người phụ trách. Trang chi tiết khách hàng có thêm nút "Tra cứu hồ sơ".

| Vai trò | Thấy gì |
|---|---|
| Nhân viên, Trưởng phòng Kinh doanh | Cả ba nhóm. Hồ sơ không được mở chi tiết thì chỉ hiện mã, trạng thái, thời hạn và người phụ trách; giá trị hợp đồng và tổng tiền hiện "—" |
| Kế toán, Giám đốc | Cả ba nhóm, mở được hợp đồng và bảng thanh toán |
| Pháp chế, Khai thác | Hợp đồng và phụ lục |

Lưu ý phân quyền: Nhân viên Kinh doanh nay thấy bảng giá do đồng nghiệp lập (mã, phiên bản, thời hạn, không có đơn giá) và biết bảng thanh toán nào tồn tại (không có số tiền). Quyền mở chi tiết giữ nguyên như cũ.

## 4.8 Ký điện tử

- **Giám đốc**: trang "Hồ sơ chờ ký" chỉ liệt kê hồ sơ đang tới lượt ký của chính người đăng nhập. Bấm "Mở để ký" để vào trang ký.
- **Người phụ trách hồ sơ**: xem trạng thái phiên, từng lượt ký, lý do dừng và các phiên trước. Hủy phiên bắt buộc nhập lý do.
- **Sau khi hủy**: hợp đồng và phụ lục giữ nguyên kết quả phê duyệt; bảng thanh toán chuyển sang Yêu cầu sửa và phải duyệt lại (PAY-07).
- **Gửi lại**: hợp đồng đã Hiệu lực có nút "Gửi lại phiên ký" với cùng người ký. Hồ sơ còn Đã duyệt dùng nút "Gửi ký điện tử" sẵn có để chọn lại người ký.

## 4.9 Thông báo

- Chuông ở góc trên hiện số chưa đọc, tự cập nhật mỗi phút.
- Trang Thông báo lọc được Tất cả hoặc Chưa đọc, đánh dấu từng tin hoặc tất cả, và mở thẳng hồ sơ liên quan.
- Mỗi người chỉ đọc và đánh dấu được thông báo của mình.

## Cách xem thử

Chạy ứng dụng theo [README](../README.md), đăng nhập bằng tài khoản mẫu:

| Tài khoản | Vai trò | Việc làm thử |
|---|---|---|
| `minhanh` | Nhân viên Kinh doanh | Mở "Hồ sơ theo khách hàng", chọn Tân Cảng Sài Gòn. Mở hợp đồng HD-2025-0006, bấm "Hủy phiên ký" |
| `duchung` | Giám đốc | Mở "Hồ sơ chờ ký", mở HD-2025-0005 để ký |
| `thuhuong` | Nhân viên Kế toán | Mở bảng thanh toán đang ký do mình lập, bấm "Hủy phiên ký" |
| Bất kỳ | | Bấm chuông, đánh dấu đã đọc |

## Kiểm tra

- Backend: 1132 test đạt, gồm test mới cho phân quyền tra cứu, danh sách chờ ký và thông báo.
- Frontend: 112 test hàm và 162 test giao diện đạt; build thành công.
- Đã thao tác trên trình duyệt với ba vai trò Nhân viên Kinh doanh, Giám đốc, Kế toán trên cơ sở dữ liệu mẫu riêng.

## Còn thiếu

1. **4.9 vẫn chưa đủ theo đề.** Hệ thống chưa tạo thông báo cho: hồ sơ chờ duyệt; kết quả duyệt hợp đồng, phụ lục, bảng giá; hợp đồng và bảng giá sắp hết hạn. Các tin loại này đang thấy là dữ liệu mẫu.
2. Cổng khách hàng chưa có màn hình đọc thông báo.
3. Hợp đồng đã Hiệu lực chưa đổi được người ký khi gửi lại phiên ký.

Các mục này ghi ở [deferred.md](deferred.md).
