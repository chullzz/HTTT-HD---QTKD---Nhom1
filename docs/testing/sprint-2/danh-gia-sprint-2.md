# Đánh giá Sprint 2

[TASK-43 (#105)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/105) kiểm thử luồng liên phòng ban trên `main` tại `35c52d3` (04/12/2026). Kịch bản dùng Web API thật, PostgreSQL 17.5 riêng và Chrome qua Playwright. Xem [cách chạy và kịch bản Sprint Review](README.md).

## Kết quả lần chạy trên `main`

- Playwright `sprint-two.spec.mjs` đạt **1/1**. Chuỗi đi từ mã yêu cầu trên giao diện đến quyết định duyệt Hợp đồng và Bảng giá trong Nhật ký hệ thống. Cổng khách hàng hiển thị đúng Bảng giá đã kích hoạt của hồ sơ vừa tạo.
- `dotnet restore --locked-mode`, `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test --no-build` (**451/451**), `npm ci` và `npm run build` đều đạt.
- Script demo chạy trên database trống thứ hai, tạo ba Dịch vụ, Khách hàng Biển Đông, Hợp đồng đã duyệt, Bảng giá đang áp dụng và tài khoản Cổng khách hàng. Lượt kích hoạt tiếp theo trả về 0 vì Bảng giá mẫu đã được kích hoạt khi nạp dữ liệu.

## Kiểm chứng bổ sung tại `a79128b`

Ngày 04/12/2026, chức năng Bảng giá bắt buộc gắn Hợp đồng và gia hạn được kiểm chứng trên nhánh Task-43 với `qtkd_test`, theo [ADR 0012](../../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md).

- Backend đạt **473/473 test**, bao gồm Hợp đồng bắt buộc, biên thời hạn, gia hạn đồng thời, quyền tạo phiên bản, cảnh báo trước hạn 14 ngày và nhiều phiên bản cùng Hợp đồng.
- Build frontend và kiểm tra định dạng backend đạt. Playwright đạt **1/1** với bước thứ 8 bổ sung kiểm tra cảnh báo, chọn sẵn Hợp đồng, tạo bản gia hạn giữ đơn giá, gửi duyệt và gỡ cảnh báo khi có giá kế tiếp đã duyệt.
- Kịch bản demo bổ sung trong [màn 4a](README.md#màn-4a-cảnh-báo-và-gia-hạn-bảng-giá). Ma trận 53 ô dưới đây ghi nhận lần nghiệm thu gốc tại `35c52d3`.

## Báo Scrum Master tại mốc `35c52d3`

**49/53 ô nghiệm thu đạt. 16/19 User Story đạt đủ nghiệm thu (41/51 điểm).**

- **Đủ điều kiện đóng, đang mở:** PB-08 (#59), PB-10 (#61), PB-11 (#62), PB-17 (#64), PB-23 (#65), PB-24 (#66), PB-25 (#67), PB-26 (#68).
- **Đạt, đã đóng trên GitHub:** PB-07 (#58), PB-31 (#69), PB-32 (#70), PB-33 (#71), PB-49 (#73), PB-50 (#74), PB-52 (#75), PB-58 (#76).
- **Còn ô chưa đạt:** PB-09 (#60), PB-13 (#63), PB-34 (#72). PB-34 đang đóng trên GitHub và cần Scrum Master xem lại điểm nghiệm thu về ngày hiệu lực.

Đối chiếu dùng kết quả chức năng của [TASK-42 (#104)](../task-42/README.md), lần chạy chuỗi Task 43 và bộ test backend. Task 42 đã kiểm thử phần nghiệp vụ Bảng thanh toán liên quan Bảng giá bằng dữ liệu dựng trong database thử. Các kịch bản PB và UI bên dưới tham chiếu tới mã ca trong báo cáo đó. Các bước E2E được đánh số theo thứ tự trong bài test `sprint-two.spec.mjs`.

## Ma trận nghiệm thu

| US | Ô nghiệm thu trên GitHub | Kết quả | Bằng chứng |
|---|---|---|---|
| [PB-07](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/58) | Đăng nhập đúng thì vào trang chính | Đạt | PB07-01, PB07-02, UI-02 |
| PB-07 | Sai thì có thông báo rõ ràng | Đạt | PB07-03, PB07-04, UI-01 |
| PB-07 | Tài khoản bị khóa không vào được | Đạt | PB07-05 |
| PB-07 | Đăng xuất thì phải đăng nhập lại | Đạt | PB07-06, PB07-07 |
| PB-07 | Nhân viên nội bộ đăng nhập bằng tài khoản nhân viên; khách hàng đăng nhập cổng khách hàng bằng tài khoản khách hàng riêng | Đạt | PB07-08 đến PB07-15, E2E bước 2–3, 6 |
| [PB-08](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/59) | Tạo được tài khoản với họ tên, email, phòng ban, vai trò | Đạt | PB08-01, PB08-03, PB08-06, PB08-08, PB08-09 |
| PB-08 | Email trùng thì báo lỗi | Đạt | PB08-02, PB08-07 |
| PB-08 | Tìm được nhân viên theo phòng ban | Đạt | PB08-04, PB08-05 |
| [PB-09](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/60) | Tạo, sửa được vai trò và chọn chức năng cho từng vai trò | Chưa đạt | PB09-02 đến PB09-05, PB09-07, PB09-08. Đã tạo/sửa được Vai trò, nhưng quyền `PriceList.View` đã cấp bị API từ chối |
| PB-09 | Người không có quyền thì không thấy và không dùng được chức năng | Chưa đạt | PB09-06, PB09-07, UI-03. Menu Bảng giá vẫn có ở vai trò bị API từ chối. E2E bước 2 kiểm tra riêng quyền Quản trị |
| PB-09 | Có sẵn vai trò cho 6 phòng ban | Đạt | PB09-01 |
| [PB-10](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/61) | Thêm, sửa được dịch vụ (bốc xếp, lưu kho, vận chuyển…), đơn vị tính (container, tấn, chuyến, ngày) và thuế suất | Đạt | PB10-01 đến PB10-06 |
| PB-10 | Dịch vụ đã dùng thì chỉ ngưng, không xóa | Đạt | PB10-07, PB10-08, PB10-10, PB10-11 |
| [PB-11](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/62) | Sửa được mọi thông tin trừ mã khách hàng | Đạt | PB11-01, PB11-02 |
| PB-11 | Kiểm tra như khi tạo mới | Đạt | PB11-03, PB11-04 |
| PB-11 | Lưu lại thông tin cũ và mới | Đạt | PB11-06, PB11-07 |
| [PB-13](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/63) | Các thao tác tạo/sửa Khách hàng, tạo/sửa/hủy Hợp đồng, gửi duyệt, quyết định duyệt, ký, khóa tài khoản đều được ghi nhật ký gồm người thực hiện, thời điểm, hành động, kết quả, trạng thái trước–sau (nếu có) và lý do (nếu có) | Chưa đạt | E2E bước 7 ghi nhận quyết định của Giám đốc; PB11-06, PB11-07 và PB24-06 bổ sung nhật ký Khách hàng, khóa tài khoản. Còn thiếu nhật ký tạo/sửa Hợp đồng Nháp. Hủy và ký Hợp đồng thuộc Sprint 3 |
| PB-13 | Thao tác thất bại không để lại nhật ký | Đạt | `AuditLogInterceptorTests.Audit_log_rolls_back_when_transaction_fails_atomicity` cho giao dịch hồ sơ thất bại |
| PB-13 | Không ai sửa hoặc xóa được nhật ký, kể cả quản trị hệ thống | Đạt | `AuditLogSearchTests.Audit_log_endpoints_reject_modifications_with_method_not_allowed` và các test bất biến EF Core, PostgreSQL trong `AuditLogInterceptorTests` |
| [PB-17](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/64) | Chỉ sửa được hợp đồng đang Nháp hoặc bị Yêu cầu sửa | Đạt | E2E bước 4 lưu bản Nháp và bản Yêu cầu sửa, `UpdateContractTests.Update_is_refused_outside_draft_and_revision_requested` kiểm tra các trạng thái còn lại |
| PB-17 | Hợp đồng đã duyệt thì không sửa được và được hướng dẫn tạo phụ lục | Đạt | E2E bước 4 xác nhận HTTP 409 kèm hướng dẫn tạo Phụ lục |
| [PB-23](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/65) | Tạm ngưng phải nhập lý do | Đạt | PB23-01, PB23-02 |
| PB-23 | Khách hàng tạm ngưng không chọn được khi tạo hợp đồng | Đạt | PB23-03, PB23-04 |
| PB-23 | Mở lại thì dùng tiếp hồ sơ cũ | Đạt | PB23-06, PB23-07 |
| [PB-24](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/66) | Tài khoản bị khóa không đăng nhập được | Đạt | PB24-01, PB24-02, PB24-04, PB24-06 |
| PB-24 | Mở khóa thì dùng lại bình thường | Đạt | PB24-03 |
| [PB-25](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/67) | Tạo được mật khẩu tạm | Đạt | PB25-01, PB25-02 |
| PB-25 | Nhân viên phải đổi mật khẩu khi đăng nhập lần sau | Đạt | PB25-03, PB25-04 |
| [PB-26](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/68) | Phải nhập đúng mật khẩu cũ | Đạt | PB26-01 |
| PB-26 | Mật khẩu mới đủ mạnh thì lưu được | Đạt | PB26-04 |
| PB-26 | Sai thì có thông báo | Đạt | PB26-02, PB26-03 |
| [PB-31](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/69) | Bắt buộc chọn phạm vi áp dụng và ngày hiệu lực | Đạt | PB31-01, PB31-02 |
| PB-31 | Ngày bắt đầu sau ngày kết thúc thì báo lỗi | Đạt | PB31-03 |
| PB-31 | Mỗi dòng có dịch vụ, đơn vị tính, đơn giá | Đạt | PB31-04 đến PB31-06, E2E bước 5 |
| PB-31 | Trùng thời gian với bảng giá cùng khách hàng, cùng dịch vụ thì báo lỗi | Đạt | PB31-07, PB31-08 |
| [PB-32](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/70) | Chỉ sửa được bảng giá đang Nháp hoặc bị Từ chối | Đạt | PB32-01 đến PB32-08 |
| PB-32 | Bảng giá đã dùng để tính tiền thì không sửa được | Đạt | PB32-10 dùng fixture Bảng thanh toán, kiểm tra qua API Bảng giá |
| [PB-33](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/71) | Tạo được phiên bản mới từ bảng giá đang dùng | Đạt | PB33-01, PB33-02, PB33-05, PB33-09 |
| PB-33 | Phiên bản mới có hiệu lực thì bản cũ ngừng áp dụng | Đạt | PB33-03, PB33-06 |
| PB-33 | Bảng thanh toán đã lập vẫn giữ giá cũ | Đạt | PB33-07, PB33-08. Dòng Bảng thanh toán dựng bằng SQL giữ nguyên giá khi phiên bản mới được áp dụng. Chạy lại qua giao diện khi có màn hình lập Bảng thanh toán |
| [PB-34](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/72) | Duyệt thì bảng giá có hiệu lực từ ngày bắt đầu | Chưa đạt | PB34-02 đến PB34-04 và E2E bước 5 xác nhận duyệt rồi kích hoạt giá đã đến hạn. Còn sai lệch trong việc xác định ngày hiệu lực, xem ghi chú bên dưới |
| PB-34 | Từ chối phải có lý do | Đạt | PB34-05 |
| PB-34 | Bảng giá đang dùng không bị ảnh hưởng | Đạt | PB34-07. Từ chối phiên bản mới giữ nguyên bảng giá đang áp dụng |
| [PB-49](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/73) | Lọc được theo người dùng, thời gian, loại hồ sơ, hành động | Đạt | `AuditLogSearchTests.Filter_audit_logs_by_user_time_range_entity_type_action_and_code`, E2E bước 7 tìm quyết định theo người, thời gian, loại và hành động |
| PB-49 | Chỉ xem, không sửa được | Đạt | `AuditLogSearchTests.Audit_log_endpoints_reject_modifications_with_method_not_allowed` |
| [PB-50](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/74) | Xuất được bảng giá đang hiệu lực ra PDF, ghi rõ phiên bản và thời gian áp dụng | Đạt | PB50-01 đến PB50-04, đã đọc văn bản trong PDF |
| [PB-52](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/75) | Nhập được thông tin doanh nghiệp, mã số thuế, người đại diện, thông tin liên hệ và nhu cầu dịch vụ | Đạt | PB52-01, E2E bước 1 |
| PB-52 | Trường bắt buộc phải hợp lệ | Đạt | PB52-03, UI-05 |
| PB-52 | Gửi thành công thì có mã yêu cầu và thông báo tiếp nhận | Đạt | PB52-02, UI-06, E2E bước 1 |
| PB-52 | Yêu cầu được chuyển cho nhân viên Kinh doanh xử lý | Đạt | PB52-04 đến PB52-06, E2E bước 3 |
| [PB-58](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/76) | Hiển thị bảng giá thuộc khách hàng/hợp đồng của mình, gồm dịch vụ, đơn vị tính, đơn giá và thời gian hiệu lực | Đạt | PB58-01, PB58-02, PB58-07, UI-04, E2E bước 6 |
| PB-58 | Phân biệt phiên bản đang áp dụng với phiên bản cũ | Đạt | PB58-03, PB58-04 |
| PB-58 | Không hiển thị bảng giá của khách hàng khác | Đạt | PB58-05, PB58-06, E2E bước 6 |

## Đối chiếu review PR #136

Phiên bản đã chạy: lần chạy gốc trên `35c52d3` dùng bản E2E ở `fc020b3` với 451 test backend; lần kiểm chứng tại `a79128b` dùng bản E2E tám bước có gia hạn với 473 test. Sau các sửa đổi review, backend đạt **477/477 test**, `dotnet format --verify-no-changes` và `npm run build` đạt. Playwright bản E2E mở rộng (sửa Hợp đồng qua giao diện, nhật ký sửa Hợp đồng, RBAC với Giám đốc, Kế toán và Vai trò tự tạo) đạt **1/1** trên `qtkd_test` sạch đã nạp dữ liệu demo.

Lần nghiệm thu gốc dùng ứng dụng main tại 35c52d3 và bản E2E lịch sử ở fc020b3. Bản spec hiện tại có bước gia hạn và dùng chức năng mới trên nhánh Task-43. Các phần sử dụng UI và API được ghi trong README.

- PB-34 có hai nội dung riêng. Chờ lượt chạy tác vụ mỗi giờ là hành vi theo UC-32, giống quan sát O2 của TASK-42. Test hồi quy xác nhận API nhận asOf tương lai từng cho phép kích hoạt sớm. Bản sửa bỏ nguồn thời gian do HTTP cung cấp, kiểm tra tác vụ nền bằng đồng hồ cố định trước và đúng ngày hiệu lực.
- PB-13 đã bổ sung nhật ký tạo/sửa Hợp đồng Nháp, gồm người thực hiện và dữ liệu trước–sau. E2E kiểm tra cả hai lần sửa Hợp đồng. Hủy và ký Hợp đồng tiếp tục thuộc Sprint 3.
- E2E mở rộng bước RBAC với Giám đốc, Kế toán và một Vai trò tự tạo chỉ có Customer.View. Lỗi PriceList.View lệch giữa menu và API tiếp tục được ghi nhận ở PB09-07 của TASK-42.
- Sửa Hợp đồng sau Yêu cầu sửa được thực hiện qua giao diện. Các thao tác tạo/duyệt Bảng giá và lọc Nhật ký vẫn gọi API thật trong bài E2E, có kịch bản demo thủ công và bằng chứng bổ sung.

## Lỗi cần sửa

Các ghi nhận sau thuộc lần nghiệm thu gốc. Mục đối chiếu review ở trên ghi các bản sửa tiếp theo trên nhánh Task-43.

1. **PB-34, thời điểm áp dụng Bảng giá.** Việc chờ lượt tác vụ nền là quan sát phù hợp UC-32. Lỗi được xác nhận là API từng dùng mốc asOf tương lai do người gọi cung cấp để kích hoạt sớm. Bản sửa review đã chuyển HTTP sang thời gian máy chủ. Việc ghi người kích hoạt trong Nhật ký còn dùng người tạo Bảng giá. Demo gọi kích hoạt cho bảng giá đã tới hạn.
2. **PB-13, thiếu nhật ký Hợp đồng.** `AuditLogInterceptor` bỏ qua tạo và sửa Hợp đồng Nháp. Các quyết định phê duyệt có bản ghi theo ID hồ sơ nhưng thiếu Mã hồ sơ, nên tra theo mã có thể thiếu dòng. Hủy Hợp đồng và ký điện tử nằm trong phạm vi Sprint 3. Khi demo, lọc theo Loại đối tượng và người thực hiện.
3. **PB-09, lệch quyền xem Bảng giá.** Vai trò được cấp `PriceList.View` có thể thấy mục Bảng giá trong menu nhưng API chỉ cho vai trò Kinh doanh xem danh sách. Xem ca PB09-07 và ảnh Kế toán trong [báo cáo TASK-42](../task-42/README.md).
4. **Liên kết tài khoản cổng.** Hệ thống tìm Hồ sơ Khách hàng theo Mã số thuế lúc kích hoạt. Nếu hồ sơ chưa có, tài khoản vẫn Hoạt động nhưng chờ Kinh doanh xử lý liên kết theo [ADR 0010](../../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md). Demo tạo hồ sơ trước khi kích hoạt tài khoản.

## Các điểm nghiệp vụ đã đối chiếu

| Câu hỏi | Hiện trạng |
|---|---|
| Bảng giá có được vượt thời hạn Hợp đồng không? | Đã chốt tại `a79128b`, toàn bộ kỳ Bảng giá nằm trong kỳ Hợp đồng, kể cả hai ngày biên. Xem [ADR 0012](../../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md). |
| Bảng giá có bắt buộc gắn Hợp đồng không? | Đã chốt tại `a79128b`, bắt buộc chọn Hợp đồng đã duyệt hoặc có hiệu lực của Khách hàng. Xem [ADR 0012](../../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md). |
| PB-50 xuất PDF hay gửi cho Khách hàng? | Sprint 2 nghiệm thu xuất PDF. Nhánh gửi trong UC-49 hoãn cùng phần thông báo. |
