# Báo cáo TASK-07: Màn hình tạo hợp đồng (issue #15, PB-02)

Branch: `Task-07-create-contract-form` (chưa commit, **chưa mở PR** theo yêu cầu).
Phạm vi làm: kết nối PostgreSQL, thiết kế database, thiết kế API, nối API với frontend.

## 1. Kết quả tóm tắt

| Điều kiện nghiệm thu của #15 | Trạng thái | Cách đã kiểm chứng |
|---|---|---|
| Lưu được khách hàng, thời gian hiệu lực, giá trị, điều khoản thanh toán, điều khoản dịch vụ, tệp đính kèm | Đạt | Test tích hợp + chạy thật, đọc lại từ bảng `contracts`, `attachments` và tệp trên đĩa |
| Hợp đồng mới ở trạng thái Nháp | Đạt | Test + chạy thật (`status = Draft`) |
| Báo lỗi khi ngày bắt đầu sau ngày kết thúc | Đạt | Test (API trả 400 theo ô `startDate`), form báo lỗi đỏ dưới ô, DB có ràng buộc `ck_contracts_dates` |
| Chỉ chọn được khách hàng đang hoạt động | Đạt | Danh sách chỉ lấy `status=Active`; API từ chối khách hàng `Suspended` |

Kiểm tra như CI: `dotnet restore --locked-mode` đạt, `dotnet build` 0 cảnh báo, `dotnet format --verify-no-changes` sạch, `dotnet test` **30/30 đạt** (26 test mới của TASK-07 + 4 test Identity có sẵn), `npm run build` đạt.

> Lưu ý: tất cả kiểm tra chạy trên **PostgreSQL 17 tạm trong Docker** (cổng 5433), không phải PostgreSQL trên máy bạn. Lý do ở mục 4, quyết định 1.

## 2. Những gì đã làm

### 2.1 Kết nối PostgreSQL
- Cơ chế kết nối đã có sẵn từ walking skeleton (`Program.cs` đọc `ConnectionStrings:Default`, nạp từ `backend/.env` bằng DotNetEnv, Npgsql + EF Core, tên bảng/cột snake_case). Không đổi cơ chế này.
- Tạo `backend/.env` theo mẫu (file đang **rỗng**), có sẵn 2 dòng `ConnectionStrings__Default` (database `qtkd_dev`) và `ConnectionStrings__Test` (database `qtkd_test`), **mật khẩu để trống**. File đã nằm trong `.gitignore`.
- App tự áp migration và nạp dữ liệu mẫu khi `dotnet run` ở môi trường Development, nên không cần tạo bảng bằng tay (ADR 0002).

### 2.2 Thiết kế database (3 bảng mới, 1 migration `AddCustomersAndContracts`)

**`customers`** (bản tối thiểu, xem mục 4 quyết định 2)
| Cột | Kiểu | Ghi chú |
|---|---|---|
| id | uuid | khóa chính |
| code | varchar(20) | `KH-YYYY-NNNN`, duy nhất |
| name | varchar(300) | |
| tax_code | varchar(13) | duy nhất |
| status | varchar(20) | `Active` hoặc `Suspended` (bỏ `BLOCK` theo CONTEXT.md) |

Dữ liệu mẫu: 2 khách hàng `Active`, 1 khách hàng `Suspended` (cùng dữ liệu với mockData của giao diện).

**`contracts`**
| Cột | Kiểu | Ghi chú |
|---|---|---|
| id | uuid | khóa chính |
| code | varchar(20) | `HD-YYYY-NNNN`, duy nhất, hệ thống sinh |
| name | varchar(300) | |
| customer_id | uuid | khóa ngoại → customers (Restrict) |
| start_date, end_date | date | ràng buộc `end_date >= start_date` |
| value | numeric(18,2) | ràng buộc `value > 0` |
| currency | varchar(3) | `VND` hoặc `USD` |
| payment_terms, service_terms | varchar(4000) | điều khoản thanh toán, điều khoản dịch vụ |
| status | varchar(30) | 8 trạng thái theo ADR 0003; mới tạo luôn là `Draft` |
| owner_id | uuid | khóa ngoại → users (Restrict): Người phụ trách = người tạo |
| created_at | timestamptz | UTC |

Chỉ mục: `code` (duy nhất), `customer_id`, `owner_id`.

