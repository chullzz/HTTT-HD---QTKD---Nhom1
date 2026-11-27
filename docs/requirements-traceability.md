# Bảng truy vết yêu cầu

Bảng này nối mỗi yêu cầu trong [đề bài](de-bai.md) với Use Case, PB, ADR hoặc thiết kế, task và test. Agent và thành viên dùng bảng để đi từ mã rule (CTR, PRC, PAY, APR), ràng buộc mục 5.5 hoặc mục chức năng 4.x tới đúng tài liệu cần đọc. Nguồn chuẩn của từng loại thông tin theo [ADR 0007](adr/0007-nguon-yeu-cau-va-tai-lieu-du-an.md): nội dung yêu cầu ở đề bài, điều kiện nghiệm thu ở GitHub Issues, thuật ngữ ở [CONTEXT.md](../CONTEXT.md), quyết định ở [docs/adr/](adr/), phạm vi hoãn ở [deferred.md](deferred.md).

Cập nhật lần cuối: 28/11/2026, theo `main` tại commit `7f75759` (sau TASK-35). PR đang mở chỉ được ghi chú, chưa tính là đã triển khai.

## Cách dùng

1. Từ issue, lấy mã UC và mã rule (nếu issue không ghi mã rule, tìm các dòng có UC đó trong cột UC).
2. Mở dòng tương ứng: đọc UC trong `docs/suc/`, sequence diagram, ADR và thiết kế được dẫn.
3. Cột **Trạng thái** cho biết phần nào đã có trên `main`, phần nào hoãn hoặc chưa thiết kế. Việc hoãn có chi tiết trong [deferred.md](deferred.md).

## Cách cập nhật

