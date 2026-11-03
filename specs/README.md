# Spec Kit — Thiết kế theo module

Thư mục này chứa đặc tả, kế hoạch và danh sách task cho từng module nghiệp vụ, được tạo bằng quy trình **Spec-Driven Development** của Spec Kit.

## Cấu trúc

Mỗi module nghiệp vụ có một thư mục con `NNN-<tên module>/` chứa:

| File | Tạo bằng | Mô tả |
|------|----------|-------|
| `spec.md` | `/speckit-specify` | Đặc tả yêu cầu: User Stories, Business Rules, Acceptance Scenarios |
| `plan.md` | `/speckit-plan` | Kế hoạch kỹ thuật: Data Model, API Contracts, Architecture |
| `tasks.md` | `/speckit-tasks` | Danh sách task có thứ tự phụ thuộc, mã `T###` |

## Quy trình tạo spec mới

```
/speckit-specify <mô tả module>     → spec.md
/speckit-plan                        → plan.md
/speckit-tasks                       → tasks.md
/speckit-implement                   → code (chạy trên branch của issue)
```

## Lưu ý quan trọng

- **Ngôn ngữ**: Nội dung viết tiếng Việt, **giữ nguyên** tiêu đề mục tiếng Anh của template (Spec Kit đọc theo tiêu đề đó).
- **User Story**: Mỗi story ghi mã PB-xx tương ứng. Điều kiện nghiệm thu PB là acceptance scenario tối thiểu.
- **Business Rules**: Liệt kê mã CTR-xx, PRC-xx, PAY-xx, APR-xx liên quan.
- **Mã task `T###`**: Là mã nội bộ spec, **không** dùng `/speckit-taskstoissues` (deprecated). Issue GitHub theo `[TASK-xx]`.
- **Thư mục ví dụ**: `specs/001-khach-hang/`, `specs/002-hop-dong/`, `specs/003-phe-duyet/`.

Xem thêm: [Constitution](.specify/memory/constitution.md) · [CONTEXT.md](../CONTEXT.md) · [ADRs](../docs/adr/)

