# **Extension cần cài đặt**

PlantUML, Mermaid Markdown Syntax Highlighting, Markdown Preview Mermaid Support

# Danh sách Sequence Diagram

Thư mục này chứa các sơ đồ trình tự (Mermaid Sequence Diagram) cho các Use Case của hệ thống Công ty ABC.

## Danh mục tài liệu

| Mã UC     | Tên Use Case          | File Sequence Diagram                                              | Actor chính                            |
| :-------- | :-------------------- | :----------------------------------------------------------------- | :------------------------------------- |
| **UC-01** | Tạo hồ sơ khách hàng  | [uc-01-create-customer.md](uc-01-create-customer.md)               | Nhân viên Kinh doanh                   |
| **UC-02** | Tạo hợp đồng          | [uc-02-create-contract.md](uc-02-create-contract.md)               | Nhân viên Kinh doanh                   |
| **UC-03** | Gửi hồ sơ trình duyệt | [uc-03-submit-document.md](uc-03-submit-document.md)               | Người phụ trách (Kinh doanh / Kế toán) |
| **UC-04** | Xem hồ sơ chờ xử lý   | [uc-04-view-pending-documents.md](uc-04-view-pending-documents.md) | Người duyệt (Pháp chế, BGĐ, Kế toán)   |
| **UC-05** | Kiểm tra hợp đồng     | [uc-05-review-contract.md](uc-05-review-contract.md)               | Nhân viên Pháp chế                     |
| **UC-06** | Phê duyệt hợp đồng    | [uc-06-approve-contract.md](uc-06-approve-contract.md)             | Ban Giám đốc                           |
| **UC-08** | Quản lý người dùng    | [uc-08-manage-users.md](uc-08-manage-users.md)                     | Quản trị hệ thống                      |
| **UC-09** | Quản lý vai trò và phân quyền | [uc-09-role-permissions.md](uc-09-role-permissions.md)     | Quản trị hệ thống                      |
| **UC-10** | Quản lý danh mục dịch vụ | [uc-10-manage-service-catalog.md](uc-10-manage-service-catalog.md) | Quản trị hệ thống                   |
| **UC-15** | Chỉnh sửa hợp đồng    | [uc-15-update-contract.md](uc-15-update-contract.md)               | Nhân viên Kinh doanh                   |
| **UC-24** | Đổi mật khẩu cá nhân  | [uc-24-change-password.md](uc-24-change-password.md)               | Người dùng nội bộ                      |

## Ràng buộc kỹ thuật chung áp dụng

- **Idempotency-Key**: Chống double submit ở các thao tác tạo mới và gửi duyệt (mục 5.5).
- **Optimistic Locking**: Sử dụng `RowVersion` / phiên bản bước để xử lý race condition và xung đột đồng thời (APR-02).
- **Transactional Outbox Pattern**: Đảm bảo tin cậy cho việc phát sinh thông báo qua `Notification Service` (APR-07).
- **Audit Logging**: Ghi vết mọi thao tác chuyển trạng thái và quyết định duyệt vào `AuditLogs`.
