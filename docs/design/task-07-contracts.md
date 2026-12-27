# TASK-07 — Màn hình tạo hợp đồng (issue #15, PB-02)

Phạm vi: thiết kế database, thiết kế API, nối API với frontend cho luồng tạo hợp đồng ở trạng thái Nháp.

## 1. Đối chiếu điều kiện nghiệm thu của #15

| Điều kiện nghiệm thu | Cách đáp ứng |
|---|---|
| Lưu được khách hàng, thời gian hiệu lực, giá trị, điều khoản thanh toán, điều khoản dịch vụ, tệp đính kèm | `POST /api/v1/contracts` lưu đủ các trường vào `contracts`; thông tin tệp vào cột JSONB `attachments`, nội dung tệp trên đĩa |
| Hợp đồng mới ở trạng thái Nháp | Server luôn đặt `status = Draft`, bỏ qua `status` do client gửi |
| Báo lỗi khi ngày bắt đầu sau ngày kết thúc | Kiểm ở form, ở API (lỗi gắn vào ô `startDate`), và ràng buộc `chk_contracts_dates` ở DB |
| Chỉ chọn được khách hàng đang hoạt động | Danh sách lọc `status=Active`; API từ chối khách hàng `Suspended` |

## 2. Thiết kế database

Bảng `contracts` và `document_types` thuộc migration `AddEnterpriseEntities` của TASK-04; `customers` thuộc TASK-06. TASK-07 chỉ thêm một migration `AddContractCurrencyAndDocumentType`:

| Thay đổi | Lý do |
|---|---|
| Cột `contracts.currency` varchar(3), mặc định `VND` | `CONTEXT.md`: thông tin lập Hợp đồng gồm giá trị cùng loại tiền; bảng của TASK-04 chưa có cột này |
| Ràng buộc `chk_contracts_dates`: `expiry_date >= effective_date`, cho phép null | Chốt chặn ở DB cho nghiệm thu "ngày bắt đầu không sau ngày kết thúc" |
| Một dòng `document_types`: Code `Contract`, Name `Hợp đồng`, NumberPrefix `HD` | `contracts.document_type_id` bắt buộc; `document_types` đang trống và cột này không có khóa ngoại |

### Cách dùng các cột của `contracts`

| Cột | Giá trị khi tạo Hợp đồng |
|---|---|
| code | `HD-YYYY-NNNN`, server sinh, duy nhất |
| customer_id | Khách hàng đang hoạt động được chọn |
| document_type_id | Id cố định của loại `Contract` (`DocumentTypeSeed`) |
| is_addendum | `false` |
| name | Tối đa 255 ký tự |
| effective_date, expiry_date | Nửa đêm UTC của ngày đã nhập; API nhận và trả `yyyy-MM-dd` |
| contract_value, currency | Giá trị lớn hơn 0, `VND` hoặc `USD` |
| payment_terms, service_terms | Điều khoản thanh toán, điều khoản dịch vụ |
| status | Luôn là `Draft` |
| attachments | JSONB, danh sách `StoredAttachment` |
| created_by | Người tạo, cũng là Người phụ trách theo `CONTEXT.md` |

### Tệp đính kèm

Theo TASK-04, Tệp đính kèm lưu ở cột JSONB `attachments` của từng Hồ sơ, không có bảng riêng. Mỗi phần tử gồm id, tên tệp, kiểu, dung lượng, SHA-256, đường dẫn tương đối, người tải và thời điểm tải. Nội dung tệp nằm trên đĩa (`AttachmentStorage`); API không trả đường dẫn và SHA-256 cho client.

Khác với đề xuất bảng `ATTACHMENTS` trong `docs/deferred.md`: tìm một tệp theo id phải đọc JSON trong từng Hồ sơ, và DB không ràng buộc được người tải.

## 3. Thiết kế API

