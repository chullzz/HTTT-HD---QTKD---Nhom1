# [UC-05] Kiểm tra hợp đồng (Sequence Diagram)

- **Actor**: Nhân viên Pháp chế (hoặc Người duyệt ở Bước duyệt trung gian)
- **Mục tiêu**: Rà soát hồ sơ ở Bước duyệt hiện tại và quyết định: **Đồng ý** (`Approve`), **Yêu cầu sửa** (`RequestRevision`), hoặc **Từ chối** (`Reject`). Khi Đồng ý ở bước trung gian, hệ thống chuyển sang bước kế tiếp và **chốt danh sách Người duyệt của bước kế tiếp (trừ người đã Gửi duyệt)** theo [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md).
- **Ràng buộc chính**:
  - **APR-01 & ADR 0006**: Chỉ Người dùng nằm trong danh sách `ApprovalStepApprover` đã chốt của bước `InProgress` hiện tại mới được xử lý (không chỉ kiểm tra Vai trò; người đã Gửi duyệt không bao giờ nằm trong danh sách này).
  - **APR-02 & PB-12 (Duyệt đồng thời)**: Hai Người duyệt cùng xử lý một bước tại một thời điểm thì chỉ ghi nhận người đầu tiên; người thứ hai nhận `409 Conflict` ("Bước duyệt này đã được xử lý.").
  - **APR-03**: `RequestRevision` và `Reject` bắt buộc nhập lý do (tối đa 1000 ký tự); `Approve` không bắt buộc nhận xét.
  - **ADR 0004 & ADR 0005**: `Approve` ở bước cuối chuyển Hồ sơ sang `Approved` (APR-05); `RequestRevision` trả Hồ sơ về `RevisionRequested` (gửi lại chạy Lượt duyệt mới từ bước 1); `Reject` kết thúc Hợp đồng ở `Rejected` (CTR-04, APR-04). Mọi thay đổi ở Lượt duyệt, Hồ sơ và `SystemAuditLog` nằm **trong cùng transaction**.
