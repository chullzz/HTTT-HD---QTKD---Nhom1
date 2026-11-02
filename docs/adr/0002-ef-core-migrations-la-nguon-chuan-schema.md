# EF Core migrations là nguồn chuẩn của schema, không viết SQL tay

Mỗi thành viên chạy một database riêng trên máy; nếu bảng được tạo bằng script SQL viết tay thì các máy sẽ lệch nhau. Schema được định nghĩa bằng entity C# và sinh ra file migration (commit vào git); `dotnet ef database update` đưa mọi máy về cùng trạng thái, dữ liệu mẫu nạp bằng seed. ERD trên drawio là bản thiết kế để thảo luận; khi ERD và migration khác nhau, migration là sự thật và ERD phải được cập nhật theo.

## Consequences

TASK-04 ("tạo bảng + data") chuyển nghĩa thành: chốt ERD, viết entity + migration, viết seed data.
