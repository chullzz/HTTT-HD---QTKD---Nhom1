# [UC-28] Phê duyệt phụ lục hợp đồng (Sequence Diagram)

- **Actor**: Thành viên Ban Giám đốc (hoặc Người duyệt bước cuối của Quy trình phê duyệt Phụ lục)
- **Quan hệ**: Kế thừa màn hình từ [UC-04](uc-04-view-pending-documents.md) (Xem hồ sơ chờ xử lý).
- **Mục tiêu**: Ban Giám đốc xem xét nội dung Phụ lục, phần thay đổi so với Hợp đồng gốc và nhận xét của các bước trước (Pháp chế), sau đó thực hiện quyết định qua **module Phê duyệt dùng chung** ([ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md)): **Đồng ý** (`Approve` — hoàn thành Lượt duyệt, chuyển Phụ lục sang `Approved`), **Yêu cầu sửa** (`RequestRevision`), hoặc **Từ chối** (`Reject` — Hợp đồng gốc giữ nguyên trạng thái và hiệu lực).
- **Ràng buộc chính**:
  - **ADR 0005 (Engine dùng chung)**: Đi qua cùng `ApprovalsController` / `ApprovalService` như [UC-06](uc-06-approve-contract.md), cắm Loại hồ sơ "Phụ lục hợp đồng" qua `IDocumentApprovalHandler` và `IApprovalDocumentReader`.
  - **APR-01 & ADR 0006**: Chỉ thành viên Ban Giám đốc nằm trong `ApprovalStepApprover` đã chốt của bước `InProgress` hiện tại (và không phải người đã Gửi duyệt) mới được quyết định.
  - **APR-02 & PB-12 (Duyệt đồng thời)**: Hai thành viên Ban Giám đốc cùng bấm duyệt đồng thời thì chỉ yêu cầu đầu tiên được ghi nhận; yêu cầu thứ hai nhận `409 Conflict` ("Lượt duyệt đã kết thúc." hoặc "Bước duyệt này đã được xử lý.").
  - **APR-03 (PB-30)**: `RequestRevision` và `Reject` bắt buộc nhập lý do (tối đa 1000 ký tự); `Approve` không bắt buộc nhận xét.
  - **APR-04, APR-05 & ADR 0014 (PB-30)**: `Approve` ở bước cuối chuyển Phụ lục sang `Approved` (Hợp đồng gốc chưa đổi); `Reject` kết thúc Phụ lục ở `Rejected`, Hợp đồng gốc giữ nguyên trạng thái và hiệu lực. Mọi thay đổi ở Lượt duyệt, Phụ lục, `SystemAuditLog` và `OutboxEvent` nằm **trong cùng transaction**.
  - **ADR 0013 & ADR 0014**: Hợp đồng gốc chỉ nhận thời hạn (`ExpiryDate`) và điều khoản thanh toán (`PaymentTerms`) khi Phụ lục chuyển **Hiệu lực** (`Active`) theo ngày qua `ContractLifecycleJob` trong cùng transaction, ghi nhật ký `ApplyAddendum` (TASK-61). Nếu Phụ lục có loại thay đổi Đơn giá hoặc Bổ sung dịch vụ, phát sự kiện Outbox nhắc NVKD tạo phiên bản Bảng giá mới gắn Phụ lục ([UC-31](uc-31-create-pricelist-version.md) A1); Bảng giá hiện hành vẫn áp dụng đến khi phiên bản mới có hiệu lực.
  - **APR-07**: Lỗi Notification Service / E-Sign Service không làm hỏng kết quả phê duyệt đã lưu; sự kiện nằm trong `outbox_events` để gửi lại.
