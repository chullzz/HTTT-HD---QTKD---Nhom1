# [UC-12] Cấu hình loại hồ sơ (Sequence Diagram)

- **Actor**: Quản trị hệ thống
- **Mục tiêu**: Khai báo và cập nhật Loại hồ sơ (`DocumentType`), gồm thông tin bắt buộc, tệp/hạng mục đính kèm bắt buộc khi gửi duyệt, cấu hình hành vi khi bị Từ chối, trạng thái, và hiển thị Quy trình phê duyệt đang áp dụng (PB-14). Khai báo ký điện tử (các lượt ký) chưa làm ([deferred.md](../deferred.md), mục Phê duyệt).
- **Ràng buộc chính**:
  - Chỉ người có quyền `System.Manage` (Quản trị hệ thống) gọi được API.
  - Mã loại hồ sơ (`Code`) và tiền tố đánh số (`NumberPrefix`, ví dụ `HD`, `BG`, `TT`; lưu chữ hoa) là duy nhất trong hệ thống (UC-12 bước 6, A6). Mã của loại đã được dùng (loại seed, hoặc đã có Quy trình phê duyệt / Lượt duyệt mang mã đó) không đổi được: 409 `document_type.code_locked`.
  - Cấu hình hành vi khi bị **Từ chối** (`RejectionBehavior`: `Terminate` kết thúc vĩnh viễn hay `AllowResubmit` cho sửa và gửi duyệt lại) được đặt trên **Loại hồ sơ** theo [ADR 0016](../adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md) (khái quát [ADR 0009](../adr/0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md), giữ [ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md) cho Hợp đồng).
  - Ngừng sử dụng (UC-12 A3): đặt `Status = Inactive` qua PUT; không có endpoint xóa hay deactivate riêng. Xóa cứng và chặn tạo Hồ sơ thuộc loại Ngừng sử dụng chưa làm ([deferred.md](../deferred.md)).
  - Thay đổi cấu hình chỉ áp dụng cho Hồ sơ tạo sau thời điểm lưu, không áp dụng ngược cho Hồ sơ đã tạo hoặc Lượt duyệt đang chạy.
  - `SystemAuditLog` với cấu hình trước/sau được `AuditLogInterceptor` ghi trong cùng `SaveChanges`.
- **Đặc tả**: [UC-12 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-14, [ADR 0004](../adr/0004-tu-choi-ket-thuc-yeu-cau-sua-chay-lai-tu-dau.md), [ADR 0009](../adr/0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md), [ADR 0016](../adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md).
- **Triển khai**: TASK-53 (#174).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor QT as Quản trị hệ thống
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    QT->>UI: 1. Chọn "Loại hồ sơ" (Quản trị hệ thống)
    UI->>API: GET /api/v1/document-types
    API->>DB: SELECT document_types + WorkflowDefinition có Status = Active cùng mã
    DB-->>API: Danh sách Loại hồ sơ + Quy trình phê duyệt đang kích hoạt
    API-->>UI: 200 OK (danh sách Loại hồ sơ & quy trình đang áp dụng)
    UI-->>QT: 2. Hiển thị danh sách (Hợp đồng, Phụ lục, Bảng giá, Bảng thanh toán...)

    alt Thêm mới hoặc cập nhật Loại hồ sơ (bước 3-7)
        QT->>UI: 3. Chọn "Thêm loại hồ sơ" hoặc chọn một loại để sửa
        UI-->>QT: 4. Form: mã loại, tên loại, tiền tố đánh số, thông tin bắt buộc,<br/>tệp bắt buộc khi gửi duyệt, cấu hình khi bị Từ chối, trạng thái
        QT->>UI: 5. Nhập thông tin, chọn hành vi khi bị Từ chối (Kết thúc / Cho sửa và gửi lại) → nhấn "Lưu"
        UI->>API: POST /api/v1/document-types hoặc PUT /api/v1/document-types/{id} (PUT kèm Version)
        activate API
        API->>DB: Kiểm tra tồn tại Code / NumberPrefix (loại trừ chính bản ghi khi sửa)
        API->>API: 6. Kiểm tra hợp lệ: trường bắt buộc, Code & NumberPrefix duy nhất,<br/>mã đã khóa thì không đổi
        alt Xung đột phiên bản khi sửa (optimistic locking)
            API-->>UI: 409 Conflict document_type.stale (vừa bị người khác cập nhật)
            UI-->>QT: Báo xung đột, tải lại dữ liệu mới
        else Dữ liệu không hợp lệ hoặc trùng mã / tiền tố (A6)
            API-->>UI: 400 Bad Request / 409 Conflict document_type.duplicate | code_locked (lỗi theo trường)
            UI-->>QT: Báo lỗi, giữ nguyên dữ liệu để sửa lại (quay lại bước 5)
        else Hợp lệ
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: lưu Loại hồ sơ + Nhật ký thao tác
                API->>DB: INSERT/UPDATE document_types (RequiredFields, RequiredAttachments,<br/>RejectionBehavior, Status, Version + 1)
                API->>DB: INSERT system_audit_logs (AuditLogInterceptor, cấu hình trước/sau)
                DB-->>API: Commit
            end
            API->>DB: Đọc lại Loại hồ sơ kèm quy trình đang kích hoạt
            alt Chưa có Quy trình phê duyệt đang kích hoạt (A7)
                API-->>UI: 200 OK / 201 Created (activeWorkflow = null)
                UI-->>QT: 7a. Lưu thành công & cảnh báo: chưa gửi duyệt được<br/>cho đến khi cấu hình và kích hoạt quy trình (UC-13, UC-20)
            else Đã có Quy trình phê duyệt đang kích hoạt
                API-->>UI: 200 OK / 201 Created (activeWorkflow có giá trị)
                UI-->>QT: 7b. Thông báo lưu thành công & cập nhật danh sách
            end
        end
        deactivate API
    end

    Note over QT,DB: Gắn và kích hoạt Quy trình phê duyệt cho Loại hồ sơ thực hiện ở UC-13 và UC-20.<br/>Thay đổi cấu hình không áp dụng ngược cho Hồ sơ đã tạo trước thời điểm lưu.
```

## Ghi chú đối chiếu đặc tả

- **Thông tin bắt buộc & cấu hình Từ chối:** Đặc tả UC-12 bước 4 liệt kê "danh sách tệp/hạng mục bắt buộc khi gửi duyệt", đồng thời PB-14 bổ sung "thông tin và tệp bắt buộc" và TASK-44 bổ sung "cấu hình khi bị Từ chối (kết thúc hay cho sửa và gửi lại)". Sơ đồ thể hiện đầy đủ cả ba nhóm cấu hình này trên `DocumentType` theo [ADR 0016](../adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md). Thông tin và tệp bắt buộc mới được khai báo, chưa áp dụng khi Gửi duyệt.
- **Liên kết Quy trình phê duyệt:** Danh sách hiển thị quy trình đang kích hoạt (`WorkflowDefinition` có `Status = Active`) của từng Loại hồ sơ; việc tạo phiên bản và kích hoạt quy trình nằm ở [UC-13](uc-13-configure-approval-workflow.md) và [UC-20](uc-20-activate-workflow-version.md).
- Cảnh báo A7 không là trường riêng: API trả `activeWorkflow = null` và giao diện hiện cảnh báo trên form và trong danh sách.
