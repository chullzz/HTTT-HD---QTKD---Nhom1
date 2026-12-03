# TASK-05 cung cấp giao diện mô phỏng PB-01 đến PB-06 để chuẩn bị tích hợp backend

Ghi lại ngày 09/11/2026 từ tài liệu giao diện Sprint 1 trước khi dọn Spec Kit. [TASK-05 (#13)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/13) xây dựng các màn hình và tương tác mẫu để nhóm thống nhất luồng làm việc trước khi các task nghiệp vụ nối backend. Phạm vi này giúp thử các trạng thái giao diện độc lập trong khi backend được phát triển theo từng module.

**Trạng thái (03/12/2026): đã thay thế một phần.** Trang mô phỏng `/phe-duyet-ho-so`, `approvalStore.js`, đăng nhập giả và ô Đang đóng vai đã gỡ; phê duyệt dùng dữ liệu thật tại `/ho-so-cho-duyet`. Các đoạn đánh dấu **(Lịch sử)** dưới đây mô tả bản mô phỏng TASK-05 đã bỏ, không còn mô tả code hiện tại. Quy tắc nghiệp vụ trong ADR 0004–0006 vẫn là ràng buộc.

## Màn hình và tương tác được giữ lại

- **PB-01, `/khach-hang`**: form tạo Khách hàng, chi tiết sau khi lưu, thông báo thiếu thông tin và trùng Mã số thuế, cùng hành động mở hồ sơ cũ hoặc tạo Hợp đồng cho Khách hàng. Các trường bắt buộc khi tích hợp theo PB-01 và use case được issue triển khai dẫn tới.
- **PB-02, `/hop-dong`**: chọn Khách hàng đang hoạt động, nhập thời hạn, giá trị, loại tiền, điều khoản và Tệp đính kèm; minh họa lỗi ngày bắt đầu sau ngày kết thúc; lưu Nháp trước khi Gửi duyệt. Quy tắc dữ liệu nằm trong [CONTEXT.md](../../CONTEXT.md).
- **PB-03, popup Gửi duyệt**: tóm tắt mã, tên, Khách hàng, giá trị, thời hạn và lộ trình Pháp chế → Ban Giám đốc. Hủy giữ trạng thái Nháp; xác nhận chuyển Chờ duyệt và khóa nút trong khi xử lý để chặn bấm lặp.
- **PB-04, `/ho-so-cho-duyet`**: danh sách, tìm kiếm, lọc, chỉ số tóm tắt và trạng thái rỗng. Người duyệt chỉ thấy Hồ sơ thuộc bước mình có thẩm quyền; Người phụ trách theo dõi Hồ sơ của mình. (Lịch sử) Bấm xử lý mở đúng Hồ sơ tại `/phe-duyet-ho-so`, có nội dung, Tệp đính kèm mô phỏng và lịch sử ý kiến.
- **(Lịch sử) PB-05 và PB-06, `/phe-duyet-ho-so`**: Pháp chế Đồng ý để chuyển Ban Giám đốc; Ban Giám đốc Đồng ý ở bước cuối để chuyển Đã duyệt. Yêu cầu sửa và Từ chối mở popup nhập lý do. Quyền xử lý theo người đang đóng vai; Quản trị hệ thống chỉ theo dõi. Người đã Gửi duyệt bị loại khỏi Người duyệt theo ADR 0006.
- **Yêu cầu sửa và gửi lại**: Hồ sơ trả đúng Người phụ trách. (Lịch sử) Khi dùng phần mô phỏng sửa/gửi lại, giữ mã và lịch sử, mở lượt mới từ bước Pháp chế theo ADR 0004. Việc triển khai sửa Hợp đồng thật vẫn theo phạm vi PB-17 trong [docs/deferred.md](../deferred.md).

## Quyết định triển khai bản mô phỏng

Các trang dùng React, Vite và Tailwind, theo màu sắc, typography và bố cục desktop trong [DESIGN.md](../../DESIGN.md). Trang mới đăng ký tại `frontend/src/routes.jsx`; popup dùng component chung. Mục tiêu thiết kế của bản mô phỏng là tải trang dưới một giây và phản hồi tương tác dưới 100 ms, được xác minh khi kiểm thử thay vì suy ra từ tài liệu.

(Lịch sử) State dùng chung trong `frontend/src/services/approvalStore.js` lưu vào localStorage để chuyển trang hoặc tải lại vẫn giữ nội dung và kết quả duyệt. Dữ liệu mock, preset và danh sách Tệp đính kèm mô phỏng phục vụ kiểm thử giao diện TASK-05. Các task tích hợp thay phần lưu trữ và thao tác tương ứng bằng backend theo các ADR nghiệp vụ.

(Lịch sử) Đăng nhập giả và chuyển vai chỉ hoạt động trong môi trường dev. Sidebar và trang phải hiển thị cùng Người dùng hiện tại. Ngoài dev, trang phê duyệt hiển thị trạng thái chưa đăng nhập và store chặn thao tác dưới danh tính giả; đăng nhập thật thuộc PB-07.

Popup lý do của bản mô phỏng dùng ngưỡng tối thiểu 10 ký tự để minh họa kiểm tra bắt buộc. Quy tắc nghiệp vụ bắt buộc nhập lý do theo ADR 0004 và điều kiện nghiệm thu PB-05/PB-06; việc thay đổi ràng buộc khi tích hợp phải được đối chiếu với các nguồn này.

## Consequences

Review TASK-05 kiểm tra màn hình, vai trò đang đóng, trạng thái, popup và sự liên tục của luồng mock. Việc nghiệm thu API, tải tệp thật, giao dịch, ràng buộc dữ liệu và các test backend thuộc issue triển khai tương ứng. Backend phê duyệt vẫn tuân thủ ADR 0005–0006 với cấu hình quy trình là dữ liệu và trạng thái Hồ sơ cập nhật trong cùng transaction.
