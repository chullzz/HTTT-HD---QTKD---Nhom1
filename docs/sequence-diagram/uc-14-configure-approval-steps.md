# [UC-14] Khai báo bước duyệt và người xử lý (Sequence Diagram)

- **Actor**: Quản trị hệ thống
- **Mục tiêu**: Thêm, sửa, xóa và sắp xếp Bước duyệt của một phiên bản Quy trình phê duyệt đang Nháp (UC-13). Mỗi bước chỉ định người được xử lý (PB-16).
- **Ràng buộc chính**:
  - Chỉ sửa bước của phiên bản Nháp. Phiên bản đang kích hoạt hoặc đã từng dùng thì phải tạo phiên bản mới (UC-13 A3.1). Vì vậy Lượt duyệt đang chạy không đổi.
  - Người xử lý của bước là **một Vai trò** hoặc **một Người dùng cụ thể**, đúng một trong hai ([ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md), `WorkflowStep.ApproverRoleCode` / `ApproverUserId`).
  - Lưu bước khi quy tắc chỉ ra được ít nhất một Người dùng đang hoạt động. Khi Lượt duyệt vào bước, danh sách Người duyệt được chốt và trừ người gửi (ADR 0006).
  - Mọi bước cho đủ ba hành động Đồng ý, Yêu cầu sửa, Từ chối; giới hạn hành động theo bước (UC-14 bước 4) đang hoãn ([deferred.md](../deferred.md), mục Phê duyệt). Nhận xét bắt buộc khi Yêu cầu sửa hoặc Từ chối (APR-03).
  - Khi bị Từ chối, hồ sơ kết thúc hay được sửa và gửi lại do **Loại hồ sơ** quyết định (ADR 0004, ADR 0009, đề xuất ADR của TASK-44), không cấu hình theo bước.
  - Ghi nhật ký với cấu hình trước/sau: `AuditLogInterceptor` ghi `CreateWorkflowStep`, `UpdateWorkflowStep`, `DeleteWorkflowStep`; đổi thứ tự ghi `ReorderWorkflowSteps` trên phiên bản kèm thứ tự bước trước/sau.
