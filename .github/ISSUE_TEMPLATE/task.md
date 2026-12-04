---
name: Task
about: Một việc cụ thể giao cho một người. Task code làm trong một branch và một PR; task tài liệu làm trên Drive.
title: "[TASK-xx] "
labels: ""
assignees: ""
---

## Công việc
<!-- 1–3 câu: làm gì, thuộc phần nào của hệ thống. Dùng thuật ngữ trong CONTEXT.md. -->

<!-- Tùy chọn, khi tạo từ Sprint Plan: chép cột "Vướng mắc / Ghi chú" -->
Ghi chú từ Sprint Backlog: 

## Thông tin
| Mã | Sprint | PB | Người thực hiện | Ước tính |
|---|---|---|---|---|
| TASK-xx | Sprint 0x | PB-xx |  | h |

## Nghiệm thu
<!--
  Task code: lấy từ điều kiện nghiệm thu của PB cha, chi tiết thêm nếu cần.
  Task tài liệu: sản phẩm bàn giao (link Drive/Figma, sơ đồ nào...).
  Trạng thái (To Do / In Progress...) KHÔNG ghi ở đây: chỉ dùng cột Status trên board.
-->
- [ ] 
- [ ] 

## Tài liệu
<!--
  Lấy UC và mã rule từ docs/requirements-traceability.md. Bỏ dòng không có.
  ADR chưa tồn tại thì ghi "đề xuất ADR mới", không ghi trước số.
-->
- Đặc tả: UC-xx (docs/suc/sucNN-NN.md)
- Sequence: docs/sequence-diagram/uc-xx-....md
- Rule: CTR-xx / PRC-xx / PAY-xx / APR-xx
- ADR: ADR 00xx
- Tài liệu có sẵn liên quan: dẫn đường dẫn nếu cần đọc
<!-- Demo theo sprint lưu docs/testing/sprint-<n>/; bộ E2E hiện tại lưu tests/e2e/. -->

Parent: PB-xx (#)
<!-- Task tài liệu áp dụng cho nhiều PB: thay dòng Parent bằng  Liên kết: PB-01 (#3), ... -->
<!--
  Sau khi tạo:
  - Gắn issue này làm sub-issue của [US] PB-xx (hoặc của task cha nếu là task con, ví dụ TASK-07.2 → TASK-07).
  - Phụ thuộc: đặt bằng Relationships → "Blocked by" ở khung bên phải. Không ghi số issue chặn trong nội dung này.
-->
