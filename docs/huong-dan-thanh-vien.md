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

Chạy thử: xem `README.md`, mục "Chạy ứng dụng". Mở hai terminal, backend chạy ở `localhost:5080`, frontend ở `localhost:3000`. Chọn người dùng ở ô **"Đang đóng vai"** góc dưới sidebar.

> `backend/.env` chứa mật khẩu và **không bao giờ được commit** (đã có trong `.gitignore`).

---

## 1. Repo đã được dựng những gì

### 1.1 Bản đồ repo

| Đường dẫn | Là gì | Khi nào đọc |
|---|---|---|
| `README.md` | Cài đặt, chạy, kiểm tra trước PR, thêm module/trang mới | Lần đầu, và khi cần lệnh |
| `CONTRIBUTING.md` | **Quy trình làm việc**: issue → branch → commit → PR → review → merge | Trước khi làm task đầu tiên |
| `CONTEXT.md` | **Thuật ngữ nghiệp vụ** (Hồ sơ, Lượt duyệt, Người phụ trách, Người duyệt…), kèm tên dùng trong code | Trước khi đặt tên class, bảng, màn hình |
| `docs/adr/` | **Quyết định kiến trúc đã chốt** (0001–0006) | Trước khi chọn hướng thiết kế |
| `docs/deferred.md` | Việc **cố ý để sau** và câu hỏi còn mở | Khi định làm thêm ngoài issue |
| `DESIGN.md` | Quy chuẩn giao diện (màu, layout, sidebar…) | Khi làm frontend |
| `AGENTS.md`, `CLAUDE.md` | Hướng dẫn cho **AI agent**, được agent tự đọc | Không cần đọc, agent tự đọc |
| `backend/` | ASP.NET Core Web API .NET 10 (Controller), EF Core + PostgreSQL, test xUnit | |
| `frontend/` | React + Vite + Tailwind; danh sách trang ở `frontend/src/routes.jsx` | |
| `.github/` | Mẫu issue, mẫu PR, CI (`workflows/ci.yml`) | |
| `.specify/`, `specs/` | Spec Kit: khung thiết kế theo module. **Tùy chọn**, không bắt buộc dùng | |

### 1.2 Các quyết định đã chốt (đừng làm khác nếu chưa bàn lại với nhóm)

**Kiến trúc**
- Backend là **một app duy nhất** trong `backend/`, chia thư mục theo nghiệp vụ (`Identity/`, `Customers/`, `Contracts/`, `Approvals/`…). Không tách microservice. (ADR 0001)
- Database chỉ đổi qua **EF Core migration**, không chạy SQL tay. Bảng tên số nhiều, cột viết thường có gạch dưới (`users`, `department_id`). (ADR 0002)
- Viết API kiểu **Controller**. Mọi endpoint mặc định yêu cầu đăng nhập.
- Thêm module backend: tạo `<Module>Module.cs`, thêm **1 dòng** trong `Program.cs`, không sửa `AppDbContext.cs`.
- Thêm trang frontend: thêm **1 mục** trong `frontend/src/routes.jsx`.

**Nghiệp vụ**
- **Hợp đồng** có 8 trạng thái: Nháp, Chờ duyệt, Yêu cầu sửa, Từ chối, Đã duyệt, Hiệu lực, Hết hạn, Đã hủy. Không tách Submitted và Under Review. (ADR 0003)
- **Từ chối** thì hồ sơ kết thúc hẳn. **Yêu cầu sửa** thì hồ sơ trả về Người phụ trách, và khi gửi lại sẽ duyệt lại từ bước đầu. (ADR 0004)
- **Phê duyệt là module dùng chung**: quy trình là dữ liệu, không viết cứng `if/else` theo loại hồ sơ. (ADR 0005)
- **Người duyệt** của một bước là những người giữ vai trò của bước đó, trừ người đã gửi. Ai xử lý trước thì bước đó xong. (ADR 0006)
- Mỗi người dùng thuộc **1 phòng ban** và có **1 vai trò**.

**Sprint 1**
- MVP: chạy xuyên suốt từ tạo khách hàng → tạo hợp đồng → gửi duyệt → Pháp chế → Ban Giám đốc → **Đã duyệt** (PB-01..06).
- **Đăng nhập giả**: chọn người ở ô "Đang đóng vai", chỉ có ở môi trường dev. Code lấy người dùng hiện tại qua `ICurrentUser`. Sprint 2 thay bằng đăng nhập thật.

### 1.3 Hàng rào tự động

- **CI** chạy trên mọi PR và gồm 3 check: Backend (build, format, test trên Postgres thật), Frontend (build), Secret scan (phát hiện mật khẩu hoặc token lọt vào commit). **Cả 3 phải xanh mới được merge.**
- **Dependabot** cảnh báo khi thư viện có lỗ hổng.
- Phiên bản thư viện được khóa bằng lock file (`package-lock.json`, `packages.lock.json`), nên máy nào cũng cài đúng cùng phiên bản.

