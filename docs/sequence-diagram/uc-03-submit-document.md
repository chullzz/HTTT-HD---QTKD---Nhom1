# [UC-03] Gửi hồ sơ trình duyệt (Sequence Diagram)

- **Actor**: Người phụ trách (`Owner` - Nhân viên Kinh doanh, Nhân viên Kế toán)
- **Mục tiêu**: Khởi tạo một Lượt duyệt (`ApprovalInstance`) mới gắn với phiên bản Quy trình phê duyệt (`WorkflowDefinition`) đang kích hoạt (`IsActive = true`), chốt danh sách Người duyệt cho Bước 1 (trừ người gửi, [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md)), chuyển trạng thái Hồ sơ sang Chờ duyệt (`PendingApproval`) trong cùng transaction ([ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md)) và ghi Nhật ký thao tác.
- **Ràng buộc chính**:
  - Chỉ Người phụ trách (`CreatedBy`) được Gửi duyệt (`CONTEXT.md`).
  - CTR-02 (Hợp đồng đủ khách hàng hợp lệ, thời gian hiệu lực, tệp/nội dung bắt buộc); PRC-01/02/03 (Bảng giá).
  - Phụ lục (TASK-58.1, [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)): cùng endpoint với Hợp đồng, Loại hồ sơ `Addendum`, quyền `Amendment.Submit` (Hợp đồng dùng `Contract.Submit`). Hợp đồng gốc phải còn Đã duyệt hoặc Hiệu lực (CTR-07). Điều kiện gửi là quy tắc nội dung của UC-25 bước 5 (`AddendumRules`) cộng CTR-02: có tệp đính kèm, Khách hàng đang hoạt động (`AddendumSubmissionValidator`). Hợp đồng gốc không đổi ở mọi bước.
  - Double submit (PB-03, ADR 0005): mỗi Hồ sơ có tối đa một `ApprovalInstance` đang `Running` (ràng buộc duy nhất có điều kiện `ux_approval_instances_running_document` ở PostgreSQL); cùng Người phụ trách gửi lại khi đang chạy thì trả về Lượt duyệt hiện có.
  - Từ chối: đọc `RejectionBehavior` của Loại hồ sơ ([ADR 0016](../adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md)). Hợp đồng (`Terminate`) bị Từ chối không được gửi lại (ADR 0004, CTR-04); Bảng giá (`AllowResubmit`) bị Từ chối sau khi sửa về Nháp được gửi lại (ADR 0009, PRC-06).
  - Chốt Người duyệt bước 1 khi vào bước (ADR 0006): lấy theo `ApproverRoleCode` hoặc `ApproverUserId`, **loại trừ `SubmittedByUserId`**, kiểm tra còn ít nhất một Người dùng đang hoạt động (`!Locked`) và có quyền quyết định phê duyệt.
