# [UC-26] Chỉnh sửa / hủy dự thảo phụ lục (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh (Người phụ trách Phụ lục)
- **Mục tiêu**: Sửa nội dung Phụ lục chưa duyệt, hoặc hủy Phụ lục để dừng thay đổi. Hợp đồng gốc giữ nguyên (PB-28).
- **Ràng buộc chính**:
  - Chỉ Người phụ trách sửa hoặc hủy.
  - Chỉ sửa khi Nháp hoặc Yêu cầu sửa. Sửa xong trạng thái giữ nguyên, `ContentVersion` tăng 1.
  - Chống sửa đè bằng `Version` (optimistic locking).
  - Hủy bắt buộc lý do, không xóa cứng.
  - Phụ lục Từ chối không sửa được, chỉ "Tạo bản chỉnh sửa" ([ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)).
- **Đặc tả**: [UC-26 trong docs/suc/suc17-32.md](../suc/suc17-32.md), PB-28, [ADR 0003](../adr/0003-gop-submitted-va-under-review.md), [ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0013](../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), cùng cách làm với [sequence UC-15](uc-15-update-contract.md).
- **Triển khai**: TASK-59 (#180, `ContractsController.UpdateAddendum` và `ContractsController.Cancel`, test `AddendumEditAndCancelContractTests`).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKD as Nhân viên Kinh doanh
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    NVKD->>UI: 1. Mở chi tiết Phụ lục
    UI->>API: GET /api/v1/contracts/{id}
    API->>DB: SELECT Phụ lục (Status, Version, CreatedBy) + góp ý của Lượt duyệt gần nhất
    DB-->>API: Phụ lục
    API-->>UI: 200 OK (dữ liệu, version, canEdit)

    alt Chờ duyệt (A2.1)
        UI-->>NVKD: Không cho sửa: "Phụ lục đang trong quy trình duyệt"
    else Đã duyệt, khách hàng muốn điều chỉnh trước khi ký (A2.2)
        UI-->>NVKD: Không cho sửa trực tiếp, hướng dẫn hủy phiên ký nếu có (UC-18), hủy Phụ lục này và tạo Phụ lục mới (UC-25)
    else Từ chối (A2.3)
        NVKD->>UI: Chọn "Tạo bản chỉnh sửa"
        UI->>API: POST /api/v1/contracts/{id}/revisions
        API->>DB: INSERT Phụ lục Nháp mới (sao chép nội dung, cùng ParentContractId, mã PL kế tiếp) + AuditLogs
        API-->>UI: 201 Created (Phụ lục mới)
        UI-->>NVKD: Mở Phụ lục Nháp mới
    else Hiệu lực, Hết hạn hoặc Đã hủy (A2.4)
        UI-->>NVKD: Chỉ xem
    else Nháp hoặc Yêu cầu sửa (bước 2)
        alt Chỉnh sửa
            UI-->>NVKD: 3. Form với dữ liệu hiện tại, nếu Yêu cầu sửa thì kèm góp ý của người duyệt
            NVKD->>UI: 4. Sửa nội dung, ngày hiệu lực, tệp đính kèm → "Lưu"
            UI->>API: PUT /api/v1/contracts/{id}/addendum (payload + version đã đọc)
            activate API
            API->>API: 5. Kiểm tra như UC-25 bước 5 (Hợp đồng gốc còn Đã duyệt hoặc Hiệu lực)
            alt Không phải Người phụ trách hoặc trạng thái đã đổi
                API-->>UI: 403 Forbidden hoặc 409 Conflict
                UI-->>NVKD: Báo lỗi, tải lại chi tiết
            else Dữ liệu không hợp lệ (A5)
                API-->>UI: 400 Bad Request (lỗi theo trường)
                UI-->>NVKD: Đánh dấu lỗi, giữ dữ liệu, quay lại bước 4
            else Hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: cập nhật Phụ lục + Nhật ký thao tác
                    API->>DB: 6. UPDATE Contracts SET ..., ContentVersion + 1, Version + 1 WHERE Id = @id AND Version = @version
                    alt 0 dòng: người khác đã sửa (A6)
                        API-->>UI: 409 Conflict
                        UI-->>NVKD: Thông báo xung đột, tải lại dữ liệu mới nhất
                    else 1 dòng
                        API->>DB: INSERT AuditLogs (Action = 'UpdateAddendum', trước/sau)
                        DB-->>API: Commit
                        API-->>UI: 200 OK
                        UI-->>NVKD: 7. Thông báo lưu thành công
                    end
                end
            end
            deactivate API
        else Hủy Phụ lục (A1)
            NVKD->>UI: Chọn "Hủy phụ lục", nhập lý do (bắt buộc), xác nhận
            UI->>API: POST /api/v1/contracts/{id}/cancel (lý do, version)
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: hủy Phụ lục + Nhật ký thao tác
                API->>DB: UPDATE Contracts SET Status = Cancelled, Version + 1 WHERE Id = @id AND Version = @version
                API->>DB: INSERT AuditLogs (Action = 'CancelAddendum', lý do)
                DB-->>API: Commit
            end
            API-->>UI: 200 OK
            UI-->>NVKD: Phụ lục Đã hủy, Hợp đồng gốc giữ nguyên
            Note over API: Phụ lục tạo từ Đề nghị thay đổi (UC-56) thì báo Khách hàng kèm lý do, sau khi chốt liên kết ở TASK-58
        end
    end
```

## Ghi chú đối chiếu đặc tả

- Trạng thái theo CONTEXT.md: "Yêu cầu chỉnh sửa" là **Yêu cầu sửa** (`RevisionRequested`), "Hủy" là **Đã hủy** (`Cancelled`).
- Phụ lục dùng chung bảng và trạng thái với Hợp đồng (ADR 0014): hủy đi qua `POST /api/v1/contracts/{id}/cancel`, còn sửa Phụ lục dùng `PUT /api/v1/contracts/{id}/addendum` (tách khỏi `PUT /api/v1/contracts/{id}` để khớp form Phụ lục và quyền `Amendment.Update`).
- Nhánh "Tạo bản chỉnh sửa" từ Phụ lục bị Từ chối (A2.3) đang hoãn tương tự Hợp đồng (UC-15 A2.3), ghi nhận tại [deferred.md](../deferred.md).
- Nhánh A2.4 dùng trạng thái **Hiệu lực**, **Hết hạn** hoặc **Đã hủy** theo [ADR 0003](../adr/0003-gop-submitted-va-under-review.md) (khác cụm "Phụ lục đã ký" trong UC-26, đã ghi nhận ở [deferred.md](../deferred.md)).
- Phạm vi trạng thái được phép hủy Phụ lục giữa UC-26 (A1 Nháp/Yêu cầu sửa, A2.2 Đã duyệt trước khi ký, A2.4 chỉ xem khi Hiệu lực) và `ContractsController.Cancel` (TASK-59, hiện mở chung 5 trạng thái với Hợp đồng gồm cả `PendingApproval` và `Active`) đang chờ nhóm chốt tại [deferred.md](../deferred.md).
