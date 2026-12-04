# Kịch bản demo Sprint 2

Lịch sử demo Sprint 2, bắt đầu từ TASK-43. Kịch bản cho [TASK-43 (#105)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/105). Một Khách hàng mới đi từ lúc gửi yêu cầu đăng ký đến lúc xem được Bảng giá của mình, qua đủ các phòng ban. Thời lượng ước tính 15 phút.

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

1. Dùng nhánh Task-43 có chức năng gia hạn (`a79128b`) để diễn phần bổ sung, hoặc `main` sau khi thay đổi được merge. Trong terminal chạy backend, đặt `ConnectionStrings__Default` bằng giá trị `ConnectionStrings__Test` trong `backend/.env`, trỏ tới `qtkd_test`. Biến môi trường trong terminal được ưu tiên hơn file `.env`.
2. Chạy backend ở môi trường Development và frontend theo [README](../../../README.md#chạy-ứng-dụng). Backend tự áp migration và seed lên `qtkd_test`. Chạy test backend và E2E/demo lần lượt vì test backend tạo lại database test.
3. Từ thư mục gốc của repo, nạp dữ liệu demo:

   ```powershell
   node docs/testing/sprint-2/demo-data.mjs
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

**Muốn diễn lại từ đầu:** dừng backend, chuẩn bị lại `qtkd_test` sạch, khởi động backend và nạp lại dữ liệu. Việc chuẩn bị lại xóa dữ liệu thử đang có trong `qtkd_test`.

## Chạy E2E trước Sprint Review

Bản E2E hiện tại chạy trên nhánh Task-43 có ADR 0012, sau khi khởi động ứng dụng và nạp dữ liệu. Lần chạy lịch sử trên main tại 35c52d3 dùng bản spec ở fc020b3, trước bước gia hạn. Chạy từ thư mục gốc với Chrome đã cài đặt.

```powershell
cd tests/e2e
npm ci
npm test -- sprint-two.spec.mjs
```

Bài kiểm thử dùng giao diện cho đăng ký dịch vụ, đăng nhập, kiểm tra điều hướng theo quyền, xem Bảng giá trên Cổng khách hàng và tạo bản gia hạn từ cảnh báo. Các bước chuyển hồ sơ qua Kinh doanh, Pháp chế và Ban Giám đốc, cùng phần đối chiếu Nhật ký, gọi API thật. Mỗi lượt chạy tạo một Khách hàng, Hợp đồng và Bảng giá riêng trong `qtkd_test`.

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
| 11 | Kinh doanh | Bảng giá → **Tạo bảng giá**. Chọn Khách hàng và Hợp đồng vừa duyệt, ngày bắt đầu hôm qua, ngày kết thúc sau hôm nay 7 ngày, Dịch vụ BX-CONT giá `1450000` → **Lưu nháp** → **Gửi duyệt** | Hợp đồng bắt buộc, toàn bộ kỳ nằm trong thời hạn Hợp đồng. Bảng giá Chờ duyệt |
| 12 | Giám đốc | Hồ sơ chờ duyệt → **Đồng ý** | Bảng giá Đã duyệt |
| 13 | Người điều khiển máy | Chạy lệnh kích hoạt ở dưới | "Đã chuyển 1 Bảng giá sang Đang áp dụng" |
| 14 | Khách | Mở `/cong-khach-hang/bang-gia` | Thấy giá của mình, không thấy của Biển Đông |
| 15 | Kinh doanh | Mở Bảng giá → **Xuất PDF** | File PDF có phiên bản và thời gian áp dụng |

```powershell
node docs/testing/sprint-2/demo-data.mjs kich-hoat
```

Lệnh chạy lượt kích hoạt các Bảng giá đã tới hạn ngay để buổi demo tiếp tục. Tác vụ nền chạy định kỳ mỗi giờ ([ghi nhận về thời điểm áp dụng](danh-gia-sprint-2.md#lỗi-cần-sửa)).

### Màn 4a. Cảnh báo và gia hạn Bảng giá

Thực hiện tiếp trên Bảng giá vừa tạo theo [ADR 0012](../../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md). Cảnh báo trên trang Bảng giá được làm mới mỗi phút khi còn tối đa 14 ngày hoặc đã quá hạn, Hợp đồng còn hạn dài hơn và còn Dịch vụ chưa có giá đã duyệt tiếp nối.

| Vai | Thao tác | Kết quả phải thấy |
|---|---|---|
| Kinh doanh | Mở danh sách Bảng giá | Cảnh báo còn 7 ngày, kèm mã Hợp đồng và lựa chọn gia hạn hoặc tạo Bảng giá mới |
| Kinh doanh | **Gia hạn bảng giá**, chọn ngày kết thúc mới trong thời hạn Hợp đồng → **Tạo bản gia hạn** | Phiên bản 2 ở Nháp, giữ nguyên đơn giá, bắt đầu từ ngày sau khi bản cũ hết hạn |
| Kinh doanh | Quay lại danh sách rồi mở phiên bản đang xử lý → **Gửi duyệt** | Cảnh báo còn hiển thị, có đường dẫn tới phiên bản kế tiếp |
| Giám đốc | **Đồng ý** bản gia hạn | Bản gia hạn Đã duyệt, chờ tới ngày bắt đầu để kích hoạt |
| Kinh doanh | Mở lại danh sách Bảng giá | Cảnh báo bản cũ được gỡ vì đã có giá đã duyệt tiếp nối đủ các Dịch vụ |

Lựa chọn **Tạo bảng giá mới cho Hợp đồng** mở form với Khách hàng và Hợp đồng được chọn sẵn. Thử bỏ Hợp đồng hoặc nhập ngày vượt thời hạn Hợp đồng để kiểm tra thông báo lỗi.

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
- **Nhập sai mật khẩu 5 lần:** tài khoản bị khóa 15 phút, Quản trị không mở sớm được.
- **Demo trước 7 giờ sáng:** Bảng giá bắt đầu hôm nay chưa kích hoạt được.

## Khi có sự cố

| Sự cố | Xử lý |
|---|---|
| Màn 1–3 lỗi giữa chừng | Chuyển sang Biển Đông, đã có Hợp đồng và Bảng giá; làm tiếp từ màn 5 |
| Trang báo hết phiên | Đăng nhập lại; dữ liệu vẫn còn |
| Script báo "đã có Dịch vụ" | Kiểm tra dữ liệu demo đã nạp. Muốn nạp từ đầu thì chuẩn bị lại `qtkd_test` sạch rồi khởi động backend và chạy script |

## Ảnh demo gia hạn

Ảnh chụp ở lượt kiểm chứng a79128b.

![Cảnh báo Bảng giá sắp hết hạn](evidence/price-list-expiry-alert.png)

![Hộp thoại gia hạn Bảng giá](evidence/price-list-renewal.png)
