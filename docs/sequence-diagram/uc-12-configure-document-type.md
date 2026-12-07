# [UC-12] Cấu hình loại hồ sơ (Sequence Diagram)

- **Actor**: Quản trị hệ thống
- **Mục tiêu**: Khai báo và cập nhật Loại hồ sơ (`DocumentType`), gồm thông tin bắt buộc, tệp/hạng mục đính kèm bắt buộc khi gửi duyệt, cấu hình hành vi khi bị Từ chối, yêu cầu ký điện tử (các lượt ký) và liên kết Quy trình phê duyệt đang áp dụng (PB-14).
- **Ràng buộc chính**:
  - Mã loại hồ sơ (`Code`) và tiền tố đánh số (`CodePrefix`, ví dụ `HD`, `BG`, `TT`) là duy nhất trong hệ thống (UC-12 bước 6, A6).
  - Nếu bật yêu cầu ký điện tử (`RequiresElectronicSigning = true`), phải khai báo ít nhất một lượt ký kèm bên ký và thứ tự ký (UC-12 bước 6, [ADR 0015](../adr/0015-shared-electronic-signing-session.md)).
  - Cấu hình hành vi khi bị **Từ chối** (`AllowsResubmitAfterRejection`: kết thúc vĩnh viễn hay cho sửa và gửi duyệt lại) được đặt trên **Loại hồ sơ** theo [ADR 0016 (đề xuất)](../adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md) (khái quát [ADR 0009](../adr/0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md), giữ [ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md) cho Hợp đồng).
  - Loại hồ sơ đã có Hồ sơ phát sinh không được xóa cứng, chỉ chuyển trạng thái Ngừng sử dụng (`Inactive`); không tạo được Hồ sơ mới thuộc loại này (UC-12 A3).
  - Thay đổi cấu hình chỉ áp dụng cho Hồ sơ tạo sau thời điểm lưu, không áp dụng ngược cho Hồ sơ đã tạo hoặc Lượt duyệt đang chạy.
  - Ghi `SystemAuditLog` với cấu hình trước/sau trong cùng transaction.
