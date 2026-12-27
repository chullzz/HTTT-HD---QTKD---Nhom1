# [UC-27] Kiểm tra phụ lục hợp đồng (Sequence Diagram)

- **Actor**: Nhân viên Pháp chế (hoặc Người duyệt ở Bước duyệt trung gian)
- **Quan hệ**: Kế thừa màn hình từ [UC-04](uc-04-view-pending-documents.md) (Xem hồ sơ chờ xử lý).
- **Mục tiêu**: Mở Phụ lục từ danh sách chờ duyệt, đối chiếu song song nội dung thay đổi của Phụ lục với Hợp đồng gốc (kèm các Phụ lục đã có Hiệu lực) và ra quyết định: **Đồng ý** (`Approve`), **Yêu cầu sửa** (`RequestRevision`), hoặc **Từ chối** (`Reject`).
- **Ràng buộc chính**:
  - **PB-29 & ADR 0014**: Hiển thị song song Hợp đồng gốc (`ParentContractId`, kèm các Phụ lục đã Hiệu lực) và Phụ lục, đánh dấu thay đổi theo `ChangeTypes` (Đơn giá, Thời hạn, Điều khoản thanh toán, Bổ sung dịch vụ).
  - **ADR 0003**: Trạng thái "Đang rà soát" trong đặc tả UC-27 tương ứng trạng thái **Chờ duyệt** (`PendingApproval`).
  - **APR-01 & ADR 0006**: Chỉ Người dùng nằm trong `ApprovalStepApprover` đã chốt của bước `InProgress` hiện tại (không bao gồm người đã Gửi duyệt) mới được xử lý.
  - **APR-02 & PB-12 (Duyệt đồng thời)**: Hai yêu cầu xử lý gửi cùng lúc hoặc bước đã có người xử lý trước → chỉ ghi nhận lần đầu, yêu cầu sau nhận `409 Conflict` ("Bước duyệt này đã được xử lý." hoặc "Lượt duyệt đã kết thúc.").
  - **APR-03 (PB-29)**: `RequestRevision` và `Reject` bắt buộc nhập lý do (tối đa 1000 ký tự); `Approve` không bắt buộc nhận xét.
  - **ADR 0004, ADR 0005 & ADR 0014**: `Approve` ở bước trung gian chuyển sang bước tiếp theo (Ban Giám đốc) và chốt `ApprovalStepApprover` của bước đó (trừ người gửi); nếu Pháp chế là bước cuối, Phụ lục chuyển `Approved` (APR-05). `RequestRevision` chuyển Phụ lục sang `RevisionRequested` (sửa ở UC-26, gửi lại UC-03 để chạy Lượt duyệt mới từ bước đầu). `Reject` kết thúc Phụ lục ở `Rejected` (APR-04). Trong mọi nhánh, **Hợp đồng gốc không đổi** (ADR 0014). Mọi thay đổi ở Lượt duyệt, Phụ lục, `SystemAuditLog` và `OutboxEvent` nằm trong cùng transaction.
  - **APR-07**: Lỗi Notification Service không làm hỏng kết quả duyệt đã lưu; sự kiện giữ trong `outbox_events` để gửi lại.
