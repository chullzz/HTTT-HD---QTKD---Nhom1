# Tài khoản khách hàng tách khỏi Người dùng nội bộ

PB-07 và UC-07.1/UC-07.2 yêu cầu người đại diện hoặc người liên hệ của Khách hàng tự đăng ký, kích hoạt qua email và đăng nhập một cổng riêng để xem Hợp đồng, Bảng giá của Khách hàng mình. Người này không phải nhân viên Công ty ABC: không thuộc Phòng ban, không có Vai trò, không dùng chung Quyền nội bộ. [TASK-24.1 (#106)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/106) triển khai phần này.

## Quyết định

**Tách bảng.** Tài khoản khách hàng nằm ở bảng `customer_accounts`, không thêm cột hay giá trị vào `users`. Mỗi bản ghi giữ email đăng nhập, mật khẩu băm, thông tin doanh nghiệp khai lúc đăng ký, trạng thái `PendingVerification`/`Active`/`Locked` và `CustomerId` liên kết 1:1 với Khách hàng. Tách bảng giúp mọi truy vấn nội bộ (`users` theo Phòng ban, Vai trò, Quyền) không vô tình trả về khách hàng, và ngược lại.

**Phiên dùng chung bảng, khác scheme.** Phiên của cả hai loại tài khoản nằm trong `user_sessions`, phân biệt bằng `UserType`; nhân viên có `UserId`, khách hàng có `CustomerAccountId` với `UserType = CustomerPortal`. Cổng khách hàng đăng ký scheme xác thực riêng `CustomerPortal`, cùng khóa ký JWT với scheme mặc định nhưng kiểm tra thêm `UserType`, Phiên còn hiệu lực và trạng thái Tài khoản khách hàng. Nhờ vậy token khách hàng bị từ chối ở mọi endpoint nội bộ và token nhân viên bị từ chối ở API Cổng khách hàng mà không phải thêm điều kiện vào từng controller.

**Phạm vi dữ liệu theo phiên.** Code Cổng khách hàng không nhận mã khách hàng từ tham số yêu cầu; mọi truy vấn Hợp đồng, Bảng giá lấy `CustomerId` từ `ICurrentCustomer`. Tài khoản chưa liên kết Khách hàng nhận lỗi `customer_portal.not_linked` thay vì danh sách rỗng, để giao diện phân biệt "chưa liên kết" với "không có dữ liệu".

**Liên kết khi kích hoạt.** Khi Tài khoản khách hàng kích hoạt thành công, hệ thống tìm Hồ sơ Khách hàng theo Mã số thuế đã khai lúc đăng ký. Nếu có đúng một Khách hàng chưa gắn tài khoản khác thì tự liên kết 1:1; nếu chưa có hoặc đã bị chiếm thì Tài khoản vẫn Hoạt động nhưng chưa liên kết, nhân viên Kinh doanh xử lý sau.

**Kích hoạt qua email.** Đăng ký tạo Tài khoản ở trạng thái Chờ xác thực cùng token kích hoạt có hạn; đăng nhập trước khi kích hoạt bị chặn với mã `customer_account.pending_verification` và có thể gửi lại email (token cũ mất hiệu lực). Môi trường phát triển dùng `IActivationEmailSender` bản ghi log và trả đường dẫn kích hoạt về giao diện; gửi email thật hoãn theo [docs/deferred.md](../deferred.md).

## Considered Options

- **Thêm `users.user_type = Customer` và dùng chung bảng.** Ít bảng hơn nhưng mọi truy vấn nhân viên phải lọc thêm, Vai trò/Phòng ban trở thành nullable, và rủi ro lộ dữ liệu nội bộ cho khách hàng cao hơn. Đã loại.
- **Dùng chung scheme xác thực, thêm kiểm tra `UserType` trong từng endpoint.** Dễ quên một endpoint là hở; phải sửa `IdentityModule.ValidateSessionAsync` và rà soát toàn bộ controller. Đã loại.
- **Cấp JWT bằng khóa ký khác cho khách hàng.** Cô lập mạnh hơn nhưng thêm khóa, thêm cấu hình và thêm đường xoay khóa mà chưa có yêu cầu. Chọn cùng khóa, tách bằng scheme và claim.
- **Bắt nhân viên Kinh doanh xác nhận liên kết trước khi dùng.** Đúng quy trình chặt nhưng chặn khách hàng tự phục vụ; phiên bản này tự liên kết theo Mã số thuế và ghi phần xác nhận vào `deferred.md`.

## Consequences

- `customer_accounts` và `user_sessions` đã có đủ cột từ migration trước, nên TASK-24.1 không cần migration mới. Thêm cột cho Tài khoản khách hàng về sau phải đi kèm migration riêng.
- Trùng email và trùng Mã số thuế được kiểm tra ở tầng code trong cùng transaction đăng ký, chưa đặt unique index trên `customer_accounts`; hai request đồng thời hiếm gặp có thể lọt qua và cần bổ sung ràng buộc khi làm nhiều tài khoản.
- Quan hệ 1:1 nghĩa là một Khách hàng chỉ có một Tài khoản khách hàng; nhiều người liên hệ dùng chung tài khoản. Mở rộng thành nhiều tài khoản phải sửa cả ràng buộc dữ liệu lẫn phạm vi dữ liệu theo phiên.
- Nhật ký thao tác nhận diện người thực hiện Cổng khách hàng qua claim `customerAccountId`; báo cáo nội bộ phải tách hai loại chủ thể khi thống kê.
- Token vẫn lưu ở `localStorage` như ứng dụng nội bộ; chuyển sang cookie HttpOnly là việc của giai đoạn triển khai thật, đã ghi trong [docs/deferred.md](../deferred.md).
