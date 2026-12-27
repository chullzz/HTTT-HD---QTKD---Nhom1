# [UC-32] Phê duyệt bảng giá (Sequence Diagram)

- **Actor**: Ban Giám đốc (`Director` / `BoardOfDirectors`)
- **Quan hệ**: Kế thừa màn hình từ [UC-04](uc-04-view-pending-documents.md) (Xem hồ sơ chờ xử lý).
- **Mục tiêu**: Ban Giám đốc xem xét nội dung bảng giá, so sánh biến động đơn giá của phiên bản mới so với phiên bản hiện hành, và đưa ra quyết định: Phê duyệt (`Approved`), Yêu cầu chỉnh sửa (`RevisionRequested`) hoặc Từ chối (`Rejected`) (PB-34).
- **Ràng buộc nghiệp vụ & kỹ thuật chính**:
  - **Phân quyền & Kiểm soát xử lý (APR-01, APR-02)**: Người duyệt phải là người được phân công xử lý ở bước hiện tại. Sử dụng `RowVersion` (Optimistic Locking) để xử lý tranh chấp khi có nhiều thành viên Ban Giám đốc cùng truy cập một hồ sơ.
  - **Quy tắc quyết định**:
    - **Phê duyệt (`Approved`)**: Bước duyệt hoàn thành, lượt duyệt đóng (`Completed`), bảng giá chuyển sang trạng thái Đã phê duyệt (`Approved`). Không bắt buộc nhập nhận xét (theo quy định chung tại `docs/deferred.md`).
    - **Yêu cầu chỉnh sửa (`RevisionRequested`)**: Bắt buộc nhập nhận xét/góp ý (`APR-03`). Bảng giá chuyển sang trạng thái `RevisionRequested`, trả về cho Người phụ trách (NVKD) để chỉnh sửa qua [UC-30](uc-30-edit-pricelist.md) và trình duyệt lại.
    - **Từ chối (`Rejected`)**: Bắt buộc nhập lý do (`APR-03`). Bảng giá chuyển sang trạng thái `Rejected` (`APR-04`). Bảng giá đang áp dụng hiện hành không bị ảnh hưởng (PB-34). Bảng giá bị từ chối có thể được sửa đổi và trình duyệt lại (`PRC-06`).
  - **Kiểm tra trùng lặp hiệu lực (`PRC-03`)**: Trước khi hoàn tất phê duyệt, kiểm tra lại Hợp đồng bắt buộc và kỳ Bảng giá nằm trong Hợp đồng (ADR 0012), đồng thời đảm bảo không có bảng giá nào khác vừa được phê duyệt trong cùng khoảng thời gian và phạm vi.
  - **Cơ chế kích hoạt & Thay thế phiên bản cũ (`PRC-04`, `PB-33`, `PB-34`)**:
    - Khi đến ngày hiệu lực (`EffectiveStartDate <= CURRENT_DATE`), tác vụ tự động hằng ngày (`Cron Daily Job`) kích hoạt bảng giá từ `Approved` sang Đang áp dụng (`Active`).
    - Nếu bảng giá là phiên bản mới (`ParentPriceListId != null`): Khi phiên bản mới chuyển sang `Active`, hệ thống tự động chuyển phiên bản cũ sang Bị thay thế (`Superseded`).
    - Các bảng thanh toán đã lập trước đó hoàn toàn không bị ảnh hưởng, giữ nguyên đơn giá cũ (`PAY-03`).
  - **Thông báo bất đồng bộ (`APR-07`)**: Sử dụng Transactional Outbox Pattern để gửi thông báo kết quả phê duyệt cho Nhân viên Kinh doanh phụ trách.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor BOD as Ban Giám đốc
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Cron as Cron Daily Job
    participant Worker as Background Outbox Worker
    participant NS as Notification Service
    end

    BOD->>UI: 1. Mở chi tiết Bảng giá từ danh sách chờ xử lý (UC-04)
    UI->>API: GET /api/v1/approvals/pricelists/{instanceId}
    
    API->>DB: Đọc thông tin Bảng giá, danh sách dòng giá, so sánh giá cũ/mới (nếu có Version con) và lịch sử duyệt
    DB-->>API: Dữ liệu chi tiết bảng giá, bản so sánh Diff và lịch sử duyệt
    API-->>UI: 200 OK (Chi tiết Bảng giá, Bảng so sánh đơn giá cũ/mới, RowVersion của bước duyệt)
    UI-->>BOD: 2. Hiển thị thông tin Bảng giá, bảng đối chiếu biến động đơn giá và các nút hành động (Phê duyệt / Yêu cầu sửa / Từ chối)

    BOD->>UI: 3. Chọn quyết định (Phê duyệt / Yêu cầu sửa / Từ chối) & nhập ý kiến/lý do
    
    alt Quyết định là "Yêu cầu sửa" hoặc "Từ chối" nhưng để trống lý do (Vi phạm APR-03)
        UI-->>BOD: Bắt buộc nhập nhận xét / lý do trước khi xác nhận
    else Dữ liệu hợp lệ tại client
        UI->>API: POST /api/v1/approvals/{instanceId}/steps/{stepId}/decision<br/>{Decision, Comments, RowVersion}
        activate API

        API->>DB: Kiểm tra quyền BGĐ và đối soát RowVersion của Bước duyệt (Optimistic Lock Check)
        DB-->>API: Trạng thái bước hiện tại

        alt Bước đã được xử lý bởi thành viên khác hoặc đã hoàn thành (Race Condition - APR-02)
            API-->>UI: 409 Conflict ("Hồ sơ đã được xử lý bởi người khác hoặc trạng thái đã thay đổi")
            UI-->>BOD: Thông báo xung đột, tự động làm mới danh sách hồ sơ chờ
        else Kiểm tra trùng lặp hiệu lực lần cuối trước khi duyệt (PRC-03)
            API->>DB: Kiểm tra có bảng giá khác vừa được duyệt trùng thời gian hiệu lực không
            DB-->>API: Kết quả kiểm tra thời gian hiệu lực

            alt Phát hiện bảng giá khác vừa được duyệt gây trùng lặp hiệu lực (Vi phạm PRC-03)
                API-->>UI: 409 Conflict ("Trùng thời gian hiệu lực với bảng giá vừa được duyệt", mã bảng giá trùng)
                UI-->>BOD: Cảnh báo trùng lặp hiệu lực, đề xuất BGĐ chọn Yêu cầu chỉnh sửa để NVKD cập nhật lại ngày
            else Hợp lệ toàn bộ để thực thi quyết định
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: Cập nhật Bước duyệt + Đóng lượt duyệt + Cập nhật Bảng giá + Ghi Outbox & Audit Log
                    
                    alt Quyết định = "Phê duyệt" (Approved)
                        API->>DB: UPDATE ApprovalSteps SET Status='Approved', Comments=@Comments WHERE Id=@StepId
                        API->>DB: UPDATE ApprovalInstances SET Status='Completed' (Đóng lượt duyệt)
                        API->>DB: UPDATE PriceLists SET Status='Approved' WHERE Id=@PriceListId (PB-34)
                        API->>DB: INSERT INTO OutboxEvents (EventType='PriceList_Approved', TargetId=@PriceListId, OwnerId=@OwnerId)
                    else Quyết định = "Yêu cầu chỉnh sửa" (RevisionRequested)
                        API->>DB: UPDATE ApprovalSteps SET Status='RevisionRequested', Comments=@Comments WHERE Id=@StepId
                        API->>DB: UPDATE ApprovalInstances SET Status='Closed'
                        API->>DB: UPDATE PriceLists SET Status='RevisionRequested' WHERE Id=@PriceListId
                        API->>DB: INSERT INTO OutboxEvents (EventType='PriceList_RevisionRequested', TargetId=@PriceListId, OwnerId=@OwnerId)
                    else Quyết định = "Từ chối" (Rejected)
                        API->>DB: UPDATE ApprovalSteps SET Status='Rejected', Comments=@Comments WHERE Id=@StepId
                        API->>DB: UPDATE ApprovalInstances SET Status='Closed'
                        API->>DB: UPDATE PriceLists SET Status='Rejected' WHERE Id=@PriceListId (PRC-06, Bảng giá gốc giữ nguyên hiệu lực)
                        API->>DB: INSERT INTO OutboxEvents (EventType='PriceList_Rejected', TargetId=@PriceListId, OwnerId=@OwnerId)
                    end

                    API->>DB: INSERT INTO AuditLogs (UserId, Action=@Decision, DocumentType='PriceList', DocumentId=@PriceListId, Comments=@Comments, ...)
                    DB-->>API: Giao dịch thành công (Commit)
                end

                API-->>UI: 200 OK (Xử lý quyết định phê duyệt thành công)
                deactivate API
                UI-->>BOD: 4. Thông báo thao tác thành công, đóng hồ sơ và làm mới danh sách chờ xử lý

                par Đẩy thông báo bất đồng bộ qua Outbox (APR-07)
                    Worker->>DB: Đọc OutboxEvents chưa xử lý
                    Worker->>NS: Gửi thông báo kết quả phê duyệt bảng giá cho NVKD phụ trách
                    Worker->>DB: Đánh dấu sự kiện Outbox đã gửi thành công
                end
            end
        end
    end

    %% Luồng tác vụ nền tự động kích hoạt hiệu lực và thay thế phiên bản cũ
    Note over Cron,DB: Tác vụ tự động kích hoạt hiệu lực Bảng giá & Thay thế phiên bản cũ (PRC-04, PB-33)
    Cron->>DB: Quét định kỳ hằng ngày (00:00):<br/>SELECT * FROM PriceLists WHERE Status = 'Approved' AND EffectiveStartDate <= CURRENT_DATE
    alt Tìm thấy Bảng giá đã duyệt đủ điều kiện kích hoạt hiệu lực
        rect rgb(240, 248, 255)
            Note over Cron,DB: Transaction: Kích hoạt Bảng giá mới + Chuyển phiên bản cũ sang Superseded
            Cron->>DB: UPDATE PriceLists SET Status = 'Active' WHERE Id = @NewPriceListId
            opt Bảng giá có phiên bản gốc (ParentPriceListId IS NOT NULL)
                Cron->>DB: UPDATE PriceLists SET Status = 'Superseded' WHERE Id = @ParentPriceListId (Bản cũ ngừng áp dụng)
                Cron->>DB: INSERT INTO AuditLogs (Action='SupersedeOldPriceList', DocumentId=@ParentPriceListId, ReplacedBy=@NewPriceListId, ...)
            end
            Cron->>DB: INSERT INTO AuditLogs (Action='AutoActivatePriceList', DocumentId=@NewPriceListId, System='Scheduler', ...)
            DB-->>Cron: Giao dịch thành công (Commit)
        end
    end
```