- **Mã → UC → PB → ADR/thiết kế**: sửa khi đặc tả, PB hoặc ADR thay đổi. PR thêm ADR, sequence diagram hoặc thiết kế cho một mã thì sửa dòng của mã đó trong cùng PR.
- **Task, Test, Trạng thái**: task kiểm thử cuối sprint cập nhật (Sprint 2: TASK-42 #104 và TASK-43 #105). PR thường không cần sửa các cột này.
- Không chép lại nội dung UC hay quyết định vào bảng; chỉ dẫn tới nguồn.

**Trạng thái** dùng các mức: **Đã triển khai** (có code và test trên `main`), **Một phần**, **Đang làm** (có PR mở), **Hoãn** (ghi trong `deferred.md`), **Có đặc tả, chưa thiết kế** (có UC, chưa có sequence diagram hoặc thiết kế), **Chưa có UC**. Task có số `#` là issue đã tạo; task ghi "Sprint 3/4" lấy từ Sprint Plan, chưa có issue.

## 1. Business rule (đề bài mục 5.1–5.4)

### Hợp đồng (5.1)

| Mã | Nguyên văn | UC | PB | ADR / thiết kế | Task | Test | Trạng thái |
|---|---|---|---|---|---|---|---|
| CTR-01 | Chỉ được chỉnh sửa hợp đồng ở trạng thái Draft hoặc Revision Requested. | [UC-15](suc/suc01-16.md) | PB-17 | [sequence UC-15](sequence-diagram/uc-15-update-contract.md) | TASK-39 (#101) | `UpdateContractTests` | Đã triển khai |
| CTR-02 | Hợp đồng chỉ được Submit khi có khách hàng hợp lệ, thời gian hiệu lực hợp lệ và có ít nhất một tệp/hạng mục nội dung bắt buộc. | [UC-02](suc/suc01-16.md), [UC-03](suc/suc01-16.md), [UC-21](suc/suc17-32.md) | PB-02, PB-03 | [sequence UC-03](sequence-diagram/uc-03-submit-document.md), [sequence UC-21](sequence-diagram/uc-21-suspend-reactivate-customer.md), [thiết kế TASK-07](design/task-07-contracts.md) | TASK-08 (#16), TASK-37 (#99) | `SubmitContractTests` | Đã triển khai |
| CTR-03 | Không được chuyển trực tiếp từ Draft sang Approved. Hợp đồng phải đi qua quy trình phê duyệt. | [UC-03](suc/suc01-16.md), [UC-06](suc/suc01-16.md) | PB-03, PB-06 | [ADR 0005](adr/0005-phe-duyet-dung-chung-cung-transaction.md), [sequence UC-06](sequence-diagram/uc-06-approve-contract.md) | TASK-14 (#35), TASK-11 (#19) | Chưa có test gắn mã | Đã triển khai: Hợp đồng chỉ sang Đã duyệt qua module Phê duyệt |
| CTR-04 | Hợp đồng bị Rejected không được tự động sửa và submit lại; cần tạo bản chỉnh sửa hoặc chuyển về Revision theo quy tắc nhóm thiết kế. | [UC-03](suc/suc01-16.md), [UC-05](suc/suc01-16.md), [UC-06](suc/suc01-16.md), [UC-15](suc/suc01-16.md) | PB-06 | [ADR 0004](adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [sequence UC-05](sequence-diagram/uc-05-review-contract.md), [sequence UC-15](sequence-diagram/uc-15-update-contract.md) | TASK-14 (#35), TASK-11 (#19) | `ApprovalServiceTests` (`A_rejected_document_cannot_be_submitted_again`), `SubmitContractTests` (`Submit_rejected_contract_returns_conflict`) | Đã triển khai. Tạo bản chỉnh sửa từ Hợp đồng Từ chối ([UC-15](suc/suc01-16.md) A2.3): Hoãn |
| CTR-05 | Hợp đồng Approved chỉ chuyển Active khi đến ngày hiệu lực. | [UC-06](suc/suc01-16.md) | Chưa có PB ghi rõ | [sequence UC-06](sequence-diagram/uc-06-approve-contract.md) | Chưa có | — | Hoãn: làm cùng sprint ký điện tử, demo dừng ở Đã duyệt |
| CTR-06 | Hợp đồng Active không được xóa; nếu không sử dụng nữa phải chuyển Cancelled hoặc Expired theo quy tắc nghiệp vụ. | [UC-19](suc/suc17-32.md) | PB-21 | [CONTEXT](../CONTEXT.md) (Trạng thái hợp đồng) | TASK-48, TASK-59 (Sprint 3) | — | Có đặc tả, chưa thiết kế |
| CTR-07 | Khi hợp đồng Active/Approved bị thay đổi điều khoản quan trọng, phải tạo phụ lục thay vì sửa trực tiếp. | [UC-15](suc/suc01-16.md), [UC-18](suc/suc17-32.md), [UC-25](suc/suc17-32.md) | PB-17, PB-27 | [sequence UC-15](sequence-diagram/uc-15-update-contract.md), [CONTEXT](../CONTEXT.md) (Phụ lục) | TASK-39 (#101); TASK-58 (Sprint 3) | `UpdateContractTests` (`Update_of_approved_contract_is_refused_with_addendum_guidance`) | Một phần: đã chặn sửa và hướng dẫn tạo Phụ lục; tạo Phụ lục làm ở Sprint 3 |

### Bảng giá (5.2)

| Mã | Nguyên văn | UC | PB | ADR / thiết kế | Task | Test | Trạng thái |
|---|---|---|---|---|---|---|---|
| PRC-01 | Bảng giá phải gắn với khách hàng, hợp đồng, nhóm dịch vụ hoặc phạm vi áp dụng rõ ràng. | [UC-03](suc/suc01-16.md), [UC-29](suc/suc17-32.md), [UC-30](suc/suc17-32.md) | PB-31 | [sequence UC-29](sequence-diagram/uc-29-create-pricelist.md), [sequence UC-03](sequence-diagram/uc-03-submit-pricelist.md), [thiết kế TASK-31](design/task-31-pricelists.md), [CONTEXT](../CONTEXT.md) (Phạm vi áp dụng bảng giá) | TASK-31 (#93) | `PriceListBehaviorTests` (`Missing_scope_or_invalid_catalog_lines_are_rejected`) | Đã triển khai |
| PRC-02 | Bảng giá phải có thời gian hiệu lực; ngày bắt đầu không được lớn hơn ngày kết thúc. | [UC-29](suc/suc17-32.md), [UC-30](suc/suc17-32.md), [UC-31](suc/suc17-32.md) | PB-31 | [sequence UC-29](sequence-diagram/uc-29-create-pricelist.md), [sequence UC-31](sequence-diagram/uc-31-create-pricelist-version.md), [thiết kế TASK-31](design/task-31-pricelists.md) | TASK-31 (#93), TASK-33 (#95) | `PriceListBehaviorTests` (`Invalid_saved_draft_lists_scope_and_date_errors_without_creating_round`), `PriceListVersionTests` | Đã triển khai |
| PRC-03 | Không cho phép hai bảng giá Effective bị chồng thời gian hiệu lực cho cùng đối tượng áp dụng và cùng loại dịch vụ. | [UC-29](suc/suc17-32.md), [UC-30](suc/suc17-32.md), [UC-31](suc/suc17-32.md), [UC-32](suc/suc17-32.md) | PB-31, PB-34 | [sequence UC-31](sequence-diagram/uc-31-create-pricelist-version.md), [sequence UC-32](sequence-diagram/uc-32-approve-pricelist.md), [thiết kế TASK-31](design/task-31-pricelists.md) | TASK-31 (#93), TASK-33 (#95), TASK-34 (#96) | `PriceListBehaviorTests` (`Overlap_uses_customer_service_approved_status_and_closed_date_boundaries`), `PriceListVersionTests`, `PriceListApprovalTests` | Đã triển khai: kiểm trùng khi tạo và kiểm lại khi duyệt. Nhóm kiểm theo bảng Approved/Active, cùng Khách hàng và Dịch vụ |
| PRC-04 | Khi tạo version mới, version cũ phải được đánh dấu Superseded hoặc hết hiệu lực theo ngày. | [UC-31](suc/suc17-32.md), [UC-32](suc/suc17-32.md) | PB-33, PB-34 | [sequence UC-31](sequence-diagram/uc-31-create-pricelist-version.md), [sequence UC-32](sequence-diagram/uc-32-approve-pricelist.md), [CONTEXT](../CONTEXT.md) (Trạng thái bảng giá) | TASK-33 (#95), TASK-34 (#96) | `PriceListVersionTests`, `PriceListApprovalTests` | Một phần: tự chuyển Bị thay thế; Hết hiệu lực theo `EffectiveTo` chưa tự chuyển (Hoãn) |
| PRC-05 | Bảng giá đã dùng để sinh bảng thanh toán không được sửa trực tiếp; phải tạo version mới. | [UC-30](suc/suc17-32.md) | PB-32 | [sequence UC-30](sequence-diagram/uc-30-edit-pricelist.md) | TASK-32 (#94) | — | Đang làm (PR #129). Chưa có Bảng thanh toán nên chỉ kiểm được dấu hiệu đã dùng |
| PRC-06 | Bảng giá Rejected có thể chỉnh sửa lại và submit lại nếu nhóm thiết kế cho phép. | [UC-30](suc/suc17-32.md), [UC-32](suc/suc17-32.md) | PB-32 | [ADR 0004](adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md) (đang chặn gửi lại sau Từ chối), [sequence UC-30](sequence-diagram/uc-30-edit-pricelist.md), [deferred.md](deferred.md) (Bảng giá) | TASK-32 (#94) | — | Đang làm: PR #129 đề xuất ADR mới cho Bảng giá gửi lại sau Từ chối, chưa có trên `main` |

### Bảng thanh toán (5.3)

Đặc tả UC-38 đến UC-45 (`suc33-48.md`) có nội dung tương ứng nhưng không ghi mã PAY. Cột UC dưới đây được đối chiếu theo nội dung.

| Mã | Nguyên văn | UC | PB | ADR / thiết kế | Task | Test | Trạng thái |
|---|---|---|---|---|---|---|---|
| PAY-01 | Bảng thanh toán chỉ được lập khi hợp đồng còn hiệu lực và có bảng giá phù hợp tại kỳ tính phí. | [UC-38](suc/suc33-48.md) (A2a, A2b), [UC-19](suc/suc17-32.md) | PB-40 | — | TASK-76, TASK-89 (Sprint 4) | — | Có đặc tả, chưa thiết kế |
| PAY-02 | Sản lượng dùng để tính phí phải thuộc kỳ thanh toán và đã được xác nhận/đối soát theo quy tắc nhóm thiết kế. | [UC-36](suc/suc33-48.md), [UC-37](suc/suc33-48.md), [UC-38](suc/suc33-48.md) (A2c), [UC-53](suc/suc49-66.md) | PB-38, PB-39, PB-40 | — | TASK-86, TASK-89 (Sprint 4) | — | Có đặc tả, chưa thiết kế |
| PAY-03 | Bảng thanh toán phải lưu đơn giá tại thời điểm tính phí để không bị thay đổi khi bảng giá version mới xuất hiện. | [UC-31](suc/suc17-32.md), [UC-38](suc/suc33-48.md) | PB-33, PB-40 | [sequence UC-31](sequence-diagram/uc-31-create-pricelist-version.md), [CONTEXT](../CONTEXT.md) (Bị thay thế, Thuế suất) | TASK-33 (#95); TASK-89 (Sprint 4) | `PriceListVersionTests` (phía Bảng giá) | Một phần: Bảng giá giữ phiên bản cũ; lưu đơn giá trên Bảng thanh toán làm ở Sprint 4 |
| PAY-04 | Không cho phép submit bảng thanh toán nếu tổng tiền âm hoặc thiếu dòng dịch vụ bắt buộc. | [UC-03](suc/suc01-16.md), [UC-39](suc/suc33-48.md) (A7b), [UC-40](suc/suc33-48.md) | PB-42 | — | TASK-77, TASK-90 (Sprint 4) | — | Có đặc tả, chưa thiết kế |
| PAY-05 | Sau khi Approved hoặc Signed, không được sửa trực tiếp; nếu sai phải tạo hồ sơ điều chỉnh hoặc hủy theo quy trình. | [UC-18](suc/suc17-32.md), [UC-39](suc/suc33-48.md) (A4), [UC-43](suc/suc33-48.md), [UC-46](suc/suc33-48.md) | PB-41, PB-45 | — | TASK-78, TASK-93 (Sprint 4) | — | Có đặc tả, chưa thiết kế |
| PAY-06 | Một bảng thanh toán chỉ được gửi ký điện tử sau khi đã Approved nội bộ. | [UC-16](suc/suc01-16.md), [UC-41](suc/suc33-48.md) | PB-18, PB-43 | — | TASK-66 (Sprint 3), TASK-91 (Sprint 4) | — | Có đặc tả, chưa thiết kế |
| PAY-07 | Nếu ký điện tử thất bại hoặc bị hủy, trạng thái phải phản ánh rõ để người dùng biết cần xử lý lại. | [UC-17](suc/suc17-32.md), [UC-18](suc/suc17-32.md) | PB-20, PB-62 | — | TASK-67, TASK-68 (Sprint 3) | — | Có đặc tả, chưa thiết kế |

### Phê duyệt và ký điện tử (5.4)

| Mã | Nguyên văn | UC | PB | ADR / thiết kế | Task | Test | Trạng thái |
|---|---|---|---|---|---|---|---|
| APR-01 | Chỉ người được giao ở bước hiện tại mới được approve/reject/request revision. Kiểm tra role là chưa đủ. | [UC-04](suc/suc01-16.md), [UC-05](suc/suc01-16.md), [UC-06](suc/suc01-16.md), [UC-27](suc/suc17-32.md), [UC-28](suc/suc17-32.md), [UC-32](suc/suc17-32.md) | PB-04, PB-06, PB-12 | [ADR 0006](adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), [sequence UC-04](sequence-diagram/uc-04-view-pending-documents.md), [sequence UC-05](sequence-diagram/uc-05-review-contract.md), [sequence UC-06](sequence-diagram/uc-06-approve-contract.md), [sequence UC-32](sequence-diagram/uc-32-approve-pricelist.md) | TASK-14 (#35), TASK-09 (#17), TASK-10 (#18), TASK-11 (#19), TASK-34 (#96) | `ApprovalServiceTests`, `ApprovalDecisionTests`, `ApprovalInboxTests` | Đã triển khai |
| APR-02 | Không cho phép duyệt nhảy bước hoặc duyệt lại bước đã hoàn thành. | [UC-04](suc/suc01-16.md), [UC-05](suc/suc01-16.md), [UC-06](suc/suc01-16.md), [UC-27](suc/suc17-32.md), [UC-28](suc/suc17-32.md), [UC-32](suc/suc17-32.md) | PB-12 | [ADR 0006](adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), [sequence UC-05](sequence-diagram/uc-05-review-contract.md), [sequence UC-06](sequence-diagram/uc-06-approve-contract.md) | TASK-14 (#35); TASK-56 (Sprint 3) | `ApprovalServiceTests` (`Approving_an_instance_that_already_finished_is_rejected`, `Second_approver_after_the_step_is_done_gets_step_already_processed`), `ApprovalDecisionTests` | Một phần: đã chặn duyệt lại bước đã xong; hai request duyệt đồng thời (PB-12) kiểm ở Sprint 3 |
| APR-03 | Mỗi hành động phê duyệt phải ghi comment hoặc lý do nếu reject/request revision. | [UC-05](suc/suc01-16.md), [UC-06](suc/suc01-16.md), [UC-27](suc/suc17-32.md), [UC-28](suc/suc17-32.md), [UC-32](suc/suc17-32.md) | PB-05, PB-06, PB-34 | [deferred.md](deferred.md) (Đồng ý không bắt buộc nhận xét, chốt 14/11/2026), [sequence UC-05](sequence-diagram/uc-05-review-contract.md) | TASK-10 (#18), TASK-11 (#19), TASK-34 (#96) | `ApprovalServiceTests`, `ApprovalDecisionTests` | Đã triển khai |
| APR-04 | Nếu một bước bị Reject, hồ sơ kết thúc ở trạng thái Rejected hoặc quay về Revision theo quy tắc được thiết kế. | [UC-05](suc/suc01-16.md), [UC-06](suc/suc01-16.md), [UC-27](suc/suc17-32.md), [UC-28](suc/suc17-32.md) | PB-05, PB-06, PB-16 | [ADR 0004](adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [sequence UC-05](sequence-diagram/uc-05-review-contract.md), [sequence UC-32](sequence-diagram/uc-32-approve-pricelist.md) | TASK-10 (#18), TASK-11 (#19), TASK-14 (#35) | `ApprovalServiceTests`, `ApprovalDecisionTests` | Đã triển khai cho Hợp đồng. Ngoại lệ cho Bảng giá: xem PRC-06 |
| APR-05 | Khi bước cuối cùng được approve, hồ sơ chuyển Approved và có thể phát sinh event để gửi ký điện tử. | [UC-05](suc/suc01-16.md), [UC-06](suc/suc01-16.md), [UC-16](suc/suc01-16.md) | PB-06, PB-18 | [ADR 0005](adr/0005-phe-duyet-dung-chung-cung-transaction.md), [sequence UC-06](sequence-diagram/uc-06-approve-contract.md) | TASK-11 (#19), TASK-14 (#35); TASK-49, TASK-63 (Sprint 3) | `ApprovalServiceTests` (`Approve_at_the_last_step_marks_the_instance_approved_and_calls_the_handler`) | Một phần: chuyển Đã duyệt xong; sự kiện gửi ký làm ở Sprint 3 |
| APR-06 | Dịch vụ ký điện tử có thể xử lý bất đồng bộ và trả callback/webhook; hệ thống phải cập nhật trạng thái ký tương ứng. | [UC-16](suc/suc01-16.md), [UC-17](suc/suc17-32.md) | PB-18, PB-19 | [ADR 0001](adr/0001-modular-monolith.md) (module `Signing/`) | TASK-49, TASK-63 (Sprint 3) | — | Có đặc tả, chưa thiết kế |
| APR-07 | Nếu Notification Service hoặc E-Sign Service tạm thời lỗi, nghiệp vụ chính không nên làm hỏng dữ liệu đã duyệt; cần có cơ chế retry hoặc trạng thái chờ xử lý. | [UC-03](suc/suc01-16.md), [UC-05](suc/suc01-16.md), [UC-06](suc/suc01-16.md), [UC-16](suc/suc01-16.md), [UC-17](suc/suc17-32.md), [UC-18](suc/suc17-32.md) | PB-18 | [ADR 0001](adr/0001-modular-monolith.md), [ADR 0005](adr/0005-phe-duyet-dung-chung-cung-transaction.md), [deferred.md](deferred.md) (Outbox, Notification) | TASK-64 (Sprint 3) | — | Hoãn: chưa có Outbox; TASK-38 ghi thẳng bảng `notifications` |

## 2. Ràng buộc kỹ thuật (đề bài mục 5.5)

| Vấn đề | Liên quan | ADR / thiết kế | Task | Test | Trạng thái |
|---|---|---|---|---|---|
| Double submit | PB-03, [UC-03](suc/suc01-16.md), [UC-29](suc/suc17-32.md) | [ADR 0005](adr/0005-phe-duyet-dung-chung-cung-transaction.md) (ràng buộc duy nhất Lượt duyệt), [thiết kế TASK-31](design/task-31-pricelists.md) (Idempotency-Key tạo Bảng giá) | TASK-14 (#35), TASK-08 (#16), TASK-31 (#93) | `ApprovalServiceTests` (`Database_rejects_a_second_running_instance_for_the_same_document`), `SubmitContractTests` (`Submit_twice_by_same_owner_is_idempotent_and_creates_only_one_instance`), `PriceListTests` (`Create_multiple_lines_read_detail_and_replay_same_request_without_duplicates`) | Một phần: chưa có Idempotency-Key khi tạo Hợp đồng và gửi Yêu cầu đăng ký dịch vụ (Hoãn) |
| Race condition khi duyệt | APR-02, PB-12 | [ADR 0006](adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), [CONTEXT](../CONTEXT.md) (`Contract.Version`, `PriceList.Version`) | TASK-14 (#35), TASK-39 (#101); TASK-56 (Sprint 3) | `ApprovalDecisionTests` (`A_second_legal_approver_gets_a_conflict_after_the_step_was_processed`), `UpdateContractTests` (`Concurrent_updates_with_the_same_version_let_exactly_one_win`) | Một phần: hai request duyệt đồng thời kiểm ở Sprint 3 (PB-12) |
| Event bị mất | APR-07, PB-18 | [ADR 0001](adr/0001-modular-monolith.md), [ADR 0005](adr/0005-phe-duyet-dung-chung-cung-transaction.md), [deferred.md](deferred.md) (Outbox, Notification) | TASK-64 (Sprint 3) | — | Hoãn |
| Phân quyền theo ngữ cảnh | APR-01, PB-04, PB-12 | [ADR 0006](adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md) | TASK-14 (#35) | `ApprovalServiceTests` (`A_user_who_is_not_an_approver_of_the_current_step_cannot_act`), `ApprovalDecisionTests` | Đã triển khai |
| Dữ liệu lịch sử | PAY-03, PB-40 | Xem PAY-03 | TASK-89 (Sprint 4) | — | Một phần, xem PAY-03 |
| Tích hợp ký điện tử | [UC-16](suc/suc01-16.md), [UC-17](suc/suc17-32.md), [UC-18](suc/suc17-32.md), [UC-60](suc/suc49-66.md), [UC-61](suc/suc49-66.md); PB-18, PB-19, PB-20, PB-61, PB-62 | [ADR 0003](adr/0003-gop-submitted-va-under-review.md) ("Đã ký" không phải trạng thái Hợp đồng) | TASK-49, TASK-50, TASK-62 đến TASK-68 (Sprint 3) | — | Có đặc tả, chưa thiết kế |

## 3. Chức năng nghiệp vụ (đề bài mục 4)

| Mục | UC | PB | ADR / thiết kế | Trạng thái |
|---|---|---|---|---|
| 4.1 Quản lý khách hàng | [UC-01](suc/suc01-16.md), [UC-11](suc/suc01-16.md), [UC-21](suc/suc17-32.md), [UC-51](suc/suc49-66.md) | PB-01, PB-11, PB-23, PB-52 | [thiết kế TASK-06](design/task-06-customers-module.md), [sequence UC-01](sequence-diagram/uc-01-create-customer.md), [sequence UC-11](sequence-diagram/uc-11-update-customer.md), [sequence UC-21](sequence-diagram/uc-21-suspend-reactivate-customer.md) | Tạo, sửa, tạm ngưng: Đã triển khai. Tra cứu hợp đồng, bảng giá, bảng thanh toán theo Khách hàng (nội bộ): chỉ có ở hậu điều kiện [UC-01](suc/suc01-16.md), chưa có UC hoặc PB riêng |
| 4.2 Quản lý hợp đồng | [UC-02](suc/suc01-16.md), [UC-03](suc/suc01-16.md), [UC-15](suc/suc01-16.md), [UC-19](suc/suc17-32.md), [UC-25](suc/suc17-32.md) | PB-02, PB-03, PB-17, PB-21, PB-27 | [thiết kế TASK-07](design/task-07-contracts.md), [sequence UC-02](sequence-diagram/uc-02-create-contract.md), [sequence UC-15](sequence-diagram/uc-15-update-contract.md) | Tạo, sửa, gửi duyệt: Đã triển khai. Hủy: Sprint 3. Gia hạn: không có UC riêng, thực hiện bằng Phụ lục thay đổi thời hạn (CONTEXT: Phụ lục) |
| 4.3 Quản lý phụ lục hợp đồng | [UC-25](suc/suc17-32.md), [UC-26](suc/suc17-32.md), [UC-27](suc/suc17-32.md), [UC-28](suc/suc17-32.md), [UC-56](suc/suc49-66.md) | PB-27, PB-28, PB-29, PB-30, PB-57 | [CONTEXT](../CONTEXT.md) (Phụ lục) | Có đặc tả, chưa thiết kế (Sprint 3) |
| 4.4 Quản lý bảng giá | [UC-29](suc/suc17-32.md), [UC-30](suc/suc17-32.md), [UC-31](suc/suc17-32.md), [UC-32](suc/suc17-32.md), [UC-49](suc/suc49-66.md), [UC-57](suc/suc49-66.md) | PB-31, PB-32, PB-33, PB-34, PB-50, PB-58 | [thiết kế TASK-31](design/task-31-pricelists.md), [sequence UC-29](sequence-diagram/uc-29-create-pricelist.md), [sequence UC-30](sequence-diagram/uc-30-edit-pricelist.md), [sequence UC-31](sequence-diagram/uc-31-create-pricelist-version.md), [sequence UC-32](sequence-diagram/uc-32-approve-pricelist.md), [sequence UC-49](sequence-diagram/uc-49-send-pricelist.md), [sequence UC-57](sequence-diagram/uc-57-view-customer-pricelists.md) | Tạo, phiên bản, duyệt, xuất PDF: Đã triển khai. Sửa: Đang làm. Cổng khách hàng xem bảng giá: chưa làm |
| 4.5 Quản lý sản lượng thực hiện | [UC-33](suc/suc33-48.md), [UC-34](suc/suc33-48.md), [UC-35](suc/suc33-48.md), [UC-36](suc/suc33-48.md), [UC-37](suc/suc33-48.md), [UC-46](suc/suc33-48.md) | PB-35 đến PB-39, PB-48 | — | Có đặc tả, chưa thiết kế (Sprint 4) |
| 4.6 Quản lý bảng thanh toán | [UC-38](suc/suc33-48.md) đến [UC-43](suc/suc33-48.md), [UC-50](suc/suc49-66.md) | PB-40 đến PB-45, PB-51 | — | Có đặc tả, chưa thiết kế (Sprint 4) |
| 4.7 Quản lý quy trình phê duyệt | [UC-03](suc/suc01-16.md), [UC-04](suc/suc01-16.md), [UC-05](suc/suc01-16.md), [UC-06](suc/suc01-16.md), [UC-12](suc/suc01-16.md), [UC-13](suc/suc01-16.md), [UC-14](suc/suc01-16.md), [UC-20](suc/suc17-32.md) | PB-03 đến PB-06, PB-12, PB-14, PB-15, PB-16, PB-22 | [ADR 0003](adr/0003-gop-submitted-va-under-review.md), [ADR 0004](adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0005](adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0006](adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md) | Module Phê duyệt dùng chung, quy trình là dữ liệu: Đã triển khai. Màn hình cấu hình loại hồ sơ, quy trình, phiên bản: Sprint 3 |
| 4.8 Áp dụng chữ ký điện tử | [UC-16](suc/suc01-16.md), [UC-17](suc/suc17-32.md), [UC-18](suc/suc17-32.md), [UC-60](suc/suc49-66.md), [UC-61](suc/suc49-66.md) | PB-18, PB-19, PB-20, PB-61, PB-62 | [ADR 0001](adr/0001-modular-monolith.md), [ADR 0003](adr/0003-gop-submitted-va-under-review.md) | Có đặc tả, chưa thiết kế (Sprint 3) |
| 4.9 Quản lý thông báo | Chưa có UC | Chưa có PB | [ADR 0001](adr/0001-modular-monolith.md), [ADR 0005](adr/0005-phe-duyet-dung-chung-cung-transaction.md), [deferred.md](deferred.md) (Outbox, Notification) | **Chưa có UC**: xem danh sách thông báo, đánh dấu đã đọc, thông báo hợp đồng hoặc bảng giá sắp hết hạn. Các UC khác chỉ nhắc việc gửi thông báo |
| 4.10 Nhật ký và truy vết | [UC-48](suc/suc33-48.md) | PB-13, PB-49 | [sequence audit-log-interceptor](sequence-diagram/audit-log-interceptor.md), [sequence UC-48](sequence-diagram/uc-48-search-audit-logs.md) | Ghi và tra cứu nhật ký: Đã triển khai (TASK-40 #102, TASK-41 #103; `AuditLogInterceptorTests`, `AuditLogSearchTests`). Tra cứu theo phiên ký: chờ ký điện tử |

## 4. Yêu cầu kỹ thuật (đề bài mục 6)

| Yêu cầu | Cách đáp ứng | Trạng thái |
|---|---|---|
| 6.1 Web API, .NET Core, C#, PostgreSQL | [ADR 0001](adr/0001-modular-monolith.md), [ADR 0002](adr/0002-ef-core-migrations-la-nguon-chuan-schema.md), [README.md](../README.md) | Đáp ứng |
| 6.2 AI Agent | [AGENTS.md](../AGENTS.md), [CONTRIBUTING.md](../CONTRIBUTING.md) | Đáp ứng |
| 6.3 Gitlab | Nhóm dùng GitHub. Sprint Plan (TASK-01) ghi lý do GitLab giới hạn số thành viên | Lệch đề bài, **chưa có ADR** ghi lý do |
| 6.4 UML: Use case, class diagram, sequence diagram | Đặc tả Use Case ở `docs/suc/`; sequence diagram ở [docs/sequence-diagram/](sequence-diagram/README.md); ERD trên Drive, migration là nguồn chuẩn schema ([ADR 0002](adr/0002-ef-core-migrations-la-nguon-chuan-schema.md)) | Một phần: **chưa có class diagram trong repo** |
| 6.5 Figma: UI, prototype | Figma trên Drive (ngoài repo); chuẩn giao diện ở [DESIGN.md](../DESIGN.md) | Ngoài repo |

## 5. Lỗ hổng cần xử lý

Các mục dưới đây là khoảng trống giữa đề bài và tài liệu hiện có, chưa phải quyết định. Mỗi mục cần nhóm chọn: bổ sung (UC, PB, ADR, thiết kế) hoặc ghi vào `deferred.md` là cố ý bỏ.

1. **Mục 4.9 thông báo**: không có UC hoặc PB cho xem danh sách thông báo, đánh dấu đã đọc và thông báo sắp hết hạn.
2. **Mục 4.1 tra cứu hồ sơ theo Khách hàng (nội bộ)**: chỉ có ở hậu điều kiện UC-01; Cổng khách hàng có UC-55, UC-57 đến UC-59 nhưng nhân viên nội bộ chưa có UC riêng.
3. **CTR-05** không có PB nào ghi rõ việc Đã duyệt chuyển Hiệu lực theo ngày.
4. **Chưa có sequence diagram hoặc thiết kế** cho CTR-06, PAY-01 đến PAY-07, APR-06 và ràng buộc tích hợp ký điện tử. Sprint Plan đã có task vẽ sequence ở Sprint 3–4 (TASK-44 đến TASK-51, TASK-74 đến TASK-81).
5. **UC-38 đến UC-45 không ghi mã PAY**; truy vết PAY hiện dựa vào bảng này.
6. **PRC-06 và ADR 0004** đang mâu thuẫn trên `main`; PR #129 đề xuất ADR mới.
7. **Mục 6.3**: dùng GitHub thay GitLab nhưng chưa có ADR.
8. **Mục 6.4**: chưa có class diagram trong repo.
9. **Đánh số UC**: đặc tả nhảy từ UC-46 sang UC-48, không có UC-47. Cần xác nhận UC-47 bị bỏ hay bị thiếu.
