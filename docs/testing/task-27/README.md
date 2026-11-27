# Kiểm chứng giao diện TASK-27 — Phân quyền theo Vai trò

Ảnh chụp kiểm chứng của [TASK-27 (#89)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/89), thuộc PB-09, nghiệm thu qua PR #124. Kiểm tra trên backend .NET 10 và PostgreSQL 17 local với các tài khoản mẫu trong `IdentitySeed`. Thiết kế luồng xem [sequence UC-09 điều hướng theo quyền](../../sequence-diagram/uc-09-ui-rbac-navigation.md).

| Ảnh | Tài khoản | Nội dung kiểm chứng |
|---|---|---|
| [01-admin-role-editor.png](screenshots/01-admin-role-editor.png) | `admin` (Quản trị hệ thống) | Cấu hình Vai trò nhóm theo 6 Phòng ban |
| [02-admin-role-matrix.png](screenshots/02-admin-role-matrix.png) | `admin` | Ma trận Vai trò × Quyền của 6 Phòng ban |
| [03-sales-sidebar.png](screenshots/03-sales-sidebar.png) | `minhanh` (Nhân viên Kinh doanh) | Sidebar chỉ hiện khối Kinh doanh |
| [04-sales-403-guard.png](screenshots/04-sales-403-guard.png) | `minhanh` | Truy cập trực tiếp `/vai-tro-phan-quyen` bị chặn 403 |
| [05-legal-sidebar.png](screenshots/05-legal-sidebar.png) | `thitrang` (Nhân viên Pháp chế) | Sidebar chỉ hiện khối Phê duyệt |

Tài khoản `minhhoang` (Nhân viên Khai thác) được kiểm thêm, không chụp ảnh: không bị điều hướng nhầm sang route động `/hop-dong/:contractId`, menu không có Quyền bị ẩn và trang hiện thẻ chặn 403.
