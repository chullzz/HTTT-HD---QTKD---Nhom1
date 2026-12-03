# Chạy lại nghiệm thu Sprint 1

> **Bộ E2E hiện không chạy được trên `main`.** Các spec trong `tests/e2e/specs/` vẫn đăng nhập bằng header `X-Dev-User` và ô "Đang đóng vai" của Sprint 1. Từ TASK-24, backend chỉ nhận đăng nhập JWT (`POST /api/v1/auth/login`), nên các spec này sẽ lỗi. Kết quả trong thư mục này là bằng chứng của lần nghiệm thu gốc, chạy trước TASK-24. Muốn chạy lại thì phải chuyển spec sang đăng nhập JWT trước (ghi trong `docs/deferred.md`, mục Đăng nhập). Phần "1. Kiểm tra như CI" bên dưới vẫn dùng được.

Bộ kiểm thử nằm ở [tests/e2e](../../../tests/e2e). Nó thao tác Chrome trên giao diện thật, dùng các Người dùng seed, rồi đối chiếu API và PostgreSQL. Tệp PDF mẫu nằm trong `tests/e2e/fixtures/contract.pdf`.

## Điều kiện

- .NET SDK 10 theo `global.json`, Node.js 24 và npm, PostgreSQL 17 trở lên, Chrome và `psql` có trong PATH.
- Chạy backend, frontend và harness từ cùng commit cần kiểm thử. Bộ test hiện tại có thêm hồi quy USD/danh sách, cần code bổ sung local trên nhánh TASK-13. Để tái hiện lần nghiệm thu gốc `main@058e958`, dùng harness tại `0d0bf74` trước phần sửa ứng dụng.
- Hai database riêng: một database dùng cho E2E có tên kết thúc bằng `_e2e`, một database dùng cho `ConnectionStrings__Test`. Bộ test backend xóa và tạo lại database test; không trỏ biến này vào database demo hay dữ liệu đang dùng.
- E2E tạo dữ liệu giả có tên `TASK13`; ca kiểm tra Tạm ngưng chỉ cập nhật trạng thái Khách hàng do chính ca đó vừa tạo trong database `_e2e`. Ca kiểm tra gửi trùng đọc số Lượt duyệt từ database này.

## 1. Kiểm tra như CI

Trong `backend`, đặt `ConnectionStrings__Test` tới database test riêng rồi chạy:

```bash
dotnet restore Qtkd.slnx --locked-mode
dotnet build Qtkd.slnx --no-restore
dotnet format Qtkd.slnx --verify-no-changes --no-restore
dotnet test Qtkd.slnx --no-build
```

Trong `frontend`:

```bash
npm ci
npm run build
```

## 2. Khởi động ứng dụng ở Development

Đặt `ConnectionStrings__Default` tới database E2E riêng và `Storage__RootPath` tới thư mục tệp riêng. Giữ `ConnectionStrings__Test` tách biệt. Backend tự áp migration và nạp seed khi chạy Development.

```bash
# Terminal backend, tại thư mục backend:
ASPNETCORE_ENVIRONMENT=Development dotnet run --no-launch-profile --project src/Qtkd.Api --urls http://127.0.0.1:5080

# Terminal frontend, tại thư mục frontend:
npm run dev -- --host 127.0.0.1 --strictPort
```

Backend cần ở cổng 5080 để khớp proxy Vite; frontend ở 3000. Dùng Vite Development để có bộ chọn **Đang đóng vai**.

## 3. Chạy E2E

```bash
cd tests/e2e
npm ci

# Thay thông tin kết nối bằng database E2E đang được API sử dụng.
export E2E_DATABASE_URL='postgresql://postgres@127.0.0.1:5432/qtkd_sprint1_e2e'
export E2E_BASE_URL='http://127.0.0.1:3000'
export E2E_SOURCE_COMMIT='<SHA của commit ứng dụng thực tế đang chạy>'
npm test
```

Chrome đã cài được chọn qua `channel: chrome`; không cần tải Chromium riêng. Nếu cần cài Chrome cho Playwright, chạy `npx playwright install chrome` trước khi kiểm thử.

Kết quả máy đọc được ở `tests/e2e/test-results/results.json`; ảnh và `run.json` ở `tests/e2e/test-results/evidence/`. Khi muốn ghi bộ bằng chứng chính thức vào tài liệu, đặt `E2E_EVIDENCE_DIR` thành đường dẫn tuyệt đối tới `docs/testing/sprint-1/evidence` trước lệnh `npm test`.

Chạy trên database E2E mới để ca danh sách rỗng có điều kiện ban đầu xác định. Khi diễn tập thêm, đọc mã Hồ sơ trong `run.json` của lần chạy tương ứng để tránh chọn dữ liệu của lần trước.

## Phân biệt lỗi harness với lỗi ứng dụng

Selector trùng, chờ sai request hoặc đọc body của HTTP 204 là lỗi harness. Chỉ ghi bug ứng dụng khi đã tái hiện một tiêu chí PB-01..06 không đạt trên giao diện/API của commit main được ghi nhận. Giữ bằng chứng gồm bước tái hiện, mong đợi, thực tế và mã Hồ sơ; tránh thay đổi code nghiệp vụ trong nhánh nghiệm thu.
