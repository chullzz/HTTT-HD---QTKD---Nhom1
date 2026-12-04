# Kiểm thử E2E (Playwright)

## Sprint 2

Chạy riêng `npm test -- sprint-two.spec.mjs` sau khi khởi động ứng dụng và nạp dữ liệu thử theo [hướng dẫn TASK-43](../../docs/testing/sprint-2/README.md#chạy-e2e-trước-sprint-review). Bài kiểm thử dùng phiên đăng nhập JWT hiện tại.

Luồng hiện tại kiểm tra thêm cảnh báo Bảng giá sắp hết hạn, chọn Hợp đồng sẵn từ cảnh báo, tạo bản gia hạn giữ nguyên đơn giá, gửi duyệt và dừng cảnh báo sau khi giá kế tiếp được duyệt. Mọi Bảng giá mới cần Hợp đồng đã duyệt và thời hạn nằm trong Hợp đồng theo [ADR 0012](../../docs/adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md).

Bước thứ 8 thực hiện phần gia hạn trên chính hồ sơ đã đi qua bảy bước đầu. Chạy ứng dụng E2E với `qtkd_test`, lần lượt với test backend vì bộ test backend tạo lại database này. Kết quả và ảnh đính kèm được ghi trong `test-results/results.json`.

## Các kịch bản trước TASK-24

Các spec cũ lưu bằng chứng Sprint 1 và dùng cơ chế đăng nhập `X-Dev-User` hoặc ô "Đang đóng vai" đã bỏ từ TASK-24. Để chạy lại cần chuyển các spec này sang JWT.

Hướng dẫn chạy và kết quả gốc nằm trong [báo cáo Sprint 1](../../docs/testing/sprint-1/README.md).