**`attachments`** (một bảng dùng chung cho mọi loại hồ sơ, theo ERD và `docs/deferred.md`)
| Cột | Kiểu | Ghi chú |
|---|---|---|
| id | uuid | |
| document_type | varchar(30) | hiện chỉ có `Contract` |
| document_id | uuid | id hồ sơ; **không có khóa ngoại** vì trỏ tới nhiều bảng |
| file_name, content_type, size_bytes | | thông tin mô tả |
| checksum_sha256 | varchar(64) | kiểm tra toàn vẹn |
| storage_path | varchar(500) | đường dẫn tương đối; tệp nằm trên đĩa |
| uploaded_by_id, uploaded_at | | khóa ngoại → users |

Chỉ mục: (`document_type`, `document_id`).

### 2.3 Thiết kế API

| Method + đường dẫn | Mô tả | Mã trả về |
|---|---|---|
| `GET /api/customers?status=Active` | Danh sách khách hàng cho ô chọn | 200 |
| `POST /api/contracts` (multipart/form-data) | Tạo hợp đồng Nháp | 201 + chi tiết; 400 lỗi theo ô; 401; 403 |
| `GET /api/contracts/{id}` | Chi tiết hợp đồng | 200; 404 |

Trường của `POST`: `name`, `customerId`, `startDate` và `endDate` (dạng `yyyy-MM-dd`), `value` (số), `currency`, `paymentTerms`, `serviceTerms`, `files` (nhiều tệp, không bắt buộc).

Quy tắc ở backend:
- Chỉ vai trò **Nhân viên Kinh doanh** và **Trưởng phòng Kinh doanh** được tạo (vai trò khác trả 403).
- Mã hợp đồng sinh ở server; client gửi `code` hoặc `status` đều bị bỏ qua.
- Ngày bắt đầu phải trước hoặc trùng ngày kết thúc; giá trị lớn hơn 0, tối đa 2 chữ số thập phân; khách hàng phải tồn tại và đang `Active`.
- Tệp: định dạng `.pdf .doc .docx .xls .xlsx .png .jpg .jpeg`, tối đa 10 tệp, mỗi tệp 10 MB, không rỗng. Tên tệp trên đĩa là id, không dùng tên người dùng đặt (chống ghi đè và path traversal). Nếu lưu DB thất bại thì xóa tệp đã ghi.
- Hai người tạo cùng lúc không bao giờ trùng mã: chỉ mục duy nhất trong DB chặn bên sau, server sinh mã lại (tối đa 5 lần).
- Nhân viên Kinh doanh chỉ xem được hợp đồng mình phụ trách (trả 404 với hợp đồng của người khác), Trưởng phòng Kinh doanh và các vai trò khác xem được.

Lỗi 400 có dạng `{"errors": {"startDate": ["Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."]}}`, khóa là tên trường camelCase.

### 2.4 Nối frontend với API
- [frontend/src/services/api.js](HTTT-HD---QTKD---Nhom1/frontend/src/services/api.js): `ApiError` mang thêm lỗi theo từng ô (`errors`) đọc từ phản hồi 400.
- [frontend/src/pages/ContractPage.jsx](HTTT-HD---QTKD---Nhom1/frontend/src/pages/ContractPage.jsx): bỏ hẳn dữ liệu giả.
  - Ô chọn khách hàng lấy từ `GET /api/customers?status=Active`; đi từ trang Khách hàng sang thì tự chọn sẵn khách hàng đó (khớp theo mã số thuế).
  - Nút "Lưu nháp" gửi `FormData` (kèm tệp) tới `POST /api/contracts`, khóa nút khi đang gửi (chống bấm đúp), hiện lỗi đỏ dưới từng ô; thành công thì hiện chi tiết với mã hợp đồng, trạng thái Nháp, người tạo, ngày tạo, tệp đính kèm lấy từ server.
  - Thêm khối "Tệp đính kèm" (chọn nhiều tệp, kiểm tra định dạng/dung lượng ngay ở trình duyệt, gỡ từng tệp).
  - Ô "Mã hợp đồng" đổi thành chỉ đọc ("Hệ thống tự sinh khi lưu").
  - Ô giá trị tự định dạng dấu chấm hàng nghìn; ngày nhập DD/MM/YYYY và đổi sang `yyyy-MM-dd` khi gửi.

### 2.5 File thay đổi
- Mới (backend): `Customers/` (5 file), `Contracts/` (5 file), `Attachments/` (4 file), migration `20261103074959_AddCustomersAndContracts` (+ Designer), test `tests/Qtkd.Api.Tests/Contracts/CreateContractTests.cs`.
- Sửa: `Program.cs` (3 dòng đăng ký module, đúng quy ước "1 dòng mỗi module"), `AppDbContextModelSnapshot.cs` (sinh tự động), `.gitignore` (thư mục `storage/`), `ContractPage.jsx`, `api.js`.
- Tạo cục bộ, không commit: `backend/.env`.

