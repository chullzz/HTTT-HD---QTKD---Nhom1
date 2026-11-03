# Feature Specification: Giao diện Frontend Sprint 1 (PB-01 → PB-06)

**Module**: `001-frontend-sprint-1`

**Backlog**: PB-01, PB-02, PB-03, PB-04, PB-05, PB-06

**Sprint**: Sprint 1

**Created**: 2026-11-03

**Status**: Ready for Implementation

**Input**: User description: "Thiết kế giao diện Frontend cho màn hình Sprint 1: tạo khách hàng, tạo hợp đồng, danh sách hồ sơ chờ duyệt, kiểm tra hợp đồng (Pháp chế), phê duyệt hợp đồng (Ban Giám đốc), popup gửi duyệt theo DESIGN.md."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - PB-01 · Tạo khách hàng (Priority: P1)

**Sprint**: Sprint 1

Nhân viên Kinh doanh nhập thông tin khách hàng doanh nghiệp gồm Mã số thuế (MST), Tên công ty, Người đại diện, Thông tin liên hệ. Hệ thống kiểm tra hợp lệ và cảnh báo nếu trùng MST đã tồn tại trong hệ thống.

**Why this priority**: Cần có khách hàng trong hệ thống trước khi có thể lập hợp đồng dịch vụ.

**Independent Test**: Mở màn hình `/khach-hang`, bấm các kịch bản kiểm thử: form hợp lệ, form thiếu thông tin bắt buộc, và kịch bản trùng MST `0314582796`.

**Acceptance Scenarios**:
1. **Given** Nhân viên Kinh doanh ở trang `/khach-hang`, **When** nhập đầy đủ thông tin hợp lệ và bấm "Lưu khách hàng", **Then** hệ thống chuyển sang chế độ Xem chi tiết với AlertBanner thành công và hiện nút "+ Tạo hợp đồng".
2. **Given** Nhân viên Kinh doanh bỏ trống các trường bắt buộc (Tên công ty, MST, SĐT, Email), **When** bấm "Lưu khách hàng", **Then** hiển thị banner đỏ và viền đỏ các ô lỗi.
3. **Given** Khách hàng có MST `0314582796` đã tồn tại, **When** nhập MST này, **Then** hiển thị cảnh báo trùng kèm thông tin hồ sơ cũ và vô hiệu hóa nút Lưu.

---

### User Story 2 - PB-02 · Lập hợp đồng (Priority: P1)

**Sprint**: Sprint 1

Nhân viên Kinh doanh tạo hợp đồng mới cho một khách hàng cụ thể, xác định giá trị, thời hạn hiệu lực (Ngày bắt đầu, Ngày kết thúc) và các điều khoản dịch vụ/thanh toán.

**Why this priority**: Hợp đồng là đối tượng nghiệp vụ cốt lõi xuyên suốt luồng phê duyệt Sprint 1.

**Independent Test**: Mở trang `/hop-dong`, chọn khách hàng qua ô tìm kiếm, nhập thời hạn hợp lệ hoặc kịch bản lỗi ngày kết thúc trước ngày bắt đầu.

**Acceptance Scenarios**:
1. **Given** form lập hợp đồng với khách hàng đã chọn, **When** nhập ngày bắt đầu sau ngày kết thúc (`01/11/2027` > `31/10/2027`), **Then** hệ thống báo lỗi viền đỏ và hiển thị banner cảnh báo thời hạn không hợp lệ.
2. **Given** dữ liệu hợp đồng hợp lệ, **When** bấm "Lưu nháp", **Then** chuyển sang chế độ Xem hợp đồng Nháp với huy hiệu `Nháp` và kích hoạt nút "Gửi duyệt".

---

### User Story 3 - PB-03 · Popup gửi duyệt hợp đồng (Priority: P1)

**Sprint**: Sprint 1

Từ màn hình chi tiết hợp đồng Nháp, Nhân viên Kinh doanh bấm "Gửi duyệt". Một hộp thoại (Modal popup) xuất hiện tóm tắt thông tin hợp đồng và quy trình duyệt mẫu (Pháp chế → Ban Giám đốc) để người dùng xác nhận gửi trình duyệt.

