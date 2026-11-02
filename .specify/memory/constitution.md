# QTKD ABC Logistics Constitution

Hiến chương của dự án "Hệ thống quản trị kinh doanh — Công ty ABC (logistics)", đồ án môn Phát triển
ứng dụng HTTT hiện đại. Mọi spec, plan, tasks và code sinh ra qua Spec Kit PHẢI tuân thủ văn bản này.

## Core Principles

### I. Ngôn ngữ chung lấy từ CONTEXT.md

- Spec, plan, tasks, tên class/bảng/API PHẢI dùng đúng thuật ngữ trong `CONTEXT.md` (tiếng Việt khi
  viết tài liệu, tên tiếng Anh trong ngoặc khi viết code). Ví dụ: Hồ sơ (`Document`), Lượt duyệt
  (`ApprovalInstance`), Người phụ trách (`Owner`), Người duyệt (`Approver`).
- Không dùng các từ nằm trong mục `_Avoid_` của `CONTEXT.md`.
- Gặp khái niệm nghiệp vụ mới chưa có trong `CONTEXT.md` thì PHẢI bổ sung vào `CONTEXT.md` trong cùng
  PR, trước khi dùng nó trong spec.

Lý do: 8 người cùng viết tài liệu và code, cùng một khái niệm mà gọi mỗi người một kiểu thì spec, ERD
và code sẽ lệch nhau.

### II. Quyết định đã chốt là ràng buộc

- Các ADR trong `docs/adr/` là ràng buộc với mọi plan. Plan đi ngược một ADR PHẢI ghi vào bảng
  Complexity Tracking và đề xuất một ADR mới thay thế; không được lặng lẽ làm khác.
- Việc đã bàn nhưng cố ý hoãn nằm trong `docs/deferred.md`. Spec của sprint hiện tại KHÔNG đưa các việc
  đó vào phạm vi, trừ khi nhóm đổi quyết định.

Lý do: tránh bàn lại và làm lại những gì đã chốt.

### III. Business rule của đề bài là yêu cầu bắt buộc

- Mỗi spec PHẢI liệt kê các mã business rule liên quan (CTR-xx, PRC-xx, PAY-xx, APR-xx) và ràng buộc
  kỹ thuật mục 5.5 của đề bài (double submit, race condition, event bị mất, phân quyền theo ngữ cảnh,
  dữ liệu lịch sử, tích hợp ký điện tử) mà nó chạm tới.
- Mỗi business rule được spec nhắc tới PHẢI có ít nhất một acceptance scenario và một test tự động.
- Mỗi user story trong spec PHẢI ghi mã Product Backlog tương ứng (PB-xx). Điều kiện nghiệm thu của PB
  là acceptance scenario tối thiểu, spec có thể chi tiết hơn nhưng không được bớt.

Lý do: đề bài chấm theo business rule; truy vết rule → story → test giúp review và demo nhanh.

### IV. Modular monolith, chia theo nghiệp vụ

- Backend là một ứng dụng ASP.NET Core Web API duy nhất (ADR 0001), chia thư mục theo module nghiệp vụ
  (Customers, Contracts, Approvals, Identity…). KHÔNG tách microservice, KHÔNG dùng Clean Architecture
  nhiều project.
- Module này KHÔNG truy cập trực tiếp bảng của module khác để ghi dữ liệu; gọi qua interface công khai
  của module đó.
- Phê duyệt là module dùng chung (ADR 0005, 0006): quy trình là dữ liệu, KHÔNG hard-code luồng duyệt
  bằng if/else theo loại hồ sơ. Loại hồ sơ cắm vào qua interface; trạng thái Hồ sơ đổi trong cùng
  transaction với Lượt duyệt. Việc phụ (thông báo, ký điện tử) đi qua outbox, lỗi ở đó không được làm
  hỏng dữ liệu đã duyệt.

Lý do: nhóm mới với .NET; ít project, ranh giới theo nghiệp vụ thì dễ chia việc và ít conflict.

### V. Schema qua EF Core migrations

- Cấu trúc database chỉ thay đổi qua EF Core migration được commit vào git (ADR 0002). KHÔNG chạy SQL
  tay để tạo/sửa bảng.
- Dữ liệu mẫu cho demo PHẢI là seed data chạy lại được trên máy trống.
- Khóa chính kiểu UUID; mã nghiệp vụ (`KH-YYYY-NNNN`, `HD-YYYY-NNNN`) do hệ thống sinh, không nhập tay.
  Bảng đặt tên số nhiều bằng `ToTable("customers")`, cột tự thành snake_case (`EFCore.NamingConventions`).

Lý do: mỗi thành viên có một database riêng; migration là cách duy nhất giữ chúng giống nhau.

### VI. MVP trước, ghi lại phần hoãn