- **Đặc tả & Thiết kế**: [UC-27 trong docs/suc/suc17-32.md](../suc/suc17-32.md), PB-29, [ADR 0003](../adr/0003-gop-submitted-va-under-review.md), [ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), [ApprovalsController.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalsController.cs), [ApprovalService.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalService.cs), [ApprovalQueryService.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalQueryService.cs).
- **Triển khai**: Loại hồ sơ và Quy trình phê duyệt Phụ lục seed ở TASK-52. TASK-58.1 thêm `AddendumApprovalHandler` (đổi trạng thái Phụ lục theo quyết định, Hợp đồng gốc giữ nguyên) và `AddendumApprovalDocumentReader` (Phụ lục hiện trong Hồ sơ chờ xử lý). TASK-60 bật quyết định trên giao diện cho Loại hồ sơ Phụ lục (áp cho mọi bước, kể cả Ban Giám đốc) và thêm trường `comparison` vào chi tiết duyệt (`GET /api/v1/approvals/{id}`): 4 dòng Thời hạn, Điều khoản thanh toán, Đơn giá / Dịch vụ, Ngày hiệu lực, cờ `isChanged` theo `ChangeTypes`, kèm các Phụ lục đã Hiệu lực của Hợp đồng gốc. Đơn giá và Bổ sung dịch vụ so điều khoản dịch vụ (`ServiceTerms`) của hai bên, không đọc dòng giá Bảng giá (ADR 0014). Hợp đồng và Bảng giá trả `comparison = null`. Test: `SubmitAddendumTests`.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Legal as Nhân viên Pháp chế<br/>(Người duyệt bước hiện tại)
    participant UI as Giao diện Web (Frontend)
    participant Ctrl as ApprovalsController
    participant Svc as ApprovalService
    participant Handler as IDocumentApprovalHandler<br/>(Loại hồ sơ Phụ lục hợp đồng)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Outbox as Outbox / Notification Service
    end

    Legal->>UI: 1. Mở Phụ lục từ danh sách chờ duyệt (UC-04)
    UI->>Ctrl: GET /api/v1/approvals/{instanceId}
    Ctrl->>DB: Đọc Lượt duyệt + Reader Phụ lục: Phụ lục, Hợp đồng gốc (ParentContractId),<br/>các Phụ lục đã Hiệu lực, Tệp đính kèm, lịch sử các bước
    DB-->>Ctrl: Dữ liệu Phụ lục, Hợp đồng gốc và tiến độ Lượt duyệt
    Ctrl-->>UI: 200 OK (fields + comparison: dòng so sánh song song có isChanged theo ChangeTypes,<br/>Phụ lục đã Hiệu lực, tệp đính kèm, người đang xử lý, bước đã xong / còn lại)
    UI-->>Legal: 2. Hiển thị song song Hợp đồng gốc và Phụ lục<br/>(đánh dấu Đơn giá, Thời hạn, Thanh toán, Bổ sung dịch vụ)

    Legal->>UI: 3-4. Đối chiếu nội dung, chọn Đồng ý / Yêu cầu sửa / Từ chối<br/>& nhập nhận xét/lý do → Xác nhận
    UI->>Ctrl: POST /api/v1/approvals/{instanceId}/decision<br/>{Decision, Reason}
    activate Ctrl

    Note over Ctrl: Kiểm tra quyền Approval.View & Approval.Review<br/>Decision phải là Approve, RequestRevision hoặc Reject

    Ctrl->>Svc: ApproveAsync / RequestRevisionAsync / RejectAsync<br/>(instanceId, currentUser.Id, reason)
    activate Svc

    alt Yêu cầu sửa hoặc Từ chối nhưng thiếu lý do, hoặc dài > 1000 ký tự (APR-03, A4.3)
        Svc-->>Ctrl: ApprovalValidationException → 400 Bad Request
        Ctrl-->>UI: Yêu cầu nhập lý do hợp lệ (PB-29)
    else Dữ liệu đầu vào hợp lệ
        rect rgb(240, 248, 255)
            Note over Svc,DB: Transaction (ADR 0005, ADR 0006, PB-12):<br/>Kiểm tra người duyệt đã chốt + Xử lý bước + Chốt bước kế tiếp + Cập nhật Phụ lục + Nhật ký & Outbox

            Svc->>DB: BeginTransaction
            Svc->>DB: SELECT ApprovalInstance (Include Steps.Approvers, WorkflowDefinition.Steps)<br/>WHERE Id = @InstanceId
            DB-->>Svc: Trả về Lượt duyệt và danh sách Người duyệt đã chốt

            alt Không tìm thấy Lượt duyệt
                Svc->>DB: Rollback
                Svc-->>Ctrl: ApprovalNotFoundException → 404 Not Found
            else Lượt duyệt đã kết thúc (Status != Running) hoặc không có bước InProgress (APR-02)
                Svc->>DB: Rollback
                Svc-->>Ctrl: ApprovalConflictException → 409 Conflict ("Lượt duyệt đã kết thúc.")
                UI-->>Legal: Thông báo trạng thái hiện tại, làm mới danh sách chờ
            else currentUser.Id không nằm trong currentStep.Approvers (ADR 0006)
                alt Đã từng là Người duyệt của bước đã Completed (A5.1, A5.2 - PB-12)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalConflictException → 409 Conflict ("Bước duyệt này đã được xử lý.")
                    UI-->>Legal: Thông báo bước đã xử lý, tải lại danh sách chờ
                else Không có thẩm quyền ở bước hiện tại (A5.1, APR-01)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalForbiddenException → 403 Forbidden
                end
            else Hợp lệ (currentUser.Id thuộc currentStep.Approvers & bước đang InProgress)
                Svc->>Svc: 5-6. Cập nhật currentStep: Status = Completed,<br/>CompletedByUserId = currentUser.Id, Action, Reason, CompletedAtUtc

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
                            Svc->>DB: INSERT outbox_events (thông báo cho Người duyệt bước tiếp theo)
                            Svc->>DB: SaveChanges
                        end
                    else Pháp chế là bước cuối (APR-05)
                        Svc->>Svc: instance.Status = Approved, CompletedAtUtc = now
                        Svc->>DB: SaveChanges
                        Svc->>Handler: OnApprovedAsync(documentId)
                        Handler->>DB: UPDATE Contract (Phụ lục) SET Status = 'Approved', Version = Version + 1<br/>(Hợp đồng gốc không đổi - ADR 0014)
                        Svc->>DB: INSERT outbox_events (thông báo "Phụ lục đã duyệt" cho Người phụ trách)
                    end
                else Decision = RequestRevision (A4.1, ADR 0004)
                    Svc->>Svc: instance.Status = RevisionRequested, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnRevisionRequestedAsync(documentId)
                    Handler->>DB: UPDATE Contract (Phụ lục) SET Status = 'RevisionRequested', Version = Version + 1<br/>(Hợp đồng gốc giữ nguyên)
                    Svc->>DB: INSERT outbox_events (thông báo Người phụ trách kèm góp ý để sửa UC-26, gửi lại UC-03 chạy từ đầu)
                else Decision = Reject (A4.2, APR-04, ADR 0014)
                    Svc->>Svc: instance.Status = Rejected, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnRejectedAsync(documentId)
                    Handler->>DB: UPDATE Contract (Phụ lục) SET Status = 'Rejected', Version = Version + 1<br/>(Hợp đồng gốc giữ nguyên trạng thái và hiệu lực)
                    Svc->>DB: INSERT outbox_events (thông báo Người phụ trách kèm lý do)
                end

                Svc->>DB: INSERT system_audit_logs (Action = Approve/RequestRevision/Reject,<br/>EntityType, EntityId, StatusBefore, StatusAfter, Note)
                Svc->>DB: SaveChanges & Commit
                Svc-->>Ctrl: Thành công
                Ctrl-->>UI: 204 No Content
                UI-->>Legal: 7. Thông báo xử lý thành công & cập nhật danh sách chờ
            end
        end
    end
    deactivate Svc
    deactivate Ctrl

    par Gửi thông báo bất đồng bộ qua Outbox (A6.1, APR-07)
        Outbox->>DB: Đọc outbox_events chưa xử lý & gửi thông báo
        alt Notification Service tạm thời lỗi
            Outbox->>DB: Giữ sự kiện trong outbox_events để thử lại (kết quả duyệt vẫn giữ nguyên)
        else Gửi thành công
            Outbox->>DB: Đánh dấu sự kiện Outbox đã xử lý
        end
    end
