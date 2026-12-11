# Quản trị kinh doanh — Công ty ABC (logistics)

Đồ án môn Phát triển ứng dụng HTTT hiện đại, Nhóm 1. Hệ thống quản lý vòng đời hồ sơ kinh doanh: khách hàng → hợp đồng → bảng giá → sản lượng → bảng thanh toán, kèm phê duyệt nội bộ và ký điện tử.

> **Mới tham gia nhóm?** Đọc [docs/huong-dan-thanh-vien.md](docs/huong-dan-thanh-vien.md): bối cảnh repo, cách hiểu issue và board, quy trình làm một task từ lúc nhận đến lúc merge.

| Thư mục | Nội dung |
|---|---|
| [docs/huong-dan-thanh-vien.md](docs/huong-dan-thanh-vien.md) | Hướng dẫn khởi động cho thành viên (đọc đầu tiên) |
| `backend/` | ASP.NET Core Web API (.NET 10), EF Core + PostgreSQL |
| `frontend/` | React + Vite + Tailwind ([DESIGN.md](DESIGN.md)) |
| [docs/de-bai.md](docs/de-bai.md) | Đề bài gốc (chép nguyên văn): chức năng, business rule, ràng buộc kỹ thuật |
| [docs/requirements-traceability.md](docs/requirements-traceability.md) | Bảng truy vết: mã rule của đề bài → Use Case, PB, ADR/thiết kế, task, test |
| [CONTEXT.md](CONTEXT.md) | Thuật ngữ nghiệp vụ, dùng thống nhất trong tài liệu và code |
| [docs/adr/](docs/adr/) | Các quyết định kiến trúc đã chốt |
| [docs/deferred.md](docs/deferred.md) | Câu hỏi mở và việc cố ý hoãn |
| `docs/suc/` | Đặc tả System Use Case (UC-01 → UC-66) |
| [docs/sequence-diagram/](docs/sequence-diagram/README.md) | Sequence diagram theo UC, kèm mục lục |
| `docs/design/` | Tài liệu thiết kế có sẵn để tham khảo khi issue dẫn tới |
| `docs/testing/` | Lịch sử demo theo sprint tại `sprint-<n>/`, kèm phiên bản được demo |
| `tests/e2e/` | Bộ kiểm thử và hướng dẫn E2E của phiên bản hiện tại |

Quy trình làm việc (issue, branch, PR): [CONTRIBUTING.md](CONTRIBUTING.md).

Yêu cầu và điều kiện nghiệm thu nằm trong [đề bài](docs/de-bai.md) và GitHub Issues. Thuật ngữ dùng `CONTEXT.md`, quyết định dùng ADR, phạm vi hoãn dùng `docs/deferred.md`. Cách duy trì các nguồn này được chốt tại [ADR 0007](docs/adr/0007-nguon-yeu-cau-va-tai-lieu-du-an.md).

## Cài đặt lần đầu

Cần có: **.NET SDK 10**, **Node.js 24** (kèm npm), **PostgreSQL** (17 trở lên). PostgreSQL cài trực tiếp hay chạy bằng Docker đều được; backend chỉ cần connection string trong `backend/.env`.

1. Tạo file cấu hình backend từ mẫu, rồi điền mật khẩu Postgres của bạn vào `backend/.env`:

   ```powershell
   Copy-Item backend/.env.example backend/.env
   ```

   `backend/.env` đã nằm trong `.gitignore`, không bị commit. Không cần tự tạo database: app tự tạo `qtkd_dev` và bộ test tự tạo `qtkd_test`.

2. Cài công cụ và thư viện:

   ```powershell
   cd backend; dotnet tool restore; dotnet restore; cd ..
   cd frontend; npm ci; cd ..
   ```

## Chạy ứng dụng

Mở hai cửa sổ terminal:

```powershell
# Terminal 1: backend, http://localhost:5080 (tài liệu API: http://localhost:5080/scalar)
cd backend/src/Qtkd.Api
dotnet run
```

```powershell
# Terminal 2: frontend, http://localhost:3000
cd frontend
npm run dev
```

Lần chạy đầu, backend tự tạo bảng và nạp dữ liệu mẫu (phòng ban, vai trò, người dùng). Mở http://localhost:3000 sẽ vào trang **đăng nhập** (từ TASK-24, không còn ô "Đang đóng vai"). Dùng tài khoản mẫu: tên đăng nhập `admin`, `minhanh`, `vanbinh`, `thuha`, `quocminh`, `thitrang`, `duchung`, `hainam`, `minhhoang`, `thuhuong`, `baongoc` (hoặc email `<tên>@abc.local`), mật khẩu chung `Admin@123`. Muốn đóng vai phòng ban khác thì **Đăng xuất** rồi đăng nhập tài khoản khác. Danh sách tài khoản mẫu và vai trò nằm ở `backend/src/Qtkd.Api/Identity/IdentitySeed.cs`; chỉ dùng cho dev, không dùng ở môi trường thật.

### Bộ dữ liệu nghiệp vụ mẫu (Development)

