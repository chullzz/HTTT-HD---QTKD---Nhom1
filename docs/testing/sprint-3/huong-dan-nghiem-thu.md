# Hướng dẫn nghiệm thu Sprint 3: duyệt động, Phụ lục và ký điện tử

Kịch bản nghiệm thu cho các PB của Sprint 3, viết ở [TASK-71 (#195)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/195). TASK-72 và TASK-73 dùng file này khi kiểm thử cuối sprint.

Nội dung nghiệp vụ không chép lại ở đây. Mỗi kịch bản dẫn link tới UC, sequence diagram và dòng tương ứng trong [bảng truy vết](../../requirements-traceability.md).

## Cách viết kịch bản

Mỗi kịch bản là một dòng trong bảng, theo các cột cố định sau:

| Cột | Nội dung |
| --- | --- |
| Mã KB | Mã theo nhóm, ví dụ `KB-DD-01` |
| PB / ô nghiệm thu | PB và ô nghiệm thu mà kịch bản đáp ứng |
| Rule | Mã rule hoặc mục đề bài |
| Vai trò, tài khoản seed | Vai trò thực hiện và tài khoản có sẵn trong seed |
| Điều kiện trước | Dữ liệu và trạng thái cần có trước khi chạy |
| Các bước | Các bước thao tác, dẫn link UC và sequence |
| Kết quả mong đợi | Kết quả phải thấy được trên giao diện hoặc dữ liệu |
| Ca âm (phải bị chặn) | Thao tác sai và cách hệ thống phải chặn |

Quy tắc:

- Mọi ô nghiệm thu của PB trong nhóm phải có ít nhất một kịch bản.
- Dùng seed có sẵn: [TASK-52 (#173)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/173) cho Loại hồ sơ và quy trình Phụ lục; [TASK-62 (#183)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/183) cho phiên ký và Outbox. Không tạo seed mới.
- Mỗi người chỉ viết dưới heading của nhóm mình.

## KB-DD: Cấu hình duyệt động

[TASK-71.1 (#227)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/227). PB-14 (#139), PB-15 (#140), PB-16 (#141), PB-22 (#146). Rule APR-04, mục 4.7, mục 5.5 "Race condition khi duyệt".

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |

## KB-HD: Hủy Hợp đồng, lập Phụ lục

[TASK-71.2 (#228)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/228). PB-21 (#145), PB-27 (#147), PB-28 (#148). Rule CTR-06, CTR-07, mục 4.3.

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |

## KB-DP: Duyệt Phụ lục, Gửi ký

[TASK-71.3 (#229)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/229). PB-29 (#149), PB-30 (#150), PB-18 (#142). Rule APR-04, APR-05, PAY-06.

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |

## KB-KY: Ký điện tử, Outbox, Khách hàng ký

[TASK-71.4 (#230)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/230). PB-19 (#143), PB-20 (#144), PB-61 (#156), PB-62 (#157). Rule APR-06, APR-07, PAY-07, mục 4.8, mục 5.5 "Event bị mất" và "Tích hợp ký điện tử".

| Mã KB | PB / ô nghiệm thu | Rule | Vai trò, tài khoản seed | Điều kiện trước | Các bước | Kết quả mong đợi | Ca âm (phải bị chặn) |
| ----- | ----------------- | ---- | ----------------------- | --------------- | -------- | ---------------- | -------------------- |