**Why this priority**: Tránh thao tác nhầm lẫn và giúp người phụ trách rà soát trước khi chuyển trạng thái sang `Chờ duyệt`.

**Independent Test**: Tại trang hợp đồng ở trạng thái Nháp, bấm "Gửi duyệt" → Popup mở ra → Bấm "Xác nhận gửi" → Hợp đồng đổi sang `Chờ duyệt` (`PendingApproval`).

**Acceptance Scenarios**:
1. **Given** Hợp đồng ở trạng thái Nháp, **When** bấm "Gửi duyệt", **Then** hiển thị modal popup tóm tắt: Mã HĐ, Tên HĐ, Khách hàng, Giá trị, Quy trình phê duyệt (Bước 1: Pháp chế, Bước 2: Ban Giám đốc).
2. **Given** Popup gửi duyệt đang mở, **When** bấm "Hủy", **Then** popup đóng lại và trạng thái Hợp đồng vẫn giữ nguyên là `Nháp`.
3. **Given** Popup gửi duyệt đang mở, **When** bấm "Xác nhận gửi", **Then** popup đóng lại, Hợp đồng chuyển sang trạng thái `Chờ duyệt` (`PendingApproval`), khóa nút "Gửi duyệt" và thông báo chuyển hồ sơ sang bộ phận Pháp chế.

---

### User Story 4 - PB-04 · Danh sách hồ sơ chờ duyệt (Priority: P1)

**Sprint**: Sprint 1

Người duyệt (Nhân viên Pháp chế hoặc Giám đốc) vào trang danh sách hồ sơ chờ duyệt để theo dõi các hồ sơ hợp đồng đang chờ mình xử lý, có thể lọc theo bước duyệt và tìm kiếm theo mã HĐ hoặc khách hàng.

**Why this priority**: Cung cấp giao diện làm việc tập trung (Inbox) cho các cấp phê duyệt.

**Independent Test**: Điều hướng tới `/ho-so-cho-duyet`, chuyển đổi vai trò người duyệt (Pháp chế / Ban Giám đốc) để thấy danh sách hồ sơ tương ứng.

**Acceptance Scenarios**:
1. **Given** Người dùng là Nhân viên Pháp chế, **When** vào trang `/ho-so-cho-duyet`, **Then** hiển thị các hợp đồng đang ở Bước 1 (Chờ Pháp chế kiểm tra) với trạng thái `Chờ duyệt`.
2. **Given** Người dùng là Giám đốc, **When** vào trang `/ho-so-cho-duyet`, **Then** hiển thị các hợp đồng đã qua Pháp chế và đang ở Bước 2 (Chờ Giám đốc phê duyệt).
3. **Given** Danh sách hồ sơ chờ duyệt, **When** bấm vào nút "Xem & Xử lý", **Then** hệ thống điều hướng vào màn hình kiểm tra/phê duyệt chi tiết của hồ sơ đó.

---

### User Story 5 - PB-05 · Pháp chế kiểm tra hợp đồng (Priority: P1)

**Sprint**: Sprint 1

Nhân viên Pháp chế xem chi tiết các điều khoản và tệp đính kèm của hợp đồng. Pháp chế có thể chọn 1 trong 3 hành động: **Đồng ý** (chuyển tiếp Ban Giám đốc), **Yêu cầu sửa** (bắt buộc nhập lý do, trả về Kinh doanh), hoặc **Từ chối** (bắt buộc nhập lý do, kết thúc vĩnh viễn).

**Why this priority**: Là chốt chặn pháp lý bắt buộc trước khi trình Ban Giám đốc (PB-05).

**Independent Test**: Vào màn hình kiểm tra hồ sơ với vai trò Pháp chế, thử bấm Đồng ý, Yêu cầu sửa (có modal nhập lý do), Từ chối (có modal nhập lý do).

