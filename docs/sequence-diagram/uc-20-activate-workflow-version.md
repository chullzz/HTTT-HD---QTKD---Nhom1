# [UC-20] Kích hoạt phiên bản quy trình (Sequence Diagram)

- **Actor**: Quản trị hệ thống (mở rộng [UC-13] Cấu hình quy trình phê duyệt)
- **Mục tiêu**: Kích hoạt một phiên bản Quy trình phê duyệt (`WorkflowDefinition`) đang ở trạng thái Nháp (`Draft`); chuyển phiên bản đang kích hoạt trước đó (nếu có) sang Ngừng sử dụng (`Inactive`). Hồ sơ gửi trình duyệt sau thời điểm kích hoạt đi theo phiên bản mới (`UC-03`), còn các hồ sơ đang duyệt tiếp tục theo phiên bản cũ đã gắn lúc gửi duyệt (PB-22).
- **Ràng buộc chính**:
  - Chỉ kích hoạt được phiên bản ở trạng thái Nháp (`Draft`). Phiên bản đang kích hoạt hoặc ngừng sử dụng muốn dùng lại phải sao chép thành phiên bản Nháp mới (UC-13, UC-20 A3).
  - Trước khi kích hoạt phải kiểm tra lại toàn bộ cấu hình: có ít nhất 1 Bước duyệt, `OrderNo` liên tục từ 1, và mỗi bước xác định được ít nhất một Người dùng đang hoạt động có quyền phê duyệt theo **một Vai trò** hoặc **một Người dùng cụ thể** ([ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), UC-20 A4).
  - Kích hoạt phiên bản mới và ngừng sử dụng phiên bản cũ diễn ra **trong cùng một transaction**, kèm ghi `SystemAuditLog` với phiên bản trước/sau.
  - Hồ sơ đang chạy (`ApprovalInstance.Status = Running`) giữ nguyên `WorkflowDefinitionId` của phiên bản lúc gửi duyệt; hồ sơ gửi mới (`UC-03`) đọc `WorkflowDefinition` có `Status = Active` của Loại hồ sơ tương ứng.
