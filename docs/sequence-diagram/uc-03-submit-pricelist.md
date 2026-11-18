# [UC-03] Gửi hồ sơ trình duyệt áp dụng cho Bảng giá (Sequence Diagram)

- **Actor**: Người phụ trách bảng giá (`Owner` - Nhân viên Kinh doanh)
- **Mục tiêu**: Khởi tạo Lượt duyệt (`ApprovalInstance`) mới cho Bảng giá, kiểm tra các điều kiện gửi duyệt đặc thù của Bảng giá (`PRC-01`, `PRC-02`, `PRC-03`), chuyển trạng thái Bảng giá sang Chờ duyệt (`PendingApproval`), khóa chỉnh sửa và chốt danh sách Người duyệt Bước 1 giao cho **Ban Giám đốc** (tuân thủ ADR 0005, ADR 0006, APR-01).
- **Ràng buộc nghiệp vụ & kỹ thuật chính**:
  - Tiền điều kiện trạng thái: Bảng giá phải ở trạng thái "Nháp" (`Draft`) hoặc "Yêu cầu sửa" (`RevisionRequested`). Bảng giá bị "Từ chối" (`Rejected`) phải được chỉnh sửa về "Nháp" trước khi gửi lại (PRC-06, ADR 0004).
  - Chặn gửi trùng (Double submit): Áp dụng `Idempotency-Key` và Ràng buộc duy nhất có điều kiện trong DB: mỗi Hồ sơ chỉ có tối đa một Lượt duyệt đang chạy (`Status = 'InProgress'`). Nếu gửi trùng khi đã có lượt duyệt đang chạy, API trả về thành công với lượt duyệt hiện có (ADR 0005, PB-03).
  - Kiểm tra điều kiện gửi duyệt Bảng giá:
    - `PRC-01`: Bắt buộc có phạm vi áp dụng rõ ràng và đối tượng áp dụng đang hợp lệ.
    - `PRC-02`: Ngày bắt đầu không lớn hơn ngày kết thúc (`EffectiveStartDate <= EffectiveEndDate`).
    - Dòng giá: Có ít nhất một dòng giá, đơn giá > 0 và dịch vụ hợp lệ.
    - `PRC-03`: Tái kiểm tra không bị trùng/chồng lấn thời gian hiệu lực với bảng giá đã duyệt khác.
  - Phân công duyệt Bước 1: Giao cho **Ban Giám đốc**. Chốt danh sách người duyệt gồm mọi người dùng có vai trò Ban Giám đốc, loại trừ người gửi (ADR 0006). Nếu danh sách rỗng, chặn gửi duyệt.
  - `Transactional Outbox Pattern`: Lưu sự kiện thông báo vào `OutboxEvents` trong cùng Transaction cập nhật DB (APR-07).

