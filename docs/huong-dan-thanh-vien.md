# Hướng dẫn cho thành viên: bắt tay vào implement

Đồ án **Quản trị kinh doanh — Công ty ABC (logistics)**, Nhóm 1.
Repo: https://github.com/chullzz/HTTT-HD---QTKD---Nhom1 · Board: https://github.com/users/chullzz/projects/5

Đọc theo thứ tự: **0 → 1 → 2 → 3**. Mất khoảng 15 phút. Sau đó bạn nhận task và làm được ngay.

---

## 0. Chuẩn bị máy (làm một lần)

| Cần cài | Ghi chú |
|---|---|
| Git, **GitHub CLI** (`gh`) | Chạy `gh auth login` một lần. Agent cần `gh` để đọc issue |
| **.NET SDK 10** | Repo ghim phiên bản trong `global.json` |
| **Node.js 24** (kèm npm) | Nhóm dùng **npm**, không dùng bun/yarn/pnpm |
| **PostgreSQL** 17+ | Cài trên máy hay chạy bằng Docker đều được |

```powershell
git clone https://github.com/chullzz/HTTT-HD---QTKD---Nhom1.git
cd HTTT-HD---QTKD---Nhom1
Copy-Item backend/.env.example backend/.env      # rồi điền mật khẩu Postgres của bạn vào backend/.env
cd backend; dotnet tool restore; dotnet restore; cd ..
cd frontend; npm ci; cd ..
```

Chạy thử: xem `README.md`, mục "Chạy ứng dụng". Mở hai terminal, backend chạy ở `localhost:5080`, frontend ở `localhost:3000`. Đăng nhập bằng tài khoản mẫu (ví dụ `admin` / `Admin@123`, danh sách ở README); muốn đổi vai thì đăng xuất rồi đăng nhập tài khoản khác.

> `backend/.env` chứa mật khẩu và **không bao giờ được commit** (đã có trong `.gitignore`).

---

## 1. Repo đã được dựng những gì

### 1.1 Bản đồ repo

| Đường dẫn | Là gì | Khi nào đọc |
|---|---|---|
| `README.md` | Cài đặt, chạy, kiểm tra trước PR, thêm module/trang mới | Lần đầu, và khi cần lệnh |
| `CONTRIBUTING.md` | **Quy trình làm việc**: issue → branch → commit → PR → review → merge | Trước khi làm task đầu tiên |
| `CONTEXT.md` | **Thuật ngữ nghiệp vụ** (Hồ sơ, Lượt duyệt, Người phụ trách, Người duyệt…), kèm tên dùng trong code | Trước khi đặt tên class, bảng, màn hình |
| `docs/adr/` | **Quyết định kiến trúc đã chốt** | Trước khi chọn hướng thiết kế |
| `docs/deferred.md` | Việc **cố ý để sau** và câu hỏi còn mở | Khi định làm thêm ngoài issue |
| `docs/de-bai.md` | **Đề bài gốc** (chép nguyên văn): chức năng, business rule CTR/PRC/PAY/APR, ràng buộc kỹ thuật | Khi cần nội dung một mã rule |
| `docs/requirements-traceability.md` | **Bảng truy vết**: mã rule → UC, PB, ADR/thiết kế, task, test | Khi tạo issue, hoặc tìm tài liệu cho một mã rule |
| `docs/suc/` | Đặc tả System Use Case (UC-01 → UC-66) | Khi issue dẫn tới UC |
| `docs/sequence-diagram/` | Sequence diagram theo UC; `README.md` là mục lục | Trước khi code luồng có sơ đồ |
| `docs/design/` | Thiết kế chi tiết theo task | Khi issue dẫn tới |
| `docs/testing/` | Kế hoạch và bằng chứng kiểm thử theo task, sprint | Khi kiểm thử hoặc demo |
| `docs/du-lieu-mau-dev.md` | **Hướng dẫn dữ liệu mẫu Development**: mật khẩu tài khoản nội bộ & Cổng KH, danh sách bảng seed, kịch bản demo | Khi chạy dev hoặc chuẩn bị demo |
| `DESIGN.md` | Quy chuẩn giao diện (màu, layout, sidebar…) | Khi làm frontend |
| `AGENTS.md`, `CLAUDE.md` | Hướng dẫn cho **AI agent**, được agent tự đọc | Không cần đọc, agent tự đọc |
| `backend/` | ASP.NET Core Web API .NET 10 (Controller), EF Core + PostgreSQL, test xUnit | |
| `frontend/` | React + Vite + Tailwind; danh sách trang ở `frontend/src/routes.jsx` | |
| `.github/` | Mẫu issue, mẫu PR, CI (`workflows/`) và script kiểm tra của CI (`scripts/`) | |
| `docs/adr/0007-nguon-yeu-cau-va-tai-lieu-du-an.md` | Cách duy trì yêu cầu, thuật ngữ, quyết định và phạm vi công việc | Khi bổ sung hoặc chuyển tài liệu |

