# [UC-13] Cấu hình quy trình phê duyệt (Sequence Diagram)

- **Actor**: Quản trị hệ thống
- **Mục tiêu**: Tạo mới (trống hoặc sao chép từ phiên bản đã có), sửa hoặc xóa phiên bản Nháp (`Draft`) của Quy trình phê duyệt (`WorkflowDefinition`) gắn với một Loại hồ sơ (`DocumentType`), đảm bảo sửa quy trình không ảnh hưởng đến các Hồ sơ đang duyệt theo phiên bản cũ (PB-15).
- **Ràng buộc chính**:
  - Loại hồ sơ cần cấu hình phải đã tồn tại (UC-12) và đang sử dụng: Loại hồ sơ Ngừng sử dụng chỉ xem được phiên bản cũ, không tạo phiên bản mới.
  - Mỗi Loại hồ sơ có tối đa **một** phiên bản Quy trình phê duyệt đang kích hoạt (`Active`) tại một thời điểm (UC-13, [UC-20](uc-20-activate-workflow-version.md)).
  - Chỉ phiên bản ở trạng thái **Nháp** (`Draft`) mới được sửa hoặc xóa (UC-13 A3.1, A3.2). Phiên bản **Đang kích hoạt** (`Active`) hoặc **Ngừng sử dụng** (`Inactive` / đã từng dùng) không được sửa trực tiếp; muốn thay đổi phải tạo phiên bản Nháp mới (đảm bảo Lượt duyệt đang chạy giữ nguyên `WorkflowDefinitionId` cũ).
  - Phiên bản hợp lệ khi lưu bước (UC-14) và khi kích hoạt (UC-20) phải có ít nhất một Bước duyệt (`WorkflowStep`), `OrderNo` liên tục từ 1, và mỗi bước xác định được ít nhất một Người dùng đang hoạt động theo **một Vai trò** hoặc **một Người dùng cụ thể** ([ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md)).
  - Ghi `SystemAuditLog` với dữ liệu trước/sau trong cùng transaction.