Khi chạy ở môi trường `Development`, backend tự kiểm tra và nạp bộ dữ liệu nghiệp vụ dùng chung (`DevBusinessSeedRunner`, [ADR 0017](docs/adr/0017-giu-postgresql-local-cho-moi-truong-phat-trien.md)) — chạy lại nhiều lần không sinh trùng, và không chạy ở `Test` hoặc `Production`:

- **Danh mục dịch vụ:** 4 Đơn vị tính, 2 Thuế suất (`VAT 8%`, `VAT 10%`) và 4 Dịch vụ đang hoạt động (`DV-BX-01`, `DV-BX-02`, `DV-LK-01`, `DV-VC-01`).
- **Khách hàng:** `KH-2025-0001` (Tân Cảng — Đang hoạt động), `KH-2025-0002` (Hải An — Đang hoạt động) và `KH-2025-0003` (Mê Kông — Tạm ngưng).
- **Hợp đồng:** `HD-2025-0001` → `HD-2025-0008` phủ đủ 8 trạng thái (`Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`, `Approved`, `Active` — Hiệu lực, `Expired`, `Cancelled`) kèm tệp PDF đính kèm và Lượt duyệt tương ứng (`minhanh`, `vanbinh` phụ trách; `thuha` xem toàn bộ; `quocminh`/`thitrang` thấy ngay `HD-2025-0002` trong danh sách chờ duyệt).
- **Bảng giá đã duyệt:** `BG-2025-0001` (`Active` — Đang áp dụng cho Hợp đồng Hiệu lực `HD-2025-0006`) và `BG-2025-0002` (`Approved` — Đã duyệt chờ ngày hiệu lực cho Hợp đồng `HD-2025-0005`).
- **Phiên ký điện tử & Outbox (TASK-62):** 5 `EsignSession` phủ đủ 5 trạng thái theo ADR 0015 (`PendingSend`, `Signing`, `Signed`, `Failed`, `Cancelled`) theo luồng hai bên Ban Giám đốc → Khách hàng, kèm liên kết gửi lại `PreviousSessionId` và 3 `OutboxEvent` mẫu (`Pending`, `Failed`, `Processed`). Cấu hình Outbox retry nằm ở mục `Outbox` và mock webhook kiểm thử (`/api/v1/dev/esign/mock-webhook/*`, chỉ bật ở `Development`) nằm ở mục `Esign:MockWebhook` trong `appsettings.Development.json`.

Muốn tắt tự nạp dữ liệu nghiệp vụ mẫu trên máy cá nhân, thêm `Seed__BusinessDataEnabled=false` vào `backend/.env`. Muốn làm mới `qtkd_dev` về đúng dữ liệu mẫu gốc:

```powershell
cd backend
dotnet ef database drop --project src/Qtkd.Api --force
dotnet run --project src/Qtkd.Api
```

Khóa ký JWT lấy từ `Jwt__Key` trong `backend/.env`. Để trống khi chạy dev: app tự sinh khóa mỗi lần chạy (restart backend thì phiên tự làm mới). Gọi API bằng tay/script thì đăng nhập `POST /api/v1/auth/login` lấy `accessToken`, rồi gửi header `Authorization: Bearer <token>`; header `X-Dev-User` đã bị bỏ.

## Kiểm tra trước khi mở PR

CI chạy đúng các lệnh này; chạy ở máy trước để khỏi chờ CI báo đỏ.

```powershell
cd backend
dotnet restore --locked-mode        # báo lỗi nếu thư viện lệch packages.lock.json
dotnet build
dotnet format --verify-no-changes   # sai định dạng thì chạy "dotnet format" để tự sửa
dotnet test                         # cần ConnectionStrings__Test trong backend/.env

cd ../frontend
npm ci                              # cài đúng phiên bản trong package-lock.json
npm test
npm run build

cd ..
node .github/scripts/check-ai-attribution.mjs origin/main HEAD   # commit không có dấu vết AI (CONTRIBUTING.md, Bước 3)
```

## Thay đổi database

Schema chỉ đổi qua EF Core migration ([ADR 0002](docs/adr/0002-ef-core-migrations-la-nguon-chuan-schema.md)):

```powershell
cd backend
dotnet ef migrations add <TenThayDoi> --project src/Qtkd.Api
```

Migration mới được áp tự động khi chạy lại backend. Hai PR cùng thêm migration sẽ conflict ở file snapshot: cách xử lý ở CONTRIBUTING.md, Bước 5, mục "Conflict ở migration".

## Thêm module hoặc trang mới

- **Backend:** tạo thư mục module trong `backend/src/Qtkd.Api/<Module>/`, có file `<Module>Module.cs` chứa hàm `Add<Module>Module()` (xem `Identity/IdentityModule.cs`), rồi thêm **một dòng** gọi hàm đó trong `Program.cs`. Bảng khai báo bằng `IEntityTypeConfiguration<T>` trong thư mục module, truy vấn bằng `db.Set<T>()`; không sửa `AppDbContext.cs`.
- **Frontend:** tạo trang trong `frontend/src/pages/`, rồi thêm **một mục** vào mảng `routes` trong `frontend/src/routes.jsx`. Sidebar, breadcrumb và URL tự cập nhật; không sửa `App.jsx` hay `Sidebar.jsx`.
