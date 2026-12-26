# [UC-06] Phê duyệt hợp đồng (Sequence Diagram)

- **Actor**: Ban Giám đốc (Người duyệt ở bước cuối của quy trình phê duyệt Hợp đồng)
- **Mục tiêu**: Thực hiện quyết định phê duyệt ở bước cuối: **Đồng ý** (`Approve` — hoàn thành Lượt duyệt, chuyển Hợp đồng sang `Approved`, sẵn sàng cho gửi ký điện tử UC-16), **Yêu cầu sửa** (`RequestRevision`), hoặc **Từ chối** (`Reject`).
- **Ràng buộc chính**:
  - **APR-01 & ADR 0006**: Chỉ thành viên Ban Giám đốc nằm trong `ApprovalStepApprover` đã chốt khi Lượt duyệt vào bước này (và không phải người đã Gửi duyệt) mới được xử lý.
  - **APR-02 & PB-12 (Duyệt đồng thời)**: Nếu hai thành viên Ban Giám đốc cùng bấm duyệt đồng thời, chỉ yêu cầu đầu tiên được ghi nhận; yêu cầu thứ hai nhận `409 Conflict` ("Lượt duyệt đã kết thúc." hoặc "Bước duyệt này đã được xử lý.").
  - **CTR-03, APR-05 & ADR 0005**: Hợp đồng chuyển `Approved` trong cùng transaction với việc đóng `ApprovalInstance` và ghi `SystemAuditLog`.
  - **CTR-05**: Hợp đồng `Approved` chỉ chuyển `Active` khi đến ngày hiệu lực. Tác vụ nền `ContractLifecycleJob` chạy lúc khởi động rồi mỗi giờ, không chờ ký điện tử, lưu từng Hợp đồng và ghi `ActivateContract` với người thực hiện để trống ([ADR 0013](../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), TASK-103).
- **Đặc tả & Thiết kế**: [UC-06 trong docs/suc/suc01-16.md](../suc/suc01-16.md), [ApprovalsController.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalsController.cs), [ApprovalService.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalService.cs).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor BOD as Thành viên Ban Giám đốc
    participant UI as Giao diện Web (Frontend)
    participant Ctrl as ApprovalsController
    participant Svc as ApprovalService
    participant Handler as ContractApprovalHandler
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    BOD->>UI: 1. Mở chi tiết HĐ từ danh sách chờ duyệt (UC-04), xem nội dung & ý kiến Pháp chế
    UI->>Ctrl: GET /api/v1/approvals/{instanceId}
    Ctrl-->>UI: 200 OK (Chi tiết hợp đồng, tệp đính kèm, lịch sử các bước)

    BOD->>UI: 2. Chọn "Đồng ý" (Approve) / "Yêu cầu sửa" (RequestRevision) / "Từ chối" (Reject)<br/>& nhập nhận xét/lý do → Xác nhận
    UI->>Ctrl: POST /api/v1/approvals/{instanceId}/decision<br/>{Decision, Reason}
    activate Ctrl

    Ctrl->>Svc: ApproveAsync / RequestRevisionAsync / RejectAsync<br/>(instanceId, currentUser.Id, reason)
    activate Svc

    alt Yêu cầu sửa hoặc Từ chối nhưng thiếu lý do, hoặc dài > 1000 ký tự (APR-03)
        Svc-->>Ctrl: ApprovalValidationException → 400 Bad Request
        Ctrl-->>UI: Yêu cầu nhập lý do hợp lệ
    else Dữ liệu đầu vào hợp lệ
        rect rgb(240, 248, 255)
            Note over Svc,DB: Transaction (ADR 0005, ADR 0006, PB-12):<br/>Kiểm tra người duyệt đã chốt + Đóng lượt duyệt + Đổi trạng thái Hợp đồng + Nhật ký

            Svc->>DB: BeginTransaction
            Svc->>DB: SELECT ApprovalInstance (Include Steps.Approvers, WorkflowDefinition.Steps)<br/>WHERE Id = @InstanceId (đảm bảo tuần tự hóa khi duyệt đồng thời - PB-12)
            DB-->>Svc: Trả về Lượt duyệt và danh sách Người duyệt đã chốt

            alt Lượt duyệt đã kết thúc (Status != Running) — ví dụ thành viên BGĐ khác vừa duyệt xong (PB-12)
                Svc->>DB: Rollback
                Svc-->>Ctrl: ApprovalConflictException → 409 Conflict ("Lượt duyệt đã kết thúc.")
                UI-->>BOD: Thông báo xung đột, làm mới danh sách chờ
            else currentUser.Id không nằm trong currentStep.Approvers (ADR 0006)
                alt Đã từng là Người duyệt của bước đã Completed (PB-12)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalConflictException → 409 Conflict ("Bước duyệt này đã được xử lý.")
                else Không có thẩm quyền ở bước hiện tại (APR-01)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalForbiddenException → 403 Forbidden
                end
            else Hợp lệ (currentUser.Id thuộc currentStep.Approvers & bước đang InProgress)
                Svc->>Svc: Cập nhật currentStep: Status = Completed,<br/>CompletedByUserId = currentUser.Id, Action, Reason, CompletedAtUtc

                alt Decision = Approve (Không còn bước Pending → Bước cuối - APR-05)
                    Svc->>Svc: instance.Status = Approved, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnApprovedAsync(documentId)
                    Handler->>DB: UPDATE Contract SET Status = 'Approved' (CTR-03)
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

                Svc->>DB: INSERT system_audit_logs (Action = Approve/RequestRevision/Reject,<br/>StatusBefore = 'Running', StatusAfter, Note)
                Svc->>DB: SaveChanges & Commit
                Svc-->>Ctrl: Thành công
                Ctrl-->>UI: 204 No Content
                UI-->>BOD: 7. Thông báo xử lý thành công & cập nhật danh sách chờ
            end
        end
    end
    deactivate Svc
    deactivate Ctrl

    Note over Svc,DB: Ghi chú APR-07 (Outbox / Notification & E-Sign): Dự kiến phát sự kiện qua outbox_events<br/>để thông báo NVKD và chuẩn bị ký điện tử (UC-16) (hiện chưa triển khai worker, xem docs/deferred.md).
    Note over Handler,DB: Ghi chú CTR-05 (Approved → Active): ContractLifecycleJob<br/>chạy lúc khởi động rồi mỗi giờ, chuyển Hợp đồng<br/>Approved sang Active khi tới ngày hiệu lực,<br/>không chờ ký điện tử (ADR 0013, TASK-103).
```