- **Đặc tả & Thiết kế**: [UC-05 trong docs/suc/suc01-16.md](../suc/suc01-16.md), [ApprovalsController.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalsController.cs), [ApprovalService.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalService.cs).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Legal as Nhân viên Pháp chế<br/>(Người duyệt bước hiện tại)
    participant UI as Giao diện Web (Frontend)
    participant Ctrl as ApprovalsController
    participant Svc as ApprovalService
    participant Handler as IDocumentApprovalHandler<br/>(vd. ContractApprovalHandler)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    Legal->>UI: 1. Mở chi tiết hồ sơ từ danh sách chờ duyệt (UC-04)
    UI->>Ctrl: GET /api/v1/approvals/{instanceId}
    Ctrl-->>UI: 200 OK (Nội dung, tệp đính kèm, tiến độ, ý kiến các bước trước)
    UI-->>Legal: 2. Hiển thị chi tiết hồ sơ

    Legal->>UI: 3-4. Chọn quyết định (Approve / RequestRevision / Reject)<br/>& nhập nhận xét/lý do → Xác nhận
    UI->>Ctrl: POST /api/v1/approvals/{instanceId}/decision<br/>{Decision, Reason}
    activate Ctrl

    Note over Ctrl: Kiểm tra quyền ApprovalView & ApprovalReview<br/>Decision phải là Approve, RequestRevision hoặc Reject

    Ctrl->>Svc: ApproveAsync / RequestRevisionAsync / RejectAsync<br/>(instanceId, currentUser.Id, reason)
    activate Svc

    alt Yêu cầu sửa hoặc Từ chối nhưng thiếu lý do, hoặc dài > 1000 ký tự (APR-03)
        Svc-->>Ctrl: ApprovalValidationException → 400 Bad Request
        Ctrl-->>UI: Yêu cầu nhập lý do hợp lệ
    else Dữ liệu đầu vào hợp lệ
        rect rgb(240, 248, 255)
            Note over Svc,DB: Transaction (ADR 0005, ADR 0006, PB-12):<br/>Kiểm tra người duyệt đã chốt + Xử lý bước + Chốt bước kế tiếp + Cập nhật Hồ sơ + Nhật ký

            Svc->>DB: BeginTransaction
            Svc->>DB: SELECT ApprovalInstance (Include Steps.Approvers, WorkflowDefinition.Steps)<br/>WHERE Id = @InstanceId (đảm bảo tuần tự hóa khi duyệt đồng thời - PB-12)
            DB-->>Svc: Trả về Lượt duyệt và danh sách Người duyệt đã chốt

            alt Không tìm thấy Lượt duyệt
                Svc->>DB: Rollback
                Svc-->>Ctrl: ApprovalNotFoundException → 404 Not Found
            else Lượt duyệt đã kết thúc (Status != Running) hoặc không có bước InProgress (APR-02)
                Svc->>DB: Rollback
                Svc-->>Ctrl: ApprovalConflictException → 409 Conflict ("Lượt duyệt đã kết thúc.")
            else currentUser.Id không nằm trong currentStep.Approvers (ADR 0006)
                alt currentUser.Id có trong Approvers của một bước đã Completed (người duyệt đến sau - PB-12)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalConflictException → 409 Conflict ("Bước duyệt này đã được xử lý.")
                else Không có thẩm quyền ở bước hiện tại (APR-01)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalForbiddenException → 403 Forbidden
                end
            else Hợp lệ (currentUser.Id thuộc currentStep.Approvers & bước đang InProgress)
                Svc->>Svc: Cập nhật currentStep: Status = Completed,<br/>CompletedByUserId = currentUser.Id, Action, Reason, CompletedAtUtc

                alt Decision = Approve
                    Svc->>Svc: Tìm nextStep có Status = Pending theo OrderNo nhỏ nhất
                    alt Còn bước tiếp theo (ví dụ chuyển sang Ban Giám đốc)
                        Svc->>Svc: nextStep.Status = InProgress
                        Svc->>DB: LockForApprovalAsync & truy vấn Users theo WorkflowStep tiếp theo<br/>WHERE User.Id != SubmittedByUserId (ADR 0006: trừ người gửi)
                        alt Bước tiếp theo không còn Người duyệt hợp lệ
                            Svc->>DB: Rollback
                            Svc-->>Ctrl: ApprovalValidationException → 400 Bad Request
                        else Có >= 1 Người duyệt hợp lệ
                            Svc->>Svc: Tạo danh sách ApprovalStepApprover cho nextStep
                            Svc->>DB: SaveChanges (lưu bước hoàn thành & danh sách người duyệt bước mới)
                        end
                    else Không còn bước tiếp theo (Bước hiện tại là bước cuối - APR-05)
                        Svc->>Svc: instance.Status = Approved, CompletedAtUtc = now
                        Svc->>DB: SaveChanges
                        Svc->>Handler: OnApprovedAsync(documentId)
                        Handler->>DB: UPDATE Contract SET Status = 'Approved'
                    end
                else Decision = RequestRevision (ADR 0004)
                    Svc->>Svc: instance.Status = RevisionRequested, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnRevisionRequestedAsync(documentId)
                    Handler->>DB: UPDATE Contract SET Status = 'RevisionRequested'
                else Decision = Reject (CTR-04, APR-04)
                    Svc->>Svc: instance.Status = Rejected, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnRejectedAsync(documentId)
                    Handler->>DB: UPDATE Contract SET Status = 'Rejected'
                end

                Svc->>DB: INSERT system_audit_logs (Action = Approve/RequestRevision/Reject,<br/>StatusBefore, StatusAfter, Note)
                Svc->>DB: SaveChanges & Commit
                Svc-->>Ctrl: Thành công
                Ctrl-->>UI: 204 No Content
                UI-->>Legal: 7. Thông báo xử lý thành công & cập nhật danh sách chờ
            end
        end
    end
    deactivate Svc
    deactivate Ctrl

    Note over Svc,DB: Ghi chú APR-07 (Outbox / Notification): Thiết kế dự kiến phát sự kiện qua outbox_events<br/>cho Người duyệt bước tiếp theo hoặc Người phụ trách (hiện chưa triển khai worker, xem docs/deferred.md).
```
