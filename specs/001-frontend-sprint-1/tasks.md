---
description: "Danh sách công việc triển khai giao diện Sprint 1 (TASK-05)"
---

# Tasks: Giao diện Frontend Sprint 1 (PB-01 → PB-06)

**Input**: Design documents from `/specs/001-frontend-sprint-1/`

**Prerequisites**: spec.md, plan.md

**Tests**: Kiểm thử trực quan thông qua các kịch bản mẫu (Test Preset Toolbar) tích hợp trực tiếp trên từng màn hình, kiểm thử luồng end-to-end từ Kinh doanh → Pháp chế → Ban Giám đốc.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel
- **[Story]**: User story tương ứng (US1..US6)

## Mapping sang GitHub Issues

| Issue | Tasks | PB |
|-------|-------|----|
| [#13 [TASK-05]] | [T001–T008] | [PB-01 → PB-06] |

---

## Phase 1: Setup & UI Component Primitives

**Purpose**: Chuẩn bị các UI components phụ trợ cần thiết cho modal và các trường thông tin.

- [x] T001 [P] Tạo component Modal popup cơ sở (`frontend/src/components/ui/Modal.jsx`) hỗ trợ đóng mở, tiêu đề, backdrop và nút thao tác theo `DESIGN.md`.
- [x] T002 [P] Bổ sung dữ liệu mẫu hồ sơ phê duyệt, các bước duyệt vào `frontend/src/data/mockData.js`.

---

## Phase 2: User Story 3 - PB-03 · Popup gửi duyệt hợp đồng 🎯

**Goal**: Hiển thị modal popup tóm tắt hồ sơ khi nhân viên Kinh doanh bấm "Gửi duyệt" tại trang Hợp đồng.

- [x] T003 [US3] Xây dựng component `SubmitApprovalModal.jsx` (`frontend/src/components/approval/SubmitApprovalModal.jsx`) hiển thị tóm tắt thông tin hợp đồng, người phụ trách, và lộ trình duyệt mẫu (Bước 1: Pháp chế, Bước 2: Ban Giám đốc).
- [x] T004 [US3] Tích hợp `SubmitApprovalModal` vào `frontend/src/pages/ContractPage.jsx`: khi bấm "Gửi duyệt" sẽ mở popup, khi bấm "Xác nhận gửi" sẽ cập nhật trạng thái hợp đồng thành `Chờ duyệt` (`PendingApproval`).

---

## Phase 3: User Story 4 - PB-04 · Danh sách hồ sơ chờ duyệt 🎯

**Goal**: Màn hình danh sách các hồ sơ đang trong quy trình chờ xử lý dành cho Người duyệt (Pháp chế, Ban Giám đốc).

- [x] T005 [US4] Xây dựng trang `ApprovalInboxPage.jsx` (`frontend/src/pages/ApprovalInboxPage.jsx`) gồm: thanh lọc trạng thái (Tất cả, Bước 1 Pháp chế, Bước 2 Ban Giám đốc, Đã duyệt), bảng dữ liệu `DataGrid` chuẩn `DESIGN.md` (Mã HĐ, Tên hợp đồng, Khách hàng, Giá trị, Người phụ trách, Ngày gửi, Trạng thái/Bước) và nút thao tác "Kiểm tra / Duyệt".

---

## Phase 4: User Story 5 & 6 - PB-05 & PB-06 · Kiểm tra & Phê duyệt hợp đồng 🎯

**Goal**: Màn hình chi tiết xem hồ sơ và thực hiện các hành động phê duyệt tùy theo vai trò Người duyệt.

- [x] T006 [US5, US6] Xây dựng component `ReasonModal.jsx` (`frontend/src/components/approval/ReasonModal.jsx`) dùng chung cho hành động "Yêu cầu sửa" và "Từ chối", bắt buộc nhập lý do (tối thiểu 10 ký tự mới kích hoạt nút Xác nhận).
- [x] T007 [US5, US6] Xây dựng trang `ApprovalReviewPage.jsx` (`frontend/src/pages/ApprovalReviewPage.jsx`):
  - Hiển thị đầy đủ thông tin hợp đồng, giá trị tiền tệ tabular-nums, điều khoản dịch vụ/thanh toán, tệp đính kèm mô phỏng.
  - Hiển thị timeline tiến trình phê duyệt (Bước 1: Pháp chế → Bước 2: Ban Giám đốc).
  - Thanh công cụ hành động thông minh:
    - Nếu là Pháp chế: Hiện các nút **Đồng ý** (chuyển BGĐ), **Yêu cầu sửa** (mở ReasonModal), **Từ chối** (mở ReasonModal).
    - Nếu là Ban Giám đốc: Hiện các nút **Phê duyệt** (chuyển Đã duyệt), **Yêu cầu sửa**, **Từ chối**.
  - Có thanh kịch bản test nhanh (Preset toolbar) để demo mọi nhánh rẽ nghiệp vụ.

---

## Phase 5: Routing & Tích hợp Sidebar

**Goal**: Đưa các trang mới vào hệ thống điều hướng `routes.jsx` mà không phá vỡ kiến trúc chung.

- [x] T008 Đăng ký route `/ho-so-cho-duyet` và `/ho-so-cho-duyet/:id` trong `frontend/src/routes.jsx` dưới mục section "Phê duyệt" với icon `CheckSquare` / `ClipboardCheck`.
