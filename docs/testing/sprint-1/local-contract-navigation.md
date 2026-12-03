# Giá trị Hợp đồng và danh sách Kinh doanh

> **Bộ E2E của Sprint 1 hiện không chạy được trên `main`.** Từ TASK-24, ứng dụng bỏ đăng nhập giả và ô "Đang đóng vai", chỉ nhận đăng nhập JWT. Tài liệu này là bằng chứng của lần nghiệm thu gốc; muốn chạy lại, xem [run.md](run.md).

Bản bổ sung TASK-13 ngày 16/11/2026 sửa việc nhập giá trị có phần lẻ, thêm danh sách Hợp đồng và mở lại chi tiết theo URL. Báo cáo `main@058e958` trong [README](README.md) vẫn mô tả lần nghiệm thu gốc; kết quả dưới đây áp dụng cho bản bổ sung này.

## Thay đổi

- Nhập `1234.56` hoặc `1234,56` lưu đúng `1234.56 USD`; gõ từng ký tự cũng giữ đúng giá trị. Số âm, quá hai chữ số thập phân, ký hiệu khoa học hoặc chuỗi có dấu phân cách hàng nghìn bị báo lỗi; nội dung nhập được giữ nguyên.
- `/hop-dong` mở danh sách Hợp đồng, có tìm theo mã/tên Hợp đồng, tên/Mã số thuế Khách hàng và lọc trạng thái.
- Nhân viên Kinh doanh chỉ nhận Hợp đồng mình phụ trách từ API; Trưởng phòng Kinh doanh nhận tất cả Hợp đồng. API danh sách yêu cầu đăng nhập và trả 403 với vai trò ngoài Kinh doanh.
- `/hop-dong/tao-moi` tạo Hợp đồng; lưu xong chuyển sang `/hop-dong/{id}`. Tải lại trang vẫn đọc đúng Hợp đồng từ database. Nút Danh sách hợp đồng và Hủy quay về danh sách thật.
- Trưởng phòng mở Hợp đồng của người khác để xem, không có nút Gửi duyệt. Backend tiếp tục kiểm tra chỉ Người phụ trách được Gửi duyệt.

## Kiểm chứng

Test hồi quy USD đã chạy trước sửa và thất bại với `Expected: 1234.56 / Received: 123456`. Test quyền danh sách trước triển khai thất bại với HTTP 405. Sau sửa, các test này đạt.

- Backend: **131/131**, không bỏ qua; gồm sáu ca mới cho danh sách, phạm vi Người phụ trách/Trưởng phòng, danh sách rỗng và các vai trò không được phép.
- E2E: **15/15**; tám ca nghiệp vụ Sprint 1 và bảy ca mới cho USD, dữ liệu tiền không hợp lệ, tìm/lọc/mở Hợp đồng, F5, đổi Người dùng, tạo/hủy và phiên trình duyệt mới.
- Backend restore theo lockfile, build, format và frontend `npm ci`/build đạt.
- Không thay đổi entity/schema và không tạo migration. Kiểm thử dùng database riêng; giữ nguyên dữ liệu demo của người dùng.

Test mới: [CreateContractTests.cs](../../../backend/tests/Qtkd.Api.Tests/Contracts/CreateContractTests.cs), [contract-navigation.spec.mjs](../../../tests/e2e/specs/contract-navigation.spec.mjs). Chạy lại theo [run.md](run.md), chọn database kiểm thử riêng và đặt `E2E_SOURCE_COMMIT` theo commit thực tế đang chạy. Khi kiểm thử thay đổi chưa commit, ghi rõ là working tree, không gắn nhầm bằng chứng đó cho commit gốc.

## Ảnh kiểm chứng

Trưởng phòng Kinh doanh xem được Hợp đồng của cả Minh Anh và Văn Bình; giá trị USD có phần lẻ được giữ đúng:

![Danh sách Hợp đồng của Trưởng phòng Kinh doanh](evidence/contract-list-manager.png)

Hợp đồng USD sau khi lưu và tải lại trang:

![Hợp đồng USD sau F5](evidence/contract-usd-after-reload.png)

## Demo trực tiếp

1. Chạy backend Development ở cổng 5080, frontend ở cổng 3000 theo [run.md](run.md). Trên máy đang demo, mở `http://127.0.0.1:3000/hop-dong`.
2. Đăng nhập bằng tài khoản `minhanh` (Nguyễn Minh Anh, mật khẩu mẫu trong [README](../../../README.md)). Danh sách chỉ hiển thị Hợp đồng người này phụ trách.
3. Bấm **Tạo hợp đồng**, chọn Khách hàng đang hoạt động, điền tên/ngày/điều khoản, chọn USD và nhập `1234,56`.
4. Bấm **Lưu nháp**. Kiểm tra giá trị hiển thị `1.234,56 USD`, mã Hợp đồng và URL chi tiết.
5. Bấm F5: mã, tên và giá trị giữ nguyên. Bấm **Danh sách hợp đồng**, tìm theo mã, lọc Nháp và mở lại.
6. Đăng xuất, đăng nhập `vanbinh` (Trần Văn Bình): không thấy Hợp đồng vừa tạo; mở trực tiếp URL đó cũng không xem được.
7. Đăng xuất, đăng nhập `thuha` (Lê Thu Hà, Trưởng phòng Kinh doanh): thấy và mở được Hợp đồng của cả Minh Anh và Văn Bình; khi mở Hợp đồng của người khác không có nút Gửi duyệt.

## Phạm vi còn lại

Sửa/xóa Hợp đồng, tải/xóa tệp từ trang Hợp đồng và các phần đã hoãn khác vẫn theo [deferred.md](../../deferred.md). Tải tệp tại Chi tiết Hồ sơ phê duyệt đã có và tiếp tục được kiểm bằng E2E. Xử lý phê duyệt thật qua Hồ sơ chờ duyệt → Mở hồ sơ.
