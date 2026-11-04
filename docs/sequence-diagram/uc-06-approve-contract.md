# [UC-06] Phê duyệt hợp đồng (Sequence Diagram)

- **Actor**: Ban Giám đốc
- **Mục tiêu**: Phê duyệt hợp đồng ở bước cuối quy trình duyệt nội bộ; chuyển hợp đồng sang trạng thái Đã phê duyệt (`Approved`), kích hoạt sự kiện chờ ký điện tử (UC-16). Đồng thời hỗ trợ tác vụ hằng ngày tự động chuyển sang trạng thái Hiệu lực (`Active`) khi tới ngày hiệu lực (CTR-05).
- **Ràng buộc chính**: CTR-03 (chuyển sang Approved), CTR-05 (tác vụ tự động kích hoạt), APR-01, APR-02, APR-03, APR-05, APR-07.

```mermaid
sequenceDiagram
    autonumber
    actor BOD as Ban Giám đốc
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Cron as Cron Daily Job
    participant Worker as Background Outbox Worker
    participant NS as Notification Service

    BOD->>UI: 1. Mở chi tiết HĐ, xem nội dung, file đính kèm & nhận xét của NVKD, Pháp chế
    BOD->>UI: 2. Chọn "Phê duyệt" (hoặc "Yêu cầu sửa" / "Từ chối") & nhập nhận xét
    
    alt Thiếu nhận xét / lý do
        UI-->>BOD: Yêu cầu nhập nhận xét trước khi xác nhận
    else Đã nhập đầy đủ
        UI->>API: POST /api/v1/approvals/{instanceId}/steps/{stepId}/decision<br/>{Decision, Comments, RowVersion}
        activate API

        API->>DB: Kiểm tra quyền BGĐ & Khóa dòng (Optimistic Check)
        DB-->>API: Trạng thái bước hợp lệ

        alt Race condition: Bước đã được xử lý bởi thành viên BGĐ khác (APR-02)
            API-->>UI: 409 Conflict ("Hồ sơ đã được xử lý bởi người khác")
            UI-->>BOD: Thông báo xung đột, cập nhật trạng thái mới nhất
        else Hợp lệ
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction hoàn tất phê duyệt cấp cao
                
                alt Quyết định = "Phê duyệt" (Approved)
                    API->>DB: UPDATE ApprovalSteps SET Status='Approved', Comments=@Comments WHERE Id=@StepId
                    API->>DB: UPDATE ApprovalInstances SET Status='Completed' (Đóng lượt duyệt)
                    API->>DB: UPDATE Contracts SET Status='Approved' (CTR-03, APR-05)
                    API->>DB: INSERT INTO OutboxEvents (EventType='ContractApproved_ReadyForEsign', ...)
                else Quyết định = "Yêu cầu chỉnh sửa"
                    API->>DB: UPDATE Contracts SET Status='RevisionRequested'
                    API->>DB: UPDATE ApprovalInstances SET Status='Closed'
                    API->>DB: INSERT INTO OutboxEvents (EventType='RevisionRequested_NotifyOwner', ...)
                else Quyết định = "Từ chối"
                    API->>DB: UPDATE Contracts SET Status='Rejected'
                    API->>DB: UPDATE ApprovalInstances SET Status='Closed'
                    API->>DB: INSERT INTO OutboxEvents (EventType='ContractRejected_NotifyOwner', ...)
                end

                API->>DB: INSERT INTO AuditLogs (UserId, Action=@Decision, Comments=@Comments, ...)
                DB-->>API: Giao dịch thành công (Commit)
            end

            API-->>UI: 200 OK (Phê duyệt thành công)
            deactivate API
            UI-->>BOD: Thông báo thao tác thành công, làm mới danh sách chờ

            par Đẩy thông báo bất đồng bộ
                Worker->>DB: Lấy OutboxEvents
                Worker->>NS: Gửi thông báo cho NVKD (sẵn sàng chuyển sang UC-16 Ký điện tử)
                Worker->>DB: Đánh dấu hoàn tất Outbox
            end
        end
    end

    Note over Cron,DB: Tác vụ tự động kích hoạt hiệu lực hợp đồng (CTR-05)
    Cron->>DB: Quét định kỳ hằng ngày (00:00):<br/>SELECT Id FROM Contracts WHERE Status = 'Approved' AND EffectiveDate <= CURRENT_DATE
    alt Tìm thấy hợp đồng đủ điều kiện đến ngày hiệu lực
        Cron->>DB: UPDATE Contracts SET Status = 'Active' WHERE Id = @ContractId
        Cron->>DB: INSERT INTO AuditLogs (Action='AutoActivateContract', System='Scheduler', ...)
    end
```
