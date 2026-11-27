# Duy trì yêu cầu trên GitHub Issues, thuật ngữ trong CONTEXT và quyết định trong ADR

Ngày chốt: 09/11/2026. Nhóm bỏ Spec Kit trong repo để giảm các bản mô tả yêu cầu và quy trình trùng nhau. Thông tin có giá trị trong bộ tài liệu cũ được chuyển về nguồn phù hợp trước khi xóa công cụ và các thư mục `specs/`, `.specify/`, `.agents/skills/speckit-*`.

## Nguồn chuẩn

- **Đề bài và GitHub Issues** giữ yêu cầu, mã business rule, phạm vi công việc và điều kiện nghiệm thu. Các issue `[US] PB-xx` là mức nghiệm thu tối thiểu, issue `[TASK-xx]` bổ sung phần việc cụ thể. Một tài liệu thiết kế không được tự giảm điều kiện nghiệm thu của PB. Nội dung đề bài được chép nguyên văn tại [docs/de-bai.md](../de-bai.md).
- **[docs/requirements-traceability.md](../requirements-traceability.md)** nối từng mã business rule, ràng buộc mục 5.5 và mục chức năng của đề bài với Use Case, PB, ADR hoặc thiết kế, task và test. Bảng chỉ dẫn tới các nguồn khác, không thay nguồn chuẩn của chúng.
- **[CONTEXT.md](../../CONTEXT.md)** giữ thuật ngữ, tên dùng trong code, trạng thái và quy tắc gắn với các khái niệm nghiệp vụ.
- **[ADRs](.)** giữ quyết định đã chốt cùng bối cảnh, lý do và các hệ quả cần nhớ. Khi thay đổi một quyết định, đề xuất ADR mới để người đọc truy được lý do.
- **[docs/deferred.md](../deferred.md)** giữ việc cố ý hoãn và câu hỏi chưa chốt.
- **[CONTRIBUTING.md](../../CONTRIBUTING.md)** giữ quy trình issue, Git, PR, kiểm thử và review. **[AGENTS.md](../../AGENTS.md)** hướng dẫn agent đọc đúng các nguồn trên.
- **[DESIGN.md](../../DESIGN.md)** giữ chuẩn giao diện. Use case và thiết kế chi tiết trong `docs/` được đọc khi issue dẫn tới chúng; các nội dung này phải thống nhất với nguồn yêu cầu và các quyết định đã chốt.

## Chuyển thông tin từ tài liệu cũ

Các quy tắc Hợp đồng và Danh sách hồ sơ chờ duyệt được giữ trong `CONTEXT.md`. Các quyết định về trạng thái, gửi lại và phạm vi Người duyệt tiếp tục theo ADR 0003–0006. Phạm vi bản giao diện mô phỏng của TASK-05 được ghi tại [ADR 0008](0008-pham-vi-giao-dien-mo-phong-task-05.md), tách rõ công việc giao diện với các task tích hợp backend.

Các quy ước chung trong hiến chương cũ tiếp tục nằm ở nguồn tương ứng: ranh giới module theo ADR 0001, schema và seed theo ADR 0002, quy trình và kiểm thử theo `CONTRIBUTING.md`. Công việc và trạng thái hoàn thành được theo dõi bằng issue và board.

## Considered Options

- Giữ song song spec, plan, tasks và issue: cùng một yêu cầu phải sửa ở nhiều nơi, dễ lệch phạm vi hoặc dùng nhầm bản mô phỏng làm quy tắc cho phần triển khai thật.
- Chuyển toàn bộ tài liệu vào `CONTEXT.md`: làm lẫn thuật ngữ với kế hoạch triển khai và tình trạng công việc. Nhóm duy trì mỗi loại thông tin tại nguồn chuẩn nêu trên.