- **Đặc tả**: [UC-12 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-14, [ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0009](../adr/0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md), [ADR 0015](../adr/0015-shared-electronic-signing-session.md), [ADR 0016 (đề xuất)](../adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md).
- **Triển khai**: TASK-53 (#174).

```mermaid
sequenceDiagram
    autonumber
    actor QT as Quản trị hệ thống
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    QT->>UI: 1. Chọn "Cấu hình loại hồ sơ"
    UI->>API: GET /api/v1/document-types
    API->>DB: SELECT DocumentTypes LEFT JOIN WorkflowDefinitions (IsActive = true)
    DB-->>API: Danh sách Loại hồ sơ + Quy trình phê duyệt đang kích hoạt
    API-->>UI: 200 OK (danh sách Loại hồ sơ & quy trình đang áp dụng)
    UI-->>QT: 2. Hiển thị danh sách (Hợp đồng, Phụ lục, Bảng giá, Bảng thanh toán...)

    alt Thêm mới hoặc cập nhật Loại hồ sơ (bước 3-7)
        QT->>UI: 3. Chọn "Thêm loại hồ sơ" hoặc chọn một loại để sửa
        UI-->>QT: 4. Form: mã loại, tên loại, tiền tố đánh số, thông tin bắt buộc,<br/>tệp bắt buộc khi gửi duyệt, cấu hình khi bị Từ chối,<br/>yêu cầu ký điện tử & danh sách lượt ký, trạng thái
        QT->>UI: 5. Nhập thông tin, chọn hành vi khi bị Từ chối (Kết thúc / Cho sửa và gửi lại) → nhấn "Lưu"
        UI->>API: POST /api/v1/document-types hoặc PUT /api/v1/document-types/{id} (+ Version)
        activate API
        API->>DB: Kiểm tra tồn tại Code / CodePrefix (loại trừ chính bản ghi khi sửa)
        API->>API: 6. Kiểm tra hợp lệ: trường bắt buộc, Code & CodePrefix duy nhất,<br/>nếu bật ký điện tử thì có >= 1 lượt ký hợp lệ
        alt Xung đột phiên bản khi sửa (optimistic locking)
            API-->>UI: 409 Conflict (Cấu hình vừa bị người khác cập nhật)
            UI-->>QT: Báo xung đột, tải lại dữ liệu mới
        else Dữ liệu không hợp lệ hoặc trùng mã / tiền tố (A6)
            API-->>UI: 400 Bad Request / 409 Conflict (chi tiết lỗi theo trường)
            UI-->>QT: Báo lỗi, giữ nguyên dữ liệu để sửa lại (quay lại bước 5)
        else Hợp lệ
            API->>DB: Kiểm tra có WorkflowDefinition đang Active cho DocumentType này chưa
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: lưu Loại hồ sơ + Nhật ký thao tác
                API->>DB: INSERT/UPDATE DocumentTypes (RequiredFields, RequiredAttachments,<br/>AllowsResubmitAfterRejection, RequiresElectronicSigning, SigningRounds, Status)
                API->>DB: INSERT INTO SystemAuditLogs (Action = 'ConfigureDocumentType',<br/>EntityType = 'DocumentType', cấu hình trước/sau)
                DB-->>API: Commit
            end
            alt Chưa có Quy trình phê duyệt đang kích hoạt (A7)
                API-->>UI: 200 OK / 201 Created (kèm cảnh báo chưa có quy trình kích hoạt)
                UI-->>QT: 7a. Lưu thành công & cảnh báo: chưa gửi duyệt được<br/>cho đến khi cấu hình và kích hoạt quy trình (UC-13, UC-20)
            else Đã có Quy trình phê duyệt đang kích hoạt
                API-->>UI: 200 OK / 201 Created (thông tin Loại hồ sơ mới)
                UI-->>QT: 7b. Thông báo lưu thành công & cập nhật danh sách
            end
        end
        deactivate API
    else Ngừng sử dụng / xóa Loại hồ sơ (A3)
        QT->>UI: Chọn "Ngừng sử dụng" (hoặc "Xóa") một Loại hồ sơ
        UI->>API: POST /api/v1/document-types/{id}/deactivate (hoặc DELETE)
        activate API
        API->>DB: Kiểm tra đã có Hồ sơ hoặc Lượt duyệt phát sinh thuộc Loại hồ sơ này chưa
        alt Đã có Hồ sơ phát sinh
            Note over API,DB: Không cho xóa cứng; chỉ chuyển Status = 'Inactive'
            API->>DB: UPDATE DocumentTypes SET Status = 'Inactive' + INSERT SystemAuditLogs
            API-->>UI: 200 OK (Đã chuyển Ngừng sử dụng; không tạo được Hồ sơ mới)
            UI-->>QT: Thông báo chuyển sang Ngừng sử dụng (giữ nguyên Hồ sơ cũ)
        else Chưa có Hồ sơ phát sinh và yêu cầu xóa
            API->>DB: DELETE DocumentTypes + INSERT SystemAuditLogs
            API-->>UI: 200 OK
            UI-->>QT: Thông báo đã xóa Loại hồ sơ
        end
        deactivate API
    end

    Note over QT,DB: Gắn và kích hoạt Quy trình phê duyệt cho Loại hồ sơ thực hiện ở UC-13 và UC-20.<br/>Thay đổi cấu hình không áp dụng ngược cho Hồ sơ đã tạo trước thời điểm lưu.
```

## Ghi chú đối chiếu đặc tả

- **Thông tin bắt buộc & cấu hình Từ chối:** Đặc tả UC-12 bước 4 liệt kê "danh sách tệp/hạng mục bắt buộc khi gửi duyệt", đồng thời PB-14 bổ sung "thông tin và tệp bắt buộc" và TASK-44 bổ sung "cấu hình khi bị Từ chối (kết thúc hay cho sửa và gửi lại)". Sơ đồ thể hiện đầy đủ cả ba nhóm cấu hình này trên `DocumentType` theo [ADR 0016 (đề xuất)](../adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md).
- **Liên kết Quy trình phê duyệt:** Danh sách hiển thị quy trình đang kích hoạt (`WorkflowDefinition` có `Status = Active`) của từng Loại hồ sơ; việc tạo phiên bản và kích hoạt quy trình nằm ở [UC-13](uc-13-configure-approval-workflow.md) và [UC-20](uc-20-activate-workflow-version.md).
- Đường dẫn API là đề xuất cho TASK-53.
