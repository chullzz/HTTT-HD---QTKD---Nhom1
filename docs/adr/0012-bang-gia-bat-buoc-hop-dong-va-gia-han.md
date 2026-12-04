# Bảng giá gắn Hợp đồng và gia hạn qua phiên bản kế tiếp

Theo quyết định của người dùng trong TASK-43, Bảng giá bắt buộc gắn một Hợp đồng đã duyệt hoặc có hiệu lực của Khách hàng, với đầy đủ ngày bắt đầu và kết thúc. Khoảng hiệu lực Bảng giá nằm trong khoảng hiệu lực Hợp đồng, kể cả hai ngày biên. Quyết định này cụ thể hóa đề bài mục 3 bước 3 và thay cách chọn Hợp đồng tùy chọn trong UC-29, PB-31 trước đây.

Một Hợp đồng có nhiều Bảng giá và nhiều phiên bản Bảng giá. Các ràng buộc chống trùng thời gian theo Khách hàng và Dịch vụ tiếp tục áp dụng. Tạo, sửa, tạo phiên bản, gửi duyệt và quyết định duyệt đều kiểm tra lại Hợp đồng và thời hạn.

Gia hạn Bảng giá tạo phiên bản Nháp kế tiếp, giữ Dịch vụ và đơn giá, bắt đầu vào ngày sau ngày kết thúc bản cũ. Nhân viên chọn ngày kết thúc mới trong thời hạn Hợp đồng và gửi Ban Giám đốc duyệt như phiên bản thông thường. Cách này giữ lịch sử phê duyệt và đơn giá của Bảng thanh toán đã lập. Bảng giá Hết hiệu lực cũng có thể làm nguồn tạo phiên bản kế tiếp khi Hợp đồng còn hợp lệ.

Cảnh báo trong ứng dụng xuất hiện trên trang Bảng giá từ 14 ngày trước ngày hết hạn, tính theo ngày Việt Nam, khi Hợp đồng còn thời hạn dài hơn và còn Dịch vụ chưa có giá đã duyệt tiếp nối ngay ngày hôm sau. Cảnh báo giữ lại sau hạn tới khi Hợp đồng kết thúc hoặc có giá tiếp nối đủ các Dịch vụ. Phiên bản Nháp/Chờ duyệt được dẫn tới để tiếp tục xử lý. Nhân viên thấy Bảng giá mình phụ trách, Trưởng phòng thấy toàn bộ. Cảnh báo được tính từ dữ liệu hiện tại khi mở trang và làm mới mỗi phút, với lựa chọn gia hạn hoặc tạo Bảng giá mới cùng Hợp đồng.

## Dữ liệu trước quyết định

Các Bảng giá cũ thiếu Hợp đồng vẫn tra cứu được để giữ lịch sử. Muốn gửi duyệt lại phải chọn Hợp đồng hợp lệ và sửa thời hạn ở bản Nháp. Dữ liệu đã duyệt thiếu Hợp đồng cần được Kinh doanh lập Bảng giá hợp lệ thay thế. Cột liên kết tiếp tục nullable để đọc dữ liệu cũ. Các đường ghi nghiệp vụ áp dụng ràng buộc mới.

PB-31 trên GitHub còn nội dung cũ tại thời điểm triển khai. Nghiệm thu bổ sung của quyết định này được ghi tại ADR và test trong nhánh Task-43, chờ cập nhật issue khi công bố thay đổi.