**Acceptance Scenarios**:
1. **Given** Hợp đồng chờ Pháp chế, **When** bấm "Đồng ý", **Then** bước duyệt 1 hoàn thành, hồ sơ chuyển sang bước 2 "Chờ Ban Giám đốc phê duyệt".
2. **Given** Hợp đồng chờ Pháp chế, **When** chọn "Yêu cầu sửa" nhưng chưa nhập lý do, **Then** hệ thống chặn xác nhận và cảnh báo bắt buộc nhập lý do yêu cầu sửa.
3. **Given** Hợp đồng chờ Pháp chế, **When** nhập lý do và xác nhận "Yêu cầu sửa", **Then** Lượt duyệt kết thúc, Hợp đồng chuyển về trạng thái `Yêu cầu sửa` (`RevisionRequested`) và trả về cho Nhân viên Kinh doanh.
4. **Given** Hợp đồng chờ Pháp chế, **When** nhập lý do và xác nhận "Từ chối", **Then** Hợp đồng chuyển sang trạng thái `Từ chối` (`Rejected`) và đóng hồ sơ vĩnh viễn.

---

### User Story 6 - PB-06 · Ban Giám đốc phê duyệt hợp đồng (Priority: P1)

**Sprint**: Sprint 1

Giám đốc xem chi tiết hợp đồng và ý kiến phê duyệt của Pháp chế ở bước trước. Giám đốc có 3 lựa chọn: **Phê duyệt** (hợp đồng chuyển sang `Đã duyệt` - `Approved`), **Yêu cầu sửa** (nhập lý do), hoặc **Từ chối** (nhập lý do).

**Why this priority**: Bước hoàn tất quy trình phê duyệt nội bộ của Sprint 1 (MVP đạt mốc Đã duyệt).

**Independent Test**: Vào màn hình duyệt với vai trò Giám đốc, bấm "Phê duyệt" → Hợp đồng đạt trạng thái `Đã duyệt` (`Approved`).

**Acceptance Scenarios**:
1. **Given** Hợp đồng đang ở bước Ban Giám đốc, **When** bấm "Phê duyệt", **Then** Hợp đồng chuyển sang trạng thái `Đã duyệt` (`Approved`), hiển thị huy hiệu xanh lá thành công và hoàn tất toàn bộ quy trình phê duyệt Sprint 1.
2. **Given** Hợp đồng ở bước Ban Giám đốc, **When** chọn "Yêu cầu sửa" kèm lý do, **Then** hồ sơ trả về cho Người phụ trách để chỉnh sửa và Lượt duyệt sau sẽ phải chạy lại từ đầu.
3. **Given** Hợp đồng ở bước Ban Giám đốc, **When** chọn "Từ chối" kèm lý do, **Then** hồ sơ dừng lại vĩnh viễn ở trạng thái `Từ chối` (`Rejected`).

---

### Edge Cases
- Người dùng bấm "Gửi duyệt" liên tục: Giao diện khóa ngay nút bấm và hiển thị spinner để ngăn chặn submit nhiều lần.
- Người duyệt không nhập lý do khi Từ chối hoặc Yêu cầu sửa: Nút xác nhận trong modal bị disable cho đến khi ô lý do có ít nhất 10 ký tự.
- Đổi người dùng đóng vai trên DevUserSwitcher: Giao diện cập nhật quyền hạn và nút hành động tương ứng với vai trò mới mà không bị crash.

## Business Rules *(mandatory)*