```

## Ghi chú đối chiếu đặc tả

- **Trạng thái "Đang rà soát" trong UC-27**: theo [ADR 0003](../adr/0003-gop-submitted-va-under-review.md) và `CONTEXT.md`, hệ thống dùng chung một trạng thái **Chờ duyệt** (`PendingApproval`). Tiến độ bước Pháp chế nằm ở `ApprovalInstance`.
- **Nhận xét khi Đồng ý (UC-27 A4.3)**: đặc tả A4.3 ghi bắt buộc nhập nhận xét cả khi Đồng ý; theo `CONTEXT.md` và `ApprovalService.cs` hiện tại (APR-03), chỉ **Yêu cầu sửa** và **Từ chối** bắt buộc lý do (tối đa 1000 ký tự), **Đồng ý** không bắt buộc nhận xét.
- **Thuật ngữ trạng thái theo `CONTEXT.md`**: "Yêu cầu chỉnh sửa" là **Yêu cầu sửa** (`RevisionRequested`), "Đã phê duyệt" là **Đã duyệt** (`Approved`), "Có hiệu lực" là **Hiệu lực** (`Active`).
- **Outbox / Notification**: bảng `outbox_events` đã có trong schema nhưng background worker gửi thông báo chưa triển khai (`docs/deferred.md`); nhánh `par` với `Outbox / Notification Service` thể hiện thiết kế theo APR-07.