- **Đặc tả**: [UC-14 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-16, [UC-13](../suc/suc01-16.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0006](../adr/0006-nguoi-duyet-chot-khi-vao-buoc-tu-nhan-xu-ly.md).
- **Triển khai**: TASK-55 (#176): `WorkflowStepsController`, màn hình `/quy-trinh-phe-duyet`, test `WorkflowStepApiTests`. Phiên bản Quy trình ở TASK-54 (#175), TASK-56 (#177).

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

    QT->>UI: Mở phiên bản Quy trình đang soạn (UC-13)
    UI->>API: GET /api/v1/workflows/{workflowId}
    API->>DB: SELECT WorkflowDefinition + WorkflowSteps ORDER BY OrderNo
    DB-->>API: Phiên bản và các bước
    API-->>UI: 200 OK (trạng thái phiên bản, các bước, version)

    UI->>API: GET /api/v1/workflows/approver-options
    API-->>UI: 200 OK (Vai trò kèm số người duyệt được, Người dùng kèm CanApprove)

    alt Phiên bản không ở Nháp
        UI-->>QT: Chỉ xem, gợi ý "Tạo phiên bản mới" (UC-13)
    else Phiên bản Nháp
        alt Thêm hoặc sửa bước (bước 1, A1.1)
            QT->>UI: 1. Chọn "Thêm bước" hoặc chọn một bước để sửa
            UI-->>QT: 2. Form: tên bước, người xử lý (Vai trò hoặc Người dùng). Bước mới thêm vào cuối
            QT->>UI: 3-5. Chọn Vai trò hoặc Người dùng → "Lưu bước"
            UI->>API: POST /api/v1/workflows/{workflowId}/steps hoặc PUT .../steps/{stepId} (+ version)
            activate API
            API->>DB: SELECT phiên bản (Status, Version)
            API->>DB: Đếm Người dùng đang hoạt động theo quy tắc (giữ Vai trò, hoặc đúng Người dùng được chọn)
            API->>API: 6. Kiểm tra: tên không rỗng, đúng một trong Vai trò / Người dùng, quy tắc ra ít nhất một Người dùng<br/>không bị khóa và có quyền duyệt (cùng điều kiện engine dùng khi chốt Người duyệt)
            alt Phiên bản không còn Nháp hoặc đã bị người khác sửa
                API-->>UI: 409 Conflict
                UI-->>QT: Báo xung đột, tải lại phiên bản
            else Quy tắc không ra Người dùng hợp lệ (A6)
                API-->>UI: 400 Bad Request (ví dụ Vai trò chưa có ai, Người dùng đã bị khóa)
                UI-->>QT: Báo lỗi, quay lại bước 3
            else Dữ liệu không hợp lệ
                API-->>UI: 400 Bad Request (lỗi theo trường)
                UI-->>QT: Đánh dấu lỗi, giữ dữ liệu
            else Hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: lưu bước + Version phiên bản + Nhật ký thao tác
                    API->>DB: INSERT/UPDATE WorkflowSteps, UPDATE WorkflowDefinition (Version + 1)
                    API->>DB: INSERT SystemAuditLogs (CreateWorkflowStep / UpdateWorkflowStep, trước/sau)
                    DB-->>API: Commit
                end
                API-->>UI: 200 OK (danh sách bước mới)
                UI-->>QT: 7. Hiện lại các bước theo thứ tự
            end
            deactivate API
        else Xóa bước (A1.1)
            QT->>UI: Chọn xóa một bước, xác nhận
            UI->>API: DELETE /api/v1/workflows/{workflowId}/steps/{stepId}?version=
            API->>DB: Xóa bước, đánh lại OrderNo các bước còn lại, ghi nhật ký
            API-->>UI: 200 OK (danh sách bước mới)
        else Đổi thứ tự (A1.2)
            QT->>UI: Bấm "Lên" / "Xuống" ở một bước
            UI->>API: PUT /api/v1/workflows/{workflowId}/steps/order (danh sách id theo thứ tự + version)
            API->>DB: Cập nhật OrderNo liên tục từ 1, ghi nhật ký ReorderWorkflowSteps
            API-->>UI: 200 OK (danh sách bước mới), hoặc 400 nếu danh sách không đúng các bước hiện có
        else Hủy thêm bước (A5)
            QT->>UI: Đóng form
            UI-->>QT: Danh sách bước không đổi
        end
    end

    Note over QT,DB: Phiên bản có ít nhất một bước mới kích hoạt được (UC-20). Bước không cấu hình hành vi khi bị Từ chối,<br/>hồ sơ đi theo cấu hình của Loại hồ sơ (TASK-44)
```

## Ghi chú đối chiếu đặc tả

- **Người xử lý của bước khác UC-14.** UC-14 bước 3 cho chọn "một người dùng cụ thể hoặc người đứng đầu phòng ban", và ghi chú "mỗi bước chỉ giao cho đúng một người". Sơ đồ theo ADR 0006 và code đang chạy: chọn Vai trò hoặc Người dùng; mọi người giữ Vai trò đều thấy Hồ sơ, ai xử lý trước thì bước hoàn thành. ADR là ràng buộc của dự án nên sơ đồ theo ADR. Đặc tả UC-14 cần sửa cho khớp, đã ghi trong `docs/deferred.md`.
- **Hành vi khi bị Từ chối.** PB-16 có tiêu chí "chọn được khi bị từ chối thì kết thúc hay trả về sửa", còn UC-14 bước 4 ghi đây không phải tùy chọn cấu hình. Sơ đồ đặt lựa chọn này ở Loại hồ sơ, theo ghi chú của TASK-44 (khái quát ADR 0009), không đặt ở từng bước.
- **Hành động cho phép theo bước** (UC-14 bước 4): engine cho cả ba hành động ở mọi bước. TASK-55 không làm giới hạn theo bước; việc này hoãn, ghi ở `docs/deferred.md` mục Phê duyệt.
- **Đổi thứ tự** (UC-14 A1.2): đặc tả ghi kéo thả, màn hình dùng nút Lên/Xuống; API nhận cả danh sách thứ tự nên đổi sang kéo thả không cần sửa API.
- **Đánh lại thứ tự**: chỉ mục duy nhất (phiên bản, `OrderNo`) không hoãn được tới cuối lệnh, nên API đổi `OrderNo` sang số âm tạm rồi gán 1..n trong cùng transaction.
- Đường dẫn API đúng theo code TASK-55.
