# Ghi nhớ đăng nhập và tự đăng xuất sau 30 phút không thao tác

**Trạng thái — Đã chấp nhận.** Phần backend triển khai ở TASK-110 (#260), thuộc PB-68 (#251, Sprint 4); phần giao diện, nơi lưu token và bộ đếm không thao tác thuộc task frontend tiếp theo của PB-68.

## Bối cảnh

1. Đặc tả `UC-07.3 A1` ([docs/suc/suc01-16.md](../suc/suc01-16.md)) yêu cầu tự động đăng xuất sau 30 phút không thao tác chuột hoặc bàn phím.
2. User Story `PB-68` (#251) yêu cầu cả màn hình đăng nhập nội bộ lẫn Cổng khách hàng có tùy chọn **Ghi nhớ đăng nhập** (mặc định không chọn):
   - Không chọn: đóng trình duyệt là hết phiên; không thao tác 30 phút thì tự đăng xuất.
   - Có chọn: mở lại trình duyệt trong 30 ngày vẫn còn đăng nhập.
3. Hai quy tắc này mâu thuẫn nếu áp `UC-07.3 A1` cho cả phiên đã chọn ghi nhớ đăng nhập, vì người dùng chọn ghi nhớ 30 ngày sẽ vẫn bị đăng xuất sau 30 phút rời máy.

## Quyết định

1. **Lưu lựa chọn trên `user_sessions`.** Thêm cột `remember_me` (`boolean NOT NULL DEFAULT false`) vào bảng `user_sessions`, dùng chung cho cả Tài khoản nội bộ (`InternalUser`) và Tài khoản khách hàng (`CustomerPortal`) theo [ADR 0010](0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md).
2. **Tham số `rememberMe` khi đăng nhập.** `POST /api/v1/auth/login` và `POST /api/v1/customer-portal/auth/login` nhận trường tùy chọn `rememberMe` (mặc định `false` để tương thích ngược với client hiện có). Response đăng nhập và làm mới token trả kèm `rememberMe` để frontend chọn đúng cơ chế lưu trữ và bộ đếm không thao tác.
3. **Thời hạn refresh token cấu hình qua `JwtOptions`.**
   - `rememberMe = false`: dùng `JwtOptions.RefreshTokenLifetimeDays` (mặc định **7 ngày**).
   - `rememberMe = true`: dùng `JwtOptions.RememberMeRefreshTokenLifetimeDays` (mặc định **30 ngày**).
   - Access token giữ nguyên `JwtOptions.AccessTokenLifetimeMinutes` (mặc định **60 phút**) và luôn được kiểm tra đối chiếu với bản ghi `user_sessions` trên máy chủ.
   - Giá trị `RefreshTokenLifetimeDays` và `RememberMeRefreshTokenLifetimeDays` phải lớn hơn `0` khi khởi động ứng dụng.
4. **Xoay vòng token giữ nguyên lựa chọn.** Khi gọi `POST /api/v1/auth/refresh-token` hoặc `POST /api/v1/customer-portal/auth/refresh-token`, phiên mới kế thừa `RememberMe` từ phiên cũ và tính lại thời hạn refresh token tương ứng; phiên cũ bị thu hồi ngay.
5. **Miễn tự đăng xuất 30 phút cho phiên ghi nhớ.** Quy tắc tự đăng xuất sau 30 phút không thao tác (`UC-07.3 A1`) **chỉ áp dụng cho phiên không ghi nhớ (`rememberMe = false`)**. Phiên ghi nhớ (`rememberMe = true`) **không** áp dụng `UC-07.3 A1`.
6. **Thu hồi phiên thống nhất.** Đăng xuất (`UC-07.3`), khóa tài khoản (`UC-22`), đặt lại mật khẩu (`UC-23`) và đổi mật khẩu (`UC-24` — thu hồi mọi phiên khác, giữ phiên hiện tại) áp dụng giống hệt cho cả hai loại phiên, không phân biệt `RememberMe`.

## Phương án đã cân nhắc

- **Áp tự đăng xuất 30 phút cho cả phiên ghi nhớ:** mâu thuẫn trực tiếp với nghiệm thu "mở lại trình duyệt trong 30 ngày vẫn còn đăng nhập" của PB-68.
- **Kéo dài thời hạn access token lên 30 ngày khi ghi nhớ:** tăng rủi ro khi access token bị lộ và trái cơ chế kiểm tra phiên ngắn hạn; giữ access token 60 phút và kéo dài refresh token an toàn hơn.
- **Chỉ truyền `rememberMe` ở client mà không lưu vào `user_sessions`:** khi xoay vòng refresh token sẽ mất lựa chọn ban đầu và không phân biệt được hai loại phiên khi rà soát/kiểm thử backend.

## Hệ quả

- Backend thêm đúng một migration (`AddUserSessionRememberMe`) bổ sung cột `remember_me` mặc định `false`, tương thích hoàn toàn với các phiên đang tồn tại.
- API đăng nhập và làm mới token của cả nội bộ lẫn Cổng khách hàng tương thích ngược khi client không gửi `rememberMe`.
- Frontend của PB-68 sẽ đảm nhận checkbox Ghi nhớ đăng nhập (mặc định không chọn), tách lưu trữ (`sessionStorage` cho phiên không ghi nhớ / `localStorage` cho phiên ghi nhớ) và bộ đếm tự đăng xuất 30 phút chỉ bật khi `rememberMe = false`.
- Trên máy dùng chung, người dùng chọn Ghi nhớ đăng nhập có thể giữ phiên tới 30 ngày nếu không chủ động đăng xuất; đăng xuất, khóa tài khoản hoặc đổi mật khẩu vẫn thu hồi ngay trên máy chủ.

## Tài liệu liên quan

- [ADR 0010](0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md) (Tài khoản khách hàng tách khỏi Người dùng nội bộ)
- [ADR 0011](0011-mat-khau-tam-hien-mot-lan-cho-quan-tri.md) (Mật khẩu tạm hiện một lần cho Quản trị hệ thống)
- [UC-07.2 Đăng nhập](../sequence-diagram/uc-07.2-login.md), [UC-07.3 Đăng xuất](../sequence-diagram/uc-07.3-logout.md)
- [Đặc tả UC-07.2, UC-07.3](../suc/suc01-16.md)
- [Bảng truy vết yêu cầu](../requirements-traceability.md)