- **Đặc tả**: [UC-13 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-15, [UC-14](uc-14-configure-approval-steps.md), [UC-20](uc-20-activate-workflow-version.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md).
- **Triển khai**: TASK-54 (#175).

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

    QT->>UI: 1. Chọn "Cấu hình quy trình phê duyệt" & chọn Loại hồ sơ
    UI->>API: GET /api/v1/workflows?documentType={documentType}
    API->>DB: SELECT WorkflowDefinitions + WorkflowSteps<br/>WHERE DocumentType = @documentType ORDER BY VersionNumber DESC
    DB-->>API: Danh sách phiên bản (Draft, Active, Inactive)
    API-->>UI: 200 OK (danh sách phiên bản quy trình)
    UI-->>QT: 2. Hiển thị các phiên bản quy trình và trạng thái

    alt Tạo phiên bản mới hoặc sửa phiên bản Nháp (bước 3-8, A3.1)
        alt Tạo phiên bản mới (tạo trống hoặc sao chép từ phiên bản đã có)
            QT->>UI: 3. Chọn "Tạo phiên bản mới" (tùy chọn nguồn sao chép)
            QT->>UI: 4. Nhập tên và mô tả quy trình
            UI->>API: POST /api/v1/workflows {DocumentType, Name, Description?, SourceWorkflowId?}
            activate API
            API->>DB: SELECT DocumentType (kiểm tra tồn tại, Status = 'Active') & MAX(VersionNumber)
            opt Có SourceWorkflowId
                API->>DB: SELECT WorkflowSteps của phiên bản nguồn để sao chép (không nhập mô tả thì lấy mô tả của bản nguồn)
            end
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: tạo phiên bản Nháp + Nhật ký thao tác
                API->>DB: INSERT WorkflowDefinitions (Status = 'Draft', VersionNumber = max + 1) + Steps (nếu sao chép)
                API->>DB: INSERT SystemAuditLogs (Action = 'CreateWorkflowDefinition', EntityType = 'WorkflowDefinition')
                DB-->>API: Commit
            end
            alt Loại hồ sơ không tồn tại hoặc Ngừng sử dụng, tên rỗng, mô tả quá 1000 ký tự, nguồn khác Loại hồ sơ
                API-->>UI: 400 Bad Request (lỗi theo trường)
            else Trùng VersionNumber do tạo đồng thời
                API-->>UI: 409 Conflict (workflow.version_taken)
            end
            API-->>UI: 201 Created (phiên bản Nháp mới)
            deactivate API
        else Chọn phiên bản đã có để sửa (A3.1)
            QT->>UI: Chọn một phiên bản quy trình
            alt Phiên bản đang Active hoặc Inactive (đã từng dùng)
                UI-->>QT: Chỉ cho xem, không cho sửa trực tiếp, gợi ý "Tạo phiên bản mới" (bước 3)
            else Phiên bản ở trạng thái Nháp (Draft)
                UI-->>QT: Mở màn hình soạn thảo phiên bản Nháp
            end
        end

        Note over QT,DB: 5. Khai báo, thêm/sửa/xóa/sắp xếp các Bước duyệt và người xử lý (include UC-14)
        QT->>UI: 6. Cập nhật tên/mô tả phiên bản Nháp & nhấn "Lưu"
        UI->>API: PUT /api/v1/workflows/{workflowId} {Name, Description, Version}
        activate API
        API->>DB: SELECT WorkflowDefinition (kiểm tra Status = 'Draft' & Version)
        alt Xung đột phiên bản hoặc không còn ở trạng thái Nháp (A3.1)
            API-->>UI: 409 Conflict (workflow.not_draft / workflow.stale)
            UI-->>QT: Báo xung đột, tải lại danh sách phiên bản
        else Tên rỗng hoặc quá 200 ký tự, mô tả quá 1000 ký tự
            API-->>UI: 400 Bad Request (lỗi theo trường)
        else Hợp lệ
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: cập nhật phiên bản Nháp + Nhật ký thao tác
                API->>DB: UPDATE WorkflowDefinitions (Name, Description, Version = Version + 1)
                API->>DB: INSERT SystemAuditLogs (Action = 'UpdateWorkflowDefinition', trước/sau)
                DB-->>API: Commit
            end
            API-->>UI: 200 OK (chi tiết phiên bản & các bước)
            UI-->>QT: 8. Thông báo lưu thành công & hiển thị danh sách các bước
        end
        deactivate API
    else Xóa phiên bản Nháp (A3.2)
        QT->>UI: Chọn xóa một phiên bản & xác nhận
        UI->>API: DELETE /api/v1/workflows/{workflowId}
        activate API
        API->>DB: SELECT WorkflowDefinition (kiểm tra Status)
        alt Phiên bản không ở trạng thái Nháp (Active / Inactive)
            API-->>UI: 409 Conflict (workflow.not_draft)
            UI-->>QT: Báo lỗi, không xóa
        else Phiên bản đang Nháp
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: xóa phiên bản Nháp + Nhật ký thao tác
                API->>DB: DELETE WorkflowSteps & WorkflowDefinition
                API->>DB: INSERT SystemAuditLogs (Action = 'DeleteWorkflowDefinition', thông tin phiên bản)
                DB-->>API: Commit
            end
            API-->>UI: 204 No Content
            UI-->>QT: Cập nhật lại danh sách phiên bản
        end
        deactivate API
    else Kích hoạt phiên bản (A3.3)
        Note over QT,DB: Chuyển sang UC-20 Kích hoạt phiên bản quy trình (uc-20-activate-workflow-version.md).<br/>Hồ sơ đang duyệt giữ nguyên WorkflowDefinitionId cũ, hồ sơ gửi mới áp dụng phiên bản vừa kích hoạt.
    end
```

## Ghi chú đối chiếu đặc tả

- **Bao gồm UC-14 và chuyển tiếp UC-20:** Phần khai báo chi tiết từng Bước duyệt (thêm, sửa, xóa, kéo thả thứ tự, gán Vai trò hoặc Người dùng) nằm ở [UC-14](uc-14-configure-approval-steps.md); phần kích hoạt phiên bản Nháp sang Đang kích hoạt (kèm ngừng bản cũ cùng transaction) nằm ở [UC-20](uc-20-activate-workflow-version.md).
- **Quy tắc người xử lý ở bước 7:** Đặc tả UC-14 dùng "người dùng cụ thể hoặc người đứng đầu phòng ban", còn [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md) và code module Phê duyệt cho phép **một Vai trò** hoặc **một Người dùng cụ thể**. Sơ đồ giữ thống nhất theo ADR 0006 (kiểm tra mỗi bước ra được ít nhất một Người dùng đang hoạt động).
- **Kiểm tra bước ở bước 7:** TASK-54 chỉ kiểm tra tên và mô tả khi lưu, vì phiên bản tạo trống chưa có bước cho tới khi khai báo ở UC-14 (TASK-55). Kiểm tra đủ bước và Người duyệt nằm ở lưu bước (UC-14) và kích hoạt (UC-20).
- Đường dẫn API và tên action nhật ký đúng theo code TASK-54 (`WorkflowsController`, `AuditLogInterceptor`). Màn hình: `/quy-trinh-phe-duyet`.
