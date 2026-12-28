# Đánh giá cuối Sprint 4: ma trận nghiệm thu PB-01 → PB-64

Lập ở [TASK-101 (#296)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/296), ngày 28/12/2026, theo `main` tại `ff8840a` cộng các thay đổi của nhánh TASK-101. Backlog không có PB-51 nên có 63 User Story, 194 ô nghiệm thu.

## Kết quả

**57/63 User Story đạt đủ nghiệm thu.** Sáu US chưa đạt đủ:

| US | Còn thiếu |
|---|---|
| [PB-09](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/60) Phân quyền theo vai trò | Menu Bảng giá hiện cho Giám đốc, Kế toán và Quản trị vì có quyền `PriceList.View`, nhưng API trả 403. Kiểm lại ngày 28/12/2026 vẫn còn |
| [PB-12](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/138) Duyệt đúng bước, đúng người, không xử lý chồng | Còn L1: quyết định gửi trễ tính cho bước sau khi một người duyệt hai bước liền nhau |
| [PB-19](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/143) Ban Giám đốc ký điện tử | Ký được, nhưng giao diện không có lối vào phiên ký cho Ban Giám đốc (L3) |
| [PB-20](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/144) Hủy / gửi lại yêu cầu ký | API hủy phiên ký chạy đúng, giao diện chưa có nút hủy (L3) |
| [PB-55](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/153) Khách hàng phản hồi / đề nghị chỉnh sửa hồ sơ | Phản hồi được lưu và giao đúng người, chưa có màn hình nội bộ để đọc (O1 của TASK-72) |
| [PB-57](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/155) Khách hàng gửi đề nghị thay đổi hợp đồng | Đề nghị có mã `YC-…`, chưa có màn hình nội bộ để đọc (O1 của TASK-72) |

Việc còn lại của từng US nằm trong [deferred.md](../../deferred.md). L1, L2, L3 mô tả ở [TASK-73](../sprint-3/task-73-ket-qua.md#lỗi); L4, L5 ở [TASK-101](task-101-ket-qua.md#lỗi).

## Ma trận

- **Kiểm từng ô** là báo cáo đã đối chiếu từng ô nghiệm thu của US đó. TASK-101 không chạy lại các ca này.
- **Chạy lại ở TASK-101** là số bước trong [chuỗi E2E toàn hệ thống](task-101-ket-qua.md#chuỗi-đã-chạy) có dùng chức năng đó, qua giao diện hoặc API; không có nghĩa là mọi ô của US được kiểm lại. Để trống là chuỗi không đi qua.

| US | Tên | Số ô | Kiểm từng ô | Chạy lại ở TASK-101 | Kết luận |
|---|---|---:|---|---|---|
| [PB-01](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/3) | Tạo hồ sơ khách hàng | 3 | [Sprint 1](../sprint-1/README.md) | Bước 1 | ✅ Đạt |
| [PB-02](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/4) | Tạo hợp đồng mới | 4 | [Sprint 1](../sprint-1/README.md) | Bước 2 | ✅ Đạt |
| [PB-03](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/5) | Gửi hồ sơ đi duyệt | 3 | [Sprint 1](../sprint-1/README.md) | Bước 3 | ✅ Đạt; nút Gửi duyệt hỏng do L4, đã sửa |
| [PB-04](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/6) | Xem danh sách hồ sơ chờ tôi xử lý | 3 | [Sprint 1](../sprint-1/README.md) | Bước 3, 10 | ✅ Đạt |
| [PB-05](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/7) | Pháp chế kiểm tra hợp đồng | 4 | [Sprint 1](../sprint-1/README.md) | Bước 3, 5 | ✅ Đạt |
| [PB-06](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/8) | Ban Giám đốc phê duyệt hợp đồng | 4 | [Sprint 1](../sprint-1/README.md) | Bước 3, 5 | ✅ Đạt |
| [PB-07](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/58) | Đăng nhập | 5 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) | Mọi bước UI | ✅ Đạt |
| [PB-08](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/59) | Tạo và sửa tài khoản nhân viên | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-09](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/60) | Phân quyền theo vai trò | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ⚠️ Chưa đủ |
| [PB-10](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/61) | Quản lý danh mục dịch vụ và đơn vị tính | 2 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-11](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/62) | Sửa thông tin khách hàng | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-12](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/138) | Duyệt đúng bước, đúng người, không xử lý chồng | 4 | [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 3 | ⚠️ Chưa đủ |
| [PB-13](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/63) | Tự động ghi nhật ký thao tác | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) | Bước 13 | ✅ Đạt; nhật ký tạo, sửa Hợp đồng đã bổ sung: `UpdateContractTests` |
| [PB-14](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/139) | Khai báo loại hồ sơ | 1 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ✅ Đạt |
| [PB-15](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/140) | Tạo quy trình phê duyệt | 2 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ✅ Đạt |
| [PB-16](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/141) | Khai báo bước duyệt và người duyệt | 3 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ✅ Đạt |
| [PB-17](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/64) | Sửa hợp đồng chưa duyệt | 2 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-18](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/142) | Gửi hồ sơ đã duyệt đi ký điện tử | 3 | [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 3, 11 | ✅ Đạt; có giới hạn L5 |
| [PB-19](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/143) | Ban Giám đốc ký điện tử | 3 | [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 4, 11 | ⚠️ Chưa đủ |
| [PB-20](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/144) | Hủy / gửi lại yêu cầu ký | 4 | [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ⚠️ Chưa đủ |
| [PB-21](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/145) | Hủy hợp đồng | 3 | [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ✅ Đạt; nút Hủy hỏng do L4, đã sửa |
| [PB-22](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/146) | Áp dụng phiên bản quy trình mới | 2 | [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ✅ Đạt |
| [PB-23](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/65) | Tạm ngưng / mở lại khách hàng | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-24](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/66) | Khóa / mở khóa tài khoản | 2 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-25](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/67) | Đặt lại mật khẩu cho nhân viên | 2 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-26](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/68) | Đổi mật khẩu cá nhân | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-27](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/147) | Tạo phụ lục hợp đồng | 4 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 5 | ✅ Đạt |
| [PB-28](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/148) | Sửa / hủy phụ lục chưa duyệt | 2 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 5 | ✅ Đạt; nút Hủy và Gửi duyệt Phụ lục hỏng do L4, đã sửa |
| [PB-29](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/149) | Pháp chế kiểm tra phụ lục | 3 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 5 | ✅ Đạt |
| [PB-30](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/150) | Ban Giám đốc phê duyệt phụ lục | 3 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 5 | ✅ Đạt |
| [PB-31](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/69) | Tạo bảng giá | 4 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) | Bước 6 | ✅ Đạt |
| [PB-32](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/70) | Sửa bảng giá chưa duyệt | 2 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-33](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/71) | Tạo phiên bản mới của bảng giá | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) | Bước 9 | ✅ Đạt |
| [PB-34](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/72) | Ban Giám đốc phê duyệt bảng giá | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) | Bước 6, 9 | ✅ Đạt; lỗi kích hoạt sớm đã sửa: `PriceListActivationClockTests` |
| [PB-35](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/158) | Ghi nhận sản lượng thực tế | 3 | [TASK-100](task-100-ket-qua.md) | Bước 7 | ✅ Đạt |
| [PB-36](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/159) | Sửa sản lượng khi kỳ chưa khóa | 3 | [TASK-100](task-100-ket-qua.md) |  | ✅ Đạt |
| [PB-37](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/237) | Kiểm tra số liệu sản lượng | 1 | [TASK-100](task-100-ket-qua.md) |  | ✅ Đạt; có lỗi hiển thị L2, không sai điều kiện nghiệm thu |
| [PB-38](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/160) | Xuất bảng kê sản lượng và ghi ý kiến khách hàng | 3 | [TASK-100](task-100-ket-qua.md) | Bước 7 | ✅ Đạt |
| [PB-39](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/161) | Khóa kỳ sản lượng | 3 | [TASK-100](task-100-ket-qua.md) | Bước 7 | ✅ Đạt |
| [PB-40](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/238) | Tự lập bảng thanh toán | 4 | [TASK-100](task-100-ket-qua.md) | Bước 8, 9 | ✅ Đạt |
| [PB-41](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/239) | Sửa bảng thanh toán trước khi trình duyệt | 3 | [TASK-100](task-100-ket-qua.md) |  | ✅ Đạt |
| [PB-42](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/240) | Xuất bảng thanh toán và ghi xác nhận khách hàng | 3 | [TASK-100](task-100-ket-qua.md) | Bước 10 | ✅ Đạt |
| [PB-43](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/241) | Ban Giám đốc phê duyệt bảng thanh toán | 2 | [TASK-100](task-100-ket-qua.md) | Bước 10 | ✅ Đạt |
| [PB-44](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/242) | Phát hành bảng thanh toán đã ký | 3 | [TASK-100](task-100-ket-qua.md) | Bước 11 | ✅ Đạt |
| [PB-45](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/243) | Lập hồ sơ điều chỉnh / hủy bảng thanh toán | 3 | [TASK-100](task-100-ket-qua.md) |  | ✅ Đạt |
| [PB-46](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/244) | Theo dõi công nợ khách hàng | 2 | [TASK-100](task-100-ket-qua.md) | Bước 12 | ✅ Đạt |
| [PB-47](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/245) | Ghi nhận tiền khách hàng đã trả | 3 | [TASK-100](task-100-ket-qua.md) | Bước 12 | ✅ Đạt |
| [PB-48](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/246) | Sửa sản lượng kỳ đã khóa | 3 | [TASK-100](task-100-ket-qua.md) |  | ✅ Đạt |
| [PB-49](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/73) | Tra cứu nhật ký hệ thống | 2 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) | Bước 13 | ✅ Đạt |
| [PB-50](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/74) | Xuất bảng giá đang áp dụng | 1 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-52](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/75) | Gửi yêu cầu đăng ký sử dụng dịch vụ | 4 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) |  | ✅ Đạt |
| [PB-53](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/151) | Khách hàng xem hồ sơ chờ xử lý | 4 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 7, 10 | ✅ Đạt |
| [PB-54](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/152) | Khách hàng xác nhận hồ sơ | 4 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 7, 10 | ✅ Đạt |
| [PB-55](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/153) | Khách hàng phản hồi / đề nghị chỉnh sửa hồ sơ | 4 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ⚠️ Chưa đủ |
| [PB-56](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/154) | Khách hàng tra cứu hợp đồng và phụ lục | 4 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 13 | ✅ Đạt |
| [PB-57](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/155) | Khách hàng gửi đề nghị thay đổi hợp đồng | 4 | [TASK-72](../sprint-3/task-72-ket-qua.md), [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ⚠️ Chưa đủ |
| [PB-58](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/76) | Khách hàng xem bảng giá và lịch sử phiên bản | 3 | [Sprint 2](../sprint-2/danh-gia-sprint-2.md) | Bước 9 | ✅ Đạt |
| [PB-59](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/247) | Khách hàng xem sản lượng theo kỳ | 4 | [TASK-100](task-100-ket-qua.md) | Bước 13 | ✅ Đạt |
| [PB-60](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/248) | Khách hàng xem bảng thanh toán | 4 | [TASK-100](task-100-ket-qua.md) | Bước 13 | ✅ Đạt |
| [PB-61](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/156) | Khách hàng ký điện tử | 4 | [TASK-73](../sprint-3/task-73-ket-qua.md) | Bước 4, 11 | ✅ Đạt |
| [PB-62](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/157) | Khách hàng từ chối ký / đề nghị gửi lại | 4 | [TASK-73](../sprint-3/task-73-ket-qua.md) |  | ✅ Đạt |
| [PB-63](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/249) | Khách hàng xem công nợ và lịch sử thanh toán | 4 | [TASK-100](task-100-ket-qua.md) | Bước 12, 13 | ✅ Đạt |
| [PB-64](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/250) | Khách hàng đề nghị đối chiếu công nợ | 4 | [TASK-100](task-100-ket-qua.md) | Bước 12 | ✅ Đạt |