- **Đặc tả & Thiết kế**: [UC-03 trong docs/suc/suc01-16.md](../suc/suc01-16.md), [ApprovalService.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalService.cs), [ContractsController.cs](../../backend/src/Qtkd.Api/Contracts/ContractsController.cs), [AddendumApprovalHandler.cs](../../backend/src/Qtkd.Api/Contracts/AddendumApprovalHandler.cs), [AddendumSubmissionValidator.cs](../../backend/src/Qtkd.Api/Contracts/AddendumSubmissionValidator.cs).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Owner as Người phụ trách (NVKD / Kế toán)
    participant UI as Giao diện Web (Frontend)
    participant Ctrl as Document Controller<br/>(vd. ContractsController)
    participant Svc as ApprovalService<br/>(Module Phê duyệt)
    participant Handler as IDocumentApprovalHandler<br/>(vd. ContractApprovalHandler, AddendumApprovalHandler)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    Owner->>UI: 1. Mở chi tiết hồ sơ & nhấn "Gửi trình duyệt"
    UI-->>Owner: 2. Hiển thị hộp thoại xác nhận gửi duyệt
    Owner->>UI: 3. Xác nhận gửi duyệt
    UI->>Ctrl: POST /api/v1/contracts/{id}/submit<br/>(hoặc endpoint gửi duyệt của Loại hồ sơ)
    activate Ctrl

    Ctrl->>DB: Đọc Hồ sơ (Contract) & kiểm tra tồn tại
    alt Không tìm thấy Hồ sơ
        Ctrl-->>UI: 404 Not Found
    else Thiếu quyền gửi duyệt theo loại (Hợp đồng: Contract.Submit, Phụ lục: Amendment.Submit)
        Ctrl-->>UI: 403 Forbidden
    else Người dùng không phải Người phụ trách (CreatedBy != currentUser.Id)
        Ctrl-->>UI: 403 Forbidden (Chỉ Người phụ trách mới được gửi duyệt)
    else Hồ sơ đã bị Từ chối và không cho gửi lại (ADR 0004)
        Ctrl-->>UI: 409 Conflict (Hồ sơ đã bị Từ chối, không gửi duyệt lại được)
    else Trạng thái không hợp lệ (không phải Draft / RevisionRequested / PendingApproval)
        Ctrl-->>UI: 400 Bad Request
    else Phụ lục mà Hợp đồng gốc không còn Đã duyệt hoặc Hiệu lực (CTR-07, ADR 0014)
        Ctrl-->>UI: 409 Conflict (kèm parentStatus)
    else Kiểm tra điều kiện loại hồ sơ (vd. CTR-02: KH Active, ngày hợp lệ, có tệp/điều khoản)
        Ctrl->>Ctrl: ContractSubmissionValidator (Hợp đồng)<br/>hoặc AddendumSubmissionValidator (Phụ lục: UC-25 bước 5 + CTR-02)
        alt Không đạt điều kiện gửi duyệt (UC-03 A4)
            Ctrl-->>UI: 400 Bad Request (ValidationProblemDetails)
            UI-->>Owner: Liệt kê các điều kiện bắt buộc còn thiếu
        else Đạt điều kiện ở Controller → Gọi Engine phê duyệt dùng chung
            Ctrl->>Svc: SubmitAsync(documentType, documentId, currentUser.Id)
            activate Svc

            Svc->>DB: Tìm ApprovalInstance đang Running của Hồ sơ
            alt Đã có Lượt duyệt đang chạy
                alt SubmittedByUserId != currentUser.Id
                    Svc-->>Ctrl: ApprovalForbiddenException → 403 Forbidden
                else Cùng Người phụ trách gửi lại (Idempotent - PB-03)
                    Svc-->>Ctrl: Trả về Lượt duyệt hiện có → 200 OK
                end
            else Chưa có Lượt duyệt đang chạy
                Svc->>DB: Đọc RejectionBehavior của Loại hồ sơ (bị Từ chối mà Terminate → 409)
                Svc->>Handler: CanSubmitAsync(...)
                Svc->>DB: SELECT WorkflowDefinition (Include Steps)<br/>WHERE DocumentType = @Type AND IsActive = true
                alt Chưa có Quy trình phê duyệt kích hoạt hoặc chưa có bước (UC-03 A2)
                    Svc-->>Ctrl: ApprovalValidationException → 400 Bad Request
                    Ctrl-->>UI: Báo lỗi cấu hình quy trình
                else Có phiên bản Quy trình đang kích hoạt (PB-22)
                    rect rgb(240, 248, 255)
                        Note over Svc,DB: Transaction (ADR 0005, ADR 0006):<br/>Chốt Người duyệt Bước 1 + Tạo Lượt duyệt + Đổi trạng thái Hồ sơ + Nhật ký

                        Svc->>DB: BeginTransaction
                        Svc->>Svc: Khởi tạo ApprovalInstance (WorkflowDefinitionId = workflow.Id, Status = Running)<br/>+ các ApprovalInstanceStep (Bước 1 = InProgress, Bước sau = Pending)
                        Svc->>DB: LockForApprovalAsync (giữ ổn định quyền vai trò)
                        Svc->>DB: Truy vấn Users theo WorkflowStep[0] (RoleCode hoặc UserId)<br/>WHERE User.Id != SubmittedByUserId (ADR 0006: trừ người gửi)

                        alt Không còn Người duyệt hợp lệ ở Bước 1 (rỗng / bị khóa / thiếu quyền - UC-03 A5)
                            Svc->>DB: Rollback
                            Svc-->>Ctrl: ApprovalValidationException → 400 Bad Request
                            Ctrl-->>UI: Báo lỗi "Bước duyệt không còn Người duyệt hợp lệ"
                        else Có >= 1 Người duyệt hợp lệ
                            Svc->>Svc: Tạo danh sách ApprovalStepApprover cho Bước 1
                            Svc->>DB: INSERT approval_instances, approval_instance_steps, approval_step_approvers
                            alt Vi phạm unique index ux_approval_instances_running_document (Double submit đồng thời)
                                Svc->>DB: Rollback & đọc lại ApprovalInstance đang Running hiện có
                                Svc-->>Ctrl: Trả về Lượt duyệt hiện có → 200 OK
                            else Lưu Lượt duyệt thành công
                                Svc->>Handler: OnSubmittedAsync(documentId)
                                Handler->>DB: UPDATE trạng thái Hồ sơ = 'PendingApproval'
                                Svc->>DB: INSERT system_audit_logs (Action = 'SubmitApproval',<br/>StatusBefore = 'Draft', StatusAfter = 'PendingApproval')
                                Svc->>DB: SaveChanges & Commit
                                Svc-->>Ctrl: Trả về ApprovalInstance
                            end
                        end
                    end
                    Ctrl->>DB: LoadDetailAsync(id)
                    Ctrl-->>UI: 200 OK (Chi tiết Hồ sơ + trạng thái PendingApproval)
                    UI-->>Owner: Thông báo gửi duyệt thành công
                end
            end
            deactivate Svc
        end
    end
    deactivate Ctrl

    Note over Svc,DB: Ghi chú APR-07 (Outbox / Notification): Thiết kế dự kiến phát sự kiện qua bảng outbox_events<br/>để Background Worker gửi thông báo tới Người duyệt Bước 1 (hiện chưa triển khai worker, xem docs/deferred.md).
```
