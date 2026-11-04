# [UC-05] Kiểm tra hợp đồng (Sequence Diagram)

- **Actor**: Nhân viên Pháp chế
- **Mục tiêu**: Rà soát các điều khoản pháp lý của hợp đồng và quyết định: Đồng ý (Approve), Yêu cầu chỉnh sửa (RevisionRequested), hoặc Từ chối (Reject).
- **Ràng buộc chính**: APR-01 (đúng người được giao), APR-02 (chống race condition bằng Optimistic Locking), APR-03 (bắt buộc nhập nhận xét/lý do), APR-07 (Transactional Outbox Pattern).

```mermaid
sequenceDiagram
    autonumber
    actor Legal as Nhân viên Pháp chế
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Background Outbox Worker
    participant NS as Notification Service

    Legal->>UI: 1. Xem chi tiết điều khoản HĐ, file đính kèm, so sánh phiên bản cũ (nếu có)
    Legal->>UI: 2. Chọn hành động: [Đồng ý] / [Yêu cầu chỉnh sửa] / [Từ chối] & Nhập ý kiến

    alt Thao tác thiếu Nhận xét / Lý do bắt buộc (APR-03)
        UI-->>Legal: Cảnh báo form: Bắt buộc nhập nhận xét/góp ý/lý do
    else Form hợp lệ
        UI->>API: POST /api/v1/approvals/{instanceId}/steps/{stepId}/action<br/>{Action, Comments, RowVersion}
        activate API

        API->>DB: SELECT * FROM ApprovalSteps WHERE Id = @StepId FOR UPDATE
        DB-->>API: Trả về trạng thái bước và RowVersion hiện tại

        alt Xung đột dữ liệu / Đã được xử lý trước đó (Optimistic Lock / Race Condition - APR-02)
            API-->>UI: 409 Conflict ("Bước này đã được xử lý hoặc bạn không còn được phân công")
            UI-->>Legal: Thông báo bước đã hoàn tất, tự động refresh danh sách
        else Kiểm tra hợp lệ (Đúng người phụ trách, Bước đang Pending)
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction xử lý theo từng loại hành động

                alt Hành động = "Đồng ý" (Approve)
                    API->>DB: UPDATE ApprovalSteps SET Status='Completed', Comments=@Comments WHERE Id=@StepId
                    alt Pháp chế là bước trung gian (Chưa phải bước cuối)
                        API->>DB: UPDATE ApprovalInstances SET CurrentStep = CurrentStep + 1
                        API->>DB: UPDATE ApprovalSteps SET Status='Pending' WHERE StepOrder = NextStep
                        API->>DB: INSERT INTO OutboxEvents (EventType='StepCompleted_NotifyNextApprover', ...)
                    else Pháp chế là bước cuối (theo cấu hình đặc thù)
                        API->>DB: UPDATE ApprovalInstances SET Status='Approved'
                        API->>DB: UPDATE Contracts SET Status='Approved' (APR-05)
                        API->>DB: INSERT INTO OutboxEvents (EventType='ContractApproved', ...)
                    end
                else Hành động = "Yêu cầu chỉnh sửa" (RevisionRequested)
                    API->>DB: UPDATE ApprovalSteps SET Status='RevisionRequested', Comments=@Comments WHERE Id=@StepId
                    API->>DB: UPDATE ApprovalInstances SET Status='Rejected_Closed'
                    API->>DB: UPDATE Contracts SET Status='RevisionRequested'
                    API->>DB: INSERT INTO OutboxEvents (EventType='RevisionRequested_NotifyOwner', Payload=Comments, ...)
                else Hành động = "Từ chối" (Reject)
                    API->>DB: UPDATE ApprovalSteps SET Status='Rejected', Comments=@Comments WHERE Id=@StepId
                    API->>DB: UPDATE ApprovalInstances SET Status='Rejected_Closed'
                    API->>DB: UPDATE Contracts SET Status='Rejected' (CTR-04, APR-04)
                    API->>DB: INSERT INTO OutboxEvents (EventType='ContractRejected_NotifyOwner', Payload=Comments, ...)
                end

                API->>DB: INSERT INTO AuditLogs (UserId, Action=@Action, Comments=@Comments, ...)
                DB-->>API: Giao dịch thành công (Commit)
            end

            API-->>UI: 200 OK (Cập nhật kết quả thành công)
            deactivate API
            UI-->>Legal: 7. Hiển thị thông báo xử lý thành công, quay về màn hình chờ xử lý

            par Đẩy thông báo qua Outbox Worker (APR-07)
                Worker->>DB: Quét OutboxEvents mới
                DB-->>Worker: Trả về sự kiện cần gửi
                Worker->>NS: Gửi thông báo tới NVKD / Người duyệt tiếp theo
                Worker->>DB: Đánh dấu OutboxEvents = 'Processed'
            end
        end
    end
```
