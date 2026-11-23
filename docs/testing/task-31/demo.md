# Demo và tự kiểm tra TASK-31

## Bản demo đang chạy trên máy này

Mở [Bảng giá](http://127.0.0.1:3008/bang-gia). API chạy cổng 5080; database demo riêng `qtkd_task31_demo_20261124`. Dữ liệu dưới đây đã được chuẩn bị, không phải dữ liệu sản xuất.

Tài khoản mẫu: `minhanh` (Nhân viên Kinh doanh), `duchung` (Ban Giám đốc), `quocminh` (Pháp chế). Mật khẩu mẫu chung `Admin@123`. Chỉ dùng bộ tài khoản này cho local.

## 1. Tạo nhiều Dòng giá

1. Đăng nhập `minhanh`, mở Bảng giá -> Tạo bảng giá.
2. Chọn **TASK-31 · Khách hàng demo tạo mới**; Hợp đồng để trống.
3. Thêm hai dòng **DEMO31-A** và **DEMO31-B**. Đơn vị tính tự hiện, không nhập tùy ý. Nhập giá `125000.50` và `25000`, ghi chú một dòng.
4. Bấm Lưu nháp khi chưa có ngày: phải báo lỗi và giữ hai dòng đã nhập.
5. Nhập ngày bắt đầu `01/02/2027`, ngày kết thúc `31/01/2027`: phải báo ngày bắt đầu sau kết thúc.
6. Sửa ngày bắt đầu thành `01/01/2027`, bấm Lưu nháp: mở chi tiết có mã `BG-...`, phiên bản 1, trạng thái **Nháp màu xám**, hai dòng đúng đơn vị/giá/ghi chú.
7. Có thể chọn Nhóm dịch vụ tương ứng trong form; chi tiết phải hiện đúng tên nhóm. Các dịch vụ demo cùng nhóm mà lookup chọn ban đầu.

## 2. Lỗi đơn giá và Dịch vụ

Thử trên form mới, mỗi lần sửa lỗi rồi thử ca tiếp theo:

| Thao tác | Kết quả đạt |
| --- | --- |
| Giá `0` hoặc `-1` | Lỗi ở đúng Dòng giá, không lưu |
| Giá `1.001` | Lỗi quá 2 chữ số thập phân |
| Hai dòng chọn cùng DEMO31-A | Lỗi Dịch vụ bị lặp |
| Giá `9999999999999999.99` | Lưu được; chi tiết phải hiện chính xác `9.999.999.999.999.999,99` |

API truyền đơn giá dạng chuỗi thập phân để JavaScript không làm tròn mất tiền.

## 3. Báo trùng kỳ

1. Đăng nhập `minhanh`, tạo Bảng giá mới.
2. Chọn **TASK-31 · Khách hàng demo trùng kỳ**, Dịch vụ **DEMO31-A**.
3. Nhập kỳ `01/01/2027`–`31/01/2027`, giá bất kỳ lớn hơn 0, bấm Lưu nháp.
4. Phải báo trùng hiệu lực và hiện mã Bảng giá `BG-2026-0001`; dữ liệu đang nhập được giữ.
5. Đổi kỳ sang `01/02/2027`–`28/02/2027`: lưu được vì không giao kỳ.

Bảng `BG-2026-0001` đã được chuẩn bị ở trạng thái Approved **chỉ bằng setup fixture trong database demo** để thử PRC-03. Đây không phải bằng chứng chức năng phê duyệt đã được xây. Giá Nháp/Chờ duyệt không được coi là giá đã duyệt để kiểm trùng.

## 4. Gửi duyệt và xem bằng Ban Giám đốc

1. Mở Bảng giá Nháp đã tạo ở phần 1, bấm Gửi duyệt.
2. Modal phải hiện quy trình Bảng giá một bước Ban Giám đốc. Xác nhận gửi.
3. Trạng thái chuyển **Chờ duyệt**, có liên kết tiến độ; không còn nút Gửi duyệt. Bấm nhanh nhiều lần không sinh nhiều Lượt duyệt (được kiểm thử thêm bằng API đồng thời).
4. Đăng xuất và xác nhận, đăng nhập `duchung`. Mở Hồ sơ chờ duyệt.
5. Tìm mã bảng bạn vừa tạo, mở chi tiết: phải có đúng Khách hàng, Nhóm dịch vụ, kỳ, hai dòng giá, ghi chú, tệp nếu đã đính kèm, và một bước BGĐ.
6. Đăng nhập `quocminh`: inbox không có Bảng giá chỉ giao cho BGĐ; mở URL chi tiết đó bị từ chối.

Các nút Đồng ý/Từ chối/Yêu cầu sửa và kích hoạt hiệu lực thuộc TASK-34. TASK-31 kết thúc ở gửi và đọc Hồ sơ/tiến độ; các nút chưa hỗ trợ được ẩn.

## Kết quả kiểm tra trước khi bàn giao demo

Ngày 24/11/2026: 252/252 test backend, 33 ca tập trung TASK-31, hai test Node cho định dạng tiền và 19 kiểm tra HTTP trên API chạy thật đều qua. Build frontend và kiểm tra định dạng C# qua. Lượt UI bằng công cụ trình duyệt ngày 23/11 được lưu trong README và ảnh; lượt sửa sau review ngày 24/11 được kiểm bằng API/Node và cần bạn xác nhận trực quan trên demo local.

