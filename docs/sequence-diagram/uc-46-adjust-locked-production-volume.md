# [UC-46] Điều chỉnh sản lượng sau khóa kỳ (Sequence Diagram)

- **Actor**: Trưởng phòng Khai thác (có quyền đặc biệt điều chỉnh kỳ đã khóa)
- **Mục tiêu**: Điều chỉnh bản ghi Sản lượng (`ProductionVolume`) khi `ProductionPeriod.IsLocked = true`, lưu lại `PreviousQuantity`, `AdjustmentReason`, `AdjustedBy`, `AdjustedAt`, ghi Nhật ký thao tác, và chuyển trạng thái đối soát sang Chờ đối soát lại (`PendingReReconciliation`) để Khách hàng xác nhận lại (`UC-36`) trước khi lập/cập nhật Bảng thanh toán.
- **Ràng buộc chính**:
  - Chỉ Người dùng có quyền `Volume.AdjustLocked` (có sẵn ở Trưởng phòng Khai thác) mới được sửa Sản lượng sau khi khóa kỳ (UC-46 A2).
  - Bắt buộc nhập lý do điều chỉnh (`AdjustmentReason`) và số lượng hợp lệ (`Quantity >= 0` theo `chk_production_volumes_quantity`).
  - Nếu kỳ đã dùng để lập Bảng thanh toán: phải cảnh báo kèm trạng thái Bảng thanh toán; nếu Bảng thanh toán đã duyệt hoặc đã ký thì không sửa trực tiếp mà phải lập Hồ sơ điều chỉnh (`PAY-05`, `UC-43`).
  - Hướng dẫn trong cảnh báo và thông báo cho Kế toán khớp điều kiện lập hồ sơ của `UC-43`: bảng đang ký thì hủy phiên ký để bảng về Yêu cầu sửa rồi tính lại (`PAY-07`); bảng gốc đang có hồ sơ điều chỉnh / hủy chưa xong thì xử lý hồ sơ đó trước; bảng điều chỉnh đã duyệt hoặc đã ký thì rà soát thủ công vì chưa hỗ trợ điều chỉnh tiếp; bảng đã phát hành thì rà soát công nợ.
  - Backend kiểm tra lại cảnh báo Bảng thanh toán lúc lưu: có bảng bị ảnh hưởng mà người dùng chưa xác nhận tiếp tục thì trả 409 kèm danh sách. Bảng Hết hiệu lực, Từ chối và Bảng thanh toán hủy không tính là bị ảnh hưởng.
  - Lưu dùng chung khóa tuần tự với lập Bảng thanh toán, rồi khóa dòng kỳ, để không có bảng nào được lập từ số cũ mà không được cảnh báo.
  - Sau khi điều chỉnh, kỳ vẫn giữ `IsLocked = true` và chưa đủ điều kiện lập Bảng thanh toán cho tới khi Khách hàng đồng ý lại qua `UC-36` (`PAY-02`).
