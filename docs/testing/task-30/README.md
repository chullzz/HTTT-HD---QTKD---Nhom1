# Kiểm thử TASK-30

## Phạm vi

Đối chiếu Task-30 (#92), PB-10 (#61), UC-10 và các quyết định đã chốt trong [thiết kế](../../design/task-30-service-catalogs.md).

## Backend

Chạy từ `backend/`, cấu hình `ConnectionStrings__Test` tới PostgreSQL dành riêng cho test theo README. Bộ test xóa/tạo lại database test; không dùng database phát triển.

```sh
dotnet restore --locked-mode
dotnet build
dotnet format --verify-no-changes
dotnet test
```

Đã chạy 168 test thành công trên PostgreSQL 16 tạm riêng. Trong đó 23 test Task-30 gồm các trường hợp tham số hóa của `CatalogTests` và một test `CatalogMigrationTests`. Test migration tự tạo database tên ngẫu nhiên `task30_migration_*`, thử schema cũ → mới → cũ → mới và tự xóa database đó ở cuối.

Nghiệm thu thêm/sửa ba danh mục có kiểm thử API, đọc lại dữ liệu và kiểm tra lỗi. Quy tắc không xóa dịch vụ đã dùng được kiểm thử với cả Hợp đồng, Bảng giá, sản lượng và Bảng thanh toán. Có kiểm thử khóa mã/đơn vị/tỷ lệ, giữ snapshot thanh toán, phân quyền, trùng mã khi gửi đồng thời và rollback khi nhật ký lỗi.

## Giao diện

Khởi động API ở cổng 5080 và frontend ở cổng 3000 theo README, dùng database riêng cho kiểm thử UI. Từ `tests/e2e/`:

```sh
npm ci
npx playwright test service-catalog.spec.mjs
```

Đã chạy thành công 2/2 test trên Google Chrome theo cấu hình Playwright hiện có. Hai test kiểm tra thêm/sửa ba danh mục, giữ form khi trùng mã, khóa tỷ lệ thuế đã dùng, xác nhận/hủy ngừng sử dụng, lọc trạng thái, xóa dịch vụ chưa dùng, cùng việc đổi sang người dùng không có quyền.

- [Danh sách dịch vụ](catalog.png).
- [Thuế suất đã dùng bị khóa tỷ lệ](tax-locked.png).

Ảnh được test tạo tại desktop 1440×1000 với dữ liệu kiểm thử.

## Ranh giới

Các luồng lập Hợp đồng/Bảng giá/sản lượng/thanh toán không nằm trong Task-30. API danh mục hỗ trợ `status=Active` cho danh sách chọn hồ sơ mới; quan hệ đã có vẫn được bảo toàn khi dịch vụ ngừng sử dụng. Form Hợp đồng hiện vẫn nhập điều khoản dịch vụ dạng chữ theo `docs/deferred.md`.
