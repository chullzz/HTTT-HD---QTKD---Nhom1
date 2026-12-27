# Kết quả kiểm thử chức năng TASK-72: Quy trình duyệt, Phụ lục, Cổng khách hàng và Sản lượng

Nguồn yêu cầu: [TASK-72 (#196)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/196) và 16 PB liên kết. Kịch bản lấy từ [hướng dẫn Sprint 3](huong-dan-nghiem-thu.md) và [hướng dẫn Sprint 4](../sprint-4/huong-dan-nghiem-thu.md). Chạy ngày 27–28/12/2026 trên `main`; commit của từng lượt ghi ở [Cách chạy và môi trường](#cách-chạy-và-môi-trường). Task này không sửa mã nguồn.

## Kết quả

- **124 kịch bản** (111 gọi API, 13 trên giao diện): **124 đạt**, tính theo lượt chạy mới nhất của từng kịch bản. Bốn kịch bản không đạt ở lượt đầu (PB38-06, PB38-08, PB54-07, UI-13) thuộc hai lỗi đã sửa ở TASK-86.1 (#323) và TASK-90.1 (#324); chạy lại đều đạt, xem [Lỗi](#lỗi).
- **50 ô nghiệm thu: 48 đạt, 2 đạt một phần.** Hai ô đạt một phần thuộc PB-55 và PB-57, xem O1 ở [Quan sát](#quan-sát).
- Rule APR-04, CTR-07 và PAY-02 đều có kịch bản đúng và ca bị chặn, tất cả đạt.
- Test tự động tại `129e82a`: 996/996 test backend, 101 test Node và 88 test Vitest đều đạt. `dotnet build`, `dotnet format --verify-no-changes` và `npm run build` không có lỗi.

| PB | Tên | Kịch bản nghiệm thu | API đạt | Kết luận |
|---|---|---|---:|---|
| [PB-14](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/139) | Khai báo loại hồ sơ | KB-DD-01 | 6/6 | ✅ Đạt |
| [PB-15](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/140) | Tạo quy trình phê duyệt | KB-DD-03, KB-DD-04, KB-DD-06, KB-DD-08 | 10/10 | ✅ Đạt |
| [PB-16](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/141) | Khai báo bước duyệt và người duyệt | KB-DD-02, KB-DD-05 | 11/11 | ✅ Đạt |
| [PB-27](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/147) | Tạo phụ lục hợp đồng | KB-HD-04, KB-HD-05 | 7/7 | ✅ Đạt |
| [PB-28](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/148) | Sửa / hủy phụ lục chưa duyệt | KB-HD-06, KB-HD-07, KB-HD-08 | 7/7 | ✅ Đạt |
| [PB-29](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/149) | Pháp chế kiểm tra phụ lục | KB-DP-01, KB-DP-02, KB-DP-03 | 7/7 | ✅ Đạt |
| [PB-30](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/150) | Ban Giám đốc phê duyệt phụ lục | KB-DP-03, KB-DP-04 | 5/5 | ✅ Đạt |
| [PB-53](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/151) | Khách hàng xem hồ sơ chờ xử lý | KB-CK-01, KB-CK-02 | 7/7 | ✅ Đạt |
| [PB-54](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/152) | Khách hàng xác nhận hồ sơ | KB-CK-03, KB-CK-04 | 8/8 | ✅ Đạt |
| [PB-55](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/153) | Khách hàng phản hồi / đề nghị chỉnh sửa hồ sơ | KB-CK-05, KB-CK-06 | 7/7 | ⚠️ Đạt một phần (O1) |
| [PB-56](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/154) | Khách hàng tra cứu hợp đồng và phụ lục | KB-CK-07 | 7/7 | ✅ Đạt |
| [PB-57](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/155) | Khách hàng gửi đề nghị thay đổi hợp đồng | KB-CK-08, KB-CK-09 | 5/5 | ⚠️ Đạt một phần (O1) |
| [PB-35](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/158) | Ghi nhận sản lượng thực tế | KB-SL-01, KB-SL-02, KB-SL-03 | 6/6 | ✅ Đạt |
| [PB-36](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/159) | Sửa sản lượng khi kỳ chưa khóa | KB-SL-04 | 4/4 | ✅ Đạt |
| [PB-38](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/160) | Xuất bảng kê sản lượng và ghi ý kiến khách hàng | KB-SL-06, KB-SL-07, KB-SL-08 | 8/8 | ✅ Đạt |
| [PB-39](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/161) | Khóa kỳ sản lượng | KB-SL-04, KB-SL-08, KB-TT-02 | 6/6 | ✅ Đạt |

## Lỗi

Cả hai lỗi phát hiện ở các lượt chạy đến `a231bf7` và đã sửa trên `main`. Phần dưới giữ lại cách tái hiện và nguyên nhân tại thời điểm phát hiện.

### L1. Gửi bản kê đối soát kèm hạn phản hồi trả 500 (PB-38)

- **Issue:** [TASK-86.1 (#323)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/323).
- **Kịch bản:** PB38-06, PB38-08, UI-13. UC-36, KB-SL-06, KB-SL-07.
- **Cách tái hiện:** kỳ đang Báo sai → Gửi yêu cầu đối soát. Hộp thoại điền sẵn hạn phản hồi → Phát hành & Gửi đối soát. Gửi lần đầu có nhập hạn cũng gặp lỗi này (PB38-08).
- **Thực tế:** `POST /api/v1/production-periods/{id}/reconcile` trả 500. Kỳ giữ nguyên trạng thái Báo sai và phiên bản bản kê.
- **Nguyên nhân:** giao diện gửi hạn theo giờ `+07:00`, `ProductionReconciliationOperations` lưu thẳng `request.DueAt`. Cột `timestamp with time zone` chỉ nhận UTC: `Cannot write DateTimeOffset with Offset=07:00:00`.
- **Cách tránh tạm trước khi sửa:** xóa trống hạn phản hồi trước khi gửi (PB38-07 đạt).
- TASK-99 đã phát hiện lỗi này trước; lỗi vẫn còn tại `a231bf7`.
- **Chạy lại tại `14218d6`:** đạt. PB38-06, PB38-08 và UI-13 đều trả 200, hạn phản hồi lưu đúng thời điểm và hiển thị đúng giờ Việt Nam ([ảnh](evidence/task-72/ui-gui-lai-doi-soat.png)).

### L2. Khách hàng chưa xác nhận được Bảng thanh toán trên Cổng khách hàng (PB-54)

- **Issue:** [TASK-90.1 (#324)](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/324).
- **Kịch bản:** PB54-07. UC-53, KB-CK-04.
- **Cách tái hiện:** `baongoc` gửi `TT-2025-0010` cho Sotrans đối soát (chức năng của TASK-90), rồi Sotrans mở Hồ sơ chờ xử lý.
- **Thực tế:** Bảng thanh toán chuyển Chờ khách hàng đối soát và khách hàng có thông báo, nhưng hồ sơ không có trong danh sách chờ. Mở, xác nhận hoặc phản hồi đều trả 400 `customer_portal.unsupported_document_type`; khách hàng chỉ xem được ở màn hình Bảng thanh toán. Phần xác nhận Sản lượng của cùng ô nghiệm thu đạt (PB54-06).
- **Nguyên nhân:** `PortalDocumentTypes.IsSupported` chỉ nhận Hợp đồng, Phụ lục và Kỳ sản lượng; hàm lấy danh sách chờ trong `CustomerPortalDocumentService` cũng chưa có nhánh cho Bảng thanh toán.
- **Liên quan:** PB-53 (danh sách chờ thiếu Bảng thanh toán) và PB-55 (không phản hồi được Bảng thanh toán). Ở các lượt trước, kết luận của hai PB này tính theo Hợp đồng, Phụ lục và Sản lượng.
- **Cách tránh tạm trước khi sửa:** Kế toán ghi nhận thay ý kiến khách hàng (TASK-90, [#285](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/285)). Nghiệm thu của TASK-90 không gồm phần khách hàng tự xác nhận trên Cổng.
- **Chạy lại tại `14218d6`:** đạt. Sotrans thấy `TT-2025-0010` trong danh sách chờ, mở được chi tiết và tệp, báo sai rồi xác nhận sau khi `baongoc` gửi lại ([ảnh](evidence/task-72/ui-xac-nhan-bang-thanh-toan.png)). Vì vậy phần liên quan ở PB-53 và PB-55 cũng đã có.

## Quan sát

O1 làm hai ô nghiệm thu chỉ đạt một phần. Các điểm còn lại không làm sai ô nghiệm thu.

- **O1. Nhân viên Kinh doanh chưa có nơi đọc đề nghị thay đổi và phản hồi (PB-55, PB-57).** Yêu cầu được lưu, giao đúng Người phụ trách và sinh thông báo trong database (PB55-04, PB57-03). Giao diện và API nội bộ chưa có màn hình đọc thông báo hay danh sách yêu cầu này. Màn hình đọc thông báo đã được hoãn trong [deferred.md](../../deferred.md), mục Phê duyệt.
- **O2. Thông tin và tệp bắt buộc của Loại hồ sơ chưa được áp dụng khi Gửi duyệt (PB-14).** Khai báo và lưu được; việc áp dụng đã hoãn trong [deferred.md](../../deferred.md), mục Phê duyệt.
- **O3. Bảng giá mẫu `BG-2025-0009` có thời hạn vượt Hợp đồng `HD-2025-0006`.** Sửa lại Bảng giá này phải đổi ngày thì mới lưu được (PB16-09).
- **O4. Nhãn trạng thái cũ sau khi khách hàng xác nhận (UI-09).** Trang báo xác nhận thành công nhưng thẻ hồ sơ ngay bên dưới vẫn ghi "Chờ xác nhận"; Bảng thanh toán cũng vậy, vẫn ghi "Chờ đối soát bảng thanh toán". Vẫn còn tại `14218d6`. Đã ghi trong [deferred.md](../../deferred.md), mục Đăng nhập và Cổng khách hàng.
- **O5. Phụ lục mẫu dùng sai mã loại thay đổi (PB-29), đã sửa ở TASK-82.1 ([#325](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/325)).** Đến `a231bf7`, `ContractDevSeed` lưu `ExtendTerm`, `UpdatePaymentTerms`, `UpdateUnitPrice` thay vì `Term`, `PaymentTerms`, `UnitPrice`, nên khối so sánh của `HD-2025-0006-PL02` ghi "Không đổi" ở mọi dòng và `HD-2025-0006-PL01` hiện mã `UpdateUnitPrice`. Tại `14218d6`, PL02 đánh dấu đúng Thời hạn và Điều khoản thanh toán, PL01 hiện "Đơn giá, Bổ sung dịch vụ". Database Development tạo trước bản sửa phải tạo lại mới có dữ liệu đúng.

## Cách chạy và môi trường

- .NET SDK 10.0.405, PostgreSQL 17.5, Node.js 24.18.1, Chrome qua Playwright (hai lượt đầu).
- Backend chạy bằng `dotnet run` ở cổng 5080 với database riêng `qtkd_task72_run`, tạo lại trước lượt chạy cuối nên dữ liệu là bộ seed Development sạch ([mô tả](../../du-lieu-mau-dev.md)).
- Các lượt chạy:
  - `129e82a`: 109 kịch bản API, 13 kịch bản giao diện và test tự động.
  - `bbb28cc` (sau TASK-87): chạy lại 109 kịch bản API với database mới, kết quả không đổi.
  - `a231bf7` (sau TASK-95): chạy lại 13 kịch bản giao diện, PB29-01, PB29-04, PB29-05, PB29-06 và chạy mới PB29-07, PB38-08, với database mới `qtkd_task72_rerun`; dùng .NET SDK 10.0.402, PostgreSQL 18.6, Node.js 22.16.0. Kết quả các kịch bản chạy lại không đổi. Các kịch bản API còn lại và test tự động không chạy lại ở commit này.
  - `14218d6` (sau TASK-90.1): chạy lại bốn kịch bản từng không đạt, 13 kịch bản giao diện, PB29-01, PB29-04, PB29-05, PB29-06, PB29-07 và kiểm lại O5, với database mới `qtkd_task72_rerun2`, cùng phiên bản công cụ với lượt `a231bf7`. Tất cả đạt. Kết quả trong bảng của các kịch bản này lấy từ lượt này. Ảnh `ui-doi-soat-500.png` là bằng chứng của lỗi L1 trước khi sửa. Các kịch bản API còn lại không chạy lại ở commit này.
- Kịch bản API gọi HTTP thật bằng tài khoản mẫu và đọc database để kiểm chứng. Kịch bản giao diện chạy trên Vite, nối tiếp dữ liệu của lượt API.
- Test backend chia ba phần chạy song song, mỗi phần một database riêng (319 + 308 + 369).
- Kết quả "Hợp đồng gốc không đổi" so trạng thái, tên, thời hạn, giá trị, điều khoản, `ContentVersion` và `Version` trước và sau.

Chạy lại:

```powershell
cd backend/src/Qtkd.Api
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=qtkd_task72_run;Username=<user>;Password=<mật khẩu>"
dotnet run --urls http://localhost:5080
```

Sau đó làm theo các bước của mã KB tương ứng.

## Ma trận bao phủ điều kiện nghiệm thu

| PB | Điều kiện nghiệm thu | Kịch bản đã chạy | Kết quả |
|---|---|---|---|
| PB-14 | Khai báo được loại hồ sơ (hợp đồng, phụ lục, bảng giá, bảng thanh toán), thông tin và tệp bắt buộc, quy trình duyệt áp dụng | PB14-01, PB14-02, PB14-03, PB14-04, PB14-05, PB14-06, UI-01, UI-02 | ✅ |
| PB-15 | Tạo, sửa được quy trình và gắn với loại hồ sơ | PB15-01, PB15-02, PB15-03, PB15-05, PB15-06, PB15-10, UI-03 | ✅ |
| PB-15 | Sửa quy trình không ảnh hưởng hồ sơ đang duyệt | PB15-04, PB16-07, PB15-07, PB15-08, PB15-09, UI-03 | ✅ |
| PB-16 | Thêm, sắp xếp được các bước | PB16-01, PB16-02, PB16-03, PB16-04, PB16-07 | ✅ |
| PB-16 | Mỗi bước chọn vai trò hoặc người duyệt | PB16-01, PB16-02, PB16-05, PB16-06, PB15-10, UI-03 | ✅ |
| PB-16 | Chọn được khi bị từ chối thì kết thúc hay trả về sửa | PB16-08, PB16-09, PB16-10, PB16-11 | ✅ |
| PB-27 | Chỉ tạo cho hợp đồng đã duyệt hoặc đang hiệu lực | PB27-01, PB27-02, PB27-03, PB27-05, UI-04 | ✅ |
| PB-27 | Chọn được nội dung thay đổi: đơn giá, thời hạn, điều khoản thanh toán, thêm dịch vụ | PB27-01, PB27-03, PB27-06, UI-05 | ✅ |
| PB-27 | Nhập được ngày hiệu lực và tệp đính kèm | PB27-01, PB27-06, UI-05 | ✅ |
| PB-27 | Hợp đồng gốc giữ nguyên | PB27-04, PB27-07, UI-04 | ✅ |
| PB-28 | Chỉ sửa được phụ lục đang Nháp hoặc bị Yêu cầu sửa | PB28-01, PB28-02, PB28-03, PB28-06, PB28-07 | ✅ |
| PB-28 | Hủy phụ lục thì hợp đồng gốc giữ nguyên | PB28-04, PB28-05 | ✅ |
| PB-29 | Xem được hợp đồng gốc và nội dung thay đổi cạnh nhau | PB29-01, PB29-07, UI-06 | ✅ |
| PB-29 | Chọn được Đồng ý, Yêu cầu sửa hoặc Từ chối | PB29-02, PB29-04, PB29-05, PB29-06, UI-06 | ✅ |
| PB-29 | Yêu cầu sửa hoặc Từ chối phải có lý do | PB29-03, PB29-04, PB29-06, UI-07 | ✅ |
| PB-30 | Duyệt thì phụ lục chuyển sang Đã duyệt | PB30-02, PB30-03 | ✅ |
| PB-30 | Từ chối thì hợp đồng gốc giữ nguyên | PB30-04 | ✅ |
| PB-30 | Từ chối hoặc Yêu cầu sửa phải có lý do | PB30-01, PB30-04, PB30-05 | ✅ |
| PB-53 | Chỉ hiển thị hồ sơ thuộc khách hàng đang đăng nhập và đang chờ khách hàng xử lý | PB53-01, PB53-04, PB53-06, PB53-07 | ✅ |
| PB-53 | Xem được loại hồ sơ, mã hồ sơ, trạng thái, thời hạn và hành động cần làm | PB53-02, UI-09 | ✅ |
| PB-53 | Mở được chi tiết và tệp đính kèm | PB53-03, PB53-04 | ✅ |
| PB-53 | Nếu không có hồ sơ thì hiển thị thông báo phù hợp | PB53-05, UI-08 | ✅ |
| PB-54 | Chỉ xác nhận được hồ sơ được gửi đến khách hàng và đang chờ phản hồi | PB54-02, PB54-04, PB54-05 | ✅ |
| PB-54 | Xem được nội dung và tệp đính kèm trước khi xác nhận | PB54-01, PB54-06, UI-09 | ✅ |
| PB-54 | Lưu người xác nhận, thời điểm và kết quả | PB54-03, PB54-08, UI-09 | ✅ |
| PB-54 | Việc xác nhận sản lượng/bảng thanh toán được ghi nhận để các bộ phận tiếp tục xử lý | PB54-06, PB54-07, PB54-08 | ✅ |
| PB-55 | Chỉ phản hồi hồ sơ đang chờ khách hàng xử lý | PB55-02 | ✅ |
| PB-55 | Phải nhập ý kiến/lý do và có thể đính kèm tài liệu | PB55-01, PB55-03, UI-10 | ✅ |
| PB-55 | Phản hồi được lưu trong lịch sử hồ sơ và chuyển đến bộ phận phụ trách | PB55-03, PB55-04 | ⚠️ Một phần: đã lưu và giao đúng người, chưa có màn hình nội bộ để đọc (O1) |
| PB-55 | Không tự ý thay đổi trực tiếp hồ sơ đã được duyệt hoặc ký | PB55-05, PB55-06, PB55-07 | ✅ |
| PB-56 | Chỉ xem được hợp đồng và phụ lục thuộc khách hàng đang đăng nhập | PB56-01, PB56-03, PB56-06 | ✅ |
| PB-56 | Hiển thị mã hồ sơ, trạng thái, thời gian hiệu lực và thông tin chính | PB56-02, PB56-07, UI-11 | ✅ |
| PB-56 | Mở được chi tiết/tệp được phép xem | PB56-05, PB56-06 | ✅ |
| PB-56 | Phụ lục được liên kết với hợp đồng gốc | PB56-02, PB56-04, UI-11 | ✅ |
| PB-57 | Nhập được nội dung đề nghị thay đổi và lý do | PB57-01, PB57-02, PB57-05, UI-11 | ✅ |
| PB-57 | Gửi thành công thì tạo yêu cầu có mã và trạng thái theo dõi | PB57-02, UI-11 | ✅ |
| PB-57 | Yêu cầu được chuyển cho nhân viên Kinh doanh lập phụ lục | PB57-03 | ⚠️ Một phần: đã giao đúng người, chưa có màn hình nội bộ để đọc (O1) |
| PB-57 | Hợp đồng gốc không bị thay đổi trực tiếp | PB57-04, PB57-05 | ✅ |
| PB-35 | Nhập được hợp đồng, kỳ, dịch vụ, số lượng, chứng từ | PB35-01, PB35-02, PB35-03 | ✅ |
| PB-35 | Nhập được từ file Excel | PB35-04, PB35-05 | ✅ |
| PB-35 | Chỉ nhập cho hợp đồng đang hiệu lực trong kỳ | PB35-06, UI-12 | ✅ |
| PB-36 | Chỉ sửa được khi kỳ chưa khóa | PB36-02, PB36-03, PB36-04 | ✅ |
| PB-36 | Bắt buộc ghi lý do | PB36-01, PB36-02 | ✅ |
| PB-36 | Lưu lại số cũ và số mới | PB36-02 | ✅ |
| PB-38 | Xuất được bảng kê theo khách hàng và kỳ | PB38-01, PB38-02 | ✅ |
| PB-38 | Ghi được khách hàng đồng ý hoặc báo sai | PB38-03, PB38-06, PB38-07, PB38-08, UI-13 | ✅ |
| PB-38 | Kỳ chỉ khóa được khi khách hàng đã đồng ý | PB38-04, PB38-05 | ✅ |
| PB-39 | Khóa xong thì không sửa được sản lượng của kỳ | PB39-02, PB39-03, PB39-05 | ✅ |
| PB-39 | Kế toán nhận được thông báo | PB39-04 | ✅ |
| PB-39 | Chỉ kỳ đã khóa mới dùng để lập bảng thanh toán | PB39-01, PB39-06 | ✅ |

## Kịch bản và bằng chứng

Bằng chứng là mã HTTP, nội dung trả về rút gọn hoặc giá trị đọc từ database lúc chạy.

### PB-14 · Khai báo loại hồ sơ

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB14-01 | Xem danh sách Loại hồ sơ seed | Đủ Hợp đồng, Phụ lục, Bảng giá, Bảng thanh toán kèm quy trình đang áp dụng | ✅ | HTTP 200; PriceList/BG/AllowResubmit, PaymentSheet/TT/Terminate, Contract/HD/Terminate, Addendum/PL/Terminate |
| PB14-02 | Thêm Loại hồ sơ `AdjustmentDoc` có một thông tin và một tệp bắt buộc | 201, lưu đúng thông tin và tệp bắt buộc | ✅ | HTTP 201 ["Lý do điều chỉnh"] ["Biên bản điều chỉnh"] |
| PB14-03 | Sửa Bảng thanh toán, thêm một tệp bắt buộc | 200, có nhật ký thay đổi | ✅ | HTTP 200; nhật ký: UpdateDocumentType |
| PB14-04 | Trùng tiền tố `HD` | Bị chặn, báo lỗi theo trường, không lưu | ✅ | HTTP 409 `document_type.duplicate`: numberPrefix: Tiền tố đánh số đã được Loại hồ sơ khác sử dụng. |
| PB14-05 | Đổi mã Loại hồ sơ Hợp đồng đang dùng | 409 `document_type.code_locked` | ✅ | HTTP 409 `document_type.code_locked`: code: Không đổi được mã của Loại hồ sơ đã được sử dụng. |
| PB14-06 | Nhân viên Kinh doanh gọi API Loại hồ sơ | 403 | ✅ | GET HTTP 403: ; POST HTTP 403: |

### PB-15 · Tạo quy trình phê duyệt

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB15-01 | Tạo phiên bản mới cho Hợp đồng, sao chép từ v1 | 201, v2 Nháp, đủ 2 bước, gắn Loại hồ sơ Hợp đồng | ✅ | HTTP 201; v2 Draft, 2 bước |
| PB15-02 | Sửa tên, mô tả v2 | 200, lưu tên mới | ✅ | HTTP 200 Hợp đồng v2 rút gọn |
| PB15-03 | Sửa v2 bằng `version` cũ (hai người cùng sửa) | 409 `workflow.stale` | ✅ | HTTP 409 `workflow.stale`: Quy trình vừa được người khác cập nhật. Hãy tải lại. |
| PB15-04 | Sửa và xóa thẳng v1 đang kích hoạt | 409 `workflow.not_draft` | ✅ | PUT HTTP 409 `workflow.not_draft`: Chỉ sửa hoặc xóa được phiên bản Nháp. Hãy tạo phiên bản mới.; DELETE HTTP 409 |
| PB15-05 | Tạo phiên bản trống rồi xóa | Xóa được bản Nháp | ✅ | tạo HTTP 201, xóa HTTP 204 |
| PB15-06 | Nhân viên Kinh doanh gọi API quy trình | 403 | ✅ | HTTP 403: |
| PB15-07 | Kích hoạt v2 (chỉ còn bước Ban Giám đốc) khi `HD-2025-0002` đang duyệt theo v1 | 200; v1 Ngừng sử dụng; có xem trước số Lượt duyệt đang chạy | ✅ | HTTP 200; v1 Inactive; xem trước HTTP 200: {"targetWorkflow":{"id":"3f4048d0-14dd-4f36-b607-e2be14bd0866","name":"Hợp đồng v2 rút gọn","documentType":"Contract","versionNumb |
| PB15-08 | `quocminh` mở Hồ sơ chờ duyệt sau khi đổi quy trình | `HD-2025-0002` vẫn ở bước Pháp chế, tiến độ 2 bước của v1 | ✅ | v1: Pháp chế=InProgress, Ban Giám đốc=Pending |
| PB15-09 | Hai Pháp chế cùng Đồng ý `HD-2025-0002` | Một 2xx, một 409; chuyển sang bước Ban Giám đốc của v1 | ✅ | HTTP 204 và HTTP 409; Pháp chế=Completed, Ban Giám đốc=InProgress |
| PB15-10 | Gửi duyệt `HD-2025-0001` sau khi kích hoạt v2 | Đi theo v2: chỉ `duchung` thấy, `quocminh` không thấy | ✅ | HTTP 200; duchung=true, quocminh=false |

### PB-16 · Khai báo bước duyệt và người duyệt

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB16-01 | Thêm bước chỉ định Người dùng `duchung` | Lưu được, bước thứ 3 | ✅ | HTTP 200; 1.Pháp chế → 2.Ban Giám đốc → 3.Ban Giám đốc ký duyệt |
| PB16-02 | Thêm bước theo Vai trò Nhân viên Pháp chế | Lưu được, bước thứ 4 | ✅ | HTTP 200; Pháp chế rà soát lại |
| PB16-03 | Đưa bước vừa thêm lên đầu | Thứ tự mới, số thứ tự liên tục từ 1 | ✅ | HTTP 200; 1.Pháp chế rà soát lại → 2.Pháp chế → 3.Ban Giám đốc → 4.Ban Giám đốc ký duyệt |
| PB16-04 | Xóa một bước ở giữa | Còn 3 bước, số thứ tự liên tục | ✅ | HTTP 200; 1.Pháp chế rà soát lại → 2.Pháp chế → 3.Ban Giám đốc ký duyệt |
| PB16-05 | Chọn Vai trò Trưởng phòng Kinh doanh (không ai có quyền duyệt) | 400, không lưu | ✅ | HTTP 400: approver: Vai trò chưa có Người dùng nào đang hoạt động và có quyền duyệt. |
| PB16-06 | Không chọn, hoặc chọn cả Vai trò lẫn Người dùng | 400 cả hai | ✅ | HTTP 400: approver: Chọn đúng một trong Vai trò hoặc Người dùng xử lý bước. / HTTP 400: approver: Chọn đúng một trong Vai trò hoặc Người dùng xử lý bước. |
| PB16-07 | Thêm bước vào v1 đang kích hoạt | 409 `workflow.not_draft` | ✅ | HTTP 409 `workflow.not_draft`: Chỉ sửa được Bước duyệt của phiên bản Nháp. Hãy tạo phiên bản mới. |
| PB16-08 | Từ chối Bảng giá `BG-2025-0009` không nhập lý do | 400 | ✅ | HTTP 400: Yêu cầu sửa và Từ chối bắt buộc phải nhập lý do. |
| PB16-09 | Loại hồ sơ Bảng giá đặt Cho sửa và gửi lại: Từ chối, sửa rồi Gửi duyệt lại | Từ chối → Nháp → Chờ duyệt | ✅ | Rejected → Draft → PendingApproval; sửa HTTP 200; gửi lại HTTP 200 (đặt lại ngày trong thời hạn Hợp đồng, xem O3) |
| PB16-10 | Đổi Bảng giá sang Kết thúc, Từ chối `BG-2025-0010` rồi thử sửa | Cấu hình lưu được; sửa bị chặn, giữ Từ chối | ✅ | cấu hình HTTP 200; sửa HTTP 400: Bảng giá đã bị Từ chối và Loại hồ sơ không cho sửa để gửi lại.; Rejected |
| PB16-11 | Gửi duyệt lại Hợp đồng `HD-2025-0004` đã Từ chối (Kết thúc) | Bị chặn, vẫn Từ chối | ✅ | HTTP 409: Hợp đồng đã bị Từ chối, không thể gửi duyệt lại (ADR 0004). |

### PB-27 · Tạo phụ lục hợp đồng

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB27-01 | Tạo Phụ lục cho `HD-2025-0006` Hiệu lực: Thời hạn, Điều khoản thanh toán, ngày hiệu lực, tệp PDF | 201, Nháp, lưu đủ loại thay đổi, ngày và tệp | ✅ | HTTP 201 HD-2025-0006-PL03 Draft, Term,PaymentTerms, hiệu lực 2027-03-01, 1 tệp |
| PB27-02 | Gửi lặp cùng `Idempotency-Key` | Trả lại Phụ lục cũ, không sinh bản trùng | ✅ | HTTP 200 HD-2025-0006-PL03 |
| PB27-03 | Tạo Phụ lục cho `HD-2025-0005` Đã duyệt: Đơn giá, Bổ sung dịch vụ | 201, Nháp | ✅ | HTTP 201 HD-2025-0005-PL01 UnitPrice,AddService HTTP 201 |
| PB27-04 | So Hợp đồng gốc trước và sau khi tạo Phụ lục | Trạng thái, thời hạn, điều khoản, phiên bản không đổi | ✅ | HD-2025-0006 và HD-2025-0005 giữ nguyên mọi trường so sánh |
| PB27-05 | Tạo Phụ lục cho Hợp đồng Chờ duyệt, Yêu cầu sửa, Từ chối, Hết hạn, Đã hủy | 409 cho mọi trường hợp | ✅ | PendingApproval: 409, PendingApproval: 409, RevisionRequested: 409, Rejected: 409, Expired: 409, Cancelled: 409 |
| PB27-06 | Không chọn loại thay đổi; bỏ trống ngày; ngày ngoài thời hạn; gia hạn lùi ngày; tệp `.exe` | 400 cho cả năm | ✅ | HTTP 400: changeTypes: Vui lòng chọn ít nhất một nội dung thay đổi. / HTTP 400: effectiveDate: Vui lòng nhập ngày hiệu lực. / HTTP 400: effectiveDate: Ngày hiệu lực của phụ lục phải nằm trong thời hạn hợp đồng. / HTTP 400: … |
| PB27-07 | Sửa thẳng Hợp đồng Hiệu lực (CTR-07) | 409, hướng dẫn tạo Phụ lục | ✅ | HTTP 409: Hợp đồng đã duyệt không sửa trực tiếp được. Muốn thay đổi nội dung, hãy tạo phụ lục hợp đồng. |

### PB-28 · Sửa / hủy phụ lục chưa duyệt

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB28-01 | Người phụ trách sửa Phụ lục Nháp | 200, vẫn Nháp, tăng phiên bản nội dung | ✅ | HTTP 200 Draft contentVersion 1→2 |
| PB28-02 | Sửa bằng `version` cũ; người không phụ trách sửa | 409 và 403 | ✅ | HTTP 409: Phụ lục đã được cập nhật từ lúc bạn mở. Vui lòng tải lại để xem dữ liệu mới nhất. / HTTP 403: Chỉ Người phụ trách phụ lục mới được sửa. |
| PB28-03 | Sửa Phụ lục Chờ duyệt và Phụ lục Hiệu lực | 409 | ✅ | PendingApproval: HTTP 409: Phụ lục đang trong quy trình duyệt, không sửa được. / Hiệu lực: HTTP 409: Phụ lục ở trạng thái hiện tại chỉ được xem. |
| PB28-04 | Hủy Phụ lục Nháp: thiếu lý do, rồi có lý do | 400; sau đó Đã hủy, không xóa cứng, có nhật ký | ✅ | HTTP 400: reason: Vui lòng nhập lý do hủy. / HTTP 200 Cancelled; CancelAddendum: Khách hàng đổi ý |
| PB28-05 | So Hợp đồng gốc trước và sau khi sửa, hủy Phụ lục | Không đổi | ✅ | Mọi trường so sánh giữ nguyên |
| PB28-06 | Sửa Phụ lục Đã hủy | 409 | ✅ | HTTP 409: Phụ lục ở trạng thái hiện tại chỉ được xem. |
| PB28-07 | Sửa Phụ lục bị Yêu cầu sửa rồi Gửi duyệt lại | Sửa 200, gửi lại tạo Lượt duyệt mới | ✅ | sửa HTTP 200, gửi HTTP 200, lượt duyệt mới=true |

### PB-29 · Pháp chế kiểm tra phụ lục

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB29-01 | `quocminh` mở chi tiết `HD-2025-0006-PL03` (đổi Thời hạn và Điều khoản thanh toán) | Hai cột Hợp đồng gốc và Phụ lục, đủ 4 dòng; chỉ dòng thay đổi được đánh dấu | ✅ | Thời hạn: 29/08/2026 – 29/08/2027 → 29/08/2026 – 29/08/2028 (thay đổi); Điều khoản thanh toán: 15 ngày → 45 ngày (thay đổi); Đơn giá / Dịch vụ: "Không đổi"; Ngày hiệu lực: — → 01/02/2027 |
| PB29-02 | Giám đốc, Trưởng phòng Kinh doanh, người gửi duyệt thay bước Pháp chế | 403 cả ba | ✅ | 403, 403, 403 |
| PB29-03 | Yêu cầu sửa trống lý do; Từ chối lý do chỉ có khoảng trắng; lý do 1001 ký tự | 400 cả ba, vẫn Chờ duyệt | ✅ | HTTP 400: Yêu cầu sửa và Từ chối bắt buộc phải nhập lý do. / HTTP 400: Yêu cầu sửa và Từ chối bắt buộc phải nhập lý do. / HTTP 400: Lý do / ý kiến không được dài quá 1000 ký tự. |
| PB29-04 | Yêu cầu sửa có lý do | Phụ lục về Yêu cầu sửa, Hợp đồng gốc không đổi | ✅ | HTTP 204, Yêu cầu sửa; gốc không đổi |
| PB29-05 | Đồng ý; người Pháp chế thứ hai quyết định lại bước đã xong | Sang bước Ban Giám đốc, Hợp đồng gốc không đổi; người sau bị chặn 409 | ✅ | HTTP 204, gốc không đổi / HTTP 409: Bước duyệt này đã được xử lý. |
| PB29-06 | Từ chối `HD-2025-0006-PL02` có lý do | Phụ lục Từ chối, Hợp đồng gốc không đổi | ✅ | HTTP 204, Từ chối; gốc không đổi |
| PB29-07 | Xem danh sách Phụ lục đã hiệu lực khi `HD-2025-0006` có PL01 Hiệu lực, PL02 Chờ duyệt, PL04 Nháp | Chỉ có PL01 | ✅ | relatedItems: HD-2025-0006-PL01, hiệu lực từ 12/11/2026; không có PL02, PL04; loại thay đổi "Đơn giá, Bổ sung dịch vụ" |

### PB-30 · Ban Giám đốc phê duyệt phụ lục

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB30-01 | Ban Giám đốc Yêu cầu sửa, Từ chối không lý do; Pháp chế duyệt thay bước 2 | Bị chặn cả ba | ✅ | HTTP 400: Yêu cầu sửa và Từ chối bắt buộc phải nhập lý do. / HTTP 400: Yêu cầu sửa và Từ chối bắt buộc phải nhập lý do. / HTTP 409: Bước duyệt này đã được xử lý. |
| PB30-02 | Ban Giám đốc Đồng ý (bấm hai lần cùng lúc) | Phụ lục Đã duyệt; chỉ một lần thành công | ✅ | 204 và 409; Approved |
| PB30-03 | Hợp đồng gốc sau khi Phụ lục Đã duyệt | Chưa đổi cho tới ngày hiệu lực (ADR 0014) | ✅ | Không đổi |
| PB30-04 | Ban Giám đốc Từ chối có lý do | Phụ lục Từ chối, Hợp đồng gốc không đổi | ✅ | HTTP 204, Từ chối; gửi lại 409; gốc không đổi |
| PB30-05 | Ban Giám đốc Yêu cầu sửa có lý do | Phụ lục Yêu cầu sửa, Hợp đồng gốc không đổi | ✅ | HTTP 204, Yêu cầu sửa; gốc không đổi |

### PB-53 · Khách hàng xem hồ sơ chờ xử lý

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB53-01 | Sáu tài khoản khách hàng mở Hồ sơ chờ xử lý | Mỗi tài khoản chỉ thấy hồ sơ của mình | ✅ | tancang: HD-2025-0006[Sign,Feedback]; haian: HD-2025-0009-PL01[Confirm,Feedback], HD-2025-0005[Confirm,Feedback]; gemadept: trống; sotrans: trống; viconship: trống; transimex: HD-2025-0013[Sign,Feedback] |
| PB53-02 | Xem thông tin từng hồ sơ trong danh sách | Có loại, mã, trạng thái, thời hạn, hành động | ✅ | {"loai":"Addendum","ma":"HD-2025-0009-PL01","trangThai":"PendingConfirmation","han":"2026-12-31T16:02:25.681655+00:00","hanhDong":["Confirm","Feedback"]} |
| PB53-03 | Mở chi tiết `HD-2025-0005` và tải tệp | 200, tải được PDF | ✅ | chi tiết HTTP 200; hd-2025-0005.pdf HTTP 200 application/pdf |
| PB53-04 | Khách hàng khác mở hồ sơ và tệp của Hải An | 404 | ✅ | HTTP 404 `customer_portal.document_not_found`: Hồ sơ không tồn tại hoặc không thuộc quyền truy cập của quý khách. / tệp HTTP 404 `customer_portal.attachment_not_found`: Tệp đính kèm không còn khả dụng. |
| PB53-05 | Tài khoản không có hồ sơ chờ | 200, danh sách rỗng (giao diện: UI-08) | ✅ | portal@gemadept-demo.vn: 0 hồ sơ |
| PB53-06 | Mở hồ sơ của mình nhưng không còn chờ xử lý (`HD-2025-0009`) | 409 | ✅ | HTTP 409 `customer_portal.document_not_pending`: Hồ sơ đã được xử lý, thu hồi hoặc không còn ở trạng thái chờ khách hàng xử lý. |
| PB53-07 | Chưa đăng nhập; dùng token nhân viên nội bộ | 401 cả hai | ✅ | 401 / 401 |

### PB-54 · Khách hàng xác nhận hồ sơ

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB54-01 | Xem nội dung và tệp của Phụ lục trước khi xác nhận | Có nội dung, Hợp đồng gốc, tệp đính kèm | ✅ | gốc HD-2025-0009, 1 tệp, nội dung: Bổ sung gói thuê giờ xe nâng bãi và nâng hạ container 40ft t |
| PB54-02 | Xác nhận sai phiên bản; khách hàng khác xác nhận | 409 `version_mismatch` và 404 | ✅ | HTTP 409 `customer_portal.version_mismatch`: Hồ sơ đã thay đổi phiên bản. Vui lòng tải lại trước khi xác nhận. / HTTP 404 `customer_portal.document_not_found`: Hồ sơ không tồn tại hoặc không thuộc quyền truy cập của quý khách. |
| PB54-03 | Xác nhận `HD-2025-0009-PL01` | 200, lưu người xác nhận, thời điểm, phiên bản | ✅ | HTTP 200 Confirmed; DB: Confirmed\|t\|t\|1 |
| PB54-04 | Gửi lặp cùng khóa; xác nhận lần nữa bằng khóa mới | 200 trả kết quả cũ; 409 | ✅ | HTTP 200; HTTP 409 `customer_portal.document_not_confirmable`: Hồ sơ đã được xác nhận hoặc không còn chờ phản hồi. |
| PB54-05 | Xác nhận Hợp đồng không chờ phản hồi | 409 | ✅ | HTTP 409 `customer_portal.document_not_confirmable`: Hồ sơ không ở trạng thái cho phép khách hàng xác nhận. |
| PB54-06 | Khai thác gửi bảng kê kỳ T0 `HD-2025-0006`; khách hàng xem và xác nhận | Kỳ chuyển Đã đồng ý, nội bộ nhận thông báo | ✅ | gửi HTTP 200; 4 dòng; xác nhận HTTP 200; f\|Agreed\|1; 2 thông báo |
| PB54-07 | Kế toán gửi `TT-2025-0010` cho Sotrans đối soát (TASK-90); khách hàng mở Hồ sơ chờ xử lý và xác nhận | Bảng thanh toán có trong danh sách chờ, mở và xác nhận được | ✅ | gửi: WaitingCustomer; có trong danh sách chờ, mở chi tiết và tải tệp HTTP 200; xác nhận: CustomerAgreed, kỳ đối soát Agreed; `baongoc` nhận thông báo kèm ghi chú của khách hàng. Trước khi sửa: HTTP 400 (L2) |
| PB54-08 | Hải An mở lại Hồ sơ chờ xử lý sau khi xác nhận | `HD-2025-0009-PL01` rời danh sách chờ | ✅ | còn lại: trống |

### PB-55 · Khách hàng phản hồi / đề nghị chỉnh sửa hồ sơ

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB55-01 | Nội dung trống; không chọn loại phản hồi; tệp `.exe` | 400 cả ba | ✅ | HTTP 400 `customer_portal.validation_failed`: content: Vui lòng nhập nội dung phản hồi hoặc lý do đề nghị chỉnh sửa. / HTTP 400 `customer_portal.validation_failed`: feedbackType: Vui lòng chọn loại phản hồi. / HTTP 400 … |
| PB55-02 | Khách hàng khác phản hồi; phản hồi hồ sơ không chờ xử lý | 404 và 409 | ✅ | HTTP 404 `customer_portal.document_not_found`: Hồ sơ không tồn tại hoặc không thuộc quyền truy cập của quý khách. / HTTP 409 `customer_portal.document_not_feedbackable`: Hồ sơ không còn ở trạng thái chờ khách hàng xử lý để gửi … |
| PB55-03 | Gửi phản hồi kèm tệp PDF (bấm hai lần cùng khóa) | 201, có mã `YC-`, một bản ghi, một tệp | ✅ | HTTP 201 YC-2026-0001 Submitted; DB YC-2026-0001\|Submitted\|1; lần hai YC-2026-0001; HTTP 201 |
| PB55-04 | Xem lịch sử phản hồi; Người phụ trách nhận thông báo | Có trong lịch sử; `minhanh` nhận thông báo | ✅ | 2 phản hồi trong lịch sử; minhanh: Phản hồi mới YC-2026-0001 cho Hợp đồng HD-2025-0005 |
| PB55-05 | So Hợp đồng Đã duyệt trước và sau phản hồi | Trạng thái và nội dung không đổi | ✅ | giữ nguyên; xác nhận: FeedbackSubmitted |
| PB55-06 | Phản hồi Hợp đồng đang chờ khách hàng ký (`HD-2025-0013`) | 201, Hợp đồng hoàn toàn không đổi | ✅ | HTTP 201 YC-2026-0002; không đổi=true |
| PB55-07 | Xác nhận `HD-2025-0005` khi đã có phản hồi chờ xử lý | 409 `feedback_pending` | ✅ | HTTP 409 `customer_portal.feedback_pending`: Hồ sơ đang có phản hồi đề nghị chỉnh sửa chưa được xử lý, chưa thể xác nhận. |

### PB-56 · Khách hàng tra cứu hợp đồng và phụ lục

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB56-01 | Tân Cảng xem danh sách Hợp đồng | Chỉ hồ sơ của mình | ✅ | HD-2025-0006, HD-2025-0006-PL03, HD-2025-0006-PL01, HD-2025-0007 |
| PB56-02 | Thông tin trên danh sách | Mã, trạng thái, hiệu lực, giá trị; Phụ lục nằm dưới Hợp đồng gốc | ✅ | HD-2025-0006 Active 2026-08-29–2027-08-29 2500000000 VND; phụ lục: HD-2025-0006-PL03 Approved, HD-2025-0006-PL01 Active |
| PB56-03 | Hồ sơ nội bộ chưa duyệt của chính khách hàng | Không hiện trên Cổng | ✅ | bị ẩn: HD-2025-0002 PendingApproval, HD-2025-0006-PL02 Rejected, HD-2025-0001 PendingApproval, HD-2025-0006-PL05 Rejected, HD-2025-0006-PL06 RevisionRequested |
| PB56-04 | Mở chi tiết Phụ lục | Có thông tin Hợp đồng gốc | ✅ | HD-2025-0006-PL03 → gốc HD-2025-0006 |
| PB56-05 | Mở chi tiết và tải tệp | 200, PDF | ✅ | hd-2025-0006.pdf HTTP 200 |
| PB56-06 | Gemadept mở Hợp đồng và tệp của Tân Cảng | 404 | ✅ | HTTP 404 `customer_portal.contract_not_found`: Hợp đồng hoặc phụ lục không khả dụng hoặc bạn không có quyền truy cập. / HTTP 404 `customer_portal.attachment_not_found`: Tài liệu không còn khả dụng hoặc bạn không có quyền truy cập. |
| PB56-07 | Tìm theo mã; lọc trạng thái Hết hạn | Lọc đúng | ✅ | q=0006: HD-2025-0006; Expired: HD-2025-0007 |

### PB-57 · Khách hàng gửi đề nghị thay đổi hợp đồng

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB57-01 | Thiếu nội dung; thiếu lý do; loại thay đổi sai | 400 cả ba | ✅ | HTTP 400 `customer_portal.validation_failed`: content: Vui lòng nhập nội dung đề nghị thay đổi. / HTTP 400 `customer_portal.validation_failed`: reason: Vui lòng nhập lý do đề nghị thay đổi. / HTTP 400 … |
| PB57-02 | Gửi đề nghị gia hạn (bấm hai lần cùng khóa) | 201, một mã `YC-`, có trạng thái, xem lại được | ✅ | HTTP 201 YC-2026-0003 Submitted; lần hai YC-2026-0003; lịch sử 2 |
| PB57-03 | Yêu cầu chuyển cho nhân viên Kinh doanh phụ trách | Giao đúng Người phụ trách và có thông báo | ✅ | giao cho minhanh; minhanh: Đề nghị thay đổi hợp đồng YC-2026-0003 cho HD-2025-0011 - Khách hàng đề nghị lập phụ lục cho Hợp đồng HD-2025-0011 (Mã yêu cầu YC-2026-0003). |
| PB57-04 | So Hợp đồng trước và sau đề nghị | Không đổi | ✅ | Mọi trường so sánh giữ nguyên |
| PB57-05 | Đề nghị trên Hợp đồng Hết hạn, Hợp đồng của khách hàng khác, Phụ lục | 409, 404, 409 | ✅ | HTTP 409 `customer_portal.contract_change_not_allowed`: Chỉ được gửi đề nghị thay đổi cho Hợp đồng đang ở trạng thái Đã duyệt hoặc Hiệu lực. / HTTP 404 `customer_portal.contract_not_found`: Hợp đồng không tồn tại hoặc không thuộc … |

### PB-35 · Ghi nhận sản lượng thực tế

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB35-01 | Ghi sản lượng `HD-2025-0010` kỳ T0, đủ dịch vụ, số lượng, chứng từ, tệp | 201, đơn vị lấy từ danh mục | ✅ | HTTP 201 DV-BX-03 10 Container 40ft, T72-01; HTTP 201 |
| PB35-02 | Gửi lặp cùng khóa; cùng khóa khác nội dung | Không thêm dòng; 409 | ✅ | HTTP 200; HTTP 409: Idempotency-Key này đã được dùng cho một yêu cầu khác. Hãy bắt đầu lần lưu mới. |
| PB35-03 | Số lượng 0, số âm; bỏ trống số chứng từ; Kinh doanh ghi sản lượng | 400, 400, 400, 403 | ✅ | HTTP 400: quantity: Số lượng phải lớn hơn 0. / HTTP 400: quantity: Số lượng không hợp lệ (số, tối đa 4 chữ số thập phân). / HTTP 400: documentNumber: Vui lòng nhập số chứng từ. / HTTP 403: |
| PB35-04 | Nhập Excel 3 dòng đúng, 1 dòng số âm: xem trước rồi xác nhận | Báo đúng dòng lỗi, xem trước không lưu, xác nhận lưu 3 dòng | ✅ | 3 đúng, 1 lỗi ([{"rowNumber":5,"field":"quantity","message":"Số lượng không hợp lệ (số, tối đa 4 chữ số thập phân)."}]); lưu 3; HTTP 201 |
| PB35-05 | Tệp thiếu cột; tệp `.csv`; tải tệp mẫu | Hai lần đầu bị chặn; tải mẫu 200 | ✅ | HTTP 400: Tệp Excel thiếu cột bắt buộc: Số lượng, Số chứng từ. Vui lòng dùng tệp mẫu. / HTTP 400: file: Tệp phải có định dạng .xlsx. / mẫu HTTP 200 |
| PB35-06 | Ghi cho Hợp đồng Hết hạn, Đã hủy; kỳ trước ngày hiệu lực; xem danh sách chọn | 400 cả ba; chỉ liệt kê Hợp đồng Hiệu lực | ✅ | HTTP 400: Chỉ ghi nhận sản lượng cho Hợp đồng đang ở trạng thái Hiệu lực. / HTTP 400: Chỉ ghi nhận sản lượng cho Hợp đồng đang ở trạng thái Hiệu lực. / HTTP 400: Hợp đồng chỉ có hiệu lực từ 08/10/2026 đến 08/10/2027, không giao … |

### PB-36 · Sửa sản lượng khi kỳ chưa khóa

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB36-01 | Sửa thiếu lý do; số lượng âm | 400, dữ liệu không đổi | ✅ | HTTP 400: adjustmentReason: Vui lòng nhập lý do điều chỉnh sản lượng. / HTTP 400: quantity: Số lượng không được âm và tối đa 4 chữ số thập phân. |
| PB36-02 | Sửa 45 → 50 có lý do khi kỳ chưa khóa | 200, lưu số cũ 45, số mới 50, lý do, nhật ký | ✅ | DB 50.0000\|45.0000\|Đối chiếu lại vận đơn; nhật ký AdjustProductionVolume {"after": {"quantity": 50, "documentDate": null, "documentNumber": "BL-GMD-2025-0201", "attachmentCount": 0, "adjustmentReason": "Đối chiếu lại vận đơn", … |
| PB36-03 | Sửa sản lượng kỳ đã khóa; Kinh doanh sửa | 409 và 403 | ✅ | HTTP 409: Không thể sửa trực tiếp sản lượng khi kỳ đã khóa. Vui lòng dùng chức năng Điều chỉnh sau khóa kỳ (UC-46). / HTTP 403: |
| PB36-04 | Sửa khi dữ liệu vừa bị người khác đổi | 409 | ✅ | HTTP 409: Bản ghi sản lượng vừa được người khác cập nhật. Vui lòng tải lại trước khi lưu. |

### PB-38 · Xuất bảng kê sản lượng và ghi ý kiến khách hàng

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB38-01 | Lọc theo Gemadept, xuất bảng kê kỳ T0 ra PDF và Excel | Chỉ kỳ của Gemadept; hai tệp hợp lệ | ✅ | 3 kỳ; PDF 71271 byte, Excel 8713 byte |
| PB38-02 | Kinh doanh xuất bảng kê | 403 | ✅ | HTTP 403 |
| PB38-03 | Gửi đối soát, ghi Báo sai: thiếu nội dung, rồi có nội dung | 400; sau đó Báo sai | ✅ | gửi HTTP 200; HTTP 400: note: Vui lòng nhập nội dung phản hồi hoặc lý do khách hàng báo sai.; f\|Disputed\|1 |
| PB38-04 | Khóa kỳ khi khách hàng chưa đồng ý | 409 | ✅ | HTTP 409: Bảng kê đang chờ khách hàng phản hồi đối soát, chưa thể khóa kỳ. |
| PB38-05 | Khóa kỳ T0 của Hải An đang Báo sai | 409 | ✅ | HTTP 409: Khách hàng đang báo sai số liệu bảng kê sản lượng. Vui lòng điều chỉnh và đối soát lại trước khi khóa kỳ. |
| PB38-06 | Gửi lại bảng kê kèm hạn phản hồi giờ Việt Nam (`+07:00`) như giao diện gửi | 200 | ✅ | HTTP 200, chờ khách hàng đối soát, hạn 17:00 01/01/2027. Trước khi sửa: HTTP 500 (L1) |
| PB38-07 | Gửi lại không kèm hạn, ghi Đồng ý kèm tệp xác nhận | Đã đồng ý; lịch sử giữ cả hai ý kiến | ✅ | f\|Agreed\|2; Agreed → PendingCustomerReconciliation → Disputed → PendingCustomerReconciliation → |
| PB38-08 | Gửi lần đầu kỳ T0 `HD-2025-0011` kèm hạn phản hồi `+07:00`; gửi lại cùng thời điểm dạng UTC để đối chứng | 200 cả hai | ✅ | Cả hai HTTP 200, chờ khách hàng đối soát, cùng hạn 23:59 05/01/2027. Trước khi sửa: `+07:00` trả HTTP 500 (L1) |

### PB-39 · Khóa kỳ sản lượng

| Mã | Kịch bản | Mong đợi | Kết quả | Bằng chứng |
|---|---|---|---|---|
| PB39-01 | Kế toán lập Bảng thanh toán cho kỳ mới của `HD-2025-0011`: khách hàng đã đồng ý nhưng chưa khóa | Bị chặn vì kỳ chưa khóa | ✅ | kỳ f\|Agreed; xem trước HTTP 400: Kỳ sản lượng chưa được khóa kỳ. Vui lòng hoàn tất đối soát và khóa kỳ trước khi lập Bảng thanh toán. / lập HTTP 400: Kỳ sản lượng chưa được khóa kỳ. Vui lòng hoàn tất đối soát và khóa kỳ trước … |
| PB39-02 | Nhân viên Khai thác khóa kỳ | 403 | ✅ | HTTP 403 |
| PB39-03 | Trưởng phòng Khai thác khóa kỳ; khóa lần hai | 200, lưu người khóa; lần hai 409 | ✅ | HTTP 200, người khóa Lê Quang Huy; HTTP 409: Kỳ "Kỳ sản lượng hiện tại T0 (Gemadept)" đã được khóa trước đó. |
| PB39-04 | Thông báo cho Kế toán sau khi khóa | `thuhuong` và `baongoc` nhận thông báo | ✅ | baongoc, thuhuong; Đã khóa kỳ sản lượng Kỳ sản lượng hiện tại T0 (Gemadept) (HD-2025-0010) |
| PB39-05 | Sửa, ghi thêm, nhập Excel vào kỳ đã khóa | 409 cả ba | ✅ | HTTP 409: Không thể sửa trực tiếp sản lượng khi kỳ đã khóa. Vui lòng dùng chức năng Điều chỉnh sau khóa kỳ (UC-46). / HTTP 409: Kỳ "Kỳ sản lượng hiện tại T0 (Gemadept)" (27/11/2026 - 27/12/2026) đã khóa, không ghi nhận thêm được. … |
| PB39-06 | Lập Bảng thanh toán cho kỳ T-2 `HD-2025-0010` đã khóa, chưa có bảng (xem trước) | 200, tính được tiền | ✅ | HTTP 200; tổng 218880000 |

### Giao diện

| Mã | Kịch bản | Kết quả quan sát | Kết quả |
|---|---|---|---|
| UI-01 | `admin` mở `/loai-ho-so` | Thấy đủ Loại hồ sơ; `AdjustmentDoc` ghi "Chưa có quy trình kích hoạt" | ✅ |
| UI-02 | `minhanh` mở `/loai-ho-so` | Trang báo không có quyền truy cập, không có mục này trong menu | ✅ |
| UI-03 | `admin` mở `/quy-trinh-phe-duyet`, chọn Hợp đồng | v2 Đang kích hoạt, v1 Ngừng sử dụng; phiên bản đã dùng không có nút sửa ([ảnh](evidence/task-72/ui-quy-trinh.png)) | ✅ |
| UI-04 | `minhanh` mở `HD-2025-0006` Hiệu lực | Có nút Tạo phụ lục và lời nhắc tạo Phụ lục; nút Gửi duyệt bị khóa, không có nút Chỉnh sửa | ✅ |
| UI-05 | Lưu nháp Phụ lục khi chưa nhập gì | Báo lỗi ở loại thay đổi, nội dung và ngày hiệu lực | ✅ |
| UI-06 | `quocminh` mở Phụ lục chờ duyệt | Hai cột Hợp đồng gốc và Phụ lục, đủ 4 dòng, dòng thay đổi tô vàng, có Phụ lục đã hiệu lực; đủ ba nút quyết định ([ảnh](evidence/task-72/ui-so-sanh-phu-luc.png)) | ✅ |
| UI-07 | Chọn Từ chối, để trống lý do | Nút "Xác nhận từ chối phụ lục" bị khóa | ✅ |
| UI-08 | `portal@gemadept-demo.vn` mở Hồ sơ chờ xử lý | Hiện "Hiện không có hồ sơ nào đang chờ quý khách xử lý" ([ảnh](evidence/task-72/ui-khong-co-ho-so.png)) | ✅ |
| UI-09 | Tân Cảng mở `HD-2025-0006-PL03`, chọn Xác nhận hồ sơ | Có nội dung và tệp trước khi xác nhận; sau đó báo thành công kèm thời điểm và phiên bản (xem O4) | ✅ |
| UI-10 | Gửi phản hồi khi chưa nhập nội dung | Báo "Vui lòng nhập nội dung phản hồi hoặc lý do đề nghị chỉnh sửa." | ✅ |
| UI-11 | Tân Cảng mở `HD-2025-0006`, gửi đề nghị thay đổi khi trống rồi khi đủ | Trống: báo lỗi nội dung và lý do. Đủ: có mã `YC-2026-0002`, trạng thái Đã tiếp nhận; Phụ lục hiện dưới Hợp đồng gốc ([ảnh](evidence/task-72/ui-de-nghi-thay-doi.png)) | ✅ |
| UI-12 | `minhhoang` mở `/san-luong` | Ô chọn Hợp đồng chỉ có 4 Hợp đồng Hiệu lực | ✅ |
| UI-13 | Sau khi Hải An báo sai, `minhhoang` gửi lại bản kê với hạn phản hồi được điền sẵn | Gửi được, kỳ chuyển Chờ khách hàng đối soát, hạn 23:59 01/01/2027 ([ảnh](evidence/task-72/ui-gui-lai-doi-soat.png)). Trước khi sửa: API trả 500, kỳ giữ nguyên Báo sai ([ảnh](evidence/task-72/ui-doi-soat-500.png)) | ✅ |
