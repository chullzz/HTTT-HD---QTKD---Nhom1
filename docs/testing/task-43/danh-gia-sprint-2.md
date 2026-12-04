# Đánh giá Sprint 2

Ngày kiểm thử: 03/12/2026, trên code của `main` (`e35e1fa`) cộng PR #133, database trống. Chuỗi trong [#105](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/105) **chạy thông từ đầu đến cuối** trên giao diện thật theo [kịch bản demo](README.md).

**Mục tiêu Sprint: 19 User Story, 51 điểm. Đạt đủ nghiệm thu: 16 User Story, 41 điểm.** Còn PB-09, PB-13 và PB-34 cần sửa trước khi đóng.

TASK-42 (#104) chưa xong, nên kết quả dưới đây là căn cứ để báo Scrum Master, chưa thay cho kiểm thử chức năng chi tiết.

## Kết quả từng User Story

"Chạy thật" là thao tác qua giao diện hoặc API trong lần kiểm thử này. "Test" là phần chỉ dựa vào test tự động có sẵn.

| PB | Nội dung | Kết quả | Ghi chú |
|---|---|---|---|
| PB-07 | Đăng nhập | Đạt | Chạy thật, gồm cả cổng khách hàng |
| PB-08 | Tài khoản nhân viên | Đạt | Tạo, chặn email trùng, lọc phòng ban: chạy thật |
| PB-09 | Phân quyền theo vai trò | **Chưa đạt** | Người không dùng được Bảng giá vẫn thấy menu (lỗi 3) |
| PB-10 | Danh mục dịch vụ | Đạt | Dịch vụ đã dùng không xóa được: chạy thật. Sửa và ngưng dùng: test |
| PB-11 | Sửa Khách hàng | Đạt | Nhật ký có giá trị cũ và mới |
| PB-13 | Tự động ghi nhật ký | **Chưa đạt** | Tạo Hợp đồng và sửa bản Nháp không được ghi (lỗi 2). Hủy và ký Hợp đồng chưa có chức năng để kiểm |
| PB-17 | Sửa Hợp đồng chưa duyệt | Đạt | Chạy thật |
| PB-23 | Tạm ngưng, mở lại Khách hàng | Đạt | Chạy thật |
| PB-24 | Khóa, mở khóa tài khoản | Đạt | Khóa xong phiên cũ mất hiệu lực ngay |
| PB-25 | Đặt lại mật khẩu | Đạt | Bắt buộc đổi ở lần đăng nhập sau |
| PB-26 | Đổi mật khẩu | Đạt | Chạy thật |
| PB-31 | Tạo Bảng giá | Đạt | Chặn ngày sai và trùng kỳ |
| PB-32 | Sửa Bảng giá chưa duyệt | Đạt | Bị từ chối, sửa, gửi lại: chạy thật. Khóa khi đã tính tiền: test |
| PB-33 | Phiên bản Bảng giá | Đạt | Thay phiên bản cũ: chạy thật. Bảng thanh toán giữ giá cũ: chưa có màn hình để kiểm |
| PB-34 | Ban Giám đốc duyệt giá | **Chưa đạt** | Bảng giá có thể áp dụng trước ngày bắt đầu (lỗi 1) |
| PB-49 | Tra cứu nhật ký | Đạt | Đủ bốn bộ lọc; tra theo mã còn thiếu dòng (lỗi 2) |
| PB-50 | Xuất Bảng giá PDF | Đạt | Chạy thật |
| PB-52 | Đăng ký dịch vụ | Đạt | Chạy thật |
| PB-58 | Khách hàng xem giá | Đạt | Chỉ thấy giá của mình, có lịch sử phiên bản |

## Lỗi cần sửa

Xếp theo thứ tự nên sửa. Bốn lỗi đầu ảnh hưởng nghiệp vụ.

**1. Bảng giá áp dụng sai thời điểm (PB-34, PRC-04).**
- `vanbinh` không phụ trách Bảng giá nhưng kích hoạt được bảng giá bắt đầu 01/03/2027 ngay ngày 03/12/2026, làm bảng giá đang áp dụng bị thay thế. Nguyên nhân: API `activate` và `activate-due` nhận ngày `asOf` do người gọi gửi lên.
- Nhật ký lại ghi người kích hoạt là `minhanh`, vì luôn lấy người tạo Bảng giá.
- Ngược lại, Bảng giá bắt đầu hôm nay phải chờ tác vụ nền, tối đa 1 giờ sau khi duyệt, và không trước 7 giờ sáng vì ngày tính theo giờ UTC.
- **Đề xuất:** bỏ `asOf` khỏi hai API; duyệt xong mà đã tới ngày thì kích hoạt ngay; tính ngày theo giờ Việt Nam; ghi đúng người thực hiện, hoặc hệ thống nếu là tác vụ nền. File: `PriceListsController`, `PriceListApprovalHandler`, `PriceListOperations`.

**2. Nhật ký thiếu và sai (PB-13, UC-02, đề bài mục 4.10).**
- Tạo Hợp đồng và sửa Hợp đồng Nháp không có dòng nhật ký nào.
- Tra theo mã `HD-2026-0002` chỉ ra 1 dòng, vì các bước gửi duyệt và phê duyệt không lưu mã Hồ sơ.
- Gửi lại sau Yêu cầu sửa bị ghi là "Nháp → Chờ duyệt".
- Danh sách lẫn dòng kỹ thuật như `ApprovalInstanceStep`, `Notification`.
- **Đề xuất:** ghi nhật ký khi tạo và sửa Nháp; lưu mã và trạng thái thật của Hồ sơ ở mỗi bước duyệt; ẩn dòng kỹ thuật. File: `AuditLogInterceptor`, `ApprovalService`, `AuditLogsController`.

**3. Menu không khớp quyền thật (PB-09).**
- Giám đốc, Kế toán và Quản trị thấy menu Bảng giá, được đưa vào đó ngay sau khi đăng nhập, rồi bị chặn.
- **Đề xuất:** nhóm chốt ba vai này có được xem Bảng giá không. Có thì API kiểm theo quyền `PriceList.View`; không thì bỏ quyền này khỏi vai trò mẫu.

**4. Khách hàng kích hoạt tài khoản sớm thì không bao giờ xem được dữ liệu (PB-07, PB-58).**
- Hệ thống chỉ liên kết lúc kích hoạt. Kích hoạt trước khi Kinh doanh tạo hồ sơ thì tài khoản bị kẹt, và chưa có màn hình để Kinh doanh liên kết tay.
- **Đề xuất:** khi Kinh doanh tạo Khách hàng, tự liên kết tài khoản đã kích hoạt có cùng mã số thuế, như quy tắc của [ADR 0010](../../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md).

**5. Lỗi nhỏ.**
- Danh sách Bảng giá hiện ngày `03T00:00:00+00:00/12/2026`. Cắt phần giờ trước khi định dạng (`PriceListPage`).
- Quản trị không mở sớm được tài khoản bị tạm khóa do sai mật khẩu 5 lần. Cho phép mở khóa xóa luôn thời hạn tạm khóa.
- Database chặn sửa và xóa từng dòng nhật ký nhưng chưa chặn lệnh `TRUNCATE`. Thêm trigger cho lệnh này.

## Câu hỏi nghiệp vụ cần nhóm chốt

| Câu hỏi | Hiện tại | Đề xuất |
|---|---|---|
| Bảng giá có được vượt thời hạn Hợp đồng không? | Được: tạo được bảng giá năm 2030 cho Hợp đồng hết hạn 2027 | Chặn, trừ khi có phụ lục gia hạn |
| Bảng giá có bắt buộc gắn Hợp đồng không? | Không bắt buộc | Bắt buộc, theo đề bài mục 3 (đã ghi trong [deferred](../../deferred.md#bảng-giá)) |
| PB-50 là xuất PDF hay gửi cho Khách hàng? | Chỉ xuất PDF | Giữ xuất PDF cho Sprint 2; gửi làm cùng phần thông báo |
