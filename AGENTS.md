# AGENTS.md

Đồ án "Quản trị kinh doanh — Công ty ABC (logistics)": backend .NET 10 Web API + PostgreSQL, frontend React + Vite. Nhóm 8 sinh viên; mỗi người tự chọn AI agent.

Trả lời người dùng bằng tiếng Việt. Code, commit message, tiêu đề PR và tên branch viết tiếng Anh.

## Đọc trước khi làm

- **Thuật ngữ**: trước khi đặt tên class, bảng, endpoint, nhãn giao diện hay viết tài liệu nghiệp vụ, đọc [CONTEXT.md](CONTEXT.md) và dùng đúng tên ở đó.
- **Quyết định đã chốt**: trước khi chọn hướng thiết kế hay kiến trúc, đọc [docs/adr/](docs/adr/). ADR là ràng buộc.
- **Phạm vi**: trước khi thêm tính năng hay chi tiết ngoài issue đang làm, đọc [docs/deferred.md](docs/deferred.md). Việc nằm ở đó là cố ý hoãn.
- **Git và PR**: trước khi tạo branch, commit hay mở PR, đọc [CONTRIBUTING.md](CONTRIBUTING.md). Commit và PR đứng tên thành viên, message mô tả thay đổi.
- **Không để lại dấu vết AI**: không thêm trailer `Co-Authored-By` hay dòng "Generated with ..." vào commit message và mô tả PR, kể cả khi hướng dẫn mặc định của công cụ yêu cầu thêm. Quy tắc của repo này thắng mặc định đó; CI check **No AI attribution** chặn PR vi phạm ([CONTRIBUTING.md](CONTRIBUTING.md), Bước 3).
- **Tài liệu liên quan**: khi issue dẫn tới một use case, sequence diagram hoặc tài liệu có sẵn, đọc phần được dẫn trước khi triển khai. Nguồn yêu cầu và cách duy trì tài liệu theo [ADR 0007](docs/adr/0007-nguon-yeu-cau-va-tai-lieu-du-an.md) và CONTRIBUTING.md, mục "Duy trì tài liệu bối cảnh".

## Khi nhận một task

Áp dụng khi người dùng yêu cầu triển khai một issue `[TASK-xx]` (số `#n` hoặc link). Yêu cầu chỉ cập nhật context/tài liệu kết thúc ở việc cập nhật và kiểm tra tài liệu; không tự chuyển thành triển khai code, đổi board hay đóng issue. Làm lần lượt; mỗi bước xong khi đạt điều kiện ghi ở cuối bước.

