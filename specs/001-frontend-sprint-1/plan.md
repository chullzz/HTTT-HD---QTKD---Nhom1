# Implementation Plan: Giao diện Frontend Sprint 1 (PB-01 → PB-06)

**Module**: `001-frontend-sprint-1` | **Date**: 2026-11-03 | **Spec**: [specs/001-frontend-sprint-1/spec.md](spec.md)

**Input**: Feature specification from `/specs/001-frontend-sprint-1/spec.md`

## Summary

Triển khai trọn bộ các màn hình giao diện người dùng phục vụ cho toàn bộ luồng Sprint 1 theo đúng yêu cầu của issue `TASK-05`:
1. Rà soát & hoàn thiện màn hình Tạo khách hàng (`CustomerPage.jsx` - PB-01) và Tạo hợp đồng (`ContractPage.jsx` - PB-02).
2. Xây dựng Popup gửi duyệt hợp đồng (`SubmitApprovalModal.jsx` - PB-03) có tóm tắt hồ sơ & bước duyệt.
3. Xây dựng trang Danh sách hồ sơ chờ duyệt (`ApprovalInboxPage.jsx` - PB-04) hỗ trợ lọc theo trạng thái/bước.
4. Xây dựng màn hình Xem chi tiết & Xử lý phê duyệt (`ApprovalReviewPage.jsx` - PB-05 & PB-06) tích hợp các nút Đồng ý / Phê duyệt, Yêu cầu sửa, Từ chối kèm hộp thoại bắt buộc nhập lý do (`ReasonModal.jsx`).
5. Cập nhật `routes.jsx` để đưa các trang mới vào Sidebar đúng theo phòng ban "Kinh doanh" và "Phê duyệt".

## Technical Context

**Language/Version**: JavaScript (ESModule), React 18, Vite 6, Tailwind CSS 3.4

**Primary Dependencies**: `lucide-react`, React Router (`react-router`)

**Storage**: Local state, Browser storage & Mock API service (`frontend/src/services/api.js`, `frontend/src/data/mockData.js`)

**Testing**: Kiểm thử thủ công theo kịch bản demo (Test Scenarios) và bộ preset kiểm thử tích hợp trên thanh công cụ của trang.

**Target Platform**: Web Desktop (chuẩn thiết kế 1440px theo `DESIGN.md`)

**Project Type**: React SPA (Single Page Application)

**Performance Goals**: Tải trang dưới 1 giây, phản hồi tương tác tức thì (< 100ms), không giật lag khi chuyển đổi vai trò hoặc mở modal.

**Constraints**:
- Tuân thủ nghiêm ngặt `DESIGN.md` (màu Deep Teal `#0F766E`, font Inter/Plus Jakarta Sans, cấu trúc 8px grid, phẳng tối giản).
- Đảm bảo các ràng buộc nghiệp vụ: Bắt buộc lý do khi từ chối/yêu cầu sửa, khóa nút gửi duyệt chống double submit (Mục 5.5).

**Scale/Scope**: Bao phủ trọn vẹn PB-01 đến PB-06 cho Sprint 1.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- [x] **I. Ngôn ngữ chung**: Dùng đúng `Khách hàng`, `Hợp đồng`, `Nháp`, `Chờ duyệt`, `Yêu cầu sửa`, `Từ chối`, `Đã duyệt`, `Lượt duyệt`, `Bước duyệt`, `Người duyệt`, `Đồng ý`, `Phê duyệt` theo `CONTEXT.md`.
- [x] **II. Quyết định đã chốt**: Tuân thủ ADR 0003 (gộp Submitted/Under Review vào PendingApproval), ADR 0004 (Từ chối kết thúc vĩnh viễn, Yêu cầu sửa chạy lại từ đầu).
- [x] **III. Business rule**: Đáp ứng CTR-01, CTR-02, CTR-03, APR-01..05.
- [x] **IV. Modular monolith**: Frontend component hóa rõ ràng: Layout, UI components dùng chung, và các Trang nghiệp vụ (`pages/`).
- [x] **V. Migrations**: Không ảnh hưởng backend database migration (task thuần Frontend).
- [x] **VI. MVP**: Chỉ triển khai các màn hình thuộc phạm vi Sprint 1 (PB-01 → PB-06).
- [x] **VII. Kiểm thử**: Gắn thanh kịch bản kiểm thử (Test Scenarios bar) trực quan trên đỉnh trang để reviewer kiểm tra ngay trên trình duyệt.

## Project Structure

### Documentation (this feature)

```text
specs/001-frontend-sprint-1/
├── spec.md              # Đặc tả yêu cầu giao diện Sprint 1
├── plan.md              # Kế hoạch kỹ thuật này
└── tasks.md             # Danh sách task triển khai chi tiết
```

### Source Code (repository root)

```text
frontend/
└── src/
    ├── components/
    │   ├── layout/          # AppLayout, Header, Sidebar, DevUserSwitcher
    │   ├── ui/              # Button, Card, Badge, InputField, AlertBanner, Modal
    │   └── approval/        # SubmitApprovalModal, ReasonModal (hộp thoại phê duyệt)
    ├── data/
    │   └── mockData.js      # Bổ sung danh sách hồ sơ mẫu chờ duyệt, lịch sử duyệt
    ├── pages/
    │   ├── CustomerPage.jsx       # PB-01 (đã có, rà soát)
    │   ├── ContractPage.jsx       # PB-02 & PB-03 (tích hợp Popup gửi duyệt)
    │   ├── ApprovalInboxPage.jsx  # PB-04 (Màn hình danh sách hồ sơ chờ duyệt)
    │   └── ApprovalReviewPage.jsx # PB-05 & PB-06 (Màn hình kiểm tra & phê duyệt)
    └── routes.jsx                 # Thêm route '/ho-so-cho-duyet' và liên kết phê duyệt
```

**Structure Decision**:
- Không sửa `App.jsx` hay `Sidebar.jsx`, chỉ khai báo các route mới trong `routes.jsx` theo đúng kiến trúc của nhóm.
- Tách các modal (`SubmitApprovalModal`, `ReasonModal`) thành component tái sử dụng để tránh phình to file trang.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| Không có vi phạm | N/A | N/A |