| Mã | Nội dung (tóm tắt) | Story / Scenario đáp ứng |
|----|--------------------|--------------------------|
| [CTR-01] | Chỉ cho phép chỉnh sửa nội dung hợp đồng ở trạng thái `Nháp` hoặc `Yêu cầu sửa`. | US2 / Scenario 2; US5 / Scenario 3 |
| [CTR-02] | Hợp đồng bắt buộc có khách hàng, ngày bắt đầu <= ngày kết thúc, giá trị và điều khoản. | US2 / Scenario 1 |
| [CTR-03] | Khách hàng định danh duy nhất bằng MST; không cho phép lưu trùng MST. | US1 / Scenario 3 |
| [APR-01] | Gửi duyệt tạo đúng 1 Lượt duyệt, khóa nút gửi chống double submit (Ràng buộc 5.5). | US3 / Scenario 1, 3 |
| [APR-02] | Người duyệt một bước không bao gồm người đã lập và gửi duyệt (Ràng buộc 5.5). | US4 / Scenario 1, 2 |
| [APR-03] | Hành động "Yêu cầu sửa" và "Từ chối" bắt buộc phải nhập lý do giải trình. | US5 / Scenario 2; US6 / Scenario 2, 3 |
| [APR-04] | Từ chối kết thúc vĩnh viễn hồ sơ (ADR 0004); Yêu cầu sửa trả về Người phụ trách. | US5 / Scenario 3, 4; US6 / Scenario 2, 3 |
| [APR-05] | Phê duyệt ở bước cuối cùng đưa hợp đồng sang trạng thái `Đã duyệt` (`Approved`). | US6 / Scenario 1 |

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Hệ thống PHẢI có thanh điều hướng (Sidebar) hiển thị các mục theo phòng ban: Kinh doanh (`/khach-hang`, `/hop-dong`) và Phê duyệt (`/ho-so-cho-duyet`).
- **FR-002**: Trang Hợp đồng PHẢI có Popup gửi duyệt tóm tắt thông tin hồ sơ và bước duyệt tiếp theo trước khi chuyển trạng thái sang `PendingApproval`.
- **FR-003**: Trang Danh sách hồ sơ chờ duyệt PHẢI hiển thị bảng các hợp đồng kèm mã HĐ, tên HĐ, đối tác khách hàng, người phụ trách, giá trị và bước duyệt hiện tại.
- **FR-004**: Màn hình xem chi tiết duyệt PHẢI phân biệt giao diện theo vai trò người đang đóng vai (Pháp chế hoặc Giám đốc).
- **FR-005**: Màn hình duyệt PHẢI có Modal yêu cầu nhập lý do bắt buộc khi chọn hành động `Yêu cầu sửa` hoặc `Từ chối`.
- **FR-006**: Toàn bộ giao diện PHẢI tuân thủ `DESIGN.md`: màu Deep Teal `#0F766E`, font chữ Inter/Plus Jakarta Sans, lưới 8px, các Badge trạng thái chuẩn màu.

### Key Entities

- **Khách hàng (`Customer`)**: Doanh nghiệp đối tác, định danh bằng MST, mã `KH-YYYY-NNNN`.
- **Hợp đồng (`Contract`)**: Hồ sơ hợp đồng kinh doanh, mã `HD-YYYY-NNNN`, trạng thái (Draft, PendingApproval, RevisionRequested, Rejected, Approved).
- **Hồ sơ (`Document`)**: Khái niệm chung cho đối tượng cần phê duyệt.
- **Lượt duyệt (`ApprovalInstance`)**: Một chu trình phê duyệt từ lúc gửi đến khi hoàn tất hoặc dừng lại.
- **Người duyệt (`Approver`)**: Thành viên giữ vai trò duyệt ở bước hiện tại (Nhân viên Pháp chế, Giám đốc).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Người dùng có thể thao tác thông suốt luồng demo Sprint 1: Tạo KH → Lập HĐ → Popup Gửi duyệt → Danh sách chờ duyệt → Pháp chế kiểm tra → Ban Giám đốc phê duyệt → Hợp đồng đạt `Đã duyệt`.
- **SC-002**: 100% các màn hình được giao trong TASK-05 hiển thị đầy đủ, không phát sinh lỗi console React và đạt chuẩn thiết kế `DESIGN.md`.
- **SC-003**: Thao tác Từ chối hoặc Yêu cầu sửa luôn bị chặn nếu ô lý do để trống.

## Out of Scope

- Chuyển trạng thái từ `Đã duyệt` sang `Hiệu lực` (CTR-05) và ký điện tử (hoãn sang Sprint 2+ theo `docs/deferred.md`).
- Màn hình cấu hình quy trình động (PB-14/15/16 - Sprint 1 cấu hình cứng luồng Pháp chế → Ban Giám đốc).
- Tải lên tệp đính kèm thật lên máy chủ (Sprint 1 hiển thị mô phỏng danh sách tệp đính kèm).

## Assumptions

- Môi trường chạy demo sử dụng đăng nhập giả (DevUserSwitcher) để đổi nhanh giữa Nhân viên Kinh doanh, Pháp chế và Giám đốc.
- Dữ liệu được quản lý ở frontend state hoặc mock data thông qua api.js cho mục đích demo giao diện TASK-05.