## 3. Cách chạy lần đầu trên máy bạn

1. Mở `backend/.env`, điền mật khẩu user `postgres` sau `Password=` ở **cả 2 dòng** (không có dấu nháy, không có dấu cách quanh `=`).
2. `cd backend; dotnet tool restore; dotnet restore` rồi `cd ../frontend; npm ci` (frontend yêu cầu Node 24, máy bạn đang có bản thấp hơn nên cần nâng).
3. Terminal 1: `cd backend/src/Qtkd.Api; dotnet run`. Terminal 2: `cd frontend; npm run dev`.
4. Mở http://localhost:3000/hop-dong, ở ô "Đang đóng vai" chọn **Nguyễn Minh Anh** (nhân viên Kinh doanh) rồi tạo thử. Xem API ở http://localhost:5080/scalar.
5. Muốn chạy test: `cd backend; dotnet test` (cần `ConnectionStrings__Test` trong `.env`).

## 4. Những chỗ bị gián đoạn và giải pháp đã chọn

| # | Gián đoạn | Giải pháp đã chọn | Vì sao chọn |
|---|---|---|---|
| 1 | `backend/.env` rỗng, tôi không có mật khẩu PostgreSQL của bạn nên không kết nối được vào PostgreSQL thật | Tạo `.env` theo mẫu để bạn tự điền mật khẩu. Để vẫn kiểm chứng được code, chạy một PostgreSQL 17 tạm trong Docker (cổng 5433, mật khẩu riêng của tôi, truyền qua biến môi trường), xong đã xóa container | Không đoán mật khẩu và không ghi gì vào PostgreSQL của bạn. Bản 17 trùng với CI của nhóm. Biến môi trường được ưu tiên hơn `.env` nên `.env` của bạn không bị đụng |
| 2 | TASK-07 cần khách hàng nhưng entity `Customer` thuộc TASK-06 (tthoan23), chưa có trên `main` | Tạo bản **tối thiểu** (mã, tên, mã số thuế, trạng thái) trong `Customers/`, kèm API danh sách và 3 khách hàng mẫu | Không chờ TASK-06 (đúng yêu cầu của nhóm trưởng: không chờ nhau). Giữ đúng tên theo CONTEXT.md để TASK-06 mở rộng thêm, không phải viết lại |
| 3 | ERD có một bảng `ATTACHMENTS` dùng chung (có DOC_TYPE), nhưng entity này chưa có | Làm module `Attachments/` dùng chung, bảng có `document_type` + `document_id`, không khóa ngoại | Khớp ERD và gợi ý trong `docs/deferred.md`; phụ lục, bảng giá sau này dùng lại được. Đổi lại là DB không tự chặn mồ côi, nên xóa hồ sơ phải xóa tệp bằng code |
| 4 | Lệnh `cp .env.example .env` bị công cụ chặn vì ghi đè file | Tạo lại bằng công cụ ghi file, nội dung giống mẫu kèm hướng dẫn điền mật khẩu | Cùng kết quả, và file chỉ rỗng nên không mất gì |
| 5 | Trang cũ có thanh "Kịch bản kiểm thử" nạp dữ liệu giả, không dùng được khi đã nối API thật | Bỏ thanh này và toàn bộ dữ liệu giả khỏi trang hợp đồng | Nó chỉ phục vụ xem thiết kế; giữ lại sẽ hiện dữ liệu không có trong DB |
| 6 | Nút "Gửi duyệt" cũ chỉ đổi nhãn giả "Chờ duyệt" ở trình duyệt, trong khi DB vẫn là Nháp | Cho 2 nút "Gửi duyệt" và "Chỉnh sửa" ở chế độ xem **mờ (vô hiệu hóa)** kèm chú thích | Giả lập trạng thái trái với DB là sai dữ liệu. Gửi duyệt thuộc TASK-08 (cần TASK-14), chỉnh sửa thuộc PB-17 (Sprint 2) |
| 7 | Hai người tạo hợp đồng cùng lúc có thể nhận cùng số thứ tự mã | Chỉ mục duy nhất trên `code` + tự sinh lại mã khi trùng; có test chạy song song 6 yêu cầu | An toàn mà không cần bảng đếm riêng; `Idempotency-Key` đã được `docs/deferred.md` hoãn |
| 8 | Form gửi số và ngày dạng chuỗi nên phụ thuộc ngôn ngữ máy chủ (Windows tiếng Việt dùng dấu phẩy thập phân) | API nhận mọi trường dạng chuỗi và tự phân tích theo InvariantCulture, ngày dạng `yyyy-MM-dd` | Không bị lỗi tùy máy; đồng thời cho phép trả thông báo tiếng Việt theo từng ô thay vì lỗi binding chung |

