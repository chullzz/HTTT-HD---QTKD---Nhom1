# [UC-41] Phê duyệt bảng thanh toán (Sequence Diagram)

- **Actor**: Thành viên Ban Giám đốc (Người duyệt đã chốt của bước hiện tại trong Quy trình phê duyệt Loại hồ sơ "Bảng thanh toán")
- **Quan hệ**: Kế thừa màn hình từ [UC-04](uc-04-view-pending-documents.md) (Xem hồ sơ chờ xử lý). Bảng thanh toán vào Chờ duyệt qua [UC-03](uc-03-submit-document.md) sau khi Khách hàng đồng ý đối soát (UC-40). Áp dụng cho cả Bảng thanh toán gốc và Hồ sơ điều chỉnh / hủy bảng thanh toán ([UC-43](uc-43-create-payment-sheet-adjustment.md)).
- **Mục tiêu**: Ban Giám đốc xem chi tiết Bảng thanh toán, tệp đính kèm và ý kiến của người duyệt trước, rồi quyết định qua **module Phê duyệt dùng chung** ([ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md)): **Đồng ý** (`Approve`), **Yêu cầu sửa** (`RequestRevision`) hoặc **Từ chối** (`Reject`).
- **Ràng buộc chính**:
  - **ADR 0005 (Engine dùng chung)**: Đi qua cùng `ApprovalsController` / `ApprovalService` như [UC-06](uc-06-approve-contract.md) và [UC-28](uc-28-approve-addendum.md); Loại hồ sơ `PaymentSheet` (tiền tố `TT`) cắm vào qua `IDocumentApprovalHandler` và `IApprovalDocumentReader`.
  - **APR-01 & ADR 0006**: Chỉ người nằm trong `ApprovalStepApprover` đã chốt của bước `InProgress` hiện tại (và không phải người đã Gửi duyệt) mới được quyết định; sai người thì `403 Forbidden` (UC-41 A6a).
  - **APR-02 & PB-12 (Duyệt đồng thời)**: Hai thành viên Ban Giám đốc cùng bấm thì chỉ yêu cầu đầu tiên được ghi nhận; yêu cầu sau nhận `409 Conflict` ("Lượt duyệt đã kết thúc." hoặc "Bước duyệt này đã được xử lý.") (UC-41 A6b).
  - **APR-03**: `RequestRevision` và `Reject` bắt buộc nhập lý do (tối đa 1000 ký tự), thiếu thì `400 Bad Request` (UC-41 A5c); `Approve` không bắt buộc nhận xét.
  - **APR-05 & PAY-06**: `Approve` ở bước cuối chuyển Bảng thanh toán sang **Đã duyệt** (`Approved`); chỉ từ trạng thái này Nhân viên Kế toán mới được gửi ký điện tử ([UC-16](uc-16-send-for-electronic-signing.md)).
  - **APR-04, ADR 0004 & ADR 0016**: `RequestRevision` chuyển Bảng thanh toán về **Yêu cầu sửa** (`RevisionRequested`), Kế toán sửa (UC-39) và gửi lại chạy từ bước 1. `Reject` kết thúc Bảng thanh toán ở **Từ chối** (`Rejected`) theo cấu hình `RejectionBehavior = Terminate` của Loại hồ sơ.
  - **Một transaction (ADR 0005)**: Mọi thay đổi ở Lượt duyệt, Bảng thanh toán, `system_audit_logs` và `outbox_events` nằm trong cùng transaction.
  - **Hồ sơ điều chỉnh / hủy (PAY-05)**: Khi duyệt bảng có `IsAdjustment = true`, Bảng thanh toán gốc **chưa đổi**; bảng gốc chỉ chuyển Hết hiệu lực (`Expired`) khi bảng điều chỉnh / hủy tới Ký hoàn tất (xem [UC-43](uc-43-create-payment-sheet-adjustment.md)).
  - **APR-07**: Lỗi Notification Service không làm hỏng kết quả phê duyệt đã lưu; sự kiện nằm trong `outbox_events` để gửi lại.
