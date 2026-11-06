# Feature Specification: Giao diện Frontend Sprint 1 (PB-01 → PB-06)

**Module**: `001-frontend-sprint-1`

**Backlog**: PB-01, PB-02, PB-03, PB-04, PB-05, PB-06

**Sprint**: Sprint 1

**Created**: 2026-11-03 (Updated: 2026-11-04 sau Code Review PR #47)

**Status**: Verified & Implemented

**Mô tả**: Thiết kế và hoàn thiện toàn bộ các màn hình giao diện người dùng cho Sprint 1: tạo khách hàng, lập hợp đồng, popup gửi duyệt (PB-03), danh sách hồ sơ chờ duyệt (PB-04), kiểm tra hợp đồng phía Pháp chế (PB-05), và phê duyệt hợp đồng phía Ban Giám đốc (PB-06) theo đúng chuẩn `DESIGN.md`, `CONTEXT.md` và `ADR 0004`.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - PB-01 · Tạo khách hàng (Priority: P1)
**Sprint**: Sprint 1
Nhân viên Kinh doanh nhập thông tin khách hàng doanh nghiệp gồm Mã số thuế (MST), Tên công ty, Người đại diện, Thông tin liên hệ. Hệ thống kiểm tra hợp lệ và cảnh báo nếu trùng MST đã tồn tại trong hệ thống.
- **Acceptance Criteria**:
  1. Nhập đủ thông tin hợp lệ -> Bấm "Lưu khách hàng" -> Chuyển sang Xem chi tiết thành công kèm nút "+ Tạo hợp đồng".
  2. Bỏ trống thông tin bắt buộc -> Báo lỗi viền đỏ và banner lỗi.
  3. Trùng MST -> Cảnh báo trùng và vô hiệu hóa nút Lưu.

---

### User Story 2 - PB-02 · Lập hợp đồng (Priority: P1)
**Sprint**: Sprint 1
Nhân viên Kinh doanh tạo hợp đồng mới cho một khách hàng cụ thể, xác định giá trị, thời hạn hiệu lực và các điều khoản dịch vụ/thanh toán.
- **Acceptance Criteria**:
  1. Ngày bắt đầu sau ngày kết thúc -> Báo lỗi thời hạn không hợp lệ.
  2. Dữ liệu hợp lệ -> Bấm "Lưu nháp" -> Hợp đồng ở trạng thái `Nháp` và mở khóa nút "Gửi duyệt".

---

### User Story 3 - PB-03 · Popup gửi duyệt hợp đồng (Priority: P1)
**Sprint**: Sprint 1
Từ màn hình chi tiết hợp đồng Nháp, Nhân viên Kinh doanh bấm "Gửi duyệt". Một hộp thoại (Modal popup) xuất hiện tóm tắt thông tin hợp đồng và quy trình duyệt mẫu 2 bước (Pháp chế → Ban Giám đốc).
- **Acceptance Criteria**:
  1. Bấm "Gửi duyệt" -> Mở modal tóm tắt đầy đủ thông tin hợp đồng và lộ trình duyệt.
  2. Bấm "Xác nhận gửi" -> Hợp đồng chuyển sang `Chờ duyệt` (`PendingApproval`), đẩy vào kho `approvalStore` và hiển thị trên màn hình Inbox.

---

### User Story 4 - PB-04 · Danh sách hồ sơ chờ duyệt (Priority: P1)
**Sprint**: Sprint 1
Người duyệt truy cập `/ho-so-cho-duyet` để theo dõi và xử lý hồ sơ.
- **Phân quyền theo vai trò (FR-004 & PB-04)**:
  - Nhân viên Pháp chế: Mặc định lọc thấy các hồ sơ chờ Pháp chế kiểm tra (`pending_legal`, Bước 1).
  - Giám đốc: Mặc định lọc thấy các hồ sơ chờ Giám đốc duyệt (`pending_director`, Bước 2).
  - Nhân viên Kinh doanh: Chỉ thấy hồ sơ do mình tạo hoặc hồ sơ bị yêu cầu sửa đổi (`revision_requested`).
  - Hỗ trợ chuyển đổi giữa chế độ xem *"Việc giao cho tôi (PB-04)"* và *"Toàn bộ hồ sơ"*.
  - Người đã Gửi duyệt không thuộc danh sách Người duyệt của Lượt duyệt, nên không thấy và không xử lý được hồ sơ do chính mình gửi. Nếu danh sách Người duyệt của bất kỳ bước nào rỗng thì không cho Gửi duyệt (ADR 0006).
  - Chỉ Người phụ trách (người tạo hồ sơ) được mở form sửa và Gửi duyệt lại hồ sơ bị Yêu cầu sửa; vai trò khác chỉ xem và không sửa được nội dung (CONTEXT.md).
- **Quy chuẩn giao diện**:
  - Condensed Metric Strip với các chỉ số tổng hồ sơ, chờ Pháp chế, chờ Giám đốc, đã duyệt.
  - Font size tối thiểu 12px (`text-xs`), không dùng cỡ chữ dưới 12px.
  - Badge trạng thái nhận đúng props `status` và `text`.

---

### User Story 5 - PB-05 · Pháp chế kiểm tra hợp đồng (Priority: P1)
**Sprint**: Sprint 1
Nhân viên Pháp chế thẩm định các điều khoản và tệp đính kèm theo đúng hợp đồng được chọn (render chi tiết theo từng hồ sơ).
- **Hành động**:
  1. **Đồng ý**: Hoàn thành Bước 1, chuyển hồ sơ sang Bước 2 "Chờ Giám đốc duyệt".
  2. **Yêu cầu sửa**: Bắt buộc nhập lý do (tối thiểu 10 ký tự), chuyển trạng thái `Yêu cầu sửa` (`revision_requested`) và trả về cho Kinh doanh.
  3. **Từ chối**: Bắt buộc nhập lý do, kết thúc hồ sơ ở trạng thái Từ chối vĩnh viễn (ADR 0004).
- **Ràng buộc vai trò**: Nếu tài khoản không thuộc vai trò Pháp chế (ví dụ đang đóng vai Kinh doanh), hệ thống khóa nút thao tác và hiển thị cảnh báo phân quyền.

---

### User Story 6 - PB-06 · Ban Giám đốc phê duyệt hợp đồng (Priority: P1)
**Sprint**: Sprint 1
Giám đốc xem xét hồ sơ đã qua Bước 1 để ra quyết định cuối cùng.
- **Hành động**:
  1. **Phê duyệt**: Chuyển trạng thái sang `Đã duyệt` (`approved`), hoàn tất quy trình.
  2. **Yêu cầu sửa** / **Từ chối**: Bắt buộc lý do tối thiểu 10 ký tự, thực hiện theo đúng quy chế APR-03 và ADR 0004.
- **Dữ liệu mock state dùng chung**: Toàn bộ kết quả duyệt được lưu trữ bền vững trong `approvalStore` (localStorage), khi chuyển trang hoặc reload không bị mất kết quả.
