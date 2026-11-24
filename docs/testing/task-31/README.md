# Kế hoạch kiểm thử TASK-31

Ma trận dưới đây được dùng để triển khai và đối chiếu kiểm thử; kết quả thực tế nằm ở cuối tài liệu. Nguồn nghiệm thu hiện hành là [#93](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/93); đọc thêm PB-31/PB-03/PB-04 trước khi chốt danh sách. Bối cảnh và câu hỏi mở: [thiết kế TASK-31](../../design/task-31-pricelists.md).

## Ma trận theo các ô nghiệm thu #93

| Tiêu chí | Kiểm thử backend tối thiểu | Kiểm tra UI |
| --- | --- | --- |
| Bắt buộc phạm vi/ngày hiệu lực | POST thiếu phạm vi, thiếu từng ngày; xác minh không tạo header/dòng/log thành công | Lỗi đúng trường, giữ form |
| Ngày bắt đầu sau kết thúc | POST ngày đảo báo lỗi; ngày bằng nhau theo quy ước đã chốt | DateField báo lỗi rõ |
| Mỗi dòng có dịch vụ/đơn vị/đơn giá | Nhiều dòng hợp lệ lưu/đọc lại; dịch vụ không tồn tại/ngừng; giá 0/âm/quá miền; dòng lặp; đơn vị giả từ client không ghi đè danh mục | Thêm/xóa dòng, đơn vị theo dịch vụ, lỗi theo dòng |
| Cùng Khách hàng/Dịch vụ trùng kỳ báo lỗi | Seed Approved/Active, khoảng giao/toàn phần/chứa nhau/chung biên; không giao; khác KH/Dịch vụ; khác Hợp đồng theo quyết định phạm vi; trả thông tin xung đột | Hiện mã/phạm vi/ngày bị trùng, giữ dữ liệu |
| Nháp gửi từ chi tiết -> Chờ duyệt, BGĐ nhận | POST submit với handler/seed thật; trạng thái PendingApproval, một bước BGĐ, snapshot người duyệt, GET pending của BGĐ có Hồ sơ | Lưu -> chi tiết -> xác nhận gửi -> tiến độ; BGĐ mở inbox |
| Thiếu điều kiện gửi, liệt kê PRC-01/02 | Nháp fixture không hợp lệ; submit trả nhiều lỗi và không đổi trạng thái/tạo Lượt duyệt | Hiển thị danh sách điều kiện chưa đạt |
| Bấm gửi nhiều lần chỉ một Lượt duyệt | Gửi tuần tự và đồng thời, retry mất phản hồi; cùng người gửi trả đúng instance; DB đúng một Running; người khác không tái dùng Lượt duyệt trái quyền | Khóa nút, retry mở cùng tiến độ |
| Seed Loại hồ sơ/Quy trình một bước; dùng interface | Database trống có PriceList definition đang hoạt động và một bước GiamDoc; handler/reader được DI resolve; Hợp đồng giữ nguyên quy trình | Preview lấy từ cấu hình, không tự chọn người duyệt |
| Hiện Hồ sơ trong danh sách BGĐ (PB-04) | GET pending và detail dùng reader thật, đủ phạm vi/ngày/các Dòng giá; người ngoài snapshot không xem/xử lý trái quyền | Mở chi tiết thấy đúng đơn vị/giá và tiến độ |
| PB-12 kiểm Sprint 3 | Ghi ranh giới: hai người quyết định cùng Bước duyệt không thuộc #93; test gửi lặp vẫn bắt buộc | Không bổ sung UI quyết định thay TASK-34 |
| Mỗi ô logic backend có test | Mapping test thực tế ở phần Kết quả bên dưới; tiêu chí phạm vi được chứng minh bằng mapping này | Lưu bằng chứng UI khi chạy |

## Bổ sung từ UC/ADR và rủi ro tích hợp

- UC-29 A3.2: retry Lưu nháp không tạo hai Bảng giá; test cơ chế đã chốt. Không dùng test gửi duyệt để thay test tạo.
- Đúng Owner gửi; người chưa đăng nhập, người khác, role ngoài phạm vi bị chặn. Lookup phải dùng được từ tài khoản Kinh doanh, trong khi mutation danh mục vẫn dành cho Quản trị.
- Đối tượng đổi trạng thái sau khi mở form/tạo Nháp: kiểm lại ở server khi lưu và gửi. Không có workflow hoặc không có người duyệt khả dụng: không để lại Lượt duyệt hay trạng thái dở dang.
- Lỗi khi lưu header/dòng/nhật ký tạo phải rollback; lỗi handler sau khi tạo instance phải rollback cả trạng thái và Lượt duyệt. Kiểm tra dữ liệu bằng DbContext mới.
- Nếu thêm tệp theo UC-29, kiểm tra quyền tải, metadata, lỗi lưu DB không để tệp mồ côi theo cơ chế Attachments có sẵn.
- Hồi quy Approvals Hợp đồng: gửi lặp, inbox, reader, reject/request revision; danh mục dịch vụ đã dùng không xóa/đổi đơn vị trái rule TASK-30.
- Nếu đổi schema/seed, một migration ở cuối; thử áp trên DB trống và nâng cấp DB có dữ liệu, bảo toàn phiên bản/dòng giá. Không tuyên bố bất biến PRC-03 khi phê duyệt đã được bảo đảm bởi kiểm tra tạo/gửi; tái kiểm khi duyệt thuộc TASK-34.

## Chạy và ghi bằng chứng

Tham khảo `backend/tests/Qtkd.Api.Tests/ApiFactory.cs`, các test Pricing/Contracts/Approvals; dùng PostgreSQL test riêng theo README (factory xóa/tạo lại DB). Fixture Bảng giá cần handler/reader thật, không chỉ fake handler Hợp đồng mặc định của ApiFactory. Khi triển khai, chạy test tập trung theo từng thay đổi và toàn bộ các lệnh CI trong README trước PR.

## Kết quả ngày 23/11/2026

- SDK .NET 10.0.404; Node.js/npm theo máy local; PostgreSQL 15.15 trên database thử riêng `qtkd_task31_test_20261123`. CI của repo dùng PostgreSQL 17; chưa coi kết quả local là kết quả CI.
- `dotnet restore --locked-mode`: thành công; `dotnet build`: 0 warning/error; `dotnet format --verify-no-changes --no-restore`: thành công.
- Toàn bộ `dotnet test --no-restore`: **250/250 qua**, không skip. Trong đó **31 ca TASK-31** gồm 30 ca tham số hóa/API và một ca lưu tệp lỗi. Frontend `npm ci` và `npm run build` thành công.
- Bộ test: `backend/tests/Qtkd.Api.Tests/Pricing/PriceListTests.cs`, `PriceListBehaviorTests.cs`, `Attachments/AttachmentFailureTests.cs`.

| Hành vi | Test thực tế |
| --- | --- |
| Tạo nhiều dòng, đơn vị snapshot, đơn giá thập phân độc lập vùng, mã/phiên bản, replay/hash khác nội dung | `Create_multiple_lines_read_detail_and_replay_same_request_without_duplicates` |
| Ngày thiếu/đảo, giá 0/âm/vượt miền/quá 2 chữ số lẻ, không ghi dữ liệu lỗi | `Invalid_fields_keep_database_unchanged` |
| Phạm vi thiếu, KH tạm ngưng, dịch vụ ngừng/không tồn tại/lặp, thiếu dòng | `Missing_scope_or_invalid_catalog_lines_are_rejected` |
| Approved/Active trùng kỳ, biên ngày chung, khoảng chứa nhau; khác Dịch vụ và khoảng không giao | `Overlap_uses_customer_service_approved_status_and_closed_date_boundaries` |
| Dữ liệu cũ có timestamp giữa ngày và ngày kết thúc null vẫn kiểm trùng theo ngày | `Legacy_timestamp_and_open_end_still_overlap_on_the_same_business_day` |
| Tạo/gửi đồng thời đúng một Hồ sơ/Lượt duyệt, BGĐ thấy inbox/nội dung/ghi chú, người ngoài không thấy, retry sau KH đổi trạng thái | `Concurrent_create_and_submit_replay_one_document_and_one_director_round_visible_in_inbox` |
| Lookup Kinh doanh, khóa quản lý danh mục, Owner, truy cập URL/list trái quyền và thiếu phiên | `Lookup_and_document_permissions_keep_catalog_management_private_and_only_owner_can_submit` |
| PRC-01/02 liệt kê nhiều điều kiện chưa đạt, giữ Nháp | `Invalid_saved_draft_lists_scope_and_date_errors_without_creating_round` |
| Workflow không kích hoạt hoặc snapshot rỗng (loại người gửi) | `Missing_workflow_or_empty_approver_snapshot_does_not_submit` |
| Nhật ký lỗi rollback tạo/dòng hoặc gửi/trạng thái; retry thành công | `Audit_failure_rolls_back_document_lines_or_submission_and_retry_succeeds` |
| Sửa đơn vị dịch vụ đồng thời với tạo giá không làm sai snapshot | `Concurrent_catalog_change_and_create_keep_unit_snapshot_consistent` |
| Tệp đầu tiên ghi dở bị lỗi phải xóa, lần retry thành công | `Failed_first_file_copy_removes_partial_file_before_retry` |

## Kiểm tra UI bằng trình duyệt

Đã dùng database local riêng `qtkd_task31_ui_20261123`, API cổng 5080 và Vite 3008; không dùng database test bị xóa/tạo lại.

1. Đăng nhập Minh Anh, mở Tạo bảng giá, chọn KH demo; thêm 2 Dịch vụ, đơn vị theo danh mục, nhập giá 125000.50 và 25000, thêm ghi chú dòng, ngày 01/01/2027–31/01/2027.
2. Kiểm tra Lưu nháp thiếu ngày báo lỗi và giữ nguyên cả hai dòng; nhập ngày hợp lệ, Lưu nháp mở `BG-2026-0001` phiên bản 1.
3. Gửi duyệt từ chi tiết: modal lấy quy trình thực một bước BGĐ; xác nhận chuyển Chờ duyệt, có liên kết tiến độ, không còn nút Gửi duyệt.
4. Đăng xuất, đăng nhập Đức Hùng; inbox có Bảng giá; mở chi tiết thấy đủ hai đơn giá, ghi chú dòng, trạng thái bước và Người duyệt. Không có các nút quyết định chưa triển khai của TASK-34.

Bằng chứng: [Bảng giá Chờ duyệt](pricelist-pending.jpg), [inbox BGĐ](director-inbox.jpg), [nội dung và tiến độ BGĐ](director-detail.jpg). Đây là kiểm tra UI thủ công bằng công cụ trình duyệt, không được tính là test E2E tự động.

Review Spec: phát hiện và đã sửa thiếu ghi chú dòng trong reader. Review Standards: đã sửa dọn tệp ghi dở, đồng bộ khóa với danh mục và ẩn quyết định chưa hỗ trợ. Hai lượt kiểm tra lại không còn finding trong phần được rà soát. Không triển khai quyết định duyệt/hiệu lực hoặc gửi lại sau Từ chối thay TASK-32/34.

## Review và kiểm tra bổ sung ngày 24/11/2026

- Review Standards: ba finding về độ chính xác giá, thiếu Nhóm dịch vụ và màu Nháp; đã sửa. Review Spec: một finding độ chính xác giá, trùng với finding Standards; đã sửa. Hai reviewer kiểm tra lại không còn finding trong phần sửa.
- API trả `UnitPrice` dạng chuỗi invariant có hai chữ số lẻ; frontend định dạng chuỗi thay vì đổi thành JavaScript Number. Thêm ca API giá tối đa và test Node bảo toàn từng chữ số.
- DTO/reader/giao diện hiện tên Nhóm dịch vụ; thêm test `Service_group_scope_is_visible_to_owner_and_director`. Nhãn Nháp màu xám, Chờ duyệt màu hổ phách.
- Kiểm lại: **252/252 test backend**, **33 ca tập trung**, **2/2 test Node**, **19/19 kiểm tra HTTP** trên API chạy thật; build frontend và `dotnet format --verify-no-changes` qua. TRX: `task31-full-review.trx`, `task31-review.trx`.
- Demo dùng database riêng `qtkd_task31_demo_20261124`, hai Khách hàng tạo mới/trùng kỳ và Dịch vụ DEMO31-A/B. Các bước để người dùng tự đánh giá nằm tại [demo TASK-31](demo.md).
