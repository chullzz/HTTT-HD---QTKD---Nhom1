# EF Core migrations là nguồn chuẩn của schema, không viết SQL tay

Mỗi thành viên chạy một database riêng trên máy; nếu bảng được tạo bằng script SQL viết tay thì các máy sẽ lệch nhau. Schema được định nghĩa bằng entity C# và sinh ra file migration (commit vào git); `dotnet ef database update` đưa mọi máy về cùng trạng thái, dữ liệu mẫu nạp bằng seed. ERD trên drawio là bản thiết kế để thảo luận; khi ERD và migration khác nhau, migration là sự thật và ERD phải được cập nhật theo.

## Consequences

TASK-04 ("tạo bảng + data") chuyển nghĩa thành: chốt ERD, viết entity + migration, viết seed data.

## Quy ước schema và dữ liệu mẫu

Các quy ước đã dùng trong dự án được duy trì cùng nguồn chuẩn schema: khóa chính dùng UUID; bảng tên số nhiều; bảng và cột viết thường có gạch dưới (`users`, `department_id`). EF Core áp dụng `EFCore.NamingConventions` để thống nhất cách đặt tên. Mã nghiệp vụ do hệ thống sinh theo định nghĩa trong [CONTEXT.md](../../CONTEXT.md), tách khỏi khóa chính.

Dữ liệu mẫu được nạp bằng seed có thể chạy lại trên máy trống. Các quy ước này được chuyển từ hiến chương cũ khi dọn công cụ theo [ADR 0007](0007-nguon-yeu-cau-va-tai-lieu-du-an.md).
