# [UC-35] Kiểm tra dữ liệu sản lượng (Sequence Diagram)

- **Actor**: Nhân viên Khai thác
- **Mục tiêu**: Chạy thuật toán kiểm tra dữ liệu Sản lượng (`ProductionVolume`) trong một Kỳ sản lượng (`ProductionPeriod`) để phát hiện trùng chứng từ, ngày phát sinh ngoài thời hạn Hợp đồng, Dịch vụ ngoài phạm vi Hợp đồng/Bảng giá và số lượng dị thường so với kỳ trước; hiển thị và cho phép xử lý từng cảnh báo.
- **Ràng buộc chính**:
  - Thời hạn và Dịch vụ của Hợp đồng tính cả các Phụ lục đã chuyển Hiệu lực ([ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)).
  - Ngưỡng % chênh lệch số lượng bất thường so với kỳ trước là tham số cấu hình hệ thống.
  - Nếu kỳ đã khóa (`ProductionPeriod.IsLocked = true`), chỉ cho xem cảnh báo, không cho điều chỉnh trực tiếp (A6c).
  - Xác nhận bỏ qua cảnh báo bắt buộc phải nhập ghi chú (A6b).
- **Đặc tả & Schema**: [UC-35 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-37, [ProductionPeriod.cs](../../backend/src/Qtkd.Api/Operations/ProductionPeriod.cs), [ProductionVolume.cs](../../backend/src/Qtkd.Api/Operations/ProductionVolume.cs).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Ops as Nhân viên Khai thác
    participant UI as Giao diện Web (Frontend)
    participant API as Operations Controller / Service
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    Ops->>UI: 1. Chọn "Kiểm tra dữ liệu sản lượng", chọn Hợp đồng & Kỳ sản lượng
    UI->>API: POST /api/v1/production-periods/{periodId}/validate
    activate API

    API->>DB: SELECT ProductionPeriod + danh sách ProductionVolume trong kỳ
    DB-->>API: Thông tin kỳ (IsLocked) & các dòng sản lượng

    alt Kỳ chưa có dữ liệu sản lượng (UC-35 A2)
        API-->>UI: 200 OK (Không có dữ liệu để kiểm tra)
        UI-->>Ops: Thông báo kỳ chưa có dữ liệu sản lượng
    else Kỳ đã có dữ liệu sản lượng
        API->>DB: Truy vấn Hợp đồng (+ Phụ lục Hiệu lực), Bảng giá áp dụng & tham số ngưỡng dị thường %
        API->>DB: Truy vấn tổng Sản lượng theo từng ServiceId của kỳ trước liền kề (cùng ContractId)
        DB-->>API: Dữ liệu tham chiếu & số liệu kỳ trước

        Note over API: Chạy thuật toán kiểm tra 4 quy tắc:<br/>1. Trùng DocumentNumber trong kỳ / hợp đồng<br/>2. OccurrenceDate ngoài thời hạn Hợp đồng (gồm Phụ lục Hiệu lực) hoặc ngoài [PeriodStart, PeriodEnd]<br/>3. ServiceId không thuộc Hợp đồng / Bảng giá hiệu lực<br/>4. Chênh lệch % Quantity theo ServiceId so với kỳ trước > ngưỡng % cấu hình

        API->>DB: Lưu danh sách cảnh báo vào ProductionPeriod.Warnings (JSONB) & ghi SystemAuditLog
        DB-->>API: Commit

        alt Không phát sinh cảnh báo nào (UC-35 A4)
            API-->>UI: 200 OK (Warnings = [])
            UI-->>Ops: Thông báo dữ liệu sản lượng hợp lệ
        else Có cảnh báo
            API-->>UI: 200 OK (Danh sách cảnh báo theo dòng sản lượng & loại cảnh báo)
            UI-->>Ops: 4-5. Hiển thị danh sách & chi tiết từng cảnh báo

            alt Kỳ đã bị khóa IsLocked = true (UC-35 A6c)
                UI-->>Ops: Chỉ cho xem cảnh báo, ẩn nút điều chỉnh trực tiếp
            else Kỳ chưa khóa IsLocked = false
                alt Chọn điều chỉnh dòng sản lượng (UC-35 A6a)
                    Ops->>UI: Chọn sửa dòng sản lượng (chuyển UC-34)
                    UI->>API: PUT /api/v1/production-volumes/{volumeId}
                    API->>DB: Cập nhật ProductionVolume & ghi SystemAuditLog
                    API-->>UI: 200 OK → Tự động gọi lại bước kiểm tra từ đầu
                else Chọn xác nhận đã xem xét cảnh báo
                    Ops->>UI: 6. Nhập ghi chú & xác nhận bỏ qua cảnh báo
                    UI->>API: POST /api/v1/production-periods/{periodId}/warnings/{warningId}/acknowledge {Note}
                    alt Thiếu ghi chú bắt buộc (UC-35 A6b)
                        API-->>UI: 400 Bad Request (Bắt buộc nhập ghi chú)
                        UI-->>Ops: Báo lỗi, yêu cầu nhập ghi chú
                    else Ghi chú hợp lệ
                        API->>DB: Cập nhật trạng thái cảnh báo trong ProductionPeriod.Warnings & ghi SystemAuditLog
                        DB-->>API: Commit
                        API-->>UI: 200 OK
                        UI-->>Ops: 7. Thông báo hoàn tất xử lý cảnh báo
                    end
                end
            end
        end
    end
    deactivate API
```

## Ghi chú đối chiếu đặc tả

- Thuật toán đối chiếu Dịch vụ và thời hạn Hợp đồng tuân thủ [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md) (Phụ lục chỉ áp dụng vào Hợp đồng gốc / Bảng giá khi chuyển Hiệu lực).
- Đường dẫn API là đề xuất cho nhánh triển khai Sản lượng (Sprint 4) dựa trên schema `production_periods` và `production_volumes` đã có sẵn trong `Qtkd.Api/Operations/`.
