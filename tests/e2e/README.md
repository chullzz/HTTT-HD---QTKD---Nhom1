# E2E Sprint 1 (Playwright)

**Hiện không chạy được trên `main`.** Các spec trong `specs/` đăng nhập bằng header `X-Dev-User` và ô "Đang đóng vai", là cơ chế đăng nhập giả đã bỏ từ TASK-24. Backend nay chỉ nhận JWT qua `POST /api/v1/auth/login`, nên mọi spec sẽ lỗi ở bước đăng nhập.

Bộ này được giữ làm bằng chứng cho lần nghiệm thu Sprint 1. Hướng dẫn chạy và kết quả gốc nằm ở [docs/testing/sprint-1/](../../docs/testing/sprint-1/README.md). Muốn dùng lại thì chuyển các spec sang đăng nhập JWT trước (việc hoãn ghi trong `docs/deferred.md`, mục Đăng nhập).