| Method + đường dẫn | Mô tả | Mã trả về |
|---|---|---|
| `GET /api/v1/contracts` | Danh sách Hợp đồng: nhân viên Kinh doanh chỉ thấy của mình, Trưởng phòng thấy tất cả | 200; 401; 403 |
| `GET /api/v1/customers?status=Active` | Danh sách khách hàng cho ô chọn; thêm vào `CustomersController` của TASK-06, chỉ vai trò Kinh doanh | 200; 401; 403 |
| `POST /api/v1/contracts` (multipart/form-data) | Tạo hợp đồng Nháp | 201 + chi tiết; 400 lỗi theo ô; 401; 403 |
| `GET /api/v1/contracts/{id}` | Chi tiết hợp đồng | 200; 404 |

Trường của `POST`: `name`, `customerId`, `startDate` và `endDate` (dạng `yyyy-MM-dd`), `value`, `currency`, `paymentTerms`, `serviceTerms`, `files` (nhiều tệp, không bắt buộc).

Quy tắc ở backend:

- Chỉ vai trò **Nhân viên Kinh doanh** và **Trưởng phòng Kinh doanh** được tạo; vai trò khác trả 403.
- Mã hợp đồng sinh ở server; client gửi `code` hoặc `status` đều bị bỏ qua.
- Ngày bắt đầu phải trước hoặc trùng ngày kết thúc; giá trị lớn hơn 0, tối đa 2 chữ số thập phân; khách hàng phải tồn tại và đang `Active`.
- Tệp: định dạng `.pdf .doc .docx .xls .xlsx .png .jpg .jpeg`, tối đa 10 tệp, mỗi tệp 10 MB, không rỗng. Tên tệp trên đĩa là id của tệp đính kèm, không dùng tên người dùng đặt (chống ghi đè và path traversal); tên gốc chỉ lưu làm metadata sau khi cắt hết tiền tố đường dẫn. Nếu lưu DB thất bại thì xóa tệp đã ghi.
- Hai người tạo cùng lúc không bao giờ trùng mã: chỉ mục duy nhất trong DB chặn bên sau, server sinh mã lại (tối đa 5 lần).
- Nhân viên Kinh doanh chỉ xem được hợp đồng mình phụ trách (trả 404 với hợp đồng của người khác); Trưởng phòng Kinh doanh và các vai trò khác xem được.

Lỗi 400 có dạng `{"errors": {"startDate": ["Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."]}}`, khóa là tên trường camelCase để form gắn thông báo vào đúng ô.

## 4. Nối frontend với API

- `frontend/src/services/api.js`: `ApiError` mang thêm lỗi theo từng ô (`errors`) đọc từ phản hồi 400.
- `frontend/src/pages/ContractPage.jsx`: bỏ hẳn dữ liệu giả.
  - Ô chọn khách hàng lấy từ `GET /api/v1/customers?status=Active`; đi từ trang Khách hàng sang thì tự chọn sẵn khách hàng đó (khớp theo id).
  - Nút "Lưu nháp" gửi `FormData` kèm tệp tới `POST /api/v1/contracts`, khóa nút khi đang gửi (chống bấm đúp), hiện lỗi đỏ dưới từng ô; thành công thì hiện chi tiết với mã hợp đồng, trạng thái Nháp, người tạo, ngày tạo và tệp đính kèm lấy từ server.
  - Khối "Tệp đính kèm": chọn nhiều tệp, kiểm tra định dạng và dung lượng ngay ở trình duyệt, gỡ từng tệp.
  - Ô "Mã hợp đồng" chỉ đọc ("Hệ thống tự sinh khi lưu").
  - Ô giá trị giữ nguyên dữ liệu nhập, nhận tối đa 2 chữ số thập phân với dấu chấm hoặc dấu phẩy; không dùng dấu phân cách hàng nghìn. Khi gửi, chỉ đổi dấu phẩy thập phân thành dấu chấm. Ngày nhập DD/MM/YYYY và đổi sang `yyyy-MM-dd` khi gửi.
  - Bổ sung local trên nhánh TASK-13 theo yêu cầu ngày 16/11/2026: `/hop-dong` là danh sách có tìm kiếm/lọc trạng thái; `/hop-dong/tao-moi` tạo mới; `/hop-dong/{id}` tải lại chi tiết từ API, giữ đúng Hồ sơ sau F5. Người xem không phải Người phụ trách không có nút Gửi duyệt.

