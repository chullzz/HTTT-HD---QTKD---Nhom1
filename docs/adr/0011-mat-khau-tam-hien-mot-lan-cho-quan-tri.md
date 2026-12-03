# Mật khẩu tạm hiện một lần cho Quản trị hệ thống, chưa gửi email

UC-23 (bước 5) và UC-08 (bước 7) yêu cầu gửi mật khẩu tạm qua email bằng Outbox, nhưng dự án chưa có Outbox hay dịch vụ email. Khi Quản trị hệ thống Đặt lại mật khẩu (TASK-28), API tạo mật khẩu tạm và **trả về đúng một lần** trong response của `POST /api/v1/users/{id}/reset-password` với header `Cache-Control: no-store`; Quản trị hệ thống chuyển cho nhân viên bằng kênh riêng. Mật khẩu tạm không được ghi vào log, Nhật ký thao tác (`ChangesJson`, `Note`) hay thông báo lỗi; trong database chỉ có bản băm. Giao diện hiển thị mật khẩu một lần và xóa khỏi state khi đóng hộp thoại. Tài khoản bị buộc đổi mật khẩu ở lần đăng nhập kế tiếp (`MustChangePassword`, UC-24).

## Considered Options

- Gửi email qua Outbox ngay: cần xây Outbox, Notification và cấu hình SMTP, vượt phạm vi TASK-28.
- Lưu mật khẩu tạm để xem lại sau: trái yêu cầu không lưu mật khẩu thô (UC-23).

## Consequences

Khi có Outbox, chuyển sang gửi email và bỏ trường `temporaryPassword` khỏi response. Cho tới lúc đó, người có quyền `User.Manage` biết mật khẩu tạm của nhân viên trong lúc nhân viên chưa đổi; việc đặt lại được ghi Nhật ký thao tác (`ResetPassword`) để truy vết.
