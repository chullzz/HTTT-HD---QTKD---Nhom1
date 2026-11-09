# Backend là một modular monolith, không tách microservice

Đề bài nhắc "Notification Service" và "E-Sign Service", nhưng nhóm 8 sinh viên mới với .NET không đủ sức vận hành nhiều service, nhiều database. Backend là **một** project ASP.NET Core Web API (.NET 10) và một project test, bên trong chia thư mục theo nghiệp vụ (`Customers/`, `Contracts/`, `Approvals/`, `Identity/`, sau này `Notifications/`, `Signing/`). Phần "service nhận event bất đồng bộ" của đề được đáp ứng bằng bảng outbox cùng một background worker trong cùng tiến trình, không phải service riêng.

Mỗi module quản lý phần ghi dữ liệu của mình. Khi cần thay đổi dữ liệu thuộc module khác, gọi qua interface công khai của module đó để giữ ranh giới nghiệp vụ và các kiểm tra tại cùng một nơi.

## Considered Options

- Clean Architecture 4 project (Domain/Application/Infrastructure/Api): một tính năng phải sửa 4 nơi, người mới dễ lạc, dễ conflict giữa 8 người.
- Microservices: đúng chữ của đề nhưng chi phí vận hành và debug quá lớn so với lợi ích trong phạm vi đồ án.
