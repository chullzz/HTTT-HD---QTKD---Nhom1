---

description: "Task list template for feature implementation (QTKD ABC Logistics)"
---

# Tasks: [TÊN MODULE]

**Input**: Design documents from `/specs/[NNN-ten-module]/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: BẮT BUỘC theo constitution (nguyên tắc III, VII): mỗi acceptance scenario và mỗi business rule của story trong sprint có ít nhất một test. Test nằm trong cùng task với code, không tách task "viết test sau".

**Organization**: Tasks are grouped by user story (= PB-xx) to enable independent implementation and testing of each story. Chỉ sinh task cho các story thuộc sprint đang nhắm; story của sprint sau để trống phase và ghi "(Sprint 0x — chưa làm)".

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions
- Mô tả task viết tiếng Việt, tên file/class/endpoint theo tên code trong `CONTEXT.md`

## Path Conventions

- Backend: `backend/src/<Api>/<Module>/`, test: `backend/tests/<Api>.Tests/<Module>/`
- Migration: `backend/src/<Api>/Migrations/` (sinh bằng `dotnet ef migrations add`, không viết tay)
- Frontend: `frontend/src/pages/`, `frontend/src/components/`, `frontend/src/services/`
- `<Api>` là tên project .NET chốt trong PR walking skeleton; dùng tên thật khi đã có

## Mapping sang GitHub Issues

<!--
  Mã T### chỉ là mã nội bộ của spec này. KHÔNG dùng /speckit-taskstoissues.
  Khi giao việc, nhóm gom một hoặc vài task T### thành một issue theo định dạng nhóm:
  tiêu đề "[TASK-xx] ...", body có "Parent: PB-xx" và danh sách T### mà issue thực hiện.
  Mỗi issue = một branch Task-<số issue>-... = một PR (CONTRIBUTING.md).
-->

| Issue | Tasks | PB |
|-------|-------|----|
| [#xx [TASK-xx]] | [T010–T014] | [PB-xx] |

<!--
  ============================================================================
  IMPORTANT: The tasks below are SAMPLE TASKS for illustration purposes only.

  The /speckit-tasks command MUST replace these with actual tasks based on:
  - User stories from spec.md (with their priorities P1, P2, P3...)
  - Feature requirements from plan.md
  - Entities from data-model.md
  - Endpoints from contracts/

  DO NOT keep these sample tasks in the generated tasks.md file.
  ============================================================================
-->

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Chuẩn bị riêng cho module (thư mục module, đăng ký module vào app). Khung chung của repo thuộc spec walking skeleton, không lặp lại ở đây.

- [ ] T001 Tạo thư mục module `backend/src/<Api>/[Module]/` và đăng ký endpoint của module

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Phần mà mọi story của module cần trước

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [ ] T002 Entity [Thuật ngữ] (`CodeName`) trong `backend/src/<Api>/[Module]/`
- [ ] T003 Migration cho các bảng của module (`dotnet ef migrations add [Ten]`)
- [ ] T004 [P] Seed data cho demo

**Checkpoint**: Foundation ready - user story implementation can now begin in parallel

---

## Phase 3: User Story 1 - PB-xx · [Tên] (Priority: P1) 🎯 MVP

**Goal**: [Story mang lại gì]

**Independent Test**: [Cách kiểm thử story độc lập]

### Implementation for User Story 1

- [ ] T005 [US1] Endpoint [hành động] + test cho scenario 1, 2 và rule [CTR-xx] trong `backend/tests/<Api>.Tests/[Module]/`
- [ ] T006 [P] [US1] Màn hình [tên] trong `frontend/src/pages/` gọi endpoint ở T005
- [ ] T007 [US1] Thông báo lỗi nghiệp vụ hiển thị đúng trên màn hình

**Checkpoint**: At this point, User Story 1 should be fully functional and testable independently

---

## Phase 4: User Story 2 - PB-xx · [Tên] (Priority: P2)

**Goal**: [Story mang lại gì]

**Independent Test**: [Cách kiểm thử]

### Implementation for User Story 2

- [ ] T008 [US2] [Endpoint + test]
- [ ] T009 [P] [US2] [Màn hình]

**Checkpoint**: At this point, User Stories 1 AND 2 should both work independently

---

[Add more user story phases as needed, following the same pattern]

---

## Phase N: Polish & Cross-Cutting Concerns

**Purpose**: Improvements that affect multiple user stories

- [ ] TXXX [P] Cập nhật `CONTEXT.md` / `docs/deferred.md` nếu phát sinh thuật ngữ hoặc việc hoãn
- [ ] TXXX Chạy kịch bản trong quickstart.md trên dữ liệu seed

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: Phụ thuộc spec walking skeleton đã merge
- **Foundational (Phase 2)**: Depends on Setup completion - BLOCKS all user stories
- **User Stories (Phase 3+)**: All depend on Foundational phase completion
- **Polish (Final Phase)**: Depends on all desired user stories being complete

### Cross-Module Dependencies

<!-- Ví dụ: story Gửi duyệt của module Hợp đồng cần module Phê duyệt. Ghi rõ để đặt "Blocked by" trên issue. -->

- [Story] cần [module/spec khác, task nào]

### Within Each User Story

- Entity/migration trước endpoint, endpoint trước màn hình
- Story complete before moving to next priority

---

## Implementation Strategy

1. Phase 1 + 2 → nền của module sẵn sàng
2. Từng story theo ưu tiên → kiểm thử độc lập → merge vào `main` (luôn demo được)
3. Story của sprint sau chỉ làm khi sprint đó bắt đầu

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- `/speckit-implement` chỉ chạy cho các task thuộc đúng một issue, trên branch của issue đó
- Avoid: vague tasks, same file conflicts, cross-story dependencies that break independence