---

## 2. Task = Issue: hiểu và thao tác trên GitHub

### 2.1 Các khái niệm

| Khái niệm | Trên GitHub trông thế nào | Ý nghĩa |
|---|---|---|
| **User Story (US)** | Issue tiêu đề `[US] PB-xx · ...`, có label `priority: cao / trung bình / thấp` | Một yêu cầu trong Product Backlog. Mục **Điều kiện nghiệm thu** là mức tối thiểu phải đạt |
| **Task** | Issue tiêu đề `[TASK-xx] ...` | Một việc cụ thể giao cho một người, làm trong **một branch và một PR** |
| **Sub-issue** | Mục "Sub-issues" trong trang issue cha | Task là sub-issue của US (TASK-07 thuộc PB-02). Task con là sub-issue của task cha (TASK-13.1 thuộc TASK-13). Issue cha có thanh tiến độ, ví dụ "1 of 2" |
| **Blocked by** | Mục "Relationships" bên phải; huy hiệu đỏ **Blocked** trong danh sách issue | Issue này phải chờ issue khác xong. **Còn Blocked thì chưa được bắt đầu.** Huy hiệu tự mất khi issue chặn được đóng |
| **Parent / Liên kết** | Dòng chữ cuối nội dung issue: `Parent: PB-02 (#4)` | Bản ghi bằng chữ của quan hệ cha–con, để người và agent đọc nhanh |
| **Nghiệm thu** | Danh sách ô `- [ ]` trong issue | Tiêu chí để task được coi là xong |

Nội dung một issue Task luôn có các mục: **Công việc**, **Thông tin** (mã, sprint, PB, người làm, ước tính), **Nghiệm thu**, **Phụ thuộc**, dòng **Parent**. Tạo issue mới bằng nút **New issue** và chọn mẫu **Task** hoặc **User Story**.

### 2.2 Board (Project "Quản lý Hợp đồng - Sprint1")

```
Blocked  ⇄  To Do  →  In Progress  →  In Review  →  Done
```

| Chuyển cột | Ai làm |
|---|---|
| To Do → Blocked | **Bạn kéo thủ công** khi issue còn issue chặn đang mở (có huy hiệu **Blocked**) |
| Blocked → To Do | **Bạn kéo thủ công** khi mọi issue chặn đã đóng. Người đóng issue chặn sẽ báo bạn (cuối mục 2.3) |
| To Do → In Progress | **Bạn kéo thủ công** khi bắt đầu làm, đồng thời tự assign issue cho mình |
| In Progress → In Review | **Bạn kéo thủ công** ngay khi mở PR (kể cả PR Draft) |
| → Done | **Tự động** khi issue được đóng |

- **Trạng thái chỉ nằm trên board.** Không ghi "Đang làm" hay "Xong" trong nội dung issue.
- **Cột Blocked phải kéo thủ công**, còn **huy hiệu Blocked** trong danh sách issue thì GitHub tự hiện và tự gỡ khi issue chặn được đóng. Nếu hai thứ lệch nhau thì tin huy hiệu, rồi kéo thẻ cho khớp.

### 2.3 Issue được đóng như thế nào

| Trường hợp | Cách đóng |
|---|---|
| **Task code, 1 PR** (thường gặp nhất) | Ghi `Closes #<số issue>` trong mô tả PR. Khi PR **merge**, issue **tự đóng** (Completed) và board tự chuyển sang Done. Không đóng thủ công |
| **Task có 2 PR trở lên** | Nên tách thành task con (TASK-07.1, TASK-07.2), mỗi task con một PR. Nếu vẫn dùng chung một issue: các PR trước ghi `Part of #<số>`, **chỉ PR cuối** ghi `Closes #<số>`. Issue chỉ đóng khi PR cuối merge |
| **Task không có code** (đặc tả UC, sơ đồ, ERD, Figma… làm trên Drive) | Tự đóng: dán link sản phẩm vào comment, tick các ô nghiệm thu, bấm **Close issue → Close as completed** |
| **Task bị hủy** | **Close as not planned** và ghi một dòng lý do trong comment. PR liên quan (nếu có) đóng luôn, không merge |
| **User Story** | **Không tự đóng** khi các task con xong. Người phụ trách sprint đóng tay sau khi đã chạy thử trên `main` và thấy đủ điều kiện nghiệm thu |
| **Task bị đóng nhầm khi chưa merge** | Bấm **Reopen** để mở lại; board tự đưa về In Progress |

Khi task của bạn xong, mở mục **Relationships** xem nó đang **chặn** issue nào, rồi **báo ngay** người phụ trách issue đó. Nếu issue đó không còn issue chặn nào khác đang mở, họ kéo thẻ từ **Blocked** về **To Do** và bắt đầu làm.

---

## 3. Implement một task code: từ issue đến merge

### 3.1 Toàn bộ quy trình

