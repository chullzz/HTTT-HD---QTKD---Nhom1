<!--
  Tiêu đề PR: Task-<mã-task> <type>: <mô tả ngắn bằng tiếng Anh>
  Mã task lấy trong tiêu đề issue, không phải số #. Ví dụ issue #14 "[TASK-06] ...": Task-06 feat: add create customer form
  Để PR ở Draft cho tới khi tự review xong toàn bộ diff (CONTRIBUTING.md, Bước 6).
-->

## Issue liên quan

Closes #

## Loại thay đổi

- [ ] feat: thêm tính năng
- [ ] fix: sửa lỗi
- [ ] docs: tài liệu
- [ ] refactor: tái cấu trúc, không đổi hành vi
- [ ] test: thêm/sửa test
- [ ] chore / ci / style / perf

## Thay đổi gì

<!-- Liệt kê ngắn gọn các thay đổi chính. -->

## Vì sao

<!-- Vấn đề hoặc điều kiện nghiệm thu (PB-xx) mà PR giải quyết. -->

## Cách giải quyết

<!-- Hướng làm và lý do chọn. Dẫn ADR, quy tắc trong CONTEXT.md hoặc tài liệu nghiệp vụ/thiết kế trong docs/ nếu có. -->

## Cách kiểm thử

<!-- Bắt buộc nếu có thay đổi code: các bước chạy, test đã thêm, dữ liệu seed dùng để thử. -->

## Ảnh chụp màn hình

<!-- Bắt buộc nếu có thay đổi giao diện. -->

## Checklist

- [ ] Tiêu đề PR đúng định dạng, có dòng `Closes #<số issue>`
- [ ] Đã tự review toàn bộ diff và giải thích được mọi dòng
- [ ] Branch đã rebase lên `main` mới nhất, hết conflict
- [ ] CI pass
- [ ] Dùng đúng thuật ngữ trong `CONTEXT.md`; không trái ADR trong `docs/adr/`
- [ ] Đã đối chiếu điều kiện nghiệm thu của User Story (`[US] PB-xx`)
- [ ] Không commit file nhạy cảm (`.env`, mật khẩu, key, token) hay file build
- [ ] Commit/PR không có trailer đồng tác giả AI
