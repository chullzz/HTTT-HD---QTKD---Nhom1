# [UC-37] Khóa kỳ sản lượng (Sequence Diagram)

- **Actor**: Trưởng phòng Khai thác
- **Mục tiêu**: Chốt Kỳ sản lượng (`ProductionPeriod.IsLocked = true`) sau khi Khách hàng đã đồng ý bảng kê đối soát (`UC-36`), chặn chỉnh sửa Sản lượng theo luồng thường (trừ quyền đặc biệt ở `UC-46`) và thông báo cho Nhân viên Kế toán để lập Bảng thanh toán (`PAY-02`).
- **Ràng buộc chính**:
  - Kỳ chỉ khóa được khi chưa khóa (`IsLocked = false`) và `ReconciliationStatus = 'Agreed'` (PB-38, PB-39).
  - Chỉ Kỳ sản lượng đã khóa và có trạng thái đối soát `Agreed` mới dùng để lập Bảng thanh toán (`PAY-02`, `CONTEXT.md`).
  - Lỗi gửi thông báo cho Kế toán không làm hỏng việc khóa kỳ đã lưu (UC-37 A8, APR-07).
- **Đặc tả & Schema**: [UC-37 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-38, PB-39, PAY-02, [ProductionPeriod.cs](../../backend/src/Qtkd.Api/Operations/ProductionPeriod.cs).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Mgr as Trưởng phòng Khai thác
    participant UI as Giao diện Web (Frontend)
    participant API as Operations Controller / Service
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Notify as Outbox / Notification Service
    end

    Mgr->>UI: 1. Chọn Hợp đồng & Kỳ sản lượng cần khóa
    UI->>API: GET /api/v1/production-periods/{periodId}
    API->>DB: SELECT ProductionPeriod + tổng hợp ProductionVolume
    DB-->>API: Dữ liệu kỳ, IsLocked & ReconciliationStatus
    API-->>UI: 200 OK
    UI-->>Mgr: 2. Hiển thị tổng hợp sản lượng & trạng thái đối soát

    Mgr->>UI: 3. Chọn "Khóa kỳ"

    alt Kỳ đã được khóa trước đó IsLocked = true (UC-37 A1)
        UI-->>Mgr: Thông báo kỳ đã khóa, không thao tác lại
    else Khách hàng chưa đồng ý hoặc đang báo sai ReconciliationStatus != Agreed (UC-37 A4)
        UI-->>Mgr: Từ chối khóa kỳ và nêu rõ lý do (chưa được Khách hàng đồng ý)
    else Đủ điều kiện khóa kỳ
        UI-->>Mgr: 5. Hiển thị hộp thoại yêu cầu xác nhận khóa kỳ
        alt Trưởng phòng chọn "Hủy" (UC-37 A6)
            Mgr->>UI: Chọn "Hủy"
            UI-->>Mgr: Giữ nguyên trạng thái kỳ (chưa khóa)
        else Xác nhận khóa kỳ (bước 6)
            Mgr->>UI: 6. Xác nhận khóa kỳ
            UI->>API: POST /api/v1/production-periods/{periodId}/lock
            activate API

            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: Kiểm tra điều kiện + Khóa kỳ + Nhật ký thao tác
                API->>DB: SELECT ProductionPeriod (kiểm tra IsLocked = false & ReconciliationStatus = 'Agreed')
                alt Kỳ đã khóa hoặc trạng thái đối soát vừa thay đổi
                    API-->>UI: 409 Conflict (Kỳ đã khóa hoặc chưa ở trạng thái Đã đồng ý)
                else Hợp lệ
                    API->>DB: UPDATE ProductionPeriods SET IsLocked = true,<br/>LockedBy = currentUser.Id, LockedAt = UtcNow, UpdatedAt = UtcNow
                    API->>DB: INSERT SystemAuditLogs (Action = 'LockProductionPeriod',<br/>StatusBefore = 'Unlocked', StatusAfter = 'Locked')
                    DB-->>API: Commit
                end
            end

            API->>Notify: 8. Phát sự kiện thông báo tới Nhân viên Kế toán (sẵn sàng lập Bảng thanh toán PAY-02)
            alt Gửi thông báo thất bại (UC-37 A8)
                Notify-->>API: Lỗi gửi thông báo (lưu Outbox để gửi lại sau)
            end
            API-->>UI: 200 OK (Kỳ sản lượng đã khóa)
            deactivate API
            UI-->>Mgr: 7. Thông báo khóa kỳ thành công & khóa thao tác sửa sản lượng luồng thường
        end
    end
```