```
Nhận issue ─► kiểm tra Blocked ─► tạo branch ─► code + test ─► commit/push
   ─► mở PR Draft ─► tự review ─► Ready for review ─► reviewer approve ─► Squash and merge
   ─► issue tự đóng, board sang Done ─► xoá branch, báo người đang chờ
```

### 3.2 Từng bước

**① Nhận issue.** Kiểm tra issue **không còn huy hiệu Blocked**. Còn thì kéo thẻ sang cột **Blocked**, báo người phụ trách issue đang chặn, và chờ. Hết chặn thì tự assign và kéo thẻ sang **In Progress**.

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

**⑤ Kiểm tra như CI ở máy** (lệnh có trong README, mục "Kiểm tra trước khi mở PR"): `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test`, `npm run build`.

**⑥ Mở Pull Request.** Sau khi push, GitHub hiện nút **Compare & pull request**. Nếu không thấy, vào tab **Pull requests → New pull request** và chọn branch của bạn.
- **Tiêu đề:** `Task-06 feat: add create customer form`
- **Mô tả:** điền theo mẫu có sẵn. **Bắt buộc** có dòng `Closes #14` (số `#` thật của issue).
- Chọn **Create draft pull request**, rồi kéo thẻ issue sang **In Review**.

**⑦ Tự review** tab **Files changed**. Bạn phải giải thích được mọi dòng, **kể cả code do AI viết**. Xong thì bấm **Ready for review** và chọn **Reviewers** (ít nhất 1 người).

**⑧ Review.**
- Reviewer comment vào từng dòng code. Bạn sửa, push lên **cùng branch**, rồi reply dưới comment (ví dụ `done in a1b2c3d`).
- **Chỉ reviewer** được bấm *Resolve conversation*.
- Nên review trong vòng 2 ngày.

**⑨ Merge.** Chỉ **chủ PR** bấm merge, khi đủ cả ba điều kiện: mọi reviewer đã approve, mọi conversation đã resolve, CI xanh.
- Chọn **Squash and merge**. Commit message là tiêu đề PR, ô mô tả để trống.
- Issue tự đóng, board tự chuyển sang Done.
- Bấm **Delete branch**, rồi báo người đang bị task này chặn.

> Repo không bật được tính năng chặn merge (gói GitHub miễn phí), nên GitHub **vẫn cho bấm merge** dù chưa đủ điều kiện. Mỗi người tự giữ kỷ luật.

### 3.3 Làm việc với AI agent

- **Agent tự nạp context.** Claude Code tự đọc `CLAUDE.md`; Antigravity, Copilot, Codex, Cursor tự đọc `AGENTS.md`, và hai file này trỏ cùng một nội dung. Từ đó agent biết phải đọc `CONTEXT.md`, các ADR, `docs/deferred.md` và `CONTRIBUTING.md` vào đúng lúc cần. Bạn không cần dán context vào prompt.
- **Cách giao việc:** chỉ cần nói *"Làm issue #14"*. Agent làm theo mục **"Khi nhận một task"** trong `AGENTS.md`:
  1. Đọc issue và US cha bằng `gh`.
  2. Dừng lại nếu issue còn Blocked.
  3. Nạp thuật ngữ và các ADR liên quan.
  4. Tạo branch.
  5. Code kèm test.
  6. Chạy các check như CI.
  7. Mở PR Draft.
- **Agent đọc code trực tiếp trong repo.** Các mẫu nên chỉ cho agent khi cần: module `backend/src/Qtkd.Api/Identity/` (entity, cấu hình bảng, controller, `IdentityModule.cs`), test `backend/tests/Qtkd.Api.Tests/`, và danh sách trang `frontend/src/routes.jsx`.
- **Bạn vẫn là tác giả.** Đọc lại toàn bộ diff trước khi chuyển sang Ready for review. Commit và PR **không có** dòng đồng tác giả AI hay "Generated with...".
- **Việc phát sinh ngoài issue:** ghi vào `docs/deferred.md` hoặc đề xuất issue mới, không làm luôn trong PR đang làm.

### 3.4 Khi bị vướng

| Tình huống | Làm gì |
|---|---|
| Issue của bạn bị Blocked | Kéo thẻ sang cột **Blocked**. Xem issue đang chặn trong Relationships, **nhắn và hối thúc** người phụ trách issue đó |
| Không chắc yêu cầu nghiệp vụ | Đọc US cha và `CONTEXT.md`, rồi hỏi trong comment của issue |
| Muốn làm khác một ADR | Không tự làm khác. Nêu ý kiến với nhóm; nếu nhóm đồng ý thì viết ADR mới |
| CI đỏ | Mở check bị đỏ trong PR để xem log, sửa rồi push lại. Không request review khi CI còn đỏ |
| Conflict ở code của người khác | Liên hệ người đó để cùng xử lý, hoặc tự sửa rồi nhờ họ review lại |