- **Đặc tả & Schema**: [UC-46 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-48, PAY-02, PAY-05, [ProductionPeriod.cs](../../backend/src/Qtkd.Api/Operations/ProductionPeriod.cs), [ProductionVolume.cs](../../backend/src/Qtkd.Api/Operations/ProductionVolume.cs), [LockedVolumeAdjustmentController.cs](../../backend/src/Qtkd.Api/Operations/LockedVolumeAdjustmentController.cs) (TASK-87).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Mgr as Trưởng phòng Khai thác
    participant UI as Giao diện Web (Frontend)
    participant API as Operations Controller / Service
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    Mgr->>UI: 1. Chọn Hợp đồng, Kỳ đã khóa & bản ghi ProductionVolume cần điều chỉnh
    UI->>API: GET /api/v1/production-volumes/{volumeId}/adjustment-context
    activate API

    API->>API: 2. Kiểm tra quyền đặc biệt điều chỉnh kỳ đã khóa
    alt Không có quyền đặc biệt (UC-46 A2)
        API-->>UI: 403 Forbidden (Không đủ quyền điều chỉnh sản lượng kỳ đã khóa)
        UI-->>Mgr: Thông báo không đủ quyền, kết thúc
    else Có quyền đặc biệt
        API->>DB: SELECT ProductionVolume, ProductionPeriod (IsLocked = true) & PaymentSheets liên quan
        DB-->>API: Chi tiết sản lượng & trạng thái Bảng thanh toán (nếu có)
        API-->>UI: 200 OK (Chi tiết bản ghi + thông tin Bảng thanh toán liên quan)
        deactivate API

        opt Kỳ đã được dùng để lập Bảng thanh toán (UC-46 A3a / A3b)
            UI-->>Mgr: 3. Cảnh báo trạng thái Bảng thanh toán (chưa duyệt → tính lại, đang ký → hủy phiên ký,<br/>đã duyệt/đã ký → lập hồ sơ điều chỉnh PAY-05)
            alt Trưởng phòng chọn dừng lại (UC-46 A3b)
                Mgr->>UI: Chọn "Dừng"
                UI-->>Mgr: Không thay đổi dữ liệu, kết thúc
            end
        end

        Mgr->>UI: 4-5. Nhập số liệu điều chỉnh & lý do bắt buộc → Chọn "Lưu" (hoặc "Hủy" theo A5)
        alt Trưởng phòng chọn "Hủy" (UC-46 A5)
            UI-->>Mgr: Không lưu thay đổi, kết thúc
        else Chọn "Lưu"
            UI->>API: PUT /api/v1/production-volumes/{volumeId}/adjust-locked {NewQuantity, Reason,<br/>ExpectedQuantity, AcknowledgePaymentSheets}
            activate API

            API->>API: 6. Kiểm tra Reason không rỗng & dữ liệu hợp lệ (Quantity >= 0)
            alt Thiếu lý do hoặc số liệu không hợp lệ (UC-46 A6a / A6b)
                API-->>UI: 400 Bad Request (Lỗi trường dữ liệu / lý do bắt buộc)
                UI-->>Mgr: Báo lỗi, giữ form quay lại bước nhập
            else Số lượng vừa bị người khác đổi, kỳ chưa khóa hoặc có Bảng thanh toán chưa được xác nhận
                API-->>UI: 409 Conflict (lý do + danh sách Bảng thanh toán bị ảnh hưởng nếu có)
                UI-->>Mgr: Tải lại số hiện tại và cảnh báo, giữ nội dung đã nhập
            else Dữ liệu hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: Lưu số cũ/mới + Chuyển Chờ đối soát lại + Nhật ký thao tác + Thông báo
                    API->>DB: UPDATE ProductionVolumes SET PreviousQuantity = Quantity,<br/>Quantity = @NewQuantity, AdjustmentReason = @Reason,<br/>AdjustedBy = currentUser.Id, AdjustedAt = UtcNow
                    API->>DB: UPDATE ProductionPeriods SET ReconciliationStatus = 'PendingReReconciliation',<br/>ReconciliationLog = append(điều chỉnh sau khóa kỳ), UpdatedAt = UtcNow (giữ IsLocked = true)
                    API->>DB: INSERT SystemAuditLogs (Action = 'AdjustLockedProductionVolume',<br/>chi tiết số cũ/số mới & lý do)
                    API->>DB: 8. INSERT Notifications cho phòng Khai thác (gửi đối soát lại UC-36)<br/>& Kế toán (kèm Bảng thanh toán bị ảnh hưởng)
                    DB-->>API: Commit
                end
                Note over API,DB: Thông báo trong hệ thống nằm cùng giao dịch nên không có trạng thái "đã lưu nhưng chưa báo" (UC-46 A8),<br/>chưa gửi email nên không cần Outbox

                API-->>UI: 200 OK (số cũ/mới, trạng thái kỳ, Bảng thanh toán bị ảnh hưởng)
                deactivate API
                UI-->>Mgr: 7. Thông báo điều chỉnh thành công & chuyển trạng thái Chờ đối soát lại
            end
        end
    end
```
