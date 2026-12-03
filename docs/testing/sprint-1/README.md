# TASK-13 — Kết quả nghiệm thu Sprint 1

> **Bộ E2E của Sprint 1 hiện không chạy được trên `main`.** Từ TASK-24, ứng dụng bỏ đăng nhập giả và ô "Đang đóng vai", chỉ nhận đăng nhập JWT. Tài liệu này là bằng chứng của lần nghiệm thu gốc; muốn chạy lại, xem [run.md](run.md).

Ngày kiểm thử: **16/11/2026**, khoảng **11:17–11:18 (UTC+7)**. Người phụ trách: **Hoàn**, kiểm thử toàn bộ phần việc TASK-13.1 và TASK-13.2 theo lựa chọn đã chốt.

Ứng dụng được chạy từ checkout riêng của **`main@058e958e345904d6b04b9f170ff68c5a18752d7d`**. Trong lần nghiệm thu gốc này, TASK-13 chỉ bổ sung harness và tài liệu; code ứng dụng trong checkout nghiệm thu không bị sửa. Các Người dùng được lấy từ seed thật; Khách hàng và Hợp đồng là dữ liệu giả được tạo qua giao diện/API trong database riêng. Phần sửa ứng dụng local sau đó được ghi riêng trong [bản bổ sung](local-contract-navigation.md).

## Kết quả

| Kiểm tra | Kết quả | Bằng chứng |
|---|---|---|
| Backend restore ở locked mode | Đạt | `packages.lock.json` của commit nghiệm thu |
| Backend build | Đạt, 0 warning / 0 error | .NET SDK 10.0.404 |
| Backend format | Đạt | `dotnet format --verify-no-changes --no-restore` |
| Test backend trên PostgreSQL thật | **125/125**, không bỏ qua | [backend-tests.json](evidence/backend-tests.json) |
| Frontend `npm ci` và build | Đạt | Node.js 24.22.3, Vite 6.4.5 |
| E2E bằng Chrome thật | **8/8**, không retry | [run.json](evidence/run.json), khoảng 40 giây |
| Đối chiếu trạng thái lưu trong database | Đạt | [database.json](evidence/database.json) |

Môi trường: PostgreSQL **18.6** (README yêu cầu từ 17, CI dùng 17), Chrome **155.0.8059.39**, Playwright **1.65.1**, desktop 1440×1000, locale `vi-VN`, múi giờ `Asia/Ho_Chi_Minh`. Database E2E và database test backend tách biệt.

## Đối chiếu 21 ô nghiệm thu PB-01 đến PB-06

