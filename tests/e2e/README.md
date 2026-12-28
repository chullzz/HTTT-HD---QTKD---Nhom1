# Kiểm thử E2E (Playwright)

## Toàn hệ thống

`full-system.spec.mjs` đưa một Khách hàng mới đi từ Hợp đồng đến khi trả hết nợ, và kiểm sáu ràng buộc kỹ thuật mục 5.5 ngay trên các hồ sơ đó ([kết quả TASK-101](../../docs/testing/sprint-4/task-101-ket-qua.md)). Cách chạy giống [Sprint 3](#sprint-3), thêm một biến trước khi chạy backend để Hợp đồng sang Hiệu lực trong 30 giây thay vì một giờ:

```powershell
$env:Contracts__LifecycleJobIntervalSeconds = "30"
```

Sau đó chạy `npm test -- full-system.spec.mjs`. Mỗi lượt tạo Khách hàng với Mã số thuế ngẫu nhiên nên chạy lại được trên cùng database.

## Sprint 3

`sprint-three.spec.mjs` chạy chuỗi Cấu hình quy trình → Phụ lục → Sản lượng → Khóa kỳ → Duyệt → Ban Giám đốc ký → Khách hàng ký ([kết quả TASK-73](../../docs/testing/sprint-3/task-73-ket-qua.md)). Spec cần database có bộ dữ liệu mẫu Development và Dịch vụ ký mô phỏng, cả hai bật sẵn khi chạy backend ở `Development`.

1. Chạy backend với database riêng. Biến đặt trong terminal được ưu tiên hơn `backend/.env`:

   ```powershell
   $env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=qtkd_e2e_s3;Username=postgres;Password=<mật khẩu>"
   cd backend/src/Qtkd.Api
   dotnet run
   ```

2. Chạy frontend theo [README](../../README.md#chạy-ứng-dụng).
3. Chạy spec:

   ```powershell
   cd tests/e2e
   npm ci
   $env:E2E_BASE_URL = "http://localhost:3000"
   npm test -- sprint-three.spec.mjs
   ```

Mỗi lượt tạo thêm Phụ lục, một phiên bản quy trình Phụ lục và một kỳ sản lượng một ngày trên `HD-2025-0006`. Chạy lại được khoảng 30 lượt trên cùng database; hết ngày trống thì đổi tên database.

Hàm gọi API dùng chung nằm ở `support/api.mjs`, đăng nhập và ký trên trình duyệt ở `support/desk.mjs`.

## Sprint 2

Chạy riêng `npm test -- sprint-two.spec.mjs` trên database không nạp dữ liệu nghiệp vụ mẫu (`Seed__BusinessDataEnabled=false`), sau khi khởi động ứng dụng và nạp dữ liệu thử theo [hướng dẫn TASK-43](../../docs/testing/sprint-2/README.md#chạy-e2e-trước-sprint-review). Bài kiểm thử dùng phiên đăng nhập JWT hiện tại.

Luồng hiện tại kiểm tra thêm cảnh báo Bảng giá sắp hết hạn, chọn Hợp đồng sẵn từ cảnh báo, tạo bản gia hạn giữ nguyên đơn giá, gửi duyệt và dừng cảnh báo sau khi giá kế tiếp được duyệt. Mọi Bảng giá mới cần Hợp đồng đã duyệt và thời hạn nằm trong Hợp đồng theo [ADR 0012](../../docs/adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md).

Bước thứ 8 thực hiện phần gia hạn trên chính hồ sơ đã đi qua bảy bước đầu. Chạy ứng dụng E2E với `qtkd_test`, lần lượt với test backend vì bộ test backend tạo lại database này. Kết quả và ảnh đính kèm được ghi trong `test-results/results.json`.

## Các kịch bản trước TASK-24

Các spec cũ lưu bằng chứng Sprint 1 và dùng cơ chế đăng nhập `X-Dev-User` hoặc ô "Đang đóng vai" đã bỏ từ TASK-24. Để chạy lại cần chuyển các spec này sang JWT.

Hướng dẫn chạy và kết quả gốc nằm trong [báo cáo Sprint 1](../../docs/testing/sprint-1/README.md).
