# Feature Specification: [TÊN MODULE]

**Module**: `[NNN-ten-module]`

**Backlog**: [PB-xx, PB-yy… thuộc module này]

**Sprint**: [Sprint đang nhắm, ví dụ Sprint 01]

**Created**: [DATE]

**Status**: Draft

**Input**: User description: "$ARGUMENTS"

<!--
  QUY ƯỚC CỦA NHÓM (xem .specify/memory/constitution.md):
  - Nội dung viết tiếng Việt. GIỮ NGUYÊN các tiêu đề mục tiếng Anh: các lệnh Spec Kit đọc theo tiêu đề.
  - Dùng đúng thuật ngữ trong CONTEXT.md; không dùng từ trong mục _Avoid_.
  - Không trái các ADR trong docs/adr/. Việc đã hoãn (docs/deferred.md) không đưa vào phạm vi.
  - Nguồn yêu cầu: đề bài QTKD_DATH.pdf (business rule mục 5), đặc tả use case, Product Backlog (PB-xx).
-->

## User Scenarios & Testing *(mandatory)*

<!--
  Mỗi user story = một mục PB-xx trong Product Backlog.
  - Tiêu đề: "PB-xx · <tên ngắn>".
  - Ưu tiên: PB "Cao" → P1, "Trung bình" → P2, "Thấp" → P3. Ghi sprint dự kiến của PB.
  - Điều kiện nghiệm thu của PB là acceptance scenario TỐI THIỂU; được chi tiết hơn, không được bớt.
  - Story của sprint sau vẫn có thể ghi ở đây, đánh dấu "(Sprint 0x — chưa làm)".
-->

### User Story 1 - PB-xx · [Tên ngắn] (Priority: P1)

**Sprint**: [Sprint 0x]

[Mô tả hành trình bằng lời thường, dùng thuật ngữ CONTEXT.md]

**Why this priority**: [Giá trị và lý do ưu tiên]

**Independent Test**: [Cách demo/kiểm thử story này độc lập]

**Acceptance Scenarios**:

1. **Given** [trạng thái ban đầu], **When** [hành động], **Then** [kết quả]
2. **Given** [trạng thái ban đầu], **When** [hành động], **Then** [kết quả]

---

### User Story 2 - PB-xx · [Tên ngắn] (Priority: P2)

**Sprint**: [Sprint 0x]

[Mô tả]

**Why this priority**: [Lý do]

**Independent Test**: [Cách kiểm thử]

**Acceptance Scenarios**:

1. **Given** [trạng thái ban đầu], **When** [hành động], **Then** [kết quả]

---

[Thêm user story nếu cần]

### Edge Cases

- [Điều gì xảy ra khi ...?]
- [Hệ thống xử lý thế nào khi ...?]

## Business Rules *(mandatory)*

<!--
  Liệt kê mọi business rule của đề bài mà module chạm tới, và ràng buộc kỹ thuật mục 5.5 liên quan.
  Mỗi rule PHẢI trỏ tới ít nhất một acceptance scenario ở trên (constitution, nguyên tắc III).
-->

| Mã | Nội dung (tóm tắt) | Story / Scenario đáp ứng |
|----|--------------------|--------------------------|
| [CTR-01] | [Chỉ sửa ở Nháp hoặc Yêu cầu sửa] | [US1 / scenario 2] |
| [5.5 Double submit] | [Gửi duyệt nhiều lần chỉ tạo một Lượt duyệt] | [US2 / scenario 1] |

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Hệ thống PHẢI [năng lực cụ thể]
- **FR-002**: [Người dùng/vai trò] PHẢI có thể [hành động]
- **FR-003**: Hệ thống PHẢI [ràng buộc dữ liệu]

*Đánh dấu chỗ chưa rõ (tối đa 3):*

- **FR-00x**: Hệ thống PHẢI [NEEDS CLARIFICATION: câu hỏi cụ thể]

### Key Entities *(include if feature involves data)*

<!-- Dùng tên thuật ngữ CONTEXT.md, kèm tên code trong ngoặc. Không ghi kiểu dữ liệu/cột. -->

- **[Thuật ngữ] (`CodeName`)**: [Là gì, thuộc tính chính, quan hệ]

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: [Kết quả đo được, không phụ thuộc công nghệ, ví dụ "Nhân viên Kinh doanh tạo xong một Hợp đồng Nháp trong dưới 3 phút"]
- **SC-002**: [Ví dụ "Bấm Gửi duyệt liên tiếp 5 lần chỉ tạo 1 Lượt duyệt"]

## Out of Scope

<!-- Việc thuộc module nhưng không làm trong sprint này; trỏ tới docs/deferred.md nếu đã ghi ở đó. -->

- [Việc hoãn] — [lý do / sprint dự kiến]

## Assumptions

- [Giả định về người dùng, phạm vi, dữ liệu, phụ thuộc module khác]
