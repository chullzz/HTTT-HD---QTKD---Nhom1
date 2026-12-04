# Kịch bản demo Sprint 2

Kịch bản cho [TASK-43 (#105)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/105). Một Khách hàng mới đi từ lúc gửi yêu cầu đăng ký đến lúc xem được Bảng giá của mình, qua đủ các phòng ban. Thời lượng ước tính 15 phút.

Kết quả kiểm thử và các lỗi còn lại: [đánh giá Sprint 2](danh-gia-sprint-2.md).

```mermaid
flowchart LR
    A[Khách gửi yêu cầu<br/>đăng ký dịch vụ] --> B[Kinh doanh tạo<br/>hồ sơ Khách hàng]
    B --> C[Khách kích hoạt<br/>tài khoản cổng]
    C --> D[Kinh doanh lập<br/>Hợp đồng, gửi duyệt]
    D --> E[Pháp chế<br/>yêu cầu sửa]
    E --> F[Kinh doanh sửa,<br/>gửi lại]
    F --> G[Pháp chế và<br/>Ban Giám đốc duyệt]
    G --> H[Kinh doanh lập<br/>Bảng giá]
    H --> I[Ban Giám đốc<br/>duyệt giá]
    I --> J[Khách xem giá<br/>trên cổng]
    J --> K[Quản trị tra<br/>nhật ký]
```

## Chuẩn bị (trước buổi demo 30 phút)

Máy đã cài đặt theo [README của repo](../../../README.md#cài-đặt-lần-đầu).

1. Lấy `main` mới nhất. Trong terminal dùng để chạy backend, đặt `ConnectionStrings__Default` theo cấu hình PostgreSQL cục bộ với tên database riêng, ví dụ `qtkd_demo`. Biến môi trường trong terminal được ưu tiên hơn `backend/.env`.
2. Chạy backend ở môi trường Development và frontend theo [README](../../../README.md#chạy-ứng-dụng). Backend tự tạo database demo.
3. Từ thư mục gốc của repo, nạp dữ liệu demo:

   ```powershell
   node docs/testing/task-43/demo-data.mjs
   ```

   Lệnh tạo 3 Dịch vụ và một Khách hàng có sẵn (Thủy sản Biển Đông) với Hợp đồng, Bảng giá đang áp dụng và tài khoản cổng.
4. Chuẩn bị [PDF mẫu](../../../tests/e2e/fixtures/contract.pdf) để đính kèm Hợp đồng.
5. Dùng hồ sơ trình duyệt riêng cho từng vai nội bộ để giữ phiên đăng nhập. Mở thêm cửa sổ cho Khách hàng.

| Cửa sổ | Vai | Tài khoản | Mật khẩu |
|---|---|---|---|
| 1 | Nhân viên Kinh doanh | `minhanh` | `Admin@123` |
| 2 | Nhân viên Pháp chế | `quocminh` | `Admin@123` |
| 3 | Giám đốc | `duchung` | `Admin@123` |
| 4 | Quản trị hệ thống | `admin` | `Admin@123` |
| 5 | Khách hàng | tạo trong lúc demo | `Khach@123` |

**Muốn diễn lại từ đầu:** đổi sang tên database khác (`qtkd_demo2`…), khởi động lại backend, chạy lại bước 3.

## Chạy E2E trước Sprint Review

Sau khi chạy ứng dụng và nạp dữ liệu, chạy từ thư mục gốc của repo với Chrome đã cài đặt.

```powershell
cd tests/e2e
npm ci
npm test -- sprint-two.spec.mjs
```

Bài kiểm thử dùng giao diện cho đăng ký dịch vụ, đăng nhập, kiểm tra điều hướng theo quyền và xem Bảng giá trên Cổng khách hàng. Các bước chuyển hồ sơ qua Kinh doanh, Pháp chế và Ban Giám đốc, cùng phần đối chiếu Nhật ký, gọi API thật. Mỗi lượt chạy tạo một Khách hàng, Hợp đồng và Bảng giá riêng. Dùng database thử riêng nếu muốn giữ nguyên dữ liệu đã chuẩn bị cho buổi demo.

## Kịch bản

### Màn 1. Khách hàng đăng ký (PB-52, PB-07)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 1 | Khách | Mở `http://localhost:3000/dang-ky-dich-vu`, nhập: Công ty TNHH Nông sản Miền Tây, mã số thuế `0301234567`, email `lan@mientay.example`, các ô còn lại tùy ý. Gửi | Mã yêu cầu `YC-…` |
| 2 | Kinh doanh | Yêu cầu đăng ký dịch vụ → chọn Nông sản Miền Tây → **Tạo hồ sơ khách hàng** → **Lưu khách hàng** | Form điền sẵn; có mã `KH-…` |
| 3 | Khách | Mở `/cong-khach-hang/dang-ky`, đăng ký với **cùng mã số thuế**, mật khẩu `Khach@123` → **Kích hoạt tài khoản** → đăng nhập | Tài khoản đã liên kết với Nông sản Miền Tây |

Phải làm bước 2 trước bước 3. Kích hoạt khi chưa có hồ sơ Khách hàng thì tài khoản không được liên kết ([lỗi 4](danh-gia-sprint-2.md#lỗi-cần-sửa)).

### Màn 2. Phân quyền (PB-09)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 4 | Quản trị | Vai trò và phân quyền → **Ma trận 6 Phòng ban** | Quyền của từng phòng ban |
| 5 | Kinh doanh | Gõ thẳng địa chỉ `/vai-tro-phan-quyen` | "Bạn không có quyền truy cập chức năng này" |

### Màn 3. Lập, sửa và duyệt Hợp đồng (PB-17)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 6 | Kinh doanh | Khách hàng → mở hồ sơ Nông sản Miền Tây → **Tạo hợp đồng**. Nhập tên, ngày hiệu lực từ hôm qua đến cuối năm sau, giá trị `2400000000`, hai ô điều khoản, đính kèm PDF → **Lưu nháp** → **Gửi duyệt** | Hợp đồng Chờ duyệt, không còn sửa được |
| 7 | Pháp chế | Hồ sơ chờ duyệt → mở hồ sơ → **Yêu cầu sửa**, lý do "Bổ sung mức phạt chậm thanh toán" | Hồ sơ trả về người phụ trách |
| 8 | Kinh doanh | Mở lại Hợp đồng → **Chỉnh sửa** điều khoản thanh toán → **Lưu** → **Gửi duyệt** | Thấy góp ý của Pháp chế trước khi sửa |
| 9 | Pháp chế, rồi Giám đốc | Hồ sơ chờ duyệt → mở hồ sơ → **Đồng ý** | Hợp đồng Đã duyệt |
| 10 | Kinh doanh | Mở lại Hợp đồng | Không sửa được, được hướng dẫn tạo phụ lục |

### Màn 4. Bảng giá (PB-31, PB-34, PB-58, PB-50)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 11 | Kinh doanh | Bảng giá → **Tạo bảng giá**. Chọn Khách hàng, Hợp đồng vừa duyệt, ngày bắt đầu đã tới hạn và nằm trong thời hạn Hợp đồng, Dịch vụ BX-CONT giá `1450000` → **Lưu nháp** → **Gửi duyệt** | Bảng giá Chờ duyệt |
| 12 | Giám đốc | Hồ sơ chờ duyệt → **Đồng ý** | Bảng giá Đã duyệt |
| 13 | Người điều khiển máy | Chạy lệnh kích hoạt ở dưới | "Đã chuyển 1 Bảng giá sang Đang áp dụng" |
| 14 | Khách | Mở `/cong-khach-hang/bang-gia` | Thấy giá của mình, không thấy của Biển Đông |
| 15 | Kinh doanh | Mở Bảng giá → **Xuất PDF** | File PDF có phiên bản và thời gian áp dụng |

```powershell
node docs/testing/task-43/demo-data.mjs kich-hoat
```

Lệnh chạy lượt kích hoạt các Bảng giá đã tới hạn ngay để buổi demo tiếp tục. Tác vụ nền chạy định kỳ mỗi giờ ([ghi nhận về thời điểm áp dụng](danh-gia-sprint-2.md#lỗi-cần-sửa)).

### Màn 5. Đổi giá mà vẫn giữ giá cũ (PB-33), làm nếu còn thời gian

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 16 | Kinh doanh | Mở Bảng giá của Biển Đông → **Tạo phiên bản mới**, ngày bắt đầu hôm nay, giá BX-CONT `1600000` → lưu → **Gửi duyệt** | Đơn giá cũ và mới cạnh nhau |
| 17 | Giám đốc | **Đồng ý**, sau đó chạy lại lệnh kích hoạt | Phiên bản 2 Đang áp dụng |
| 18 | Khách | Đăng xuất, đăng nhập `ngan@biendong.example` / `Khach@123` → Bảng giá | Phiên bản 2 đang áp dụng, phiên bản 1 nằm trong lịch sử |

### Màn 6. Nhật ký (PB-13, PB-49)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 19 | Quản trị | Nhật ký hệ thống → Loại đối tượng **Hợp đồng** → **Tìm kiếm** | Có bản ghi gửi duyệt, yêu cầu sửa và phê duyệt, kèm người và thời điểm |
| 20 | Quản trị | Đổi Loại đối tượng sang **Bảng giá** | Có bản ghi gửi duyệt, phê duyệt và kích hoạt |

## Tránh khi demo

- **Tra nhật ký theo mã Hợp đồng:** kết quả thiếu các bước phê duyệt. Lọc theo Loại đối tượng.
- **Để Giám đốc, Quản trị ở trang Bảng giá:** họ vào thẳng trang này sau khi đăng nhập và thấy thông báo chặn. Mở sẵn Hồ sơ chờ duyệt, Nhật ký hệ thống.
- **Dừng ở danh sách Bảng giá:** cột thời gian đang hiển thị sai định dạng. Mở thẳng chi tiết.
- **Nhập sai mật khẩu 5 lần:** tài khoản bị khóa 15 phút, Quản trị không mở sớm được.
- **Demo trước 7 giờ sáng:** Bảng giá bắt đầu hôm nay chưa kích hoạt được.

## Khi có sự cố

| Sự cố | Xử lý |
|---|---|
| Màn 1–3 lỗi giữa chừng | Chuyển sang Biển Đông, đã có Hợp đồng và Bảng giá; làm tiếp từ màn 5 |
| Trang báo hết phiên | Đăng nhập lại; dữ liệu vẫn còn |
| Script báo "đã có Dịch vụ" | Database đã nạp rồi; dùng tiếp, hoặc đổi tên database để làm lại |
