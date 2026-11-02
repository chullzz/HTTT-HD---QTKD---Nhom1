# Implementation Plan: [TÊN MODULE]

**Module**: `[NNN-ten-module]` | **Date**: [DATE] | **Spec**: [link]

**Input**: Feature specification from `/specs/[NNN-ten-module]/spec.md`

**Note**: This template is filled in by the `/speckit-plan` command. Nội dung viết tiếng Việt, giữ nguyên tiêu đề mục tiếng Anh.

## Summary

[Tóm tắt yêu cầu chính của spec + hướng kỹ thuật]

## Technical Context

<!--
  Các dòng dưới đây đã được nhóm chốt (constitution + docs/adr). Chỉ sửa khi có ADR mới.
  Dòng nào còn mở thì giữ nhãn NEEDS CLARIFICATION.
-->

**Language/Version**: C# trên .NET 10 (backend); JavaScript, React + Vite (frontend)

**Primary Dependencies**: ASP.NET Core Web API, EF Core + Npgsql; React, Vite, Tailwind CSS

**Storage**: PostgreSQL; schema qua EF Core migrations (ADR 0002); tệp đính kèm lưu trên đĩa, DB giữ thông tin mô tả

**Testing**: [NEEDS CLARIFICATION: framework test backend, đề xuất xUnit — chốt trong PR walking skeleton]

**Target Platform**: Web; backend chạy local/dev trên Windows, CI trên GitHub Actions

**Project Type**: web-service + web-app (modular monolith, ADR 0001)

**Performance Goals**: Không có yêu cầu riêng ngoài đề bài; quy mô đồ án

**Constraints**: Ràng buộc kỹ thuật mục 5.5 của đề bài áp dụng cho module này: [liệt kê]

**Scale/Scope**: [Các PB của sprint đang nhắm]

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- [ ] **I. Ngôn ngữ chung**: Mọi thuật ngữ dùng trong plan có trong `CONTEXT.md` (hoặc được bổ sung trong cùng PR).
- [ ] **II. Quyết định đã chốt**: Không trái ADR nào trong `docs/adr/`; không kéo việc trong `docs/deferred.md` vào phạm vi.
- [ ] **III. Business rule**: Mỗi rule trong mục Business Rules của spec có cách đáp ứng trong plan và có test.
- [ ] **IV. Modular monolith**: Code nằm trong thư mục module của mình; không ghi trực tiếp vào bảng của module khác; phê duyệt không hard-code theo loại hồ sơ.
- [ ] **V. Migrations**: Thay đổi schema đi qua EF Core migration; có seed data cho demo.
- [ ] **VI. MVP**: Chỉ các PB của sprint đang nhắm; phần ngoài ghi vào `docs/deferred.md`.
- [ ] **VII. Kiểm thử**: Có test cho từng acceptance scenario của story trong sprint; CI build/test/format pass.

## Project Structure

### Documentation (this feature)

```text
specs/[NNN-ten-module]/
├── spec.md              # /speckit-specify
├── plan.md              # This file (/speckit-plan command output)
├── research.md          # Phase 0 output (/speckit-plan command)
├── data-model.md        # Phase 1 output (/speckit-plan command)
├── quickstart.md        # Phase 1 output (/speckit-plan command)
├── contracts/           # Phase 1 output: endpoint HTTP của module (/speckit-plan command)
└── tasks.md             # Phase 2 output (/speckit-tasks command - NOT created by /speckit-plan)
```

### Source Code (repository root)

<!--
  Cấu trúc chung của repo (ADR 0001). Tên project .NET cụ thể chốt trong PR walking skeleton;
  khi đã có, thay <Api> và <Api>.Tests bằng tên thật. Chỉ liệt kê các thư mục module này đụng tới.
-->

```text
backend/
├── src/<Api>/
│   ├── [Module]/            # ví dụ Customers/, Contracts/, Approvals/, Identity/
│   │   ├── (entity, endpoint, xử lý nghiệp vụ của module)
│   └── Shared/              # phần dùng chung: DbContext, người dùng hiện tại, lỗi chung
│   └── Migrations/
└── tests/<Api>.Tests/
    └── [Module]/

frontend/
└── src/
    ├── pages/
    ├── components/
    └── services/            # gọi API backend
```

**Structure Decision**: [Ghi các thư mục thật module này dùng]

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| [ví dụ: thêm project thứ 3] | [nhu cầu hiện tại] | [vì sao cách đơn giản hơn không đủ] |
