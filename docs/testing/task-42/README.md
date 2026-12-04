# Kiểm thử chức năng TASK-42 — Quản trị hệ thống, Tài khoản, Danh mục dịch vụ, Khách hàng & Bảng giá

Nguồn yêu cầu: [TASK-42 #104](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/104) và 16 PB liên kết (bảng bên dưới); đặc tả UC-07.1 đến UC-07.3, UC-08 đến UC-11, UC-21 đến UC-24, UC-29 đến UC-32, UC-49, UC-51, UC-57 trong [docs/suc/](../../suc/). Kịch bản API chạy ngày 03/12/2026 trên `main` tại commit `e35e1fa` (Task-36); kịch bản giao diện UI-02, UI-03 chạy lại ngày 04/12/2026 trên `main` tại commit `33c1e4b` (#133, đã bỏ trang Thẩm định & Phê duyệt). #133 không đổi backend nên kết quả API giữ nguyên. Nhánh kiểm thử không sửa mã nguồn.

## Kết quả

- **149 kịch bản** (gồm 6 kịch bản giao diện): **143 đạt**, **1 lỗi** (PB09-07), **5 quan sát** (ghi nhận hành vi, không phải ô nghiệm thu).
- **Lỗi so với điều kiện nghiệm thu: 1.** PB09-07 — vai trò tự tạo có quyền `PriceList.View` thấy menu Bảng giá nhưng `GET /api/v1/pricelists` trả 403; Kế toán, Giám đốc, Quản trị (vai trò seed có quyền này) cũng bị 403 và đăng nhập xong vẫn được chuyển về `/bang-gia`. Chi tiết ở [O1](#quan-sát-và-ranh-giới). Các điểm đáng chú ý khác ghi ở mục [Quan sát và ranh giới](#quan-sát-và-ranh-giới); điểm nào đã nằm trong `docs/deferred.md` được dẫn tới đúng mục.
- Bộ test tự động của repo cùng lúc: `dotnet restore --locked-mode`, `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test` xanh (**451/451 test backend**, không bỏ qua); `npm ci` và `npm run build` ở `frontend` xanh.

| PB | Tên | Kịch bản | Đạt | Lỗi | Quan sát |
|---|---|---:|---:|---:|---:|
| [PB-07](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/58) | Đăng nhập | 17 | 17 | 0 | 0 |
| [PB-08](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/59) | Tạo và sửa tài khoản nhân viên | 9 | 9 | 0 | 0 |
| [PB-09](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/60) | Phân quyền theo vai trò | 10 | 8 | 1 | 1 |
| [PB-10](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/61) | Quản lý danh mục dịch vụ và đơn vị tính | 11 | 11 | 0 | 0 |
| [PB-11](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/62) | Sửa thông tin khách hàng | 9 | 9 | 0 | 0 |
| [PB-23](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/65) | Tạm ngưng / mở lại khách hàng | 9 | 9 | 0 | 0 |
| [PB-24](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/66) | Khóa / mở khóa tài khoản | 6 | 6 | 0 | 0 |
| [PB-25](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/67) | Đặt lại mật khẩu cho nhân viên | 6 | 6 | 0 | 0 |
| [PB-26](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/68) | Đổi mật khẩu cá nhân | 5 | 5 | 0 | 0 |
| [PB-31](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/69) | Tạo bảng giá | 11 | 11 | 0 | 0 |
| [PB-32](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/70) | Sửa bảng giá chưa duyệt | 10 | 10 | 0 | 0 |
| [PB-33](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/71) | Tạo phiên bản mới của bảng giá | 10 | 10 | 0 | 0 |
| [PB-34](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/72) | Ban Giám đốc phê duyệt bảng giá | 11 | 10 | 0 | 1 |
| [PB-50](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/74) | Xuất bảng giá đang áp dụng | 5 | 5 | 0 | 0 |
| [PB-52](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/75) | Gửi yêu cầu đăng ký sử dụng dịch vụ | 10 | 8 | 0 | 2 |
| [PB-58](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/76) | Khách hàng xem bảng giá và lịch sử phiên bản | 10 | 9 | 0 | 1 |
| | **Tổng** | **149** | **143** | **1** | **5** |

## Cách chạy và môi trường

- Máy local: .NET SDK 10.0.402, PostgreSQL 18.6, Node.js theo máy. CI của repo dùng PostgreSQL 17, nên kết quả local không thay cho kết quả CI.
- Backend chạy từ `main` bằng `dotnet run` ở cổng 5080 với **database riêng `qtkd_task42_run`** (đặt qua biến môi trường `ConnectionStrings__Default`, không đụng `qtkd_dev`). Database được xóa và tạo lại trước lượt chạy cuối nên mọi kịch bản chạy trên dữ liệu seed sạch (6 phòng ban, 10 vai trò, tài khoản mẫu `Admin@123`).
- Kịch bản gọi API thật qua HTTP bằng tài khoản mẫu: `admin` (Quản trị), `minhanh` và `vanbinh` (Nhân viên Kinh doanh), `duchung` (Giám đốc), `thuhuong` (Nhân viên Kế toán), `quocminh` (Pháp chế). Người dùng và Khách hàng thử được tạo mới ở từng kịch bản (tên bắt đầu bằng `t42`, mã số thuế ngẫu nhiên) để các kịch bản không ảnh hưởng nhau.
- Giao diện kiểm tra bằng trình duyệt trên Vite trỏ vào cùng backend; xem mục [Kiểm tra giao diện](#kiểm-tra-giao-diện).
- Mỗi dòng kịch bản ghi hành động, kết quả mong đợi và bằng chứng lấy lúc chạy (mã HTTP và nội dung trả về rút gọn). Có thể chạy lại bằng Postman hoặc `curl` theo mục [Chạy lại](#chạy-lại).

Ký hiệu: ✅ Đạt (đúng kết quả mong đợi), ❌ Lỗi (sai so với nghiệm thu), ℹ️ Quan sát (ghi nhận hành vi, không tính vào nghiệm thu).

## Ma trận bao phủ điều kiện nghiệm thu

Mỗi ô Điều kiện nghiệm thu của PB có ít nhất một kịch bản; cột cuối là các mã kịch bản chứng minh ô đó (chi tiết ở phần sau).

| PB | Điều kiện nghiệm thu | Kịch bản | Kết quả |
|---|---|---|---|
| PB-07 | Đăng nhập đúng thì vào trang chính | PB07-01, PB07-02, UI-02 | ✅ |
| PB-07 | Sai thì có thông báo rõ ràng | PB07-03, PB07-04, UI-01 | ✅ |
| PB-07 | Tài khoản bị khóa không vào được | PB07-05 | ✅ |
| PB-07 | Đăng xuất thì phải đăng nhập lại | PB07-06, PB07-07 | ✅ |
| PB-07 | Nhân viên nội bộ đăng nhập bằng tài khoản nhân viên; khách hàng đăng nhập cổng khách hàng bằng tài khoản khách hàng riêng | PB07-08, PB07-09, PB07-10, PB07-11, PB07-12, PB07-13, PB07-14, PB07-15 | ✅ |
| PB-08 | Tạo được tài khoản với họ tên, email, phòng ban, vai trò | PB08-01, PB08-03, PB08-06, PB08-08, PB08-09 | ✅ |
| PB-08 | Email trùng thì báo lỗi | PB08-02, PB08-07 | ✅ |
| PB-08 | Tìm được nhân viên theo phòng ban | PB08-04, PB08-05 | ✅ |
| PB-09 | Tạo, sửa được vai trò và chọn chức năng cho từng vai trò | PB09-02, PB09-03, PB09-04, PB09-05, PB09-07, PB09-08 | ❌ (PB09-07) |
| PB-09 | Người không có quyền thì không thấy và không dùng được chức năng | PB09-06, PB09-07, UI-03 | ❌ (PB09-07) |
| PB-09 | Có sẵn vai trò cho 6 phòng ban | PB09-01 | ✅ |
| PB-10 | Thêm, sửa được dịch vụ, đơn vị tính và thuế suất | PB10-01, PB10-02, PB10-03, PB10-04, PB10-05, PB10-06 | ✅ |
| PB-10 | Dịch vụ đã dùng thì chỉ ngưng, không xóa | PB10-07, PB10-08, PB10-10, PB10-11 | ✅ |
| PB-11 | Sửa được mọi thông tin trừ mã khách hàng | PB11-01, PB11-02 | ✅ |
| PB-11 | Kiểm tra như khi tạo mới | PB11-03, PB11-04 | ✅ |
| PB-11 | Lưu lại thông tin cũ và mới | PB11-06, PB11-07 | ✅ |
| PB-23 | Tạm ngưng phải nhập lý do | PB23-01, PB23-02 | ✅ |
| PB-23 | Khách hàng tạm ngưng không chọn được khi tạo hợp đồng | PB23-03, PB23-04 | ✅ |
| PB-23 | Mở lại thì dùng tiếp hồ sơ cũ | PB23-06, PB23-07 | ✅ |
| PB-24 | Tài khoản bị khóa không đăng nhập được | PB24-01, PB24-02, PB24-04, PB24-06 | ✅ |
| PB-24 | Mở khóa thì dùng lại bình thường | PB24-03 | ✅ |
| PB-25 | Tạo được mật khẩu tạm | PB25-01, PB25-02 | ✅ |
| PB-25 | Nhân viên phải đổi mật khẩu khi đăng nhập lần sau | PB25-03, PB25-04 | ✅ |
| PB-26 | Phải nhập đúng mật khẩu cũ | PB26-01 | ✅ |
| PB-26 | Mật khẩu mới đủ mạnh thì lưu được | PB26-04 | ✅ |
| PB-26 | Sai thì có thông báo | PB26-02, PB26-03 | ✅ |
| PB-31 | Bắt buộc chọn phạm vi áp dụng và ngày hiệu lực | PB31-01, PB31-02 | ✅ |
| PB-31 | Ngày bắt đầu sau ngày kết thúc thì báo lỗi | PB31-03 | ✅ |
| PB-31 | Mỗi dòng có dịch vụ, đơn vị tính, đơn giá | PB31-04, PB31-05, PB31-06 | ✅ |
| PB-31 | Trùng thời gian với bảng giá cùng khách hàng, cùng dịch vụ thì báo lỗi | PB31-07, PB31-08 | ✅ |
| PB-32 | Chỉ sửa được bảng giá đang Nháp hoặc bị Từ chối | PB32-01, PB32-02, PB32-03, PB32-04, PB32-05, PB32-06, PB32-07, PB32-08 | ✅ |
| PB-32 | Bảng giá đã dùng để tính tiền thì không sửa được | PB32-10 | ✅ |
| PB-33 | Tạo được phiên bản mới từ bảng giá đang dùng | PB33-01, PB33-02, PB33-05, PB33-09 | ✅ |
| PB-33 | Phiên bản mới có hiệu lực thì bản cũ ngừng áp dụng | PB33-03, PB33-06 | ✅ |
| PB-33 | Bảng thanh toán đã lập vẫn giữ giá cũ | PB33-07, PB33-08 | ✅ |
| PB-34 | Duyệt thì bảng giá có hiệu lực từ ngày bắt đầu | PB34-02, PB34-03, PB34-04 | ✅ |
| PB-34 | Từ chối phải có lý do | PB34-05 | ✅ |
| PB-34 | Bảng giá đang dùng không bị ảnh hưởng | PB34-07 | ✅ |
| PB-50 | Xuất được bảng giá đang hiệu lực ra PDF, ghi rõ phiên bản và thời gian áp dụng | PB50-01, PB50-02, PB50-03, PB50-04 | ✅ |
| PB-52 | Nhập được thông tin doanh nghiệp, mã số thuế, người đại diện, thông tin liên hệ và nhu cầu dịch vụ | PB52-01 | ✅ |
| PB-52 | Trường bắt buộc phải hợp lệ | PB52-03, UI-05 | ✅ |
| PB-52 | Gửi thành công thì có mã yêu cầu và thông báo tiếp nhận | PB52-02, UI-06 | ✅ |
| PB-52 | Yêu cầu được chuyển cho nhân viên Kinh doanh xử lý | PB52-04, PB52-05, PB52-06 | ✅ |
| PB-58 | Hiển thị bảng giá thuộc khách hàng/hợp đồng của mình, gồm dịch vụ, đơn vị tính, đơn giá và thời gian hiệu lực | PB58-01, PB58-02, PB58-07, UI-04 | ✅ |
| PB-58 | Phân biệt phiên bản đang áp dụng với phiên bản cũ | PB58-03, PB58-04 | ✅ |
| PB-58 | Không hiển thị bảng giá của khách hàng khác | PB58-05, PB58-06 | ✅ |

## Kịch bản và kết quả chi tiết

### PB-07 · Đăng nhập

Nguồn: [PB-07 #58](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/58), UC-07.1, UC-07.2, UC-07.3. Cách thực hiện: Gọi `POST /api/v1/auth/login` và `POST /api/v1/customer-portal/auth/login` bằng tài khoản mẫu và tài khoản tạo mới (người dùng `t42…` do Quản trị tạo rồi đặt lại mật khẩu tạm, đổi sang mật khẩu cố định). Tài khoản khách hàng đăng ký qua `POST /api/v1/customer-portal/accounts`, kích hoạt bằng token trong `activationUrl` mà môi trường Development trả về (chưa có email thật, xem `docs/deferred.md`).

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB07-01 | 1 | Đăng nhập đúng (tên đăng nhập) trả phiên + hồ sơ người dùng | ✅ Đạt | login=200, keys=['expiresIn', 'mustChangePassword', 'user'], me.role=QUAN_TRI |
| PB07-02 | 1 | Đăng nhập bằng email | ✅ Đạt | 200 |
| PB07-03 | 2 | Sai mật khẩu / sai tên đăng nhập: 401, thông báo chung, không lộ trường sai | ✅ Đạt | 401/401 detail='Tên đăng nhập hoặc mật khẩu không đúng.' giống nhau=True |
| PB07-04 | 2 | Sai 5 lần liên tiếp: tạm khóa đăng nhập; lần đúng kế tiếp vẫn bị từ chối | ✅ Đạt | 5 lần sai=[401, 401, 401, 401, 423]; đăng nhập đúng sau đó=423 {"title": "Tài khoản bị tạm khóa", "detail": "Tài khoản đang bị tạm khóa đến 22:11:22 03/12/2026 do nhập sai mật khẩu quá 5 lần liên tiếp. Vui lòng thử lại sau."} |
| PB07-05 | 3 | Tài khoản bị khóa không đăng nhập được (403) và phiên đang mở bị vô hiệu | ✅ Đạt | login=403 'Tài khoản đã bị khóa. Vui lòng liên hệ Quản trị hệ thống.', token cũ gọi /api/me=401 |
| PB07-06 | 4 | Đăng xuất thu hồi refresh token: không làm mới được phiên | ✅ Đạt | logout=200, refresh sau logout=401, access token cũ gọi /api/me=401 |
| PB07-07 | 4 | Sau đăng xuất, access token cũ không còn dùng được (phải đăng nhập lại) | ✅ Đạt | /api/me với access token cũ = 401 |
| PB07-08 | 5 | Khách hàng tự đăng ký tài khoản cổng (UC-07.1) -> trạng thái chờ xác thực | ✅ Đạt | 201 {"id": "ed9c9186-c6b9-42ad-8456-415103e5173c", "status": "PendingVerification", "emailSent": true, "activationUrl": "http://localhost:3000/cong-khach-hang/kich-hoat?token=b9c0909c320efa1c6f69bf74c305063901eb826605742d32fb64ff… |
| PB07-09 | 5 | Tài khoản khách hàng chưa xác thực email không đăng nhập được (A4.2) | ✅ Đạt | 403 {"title": "Tài khoản chưa xác thực email. Vui lòng mở đường dẫn trong email kích hoạt hoặc bấm \"Gửi lại email kích hoạt\".", "detail": "Tài khoản chưa xác thực email. Vui lòng mở đường dẫn trong email kích hoạt hoặc bấm \"Gử… |
| PB07-10 | 5 | Kích hoạt bằng đường dẫn rồi khách hàng đăng nhập cổng | ✅ Đạt | token_lay_duoc=True activate=200 login=200  |
| PB07-11 | 5 | Tài khoản khách hàng không đăng nhập được ở cổng nhân viên | ✅ Đạt | 401 |
| PB07-12 | 5 | Tài khoản nhân viên không đăng nhập được ở cổng khách hàng | ✅ Đạt | 401 |
| PB07-13 | 5 | Token khách hàng không gọi được API nội bộ (customers, users); gọi được /customer-portal/me | ✅ Đạt | customers=401, users=401, portal/me=200 |
| PB07-14 | 5 | Token nhân viên không dùng được API cổng khách hàng | ✅ Đạt | 401 |
| PB07-15 | 5 | Đăng ký: email trùng bị chặn; dữ liệu sai định dạng (MK yếu, MST sai, SĐT sai) trả lỗi theo trường | ✅ Đạt | trùng email=409; sai định dạng=400 {"title": "Thông tin đăng ký không hợp lệ", "detail": "Thông tin đăng ký không hợp lệ", "code": "customer_account.validation_failed", "errors": {"contactName": ["Vui lòng nhập họ tên người liên … |
| UI-01 | 2 | Trang đăng nhập nhân viên: nhập mật khẩu sai -> hiện thông báo đỏ 'Tên đăng nhập hoặc mật khẩu không đúng.', giữ tên đăng nhập đã nhập | ✅ Đạt | Ảnh [login-wrong-password.jpg](login-wrong-password.jpg) |
| UI-02 | 1 | Đăng nhập đúng trên giao diện: vào trang chính theo quyền (Kinh doanh -> /khach-hang; Pháp chế -> /ho-so-cho-duyet; Quản trị, Giám đốc, Kế toán -> /bang-gia) | ✅ Đạt | Chạy lại ngày 04/12/2026 trên `33c1e4b`, 5 tài khoản; xem quan sát O1 về Kế toán, Giám đốc, Quản trị |

### PB-08 · Tạo và sửa tài khoản nhân viên

Nguồn: [PB-08 #59](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/59), UC-08. Cách thực hiện: Quản trị (`admin`) gọi `/api/v1/users` (tạo, sửa, lọc theo `departmentId` và `q`); Kinh doanh và người chưa đăng nhập thử cùng API.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB08-01 | 1 | Tạo tài khoản đủ họ tên, email, phòng ban, vai trò -> 201, ghi nhận đúng | ✅ Đạt | 201 dept=Kế toán role=NV_KE_TOAN mustChangePassword=True |
| PB08-02 | 2 | Email trùng (kể cả khác hoa/thường) -> lỗi 409/400; tên đăng nhập trùng -> lỗi | ✅ Đạt | email trùng=409 {"title": "Email đã được sử dụng", "code": "user.email_exists"}; khác hoa thường=409; username trùng=409 |
| PB08-03 | 1 | Thiếu họ tên/tên đăng nhập, email sai định dạng -> 400 kèm lỗi theo trường | ✅ Đạt | 400 {"title": "Thông tin người dùng không hợp lệ", "code": "user.validation_failed", "errors": {"fullName": ["Vui lòng nhập họ và tên."], "email": ["Email không đúng định dạng."], "username": ["Vui lòng nhập tên đăng nhập."]}} |
| PB08-04 | 3 | Tìm nhân viên theo phòng ban: chỉ trả người thuộc phòng đó, có người vừa tạo | ✅ Đạt | 3 người, tất cả Kế toán=True |
| PB08-05 | 3 | Tìm theo từ khóa (tên/email/tên đăng nhập) | ✅ Đạt | 1 kết quả cho q=pb0890787 |
| PB08-06 | 1 | Sửa tài khoản: đổi họ tên, phòng ban, vai trò; tên đăng nhập giữ nguyên | ✅ Đạt | 200 Nguyễn Văn Sửa / Khai thác / NV_KHAI_THAC / username=pb0890787 |
| PB08-07 | 2 | Sửa sang email đã thuộc người khác -> lỗi | ✅ Đạt | 409 {"title": "Email đã được sử dụng", "code": "user.email_exists"} |
| PB08-08 | 1 | Nhân viên Kinh doanh (không có quyền User.*) không tạo/xem được danh sách người dùng | ✅ Đạt | tạo=403, danh sách=403 |
| PB08-09 | 1 | Chưa đăng nhập: 401 | ✅ Đạt | 401 |

### PB-09 · Phân quyền theo vai trò

Nguồn: [PB-09 #60](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/60), UC-09. Cách thực hiện: Quản trị gọi `/api/v1/roles`, `/api/v1/permissions`; tạo vai trò thử, gán cho người dùng thử rồi đăng nhập kiểm tra chức năng dùng được và bị 403. Kế toán thử các API quản trị và kinh doanh.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB09-01 | 3 | Có sẵn vai trò cho 6 phòng ban (Kinh doanh, Khai thác, Kế toán, Pháp chế, Ban Giám đốc, Quản trị) | ✅ Đạt | 10 vai trò: ['GIAM_DOC', 'NV_KE_TOAN', 'NV_KHAI_THAC', 'NV_KINH_DOANH', 'NV_PHAP_CHE', 'QUAN_TRI', 'TP_KE_TOAN', 'TP_KHAI_THAC', 'TP_KINH_DOANH', 'TP_PHAP_CHE'] |
| PB09-02 | 1 | Tạo vai trò mới và chọn chức năng (Customer.View, PriceList.View) | ✅ Đạt | 201  |
| PB09-03 | 1 | Mã vai trò trùng và vai trò không chọn quyền nào đều bị từ chối (UC-09 A6.1) | ✅ Đạt | trùng mã=409; không quyền=400 {"title": "One or more validation errors occurred.", "errors": {"permissionCodes": ["Chọn ít nhất một Quyền hợp lệ từ danh sách."]}} |
| PB09-04 | 1 | Sửa vai trò: đổi tên và danh sách quyền, đọc lại đúng | ✅ Đạt | 200 quyền=['Customer.View', 'Customer.Create', 'PriceList.View'] |
| PB09-05 | 1 | Quyền không có trong danh mục bị từ chối | ✅ Đạt | 400 {"title": "One or more validation errors occurred.", "errors": {"permissionCodes": ["Chọn ít nhất một Quyền hợp lệ từ danh sách."]}} |
| PB09-06 | 2 | Kế toán (không có quyền) bị 403 ở các chức năng của Kinh doanh/Quản trị; /api/me không liệt kê quyền đó | ✅ Đạt | Tạo khách hàng=403, Danh sách người dùng=403, Tạo vai trò=403, Tạo dịch vụ=403, Nhật ký hệ thống=403; số quyền của Kế toán=6 |
| PB09-07 | 2 | Gán vai trò tự tạo (Customer.View, PriceList.View...): dùng được chức năng được chọn, 403 chức năng ngoài vai trò | ❌ Lỗi | GET customers=200, **GET pricelists=403 (mong đợi 200)**, POST services=403. API Bảng giá kiểm tra cứng mã vai trò Kinh doanh (`PriceListAccess.IsSales`) thay vì quyền `PriceList.View`; xem O1 |
| PB09-08 | 1 | Không cho gỡ quyền quản trị của vai trò Quản trị hệ thống (UC-09 A6.2) | ✅ Đạt | 409 {"title": "Conflict", "detail": "Không được gỡ Quyền của người quản trị cuối cùng."} |
| PB09-09 | — | Quan sát: xóa vai trò (UC-09 A3.2) — không thuộc ô nghiệm thu PB-09 | ℹ️ Quan sát | DELETE /roles/{id} trả 405 (chưa có endpoint xóa vai trò) |
| UI-03 | 2 | Menu theo vai trò: Quản trị thấy Danh mục dịch vụ, Người dùng, Vai trò và phân quyền, Nhật ký hệ thống; Kinh doanh chỉ thấy Khách hàng, Hợp đồng, Bảng giá, Yêu cầu đăng ký dịch vụ; Pháp chế chỉ thấy Hồ sơ chờ duyệt; Giám đốc chỉ thấy Bảng giá và Hồ sơ chờ duyệt, không thấy menu quản trị | ✅ Đạt | Chạy lại ngày 04/12/2026 trên `33c1e4b`: đọc sidebar sau đăng nhập từng tài khoản (xem phần Kiểm tra giao diện) |

### PB-10 · Quản lý danh mục dịch vụ và đơn vị tính

Nguồn: [PB-10 #61](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/61), UC-10. Cách thực hiện: Quản trị gọi `/api/v1/units-of-measure`, `/api/v1/tax-rates`, `/api/v1/services`. Dịch vụ F được đưa vào một Bảng giá để thành dịch vụ đã dùng (bảng thanh toán dựng bằng SQL, xem mục Ranh giới).

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB10-01 | 1 | Thêm đơn vị tính (container, tấn) và thuế suất; đơn vị trùng tên và thuế suất ngoài miền bị từ chối | ✅ Đạt | đơn vị=201/201, thuế=201, trùng tên=409, thuế rate=1.5 400 {"title": "One or more validation errors occurred.", "errors": {"Rate": ["The field Rate must be between 0 and 1."]}} |
| PB10-02 | 1 | Thêm dịch vụ thuộc 4 nhóm (bốc xếp, lưu kho, vận chuyển, thiết bị) với đơn vị và thuế suất; mới tạo ở trạng thái Active | ✅ Đạt | {'A': 'Active', 'B': 'Active', 'C': 'Active', 'D': 'Active', 'E': 'Active'} |
| PB10-03 | 1 | Mã dịch vụ trùng (kể cả khác hoa/thường) bị từ chối | ✅ Đạt | 409 {"title": "Mã dịch vụ đã tồn tại.", "code": "catalog.duplicate", "errors": {"code": ["Mã dịch vụ đã tồn tại."]}} |
| PB10-04 | 1 | Thiếu mã/tên dịch vụ -> 400 | ✅ Đạt | 400 {"title": "One or more validation errors occurred.", "errors": {"Code": ["The Code field is required."], "Name": ["The Name field is required."]}} |
| PB10-05 | 1 | Sửa tên/mô tả/cờ bắt buộc của dịch vụ (chưa dùng) -> lưu đúng | ✅ Đạt | 200 name=Dịch vụ A đã sửa 04945 |
| PB10-06 | 1 | Dịch vụ chưa dùng vẫn đổi được đơn vị tính (khóa chỉ áp dụng khi đã dùng) | ✅ Đạt | 200 |
| PB10-07 | 2 | Ngừng dịch vụ: trạng thái Inactive, không còn trong danh sách đang sử dụng, vẫn tra cứu được | ✅ Đạt | 200 status=Inactive trong danh sách Active=False |
| PB10-08 | 2 | Dịch vụ chưa dùng ở hồ sơ nào được xóa (UC-10 A3.3) | ✅ Đạt | xóa=204, đọc lại=404 |
| PB10-09 | — | Nhân viên Kinh doanh không có quyền quản lý danh mục (403) nhưng xem được danh sách để lập bảng giá | ✅ Đạt | tạo dịch vụ=403, lookups bảng giá=200 |
| PB10-10 | 2 | Dịch vụ đã dùng (bảng giá/bảng thanh toán): xóa bị từ chối 409 (chỉ ngưng); đổi mã hoặc đơn vị tính bị khóa; đổi tên vẫn được | ✅ Đạt | xóa=409 {"code": "catalog.in_use", "title": "Dịch vụ đã được sử dụng. Hãy chọn Ngừng sử dụng."}; đổi mã=409; đổi đơn vị=409; đổi tên=200; isInUse=True |
| PB10-11 | 2 | Dịch vụ đã dùng ngừng sử dụng được; bảng giá cũ vẫn giữ dòng dịch vụ đó; dịch vụ ngừng không thêm được vào bảng giá mới | ✅ Đạt | ngừng=200 status=Inactive; bảng giá cũ còn 1 dòng |

### PB-11 · Sửa thông tin khách hàng

Nguồn: [PB-11 #62](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/62), UC-11. Cách thực hiện: Nhân viên Kinh doanh (`minhanh`) tạo Khách hàng bằng `POST /api/v1/customers` rồi sửa bằng `PUT /api/v1/customers/{id}` kèm `version`; đối chiếu với `GET /api/v1/audit-logs` (Quản trị).

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB11-00 | — | Tiền đề: tạo khách hàng (mã KH-YYYY-NNNN, trạng thái Active, version) | ✅ Đạt | 201 code=KH-2026-0001 status=Active version=1 |
| PB11-01 | 1 | Sửa được 8 trường thông tin; mã khách hàng và trạng thái giữ nguyên | ✅ Đạt | 200 đổi đủ 8 trường=True mã trước/sau=KH-2026-0001/KH-2026-0001 |
| PB11-02 | 1 | Cố gửi kèm trường mã khách hàng khi sửa: mã vẫn không đổi | ✅ Đạt | 200 mã sau=KH-2026-0001 |
| PB11-03 | 2 | Kiểm tra dữ liệu khi sửa giống khi tạo mới (cùng bộ luật, cùng mã lỗi) | ✅ Đạt | sửa={'thiếu tên': 400, 'MST sai định dạng': 400, 'email sai': 400, 'SĐT sai': 400}; tạo={'thiếu tên': 400, 'MST sai định dạng': 400, 'email sai': 400, 'SĐT sai': 400} |
| PB11-04 | 2 | Sửa MST trùng khách hàng khác bị từ chối (409/400) | ✅ Đạt | 409 {"code": "customer.tax_code_exists", "title": "Mã số thuế đã thuộc khách hàng khác", "errors": null} |
| PB11-05 | — | Sửa với version cũ (người khác đã sửa trước) bị từ chối, không ghi đè (UC-11 A6) | ✅ Đạt | 409 {"code": "customer.version_conflict", "title": "Hồ sơ vừa được người khác thay đổi. Vui lòng tải lại dữ liệu mới nhất.", "errors": null} |
| PB11-06 | 3 | Nhật ký lưu giá trị cũ và mới của các trường đã sửa (người sửa, thời điểm) | ✅ Đạt | audit list=200, 1 bản ghi UpdateCustomer; chi tiết có cũ 'Nguyễn A' và mới 'Lê C'=True |
| PB11-07 | 3 | Lưu không có thay đổi: không ghi nhật ký thừa (UC-11 A4.1) | ✅ Đạt | 200; số bản ghi UpdateCustomer trước/sau=1/1 |
| PB11-08 | — | Nhân viên Kế toán (không có Customer.Update) không sửa được khách hàng | ✅ Đạt | 403 |

### PB-23 · Tạm ngưng / mở lại khách hàng

Nguồn: [PB-23 #65](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/65), UC-21. Cách thực hiện: Kinh doanh tạm ngưng và kích hoạt lại bằng `POST /api/v1/customers/{id}/suspend` và `/reactivate`, thử tạo Hợp đồng (`POST /api/v1/contracts`) và Bảng giá (`POST /api/v1/pricelists`) cho Khách hàng đó.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB23-00 | — | Tiền đề: khách hàng Active tạo được hợp đồng (Nháp) | ✅ Đạt | 201 {"code": "HD-2026-0001"} |
| PB23-01 | 1 | Tạm ngưng không nhập lý do (rỗng/chỉ khoảng trắng) bị từ chối, trạng thái giữ Active | ✅ Đạt | rỗng=400 khoảng trắng=400 {"code": "customer.validation_failed", "title": "Thông tin khách hàng không hợp lệ", "errors": {"reason": ["Vui lòng nhập lý do."]}} |
| PB23-02 | 1 | Tạm ngưng có lý do: trạng thái Suspended, lưu lý do gần nhất | ✅ Đạt | 200 status=Suspended lý do trong hồ sơ=True |
| PB23-03 | 2 | Khách hàng Tạm ngưng: không tạo được hợp đồng mới và không có trong danh sách chọn (lọc Active) | ✅ Đạt | tạo hợp đồng=400 {"title": "One or more validation errors occurred.", "errors": {"customerId": ["Khách hàng đang tạm ngưng, không thể lập hợp đồng mới."]}}; có trong danh sách Active=False |
| PB23-04 | 2 | Khách hàng Tạm ngưng cũng không chọn được làm phạm vi Bảng giá mới (UC-21 hậu điều kiện) | ✅ Đạt | 400 {"title": "One or more validation errors occurred.", "errors": {"customerId": ["Hãy chọn Khách hàng đang hoạt động."]}} |
| PB23-05 | — | Tạm ngưng lần hai khi đã Tạm ngưng bị từ chối | ✅ Đạt | 409 {"code": "customer.status_changed", "title": "Trạng thái khách hàng đã thay đổi. Vui lòng tải lại hồ sơ.", "errors": null} |
| PB23-06 | 3 | Mở lại bắt buộc lý do; mở lại thì dùng tiếp hồ sơ cũ (cùng id, mã, MST) | ✅ Đạt | không lý do=400, mở lại=200 status=Active id/mã/MST giữ nguyên=True |
| PB23-07 | 3 | Sau khi mở lại: chọn lại được khi tạo hợp đồng | ✅ Đạt | 201 {"code": "HD-2026-0002"} |
| PB23-08 | — | Nhật ký ghi tạm ngưng kèm lý do | ✅ Đạt | 200 có lý do=True |

### PB-24 · Khóa / mở khóa tài khoản

Nguồn: [PB-24 #66](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/66), UC-22. Cách thực hiện: Quản trị gọi `POST /api/v1/users/{id}/lock` và `/unlock` trên người dùng thử, sau đó thử đăng nhập và dùng lại token cũ.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB24-01 | 1 | Khóa tài khoản phải nhập lý do (UC-22 bước 3) | ✅ Đạt | 400 {"title": "Thông tin người dùng không hợp lệ", "code": "user.validation_failed", "errors": {"reason": ["Vui lòng nhập lý do."]}} |
| PB24-02 | 1 | Tài khoản bị khóa không đăng nhập được (403), phiên cũ bị vô hiệu | ✅ Đạt | khóa=200, login=403, phiên cũ=401 |
| PB24-03 | 2 | Mở khóa: đăng nhập lại bình thường bằng mật khẩu cũ, trạng thái Active | ✅ Đạt | mở khóa=200, login=200 |
| PB24-04 | 1 | Quản trị không tự khóa tài khoản của chính mình (UC-22 A1) | ✅ Đạt | 409 {"title": "Không thể tự khóa tài khoản của chính mình", "code": "user.self_lock"} |
| PB24-05 | — | Nhật ký ghi hành động khóa/mở khóa kèm lý do (UC-22 hậu điều kiện) | ✅ Đạt | 200; có chuỗi lý do trong nhật ký=True |
| PB24-06 | 1 | Người không có quyền User.Lock bị 403 khi khóa | ✅ Đạt | 403 |

### PB-25 · Đặt lại mật khẩu cho nhân viên

Nguồn: [PB-25 #67](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/67), UC-23. Cách thực hiện: Quản trị gọi `POST /api/v1/users/{id}/reset-password`, người dùng thử đăng nhập bằng mật khẩu tạm rồi đổi mật khẩu.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB25-01 | 1 | Đặt lại mật khẩu trả mật khẩu tạm (đủ mạnh, ngẫu nhiên) và vô hiệu phiên/mật khẩu cũ | ✅ Đạt | 200 độ dài=12; MK cũ login=401; phiên cũ=401 |
| PB25-02 | 1 | Mỗi lần đặt lại sinh mật khẩu tạm khác nhau | ✅ Đạt | hai lần khác nhau |
| PB25-03 | 2 | Đăng nhập bằng MK tạm bị buộc đổi mật khẩu: cờ mustChangePassword và chặn chức năng khác | ✅ Đạt | login=200 cờ=True gọi /customers khi chưa đổi MK=403 {"title": "Bắt buộc đổi mật khẩu", "detail": "Bạn đang dùng mật khẩu tạm. Vui lòng đổi mật khẩu trước khi sử dụng chức năng khác.", "code": "auth.must_change_password"} |
| PB25-04 | 2 | Sau khi đổi MK: hết cờ bắt buộc đổi, đăng nhập lần sau bình thường, MK tạm hết hiệu lực | ✅ Đạt | đổi=200 login mới=200 cờ sau đổi=False MK tạm login lại=401 |
| PB25-05 | — | Không đặt lại MK cho chính mình (A1.1) và cho tài khoản đang khóa (A1) | ✅ Đạt | tự mình=409 {"title": "Dùng chức năng Đổi mật khẩu để đổi mật khẩu của chính mình", "code": "user.self_reset"}; đang khóa=409 {"title": "Tài khoản đang bị khóa, hãy mở khóa trước khi đặt lại mật khẩu", "code": "user.locked"} |
| PB25-06 | — | Người không có quyền không đặt lại được MK (403) | ✅ Đạt | 403 |

### PB-26 · Đổi mật khẩu cá nhân

Nguồn: [PB-26 #68](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/68), UC-24. Cách thực hiện: Người dùng thử gọi `POST /api/v1/auth/change-password` với từng kiểu dữ liệu sai và đúng.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB26-01 | 1 | Nhập sai mật khẩu cũ -> lỗi, mật khẩu không đổi | ✅ Đạt | 400 {"title": "Mật khẩu hiện tại không đúng", "errors": {"currentPassword": ["Mật khẩu hiện tại không đúng."]}} |
| PB26-02 | 3 | Mật khẩu mới yếu / trùng mật khẩu hiện tại bị từ chối với thông báo | ✅ Đạt | {'quá ngắn': 400, 'không có chữ hoa': 400, 'không có số': 400, 'không ký tự đặc biệt': 400, 'trùng MK hiện tại': 400} |
| PB26-03 | 3 | Xác nhận mật khẩu không khớp -> lỗi | ✅ Đạt | 400 {"title": "Dữ liệu không hợp lệ", "errors": {"confirmPassword": ["Mật khẩu nhập lại không khớp."]}} |
| PB26-04 | 2 | Mật khẩu mới đủ mạnh + đúng MK cũ: lưu được; đăng nhập bằng MK mới, MK cũ hết hiệu lực | ✅ Đạt | đổi=200 login mới=200 login cũ=401 |
| PB26-05 | — | Các phiên đăng nhập khác bị vô hiệu sau khi đổi MK (UC-24); chưa đăng nhập thì 401 | ✅ Đạt | phiên khác trước khi đổi gọi /api/me sau khi đổi=401; không token=401 |

### PB-31 · Tạo bảng giá

Nguồn: [PB-31 #69](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/69), UC-29. Cách thực hiện: Kinh doanh gọi `POST /api/v1/pricelists` (multipart, header `Idempotency-Key`), mỗi kịch bản dùng Khách hàng mới. Bảng giá đã duyệt dùng cho kịch bản trùng kỳ được tạo bằng gửi duyệt rồi Giám đốc (`duchung`) duyệt.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB31-01 | 1 | Thiếu phạm vi áp dụng (không khách hàng/hợp đồng/nhóm dịch vụ) -> 400, không tạo bảng giá | ✅ Đạt | 400 {"title": "One or more validation errors occurred.", "errors": {"customerId": ["Hãy chọn Khách hàng đang hoạt động."]}} |
| PB31-02 | 1 | Thiếu ngày bắt đầu và/hoặc ngày kết thúc -> 400 theo từng trường | ✅ Đạt | thiếu bắt đầu=400 {"title": "One or more validation errors occurred.", "errors": {"startDate": ["Hãy nhập ngày bắt đầu hiệu lực."]}}; thiếu kết thúc=400; thiếu cả hai=400 |
| PB31-03 | 2 | Ngày bắt đầu sau ngày kết thúc -> lỗi; bằng nhau thì hợp lệ (PRC-02: không lớn hơn) | ✅ Đạt | đảo ngày=400 {"title": "One or more validation errors occurred.", "errors": {"startDate": ["Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."]}}; cùng ngày=201 |
| PB31-04 | 3 | Tạo nhiều dòng: mỗi dòng có dịch vụ, đơn vị tính (lấy theo danh mục) và đơn giá; trạng thái Nháp, phiên bản 1, mã BG-YYYY-NNNN | ✅ Đạt | 201 mã=BG-2026-0002 status=Draft v=1 dòng=[('T04945A', 'Container04945', '100000.00'), ('T04945B', 'Tấn04945', '250000.50')] |
| PB31-05 | 3 | Đọc lại bảng giá: dòng giá, đơn vị, đơn giá giữ nguyên | ✅ Đạt | so khớp dòng khi đọc lại |
| PB31-06 | 3 | Dòng không hợp lệ bị từ chối 400: giá 0/âm/rỗng/chữ, dịch vụ không tồn tại/đã ngừng/lặp, không có dòng | ✅ Đạt | {'giá 0': 400, 'giá âm': 400, 'giá rỗng': 400, 'giá không phải số': 400, 'dịch vụ không tồn tại': 400, 'dịch vụ đã ngừng': 400, 'dịch vụ lặp trong bảng': 400, 'không có dòng nào': 400} |
| PB31-07 | 4 | Trùng thời gian hiệu lực với bảng giá đã duyệt (cùng khách hàng + dịch vụ) bị 409: giao/chứa/trong/chung biên; không giao, khác dịch vụ, khác khách hàng thì tạo được | ✅ Đạt | {'giao một phần': 409, 'nằm trọn bên trong': 409, 'chứa trọn': 409, 'chung ngày biên (31/12/2027)': 409, 'liền kề không giao (01/01/2028)': 201, 'khác dịch vụ cùng khoảng': 201, 'khác khách hàng cùng dịch vụ': 201} ; mong đợi {gi… |
| PB31-08 | 4 | Lỗi trùng trả thông tin bảng giá bị trùng (mã, phạm vi, thời gian) để người dùng sửa (UC-29 A5) | ✅ Đạt | conflicts=[{'id': '466a94f0-c5a2-4084-9a8c-ba46a6b94ea4', 'code': 'BG-2026-0003', 'customerId': '31b5fb21-4753-4ff0-b43b-96ea8a0ec5ad', 'contractId': None, 'effectiveFrom': '2027-01-01T00:00:00+00:00', 'effectiveTo': '2027-12-31T… |
| PB31-09 | — | Gửi duyệt từ Nháp: trạng thái Chờ duyệt, xuất hiện trong danh sách chờ của Ban Giám đốc (PB-04) | ✅ Đạt | 200 status=PendingApproval trong hàng chờ GĐ=True |
| PB31-10 | — | Bấm Lưu nhiều lần cùng Idempotency-Key chỉ tạo một bảng giá; cùng khóa khác nội dung bị 409 (UC-29 A3.2) | ✅ Đạt | 201/200 cùng id=True; khác nội dung=409 |
| PB31-11 | — | Kế toán không tạo được bảng giá (403); thiếu Idempotency-Key bị 400 | ✅ Đạt | Kế toán=403; thiếu khóa=400 |

### PB-32 · Sửa bảng giá chưa duyệt

Nguồn: [PB-32 #70](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/70), UC-30. Cách thực hiện: Kinh doanh sửa bằng `PUT /api/v1/pricelists/{id}`; Giám đốc từ chối hoặc duyệt qua `POST /api/v1/approvals/{instanceId}/decision`.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB32-01 | 1 | Sửa bảng giá Nháp: đổi đơn giá, thêm/bỏ dòng, ghi chú; version tăng | ✅ Đạt | 200 dòng=[('T04945A', '111000.00'), ('T04945C', '333000.00')] version 1->2 |
| PB32-02 | 1 | Sửa với version cũ (đã có người sửa) bị 409, không ghi đè (UC-30 A6) | ✅ Đạt | 409 {"title": "Bảng giá đã được cập nhật bởi người khác. Hãy tải lại dữ liệu mới nhất."} |
| PB32-03 | 1 | Sửa kiểm tra như khi tạo: giá 0 bị 400; sửa ngày thành trùng bảng giá đã duyệt bị 409 | ✅ Đạt | giá 0=400; trùng kỳ=409 |
| PB32-04 | 1 | Bảng giá Chờ duyệt không sửa được (UC-30 A2.1) | ✅ Đạt | gửi duyệt=200; sửa khi chờ=403 {"title": "Bảng giá đang trong quy trình phê duyệt, không được sửa."} |
| PB32-05 | 1 | Bảng giá bị Từ chối: hiện lý do cho người lập và sửa được | ✅ Đạt | từ chối không lý do=400; có lý do=204 status=Rejected lý do hiển thị=True |
| PB32-06 | 1 | Sửa bảng giá bị Từ chối thành công và về trạng thái Nháp (sơ đồ 5.2) | ✅ Đạt | 200 status=Draft |
| PB32-07 | 1 | Sau khi sửa có thể gửi duyệt lại | ✅ Đạt | 200 PendingApproval |
| PB32-08 | 1 | Bảng giá đã duyệt/đang áp dụng không sửa trực tiếp, gợi ý tạo phiên bản mới (PRC-04) | ✅ Đạt | duyệt=204 status=Approved; sửa=400 {"title": "Bảng giá đã duyệt không được sửa trực tiếp. Hãy tạo phiên bản mới."} |
| PB32-09 | — | Nhân viên Kinh doanh khác (không phải người lập) không sửa được; Kế toán bị 403 | ✅ Đạt | NVKD khác=404; Kế toán=403 |
| PB32-10 | 2 | Bảng giá đã dùng để lập Bảng thanh toán (dữ liệu mô phỏng bằng SQL) không sửa được, gợi ý tạo phiên bản mới (PRC-05) | ✅ Đạt | sửa=400 {"title": "Bảng giá đã được dùng để lập Bảng thanh toán nên không sửa được. Hãy tạo phiên bản mới."}; cờ usedByPaymentSheet=True |

### PB-33 · Tạo phiên bản mới của bảng giá

Nguồn: [PB-33 #71](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/71), UC-31. Cách thực hiện: Kinh doanh gọi `GET /api/v1/pricelists/{id}/new-version-context` và `POST /api/v1/pricelists/{id}/versions`, Giám đốc duyệt phiên bản mới, rồi `POST /api/v1/pricelists/activate-due` thay cho lượt chạy hằng giờ của `PriceListActivationJob`.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB33-00 | — | Tiền đề: bảng giá đã duyệt có hiệu lực từ ngày bắt đầu (01/01/2026 <= hôm nay) -> Đang áp dụng | ✅ Đạt | sau duyệt status=Active (kích hoạt thêm=409) |
| PB33-01 | 1 | Mở ngữ cảnh tạo phiên bản mới từ bảng giá đang dùng: trả bảng gốc và số phiên bản kế tiếp = 2 | ✅ Đạt | 200 next=2 |
| PB33-02 | 1 | Tạo phiên bản 2 từ bảng giá đang dùng: Nháp, liên kết bản trước, giá mới + hiển thị giá cũ để so sánh | ✅ Đạt | 201 status=Draft v=2 prev=BG-2026-0013 giá cũ=[('T04945B', '100000.00', '120000.00'), ('T04945C', '50000.00', '50000.00')] |
| PB33-03 | 2 | Phiên bản cũ giữ nguyên nội dung và vẫn Đang áp dụng khi phiên bản mới còn Nháp | ✅ Đạt | status=Active dòng=['100000.00', '50000.00'] |
| PB33-04 | — | Đã có phiên bản dở (Nháp) thì không tạo thêm phiên bản thứ hai (UC-31 A3) | ✅ Đạt | 409 {"title": "Đã tồn tại phiên bản mới đang chờ xử lý."} |
| PB33-05 | 1 | Không tạo phiên bản mới từ bảng giá chưa duyệt (Nháp) - gợi ý sửa trực tiếp (UC-31 A2) | ✅ Đạt | 400 {"title": "Bảng giá chưa được duyệt, vui lòng chỉnh sửa trực tiếp."} |
| PB33-06 | 2 | Phiên bản mới có hiệu lực thì bản cũ ngừng áp dụng (Superseded); bản mới Đang áp dụng | ✅ Đạt | gửi duyệt=200 duyệt=204 kích hoạt=200; bản mới=Active, bản cũ=Superseded |
| PB33-07 | 3 | Giá cũ được bảo toàn trên bản cũ sau khi bản mới có hiệu lực (đơn giá 100000 giữ nguyên, bản mới 120000) | ✅ Đạt | bản cũ=[('T04945B', '100000.00'), ('T04945C', '50000.00')]; bản mới=[('T04945B', '120000.00'), ('T04945C', '50000.00')] |
| PB33-08 | 3 | Bảng thanh toán đã lập (mô phỏng SQL) vẫn trỏ bảng giá cũ và giữ đơn giá 100000; bản cũ không bị sửa | ✅ Đạt | đơn giá dòng thanh toán=100000.00; sửa bản cũ=400 {"title": "Bảng giá đã kết thúc vòng đời, chỉ được xem."} |
| PB33-09 | 1 | Ngày hiệu lực phiên bản mới phải sau ngày bắt đầu của phiên bản hiện hành (UC-31 bước 5) | ✅ Đạt | 400 {"title": "One or more validation errors occurred.", "errors": {"startDate": ["Ngày bắt đầu của phiên bản mới phải sau ngày bắt đầu của phiên bản hiện hành."]}} |

### PB-34 · Ban Giám đốc phê duyệt bảng giá

Nguồn: [PB-34 #72](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/72), UC-32. Cách thực hiện: Giám đốc duyệt, từ chối, yêu cầu chỉnh sửa trên các bảng giá có ngày hiệu lực quá khứ và tương lai; Kinh doanh và Kế toán thử quyết định trái quyền.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB34-00 | — | Tiền đề: Ban Giám đốc thấy bảng giá Chờ duyệt trong danh sách chờ; nhân viên Kinh doanh (không có quyền duyệt) không dùng được danh sách chờ duyệt | ✅ Đạt | GĐ thấy=True; NVKD gọi danh sách chờ duyệt=403 |
| PB34-01 | — | Người không phải người duyệt được giao (NVKD, Kế toán) không phê duyệt được (403) | ✅ Đạt | NVKD=403, Kế toán=403 |
| PB34-02 | 1 | Duyệt bảng giá có ngày bắt đầu ở tương lai (01/03/2027): chuyển Đã duyệt, chưa Đang áp dụng khi chưa đến ngày | ✅ Đạt | duyệt=204 status=Approved |
| PB34-03 | 1 | Chỉ có hiệu lực từ ngày bắt đầu: kích hoạt trước ngày bị 409; đến ngày bắt đầu thì Đang áp dụng | ✅ Đạt | trước ngày=409 {"title": "Chưa đến thời điểm hiệu lực của Bảng giá."}; đúng ngày=200 status=Active |
| PB34-04 | 1 | Duyệt bảng giá có ngày bắt đầu đã đến (01/01/2026): có hiệu lực (Đang áp dụng) khi tác vụ kích hoạt chạy | ✅ Đạt | ngay sau duyệt status=Approved; sau lượt chạy kích hoạt (activate-due, job chạy mỗi giờ)=Active, số bản kích hoạt={'activatedCount': 1} |
| PB34-04b | — | Quan sát: bảng giá duyệt xong có ngày bắt đầu đã qua vẫn ở trạng thái Đã duyệt cho tới lượt chạy kế tiếp của PriceListActivationJob (tối đa 1 giờ) | ℹ️ Quan sát | ngay sau duyệt=Approved |
| PB34-05 | 2 | Từ chối bắt buộc lý do (rỗng/khoảng trắng bị 400); từ chối có lý do -> Rejected, lý do hiển thị cho người lập | ✅ Đạt | không lý do=400/400; có lý do=204 status=Rejected lý do=Đơn giá cao hơn khung |
| PB34-06 | — | Quyết định lần hai trên hồ sơ đã xử lý không được ghi nhận (APR-02) | ✅ Đạt | 409 |
| PB34-07 | 3 | Từ chối phiên bản mới: bảng giá đang dùng vẫn Đang áp dụng với giá cũ, không đổi | ✅ Đạt | bản đang dùng=Active giá=100000.00; phiên bản mới=Rejected |
| PB34-08 | — | Hai bảng giá trùng kỳ cùng chờ duyệt: duyệt bảng thứ hai phải bị chặn vì trùng kỳ với bảng vừa duyệt (UC-32 A5, PRC-03) | ✅ Đạt | duyệt bảng 1=204; duyệt bảng 2=409 {"title": "Conflict", "detail": "Trùng thời gian hiệu lực với bảng giá BG-2026-0022 vừa được duyệt. Hãy chọn Yêu cầu sửa để Nhân viên kinh doanh cập nhật lại ngày hiệu lực."}; trạng thái bảng 2 … |
| PB34-09 | — | Yêu cầu chỉnh sửa: bảng giá trả về người lập kèm góp ý, sửa được (UC-32) | ✅ Đạt | 204 status=RevisionRequested góp ý=Bổ sung điều kiện |

### PB-50 · Xuất bảng giá đang áp dụng

Nguồn: [PB-50 #74](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/74), UC-49. Cách thực hiện: Kinh doanh gọi `GET /api/v1/pricelists/{id}/export-pdf`; tệp được trích văn bản bằng PDFKit để đối chiếu mã, phiên bản, thời gian áp dụng và đơn giá.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB50-01 | 1 | Xuất bảng giá đang hiệu lực ra PDF: 200, Content-Type application/pdf, tệp bắt đầu bằng %PDF | ✅ Đạt | 200 application/pdf attachment; filename=BangGia_BG-2026-0025_v1.pdf; filename*=UTF-8''BangGia_BG-2026-0025_v1.pdf 37649 byte |
| PB50-02 | 1 | PDF ghi rõ phiên bản (v1) và thời gian áp dụng (01/01/2026 - 31/12/2026), mã bảng giá, từng dòng dịch vụ/đơn vị/đơn giá | ✅ Đạt | nội dung PDF (rút gọn)='CÔNG TY ABC\nBẢNG GIÁ DỊCH VỤ\nBG-2026-0025 · Phiên bản 1\nThời gian áp dụng: 01/01/2026 – 31/12/2026\nKhách hàng: KH PDF 67436-320\nSTT Mã DV Tên dịch vụ ĐVT Đơn giá (VNĐ) Ghi chú\n1 T04945A Dịch vụ A đã … |
| PB50-03 | 1 | Chỉ xuất bảng giá đang hiệu lực: Nháp/Chờ duyệt/bản đã bị thay thế bị từ chối (4xx) | ✅ Đạt | Nháp=400 Chờ duyệt=400 bản cũ (Superseded)=400 {"title": "Chỉ xuất được Bảng giá đang áp dụng."} |
| PB50-04 | 1 | Phiên bản mới có hiệu lực xuất PDF ghi 'phiên bản 2' và giá mới | ✅ Đạt | 200 nội dung='CÔNG TY ABC\nBẢNG GIÁ DỊCH VỤ\nBG-2026-0026 · Phiên bản 2\nThời gian áp dụng: 01/11/2026 – 31/12/2027\nKhách hàng: KH PDF 67436-320\nSTT Mã DV Tên dịch vụ ĐVT Đơn giá (VNĐ) Ghi chú\n1 T04945A Dịch vụ A đã sửa 04945 … |
| PB50-05 | — | Quyền xuất: nhân viên Kinh doanh xuất được; Kế toán và người chưa đăng nhập không xuất được | ✅ Đạt | Kế toán=403; ẩn danh=401 |

### PB-52 · Gửi yêu cầu đăng ký sử dụng dịch vụ

Nguồn: [PB-52 #75](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/75), UC-51. Cách thực hiện: Người chưa đăng nhập gọi `POST /api/v1/service-registrations`; Kinh doanh xem `GET /api/v1/service-registrations`. Giao diện `/dang-ky-dich-vu` kiểm tra thêm ở phần giao diện.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB52-01 | 1 | Gửi đủ thông tin (doanh nghiệp, MST, người đại diện, liên hệ, nhu cầu) khi chưa đăng nhập -> 201 | ✅ Đạt | 201 {"id": "70685d65-7896-46a5-94f9-aa2f8b1a0d62", "requestCode": "YC-2026-0001", "status": "Submitted", "createdAt": "2026-12-03T14:56:25.735424+00:00"} |
| PB52-02 | 3 | Có mã yêu cầu YC-YYYY-NNNN và trạng thái ban đầu Chờ tiếp nhận (Submitted) | ✅ Đạt | requestCode=YC-2026-0001 status=Submitted |
| PB52-03 | 2 | Từng trường bắt buộc/định dạng sai đều bị từ chối 400 theo trường | ✅ Đạt | {'thiếu tên công ty': 400, 'thiếu MST': 400, 'MST sai': 400, 'thiếu người đại diện': 400, 'thiếu người liên hệ': 400, 'SĐT sai': 400, 'email sai': 400, 'thiếu nhu cầu': 400} |
| PB52-04 | 4 | Yêu cầu hiện trong danh sách của nhân viên Kinh doanh (được chuyển để xử lý) | ✅ Đạt | 200 1 yêu cầu; có yêu cầu vừa gửi=True |
| PB52-05 | 4 | Nhân viên Kinh doanh mở chi tiết đủ thông tin đã khai | ✅ Đạt | 200 |
| PB52-06 | 4 | Người ngoài Kinh doanh (Kế toán) và người chưa đăng nhập không xem được danh sách yêu cầu | ✅ Đạt | Kế toán=403, ẩn danh=401 |
| PB52-07 | — | Quan sát: gửi lại cùng MST (đã có yêu cầu đang chờ) | ℹ️ Quan sát | 201 {} |
| PB52-08 | — | Quan sát: gửi MST đã là khách hàng Active (UC-01 A5) | ℹ️ Quan sát | MST đã đổi sang khác: 201; MST hiện tại của KH: 201 {} |
| UI-05 | 2 | Trang /dang-ky-dich-vu: gửi form trống -> mỗi trường bắt buộc báo 'Vui lòng nhập thông tin này.' | ✅ Đạt | Quan sát trên giao diện |
| UI-06 | 3 | Trang /dang-ky-dich-vu: điền hợp lệ và gửi -> thông báo 'Đã tiếp nhận yêu cầu đăng ký', hiện mã yêu cầu và 'Bộ phận Kinh doanh sẽ liên hệ' | ✅ Đạt | Ảnh [service-registration-received.jpg](service-registration-received.jpg) |

### PB-58 · Khách hàng xem bảng giá và lịch sử phiên bản

Nguồn: [PB-58 #76](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/76), UC-57. Cách thực hiện: Hai khách hàng, mỗi bên có tài khoản cổng được kích hoạt, bảng giá phiên bản 1 và 2 (bản 2 có hiệu lực), cùng bảng Nháp, Chờ duyệt và Từ chối. Gọi `/api/v1/customer-portal/price-lists…` bằng token từng khách hàng.

| Mã | Ô | Kịch bản và kết quả mong đợi | Kết quả | Bằng chứng khi chạy |
|---|---:|---|---|---|
| PB58-01 | 1 | Khách hàng thấy bảng giá của mình (mã, dịch vụ, đơn vị, đơn giá, thời gian hiệu lực) khi đăng nhập cổng | ✅ Đạt | 200 1 bảng; mẫu={"id": "ad27622d-3ca5-4086-8941-3ac378eecc01", "code": "BG-2026-0028", "versionNumber": 2, "previousVersionId": "bc09b5d5-4a49-493b-a0bd-7396f19dd74c", "status": "Active", "isCurrent": true, "contractId": null, "c… |
| PB58-02 | 1 | Chi tiết có dịch vụ, đơn vị tính, đơn giá và thời gian hiệu lực | ✅ Đạt | 200 {"id": "ad27622d-3ca5-4086-8941-3ac378eecc01", "code": "BG-2026-0028", "versionNumber": 2, "previousVersionId": "bc09b5d5-4a49-493b-a0bd-7396f19dd74c", "previousVersionCode": "BG-2026-0027", "previousVersionNumber": 1, "statu… |
| PB58-03 | 2 | Phân biệt phiên bản đang áp dụng với phiên bản cũ trong lịch sử | ✅ Đạt | 200 {"priceListId": "ad27622d-3ca5-4086-8941-3ac378eecc01", "hasHistory": true, "versions": [{"id": "ad27622d-3ca5-4086-8941-3ac378eecc01", "code": "BG-2026-0028", "versionNumber": 2, "previousVersionId": "bc09b5d5-4a49-493b-a0bd… |
| PB58-04 | 2 | Danh sách ghi cờ/trạng thái: v2 Active (hiện hành), v1 Superseded (cũ) | ✅ Đạt | [(2, 'Active', True), (1, 'Superseded', False)] |
| PB58-05 | 3 | Không xem được bảng giá của khách hàng khác: truy cập trực tiếp theo id bị 404; danh sách không chứa | ✅ Đạt | chi tiết=404 lịch sử=404; có trong danh sách=False |
| PB58-06 | 3 | Chiều ngược lại: khách hàng kia chỉ thấy bảng giá của họ, không thấy bảng của khách hàng này | ✅ Đạt | 1 bảng; có bảng giá của KH khác=False |
| PB58-07 | 1 | Bảng giá chưa duyệt (Nháp, Chờ duyệt, Từ chối) không hiện cho khách hàng | ✅ Đạt | có trong danh sách của khách: {'Nháp': False, 'Chờ duyệt': False, 'Từ chối': False}; mở trực tiếp bản Nháp=404 |
| PB58-08 | — | Chưa đăng nhập: 401; token nhân viên: 401/403 | ✅ Đạt | ẩn danh=401; nhân viên=401 |
| PB58-09 | — | Quan sát: sau khi đăng xuất cổng khách hàng, token cũ gọi lại danh sách bảng giá | ℹ️ Quan sát | logout=200; gọi lại=401 |
| UI-04 | 1 | Cổng khách hàng, đăng nhập bằng tài khoản khách hàng: trang Bảng giá dịch vụ hiện bảng giá đang áp dụng (mã, phiên bản, hiệu lực, dịch vụ, đơn vị, đơn giá) và lịch sử phiên bản cũ có nhãn 'Phiên bản cũ - Bị thay thế' | ✅ Đạt | Ảnh [portal-price-lists.jpg](portal-price-lists.jpg) |

## Kiểm tra giao diện

Chạy bằng trình duyệt tích hợp trên `http://localhost:3000` (backend cổng 5080, cùng database thử). Đây là kiểm tra thủ công, không phải test E2E tự động.

1. **Đăng nhập sai** (UI-01): nhập `thuhuong` với mật khẩu sai, giao diện hiện thông báo đỏ và giữ tên đăng nhập. ![Đăng nhập sai mật khẩu](login-wrong-password.jpg)
2. **Trang chính và menu theo vai trò** (UI-02, UI-03): đăng nhập từng tài khoản rồi đọc menu bên trái.

| Tài khoản (vai trò) | Trang vào sau đăng nhập | Menu |
|---|---|---|
| `admin` (Quản trị) | `/bang-gia` | Bảng giá, Hồ sơ chờ duyệt, Danh mục dịch vụ, Người dùng, Vai trò và phân quyền, Nhật ký hệ thống |
| `minhanh` (Nhân viên Kinh doanh) | `/khach-hang` | Khách hàng, Hợp đồng, Bảng giá, Yêu cầu đăng ký dịch vụ |
| `duchung` (Giám đốc) | `/bang-gia` | Bảng giá, Hồ sơ chờ duyệt |
| `quocminh` (Pháp chế) | `/ho-so-cho-duyet` | Hồ sơ chờ duyệt |
| `thuhuong` (Nhân viên Kế toán) | `/bang-gia` | Bảng giá (trang báo 'Chức năng Bảng giá dành cho Kinh doanh') |

   ![Kế toán vào /bang-gia](accountant-menu-price-list.jpg)

3. **Cổng khách hàng** (UI-04): đăng nhập tài khoản khách hàng đã kích hoạt, mở `/cong-khach-hang/bang-gia`. ![Bảng giá trên cổng khách hàng](portal-price-lists.jpg)
4. **Đăng ký dịch vụ** (UI-05, UI-06): `/dang-ky-dich-vu` chặn form trống và báo lỗi từng trường; gửi hợp lệ trả mã `YC-2026-0014`. ![Đã tiếp nhận yêu cầu](service-registration-received.jpg)

## Quan sát và ranh giới

Điểm O1 là lỗi PB09-07; các điểm còn lại là hành vi ghi nhận, không làm sai ô nghiệm thu nào.

- **O1. Quyền xem Bảng giá và API Bảng giá lệch nhau (lỗi PB09-07).** Kế toán, Giám đốc, Quản trị (vai trò seed) và vai trò tự tạo có quyền `PriceList.View` thấy menu Bảng giá, nhưng `GET /api/v1/pricelists` chỉ cho vai trò Kinh doanh (`PriceListAccess.IsSales`), các vai trò còn lại nhận 403. Kế toán, Giám đốc, Quản trị đăng nhập xong được chuyển thẳng về `/bang-gia` và gặp thông báo 'Chức năng Bảng giá dành cho Kinh doanh' (UI-02, ảnh ở phần giao diện). [docs/deferred.md](../../deferred.md), mục 'Vai trò tùy chỉnh cho Bảng giá và Yêu cầu đăng ký dịch vụ', đã ghi nhận lệch này như nợ kỹ thuật và được sửa lại cho khớp kết quả kiểm thử.
- **O2. Kích hoạt Bảng giá theo lượt chạy hằng giờ.** Duyệt xong, Bảng giá có ngày bắt đầu đã qua vẫn ở trạng thái Đã duyệt cho tới lượt chạy kế tiếp của `PriceListActivationJob` (khi khởi động rồi mỗi giờ; PB34-04b). Kịch bản dùng `POST /api/v1/pricelists/activate-due` thay cho lượt chạy này. Phù hợp UC-32 'khi đến ngày hiệu lực, hệ thống tự chuyển'; chỉ cần lưu ý khi demo.
- **O3. Bảng thanh toán dựng bằng SQL.** Hệ thống chưa có chức năng lập Bảng thanh toán, nên PB32-10 và PB33-08 chèn trực tiếp một dòng `payment_sheets` và `payment_sheet_lines` vào database thử rồi kiểm tra hành vi thật của API Bảng giá. Khi có chức năng lập Bảng thanh toán, cần chạy lại hai kịch bản này qua giao diện.
- **O4. Mật khẩu tạm của tài khoản mới.** `POST /api/v1/users` không sinh mật khẩu tạm; tài khoản mới chỉ đăng nhập được sau khi Quản trị đặt lại mật khẩu (PB25-01). Đã ghi trong `docs/deferred.md` và [ADR 0011](../../adr/0011-mat-khau-tam-hien-mot-lan-cho-quan-tri.md).
- **O5. Xóa Vai trò.** Chưa có endpoint xóa Vai trò (PB09-09, `DELETE` trả 405); UC-09 A3.2 nằm ngoài nghiệm thu PB-09 và đã được hoãn trong `docs/deferred.md`.
- **O6. Yêu cầu đăng ký trùng.** Gửi lại cùng Mã số thuế hoặc Mã số thuế của Khách hàng đã có vẫn tạo yêu cầu mới (PB52-07, PB52-08). Nghiệm thu PB-52 không yêu cầu chặn; chi tiết yêu cầu có kèm Khách hàng trùng Mã số thuế để Kinh doanh tránh tạo trùng (UC-51, UC-01 A5).
- **O7. Phiên làm việc.** Sau khi đổi mật khẩu, chỉ các phiên **khác** bị vô hiệu, phiên đang đổi vẫn dùng tiếp, đúng UC-24 ('vô hiệu các phiên đăng nhập khác').
- Ngoài phạm vi TASK-42 và không kiểm thử: Hợp đồng, Phê duyệt Hợp đồng, Phụ lục, Sản lượng, Bảng thanh toán, Ký điện tử (các PB khác). Hồi quy chung do bộ test tự động của repo đảm nhiệm.

## Chạy lại

```bash
# 1. Backend trên database riêng (từ backend/src/Qtkd.Api)
export ConnectionStrings__Default='Host=localhost;Port=5432;Database=qtkd_task42_run;Username=<user>;Password=<mật khẩu>'
dotnet run --urls http://localhost:5080

# 2. Lấy token và gọi API
TOKEN=$(curl -s localhost:5080/api/v1/auth/login -H 'Content-Type: application/json' \
  -d '{"usernameOrEmail":"admin","password":"Admin@123"}' | jq -r .accessToken)
curl -s localhost:5080/api/v1/users -H "Authorization: Bearer $TOKEN"
```

- Bảng giá và phiên bản dùng `multipart/form-data` với các trường `customerId`, `startDate`, `endDate`, `note`, `Lines[0].ServiceId`, `Lines[0].UnitPrice` và header `Idempotency-Key` (UUID mới cho mỗi lần lưu).
- Duyệt Bảng giá: `GET /api/v1/approvals/pending` (token Giám đốc) lấy `instanceId`, rồi `POST /api/v1/approvals/{instanceId}/decision` với `{"decision":"Approve"}` hoặc `{"decision":"Reject","reason":"..."}`.
- Kích hoạt Bảng giá đến ngày hiệu lực không cần chờ job: `POST /api/v1/pricelists/activate-due` (tham số `asOf` để giả lập ngày).
- Tài khoản khách hàng: `POST /api/v1/customer-portal/accounts` trả `activationUrl` (chỉ môi trường Development), lấy `token` trong URL rồi `POST /api/v1/customer-portal/accounts/activate`.
- Mã số thuế hợp lệ là 10 chữ số hoặc 10 chữ số, dấu gạch ngang, 3 chữ số hậu tố (001 đến 999). Tỷ lệ thuế suất trong API là số từ 0 đến 1 (0.1 là 10%).

Ghi chú sau review TASK-43. Tham số HTTP asOf trong phần Chạy lại thuộc phiên bản được kiểm thử ở báo cáo này. Phiên bản hiện tại dùng thời gian máy chủ, còn test mô phỏng ngày ở service hoặc đồng hồ của tác vụ nền. Xem [đối chiếu Sprint 2](../sprint-2/danh-gia-sprint-2.md#đối-chiếu-review-pr-136).