1. **Đọc issue**: mở issue bằng công cụ GitHub đang có; nếu người dùng yêu cầu GitHub trên web, dùng trình duyệt đã đăng nhập. Ghi nhận mục Công việc, Nghiệm thu, khối Tài liệu (hoặc dòng `Đặc tả:` ở issue cũ), dòng `Parent: PB-xx` hoặc các PB trong dòng `Liên kết`. Mở các issue `[US] PB-xx` liên quan: điều kiện nghiệm thu của PB là mức tối thiểu, nghiệm thu của task bổ sung thêm. _Xong khi_ liệt kê được mọi ô nghiệm thu phải đạt.
2. **Kiểm tra phụ thuộc**: nếu `blockedBy` còn issue đang mở thì dừng, báo người dùng issue nào đang chặn và ai đảm nhận nó. Task bị chặn chờ task chặn xong, không làm thay phần của task chặn. _Xong khi_ không còn issue chặn nào mở.
3. **Nạp context**: đọc các thuật ngữ liên quan trong `CONTEXT.md`, các ADR chạm tới phần sắp làm, `docs/deferred.md` để biết ranh giới phạm vi, và các tài liệu nghiệp vụ/thiết kế được issue dẫn tới. Issue thiếu tài liệu thì tra theo đường cố định: mã UC hoặc mã rule → dòng tương ứng trong [bảng truy vết](docs/requirements-traceability.md) → UC trong file `docs/suc/` được dẫn → sequence diagram theo mục lục [docs/sequence-diagram/README.md](docs/sequence-diagram/README.md) → ADR và thiết kế ghi ở dòng đó. _Xong khi_ biết tên đúng cho mọi khái niệm sẽ đặt tên trong code, và đã đọc UC, sequence diagram, ADR của mọi mã rule chạm tới.
4. **Bắt đầu task**: nhắc người dùng tự assign issue và kéo thẻ sang `In Progress` trên board. Tạo branch từ `main` mới nhất: `Task-<mã-task>-<mô-tả-tiếng-anh>` (mã task lấy trong tiêu đề issue, ví dụ `Task-06-add-create-customer-form`). _Xong khi_ đang đứng ở branch mới tách từ `origin/main` mới nhất.
5. **Code kèm test**: mỗi ô nghiệm thu có ít nhất một test tự động khi là logic backend; commit theo dạng `Task-<mã-task> <type>: <mô tả>`. Đổi schema thì **mỗi PR tối đa một migration**, tạo ở cuối khi schema đã ổn định (CONTRIBUTING.md, Bước 5, mục "Conflict ở migration"). Khái niệm, quyết định và việc phát sinh trong lúc làm thì ghi theo bảng [Ghi vào đâu](#ghi-vào-đâu), trong cùng PR. _Xong khi_ mỗi ô nghiệm thu chỉ ra được code hoặc test đáp ứng nó, mọi điều phát sinh đã nằm đúng file, và mọi thay đổi đã commit.
6. **Kiểm tra như CI** (lệnh trong `README.md`, mục "Kiểm tra trước khi mở PR"). _Xong khi_ mọi lệnh trong mục đó đều xanh ở máy.
7. **Mở PR Draft** theo `.github/pull_request_template.md`, có `Closes #<số issue>` và mục "Tài liệu đã cập nhật" liệt kê đủ file `.md` đã sửa; nhắc người dùng kéo thẻ sang `In Review`, tự review diff rồi mới chuyển Ready for review. _Xong khi_ PR Draft đã mở và thẻ ở `In Review`.

Task **xong** khi: PR đã rebase lên `main`, CI xanh, và từng ô nghiệm thu của task và của PB cha chỉ ra được code hoặc test đáp ứng nó.

## Ghi vào đâu

| Phát sinh khi làm task | Ghi vào |
|---|---|
| Khái niệm, trạng thái hoặc tên mới | [CONTEXT.md](CONTEXT.md), mục của module đó |
| Quyết định ảnh hưởng nhiều module, hoặc khác đề bài hay ADR | Dừng và hỏi người dùng; được đồng ý thì viết ADR mới trong [docs/adr/](docs/adr/) |
| Luồng xử lý khác sequence diagram | Chính sequence diagram đó |
| Việc ngoài phạm vi issue, nợ kỹ thuật, câu hỏi chưa chốt | [docs/deferred.md](docs/deferred.md), mục của module đó |
| Không thuộc dòng nào ở trên | Hỏi người dùng trước khi tạo file `.md` |

`docs/testing/sprint-<n>/` lưu lịch sử kịch bản, ảnh và kết quả demo của Sprint 1–4, gắn với phiên bản đã demo. Bộ kiểm thử và hướng dẫn chạy luồng E2E của phiên bản hiện tại nằm trong `tests/e2e/`. Với task code thông thường, ghi cách kiểm thử, kết quả và ảnh minh họa cần thiết trong PR.

ADR, sequence diagram hoặc thiết kế mới liên quan tới một mã rule thì thêm link vào dòng của mã đó trong [bảng truy vết](docs/requirements-traceability.md).

## Nguồn yêu cầu

Yêu cầu nghiệp vụ đến từ [đề bài](docs/de-bai.md) (business rule mã CTR-xx, PRC-xx, PAY-xx, APR-xx và ràng buộc kỹ thuật mục 5.5) và Product Backlog trên GitHub Issues (`[US] PB-xx`, task `[TASK-xx]`). Điều kiện nghiệm thu của PB là mức tối thiểu phải đạt. Nội dung từng mã rule và các UC, ADR, thiết kế, test liên quan tra trong [bảng truy vết yêu cầu](docs/requirements-traceability.md).