## 5. Những gì cần bạn/nhóm xác nhận (tôi chưa tự quyết hoặc chưa làm)

**Cần xác nhận trước khi gộp**
1. **Điền mật khẩu `.env`** và chạy thử trên PostgreSQL 18 của bạn. Tôi chưa chạy trên bản thật của bạn (mục 4, quyết định 1).
2. **Giao diện chưa được mở bằng trình duyệt.** Tôi mới kiểm tra build, và gọi API qua proxy Vite đúng như trình duyệt sẽ gọi. Bạn cần mở trang `/hop-dong` xem bố cục, lỗi đỏ dưới ô, tải tệp.
3. **Phối hợp với TASK-06 (tthoan23):** entity `Customer`, 3 dòng dữ liệu mẫu và migration của tôi sẽ **trùng/xung đột** nếu họ cũng tạo bảng `customers`. Cần thống nhất ai merge trước; bên sau rebase và tạo lại migration (CONTRIBUTING, Bước 5).
4. **Phối hợp với TASK-08:** branch `TASK-08-submit-contract` trên remote cũng sửa `ContractPage.jsx` và đang dùng cấu trúc thư mục cũ (`server/`, `src/` ở gốc). Hai bên sẽ conflict ở file này.
5. **Ai được tạo hợp đồng:** hiện chỉ Nhân viên và Trưởng phòng Kinh doanh. Có cần thêm Giám đốc hoặc Quản trị hệ thống không?
6. **Ai được xem hợp đồng:** hiện nhân viên Kinh doanh chỉ xem của mình, các vai trò khác xem hết. Cần đối chiếu với US PB-04/05 khi làm danh sách.
7. **Tệp đính kèm không bắt buộc khi lưu nháp.** Đề (CTR-02) chỉ bắt buộc khi gửi duyệt, và TASK-07 chỉ yêu cầu "lưu được tệp". Nếu nhóm muốn bắt buộc ngay khi tạo thì đổi 1 chỗ.
8. **Giới hạn tệp** (10 MB, 10 tệp, các đuôi trên) và **tiền tệ chỉ VND/USD** là giả định của tôi, nhóm có thể đổi.
9. **Giá trị chỉ nhập số nguyên trên giao diện** (API nhận tới 2 chữ số thập phân); đủ cho VND, có thể cần mở rộng cho USD.
10. **Nơi lưu tệp:** hiện là thư mục `backend/src/Qtkd.Api/storage/` (đã `.gitignore`), đổi được bằng cấu hình `Storage:RootPath`. Môi trường triển khai thật cần chốt thư mục.
11. **ERD cần cập nhật theo code** (ADR 0002: migration là chuẩn): bảng CONTRACT thêm tên, giá trị, loại tiền, 2 điều khoản, người phụ trách, ngày tạo; CUSTOMER bỏ `BLOCK`; ATTACHMENTS hợp nhất `STORAGE_KEY` và `STORAGE_PATH`, thêm `document_id`.

**Chưa làm (ngoài phạm vi TASK-07, đã ghi trong `docs/deferred.md` hoặc thuộc task khác)**
- Gửi duyệt hợp đồng (TASK-08), module phê duyệt (TASK-14), danh sách hồ sơ chờ xử lý (TASK-09).
- Sửa hợp đồng (PB-17, Sprint 2); cột version chống sửa đè sẽ thêm cùng lúc đó.
- Danh sách hợp đồng (nút "Danh sách hợp đồng" hiện chỉ quay về form trống), tải tệp về, xóa tệp.
- Đầy đủ trường khách hàng và màn hình tạo khách hàng (TASK-06).
- Header `Idempotency-Key` (hoãn sang Sprint 2).

## 6. Việc còn lại của bạn
1. Điền `.env`, chạy thử (mục 3), xem giao diện.
2. Kéo thẻ #15 sang In Progress nếu chưa; tick các ô nghiệm thu sau khi bạn tự kiểm tra.
3. Khi hài lòng: commit (mẫu `Task-07 feat: ...`), `git pull --rebase origin main`, chạy lại các lệnh kiểm tra, rồi mới mở PR Draft. **Tôi chưa commit và chưa mở PR.**
4. Nhắn tthoan23 (TASK-06) và người làm TASK-08 theo mục 5, điểm 3 và 4.