### 1.2 Các quyết định đã chốt (đừng làm khác nếu chưa bàn lại với nhóm)

**Kiến trúc**
- Backend là **một app duy nhất** trong `backend/`, chia thư mục theo nghiệp vụ (`Identity/`, `Customers/`, `Contracts/`, `Approvals/`…). Không tách microservice. (ADR 0001)
- Database phát triển chạy **PostgreSQL local** trên máy từng thành viên (ADR 0017), chỉ đổi schema qua **EF Core migration**, không chạy SQL tay. Khóa chính dùng UUID, bảng tên số nhiều, bảng/cột viết thường có gạch dưới (`users`, `department_id`) theo ADR 0002. Bộ dữ liệu nghiệp vụ mẫu toàn database (tài khoản nội bộ `Admin@123`, Cổng khách hàng `Khachhang@123`, Khách hàng, Hợp đồng, Phụ lục, Bảng giá, Phê duyệt, Sản lượng, Thanh toán, Công nợ, Ký điện tử) tự nạp khi chạy `Development` và bỏ qua bảng đã có dữ liệu — xem chi tiết tại [docs/du-lieu-mau-dev.md](du-lieu-mau-dev.md) và `README.md`.
- Viết API kiểu **Controller**. Mọi endpoint mặc định yêu cầu đăng nhập.
- Thêm module backend: tạo `<Module>Module.cs`, thêm **1 dòng** trong `Program.cs`, không sửa `AppDbContext.cs`.
- Thêm trang frontend: thêm **1 mục** trong `frontend/src/routes.jsx`.

**Nghiệp vụ**
- **Hợp đồng** có 8 trạng thái: Nháp, Chờ duyệt, Yêu cầu sửa, Từ chối, Đã duyệt, Hiệu lực, Hết hạn, Đã hủy. Không tách Submitted và Under Review. (ADR 0003)
- **Từ chối** thì hồ sơ kết thúc hẳn, trừ Bảng giá được sửa và gửi lại (ADR 0009). **Yêu cầu sửa** thì hồ sơ trả về Người phụ trách, và khi gửi lại sẽ duyệt lại từ bước đầu. (ADR 0004)
- **Phê duyệt là module dùng chung**: quy trình là dữ liệu, không viết cứng `if/else` theo loại hồ sơ. (ADR 0005)
- **Người duyệt** của một bước là những người giữ vai trò của bước đó, trừ người đã gửi. Ai xử lý trước thì bước đó xong. (ADR 0006)
- Mỗi người dùng thuộc **1 phòng ban** và có **1 vai trò**.

**Phạm vi và đăng nhập**
- Phạm vi từng sprint nằm trong Sprint Plan và các issue `[US] PB-xx` của sprint đó. Sprint 1 chạy xuyên suốt từ tạo khách hàng → tạo hợp đồng → gửi duyệt → Pháp chế → Ban Giám đốc → **Đã duyệt** (PB-01..06).
- **Đăng nhập**: từ TASK-24 là đăng nhập thật (JWT); đăng nhập giả "Đang đóng vai" và header `X-Dev-User` đã bỏ. Code lấy người dùng hiện tại qua `ICurrentUser`. Tài khoản mẫu dùng cho dev ghi ở README.

### 1.3 Hàng rào tự động

- **CI** chạy trên mọi PR và gồm 4 check: Backend (build, format, test trên Postgres thật), Frontend (test, build), Secret scan (phát hiện mật khẩu hoặc token lọt vào commit), No AI attribution (commit và mô tả PR không có trailer `Co-Authored-By` hay dòng "Generated with ..." của công cụ AI). **Cả 4 phải xanh mới được merge.**
- **Dependabot** cảnh báo khi thư viện có lỗ hổng.
- Phiên bản thư viện được khóa bằng lock file (`package-lock.json`, `packages.lock.json`), nên máy nào cũng cài đúng cùng phiên bản.

---

## 2. Task = Issue: hiểu và thao tác trên GitHub

### 2.1 Các khái niệm