- Spec và tasks của mỗi sprint chỉ nhắm các PB được xếp vào sprint đó. Chi tiết nghiệp vụ hoặc kỹ thuật
  ngoài MVP, nếu không ảnh hưởng nghiêm trọng, PHẢI được ghi vào `docs/deferred.md` thay vì làm luôn.
- Mỗi user story PHẢI demo được độc lập từ nhánh `main`.

Lý do: `main` luôn sẵn sàng demo cuối sprint; làm thêm ngoài phạm vi là nguyên nhân chính gây trễ.

### VII. Kiểm thử đi kèm thay đổi

- Mọi PR có code backend PHẢI qua `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`;
  PR có code frontend PHẢI qua `npm ci` và `npm run build`.
- Business rule và luồng phê duyệt PHẢI có test tích hợp chạy trên PostgreSQL thật (database test riêng,
  qua `ConnectionStrings__Test`), không dùng database giả trong bộ nhớ: ràng buộc duy nhất và khóa của
  Postgres là một phần của rule.
- Test được viết trong cùng task với code, không tách thành task "viết test sau".

Lý do: không có branch protection, CI và test là hàng rào duy nhất trước khi merge.

## Ràng buộc công nghệ

- Backend: .NET 10 (`global.json`), C#, ASP.NET Core Web API kiểu Controller, EF Core + Npgsql; test xUnit.
- Cấu hình bí mật (connection string…) qua biến môi trường; ở máy dev đặt trong `backend/.env` (đã ignore).
- Database: PostgreSQL. Cách chạy (Docker hay cài trên máy) còn mở, xem `docs/deferred.md`.
- Frontend: React + Vite + Tailwind; giao diện theo `DESIGN.md`.
- Repo: `backend/` và `frontend/` ở root; `CONTEXT.md`, `docs/`, `specs/`, `.specify/` ở root.
- Đăng nhập Sprint 1 là đăng nhập giả, chỉ bật ở môi trường dev; code nghiệp vụ lấy người dùng hiện tại
  từ đúng một chỗ để Sprint 2 thay bằng đăng nhập thật.
- Không commit bí mật (connection string có mật khẩu, key, token) và file build.

## Quy trình phát triển

- Quy trình Git theo `CONTRIBUTING.md`: Trunk-Based Development, branch `Task-<số issue>-<mô tả>`, chỉ
  rebase, Squash and merge, commit/PR viết tiếng Anh, không có trailer đồng tác giả AI.
- Spec Kit là **tùy chọn**: mỗi thành viên tự chọn agent và có dùng lệnh `/speckit-*` hay không.
  Nguồn chuẩn cho mọi người và mọi agent là `CONTEXT.md`, `docs/adr/`, `docs/deferred.md`,
  `CONTRIBUTING.md`; hiến chương này chỉ tóm tắt chúng thành các cổng kiểm tra cho lệnh Spec Kit.
- Khi dùng Spec Kit:
  - Mỗi **module nghiệp vụ** có một thư mục `specs/NNN-<module>/` (ví dụ `specs/002-khach-hang/`).
    User story trong spec tương ứng với các PB-xx của module đó, ghi rõ sprint.
  - Nội dung spec/plan/tasks viết tiếng Việt; GIỮ NGUYÊN tiêu đề mục tiếng Anh của template vì các lệnh
    Spec Kit đọc theo tiêu đề đó.
  - `specs/` được commit và review qua PR như code.
  - Mã task `T###` trong `tasks.md` là mã nội bộ của spec. Issue GitHub vẫn theo định dạng nhóm
    (`[TASK-xx]`, dòng `Parent: PB-xx`) và ghi các mã `T###` mà nó thực hiện. KHÔNG dùng
    `/speckit-taskstoissues` (đã deprecated và tạo issue sai định dạng nhóm).
  - `/speckit-implement` chỉ chạy cho các task thuộc đúng một issue, trên branch của issue đó; không
    chạy cả `tasks.md` trong một PR.
- Review PR đối chiếu với điều kiện nghiệm thu của PB và các business rule mà spec liệt kê.

## Governance

- Khi hiến chương mâu thuẫn với `CONTEXT.md`, một ADR hoặc `CONTRIBUTING.md`, các file đó thắng; sửa
  hiến chương trong cùng PR để khớp lại.
- Sửa hiến chương PHẢI qua PR riêng, có ít nhất 1 approve, và nêu lý do trong mô tả PR.
- Phiên bản theo semver: MAJOR khi bỏ hoặc định nghĩa lại một nguyên tắc; MINOR khi thêm nguyên tắc
  hoặc mở rộng đáng kể; PATCH khi sửa câu chữ.
- Mọi plan PHẢI qua mục Constitution Check; vi phạm phải có lý do trong Complexity Tracking.

**Version**: 1.1.0 | **Ratified**: 2026-11-02 | **Last Amended**: 2026-11-02