## 5. Quyết định thiết kế

| # | Vấn đề | Quyết định | Lý do |
|---|---|---|---|
| 1 | TASK-07 cần chọn Khách hàng; TASK-06 chỉ có `POST` và `GET` theo id | Dùng `Customer` của TASK-06, thêm API danh sách vào `CustomersController`, không tạo seed | Khách hàng seed không có nhật ký nên `GET /api/v1/customers/{id}` trả 404, và mã `count + 1` của TASK-06 có thể trùng mã seed. Nghiệm thu "chỉ chọn Khách hàng đang hoạt động" được chứng minh bằng test |
| 2 | ERD đề xuất bảng `ATTACHMENTS`, còn TASK-04 đã dùng cột JSONB `attachments` ở mọi Hồ sơ | Theo TASK-04, không tạo bảng riêng; `Attachments/` chỉ giữ phần ghi tệp, cắt tên tệp và định dạng JSON | `main` là nguồn chuẩn hiện tại và các Hồ sơ khác cũng dùng cột này. Đổi lại tìm tệp theo id kém hơn và không có khóa ngoại tới người tải |
| 3 | Trang cũ có thanh "Kịch bản kiểm thử" nạp dữ liệu giả | Bỏ thanh này và toàn bộ dữ liệu giả khỏi trang hợp đồng | Nó chỉ phục vụ xem thiết kế; giữ lại sẽ hiện dữ liệu không có trong DB |
| 4 | Nút "Gửi duyệt" cũ chỉ đổi nhãn "Chờ duyệt" ở trình duyệt trong khi DB vẫn là Nháp | Vô hiệu hóa 2 nút "Gửi duyệt" và "Chỉnh sửa" ở chế độ xem, kèm chú thích | Hiển thị trạng thái trái với DB là sai dữ liệu. Gửi duyệt thuộc TASK-08 (cần TASK-14), chỉnh sửa thuộc PB-17 (Sprint 2) |
| 5 | Hai người tạo hợp đồng cùng lúc có thể nhận cùng số thứ tự mã | Chỉ mục duy nhất trên `code` + sinh lại mã khi trùng | An toàn mà không cần bảng đếm riêng. TASK-120 bổ sung `Idempotency-Key` bắt buộc, dùng chung `CreateKey` và `CreateRequestHash` với Phụ lục |
| 6 | Form gửi số và ngày dạng chuỗi nên phụ thuộc ngôn ngữ máy chủ (Windows tiếng Việt dùng dấu phẩy thập phân) | API nhận mọi trường dạng chuỗi và tự phân tích theo InvariantCulture, ngày dạng `yyyy-MM-dd` | Không lệ thuộc cấu hình máy; đồng thời cho phép trả thông báo tiếng Việt theo từng ô thay vì lỗi binding chung |
| 7 | `Path.GetFileName` phụ thuộc hệ điều hành — trên Linux không coi `\` là dấu phân cách | Dùng `AttachmentRules.SafeFileName`, tự cắt theo `/`, `\`, `:` | Máy thành viên chạy Windows còn CI chạy Ubuntu; hành vi phải giống nhau trên cả hai |

## 6. Kiểm thử

`backend/tests/Qtkd.Api.Tests/Contracts/CreateContractTests.cs` chạy trên database thật qua `WebApplicationFactory`, phủ các nhóm:

- **Tạo thành công**: lưu đủ trường, trạng thái `Draft`, mã sinh theo năm, người phụ trách là người tạo, tệp đính kèm vào DB và đĩa kèm SHA-256.
- **Validation theo ô**: thiếu trường bắt buộc, ngày sai thứ tự, định dạng ngày sai, giá trị âm hoặc quá 2 chữ số thập phân, tiền tệ ngoài VND/USD, khách hàng không tồn tại hoặc `Suspended`.
- **Tệp**: quá dung lượng, sai định dạng, tệp rỗng, quá số lượng, tên tệp chứa đường dẫn.
- **Phân quyền**: vai trò ngoài Kinh doanh nhận 403; `GET` hợp đồng của người khác nhận 404.
- **Đồng thời**: nhiều yêu cầu tạo song song không sinh trùng mã.

Chạy đúng như CI:

```
cd backend
dotnet restore Qtkd.slnx --locked-mode
dotnet build Qtkd.slnx --no-restore
dotnet format Qtkd.slnx --verify-no-changes --no-restore
dotnet test Qtkd.slnx
cd ../frontend
npm ci
npm run build
```

## 7. Điểm cần nhóm chốt

1. **Demo khách hàng Tạm ngưng:** chưa có UC-21 nên giao diện chưa tạo được khách hàng Tạm ngưng; hành vi đang được kiểm bằng test.
2. **Phối hợp với TASK-08 (#16):** nhánh `TASK-08-submit-contract` cũng sửa `ContractPage.jsx` và đang dùng cấu trúc thư mục cũ. Hai bên sẽ conflict ở file này.
3. **Ai được tạo hợp đồng:** hiện chỉ Nhân viên và Trưởng phòng Kinh doanh. Có cần thêm Giám đốc hoặc Quản trị hệ thống không?
4. **Ai được xem hợp đồng:** hiện Nhân viên Kinh doanh chỉ xem của mình, các vai trò khác xem hết. Cần đối chiếu với PB-04/PB-05 khi làm danh sách.
5. **Tệp đính kèm không bắt buộc khi lưu nháp.** CTR-02 chỉ bắt buộc khi gửi duyệt, và #15 chỉ yêu cầu "lưu được tệp". Nếu nhóm muốn bắt buộc ngay khi tạo thì sửa một chỗ.
6. **Giới hạn tệp** (10 MB, tối đa 10 tệp, các đuôi đã liệt kê) và **tiền tệ chỉ VND/USD** là giả định, nhóm có thể đổi.
7. **Giá trị có phần lẻ:** bản bổ sung local TASK-13 nhận tới 2 chữ số thập phân như API, giữ đúng USD có phần lẻ; nhập sai định dạng thì báo lỗi và giữ nguyên nội dung, không tự loại dấu/chữ để tạo thành số khác.
8. **Nơi lưu tệp:** hiện là `backend/src/Qtkd.Api/storage/` (đã `.gitignore`), đổi được bằng cấu hình `Storage:RootPath`. Môi trường triển khai thật cần chốt thư mục.
9. **ERD cần cập nhật theo migration** (ADR 0002): TASK-04 đã đổi bảng CONTRACT; TASK-07 thêm `currency`. Cần chốt ATTACHMENTS dùng cột JSONB hay bảng riêng.

## 8. Ngoài phạm vi TASK-07

Đã ghi trong `docs/deferred.md` hoặc thuộc task khác:

- Gửi hợp đồng đi duyệt (TASK-08), khung phê duyệt (TASK-14), danh sách hồ sơ chờ xử lý (TASK-09).
- Sửa hợp đồng (PB-17, Sprint 2); cột version chống sửa đè sẽ thêm cùng lúc đó.
- Danh sách và mở lại Hợp đồng đã được bổ sung local trên nhánh TASK-13 theo yêu cầu ngày 16/11/2026. Tải/xóa tệp từ trang Hợp đồng vẫn chưa triển khai; tải tệp từ Chi tiết Hồ sơ phê duyệt đã có ở TASK-09.
- Header `Idempotency-Key` (đã làm ở TASK-120).