- **Đặc tả & Thiết kế**: [UC-28 trong docs/suc/suc17-32.md](../suc/suc17-32.md), PB-30, [uc-06-approve-contract.md](uc-06-approve-contract.md), [uc-16-send-for-electronic-signing.md](uc-16-send-for-electronic-signing.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), [ADR 0013](../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md), [ApprovalsController.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalsController.cs), [ApprovalService.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalService.cs).
- **Triển khai**: Đã triển khai ở TASK-52, TASK-56, TASK-58.1, TASK-60 và TASK-61: `ApprovalsController`, `ApprovalService`, `AddendumApprovalHandler` (kiểm tra Hợp đồng gốc còn Đã duyệt/Hiệu lực và phát `OutboxEvent`), `AddendumApprovalDocumentReader`, `ContractLifecycle` (áp Thời hạn và Điều khoản thanh toán vào Hợp đồng gốc khi Phụ lục Hiệu lực, ghi nhật ký `ApplyAddendum`), `ApprovalDetailPage` và `ReasonModal`. Kiểm thử tự động: `ApproveAddendumTests`, `ContractLifecycleTests`.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor BOD as Thành viên Ban Giám đốc<br/>(Người duyệt bước hiện tại)
    participant UI as Giao diện Web (Frontend)
    participant Ctrl as ApprovalsController
    participant Svc as ApprovalService
    participant Handler as IDocumentApprovalHandler<br/>(Loại hồ sơ Phụ lục hợp đồng)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Outbox as Outbox / Notification Service
    end

    BOD->>UI: 1. Mở Phụ lục từ danh sách chờ duyệt (UC-04)
    UI->>Ctrl: GET /api/v1/approvals/{instanceId}
    Ctrl->>DB: Đọc Lượt duyệt + Reader Phụ lục: nội dung Phụ lục, Hợp đồng gốc,<br/>tệp đính kèm, nhận xét Pháp chế & lịch sử các bước
    DB-->>Ctrl: Chi tiết Phụ lục, phần thay đổi và lịch sử Lượt duyệt
    Ctrl-->>UI: 200 OK (Nội dung Phụ lục, so sánh với Hợp đồng gốc, nhận xét bước trước, tiến độ)
    UI-->>BOD: 2. Hiển thị phần thay đổi so với Hợp đồng gốc + nhận xét Pháp chế

    BOD->>UI: 3. Chọn Phê duyệt (Approve) / Yêu cầu sửa (RequestRevision) / Từ chối (Reject)<br/>& nhập nhận xét/lý do → Xác nhận
    UI->>Ctrl: POST /api/v1/approvals/{instanceId}/decision<br/>{Decision, Reason}
    activate Ctrl

    Note over Ctrl: Kiểm tra quyền Approval.View & Approval.Review<br/>Đi qua cùng Engine dùng chung như UC-06 (ADR 0005)

    Ctrl->>Svc: ApproveAsync / RequestRevisionAsync / RejectAsync<br/>(instanceId, currentUser.Id, reason)
    activate Svc

    alt Yêu cầu sửa hoặc Từ chối nhưng thiếu lý do, hoặc dài > 1000 ký tự (APR-03, PB-30)
        Svc-->>Ctrl: ApprovalValidationException → 400 Bad Request
        Ctrl-->>UI: Yêu cầu nhập lý do hợp lệ
    else Dữ liệu đầu vào hợp lệ
        rect rgb(240, 248, 255)
            Note over Svc,DB: Transaction (ADR 0005, ADR 0006, PB-12):<br/>Kiểm tra người duyệt đã chốt + Đóng lượt duyệt + Cập nhật Phụ lục + Nhật ký & Outbox

            Svc->>DB: BeginTransaction
            Svc->>DB: SELECT ApprovalInstance (Include Steps.Approvers, WorkflowDefinition.Steps)<br/>WHERE Id = @InstanceId
            DB-->>Svc: Trả về Lượt duyệt và danh sách Người duyệt đã chốt

            alt Lượt duyệt đã kết thúc (Status != Running) — thành viên BGĐ khác vừa duyệt xong (A4.2, PB-12)
                Svc->>DB: Rollback
                Svc-->>Ctrl: ApprovalConflictException → 409 Conflict ("Lượt duyệt đã kết thúc.")
                UI-->>BOD: Thông báo xung đột, hiển thị trạng thái hiện tại & làm mới danh sách
            else currentUser.Id không nằm trong currentStep.Approvers (ADR 0006)
                alt Đã từng là Người duyệt của bước đã Completed (A4.2, PB-12)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalConflictException → 409 Conflict ("Bước duyệt này đã được xử lý.")
                else Không có thẩm quyền ở bước hiện tại (APR-01)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalForbiddenException → 403 Forbidden
                end
            else Hợp lệ (currentUser.Id thuộc currentStep.Approvers & bước đang InProgress)
                Svc->>Svc: 4. Cập nhật currentStep: Status = Completed,<br/>CompletedByUserId = currentUser.Id, Action, Reason, CompletedAtUtc

                alt Decision = Approve
                    Svc->>Svc: Tìm nextStep có Status = Pending theo OrderNo nhỏ nhất
                    alt Không còn bước Pending (Bước cuối - APR-05)
                        Svc->>Svc: 5. instance.Status = Approved, CompletedAtUtc = now
                        Svc->>DB: SaveChanges
                        Svc->>Handler: OnApprovedAsync(documentId)
                        Handler->>DB: SELECT 1 FROM contracts WHERE id = parentContractId FOR SHARE
                        alt Hợp đồng gốc không còn Approved/Active
                            Handler-->>Svc: ApprovalConflictException
                            Svc->>DB: Rollback
                            Svc-->>Ctrl: 409 Conflict ("Hợp đồng gốc không còn ở trạng thái Đã duyệt hoặc Hiệu lực...")
                            UI-->>BOD: Thông báo xung đột, hướng dẫn chọn Từ chối
                        else Phụ lục đổi Thời hạn nhưng ExpiryDate <= parent.ExpiryDate
                            Handler-->>Svc: ApprovalConflictException
                            Svc->>DB: Rollback
                            Svc-->>Ctrl: 409 Conflict ("Ngày kết thúc mới của phụ lục không còn sau ngày kết thúc hiện tại của hợp đồng gốc...")
                            UI-->>BOD: Thông báo xung đột, hướng dẫn chọn Yêu cầu sửa hoặc Từ chối
                        else Hợp lệ
                            Handler->>DB: UPDATE Contract (Phụ lục) SET Status = 'Approved', Version = Version + 1<br/>(PB-30, Hợp đồng gốc chưa đổi - ADR 0014)
                            Handler->>DB: 6. INSERT outbox_events (AddendumApproved cho NVKD)
                            opt Phụ lục có ChangeTypes gồm Đơn giá hoặc Bổ sung dịch vụ (UC-28 hậu điều kiện)
                                Handler->>DB: INSERT outbox_events (AddendumPriceListUpdateRequired nhắc NVKD tạo phiên bản Bảng giá mới theo UC-31 A1.<br/>Bảng giá hiện hành vẫn áp dụng đến khi bản mới có hiệu lực)
                            end
                        end
                        Note over Handler,Outbox: Bước duyệt cuối tạo điều kiện gửi ký (APR-05, ADR 0015):<br/>Người phụ trách chủ động gửi ký điện tử qua UC-16 (không tự động tạo Phiên ký)
                    else Còn bước tiếp theo theo cấu hình quy trình (A4.1)
                        Svc->>Svc: nextStep.Status = InProgress
                        Svc->>DB: LockForApprovalAsync & chốt ApprovalStepApprover cho nextStep (ADR 0006)
                        Svc->>DB: INSERT outbox_events (thông báo Người duyệt bước tiếp theo, Phụ lục vẫn Chờ duyệt)
                        Svc->>DB: SaveChanges
                    end
                else Decision = RequestRevision (A3.1, ADR 0004)
                    Svc->>Svc: instance.Status = RevisionRequested, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnRevisionRequestedAsync(documentId)
                    Handler->>DB: UPDATE Contract (Phụ lục) SET Status = 'RevisionRequested', Version = Version + 1
                    Handler->>DB: INSERT outbox_events (AddendumRevisionRequested kèm góp ý để sửa UC-26, gửi lại UC-03 chạy từ đầu)
                else Decision = Reject (A3.2, APR-04, ADR 0014)
                    Svc->>Svc: instance.Status = Rejected, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnRejectedAsync(documentId)
                    Handler->>DB: UPDATE Contract (Phụ lục) SET Status = 'Rejected', Version = Version + 1<br/>(PB-30: Hợp đồng gốc giữ nguyên trạng thái và hiệu lực)
                    Handler->>DB: INSERT outbox_events (AddendumRejected kèm lý do)
                end

                Svc->>DB: 6. INSERT system_audit_logs (Action = Approve/RequestRevision/Reject,<br/>EntityType, EntityId, StatusBefore = 'Running', StatusAfter, Note)
                Svc->>DB: SaveChanges & Commit
                Svc-->>Ctrl: Thành công
                Ctrl-->>UI: 204 No Content
                UI-->>BOD: 7. Thông báo phê duyệt thành công & cập nhật danh sách chờ
            end
        end
    end
    deactivate Svc
    deactivate Ctrl

    par Đẩy thông báo bất đồng bộ qua Outbox (A6, APR-07)
        Outbox->>DB: Đọc outbox_events chưa xử lý & gửi thông báo
        alt Notification Service tạm thời lỗi
            Outbox->>DB: Giữ sự kiện trong outbox_events để thử lại (kết quả duyệt vẫn giữ nguyên)
        else Gửi thành công
            Outbox->>DB: Đánh dấu sự kiện Outbox đã xử lý
        end
    end

    Note over Handler,DB: Sau duyệt (ADR 0013, ADR 0014, TASK-61): Hợp đồng gốc chỉ nhận Thời hạn và Điều khoản thanh toán mới<br/>khi Phụ lục chuyển Hiệu lực theo ngày qua ContractLifecycleJob, kèm nhật ký ApplyAddendum trong cùng transaction.
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ trạng thái theo `CONTEXT.md`**: "Đã phê duyệt" là **Đã duyệt** (`Approved`), "Yêu cầu chỉnh sửa" là **Yêu cầu sửa** (`RevisionRequested`), "Có hiệu lực" là **Hiệu lực** (`Active`).
- **Kết nối sang ký điện tử (UC-28 bước 6, APR-05)**: theo [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md) và [sequence UC-16](uc-16-send-for-electronic-signing.md), bước duyệt cuối chuyển Phụ lục sang `Approved` để tạo điều kiện gửi ký và thông báo cho Người phụ trách; Người phụ trách chủ động xác nhận gửi ký qua UC-16, hệ thống không tự động tạo Phiên ký (module ký điện tử đã triển khai trên `main` ở TASK-66, TASK-67 và TASK-68).
- **Outbox / Notification**: bảng `outbox_events` đã có trong schema; background worker gửi lại và xử lý thông báo đang triển khai ở TASK-64 (chưa merge lên `main`). Nhánh `par` với `Outbox / Notification Service` thể hiện thiết kế theo APR-07.
