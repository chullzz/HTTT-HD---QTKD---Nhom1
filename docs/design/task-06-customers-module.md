# Thiết kế module Khách hàng cho TASK-06

Ngày: 08/11/2026. Đây là thiết kế đề xuất cho bước triển khai, dựa trên [12 quyết định đã chốt của UC-01](#quyết-định-làm-rõ-uc-01), [TASK-06 (#14)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/14) và [PB-01 (#3)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/3). Tài liệu không xác nhận các thao tác bên dưới đã tồn tại trong code.

## Quyết định làm rõ UC-01

Mười hai quyết định dưới đây đã được người dùng xác nhận qua phiên làm rõ ngày 08/11/2026 cho [TASK-06 (#14)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/14), thuộc [PB-01 (#3)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/3). Phần làm rõ yêu cầu đã hoàn tất; đây là căn cứ cho bước triển khai và kiểm thử, không phải xác nhận tính năng đã được xây dựng.

1. **Thông tin bắt buộc:** tên Khách hàng, Mã số thuế, địa chỉ, Người đại diện, tên Người liên hệ và số điện thoại. Email và chức vụ Người đại diện là tùy chọn; nếu nhập email thì phải đúng định dạng. Mã khách hàng do hệ thống sinh, không phải trường nhập bắt buộc của người dùng.
2. **Phạm vi Mã số thuế:** Sprint 1 hỗ trợ doanh nghiệp và Đơn vị phụ thuộc có mã số thuế Việt Nam, theo điểm 8. Mã số thuế được giữ dưới dạng chuỗi để bảo toàn số `0` ở đầu; quy tắc chuẩn hóa tại điểm 11. Căn cứ định dạng được ghi tại [ghi chú nghiên cứu](../research/vietnam-business-tax-code.md).
3. **Mã số thuế trùng:** giữ nguyên dữ liệu trên form, báo “Khách hàng đã tồn tại”, hiển thị mã, tên và trạng thái của Khách hàng đã có cùng nút “Mở hồ sơ cũ”. Chỉ chuyển sang hồ sơ cũ khi người dùng bấm nút. Với Khách hàng Tạm ngưng, hiển thị gợi ý kích hoạt lại qua chức năng riêng, không tự kích hoạt.
4. **Nhật ký tạo thành công:** ghi nhận Khách hàng được tạo, người thực hiện và thời điểm trong cùng giao dịch tạo Khách hàng. Nếu giao dịch lưu thất bại thì không để lại Khách hàng dở dang. Màn hình tra cứu nhật ký nằm ngoài TASK-06.
5. **Dữ liệu dùng chung:** Nhân viên Kinh doanh và Trưởng phòng Kinh doanh được tạo, xem Khách hàng, bao gồm Khách hàng do người khác tạo. TASK-06 không chia Khách hàng theo Người phụ trách. Việc này không bổ sung màn hình cấu hình quyền hay bảng `ROLE_PERMISSION` đang hoãn ở PB-09.
6. **Chi tiết chỉ đọc:** sau khi tạo thành công hoặc mở hồ sơ cũ do trùng Mã số thuế, hiển thị chi tiết chỉ đọc. TASK-06 không triển khai cập nhật Khách hàng (UC-11), kể cả khi giao diện mẫu đang có nút “Chỉnh sửa”.
7. **Thử lưu lại và bấm Lưu nhiều lần:** nếu lần lưu trước đã thành công nhưng người dùng chưa nhận được phản hồi, lần thử lại không tạo bản ghi mới; trả về luồng “Khách hàng đã tồn tại” cùng nút mở đúng hồ sơ đã được tạo. Khóa nút Lưu trong lúc gửi yêu cầu. Sprint 1 chặn trùng bằng ràng buộc duy nhất theo Mã số thuế trong cơ sở dữ liệu; chưa triển khai `Idempotency-Key`, theo phạm vi tại `docs/deferred.md`.
8. **Đơn vị phụ thuộc:** nhận cả mã số thuế 10 chữ số cho doanh nghiệp độc lập và dạng 10 số-3 số cho Đơn vị phụ thuộc. Mỗi mã số thuế đầy đủ tương ứng một Khách hàng riêng; không gộp chi nhánh có mã riêng với doanh nghiệp mẹ.
9. **Số điện thoại:** nhận số di động hoặc cố định, cho phép tiền tố `+`, khoảng trắng và dấu gạch nối. Khi lưu, bỏ khoảng trắng và dấu gạch nối, giữ số `0` ở đầu hoặc tiền tố `+`; không chấp nhận chữ cái.
10. **Kiểm thử hành vi:** API là giao diện kiểm thử tự động chính, sử dụng PostgreSQL thật dành riêng cho test theo bộ test sẵn có. Kiểm tra tạo hợp lệ, thiếu hoặc sai dữ liệu, trùng Mã số thuế, mở Khách hàng do người khác tạo và thử lưu lại; giao diện có kịch bản kiểm tra riêng cho các luồng tương ứng.
11. **Chuẩn hóa Mã số thuế:** nhận mã 10 chữ số; với mã 13 chữ số, cho nhập liền hoặc dạng `10 số-3 số` có dấu `-` đúng vị trí. Chuẩn hóa mã 13 chữ số thành dạng có dấu `-`, giữ mọi số `0` ở đầu và trong hậu tố. Bỏ khoảng trắng hai đầu; báo lỗi nếu có khoảng trắng bên trong, chữ cái hoặc ký hiệu khác. Ba số cuối của mã đơn vị phụ thuộc thuộc `001`–`999`. Kiểm tra trùng trên giá trị đã chuẩn hóa, nên hai cách nhập mã 13 chữ số tương ứng cùng một Khách hàng. TASK-06 chỉ kiểm tra định dạng và trùng trong hệ thống, chưa tích hợp tra cứu cơ quan thuế.
12. **Hủy nhập liệu:** nút Hủy hỏi xác nhận bỏ dữ liệu. Chọn “Ở lại” giữ nguyên form; chọn “Bỏ thông tin” xóa dữ liệu chưa lưu và quay về trang trước. Nếu mở form trực tiếp thì quay về màn hình Khách hàng với form trống. Không lưu bản nháp Khách hàng.

Phạm vi được hoãn được ghi tại [docs/deferred.md](../deferred.md). Thuật ngữ dùng theo [CONTEXT.md](../../CONTEXT.md).

## 1. Lựa chọn thiết kế

Module `Customers` cung cấp một HTTP interface gồm hai thao tác: tạo Khách hàng và đọc chi tiết. Frontend cùng bộ test đi qua seam này. Implementation giữ việc chuẩn hóa, kiểm tra quyền, chống trùng, cấp mã, lưu dữ liệu và Nhật ký thao tác trong module.

Thiết kế nằm trong một project backend theo [ADR 0001](../adr/0001-modular-monolith.md); schema được quản lý bằng EF Core migration theo [ADR 0002](../adr/0002-ef-core-migrations-la-nguon-chuan-schema.md). Phạm vi hoãn vẫn theo [docs/deferred.md](../deferred.md).

```mermaid
flowchart LR
    UI["CustomerPage"] --> H
    Tests["Test qua ApiFactory"] --> H
    subgraph Customers["Module Customers"]
        H["HTTP interface: tạo và đọc chi tiết"] --> Create["Tạo: chuẩn hóa, kiểm tra, cấp mã"]
        H --> Read["Đọc chi tiết và thông tin tạo"]
        Create --> Persist["Giao dịch: Khách hàng và Nhật ký thao tác"]
    end
    Persist --> PG["PostgreSQL"]
    Read --> PG
    Identity["ICurrentUser hiện có"] --> Create
```

**Depth:** một lần gọi tạo thực hiện đủ nghiệp vụ, caller không phải điều phối các bước lưu riêng. **Leverage:** frontend và test cùng sử dụng một hành vi hoàn chỉnh. **Locality:** thay đổi quy tắc Khách hàng tập trung trong `Customers`, còn giao diện chỉ quản lý trải nghiệm nhập liệu.

Deletion test: nếu bỏ module này, chuẩn hóa, kiểm tra trùng, sinh mã và ghi nhật ký phải chuyển về các caller. Vì vậy phần implementation đang che giấu công việc thực sự, không chỉ chuyển tiếp lời gọi.

## 2. HTTP interface và seam

| Thao tác | Input | Kết quả bình thường | Lỗi caller cần xử lý |
|---|---|---|---|
| `POST /api/v1/customers` | Thông tin Khách hàng do người dùng nhập | `201 Created`, `CustomerDetails`, `Location` trỏ đến thao tác đọc chi tiết | `400` dữ liệu sai; `401` chưa xác thực; `403` sai Vai trò; `409` Mã số thuế đã có; lỗi hệ thống khi lưu |
| `GET /api/v1/customers/{id}` | `id` UUID của Khách hàng | `200 OK`, `CustomerDetails` | `401`, `403`; `404` không tìm thấy Khách hàng |

Hai thao tác áp dụng cho Nhân viên Kinh doanh và Trưởng phòng Kinh doanh. Khách hàng dùng chung giữa các thành viên của phòng; thao tác đọc không lọc theo người tạo.

Mỗi yêu cầu tạo tự thực hiện đầy đủ kiểm tra; caller có thể gọi tạo ngay mà không cần kiểm tra tồn tại trước. `GET` có thể gọi trực tiếp để mở lại hồ sơ sau khi tải lại trang. Các thao tác sửa, kích hoạt lại và tra cứu nhật ký thuộc phạm vi đã hoãn.

### Input tạo Khách hàng

| Trường JSON | Ý nghĩa | Bắt buộc |
|---|---|---|
| `name` | Tên Khách hàng | Có |
| `taxCode` | Mã số thuế | Có |
| `address` | Địa chỉ | Có |
| `representative` | Người đại diện | Có |
| `position` | Chức vụ Người đại diện | Không |
| `contactPerson` | Người liên hệ | Có |
| `phone` | Số điện thoại | Có |
| `email` | Email liên hệ | Không; nếu có phải đúng định dạng |

Input chỉ chứa thông tin cần nhập. Backend quyết định `id`, `code`, trạng thái ban đầu, người tạo và thời điểm tạo. Người tạo được lấy từ `ICurrentUser`, không lấy từ payload.

Chuẩn hóa Mã số thuế và số điện thoại theo UC-01. Các trường văn bản bắt buộc không được rỗng sau khi bỏ khoảng trắng hai đầu; trường tùy chọn để trống được biểu diễn thống nhất bằng `null`. Backend là nơi quyết định kết quả kiểm tra cuối cùng.

### Kết quả đọc chi tiết

`CustomerDetails` gồm `id`, `code`, các trường thông tin Khách hàng đã lưu, `status`, `createdAt` và `createdBy`.

- `id` là UUID để định danh bản ghi và dùng trong URL; `code` là mã nghiệp vụ `KH-YYYY-NNNN` để hiển thị.
- `taxCode` và `phone` là giá trị đã chuẩn hóa.
- `status` được trả bằng chuỗi `Active` hoặc `Suspended`; giao diện ánh xạ thành nhãn và Badge tương ứng.
- `createdAt` là thời điểm có múi giờ; `createdBy` gồm `id`, `fullName` và `departmentName` để thay dữ liệu người tạo đang ghi cứng trên mock.
- Metadata tạo được đọc từ Nhật ký thao tác tạo Khách hàng đã lưu. Khi người khác mở hồ sơ, metadata vẫn thuộc người tạo ban đầu.

Đề xuất dùng bản ghi tạo trong Nhật ký thao tác làm nguồn cho metadata này, giữ một nguồn sự thật cho người tạo và thời điểm tạo. Việc đọc metadata có mục đích hiển thị trên trang chi tiết hiện có; không thêm một thao tác tra cứu nhật ký cho caller.

### Kết quả lỗi

Lỗi có cấu trúc ổn định: `status`, `title`, `code`; lỗi trường bổ sung `errors`, lỗi trùng bổ sung `existingCustomer`. Các mã kỹ thuật dùng tiếng Anh, thông báo hiển thị dùng tiếng Việt.

| Trường hợp | `code` đề xuất | Dữ liệu bổ sung |
|---|---|---|
| Dữ liệu không hợp lệ | `customer.validation_failed` | `errors`: tên trường JSON → danh sách thông báo |
| Mã số thuế trùng | `customer.tax_code_exists` | `existingCustomer`: `id`, `code`, `name`, `status` |
| Không tìm thấy Khách hàng | `customer.not_found` | Không có thông tin Khách hàng |
| Lưu thất bại | `customer.save_failed` | Thông báo chung, không trả thông tin kết nối hay câu lệnh database |

Ví dụ phản hồi trùng:

```json
{
  "status": 409,
  "title": "Khách hàng đã tồn tại",
  "code": "customer.tax_code_exists",
  "existingCustomer": {
    "id": "8ea97bb7-e2bf-46a7-b054-8bb309870d21",
    "code": "KH-2026-0148",
    "name": "Công ty ABC Demo",
    "status": "Active"
  }
}
```

Caller xử lý theo trạng thái và `code`, không phân tích chuỗi thông báo. Giao diện giữ form khi nhận `400`, `409` hoặc lỗi lưu. Với `409`, nút mở hồ sơ dùng đúng `existingCustomer.id`.

## 3. Implementation bên trong module

### Tổ chức theo trách nhiệm

| Phần | Trách nhiệm |
|---|---|
| `CustomersModule.cs` | Hàm `AddCustomersModule()` đăng ký các phụ thuộc; `Program.cs` chỉ thêm lời gọi đăng ký module |
| `CustomersController.cs` | HTTP adapter: kiểm tra quyền truy cập hai thao tác, đọc input, ánh xạ outcome thành phản hồi HTTP và thực hiện projection đọc chi tiết |
| `CreateCustomer.cs` | Operation tạo hoàn chỉnh: chuẩn hóa, kiểm tra, tìm trùng, cấp mã, lưu Khách hàng và nhật ký, xử lý xung đột |
| `Customer.cs` | Dữ liệu Khách hàng và trạng thái |
| `AuditLog.cs` trong module | Dữ liệu Nhật ký thao tác tạo Khách hàng cần cho TASK-06 |
| Cấu hình model của module | `IEntityTypeConfiguration<T>`, bảng/cột theo quy ước repo, ràng buộc duy nhất và khóa ngoại |

Request, outcome và projection có thể đặt cùng phần sử dụng chúng, theo quy mô thực tế. Hàm chuẩn hóa là implementation của thao tác tạo; chỉ tách file khi giúp đọc và sửa thuận tiện, không tạo một seam công khai mới cho từng hàm.

`CreateCustomer` là lớp cụ thể với một thao tác nhận input cùng cancellation token và trả outcome: tạo thành công, dữ liệu sai hoặc Khách hàng đã tồn tại. Một interface C# mới không cần thiết khi chưa có adapter khác thực sự phải thay thế.

Các phụ thuộc được cấp qua cơ chế đăng ký sẵn có: `AppDbContext`, `ICurrentUser` và nguồn thời gian nếu cần điều khiển thời điểm trong test. Dùng EF Core/Npgsql trực tiếp trong implementation của module. Test dùng cùng adapter lưu trữ với PostgreSQL thật dành riêng cho kiểm thử.

### Giao dịch và tranh chấp

1. Chuẩn hóa rồi kiểm tra dữ liệu. Nếu đã có Mã số thuế chuẩn hóa đó, trả outcome chứa Khách hàng hiện có.
2. Bắt đầu giao dịch, cấp mã Khách hàng duy nhất theo mẫu đã chốt; thao tác cấp mã được phối hợp tại database để nhiều yêu cầu không lấy cùng một mã.
3. Ghi Khách hàng `Active` và bản ghi tạo thành công trong Nhật ký thao tác; ghi nhận người thực hiện và thời điểm từ backend.
4. Commit cả hai cùng nhau, sau đó trả `201` cùng chi tiết đã lưu.
5. Nếu ràng buộc duy nhất của Mã số thuế phát hiện một yêu cầu khác đã tạo trước: rollback, đọc bản ghi đã có bằng mã chuẩn hóa rồi trả `409`.
6. Với lỗi lưu khác: rollback toàn bộ và trả lỗi lưu; không biến mọi lỗi database thành lỗi trùng Mã số thuế.

Các ràng buộc dữ liệu cần có: Mã số thuế chuẩn hóa duy nhất, mã Khách hàng duy nhất, nhật ký tạo gắn đúng Khách hàng và Người dùng. Bản ghi tạo thành công có một lần cho mỗi Khách hàng; phản hồi trùng không ghi thêm sự kiện tạo.

Caller chỉ phụ thuộc mẫu và tính duy nhất của mã Khách hàng; cách cấp số nằm trong implementation. Nếu không cấp được một mã đúng mẫu thì giao dịch lưu thất bại. Khóa chính UUID và mã nghiệp vụ được giữ riêng biệt.

Schema được tạo qua entity/configuration và tối đa một migration trong PR, tạo ở cuối khi schema ổn định. Dữ liệu mẫu Khách hàng phải có metadata tạo tương ứng để đọc chi tiết nhất quán.

## 4. Caller frontend

`CustomerPage` dùng `apiFetch` hiện có để gọi hai thao tác. Các trạng thái chính cần được biểu diễn rõ: nhập liệu, đang gửi, có Khách hàng trùng, đang mở hồ sơ và xem chi tiết.

- Form nhập và chi tiết đã lưu là hai giá trị riêng; chỉ thay chi tiết khi tạo thành công hoặc đọc hồ sơ thành công.
- Chuyển sang đang gửi ngay khi nhấn Lưu, khóa thao tác gửi lặp và giữ dữ liệu nếu yêu cầu thất bại.
- Lỗi trường gắn đúng input. Khách hàng trùng được hiển thị từ phản hồi thật, kèm nút mở và gợi ý theo trạng thái.
- Khi mở hồ sơ cũ, giữ dữ liệu nhập cho đến khi thao tác đọc hoàn tất. Nếu đọc lỗi, người dùng vẫn có thể tiếp tục form.
- Chi tiết vừa tạo có thông báo tạo thành công; mở hồ sơ cũ là thao tác xem, không hiển thị thông báo vừa tạo.
- Hiển thị `code` thay cho cách mock đang dùng `id` chứa mã `KH-...`; `id` UUID dành cho thao tác đọc và liên kết.
- Có thể lưu `id` trên query của đường dẫn `/khach-hang` để tải lại trang vẫn đọc được đúng hồ sơ, giữ cấu trúc điều hướng hiện tại. Hành vi Hủy theo Q12 của UC-01.

Thay đổi dùng chung cần thiết: `apiFetch` hiện bỏ nội dung phản hồi lỗi. Cần giữ payload JSON lỗi trong `ApiError`, đồng thời giữ tương thích các thuộc tính `status` và `message` hiện có. Nếu body không đọc được thì vẫn bảo toàn trạng thái HTTP. Quy tắc Khách hàng được xử lý trong caller Khách hàng, không đặt trong `apiFetch` dùng chung.

Việc đăng nhập (khi viết tài liệu này là adapter `X-Dev-User` của Sprint 1; từ TASK-24 là đăng nhập thật bằng token, code vẫn lấy người dùng qua `ICurrentUser`). Liên kết sang form Hợp đồng tiếp tục dùng thông tin định danh Khách hàng, không đưa nghiệp vụ tạo Hợp đồng vào module này.

## 5. Seam kiểm thử

Seam chính đã chốt là HTTP interface với `ApiFactory` và PostgreSQL dành riêng cho test. Test gửi cùng input và đọc cùng kết quả như caller thật, không phụ thuộc việc implementation đặt trong controller hay lớp operation.

| Hành vi | Quan sát qua interface |
|---|---|
| Tạo hợp lệ | `201`, mã đúng mẫu, `Active`; `GET` trả đủ dữ liệu và metadata tạo đã lưu |
| Thiếu hoặc sai dữ liệu | `400`, lỗi đúng trường; một lần tạo hợp lệ sau đó với cùng Mã số thuế vẫn thành công |
| Hai cách nhập cùng mã 13 số | Lần sau trả `409`, cùng `existingCustomer.id`; `GET` trả mã đã chuẩn hóa |
| Bảo toàn số điện thoại và số `0` | `GET` trả đúng giá trị chuẩn hóa theo Q9 và Q11 |
| Khách hàng dùng chung | Người thứ hai trong phòng Kinh doanh đọc được hồ sơ, metadata vẫn là người tạo ban đầu |
| Vai trò và xác thực | Chưa xác thực bị từ chối; các Vai trò được chỉ định tạo và đọc được dữ liệu |
| Khách hàng Tạm ngưng đã có | Tạo lại trả `409` với trạng thái `Suspended`; đọc lại không làm thay đổi trạng thái |
| Lưu lặp hoặc hai yêu cầu cùng Mã số thuế | Một Khách hàng được tạo; yêu cầu còn lại đi theo luồng trùng và trỏ cùng id |
| Hai yêu cầu có Mã số thuế khác nhau | Cả hai tạo thành công với mã Khách hàng khác nhau |
| Mất phản hồi sau commit | Thử lại trả Khách hàng đã có; metadata tạo ban đầu được giữ |
| Nhật ký tạo không ghi được | Tạo thất bại; khi nguyên nhân lỗi được gỡ, tạo lại cùng Mã số thuế thành công, chứng minh không để lại Khách hàng dở dang |

Metadata đọc từ bản ghi tạo cho phép test kiểm tra kết quả ghi nhật ký qua trang chi tiết có ý nghĩa nghiệp vụ. Với ca lỗi giao dịch, fixture có thể gây lỗi tại phụ thuộc hiện có hoặc ràng buộc lưu trữ để kiểm tra rollback, trong khi thao tác được kiểm tra vẫn là gọi tạo qua HTTP.

Các ca giao diện bổ sung: giữ form khi lỗi, khóa nút Lưu, mở đúng hồ sơ cũ, phân biệt thông báo tạo và xem, xác nhận Hủy và tải lại trang chi tiết. Fixture chuẩn bị dữ liệu Tạm ngưng; TASK-06 không cần một thao tác cập nhật trạng thái mới để chạy test.

## 6. Điểm bắt đầu khi triển khai

1. Đăng ký module và làm lát cắt tạo hợp lệ → lưu cùng nhật ký → đọc lại chi tiết, kiểm thử qua seam HTTP.
2. Bổ sung chuẩn hóa/validation, lỗi trùng, tranh chấp và phân quyền trên cùng seam.
3. Nối `CustomerPage`, giữ payload lỗi trong `apiFetch`, kiểm tra các trạng thái giao diện đã chốt.
4. Hoàn thiện schema, tạo một migration và chạy các kiểm tra trong [README](../../README.md).

Thiết kế tập trung vào hai thao tác TASK-06 cần; các capability sửa Khách hàng, kích hoạt lại, tra cứu thuế và màn hình nhật ký tiếp tục theo phạm vi hoãn. Không cần một ADR mới vì lựa chọn này nằm trong mô hình module và công nghệ đã chốt của repo.
