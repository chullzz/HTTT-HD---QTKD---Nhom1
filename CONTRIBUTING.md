# Hướng dẫn đóng góp

Tài liệu này quy định quy trình làm việc chung của nhóm, từ lúc nhận issue trên GitHub cho tới khi issue được đóng. Áp dụng cho mọi thay đổi nằm trong repo: code, và cả tài liệu như đặc tả UC (`docs/suc/`), sequence diagram (`docs/sequence-diagram/`, ví dụ TASK-15 → TASK-22 qua PR #107–#116), thiết kế và ADR. Tài liệu nằm ngoài repo (ERD, Figma) làm và submit trên Drive theo phân công trong Sprint Plan, vẫn tạo issue để theo dõi trên Board.

Mọi thành viên đều phải tuân thủ quy trình này.

- Repo: https://github.com/chullzz/HTTT-HD---QTKD---Nhom1
- Board: https://github.com/users/chullzz/projects/5

## Mục lục

- [Mô hình phát triển: Trunk-Based Development (TBD)](#mô-hình-phát-triển-trunk-based-development-tbd)
- [Tổng quan quy trình](#tổng-quan-quy-trình)
- [Bước 1: Nhận issue trên GitHub](#bước-1-nhận-issue-trên-github)
- [Bước 2: Tạo branch từ `main`](#bước-2-tạo-branch-từ-main)
- [Bước 3: Code và commit](#bước-3-code-và-commit)
- [Bước 4: Đẩy branch lên remote](#bước-4-đẩy-branch-lên-remote)
- [Bước 5: Đồng bộ với `main`](#bước-5-đồng-bộ-với-main)
- [Bước 6: Mở Pull Request](#bước-6-mở-pull-request)
- [Bước 7: Review](#bước-7-review)
- [Bước 8: Merge](#bước-8-merge)
- [Bước 9: Dọn dẹp và đóng issue](#bước-9-dọn-dẹp-và-đóng-issue)
- [Phụ lục: Cấu hình repo cần bật (dành cho admin)](#phụ-lục-cấu-hình-repo-cần-bật-dành-cho-admin)

---

## Mô hình phát triển: Trunk-Based Development (TBD)

Nhóm áp dụng **Trunk-Based Development**: **trunk của repo là nhánh `main`** - thành viên làm việc trên các **short-lived branch** tách từ `main`, merge lại ngay sau khi hoàn thành.

- `main` luôn ở trạng thái **sẵn sàng demo** tại mọi thời điểm.
- Nhóm **demo trực tiếp từ `main`** vào cuối mỗi sprint (Sprint Review) mà không cần branch riêng để "ổn định hoá" trước demo.
- Không commit trực tiếp lên `main` - mọi thay đổi đều đi qua Pull Request.

> Repo đang ở chế độ private trên gói GitHub Free nên **không bật được branch protection**: GitHub sẽ không tự chặn push thẳng lên `main` hay chặn merge khi thiếu approve. Các quy tắc dưới đây vì vậy dựa vào **kỷ luật của từng thành viên**.

---

## Tổng quan quy trình

| Bước | Việc cần làm | Kết quả |
|------|--------------|---------|
| 1 | Nhận issue trên GitHub, kiểm tra issue không còn huy hiệu **Blocked**, tự assign, chuyển `To Do` → `In Progress` trên board | Issue ở cột `In Progress` |
| 2 | Cập nhật `main`, tách branch mới | Branch ngắn hạn theo đúng quy ước tên |
| 3 | Code và commit | Các commit nhỏ (khuyến khích), message dạng `Task-<mã-task> <type>: <mô tả tiếng Anh>` |
| 4 | Push branch lên remote | Branch đã có trên GitHub |
| 5 | Rebase `main` mới nhất vào branch và xử lý hết conflict | Branch không còn lệch `main`, hết conflict |
| 6 | Mở Pull Request (có `Closes #<số issue GitHub>`), chuyển issue sang `In Review`, **tự review lại toàn bộ diff**, chuyển **Ready for review** | PR đúng định dạng tiêu đề, đã điền template, chủ PR hiểu rõ mọi thay đổi |
| 7 | Request review, sửa theo góp ý | Đủ approve, mọi conversation đã resolve, CI pass |
| 8 | **Squash and merge** vào `main` | `main` có thêm đúng 1 commit; issue tự đóng và tự sang `Done` |
| 9 | Xoá branch (remote + local nếu muốn), báo người đang bị issue này block | Branch đã dọn, người bị block biết để bắt đầu |

---

## Bước 1: Nhận issue trên GitHub

Các cột (status) trên board:

```
To Do → In Progress → In Review → Done
```

| Chuyển status | Ai làm |
|---------------|--------|
| `To Do` → `In Progress` | **Tự chuyển thủ công** khi bắt đầu làm (issue không còn bị block) |
| `In Progress` → `In Review` | **Tự chuyển thủ công** ngay khi mở PR (kể cả Draft) |
| `In Review` → `Done` | **Tự động**: PR merge vào `main` → issue được đóng nhờ `Closes #<số>` → board chuyển sang `Done` |

### Issue bị block

Quan hệ chặn **chỉ ghi ở một nơi**: tính năng **Relationships → Blocked by** ngay trên trang issue (issue này đang chờ issue nào). GitHub tự hiện **huy hiệu Blocked** cho issue đó và tự gỡ khi mọi issue chặn đã đóng. Board **không có cột `Blocked`**; issue bị block vẫn nằm ở `To Do`. Không ghi số issue chặn bằng chữ trong body issue.

Quy tắc:

- Issue bị block **không được bắt đầu** khi còn ít nhất một issue chặn nó chưa `Done`.
- Nếu issue của mình đang bị block, chủ động **liên hệ và hối thúc người đảm nhận issue đang chặn** để họ hoàn thành sớm, tránh ngồi chờ bị động (xem chiều ngược lại ở [Bước 9, mục "Báo người đang chờ"](#báo-người-đang-chờ)).

### Issue bị hủy

Không làm nữa thì **Close issue với lý do "Not planned"** và ghi một dòng giải thích trong comment. PR tương ứng (nếu có) cũng đóng lại mà không merge.

### Quy tắc

- Mỗi phần công việc đều phải có **issue trên GitHub** trước khi bắt đầu code. Tạo issue bằng nút **New issue** và chọn template **User Story** hoặc **Task** để có đủ các mục chuẩn của loại issue đó.
- Issue task gắn với User Story theo hai cách cùng lúc: dòng `Parent: PB-xx (#n)` trong body (cho người và agent đọc) **và** gắn làm **sub-issue** của issue `[US] PB-xx` (mục Sub-issues, để board hiện tiến độ). Task con (ví dụ `TASK-07.2`) là sub-issue của task cha. Task tài liệu áp dụng cho nhiều PB thì chỉ ghi dòng `Liên kết: PB-01 (#3), ...`.
- Khi task cần tài liệu nghiệp vụ hoặc thiết kế chi tiết, dẫn đúng phần trong `CONTEXT.md`, `docs/adr/` hoặc tài liệu liên quan trong `docs/`. Công việc và điều kiện nghiệm thu được duy trì trên issue theo [ADR 0007](docs/adr/0007-nguon-yeu-cau-va-tai-lieu-du-an.md).
- **Trạng thái chỉ ghi ở cột Status trên board**, không ghi trong body issue (không có cột "Trạng thái", "Đã làm" trong bảng Thông tin) để không có hai nơi lệch nhau.
- **Độ ưu tiên** của User Story ghi bằng label `priority: cao` / `priority: trung bình` / `priority: thấp`, theo cột Ưu tiên của Product Backlog.
- Khi bắt đầu làm, **tự assign** issue cho mình. Người được assign là **người đảm nhận** issue (chính là cột "Người thực hiện" trong bảng Thông tin của issue).
- Nếu issue có khối lượng lớn, chủ động **tách thành nhiều issue/branch nhỏ**. PR nhỏ giúp reviewer đọc nhanh, review chính xác hơn và hạn chế conflict.

### Tạo issue từ Sprint Plan

Nguồn là file `SprintPlan_NEW.xlsx` trên Drive (sheet Product Backlog và Sprint Backlog). **Sau khi tạo, issue là nguồn chuẩn của công việc và nghiệm thu** ([ADR 0007](docs/adr/0007-nguon-yeu-cau-va-tai-lieu-du-an.md)). Muốn đổi nghiệm thu thì sửa issue; sheet chỉ cập nhật trạng thái và giờ làm.

Với mỗi task:

- Dùng template Task. Tiêu đề `[TASK-xx] <công việc>`; chép cột "Vướng mắc / Ghi chú" vào dòng "Ghi chú từ Sprint Backlog".
- Dòng `Parent: PB-xx (#n)`, hoặc `Liên kết: ...` với task áp dụng nhiều PB. Gắn làm sub-issue của `[US] PB-xx`.
- Chép điều kiện nghiệm thu của PB vào mục Nghiệm thu, chi tiết thêm nếu cần.
- Điền khối **Tài liệu**: lấy UC, mã rule, sequence diagram và ADR/thiết kế từ [bảng truy vết yêu cầu](docs/requirements-traceability.md).
- Đặt phụ thuộc bằng Relationships → Blocked by.
- ADR chưa có thì ghi "đề xuất ADR mới". Số ADR chỉ được cấp khi PR merge (xem [Bước 5](#số-adr)).

---

## Bước 2: Tạo branch từ `main`

Luôn tách branch từ `main` **mới nhất**, không tách từ branch của người khác:

```bash
git checkout main
git pull origin main
git checkout -b Task-06-add-create-customer-form
```

> **Mẹo:** Trên trang issue, khung bên phải có mục **Development → Create a branch**. GitHub tự sinh tên branch từ số và tiêu đề issue, đồng thời tự liên kết branch với issue. Tên GitHub sinh ra dùng số `#` và tiêu đề tiếng Việt, nên hãy **sửa lại toàn bộ tên** theo quy tắc bên dưới (mã TASK + mô tả tiếng Anh) trước khi bấm tạo.

### Quy tắc đặt tên branch

```
Task-<mã-task>-<mô-tả-ngắn-gọn>
```

| Thành phần | Mô tả |
|------------|-------|
| `Task` | Tiền tố cố định |
| Mã task | Mã TASK trong tiêu đề issue, **không phải** số `#` của GitHub. Ví dụ issue `#14` có tiêu đề `[TASK-06] ...` thì dùng `06`. Sub-task dùng dấu chấm như trong tiêu đề, ví dụ `07.2` cho `[TASK-07.2]` |
| Mô tả ngắn gọn | Kebab-case, mô tả công việc |

**Ví dụ:** `Task-06-add-create-customer-form`, `Task-07.2-add-contract-form`

- Tiền tố `Task-` viết hoa chữ T, chữ còn lại thường.
- Phần mô tả viết chữ thường, không dùng khoảng trắng.
- **Tên branch phải viết bằng tiếng Anh** (không dùng tiếng Việt có dấu hoặc không dấu).
- Mỗi branch gắn với **một issue** và chỉ giải quyết **một mục tiêu**.
- Branch phải **ngắn hạn** - tính từ lúc tách ra tới lúc merge vào `main` càng ngắn càng tốt. Việc xoá branch **sau khi** merge xem [Bước 9](#bước-9-dọn-dẹp-và-đóng-issue).

---

## Bước 3: Code và commit

```bash
git add <file>                  # stage từng file
git add .                       # stage toàn bộ thay đổi
git commit -m "Task-06 feat: add create customer form"
```

### Quy tắc commit

- Commit message theo **cùng định dạng với tiêu đề PR** ([Bước 6](#bước-6-mở-pull-request)):

  ```
  Task-<mã-task> <type>: <mô tả ngắn gọn bằng tiếng Anh>
  ```

  Ví dụ: `Task-06 feat: add create customer form`, `Task-01.1 docs: add domain glossary, ADRs and deferred items`. `<mã-task>` giống tên branch; `<type>` lấy trong bảng type ở Bước 6. Nhờ vậy danh sách commit trong PR cho biết ngay mỗi commit thuộc task nào và là loại thay đổi gì.
- Trên **nhánh riêng**, có thể commit bao nhiêu tuỳ thích - các commit sẽ được gộp lại khi squash merge.
- Commit theo từng phần việc nhỏ, tránh dồn toàn bộ thay đổi vào một commit khổng lồ (khuyến khích).
- **Không commit file nhạy cảm** (`.env`, connection string có mật khẩu, key, token) và file build/artifact (`bin/`, `obj/`, `node_modules/`, `dist/`).
- **Không để lại dấu vết AI trong commit**: dù dùng AI hỗ trợ viết code, commit message không được có trailer đồng tác giả kiểu `Co-Authored-By: Claude ...` hay `Co-authored-by: Copilot ...`, cũng không có dòng "Generated with ...". Tác giả commit luôn là thành viên. Nhiều công cụ AI tự thêm các dòng này khi tạo commit, nên đọc lại message trước khi push, và dặn agent không thêm (xem `AGENTS.md`). Đồng tác giả là người thì vẫn được ghi.
  - Kiểm tra ở máy: `node .github/scripts/check-ai-attribution.mjs origin/main HEAD`.
  - Gỡ khỏi commit cuối: `git commit --amend`, xóa dòng đó. Gỡ khỏi commit cũ hơn: `git rebase -i origin/main`, đổi `pick` thành `reword` cho commit đó. Rồi `git push --force-with-lease` ([Bước 5](#bước-5-đồng-bộ-với-main)).

---

### Code và kiểm thử

Đối chiếu thay đổi với từng điều kiện nghiệm thu của task, PB liên quan và các mã business rule của đề bài. Với logic backend, mỗi điều kiện nghiệm thu và business rule liên quan phải có test tự động trong cùng PR. Business rule và luồng phê duyệt được kiểm thử tích hợp trên PostgreSQL thật, dùng database test riêng qua `ConnectionStrings__Test` để kiểm tra cả ràng buộc và giao dịch của database.

Review PR chỉ ra được code hoặc test đáp ứng từng điều kiện nghiệm thu. Các lệnh kiểm tra trước PR được duy trì trong `README.md`; tiêu chí nghiệm thu giao diện theo `DESIGN.md` và issue liên quan.

### Duy trì tài liệu bối cảnh

Mỗi loại thông tin có một nguồn chuẩn theo [ADR 0007](docs/adr/0007-nguon-yeu-cau-va-tai-lieu-du-an.md). Để các nguồn không cũ dần và ít conflict:

- PR chỉ sửa **mục của module mình** trong `CONTEXT.md` và `docs/deferred.md`; không sắp xếp lại mục của module khác.
- `CONTEXT.md` giữ thuật ngữ, tên trong code, trạng thái và quy tắc bền vững. Được dẫn mã rule (CTR/PRC/PAY/APR), UC hoặc PB làm nguồn gốc. Công việc và trạng thái theo dõi trên issue/PR. Cách kiểm thử, kết quả và ảnh minh họa của task code ghi trong PR.
- Việc hoãn đã giải quyết thì **xóa** khỏi `docs/deferred.md` trong PR giải quyết nó; quyết định rút ra chuyển sang ADR hoặc `CONTEXT.md`.
- Khái niệm, quyết định hay việc phát sinh khi làm task ghi theo bảng [Ghi vào đâu](AGENTS.md#ghi-vào-đâu) trong `AGENTS.md`, áp dụng cho cả thành viên và agent.
- Cuối sprint, task kiểm thử cập nhật cột Task, Test, Trạng thái của bảng truy vết và dọn `docs/deferred.md`. Lịch sử kịch bản, ảnh và kết quả demo lưu tại `docs/testing/sprint-<n>/`, gắn với commit đã demo. Bộ E2E hiện tại và hướng dẫn chạy đặt trong `tests/e2e/`.
- Trước khi tạo issue cho sprint mới, bổ sung vào `CONTEXT.md` thuật ngữ của các module sprint đó sẽ làm.

## Bước 4: Đẩy branch lên remote

```bash
git push -u origin Task-06-add-create-customer-form   # lần đầu tiên
git push                                         # các lần sau
```

Nên push sớm và push thường xuyên để công việc không nằm hết ở máy local.

---

## Bước 5: Đồng bộ với `main`

Trước khi mở PR (và trước khi merge), branch phải được đồng bộ với `main` mới nhất. Nhóm **chỉ dùng `rebase`**, **không dùng `git merge`** để đồng bộ - mục đích là giữ lịch sử tuyến tính, sạch sẽ, không có commit merge rác trong branch.

Đứng ngay tại branch của mình và chạy:

```bash
git pull --rebase origin main
```

Sau khi rebase, lịch sử branch đã bị viết lại nên cần force push (chỉ dùng trên nhánh riêng của mình, **không bao giờ** dùng trên `main`):

```bash
git push --force-with-lease
```

> Dùng `--force-with-lease` thay vì `--force`: nếu có người khác vừa push lên cùng branch, lệnh sẽ dừng lại thay vì ghi đè mất commit của họ.

> **Lưu ý:** `git merge main` bị cấm trong quy trình của nhóm. Nếu lỡ tay merge, hãy gỡ commit merge ra rồi rebase lại.

### Khi có conflict

Quy ước của nhóm: nếu conflict nằm ở phần code của người khác, hãy **liên hệ người đó để cùng xử lý**, hoặc tự xử lý rồi **nhờ họ review lại**, tránh làm sai logic có sẵn.

### Conflict ở migration (backend)

Mỗi lần chạy `dotnet ef migrations add`, EF Core sửa file `backend/src/Qtkd.Api/Migrations/AppDbContextModelSnapshot.cs` (bản chụp toàn bộ schema). Hai PR cùng thêm migration thì PR merge sau **chắc chắn conflict** ở file này. **Không sửa tay** file snapshot; làm theo các bước sau:

```bash
git pull --rebase origin main
# Mỗi lần rebase dừng vì conflict trong thư mục Migrations/:
git checkout --ours backend/src/Qtkd.Api/Migrations/AppDbContextModelSnapshot.cs   # lấy bản của main
git rm backend/src/Qtkd.Api/Migrations/*_<TenMigrationCuaBan>*.cs                  # bỏ migration của mình
git add backend/src/Qtkd.Api/Migrations
git rebase --continue

# Sau khi rebase xong: tạo lại migration trên nền schema mới của main
cd backend
dotnet ef migrations add <TenMigrationCuaBan> --project src/Qtkd.Api
dotnet test
git add src/Qtkd.Api/Migrations
git commit -m "Task-<mã-task> chore: regenerate migration after rebase"
git push --force-with-lease
```

> Trong lúc rebase, `--ours` là phía `main` (ngược với lúc merge). Nếu database `qtkd_dev` trên máy đã áp migration cũ của mình, xoá nó (`dotnet ef database drop --project src/Qtkd.Api`) rồi chạy lại backend để tự tạo lại.

Để ít gặp trường hợp này: **mỗi PR tối đa một migration**, và tạo migration ở cuối, ngay trước khi mở PR (lúc schema của mình đã ổn định).

### Số ADR

Số ADR được cấp **theo thứ tự merge**. Lúc viết, đặt số kế tiếp trên `main` hiện tại. Khi rebase mà `main` đã có ADR cùng số, PR merge sau đổi sang số kế tiếp, đổi tên file và sửa mọi chỗ trích số đó (CONTEXT.md, deferred.md, mô tả PR, tiêu đề hoặc nội dung issue).

---

## Bước 6: Mở Pull Request

### Tiêu đề PR

```
Task-<mã-task> <type>: <mô tả ngắn gọn>
```

| Type | Ý nghĩa |
|------|---------|
| `feat` | Thêm tính năng mới |
| `fix` | Sửa lỗi |
| `docs` | Thay đổi tài liệu |
| `style` | Định dạng code (không đổi logic) |
| `refactor` | Tái cấu trúc code |
| `test` | Thêm hoặc sửa test |
| `chore` | Bảo trì, cấu hình, dependency |
| `perf` | Cải thiện hiệu năng |
| `ci` | Thay đổi CI/CD |

**Ví dụ:** `Task-06 feat: add create customer form`, `Task-07.2 feat: add contract form`

> **Lưu ý:** Phần `<mô tả ngắn gọn>` trong tiêu đề PR phải viết bằng **tiếng Anh**. Tiêu đề PR sẽ trở thành commit message trên `main` sau khi squash merge, nên hãy viết cho rõ nghĩa.

### Nội dung PR

Điền đầy đủ template PR (`.github/pull_request_template.md`): issue liên quan, loại thay đổi, thay đổi gì, vì sao, cách giải quyết, tài liệu đã cập nhật (liệt kê đủ file `.md` đã sửa), cách kiểm thử (nếu có thay đổi code), ảnh chụp màn hình (nếu có thay đổi giao diện) và checklist.

**Bắt buộc** có dòng `Closes #<số issue GitHub>` trong nội dung PR. Ở đây dùng số `#` của GitHub, không dùng mã TASK: ví dụ PR `Task-06 feat: ...` cho issue `#14` ghi `Closes #14`. Dòng này liên kết PR với issue, và khi PR được merge thì GitHub tự đóng issue, board tự chuyển sang `Done`.

> **Lưu ý:** Có thể dùng AI hỗ trợ soạn tiêu đề và mô tả PR, nhưng chủ PR phải **đọc lại toàn bộ trước khi chuyển PR sang Ready for review**, đảm bảo nội dung phản ánh đúng và đầy đủ thay đổi thực tế.

> **Lưu ý:** Mô tả PR cũng không được có dòng `Generated with ...` hay `Co-authored-by` của công cụ AI (công cụ AI hay tự thêm khi soạn mô tả). Xóa các dòng này trước khi mở PR. Check **No AI attribution** chạy lại mỗi lần sửa mô tả và báo đỏ nếu còn.

### Kích thước PR

PR càng nhỏ càng tốt, xem quy tắc tách nhỏ issue/branch ở [Bước 1](#bước-1-nhận-issue-trên-github).

### Tự review trước khi chuyển sang Ready for review

**Bắt buộc: chủ PR phải tự review lại toàn bộ diff của mình trước khi chuyển PR sang Ready for review.** Đây không phải là bước hình thức - đây là điều kiện tiên quyết.

Mở tab **Files changed** và đọc lại từng dòng thay đổi như thể đang review code của người khác. Chủ PR phải **giải thích được mọi dòng trong diff**: dòng đó làm gì, tại sao cần có, tại sao làm theo cách đó.

Điều này áp dụng cho cả code do AI sinh ra: dùng AI hỗ trợ thì được, nhưng **không được để lại trong diff đoạn code mà mình chưa đọc kỹ và chưa hiểu**, kiểu thấy "chạy được" nên giữ lại.

### Draft và Ready for review

Reviewer chỉ bắt đầu review khi PR ở trạng thái **Ready for review**.

Trong lúc chưa tự review xong, để PR ở trạng thái **Draft** để tránh reviewer vào xem nhầm lúc chưa sẵn sàng.

**Chỉ chủ PR** mới được chuyển qua lại giữa **Draft** và **Ready for review**. Người khác (kể cả reviewer) không tự ý chuyển trạng thái PR của người khác theo cả hai chiều, vì chỉ chủ PR mới biết PR đã thực sự sẵn sàng hay chưa.

Ngay khi mở PR (kể cả Draft), chủ PR chuyển issue sang `In Review` trên board ([Bước 1](#bước-1-nhận-issue-trên-github)).

---

## Bước 7: Review

### Điều kiện request review

Chỉ được request review khi PR đã thoả **cả ba** điều kiện sau:

- **PR đang ở trạng thái Ready for review.** Không request review khi PR còn ở Draft ([Bước 6](#bước-6-mở-pull-request)).
- **CI pass toàn bộ.** Không request review khi còn check đỏ - reviewer không phải người đi sửa lỗi build hay test hộ.
- **Branch đã up to date với `main`.** Rebase `main` mới nhất vào branch và xử lý hết conflict trước ([Bước 5](#bước-5-đồng-bộ-với-main)).

Nếu trong lúc chờ review mà `main` đã tiến lên hoặc CI chuyển sang đỏ, chủ PR chủ động rebase và sửa cho xanh lại, không để reviewer phải chờ.

### Tự gán reviewer

Khi PR được mở ở trạng thái **Ready for review**, hoặc chuyển từ Draft sang Ready, mà **chưa có reviewer**, workflow `.github/workflows/auto-assign-reviewer.yml` tự request một thành viên trong `.github/reviewers.txt`: người đang có ít review chờ nhất trên các PR đang mở, hoà thì chọn ngẫu nhiên, và không bao giờ là chủ PR. Mục đích là PR không nằm im vì chưa ai nhận.

- PR đã có reviewer, hoặc đã có người review, thì workflow không làm gì. PR Draft cũng không bị gán.
- Người được tự gán là reviewer như mọi reviewer khác: phải approve thì PR mới được merge ([Bước 8](#bước-8-merge)). Nếu chủ PR đã tìm được người phù hợp hơn, bỏ người được gán trong mục Reviewers của PR rồi request người đó; workflow không gán lại.
- Thêm hoặc bớt thành viên: sửa `.github/reviewers.txt` bằng một PR. Workflow chạy từ `main` nên thay đổi chỉ có hiệu lực sau khi merge. Người trong danh sách phải có quyền Write trên repo.

### Với chủ PR

- **Chọn reviewer hợp lý**, tối thiểu **1 người**. Lưu ý mọi reviewer đều phải approve thì PR mới được merge ([Bước 8](#bước-8-merge)).
- Chủ động **request reviewer** ngay khi PR chuyển sang **Ready for review**, không chờ người khác tự vào xem.
- Sửa theo góp ý thì push commit mới lên cùng branch (không cần tạo PR mới).
- Nếu đã quá thời hạn review khuyến nghị (2 ngày) mà chưa nhận được phản hồi, chủ động **nhắc lại reviewer** để tránh PR bị treo quá lâu.

### Với reviewer

- **Bắt buộc review** PR khi được request. Nếu thấy việc mình được request review là không hợp lý, **nêu ý kiến** với chủ PR, không im lặng và bỏ qua không review.
- Chủ động **sắp xếp thời gian review sớm nhất có thể** ngay khi được request, để branch không bị giữ lâu, đúng tinh thần short-lived branch và giúp PR được merge sớm. Nên review xong **trong vòng 2 ngày** kể từ khi được request.
- Để lại comment cụ thể, gắn với dòng code cần góp ý.
- Đối chiếu thay đổi với **điều kiện nghiệm thu** trong User Story (issue `[US] PB-xx`) mà task thuộc về, không chỉ xem code có chạy hay không.
- Chỉ approve khi đã hiểu rõ chủ PR đang làm gì và đồng ý với thay đổi cũng như hướng triển khai đó.
- Có thể dùng AI hỗ trợ quá trình review và gợi ý nội dung comment, nhưng phải **tự đánh giá gợi ý đó có hợp lý không trước khi đăng comment** - không copy-paste nguyên văn suggestion của AI khi chưa hiểu rõ.
- Khi được chủ PR nhắc lại vì review trễ hẹn, **giữ thái độ tích cực, không xem đó là sự làm phiền** - review sớm giúp đảm bảo tiến độ chung của cả nhóm không bị đình trệ.

### Resolve conversation

Nút **Resolve conversation** đánh dấu một luồng comment đã được xử lý xong. Quy ước của nhóm:

- **Chỉ reviewer - người để lại comment - mới được bấm Resolve conversation.** Chủ PR không tự resolve comment của người khác.
- Chủ PR sửa xong thì **reply ngay dưới comment đó** để reviewer biết (ví dụ: `done in a1b2c3d`, hoặc mô tả ngắn cách đã xử lý).
- Nếu không đồng ý với góp ý, chủ PR reply nêu rõ lý do và **để nguyên thread mở** cho tới khi hai bên thống nhất.
- Reviewer khi quay lại xem: thread nào đã đồng ý với cách xử lý thì bấm resolve, thread nào chưa ổn thì reply tiếp.

Mỗi comment chưa resolve đều phải ở một trong hai trạng thái rõ ràng: **đã có commit sửa** hoặc **đã có reply của chủ PR**. Không để comment nào bị bỏ trống, không hồi đáp.

### Push commit mới lên PR đang chờ review

Trước khi push commit mới lên PR đang ở trạng thái **Ready for review**, chủ PR phải chắc chắn **mọi comment chưa resolve đều đã được xử lý** theo quy ước ở trên.

Nếu chưa xử lý xong mà vẫn cần push (lưu tạm công việc dở dang, còn đang sửa tiếp nhiều chỗ), hãy **chuyển PR về Draft trước khi push**. Xong hết thì chuyển lại **Ready for review** và **request review lại** bằng nút 🔄 cạnh tên reviewer hoặc nhắn trực tiếp cho reviewer để nhờ review lại.

Mục đích: mỗi lần reviewer được gọi vào là một lần PR thực sự sẵn sàng để xem, tránh việc reviewer phải đọc đi đọc lại một PR đang thay đổi liên tục.

---

## Bước 8: Merge

### Điều kiện merge

- **Tất cả reviewer** của PR phải approve, kể cả người không trực tiếp đảm nhận task nhưng chủ động yêu cầu được review.
- **Tất cả conversation trên PR phải được resolve** (xem [Bước 7](#bước-7-review)).
- **CI pass toàn bộ.** CI chạy trên mọi PR, gồm 4 check. Ba check đầu nằm trong `.github/workflows/ci.yml`, chạy cả khi push lên `main`; check thứ tư nằm trong `.github/workflows/pr-ai-attribution.yml`:
  - **Backend (.NET):** `dotnet restore --locked-mode` (thư viện phải đúng phiên bản trong `packages.lock.json`), `dotnet build`, `dotnet format --verify-no-changes` (code đúng định dạng chuẩn), `dotnet test` (chạy trên PostgreSQL thật). Mọi thành viên cài **.NET 10 SDK** (`global.json`) để build giống CI.
  - **Frontend (React):** `npm ci` (thư viện phải đúng `package-lock.json`), `npm test` và `npm run build`.
  - **Secret scan (gitleaks)** (quét bí mật): CI báo đỏ nếu commit có mật khẩu, key hoặc token. Gặp trường hợp này thì xoá bí mật khỏi lịch sử branch và **đổi mật khẩu/key đó**, vì nó đã lộ lên GitHub.
  - **No AI attribution:** báo đỏ nếu một commit của PR hoặc mô tả PR có trailer `Co-authored-by` của công cụ AI hoặc dòng "Generated with ..." ([Bước 3](#bước-3-code-và-commit)). Sửa message commit hoặc mô tả PR rồi push lại; sửa mô tả thì check tự chạy lại.
  - Cách chạy các check này ở máy: xem `README.md`, mục "Kiểm tra trước khi mở PR".
- Nhánh phải được **rebase lên `main` mới nhất** trước khi merge (xem [Bước 5](#bước-5-đồng-bộ-với-main)).

> Vì không có branch protection, GitHub **vẫn cho bấm merge** dù chưa đủ các điều kiện trên. Trách nhiệm kiểm tra thuộc về chủ PR.

### Ai được merge

- **Chỉ chủ PR** mới được nhấn nút merge trên GitHub. Reviewer chỉ **comment và approve**, không tự ý merge PR của người khác, kể cả khi PR đã đủ điều kiện merge ở trên.

### Cách merge

- **Chỉ dùng Squash and merge**: mọi commit trên branch được gộp thành **một commit** duy nhất trên `main`.
- Commit message sau squash là **tiêu đề PR**; ô **Extended description** để trống. Sau đó bấm **Confirm squash and merge**.

---

## Bước 9: Dọn dẹp và đóng issue

Sau khi PR đã merge, branch coi như xong nhiệm vụ.

- **Branch ở remote:** bấm **Delete branch** ngay trên trang PR sau khi merge (nếu repo đã bật tự xoá thì GitHub làm thay).
- **Branch ở local:** khuyến khích xoá cho gọn, nhưng không bắt buộc:

```bash
git checkout main
git pull origin main
git branch -D Task-06-add-create-customer-form    # xoá branch ở local
```

> **Vì sao là `-D` chứ không phải `-d`:** nhóm dùng **Squash and merge**, GitHub tạo ra một commit hoàn toàn mới trên `main` chứ không giữ lại các commit của branch. Git vì thế không nhận ra branch đã được merge và `git branch -d` sẽ báo `error: the branch 'Task-06-...' is not fully merged`. Chỉ dùng `-D` sau khi đã chắc chắn PR đã merge thành công.

### Đóng issue

Issue đóng thì board tự chuyển thẻ sang `Done` (workflow **Item closed**, xem Phụ lục). Cách đóng theo từng loại:

| Trường hợp | Cách đóng |
|---|---|
| **Task code, 1 PR** (thường gặp nhất) | Ghi `Closes #<số>` trong PR ([Bước 6](#bước-6-mở-pull-request)). PR merge thì issue **tự đóng**, không cần làm gì thêm |
| **Quên `Closes`** | PR đã merge mà issue vẫn mở: tự **Close as completed** và ghi số PR trong comment |
| **Task có 2 PR trở lên** | Nên tách thành task con (`TASK-07.1`, `TASK-07.2`), mỗi task con một PR. Nếu vẫn dùng chung một issue: các PR trước ghi `Part of #<số>`, **chỉ PR cuối** ghi `Closes #<số>` |
| **Task tài liệu** (làm trên Drive, không có PR) | Người đảm nhận dán link sản phẩm vào comment, tick các ô nghiệm thu, rồi **Close as completed** |
| **Task cha** (có task con, ví dụ `TASK-01` → `TASK-01.1`…) | Không PR nào đóng nó. Người đảm nhận task cha **Close as completed** khi mọi sub-issue đã đóng |
| **User Story** `[US] PB-xx` | **Không tự đóng.** Scrum Master (người điều phối sprint của nhóm) đóng tay khi (1) mọi sub-issue đã đóng và (2) đã chạy thử trên `main`, thấy đủ các ô Điều kiện nghiệm thu (tick các ô đó). Thường làm lúc kiểm thử end-to-end hoặc ngay trước Sprint Review |
| **Issue bị hủy** | **Close as not planned**, xem [Bước 1](#issue-bị-hủy) |
| **Đóng nhầm khi chưa xong** | Bấm **Reopen**; board tự đưa thẻ về `In Progress` |

### Báo người đang chờ

Mở mục **Relationships** của issue vừa xong, xem nó đang **block** những issue nào. Nếu các issue đó không còn blocker nào khác, **báo ngay cho người đảm nhận** để họ bắt tay vào làm - đây là chiều ngược lại của quy tắc hối thúc blocker ở [Bước 1](#bước-1-nhận-issue-trên-github).

---

## Phụ lục: Cấu hình repo cần bật (dành cho admin)

Các mục trong **Settings → General → Pull Requests** để quy trình trên chạy đúng:

| Mục | Giá trị |
|-----|---------|
| Allow merge commits | Tắt |
| Allow squash merging | Bật, default message = **Pull request title** |
| Allow rebase merging | Tắt |
| Automatically delete head branches | Bật |

Trên board (Project → **⋯** → **Workflows**):

| Workflow | Kết quả |
|---|---|
| Item closed | Thẻ sang `Done` |
| Pull request merged | Thẻ sang `Done` |
| Item reopened | Thẻ về `In Progress` |
| Auto-add to project (lọc `is:issue`) | Issue mới tự vào board |
| Item added to project | Thẻ mới vào cột `To Do` |
