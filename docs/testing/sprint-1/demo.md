# TASK-13 — Kịch bản demo Sprint 1

> **Bộ E2E của Sprint 1 hiện không chạy được trên `main`.** Từ TASK-24, ứng dụng bỏ đăng nhập giả và ô "Đang đóng vai", chỉ nhận đăng nhập JWT. Tài liệu này là bằng chứng của lần nghiệm thu gốc; muốn chạy lại, xem [run.md](run.md).

Người phụ trách: Hoàn, thực hiện toàn bộ phần kiểm thử và demo của TASK-13 theo phân công đã chốt. Demo trực tiếp cả ba kết quả: **Đồng ý → Đã duyệt**, **Yêu cầu sửa** và **Từ chối**. Mốc ứng dụng nghiệm thu: `main@058e958e345904d6b04b9f170ff68c5a18752d7d`.

## Chuẩn bị

- Chạy backend và Vite ở Development theo [hướng dẫn chạy lại](run.md). Dùng database riêng cho demo; giữ database test tích hợp tách biệt.
- Chuẩn bị [contract.pdf](../../../tests/e2e/fixtures/contract.pdf), một tệp PDF mẫu không có dữ liệu thật.
- Mở `/khach-hang` ở desktop. Đổi Người dùng bằng cách đăng xuất rồi đăng nhập tài khoản seed khác (bản gốc dùng ô Đang đóng vai ở chân sidebar).
- Đi qua **Hồ sơ chờ duyệt** và nút **Mở hồ sơ** để xử lý dữ liệu thật.
- Mỗi lần diễn tập dùng Mã số thuế 10 chữ số chưa tồn tại trong database demo. Dữ liệu do bộ E2E tạo có tiền tố tên `Công ty TASK13`; các mã và Lượt duyệt được lưu trong [evidence/run.json](evidence/run.json).

| Người dùng seed | Vai trò trong demo |
|---|---|
| Nguyễn Minh Anh | Nhân viên Kinh doanh, Người phụ trách Hợp đồng |
| Phạm Quốc Minh | Nhân viên Pháp chế, Người duyệt bước 1 |
| Hoàng Đức Hùng | Giám đốc, Người duyệt bước 2 |
| Trần Văn Bình | Nhân viên Kinh doanh khác, dùng kiểm tra quyền |

## Phần 1 — Đồng ý và hoàn tất duyệt

| Bước | Người dùng / đường đi | Thao tác | Kết quả cần trình bày |
|---|---|---|---|
| 1 | Minh Anh → `/khach-hang` | Để trống form và bấm Lưu | Thông báo thiếu trường bắt buộc; chưa tạo Khách hàng |
| 2 | Minh Anh | Nhập tên, MST mới, địa chỉ, Người đại diện, Người liên hệ, SĐT, email; Lưu | Mã Khách hàng do hệ thống sinh, dữ liệu đã lưu |
| 3 | Minh Anh → Tạo hợp đồng | Nhập tên; bắt đầu `01/12/2026`, kết thúc `30/11/2027`; giá trị `2400000000` VND; hai điều khoản; chọn PDF | Chỉ chọn Khách hàng đang hoạt động |
| 4 | Minh Anh | Lưu nháp, kiểm tra lại nội dung | Mã Hợp đồng do hệ thống sinh; trạng thái **Nháp** |
| 5 | Minh Anh | Gửi duyệt → Xác nhận gửi duyệt | Hợp đồng **Chờ duyệt**, Pháp chế nhận được Hồ sơ |
| 6 | Quốc Minh → Hồ sơ chờ duyệt → Mở hồ sơ | Xem nội dung, tải PDF; Đồng ý → Xác nhận Đồng ý | Bước Pháp chế hoàn thành; Hồ sơ chuyển Ban Giám đốc |
| 7 | Đức Hùng → Hồ sơ chờ duyệt → Mở hồ sơ | Xem tiến độ có Pháp chế đã Đồng ý; Đồng ý → Xác nhận Đồng ý | Lượt duyệt **Đã duyệt**, Hợp đồng **Approved**, các bước đã xong |
| 8 | Đức Hùng | Tải lại trang | Kết quả còn nguyên; chỉ xem, không xử lý lại |

