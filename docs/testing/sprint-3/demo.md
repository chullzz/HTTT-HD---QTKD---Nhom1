# Kịch bản demo Sprint 3

Kịch bản Sprint Review cho [TASK-73 (#197)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/197). Một Phụ lục của Hợp đồng Tân Cảng đi từ lúc đổi quy trình duyệt đến lúc hai bên ký xong. Thời lượng ước tính 15 phút.

Kết quả kiểm thử và lỗi còn lại: [task-73-ket-qua.md](task-73-ket-qua.md).

```mermaid
flowchart LR
    A[Quản trị đổi<br/>quy trình Phụ lục] --> B[Kinh doanh<br/>tạo Phụ lục]
    B --> C[Khai thác<br/>nhập sản lượng]
    C --> D[Khách hàng<br/>xác nhận bảng kê]
    D --> E[Trưởng phòng Khai thác<br/>khóa kỳ]
    E --> F[Pháp chế, Rà soát,<br/>Ban Giám đốc duyệt]
    F --> G[Ban Giám đốc ký]
    G --> H[Khách hàng ký<br/>bằng OTP]
```

## Chuẩn bị (trước buổi demo 30 phút)

1. Tạo database riêng cho demo để có đúng bộ dữ liệu mẫu. Trong terminal chạy backend:

   ```powershell
   $env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=qtkd_demo_s3;Username=postgres;Password=<mật khẩu>"
   cd backend/src/Qtkd.Api
   dotnet run
   ```

   Ứng dụng tự tạo database và nạp dữ liệu. Muốn diễn lại từ đầu thì đổi sang tên database khác.
2. Chạy frontend theo [README](../../../README.md#chạy-ứng-dụng), mở `http://localhost:3000`.
3. Chuẩn bị [PDF mẫu](../../../tests/e2e/fixtures/contract.pdf).
4. Mở mỗi vai ở một hồ sơ trình duyệt riêng và cho phép cửa sổ bật lên ở cửa sổ của Giám đốc.

| Vai | Tài khoản | Mật khẩu |
|---|---|---|
| Quản trị hệ thống | `admin` | `Admin@123` |
| Nhân viên Kinh doanh | `minhanh` | `Admin@123` |
| Nhân viên Khai thác | `minhhoang` | `Admin@123` |
| Trưởng phòng Khai thác | `quanghuy` | `Admin@123` |
| Nhân viên Pháp chế | `quocminh` | `Admin@123` |
| Người rà soát rủi ro | `hainam` | `Admin@123` |
| Giám đốc | `duchung` | `Admin@123` |
| Khách hàng Tân Cảng | `portal@tancang-demo.vn` | `Khachhang@123` |

## Kịch bản

### Màn 1. Đổi quy trình duyệt (PB-14, PB-15, PB-16, PB-22)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 1 | Quản trị | Quy trình phê duyệt → Loại hồ sơ **Phụ lục hợp đồng** → **Tạo phiên bản mới**, nhập tên, giữ sao chép từ v1 → **Lưu** | v2 ở Nháp, có sẵn hai bước |
| 2 | Quản trị | **Thêm bước** "Rà soát rủi ro", chọn Người dùng Đỗ Hải Nam → đưa bước này lên giữa | Thứ tự: Pháp chế, Rà soát rủi ro, Ban Giám đốc |
| 3 | Quản trị | **Kích hoạt** → xem so sánh hai phiên bản → **Xác nhận kích hoạt** | Báo số hồ sơ đang duyệt vẫn theo bản cũ; v2 Đang kích hoạt |
| 4 | Pháp chế | Hồ sơ chờ duyệt → mở `HD-2025-0006-PL02` | Hồ sơ này vẫn ghi Quy trình v1 |

### Màn 2. Tạo Phụ lục (PB-27)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 5 | Kinh doanh | Hợp đồng → `HD-2025-0006` → **Tạo phụ lục**. Chọn Thời hạn và Điều khoản thanh toán, nhập nội dung thay đổi và điều khoản thanh toán mới, ngày hiệu lực sau hôm nay 7 ngày, ngày kết thúc mới muộn hơn một năm, đính kèm PDF → **Lưu nháp** | Phụ lục `HD-2025-0006-PL03` ở Nháp; Hợp đồng gốc không đổi |

### Màn 3. Sản lượng và khóa kỳ (PB-35, PB-38, PB-39, PB-54)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 6 | Nhân viên Khai thác | Ghi nhận sản lượng → `HD-2025-0006`, từ ngày và đến ngày đều là ngày bắt đầu Hợp đồng → **Kiểm tra kỳ** → nhập DV-BX-01, ngày phát sinh là ngày của kỳ, số lượng 24, số chứng từ → **Lưu** | Dòng sản lượng vừa nhập |
| 7 | Nhân viên Khai thác | Đối soát và khóa kỳ → chọn kỳ vừa nhập → **Gửi yêu cầu đối soát** → **Phát hành & Gửi đối soát** | Chờ khách hàng đối soát |
| 8 | Khách hàng | Hồ sơ chờ xử lý → mở bảng kê → **Xác nhận bảng kê** | Báo xác nhận thành công |
| 9 | Trưởng phòng Khai thác | Đối soát và khóa kỳ → đợi trang tải xong → chọn kỳ → **Khóa kỳ sản lượng** → **Xác nhận khóa kỳ** | Đã khóa kỳ, báo đã gửi thông báo cho Kế toán |

### Màn 4. Duyệt Phụ lục (PB-12, PB-29, PB-30)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 10 | Kinh doanh | Mở Phụ lục → **Gửi duyệt** | Chờ duyệt |
| 11 | Pháp chế | Hồ sơ chờ duyệt → mở Phụ lục → **Đồng ý** | Khối so sánh tô vàng hai dòng thay đổi; Quy trình v2 |
| 12 | Người rà soát, rồi Giám đốc | Hồ sơ chờ duyệt → **Đồng ý** | Sau Giám đốc, Phụ lục Đã duyệt |

### Màn 5. Ký điện tử (PB-18, PB-19, PB-61)

| # | Vai | Thao tác | Kết quả phải thấy |
|---|---|---|---|
| 13 | Kinh doanh | Mở Phụ lục → **Gửi ký điện tử** → kiểm tra người ký → **Xác nhận gửi ký** | Đã tạo phiên ký; đợi khoảng 5–10 giây để phiên sang Đang ký |
| 14 | Giám đốc | Mở [địa chỉ phiên ký](#lấy-địa-chỉ-phiên-ký) → tích đã xem tài liệu → **Xác nhận và chuyển sang ký điện tử** → ở trang Dịch vụ ký, bấm **Xác thực chữ ký số** | Lượt 1 Đã ký |
| 15 | Khách hàng | Hồ sơ chờ xử lý → mở Phụ lục → **Mở trang ký điện tử** → **Gửi mã OTP** → nhập mã hiện trong thông báo, tích đã xem → **Xác nhận ký điện tử** | Phiên ký đã hoàn tất; Trạng thái hồ sơ vẫn là Đã duyệt |

#### Lấy địa chỉ phiên ký

Giao diện chưa có đường dẫn cho Giám đốc ([L3](task-73-ket-qua.md#l3-giao-diện-nội-bộ-thiếu-lối-vào-ký-và-nút-hủy-phiên-ký-pb-19-pb-20)). Chạy đoạn sau khi đã gửi ký (bước 13), đổi mã Phụ lục nếu cần:

```powershell
$api = "http://localhost:5080/api/v1"
$login = @{ usernameOrEmail = "minhanh"; password = "Admin@123" } | ConvertTo-Json
$auth = @{ Authorization = "Bearer $((Invoke-RestMethod "$api/auth/login" -Method Post -Body $login -ContentType application/json).accessToken)" }
$contract = Invoke-RestMethod "$api/contracts" -Headers $auth | ForEach-Object { $_ } | Where-Object code -eq "HD-2025-0006"
$addendum = (Invoke-RestMethod "$api/contracts/$($contract.id)" -Headers $auth).addenda | Where-Object code -eq "HD-2025-0006-PL03"
$session = (Invoke-RestMethod "$api/signing-sessions?documentType=Addendum&documentId=$($addendum.id)" -Headers $auth).currentSession
"http://localhost:3000/ky-dien-tu/$($session.id)"
```

### Màn 6. Từ chối ký và gửi lại (PB-20, PB-62), làm nếu còn thời gian

Lặp lại bước 5 và 10–14 để có Phụ lục `HD-2025-0006-PL04` đã được Giám đốc ký (đổi mã trong lệnh lấy địa chỉ). Sau đó Khách hàng **Từ chối ký** kèm lý do. Phiên ký thành Hủy ký, còn Phụ lục vẫn Đã duyệt.
Kinh doanh mở lại Phụ lục, bấm **Gửi ký điện tử**, đổi người ký phía Khách hàng rồi gửi lại.

## Tránh khi demo

- **Chỉ định cùng một người ở hai bước duyệt liền nhau:** thao tác trễ có thể duyệt luôn bước sau ([L1](task-73-ket-qua.md#l1-quyết-định-duyệt-gửi-trễ-được-tính-cho-bước-kế-tiếp-pb-12-apr-02)).
- **Chọn kỳ khi trang đối soát chưa tải xong:** khung kiểm tra có thể hiện số của kỳ khác ([L2](task-73-ket-qua.md#l2-khung-kiểm-tra-số-liệu-hiện-số-của-kỳ-khác-pb-37)).
- **Mở phiên ký ngay khi vừa gửi:** phiên còn Chờ gửi ký, tải lại sau vài giây.

## Khi có sự cố

| Sự cố | Xử lý |
|---|---|
| Màn 1–4 lỗi giữa chừng | Mở [ảnh lần chạy E2E](task-73-ket-qua.md#chuỗi-đã-chạy) để trình bày tiếp |
| Trình duyệt chặn cửa sổ Dịch vụ ký | Bấm **Mở trang Dịch vụ ký điện tử** ở khung bên phải |
| OTP hết hạn | Đợi hết thời gian chờ rồi **Gửi lại mã OTP** |