- **Đặc tả**: [UC-20 trong docs/suc/suc17-32.md](../suc/suc17-32.md), PB-22, [UC-13](../suc/suc01-16.md), [UC-14](../suc/suc01-16.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md).
- **Triển khai**: TASK-57 (#178). Trạng thái phiên bản (`WorkflowDefinition.Status`: `Draft`, `Active`, `Inactive`) và ràng buộc tối đa một bản `Active` trên mỗi Loại hồ sơ có từ TASK-56 (#177); tạo phiên bản Nháp ở TASK-54 (#175).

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

    QT->>UI: 1. Mở "Cấu hình quy trình phê duyệt" & chọn Loại hồ sơ (UC-13)
    UI->>API: GET /api/v1/workflows?documentType={documentType}
    API->>DB: SELECT WorkflowDefinitions + WorkflowSteps ORDER BY VersionNumber DESC
    DB-->>API: Danh sách phiên bản (Draft, Active, Inactive)
    API-->>UI: 200 OK (Danh sách phiên bản & trạng thái)
    UI-->>QT: 2. Hiển thị các phiên bản quy trình và trạng thái

    QT->>UI: 3. Chọn một phiên bản Nháp & nhấn "Kích hoạt"
    UI->>API: GET /api/v1/workflows/{workflowId}/activation-preview
    activate API
    API->>DB: SELECT phiên bản chọn + các WorkflowStep
    API->>DB: Kiểm tra mỗi bước: có >= 1 Người dùng đang hoạt động có quyền duyệt (theo Role hoặc UserId)
    API->>DB: SELECT phiên bản đang Active của cùng DocumentType (nếu có)<br/>& COUNT(*) ApprovalInstances WHERE WorkflowDefinitionId = @OldId AND Status = 'Running'
    DB-->>API: Kết quả kiểm tra, so sánh bước & số hồ sơ đang duyệt theo bản cũ
    deactivate API

    alt Phiên bản không ở trạng thái Nháp (UC-20 A3)
        API-->>UI: 400 Bad Request / 409 Conflict (Chỉ kích hoạt được phiên bản Nháp)
        UI-->>QT: Thông báo lỗi, gợi ý sao chép thành phiên bản Nháp mới (UC-13)
    else Cấu hình bước không hợp lệ (UC-20 A4: 0 bước, OrderNo gián đoạn, bước không có Người duyệt hợp lệ)
        API-->>UI: 400 Bad Request (Chi tiết bước bị lỗi cấu hình)
        UI-->>QT: Chỉ ra bước lỗi, yêu cầu sửa ở UC-14 trước khi kích hoạt
    else Cấu hình hợp lệ
        API-->>UI: 200 OK (Dữ liệu so sánh với bản đang kích hoạt + số Lượt duyệt đang chạy ở bản cũ)
        alt Chưa có phiên bản nào đang kích hoạt (Kích hoạt lần đầu - UC-20 A2)
            UI-->>QT: 5a. Hiển thị xác nhận kích hoạt phiên bản mới
        else Đã có phiên bản đang kích hoạt
            UI-->>QT: 5b. Hiển thị so sánh các bước & số hồ sơ đang duyệt theo bản cũ (không bị ảnh hưởng)
        end

        alt Quản trị hệ thống hủy thao tác (UC-20 A6)
            QT->>UI: Chọn "Hủy"
            UI-->>QT: Đóng hộp thoại, giữ nguyên trạng thái các phiên bản
        else Xác nhận kích hoạt (bước 6)
            QT->>UI: 6. Xác nhận kích hoạt phiên bản mới
            UI->>API: POST /api/v1/workflows/{workflowId}/activate {Version}
            activate API

            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: Ngừng bản cũ + Kích hoạt bản mới + Nhật ký thao tác
                API->>DB: SELECT WorkflowDefinition (kiểm tra Status = 'Draft' & Version khớp)
                alt Xung đột phiên bản / không còn ở Nháp
                    API-->>UI: 409 Conflict (Phiên bản vừa bị thay đổi, vui lòng tải lại)
                else Hợp lệ
                    API->>DB: Kiểm tra lại điều kiện hợp lệ các bước (ADR 0006)
                    opt Có phiên bản đang Active của cùng DocumentType
                        API->>DB: UPDATE WorkflowDefinitions SET Status = 'Inactive' WHERE Id = @OldId
                    end
                    API->>DB: UPDATE WorkflowDefinitions SET Status = 'Active' WHERE Id = @WorkflowId
                    API->>DB: INSERT INTO SystemAuditLogs (Action = 'ActivateWorkflowVersion',<br/>EntityType = 'WorkflowDefinition', trước/sau phiên bản)
                    DB-->>API: Commit
                end
            end

            API-->>UI: 200 OK (Phiên bản mới đang kích hoạt)
            deactivate API
            UI-->>QT: 7. Thông báo kích hoạt thành công & cập nhật danh sách phiên bản
        end
    end

    Note over QT,DB: Tác động lên Lượt duyệt (PB-22):<br/>- Hồ sơ đang duyệt (ApprovalInstance.Status = 'Running') giữ nguyên WorkflowDefinitionId cũ đến khi kết thúc.<br/>- Hồ sơ gửi duyệt mới (UC-03) truy vấn WorkflowDefinition có Status = 'Active' → chạy theo phiên bản mới.
```

## Ghi chú đối chiếu đặc tả

- **Điều kiện người xử lý ở bước 4 (UC-20) so với ADR 0006:** Đặc tả UC-20 bước 4 viết "mỗi bước xác định được đúng một người xử lý đang hoạt động", còn [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md) và code module Phê duyệt cho phép bước chỉ định **một Vai trò** hoặc **một Người dùng cụ thể**. Sơ đồ áp dụng theo ADR 0006: kiểm tra quy tắc của bước ra được ít nhất một Người dùng đang hoạt động có quyền quyết định phê duyệt.
- **Tài liệu liên quan:** Bước tạo/sửa phiên bản Nháp xem [UC-14](uc-14-configure-approval-steps.md); lúc áp dụng phiên bản mới khi gửi duyệt xem [UC-03](uc-03-submit-document.md).