Ghi lại mã Khách hàng, mã Hợp đồng và URL chi tiết của Lượt duyệt. Trạng thái Hợp đồng được đối chiếu thêm bằng `GET /api/v1/contracts/{id}`; nhãn tiến độ trên giao diện thể hiện trạng thái Lượt duyệt.

## Phần 2 — Yêu cầu sửa

1. Minh Anh tạo một Hợp đồng khác, đủ thông tin và PDF, rồi Gửi duyệt.
2. Quốc Minh mở Hồ sơ ở danh sách chờ duyệt, chọn **Yêu cầu sửa**.
3. Để lý do trống hoặc chỉ có khoảng trắng: nút xác nhận bị khóa.
4. Nhập lý do ngắn `Sai giá`, xác nhận. Hiện **Yêu cầu sửa**, lý do và người xử lý được lưu; Hồ sơ giữ đúng Người phụ trách Minh Anh.
5. Tải lại để chứng minh dữ liệu đã lưu. Có thể diễn tập cùng hành động ở bước Giám đốc bằng một Hợp đồng khác: Pháp chế Đồng ý trước, rồi Đức Hùng Yêu cầu sửa.

Sprint 1 dừng ở việc trả Hồ sơ kèm lý do. Chỉnh sửa Hợp đồng thật thuộc PB-17; không yêu cầu trình diễn sửa rồi gửi lại qua giao diện trong phần này.

## Phần 3 — Từ chối

1. Minh Anh tạo một Hợp đồng khác và Gửi duyệt; Quốc Minh Đồng ý để chuyển Ban Giám đốc.
2. Đức Hùng mở Hồ sơ, chọn **Từ chối**. Kiểm tra lý do trống bị chặn.
3. Nhập `Sai giá`, xác nhận. Hiện **Từ chối**, người xử lý, thời điểm và lý do được lưu.
4. Tải lại: Hồ sơ vẫn Từ chối và chỉ xem. Gửi lại qua API dưới danh tính Người phụ trách trả **409**; bộ E2E thực hiện kiểm tra này sau hành động Từ chối thật.
5. Có thể diễn tập thêm Từ chối ngay tại Pháp chế bằng một Hợp đồng khác; kết quả cũng kết thúc Hồ sơ.

## Các tình huống kiểm tra bổ sung

- Bản local trên nhánh TASK-13 có thêm [demo danh sách, mở lại Hợp đồng sau F5 và USD có phần lẻ](local-contract-navigation.md). Trên bản này, mục Hợp đồng mở danh sách; bấm **Tạo hợp đồng** để đến form.
- MST trùng: báo **Khách hàng đã tồn tại**, bấm **Mở hồ sơ cũ** mở đúng Khách hàng và không ghi đè thông tin.
- Ngày bắt đầu sau ngày kết thúc: báo lỗi, chưa lưu Hợp đồng.
- Không có PDF: lưu Nháp được, xác nhận Gửi duyệt bị khóa; gửi thẳng API cũng bị từ chối.
- Gửi lặp: database chỉ có một Lượt duyệt cho Hợp đồng vừa tạo.
- Khách hàng Tạm ngưng: không xuất hiện trong danh sách chọn, API cũng không cho lập Hợp đồng mới.
- Người dùng không thuộc Người duyệt bước hiện tại: không có nút quyết định; API trả 403 khi cố thao tác.
- Danh sách không có Hồ sơ: hiện thông báo rỗng.

## Ranh giới nghiệm thu

Demo kết thúc ở **Đã duyệt**. Ký điện tử, Hiệu lực, thông báo, cấu hình quy trình, so sánh thay đổi từng trường, sửa Hợp đồng và hai người quyết định đồng thời theo [docs/deferred.md](../../deferred.md). Đồng ý không bắt buộc nhận xét; Yêu cầu sửa và Từ chối bắt buộc lý do không rỗng, tối đa 1000 ký tự theo kiểm tra hiện hành.