| Khái niệm | Trên GitHub trông thế nào | Ý nghĩa |
|---|---|---|
| **User Story (US)** | Issue tiêu đề `[US] PB-xx · ...`, có label `priority: cao / trung bình / thấp` | Một yêu cầu trong Product Backlog. Mục **Điều kiện nghiệm thu** là mức tối thiểu phải đạt |
| **Task** | Issue tiêu đề `[TASK-xx] ...` | Một việc cụ thể giao cho một người. Task nằm trong repo (code, đặc tả, sequence diagram, thiết kế) làm trong **một branch và một PR**; tài liệu ngoài repo (ERD, Figma) làm trên Drive |
| **Sub-issue** | Mục "Sub-issues" trong trang issue cha | Task là sub-issue của US (TASK-07 thuộc PB-02). Task con là sub-issue của task cha (TASK-13.1 thuộc TASK-13). Issue cha có thanh tiến độ, ví dụ "1 of 2" |
| **Blocked by** | Mục "Relationships" bên phải; huy hiệu đỏ **Blocked** trong danh sách issue | Issue này phải chờ issue khác xong. **Còn Blocked thì chưa được bắt đầu.** Huy hiệu tự mất khi issue chặn được đóng. Đây là **nơi duy nhất** ghi quan hệ chặn |
| **Parent / Liên kết** | Dòng chữ cuối nội dung issue: `Parent: PB-02 (#4)`; task tài liệu dùng nhiều PB thì ghi `Liên kết: PB-01 (#3), ...` | Bản ghi bằng chữ của quan hệ cha–con, để người và agent đọc nhanh |
| **Nghiệm thu** | Danh sách ô `- [ ]` trong issue | Tiêu chí để task được coi là xong |
| **Tài liệu** | Khối `## Tài liệu` trong issue task | UC, sequence diagram, mã rule và ADR/thiết kế cần đọc trước khi làm |

Tạo issue mới bằng nút **New issue** và chọn mẫu **Task** hoặc **User Story**: mẫu đã có sẵn các mục cần điền.

### 2.2 Board (Project "Project Board")

```
To Do  →  In Progress  →  In Review  →  Done
```

| Chuyển cột | Ai làm |
|---|---|
| To Do → In Progress | **Bạn kéo thủ công** khi bắt đầu làm (issue không còn huy hiệu **Blocked**), đồng thời tự assign issue cho mình |
| In Progress → In Review | **Bạn kéo thủ công** ngay khi mở PR (kể cả PR Draft) |
| → Done | **Tự động** khi issue được đóng |

- **Trạng thái chỉ nằm trên board.** Không ghi "Đang làm" hay "Xong" trong nội dung issue.
- **Board không có cột Blocked.** Issue bị chặn vẫn nằm ở To Do; nhìn **huy hiệu Blocked** (GitHub tự hiện, tự gỡ) để biết đã được bắt đầu hay chưa.

### 2.3 Issue được đóng như thế nào

Thường gặp nhất: task code ghi `Closes #<số issue>` trong mô tả PR, PR **merge** thì issue **tự đóng** và board tự chuyển sang Done.

Các trường hợp khác (quên `Closes`, task nhiều PR, task tài liệu, task cha, User Story, issue bị hủy, đóng nhầm) có cách đóng riêng: xem bảng trong `CONTRIBUTING.md`, **Bước 9**, mục "Đóng issue".

Khi task của bạn xong, mở mục **Relationships** xem nó đang **chặn** issue nào, rồi **báo ngay** người đảm nhận issue đó để họ bắt đầu làm (nếu issue đó không còn issue chặn nào khác đang mở).

---

## 3. Implement một task code: từ issue đến merge

### 3.1 Toàn bộ quy trình

```
Nhận issue ─► kiểm tra Blocked ─► tạo branch ─► code + test ─► commit/push
   ─► mở PR Draft ─► tự review ─► Ready for review ─► reviewer approve ─► Squash and merge
   ─► issue tự đóng, board sang Done ─► xoá branch, báo người đang chờ
```

### 3.2 Từng bước

**① Nhận issue.** Kiểm tra issue **không còn huy hiệu Blocked**. Còn thì để thẻ ở **To Do**, báo người đảm nhận issue đang chặn, và chờ. Hết chặn thì tự assign và kéo thẻ sang **In Progress**.

**② Tạo branch từ `main` mới nhất.** Có hai cách:
- **Trên GitHub:** trang issue → khung bên phải **Development → Create a branch**. **Sửa lại tên** theo quy tắc bên dưới trước khi bấm tạo, rồi chạy `git fetch` và `git checkout <tên-branch>` ở máy.
- **Bằng lệnh:**
  ```bash
  git checkout main
  git pull origin main
  git checkout -b Task-06-add-create-customer-form
  ```

Quy tắc đặt tên: `Task-<mã TASK>-<mô tả tiếng Anh, chữ thường, gạch ngang>`. Mã TASK lấy trong tiêu đề issue (`[TASK-06]` → `Task-06`), **không** dùng số `#` của GitHub.

**③ Code kèm test.** Commit nhỏ, message theo cùng mẫu với tiêu đề PR:
```bash
git add .                                         # chọn các file đã sửa để đưa vào commit
git commit -m "Task-06 feat: add create customer form"
git push -u origin Task-06-add-create-customer-form
```
`type` có thể là `feat`, `fix`, `docs`, `refactor`, `test`, `chore`…

