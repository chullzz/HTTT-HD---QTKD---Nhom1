# Kịch bản demo cuối kỳ: toàn hệ thống

Kịch bản tổng duyệt cho [TASK-101 (#296)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/296). Một Khách hàng mới đi từ lúc lập hồ sơ đến lúc trả hết nợ. Thời lượng ước tính 25 phút.

Kết quả kiểm thử và lỗi còn lại: [task-101-ket-qua.md](task-101-ket-qua.md).

```mermaid
flowchart LR
    A[Khách hàng<br/>và Hợp đồng] --> B[Duyệt<br/>và ký hai bên]
    B --> C[Phụ lục<br/>và Bảng giá]
    C --> D[Sản lượng<br/>và khóa kỳ]
    D --> E[Bảng thanh toán:<br/>đối soát, duyệt, ký]
    E --> F[Công nợ<br/>và thu tiền]
```

## Chuẩn bị (trước buổi demo 30 phút)

1. Chạy backend với database riêng. Giữ nguyên terminal này suốt buổi, vì kịch bản có hai lần khởi động lại backend và `Jwt__Key` cố định giúp không ai phải đăng nhập lại:

   ```powershell
   $env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=qtkd_demo_s4;Username=postgres;Password=<mật khẩu>"
   $env:Jwt__Key = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
   cd backend/src/Qtkd.Api
   dotnet run
   ```

   Ứng dụng tự tạo database và nạp [dữ liệu mẫu](../../du-lieu-mau-dev.md). Muốn diễn lại từ đầu thì đổi sang tên database khác.
2. Chạy frontend theo [README](../../../README.md#chạy-ứng-dụng), mở `http://localhost:3000`.
3. Chuẩn bị [PDF mẫu](../../../tests/e2e/fixtures/contract.pdf).
4. Mở mỗi vai ở một hồ sơ trình duyệt riêng và cho phép cửa sổ bật lên ở cửa sổ của Giám đốc.
5. Mở thêm một terminal PowerShell và dán hàm ở mục [Lấy địa chỉ phiên ký](#lấy-địa-chỉ-phiên-ký).

| Vai | Tài khoản | Mật khẩu |
|---|---|---|
| Nhân viên Kinh doanh | `minhanh` | `Admin@123` |
| Nhân viên Pháp chế | `quocminh`, và `thitrang` nếu trình bày race condition | `Admin@123` |
| Giám đốc | `duchung` | `Admin@123` |
| Nhân viên Khai thác | `minhhoang` | `Admin@123` |
| Trưởng phòng Khai thác | `quanghuy` | `Admin@123` |
| Nhân viên Kế toán | `thuhuong` | `Admin@123` |
| Khách hàng | tạo ở bước 2: `mai@saomai.example` | `Khach@123` |

Ngày trong kịch bản tính theo **D** là ngày demo. Ví dụ demo ngày 28/12/2026 thì D−40 là 18/11/2026.

## Kịch bản

### Màn 1. Khách hàng và Hợp đồng (PB-01, PB-02, PB-03, PB-07)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 1 | Kinh doanh | Khách hàng → nhập "Công ty CP Vận tải Sao Mai", Mã số thuế `0319990101`, địa chỉ, người đại diện, người liên hệ Lê Mai, điện thoại, email `mai@saomai.example` → **Lưu khách hàng** | Có mã `KH-…` |
| 2 | Khách hàng | Mở `/cong-khach-hang/dang-ky`, đăng ký đúng Mã số thuế và email trên → **Kích hoạt tài khoản** → đăng nhập | Báo tài khoản đã liên kết với Sao Mai |
| 3 | Kinh doanh | Hợp đồng → **Tạo hợp đồng**: chọn Sao Mai, D−40 đến D+320, giá trị 1.800.000.000, điều khoản thanh toán 30 ngày, điều khoản dịch vụ, đính kèm PDF → lưu → **Gửi duyệt** → **Xác nhận gửi duyệt** | Hợp đồng `HD-<năm>-0001` Chờ duyệt |

### Màn 2. Duyệt và ký Hợp đồng (PB-04, PB-05, PB-06, PB-18, PB-19, PB-61)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 4 | Pháp chế, rồi Giám đốc | Hồ sơ chờ duyệt → mở Hợp đồng → **Đồng ý** → **Xác nhận Đồng ý** | Giám đốc chỉ thấy Hợp đồng sau khi Pháp chế Đồng ý; cuối cùng là Đã duyệt |
| 5 | Kinh doanh | **Ngay sau bước 4:** mở lại Hợp đồng → **Gửi ký điện tử** → **Xác nhận gửi ký** | Đã tạo phiên ký |
| 6 | Giám đốc | Mở [địa chỉ phiên ký](#lấy-địa-chỉ-phiên-ký) → tích đã xem tài liệu → **Xác nhận và chuyển sang ký điện tử** → **Xác thực chữ ký số** | Lượt 1 Đã ký |
| 7 | Khách hàng | Hồ sơ chờ xử lý → mở Hợp đồng → **Mở trang ký điện tử** → **Gửi mã OTP** → nhập mã hiện trên trang, tích đã xem → **Xác nhận ký điện tử** | Phiên ký đã hoàn tất |
| 8 | Người điều khiển | Khởi động lại backend (`Ctrl+C`, rồi `dotnet run`). Tác vụ đổi trạng thái theo ngày chạy lúc khởi động, sau đó mỗi giờ | Kinh doanh tải lại trang: Hợp đồng **Hiệu lực** |

### Màn 3. Phụ lục và Bảng giá (PB-27, PB-29, PB-30, PB-31, PB-34)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 9 | Kinh doanh | **Tạo phụ lục**: chọn Bổ sung dịch vụ và Điều khoản thanh toán, nhập nội dung, điều khoản mới "Thanh toán trong 20 ngày", hiệu lực D−30, đính kèm PDF → **Lưu nháp** → **Gửi duyệt** | Phụ lục Chờ duyệt; Hợp đồng gốc không đổi |
| 10 | Pháp chế, rồi Giám đốc | Hồ sơ chờ duyệt → mở Phụ lục → **Đồng ý** | Khối so sánh với Hợp đồng gốc; Phụ lục Đã duyệt |
| 11 | Người điều khiển | Khởi động lại backend lần hai | Hợp đồng gốc hiện điều khoản thanh toán 20 ngày |
| 12 | Kinh doanh | Bảng giá → **Tạo bảng giá**: Sao Mai, Hợp đồng vừa ký, D−40 đến D+320, `DV-BX-01` giá 1.250.000, `DV-VC-01` giá 2.000.000 → **Lưu nháp** → **Gửi duyệt** → **Xác nhận gửi** | Bảng giá Chờ duyệt |
| 13 | Giám đốc | Hồ sơ chờ duyệt → mở Bảng giá → **Đồng ý** | Bảng giá Đã duyệt |

### Màn 4. Sản lượng và khóa kỳ (PB-35, PB-38, PB-39, PB-54)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 14 | Nhân viên Khai thác | Ghi nhận sản lượng → **tải lại trang** → chọn Hợp đồng Sao Mai, D−20 đến D−11, đặt tên kỳ → **Kiểm tra kỳ** → nhập `DV-BX-01` 24 ngày D−18, rồi `DV-VC-01` 3,5 ngày D−15, mỗi dòng có số chứng từ → **Lưu** | Hai dòng sản lượng |
| 15 | Nhân viên Khai thác | Đối soát và khóa kỳ → đợi trang tải xong, chọn kỳ → **Gửi yêu cầu đối soát** → **Phát hành & Gửi đối soát** | Chờ khách hàng đối soát |
| 16 | Khách hàng | Hồ sơ chờ xử lý → mở bảng kê → **Xác nhận bảng kê** | Báo xác nhận thành công |
| 17 | Trưởng phòng Khai thác | Đối soát và khóa kỳ → chọn kỳ → **Khóa kỳ sản lượng** → **Xác nhận khóa kỳ** | Đã khóa kỳ, báo Kế toán |

### Màn 5. Bảng thanh toán (PB-40, PB-42, PB-43, PB-44)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 18 | Kế toán | Bảng thanh toán → **Lập bảng thanh toán** → chọn Khách hàng, Hợp đồng, kỳ → **Tính bảng thanh toán** → **Lưu bảng thanh toán** | Tổng cộng **40.100.000 đồng** (37.000.000 + thuế 3.100.000) |
| 19 | Kế toán | **Gửi đối soát** → xác nhận trong hộp thoại | Chờ khách hàng đối soát |
| 20 | Khách hàng | Bảng thanh toán → mở bảng → **Xác nhận / Phản hồi bảng thanh toán** → **Xác nhận bảng thanh toán** | Báo xác nhận thành công |
| 21 | Kế toán, rồi Giám đốc | Kế toán tải lại trang → **Gửi duyệt** → **Xác nhận gửi duyệt**. Giám đốc: Hồ sơ chờ duyệt → **Đồng ý** | Bảng Đã duyệt |
| 22 | Kế toán, Giám đốc, Khách hàng | Kế toán tải lại trang → **Gửi ký điện tử** → **Xác nhận gửi ký**. Giám đốc ký như bước 6. Khách hàng: Bảng thanh toán → mở bảng → **Ký điện tử bảng thanh toán** → ký như bước 7 | Hai lượt Đã ký |
| 23 | Kế toán | Tải lại trang → **Phát hành** → kiểm tra hạn thanh toán → **Xác nhận phát hành** | Đã phát hành; khối Công nợ còn 40.100.000 đồng |

### Màn 6. Công nợ và thu tiền (PB-46, PB-47, PB-63, PB-64)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 24 | Kế toán | **Xem chi tiết Công nợ** → **Ghi nhận thanh toán** 15.000.000, số chứng từ UNC-01 → **Lưu** | Còn nợ 25.100.000 đồng |
| 25 | Khách hàng | Công nợ → xem số còn nợ → **Gửi đề nghị đối chiếu / bổ sung chứng từ** → chọn khoản, nhập nội dung → **Gửi đề nghị đối chiếu** | Có mã `YC-…` |
| 26 | Kế toán | Đối chiếu công nợ KH → mở đề nghị → chọn Đã xử lý, nhập trả lời → **Lưu cập nhật xử lý** | Đề nghị Đã xử lý |
| 27 | Kế toán | Theo dõi công nợ → mở khoản của Sao Mai → **Ghi nhận thanh toán** 25.100.000 → **Lưu** | Đã thanh toán, còn nợ 0 |

### Lấy địa chỉ phiên ký

Giao diện chưa có đường dẫn cho Giám đốc ([L3](../sprint-3/task-73-ket-qua.md#l3-giao-diện-nội-bộ-thiếu-lối-vào-ký-và-nút-hủy-phiên-ký-pb-19-pb-20)). Dán hàm này một lần:

```powershell
function Get-SigningLink($user, $path, $type, $code) {
  $api = "http://localhost:5080/api/v1"
  $login = @{ usernameOrEmail = $user; password = "Admin@123" } | ConvertTo-Json
  $token = (Invoke-RestMethod "$api/auth/login" -Method Post -Body $login -ContentType application/json).accessToken
  $auth = @{ Authorization = "Bearer $token" }
  $list = Invoke-RestMethod "$api/$path" -Headers $auth
  $document = $list | ForEach-Object { $_ } | Where-Object code -eq $code
  $session = (Invoke-RestMethod "$api/signing-sessions?documentType=$type&documentId=$($document.id)" -Headers $auth).currentSession
  "http://localhost:3000/ky-dien-tu/$($session.id)"
}
```

Sau bước 5 và bước 22, chạy lệnh tương ứng rồi mở địa chỉ in ra. Đổi mã theo mã đang hiện trên màn hình:

```powershell
Get-SigningLink minhanh contracts Contract HD-2026-0001
```

```powershell
Get-SigningLink thuhuong payment-sheets PaymentSheet TT-2026-0001
```

## Trình bày sáu ràng buộc kỹ thuật (mục 5.5)

| Ràng buộc | Nói ở bước | Cách cho xem |
|---|---|---|
| Phân quyền theo ngữ cảnh | 4 | Trước khi Pháp chế Đồng ý, danh sách của Giám đốc chưa có Hợp đồng |
| Race condition khi duyệt | 4 | Mở cùng Hợp đồng ở `quocminh` và `thitrang`, cả hai bấm Đồng ý: người sau nhận "đã được xử lý" |
| Event/Outbox, tích hợp ký | 5–8 | Hợp đồng vẫn Đã duyệt trong lúc ký; tắt backend không mất phiên ký |
| Dữ liệu lịch sử | 18 | Cột Bảng giá áp dụng ghi rõ mã và phiên bản |
| Double submit | 24 | Bấm **Lưu** nhiều lần chỉ ghi một khoản |

## Tránh khi demo

- **Để lâu giữa bước 4 và bước 5:** nếu tác vụ mỗi giờ chạy trước, Hợp đồng sang Hiệu lực và không gửi ký được nữa ([L5](task-101-ket-qua.md#l5-hợp-đồng-đã-tới-ngày-hiệu-lực-có-thể-không-gửi-ký-được-pb-18)). Khởi động lại backend ngay trước buổi demo để có đủ một giờ.
- **Dùng trang đã mở sẵn:** trang không tự cập nhật khi vai khác vừa thao tác. Tải lại trang khi chuyển vai.
- **Chọn kỳ khi trang đối soát chưa tải xong:** khung kiểm tra có thể hiện số của kỳ khác ([L2](../sprint-3/task-73-ket-qua.md#l2-khung-kiểm-tra-số-liệu-hiện-số-của-kỳ-khác-pb-37)).
- **Mở mục Bảng giá bằng Giám đốc hoặc Kế toán:** trang báo không có quyền. Hai vai này gặp thông báo đó ngay khi đăng nhập, chọn mục khác ở menu để đi tiếp.

## Khi có sự cố

| Sự cố | Xử lý |
|---|---|
| Lỗi giữa chừng | Trình bày tiếp bằng [ảnh lần chạy E2E](task-101-ket-qua.md#chuỗi-đã-chạy), hoặc hồ sơ có sẵn trong [dữ liệu mẫu](../../du-lieu-mau-dev.md) |
| Phiên ký còn Chờ gửi ký | Đợi vài giây rồi tải lại |
| Trình duyệt chặn cửa sổ Dịch vụ ký | Bấm **Mở trang Dịch vụ ký điện tử** ở khung bên phải |
| OTP hết hạn | Đợi hết thời gian chờ rồi **Gửi lại mã OTP** |
| Mọi vai bị đăng xuất sau khi khởi động lại backend | Terminal mất biến `Jwt__Key`; đăng nhập lại và diễn tiếp |