- **Đặc tả & Thiết kế**: [UC-41 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-43, APR-01 đến APR-05, PAY-06, [ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), [ADR 0016](../adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md), [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), [ApprovalsController.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalsController.cs), [ApprovalService.cs](../../backend/src/Qtkd.Api/Approvals/ApprovalService.cs), [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs).
- **Triển khai**: TASK-91 (#286). Gửi duyệt qua `POST /api/v1/payment-sheets/{id}/submit` (chỉ người lập, chỉ từ `CustomerAgreed`); [PaymentSheetApprovalHandler.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetApprovalHandler.cs) đổi trạng thái, [PaymentSheetApprovalDocumentReader.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetApprovalDocumentReader.cs) đọc nội dung. Kết quả duyệt được ghi thẳng vào `notifications` của người lập bảng trong cùng transaction, thay cho sự kiện Outbox trong sơ đồ vì chưa có worker thông báo phê duyệt (`docs/deferred.md`, mục Bảng thanh toán). Chưa có `AdjustmentKind` (UC-43). Quy trình một bước Ban Giám đốc có sẵn từ migration ở mọi môi trường; Quản trị hệ thống đổi được qua UC-13.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor BOD as Thành viên Ban Giám đốc<br/>(Người duyệt bước hiện tại)
    participant UI as Giao diện Web (Frontend)
    participant Ctrl as ApprovalsController
    participant Svc as ApprovalService
    participant Handler as IDocumentApprovalHandler<br/>(Loại hồ sơ Bảng thanh toán)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Outbox as Outbox / Notification Service
    end

    BOD->>UI: 1. Mở danh sách hồ sơ chờ xử lý (UC-04) và chọn Bảng thanh toán
    alt Không có hồ sơ chờ xử lý (A1)
        UI-->>BOD: Hiển thị "Không có hồ sơ chờ xử lý"
    else Có Bảng thanh toán chờ duyệt
        UI->>Ctrl: GET /api/v1/approvals/{instanceId}
        Ctrl->>DB: Đọc Lượt duyệt + Reader Bảng thanh toán: Hợp đồng, Kỳ sản lượng, Dòng thanh toán,<br/>tổng tiền, tệp đính kèm, kết quả và lịch sử đối soát Kỳ sản lượng, lịch sử các bước
        opt Bảng có IsAdjustment = true (Hồ sơ điều chỉnh / hủy - UC-43)
            Ctrl->>DB: Đọc Bảng thanh toán gốc (OriginalPaymentSheetId), AdjustmentKind, lý do
        end
        DB-->>Ctrl: Chi tiết Bảng thanh toán và lịch sử Lượt duyệt
        Ctrl-->>UI: 200 OK
        UI-->>BOD: 2-3. Hiển thị chi tiết bảng, tệp đính kèm, ý kiến người duyệt trước<br/>(bảng điều chỉnh: số cũ / số mới so với bảng gốc)
    end

    BOD->>UI: 4-5. Chọn Duyệt (Approve) / Yêu cầu sửa (RequestRevision) / Từ chối (Reject)<br/>& nhập nhận xét / lý do → Xác nhận
    UI->>Ctrl: POST /api/v1/approvals/{instanceId}/decision<br/>{Decision, Reason}
    activate Ctrl
    Note over Ctrl: Kiểm tra quyền Approval.View & Approval.Review<br/>Đi qua cùng Engine dùng chung như UC-06, UC-28 (ADR 0005)
    Ctrl->>Svc: ApproveAsync / RequestRevisionAsync / RejectAsync<br/>(instanceId, currentUser.Id, reason)
    activate Svc

    alt Yêu cầu sửa hoặc Từ chối nhưng thiếu lý do, hoặc dài > 1000 ký tự (A5c, APR-03)
        Svc-->>Ctrl: ApprovalValidationException
        Ctrl-->>UI: 400 Bad Request
        UI-->>BOD: Yêu cầu nhập lý do hợp lệ, quay lại bước 5
    else Dữ liệu đầu vào hợp lệ
        rect rgb(240, 248, 255)
            Note over Svc,DB: Transaction (ADR 0005, ADR 0006, PB-12):<br/>Kiểm tra người duyệt đã chốt + Đóng bước + Cập nhật Bảng thanh toán + Nhật ký & Outbox
            Svc->>DB: BeginTransaction
            Svc->>DB: 6. SELECT ApprovalInstance (Include Steps.Approvers, WorkflowDefinition.Steps)<br/>WHERE Id = @InstanceId FOR UPDATE
            DB-->>Svc: Lượt duyệt và danh sách Người duyệt đã chốt

            alt Lượt duyệt đã kết thúc (Status != Running) - người khác vừa xử lý (A6b, APR-02, PB-12)
                Svc->>DB: Rollback
                Svc-->>Ctrl: ApprovalConflictException
                Ctrl-->>UI: 409 Conflict ("Lượt duyệt đã kết thúc.")
                UI-->>BOD: Thông báo hồ sơ đã được xử lý & làm mới danh sách
            else currentUser.Id không thuộc currentStep.Approvers (ADR 0006)
                alt Đã là Người duyệt của bước đã Completed (A6b, APR-02)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalConflictException
                    Ctrl-->>UI: 409 Conflict ("Bước duyệt này đã được xử lý.")
                else Không được giao ở bước hiện tại (A6a, APR-01)
                    Svc->>DB: Rollback
                    Svc-->>Ctrl: ApprovalForbiddenException
                    Ctrl-->>UI: 403 Forbidden
                end
            else Hợp lệ (thuộc currentStep.Approvers & bước đang InProgress)
                Svc->>Svc: Cập nhật currentStep: Status = Completed,<br/>CompletedByUserId, Action, Reason, CompletedAtUtc

                alt Decision = Approve
                    Svc->>Svc: Tìm nextStep Pending có OrderNo nhỏ nhất
                    alt Không còn bước Pending - bước cuối (APR-05)
                        Svc->>Svc: instance.Status = Approved, CompletedAtUtc = now
                        Svc->>DB: SaveChanges
                        Svc->>Handler: OnApprovedAsync(documentId)
                        Handler->>DB: UPDATE payment_sheets SET Status = 'Approved', Version = Version + 1<br/>WHERE Status = 'PendingApproval'
                        Note over Handler,DB: Bảng điều chỉnh / hủy: Bảng thanh toán gốc chưa đổi (PAY-05)
                        Svc->>DB: 7. INSERT outbox_events (báo Nhân viên Kế toán:<br/>bảng Đã duyệt, đủ điều kiện gửi ký UC-16 - PAY-06)
                    else Còn bước tiếp theo theo cấu hình quy trình
                        Svc->>Svc: nextStep.Status = InProgress
                        Svc->>DB: Chốt ApprovalStepApprover cho nextStep, trừ người gửi (ADR 0006)
                        Svc->>DB: INSERT outbox_events (báo Người duyệt bước tiếp theo, bảng vẫn Chờ duyệt)
                        Svc->>DB: SaveChanges
                    end
                else Decision = RequestRevision (A5a, ADR 0004)
                    Svc->>Svc: instance.Status = RevisionRequested, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnRevisionRequestedAsync(documentId)
                    Handler->>DB: UPDATE payment_sheets SET Status = 'RevisionRequested', Version = Version + 1
                    Svc->>DB: INSERT outbox_events (báo Kế toán kèm lý do:<br/>sửa UC-39, đối soát lại UC-40, gửi lại UC-03 chạy từ đầu)
                else Decision = Reject (A5b, APR-04, ADR 0016 Terminate)
                    Svc->>Svc: instance.Status = Rejected, CompletedAtUtc = now
                    Svc->>DB: SaveChanges
                    Svc->>Handler: OnRejectedAsync(documentId)
                    Handler->>DB: UPDATE payment_sheets SET Status = 'Rejected', Version = Version + 1<br/>(kết thúc, bảng gốc của bảng điều chỉnh / hủy giữ nguyên)
                    Svc->>DB: INSERT outbox_events (báo Kế toán kèm lý do)
                end

                Svc->>DB: INSERT system_audit_logs (Action = Approve / RequestRevision / Reject,<br/>EntityType = 'PaymentSheet', EntityId, StatusBefore = 'PendingApproval', StatusAfter, Note = Reason)
                Svc->>DB: SaveChanges & Commit
                Svc-->>Ctrl: Thành công
                Ctrl-->>UI: 204 No Content
                UI-->>BOD: Thông báo thành công & cập nhật danh sách chờ
            end
        end
    end
    deactivate Svc
    deactivate Ctrl

    par Đẩy thông báo bất đồng bộ qua Outbox (APR-07)
        Outbox->>DB: Đọc outbox_events chưa xử lý & gửi thông báo
        alt Notification Service tạm thời lỗi
            Outbox->>DB: Giữ sự kiện để thử lại (kết quả duyệt vẫn giữ nguyên)
        else Gửi thành công
            Outbox->>DB: Đánh dấu sự kiện đã xử lý
        end
    end

    Note over BOD,Outbox: Sau Đã duyệt: Kế toán gửi ký UC-16 → Đang ký (Signing) → Ký hoàn tất (SigningComplete) qua UC-17.<br/>Ký thất bại hoặc bị hủy thì bảng về Yêu cầu sửa (sơ đồ 5.3, PAY-07).
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ trạng thái theo `CONTEXT.md`**: "Chờ duyệt" là `PendingApproval`, "Đã duyệt" là `Approved`, "Yêu cầu sửa" là `RevisionRequested`, "trạng thái từ chối theo cấu hình quy trình" (hậu điều kiện UC-41) là **Từ chối** (`Rejected`) theo cấu hình Từ chối `Terminate` của Loại hồ sơ Bảng thanh toán (ADR 0016).
- **Đối chiếu sơ đồ trạng thái 5.3 của đề bài**: `PendingApproval → Approved | RevisionRequested | Rejected` khớp nhánh Đồng ý / Yêu cầu sửa / Từ chối ở trên.
- **Quyền**: dùng quyền của module Phê duyệt (`Approval.View`, `Approval.Review`) như UC-06, UC-28; quyền theo vai trò chưa đủ, phải thuộc người duyệt đã chốt của bước (APR-01).
- **Outbox / Notification**: worker gửi thông báo đang hoãn (`docs/deferred.md`, mục Phê duyệt); nhánh `par` thể hiện thiết kế theo APR-07.