Nguồn yêu cầu: các issue [PB-01 #3](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/3), [PB-02 #4](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/4), [PB-03 #5](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/5), [PB-04 #6](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/6), [PB-05 #7](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/7), [PB-06 #8](https://github.com/chullzz/HTTT-HD---QTKD---Nhom1/issues/8). Kết quả dưới đây áp dụng cho commit main và lần chạy được ghi trong `run.json`.

| Mã | Điều kiện nghiệm thu | Kết quả và bằng chứng |
|---|---|---|
| PB-01.1 | Lưu mã, tên, MST, địa chỉ, Người đại diện, liên hệ | **Đạt** — tạo qua UI, đối chiếu các trường và Người tạo từ API; [Khách hàng đã tạo](evidence/customer-created.png) |
| PB-01.2 | Thiếu trường bắt buộc thì báo lỗi | **Đạt** — form trống hiện lỗi; [ảnh](evidence/customer-required-fields.png); test `Missing_required_information_is_reported_without_saving` |
| PB-01.3 | MST trùng báo đã tồn tại và mở hồ sơ cũ | **Đạt** — UI mở đúng id và tên ban đầu; [ảnh](evidence/customer-duplicate.png) |
| PB-02.1 | Lưu Khách hàng, thời hạn, giá trị, điều khoản và tệp | **Đạt** — tạo Hợp đồng thật, kiểm các trường từ API, tải lại PDF đúng byte; [Nháp](evidence/contract-draft.png) |
| PB-02.2 | Hợp đồng mới ở Nháp | **Đạt** — API trả `Draft`, UI hiện Nháp; [ảnh](evidence/contract-draft.png) |
| PB-02.3 | Ngày bắt đầu sau ngày kết thúc thì báo lỗi | **Đạt** — UI chặn lưu; [ảnh](evidence/contract-invalid-dates.png); test `Create_rejects_start_date_after_end_date` |
| PB-02.4 | Chỉ chọn Khách hàng đang hoạt động | **Đạt** — Khách hàng Tạm ngưng bị loại khỏi dropdown; gửi trực tiếp API nhận 400; [ảnh](evidence/suspended-customer-excluded.png) |
| PB-03.1 | Thiếu thông tin bắt buộc thì không gửi được | **Đạt** — Nháp thiếu tệp bị khóa nút xác nhận; API trả 400, Hợp đồng còn Draft và không có Lượt duyệt; [ảnh](evidence/submit-missing-attachment.png) |
| PB-03.2 | Gửi nhiều lần chỉ một Lượt duyệt | **Đạt** — gửi UI rồi hai request lặp; SQL đếm đúng 1 Lượt duyệt cho `HD-2026-0001`; [database.json](evidence/database.json) |
| PB-03.3 | Gửi xong Chờ duyệt, Người duyệt đầu nhận Hồ sơ | **Đạt** — `PendingApproval`, Quốc Minh thấy Hồ sơ trong danh sách; Giám đốc chưa thấy; [Pháp chế](evidence/legal-pending.png) |
| PB-04.1 | Chỉ thấy Hồ sơ thuộc bước được xử lý | **Đạt** — kiểm danh sách của Pháp chế/Giám đốc theo bước; test `Pending_lists_the_document_only_for_approvers_of_the_current_step` |
| PB-04.2 | Mở được nội dung, tệp và ý kiến trước | **Đạt** — mở chi tiết qua inbox, tải PDF đúng byte; Giám đốc thấy hành động Pháp chế; [ảnh](evidence/director-pending.png), các lý do được giữ sau reload |
| PB-04.3 | Không có Hồ sơ thì thông báo | **Đạt** — ca đầu chạy khi inbox Giám đốc rỗng; [ảnh](evidence/inbox-empty.png) |
| PB-05.1 | Có Đồng ý, Yêu cầu sửa, Từ chối | **Đạt** — ba nút hiện ở bước Pháp chế và cả ba được thực hiện trên Hồ sơ thật |
| PB-05.2 | Yêu cầu sửa/Từ chối bắt buộc lý do | **Đạt** — trống/khoảng trắng bị khóa; lý do ngắn `Sai giá` được nhận và lưu; backend cũng phủ `Request_revision_and_reject_without_a_reason_are_rejected_and_change_nothing` |
| PB-05.3 | Đồng ý chuyển Ban Giám đốc | **Đạt** — bước Pháp chế hoàn thành, Giám đốc nhận Hồ sơ; [ảnh](evidence/director-pending.png) |
| PB-05.4 | Yêu cầu sửa trả về Kinh doanh | **Đạt** — `RevisionRequested`, Người phụ trách vẫn là Minh Anh, có người xử lý và lý do; [ảnh](evidence/legal-requestrevision.png), API Hợp đồng trong E2E |
| PB-06.1 | Chỉ Người duyệt hiện tại được quyết định | **Đạt** — Người phụ trách chỉ xem, không có nút; Văn Bình gửi quyết định ở bước Giám đốc nhận 403, Hồ sơ giữ trạng thái cũ |
| PB-06.2 | Đồng ý cuối chuyển Hợp đồng Đã duyệt | **Đạt** — cả Hợp đồng và Lượt duyệt `Approved`, hai bước Completed; [ảnh](evidence/approved.png), [database.json](evidence/database.json) |
| PB-06.3 | Yêu cầu sửa/Từ chối bắt buộc lý do | **Đạt** — kiểm trống/khoảng trắng qua UI và API 400 tại bước Giám đốc; lý do `Sai giá` lưu sau reload; [Yêu cầu sửa](evidence/director-requestrevision.png), [Từ chối](evidence/director-reject.png) |
| PB-06.4 | Hợp đồng Từ chối không gửi lại được | **Đạt** — Từ chối thật ở cả hai bước, gửi lại bằng Người phụ trách nhận 409; Hợp đồng và Lượt duyệt vẫn `Rejected`; [Pháp chế Từ chối](evidence/legal-reject.png), [Giám đốc Từ chối](evidence/director-reject.png) |

Các test backend được tham chiếu nằm trong [CustomerTests](../../../backend/tests/Qtkd.Api.Tests/Customers/CustomerTests.cs), [CreateContractTests](../../../backend/tests/Qtkd.Api.Tests/Contracts/CreateContractTests.cs), [SubmitContractTests](../../../backend/tests/Qtkd.Api.Tests/Contracts/SubmitContractTests.cs), [ApprovalInboxTests](../../../backend/tests/Qtkd.Api.Tests/Approvals/ApprovalInboxTests.cs) và [ApprovalDecisionTests](../../../backend/tests/Qtkd.Api.Tests/Approvals/ApprovalDecisionTests.cs). Tên/kết quả từng trường hợp được lưu trong `backend-tests.json`.

## Các Hồ sơ đã diễn tập

| Hợp đồng | Kịch bản | Trạng thái Hợp đồng / Lượt duyệt |
|---|---|---|
| HD-2026-0001 | Pháp chế Đồng ý → Giám đốc Đồng ý | Approved / Approved |
| HD-2026-0002 | Pháp chế Yêu cầu sửa | RevisionRequested / RevisionRequested |
| HD-2026-0003 | Pháp chế Từ chối | Rejected / Rejected |
| HD-2026-0004 | Pháp chế Đồng ý → Giám đốc Yêu cầu sửa | RevisionRequested / RevisionRequested |
| HD-2026-0005 | Pháp chế Đồng ý → Giám đốc Từ chối | Rejected / Rejected |
| HD-2026-0006 | Thiếu tệp khi Gửi duyệt | Draft / không có Lượt duyệt |

Id Hợp đồng, id Lượt duyệt và Khách hàng tương ứng có trong [run.json](evidence/run.json). Các mã trên thuộc database riêng của lần chạy này, không phải dữ liệu seed được tạo sẵn trong mọi máy.

## Bàn giao và phạm vi còn lại

- Bản sửa và demo local bổ sung ngày 16/11/2026: [USD có phần lẻ và danh sách Hợp đồng](local-contract-navigation.md). Đây là thay đổi trên nhánh TASK-13; kết quả và ảnh của `main@058e958` ở các mục phía trên giữ nguyên theo lần nghiệm thu gốc.
- [Kịch bản demo đủ ba kết quả](demo.md) đã được diễn tập bằng bộ E2E trên Chrome, gồm đổi Người dùng, thao tác popup, tải tệp và reload kết quả.
- [Hướng dẫn chạy lại](run.md) mô tả môi trường, database riêng và vị trí bằng chứng.
- Không phát hiện lỗi ứng dụng làm thất bại 21 tiêu chí trong lần chạy này. Hai lần sửa harness trước đó xử lý selector tiêu đề trùng và phản hồi HTTP 204; không ghi chúng thành bug nghiệp vụ của ứng dụng.
- Sửa Hợp đồng thật rồi gửi lại, ký điện tử/Hiệu lực, thông báo, cấu hình quy trình và quyết định đồng thời theo `docs/deferred.md`; không tính chúng là thiếu sót của nghiệm thu này.
- Sau khi PR chứa bằng chứng được review, hai task con #29/#30 có thể đóng theo kết quả bàn giao. Người phụ trách đóng task cha #21 khi các task con đã đóng. Scrum Master xác nhận và đóng PB-01..06 theo `CONTRIBUTING.md`; báo cáo này không tự thay trạng thái các User Story.