**④ Đồng bộ với `main` (chỉ dùng rebase, không dùng merge).**
```bash
git pull --rebase origin main
git push --force-with-lease
```
Nếu conflict ở file migration (`AppDbContextModelSnapshot.cs`), **đừng sửa tay**: làm theo CONTRIBUTING.md, Bước 5, mục "Conflict ở migration".

**⑤ Kiểm tra như CI ở máy:** chạy các lệnh trong `README.md`, mục "Kiểm tra trước khi mở PR" (backend rồi frontend). Tất cả phải xanh.

**⑥ Mở Pull Request.** Sau khi push, GitHub hiện nút **Compare & pull request**. Nếu không thấy, vào tab **Pull requests → New pull request** và chọn branch của bạn.
- **Tiêu đề:** `Task-06 feat: add create customer form`
- **Mô tả:** điền theo mẫu có sẵn. **Bắt buộc** có dòng `Closes #14` (số `#` thật của issue).
- Chọn **Create draft pull request**, rồi kéo thẻ issue sang **In Review**.

**⑦ Tự review** tab **Files changed**. Bạn phải giải thích được mọi dòng, **kể cả code do AI viết**. Xong thì bấm **Ready for review** và chọn **Reviewers** (ít nhất 1 người).

**⑧ Review.**
- Reviewer comment vào từng dòng code. Bạn sửa, push lên **cùng branch**, rồi reply dưới comment (ví dụ `done in a1b2c3d`).
- **Chỉ reviewer** được bấm *Resolve conversation*.
- Nên review trong vòng 2 ngày.

**⑨ Merge.** Chỉ **chủ PR** bấm merge, khi đủ các điều kiện ở `CONTRIBUTING.md`, Bước 8, mục "Điều kiện merge".
- Chọn **Squash and merge**. Commit message là tiêu đề PR, ô mô tả để trống.
- Issue tự đóng, board tự chuyển sang Done.
- Bấm **Delete branch**, rồi báo người đang bị task này chặn.

> Repo không bật được tính năng chặn merge (gói GitHub miễn phí), nên GitHub **vẫn cho bấm merge** dù chưa đủ điều kiện. Mỗi người tự giữ kỷ luật.

### 3.3 Làm việc với AI agent

- **Agent tự nạp context.** Claude Code tự đọc `CLAUDE.md`; Antigravity, Copilot, Codex, Cursor tự đọc `AGENTS.md`, và hai file này trỏ cùng một nội dung. Từ đó agent biết phải đọc `CONTEXT.md`, các ADR, `docs/deferred.md`, bảng truy vết và `CONTRIBUTING.md` vào đúng lúc cần. Bạn không cần dán context vào prompt.
- **Cách giao việc:** chỉ cần nói *"Làm issue #14"*. Agent làm theo mục **"Khi nhận một task"** trong `AGENTS.md`:
  1. Đọc issue và US cha bằng `gh`.
  2. Dừng lại nếu issue còn Blocked.
  3. Nạp thuật ngữ, các ADR liên quan và tài liệu trong khối Tài liệu của issue (UC, sequence diagram, mã rule qua bảng truy vết).
  4. Nhắc bạn assign và kéo thẻ sang In Progress, rồi tạo branch.
  5. Code kèm test.
  6. Chạy các check như CI.
  7. Mở PR Draft và nhắc bạn kéo thẻ sang In Review.
- **Agent đọc code trực tiếp trong repo.** Các mẫu nên chỉ cho agent khi cần: module `backend/src/Qtkd.Api/Identity/` (entity, cấu hình bảng, controller, `IdentityModule.cs`), test `backend/tests/Qtkd.Api.Tests/`, và danh sách trang `frontend/src/routes.jsx`.
- **Bạn vẫn là tác giả.** Đọc lại toàn bộ diff trước khi chuyển sang Ready for review.
- **Việc phát sinh ngoài issue:** ghi vào `docs/deferred.md` hoặc đề xuất issue mới, không làm luôn trong PR đang làm.

### 3.4 Khi bị vướng

| Tình huống | Làm gì |
|---|---|
| Issue của bạn bị Blocked | Để thẻ ở **To Do**. Xem issue đang chặn trong Relationships, **nhắn và hối thúc** người đảm nhận issue đó |
| Không chắc yêu cầu nghiệp vụ | Đọc US cha và `CONTEXT.md`, rồi hỏi trong comment của issue |
| Muốn làm khác một ADR | Không tự làm khác. Nêu ý kiến với nhóm; nếu nhóm đồng ý thì viết ADR mới |
| CI đỏ | Mở check bị đỏ trong PR để xem log, sửa rồi push lại. Không request review khi CI còn đỏ |
| Conflict ở code của người khác | Liên hệ người đó để cùng xử lý, hoặc tự sửa rồi nhờ họ review lại |
