# [UC-15] Chỉnh sửa hợp đồng (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh (Người phụ trách Hợp đồng)
- **Mục tiêu**: Sửa nội dung Hợp đồng chưa duyệt; trạng thái giữ nguyên Nháp (`Draft`) hoặc Yêu cầu sửa (`RevisionRequested`), số phiên bản nội dung tăng 1.
- **Ràng buộc chính**: Chỉ Người phụ trách được sửa; chỉ sửa ở Nháp hoặc Yêu cầu sửa (CTR-01, PB-17); kiểm tra dữ liệu như UC-02; chống sửa đè bằng cột `Version` (optimistic locking); cập nhật Hợp đồng và Nhật ký thao tác (trước/sau) trong cùng transaction.
- **Đặc tả**: [UC-15 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-17, [ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), trạng thái Hợp đồng trong [CONTEXT.md](../../CONTEXT.md).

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

    NVKD->>UI: 1. Mở chi tiết Hợp đồng, chọn "Chỉnh sửa"
    UI->>API: GET /api/v1/contracts/{id}
    API->>DB: SELECT Contract (Status, Version, CreatedBy, ...) + góp ý của Lượt duyệt gần nhất
    DB-->>API: Hợp đồng
    API-->>UI: 200 OK (dữ liệu, version, canEdit)

    alt Không phải Người phụ trách
        UI-->>NVKD: Chỉ xem, ẩn nút "Chỉnh sửa"
    else Chờ duyệt (A2.1)
        UI-->>NVKD: Không cho sửa: "Hợp đồng đang trong quy trình duyệt"
    else Đã duyệt hoặc Hiệu lực (A2.2)
        UI-->>NVKD: Không cho sửa trực tiếp (CTR-07), gợi ý tạo phụ lục (UC-25)
    else Từ chối (A2.3)
        UI-->>NVKD: Không cho sửa (CTR-04): Từ chối là trạng thái kết thúc
        Note over UI,NVKD: "Tạo bản chỉnh sửa" từ Hợp đồng bị từ chối nằm ngoài PB-17, đang hoãn (docs/deferred.md)
    else Đã hủy hoặc Hết hạn (A2.4)
        UI-->>NVKD: Chỉ xem
    else Nháp hoặc Yêu cầu sửa (bước 2)
        UI-->>NVKD: 3. Form với dữ liệu hiện tại, nếu Yêu cầu sửa thì hiện kèm góp ý của người duyệt

        NVKD->>UI: 4. Sửa thời gian hiệu lực, giá trị, điều khoản thanh toán, điều khoản dịch vụ, tệp đính kèm → "Lưu"
        UI->>API: PUT /api/v1/contracts/{id} (payload + version đã đọc)
        activate API

        API->>DB: SELECT Status, CreatedBy FROM Contracts WHERE Id = @id
        DB-->>API: Status, CreatedBy
        alt Không phải Người phụ trách
            API-->>UI: 403 Forbidden
            UI-->>NVKD: Báo không có quyền sửa
        else Trạng thái đã đổi, không còn Nháp hoặc Yêu cầu sửa
            API-->>UI: 409 Conflict (trạng thái hiện tại)
            UI-->>NVKD: Báo Hợp đồng không còn được sửa, tải lại chi tiết
        else Được sửa
            API->>API: 5. Kiểm tra như UC-02 (ngày bắt đầu <= ngày kết thúc, giá trị > 0, khách hàng đang hoạt động, tệp đúng định dạng và dung lượng)
            alt Dữ liệu không hợp lệ (A5)
                API-->>UI: 400 Bad Request (chi tiết trường lỗi)
                UI-->>NVKD: Đánh dấu lỗi, giữ dữ liệu, quay lại bước 4
            else Dữ liệu hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: cập nhật Hợp đồng + Nhật ký thao tác
                    API->>DB: 6. UPDATE Contracts SET ..., ContentVersion = ContentVersion + 1, Version = Version + 1, UpdatedAt = now() WHERE Id = @id AND Version = @version
                    DB-->>API: Số dòng cập nhật
                    alt 0 dòng: người khác đã sửa từ lúc mở (A6)
                        API->>DB: Rollback
                        API-->>UI: 409 Conflict (Hợp đồng đã được cập nhật)
                        UI->>API: GET /api/v1/contracts/{id}
                        API-->>UI: Dữ liệu mới nhất
                        UI-->>NVKD: Thông báo xung đột, hiển thị dữ liệu mới nhất
                    else 1 dòng
                        API->>DB: INSERT INTO AuditLogs (Action='UpdateContract', các trường đổi: Before/After, Status giữ nguyên)
                        DB-->>API: Commit
                        API-->>UI: 200 OK (Hợp đồng, version mới)
                        UI-->>NVKD: 7. Thông báo lưu thành công, hiển thị chi tiết kèm nút "Gửi trình duyệt"
                    end
                end
            end
        end
        deactivate API
    end

    Note over NVKD,DB: Lưu không tự gửi lại. Người phụ trách gửi trình duyệt qua UC-03, Lượt duyệt mới chạy lại từ bước đầu (ADR 0004)
```

## Ghi chú đối chiếu đặc tả

- Trạng thái dùng tên trong CONTEXT.md: "Đã gửi duyệt" trong UC-15 là **Chờ duyệt** (`PendingApproval`, ADR 0003); "Yêu cầu chỉnh sửa" là **Yêu cầu sửa** (`RevisionRequested`).
- Sau khi lưu, trạng thái giữ nguyên Nháp hoặc Yêu cầu sửa theo hậu điều kiện UC-15 và CONTEXT.md. UC-05 (luồng A4.1) ghi Hợp đồng "về Nháp" sau khi sửa; sơ đồ này theo UC-15.
- `ContentVersion` là số phiên bản nội dung theo hậu điều kiện UC-15; `Version` là cột chống sửa đè. Cả hai đã có trên bảng Hợp đồng.