```mermaid
sequenceDiagram
    autonumber
    actor Owner as Người phụ trách (Nhân viên Kinh doanh)
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Background Outbox Worker
    participant NS as Notification Service

    Owner->>UI: 1. Mở chi tiết Bảng giá & nhấn "Gửi trình duyệt"
    UI->>API: GET /api/v1/workflows/preview?documentType=PriceList
    activate API
    API->>DB: Truy vấn quy trình duyệt đang kích hoạt của Bảng giá (WorkflowDefinition)
    DB-->>API: Trả về quy trình Bảng giá (Bước 1: Ban Giám đốc phê duyệt)
    API-->>UI: 200 OK (Tóm tắt quy trình: Bước 1 - Ban Giám đốc)
    deactivate API
    UI-->>Owner: 2. Hiển thị Popup xác nhận quy trình duyệt (Giao Ban Giám đốc) & ô nhập ghi chú

    Owner->>UI: 3. Nhập ghi chú (tùy chọn) & xác nhận gửi
    UI->>API: POST /api/v1/pricelists/{id}/submit (Notes + Idempotency-Key)
    activate API

    API->>DB: SELECT * FROM PriceLists WHERE Id = @Id; SELECT * FROM PriceListItems WHERE PriceListId = @Id;<br/>SELECT Id, Status FROM ApprovalInstances WHERE DocumentId = @Id AND Status = 'InProgress';
    DB-->>API: Trả về thông tin Bảng giá, các dòng giá và tiến trình duyệt hiện tại (nếu có)

    alt Bảng giá không ở trạng thái "Draft" hoặc "RevisionRequested"
        API-->>UI: 400 Bad Request (Bảng giá không ở trạng thái được phép gửi duyệt)
        UI-->>Owner: Báo lỗi và khóa nút gửi duyệt
    else Đang có một Lượt duyệt đang thực thi (Chặn gửi trùng theo ADR 0005, PB-03)
        API-->>UI: 200 OK (Trả về thông tin Lượt duyệt hiện tại đang chạy)
        UI-->>Owner: Cảnh báo bảng giá đã được gửi duyệt trước đó, hiển thị tiến độ đang chạy
    else Chưa cấu hình quy trình phê duyệt đang kích hoạt cho loại Bảng giá
        API-->>UI: 422 Unprocessable Entity (Chưa có quy trình phê duyệt Bảng giá kích hoạt)
        UI-->>Owner: Thông báo liên hệ Quản trị hệ thống cấu hình quy trình
    else Kiểm tra điều kiện gửi duyệt Bảng giá (PRC-01, PRC-02, PRC-03)
        API->>API: Validate PRC-01 (Phạm vi rõ ràng, KH/HĐ hợp lệ) & PRC-02 (Ngày bắt đầu <= Ngày kết thúc)
        alt Vi phạm PRC-01 hoặc PRC-02 (Thiếu phạm vi, ngày không hợp lệ, đơn giá <= 0)
            API-->>UI: 400 Bad Request (Danh sách điều kiện PRC-01/PRC-02 chưa đạt)
            UI-->>Owner: Liệt kê chi tiết các điều kiện chưa đạt, giữ nguyên trạng thái
        else Kiểm tra trùng lặp hiệu lực PRC-03
            API->>DB: Kiểm tra chồng lấn thời gian hiệu lực với bảng giá đã duyệt/áp dụng khác
            DB-->>API: Kết quả kiểm tra thời gian hiệu lực
            alt Trùng thời gian hiệu lực với bảng giá đã duyệt khác (Vi phạm PRC-03)
                API-->>UI: 409 Conflict (Trùng thời gian hiệu lực với bảng giá khác)
                UI-->>Owner: Báo lỗi trùng hiệu lực, yêu cầu điều chỉnh thời gian trước khi gửi
            else Đạt toàn bộ điều kiện nghiệp vụ
                API->>DB: Chốt danh sách Người duyệt bước 1:<br/>SELECT Id FROM Users WHERE Role = 'Director' AND Id != @CurrentUserId (ADR 0006)
                DB-->>API: Danh sách thành viên Ban Giám đốc khả dụng
                
                alt Không có người duyệt Ban Giám đốc nào khả dụng (Danh sách rỗng)
                    API-->>UI: 500 Internal Error (Không xác định được người duyệt Bước 1)
                    UI-->>Owner: Báo lỗi cấu hình phân quyền Ban Giám đốc
                else Xác định được danh sách Ban Giám đốc
                    rect rgb(240, 248, 255)
                        Note over API,DB: Transaction: Khởi tạo Lượt duyệt + Khóa Bảng giá + Outbox Event (ADR 0005)
                        API->>DB: INSERT INTO ApprovalInstances (DocumentId, DocumentType='PriceList', Status='InProgress', CurrentStep=1)
                        API->>DB: INSERT INTO ApprovalInstanceSteps (InstanceId, StepOrder=1, Role='Director', Status='Pending')
                        API->>DB: INSERT INTO ApprovalStepApprovers (StepId, ApproverId) VALUES (...) [Danh sách BGĐ đã chốt]
                        API->>DB: UPDATE PriceLists SET Status = 'PendingApproval' WHERE Id = @Id (Khóa chỉnh sửa)
                        API->>DB: INSERT INTO AuditLogs (UserId, Action='SubmitPriceList', Status='PendingApproval', ...)
                        API->>DB: INSERT INTO OutboxEvents (EventType='PriceListSubmitted', Payload=..., Status='Ready')
                        DB-->>API: Giao dịch thành công (Commit)
                    end

                    API-->>UI: 200 OK (Trạng thái mới: PendingApproval + Tiến trình bước Ban Giám đốc)
                    deactivate API
                    UI-->>Owner: 7. Thông báo gửi duyệt thành công, chuyển màn hình sang chế độ Chờ duyệt

                    par Xử lý thông báo bất đồng bộ qua Transactional Outbox (APR-07)
                        Worker->>DB: Quét OutboxEvents chưa gửi
                        DB-->>Worker: Lấy sự kiện PriceListSubmitted
                        Worker->>NS: Gửi thông báo "Có bảng giá cần duyệt" tới các thành viên Ban Giám đốc đã chốt
                        alt Gửi thông báo thành công
                            Worker->>DB: Đánh dấu OutboxEvents = 'Processed'
                        else Dịch vụ thông báo tạm thời lỗi
                            Worker->>Worker: Lưu trong Outbox để thử lại định kỳ (Dữ liệu duyệt không bị ảnh hưởng)
                        end
                    end
                end
            end
        end
    end
```
