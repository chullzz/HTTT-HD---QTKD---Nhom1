# AGENTS.md

Đồ án "Quản trị kinh doanh — Công ty ABC (logistics)": backend .NET 10 Web API + PostgreSQL, frontend React + Vite. Nhóm 8 sinh viên; mỗi người tự chọn AI agent.

Trả lời người dùng bằng tiếng Việt. Code, commit message, tiêu đề PR và tên branch viết tiếng Anh.

## Đọc trước khi làm

- **Thuật ngữ**: trước khi đặt tên class, bảng, endpoint, nhãn giao diện hay viết tài liệu nghiệp vụ, đọc [CONTEXT.md](CONTEXT.md) và dùng đúng tên ở đó. Khái niệm mới thì bổ sung vào CONTEXT.md trong cùng PR.
- **Quyết định đã chốt**: trước khi chọn hướng thiết kế hay kiến trúc, đọc [docs/adr/](docs/adr/). ADR là ràng buộc; muốn làm khác thì đề xuất một ADR mới.
- **Phạm vi**: trước khi thêm tính năng hay chi tiết ngoài issue đang làm, đọc [docs/deferred.md](docs/deferred.md). Việc nằm ở đó là cố ý hoãn; ghi thêm vào đó thay vì làm luôn.
- **Git và PR**: trước khi tạo branch, commit hay mở PR, đọc [CONTRIBUTING.md](CONTRIBUTING.md). Commit và PR đứng tên thành viên, message chỉ mô tả thay đổi, không có dòng đồng tác giả AI hay "Generated with".
- **Thiết kế module (tùy chọn)**: `specs/<NNN-module>/` chứa spec, plan, tasks của từng module. Khi làm một issue có dòng `Spec:`, đọc spec và các task `T###` được nêu. Khi chạy lệnh `/speckit-*`, hiến chương là [.specify/memory/constitution.md](.specify/memory/constitution.md).

## Nguồn yêu cầu

Yêu cầu nghiệp vụ đến từ đề bài (business rule mã CTR-xx, PRC-xx, PAY-xx, APR-xx và ràng buộc kỹ thuật mục 5.5) và Product Backlog trên GitHub Issues (`[US] PB-xx`, task `[TASK-xx]`). Điều kiện nghiệm thu của PB là mức tối thiểu phải đạt.
