# [UC-19] Hủy hợp đồng (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh (Người phụ trách Hợp đồng)
- **Mục tiêu**: Dừng Hợp đồng chưa kết thúc bằng cách chuyển sang trạng thái **Đã hủy** (`Cancelled`) kèm lý do bắt buộc, tuyệt đối không xóa cứng dữ liệu (CTR-06, PB-21). Nếu Hợp đồng đang **Chờ duyệt**, đóng luôn Lượt duyệt đang chạy trong cùng transaction ([ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md)).
- **Ràng buộc chính**:
  - **Quyền & Người phụ trách**: Cần quyền `Contract.Cancel` (`Identity/Permissions.cs`) và chỉ Người phụ trách (`CreatedBy == currentUser.Id`) mới được hủy.
  - **CTR-06 & PB-21**: Hợp đồng Hiệu lực (`Active`) không được xóa, chỉ chuyển `Cancelled`. Các trạng thái được phép hủy gồm: Nháp (`Draft`), **Chờ duyệt** (`PendingApproval`), Yêu cầu sửa (`RevisionRequested`), Đã duyệt (`Approved`), Hiệu lực (`Active`) (theo UC-19 và `CONTEXT.md`).
  - **Trạng thái kết thúc (A2.1, A2.2, PB-21)**: Hợp đồng Hết hạn (`Expired`) hoặc Đã hủy (`Cancelled`) không hủy được (ẩn nút, chỉ xem); Hợp đồng Từ chối (`Rejected`) đã kết thúc quy trình nên không cần hủy. **Đã hủy** là trạng thái kết thúc, không quay về Nháp và không khôi phục.
  - **Bắt buộc lý do (A4.1, PB-21)**: Phải nhập lý do hủy trước khi xác nhận.
  - **Optimistic locking (A5)**: Kiểm tra cột `Version` khi cập nhật; nếu Hợp đồng vừa bị người khác xử lý (ví dụ vừa được phê duyệt hoặc vừa hết hạn) → `409 Conflict` và tải lại dữ liệu mới nhất.
  - **ADR 0005**: Khi hủy Hợp đồng đang `PendingApproval`, đóng `ApprovalInstance` đang `Running` trong cùng transaction và thông báo người xử lý bước hiện tại.
  - **PAY-01 & ADR 0013**: Hợp đồng Đã hủy không dùng được để tạo Phụ lục, tạo Bảng giá, ghi nhận Sản lượng hay lập Bảng thanh toán mới; `ContractLifecycleJob` bỏ qua Hợp đồng Đã hủy (và chuyển các Phụ lục Đã duyệt/Hiệu lực của Hợp đồng gốc Đã hủy sang Hết hạn).
- **Đặc tả & Thiết kế**: [UC-19 trong docs/suc/suc17-32.md](../suc/suc17-32.md), PB-21, CTR-06, PAY-01, [CONTEXT.md](../../CONTEXT.md), [ADR 0003](../adr/0003-gop-submitted-va-under-review.md), [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0013](../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ContractsController.cs](../../backend/src/Qtkd.Api/Contracts/ContractsController.cs), [Permissions.cs](../../backend/src/Qtkd.Api/Identity/Permissions.cs), [ContractLifecycle.cs](../../backend/src/Qtkd.Api/Contracts/ContractLifecycle.cs).
- **Triển khai**: TASK-59 (#180, `ContractsController.Cancel` tại `POST /api/v1/contracts/{id}/cancel`, test `AddendumEditAndCancelContractTests`, dùng chung với hủy Phụ lục ở [UC-26](uc-26-edit-cancel-addendum.md)).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKD as Nhân viên Kinh doanh<br/>(Người phụ trách)
    participant UI as Giao diện Web (Frontend)
    participant Ctrl as ContractsController
    participant ApprovalSvc as ApprovalService<br/>(Module Phê duyệt)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Outbox as Outbox / Notification Service
    end

    NVKD->>UI: 1. Mở chi tiết Hợp đồng
    UI->>Ctrl: GET /api/v1/contracts/{id}
    Ctrl->>DB: SELECT Contract (Status, Version, CreatedBy)<br/>+ kiểm tra hồ sơ liên quan (Phụ lục chưa hoàn tất, Bảng giá đang áp dụng,<br/>kỳ sản lượng chưa khóa, bảng thanh toán chưa phát hành)
    DB-->>Ctrl: Thông tin Hợp đồng, Version và cảnh báo hồ sơ liên quan
    Ctrl-->>UI: 200 OK (dữ liệu, Version, canCancel theo Status + quyền Contract.Cancel + Người phụ trách, cảnh báo)

    alt 2. Hợp đồng đã Hết hạn (Expired) hoặc Đã hủy (Cancelled) (A2.1, PB-21)
        UI-->>NVKD: Ẩn nút "Hủy hợp đồng", chỉ cho xem
    else Hợp đồng đã Từ chối (Rejected) (A2.2)
        UI-->>NVKD: Không cần hủy (đã kết thúc quy trình), gợi ý tạo bản chỉnh sửa (UC-15)
    else Hợp đồng ở Nháp, Chờ duyệt, Yêu cầu sửa, Đã duyệt hoặc Hiệu lực
        NVKD->>UI: Chọn "Hủy hợp đồng"

        opt 3. Có hồ sơ đang gắn với Hợp đồng (Phụ lục chưa hoàn tất, Bảng giá đang áp dụng, kỳ sản lượng chưa khóa, bảng thanh toán chưa phát hành)
            UI-->>NVKD: Hiển thị cảnh báo các hồ sơ liên quan (chỉ cảnh báo, không tự hủy Phụ lục)
        end

        opt Có Phiên ký đang hoạt động (A3 — UC-16, UC-18)
            UI-->>NVKD: Yêu cầu hủy Phiên ký trước (UC-18) rồi mới cho hủy Hợp đồng
        end

        NVKD->>UI: 4. Nhập lý do hủy & nhấn xác nhận (hoặc chọn Hủy thao tác)
        alt Hủy thao tác (A4.2)
            UI-->>NVKD: Đóng hộp thoại, Hợp đồng giữ nguyên trạng thái
        else Không nhập lý do (A4.1, PB-21)
            UI-->>NVKD: Không cho xác nhận, yêu cầu nhập lý do
        else Có lý do hợp lệ
            UI->>Ctrl: POST /api/v1/contracts/{id}/cancel<br/>{Reason, Version}
            activate Ctrl

            Note over Ctrl: Kiểm tra quyền Contract.Cancel, tồn tại (404),<br/>Người phụ trách CreatedBy == currentUser.Id (403),<br/>Reason không rỗng (400), Status thuộc nhóm được hủy (409 nếu không)

            rect rgb(240, 248, 255)
                Note over Ctrl,DB: Transaction (CTR-06, ADR 0005, A5):<br/>Kiểm tra Version + Chuyển Cancelled + Đóng Lượt duyệt (nếu Chờ duyệt) + Nhật ký & Outbox

                Ctrl->>DB: BeginTransaction
                Ctrl->>DB: 5. UPDATE Contracts SET Status = 'Cancelled', Version = Version + 1, UpdatedAt = now()<br/>WHERE Id = @id AND Version = @version<br/>(Optimistic locking, không DELETE dữ liệu - CTR-06, PB-21)
                DB-->>Ctrl: Số dòng cập nhật

                alt 0 dòng cập nhật: Hợp đồng vừa bị người khác xử lý, vd. vừa được phê duyệt (A5)
                    Ctrl->>DB: Rollback
                    Ctrl-->>UI: 409 Conflict (VersionConflict / trạng thái mới)
                    UI->>Ctrl: GET /api/v1/contracts/{id}
                    Ctrl-->>UI: Dữ liệu mới nhất
                    UI-->>NVKD: Thông báo trạng thái mới của Hợp đồng & hiển thị dữ liệu mới nhất
                else 1 dòng cập nhật
                    opt Trạng thái trước khi hủy là Chờ duyệt (PendingApproval) (ADR 0005)
                        Ctrl->>ApprovalSvc: Đóng Lượt duyệt (ApprovalInstance) đang Running của Hợp đồng
                        ApprovalSvc->>DB: UPDATE approval_instances SET Status = 'Cancelled', CompletedAtUtc = now()<br/>& đóng bước đang InProgress
                    end

                    Ctrl->>DB: 6. INSERT system_audit_logs (Action = 'CancelContract',<br/>StatusBefore, StatusAfter = 'Cancelled', Note = Reason)

                    alt Trạng thái trước khi hủy là Chờ duyệt
                        Ctrl->>DB: INSERT outbox_events (thông báo cho Người duyệt ở bước hiện tại)
                    else Trạng thái trước khi hủy là Hiệu lực
                        Ctrl->>DB: INSERT outbox_events (thông báo cho Khai thác và Kế toán)
                    end

                    Ctrl->>DB: SaveChanges & Commit
                    Ctrl-->>UI: 200 OK (Hợp đồng Đã hủy)
                    UI-->>NVKD: 7. Thông báo hủy Hợp đồng thành công
                end
            end
            deactivate Ctrl

            par Gửi thông báo bất đồng bộ qua Outbox (APR-07)
                Outbox->>DB: Đọc outbox_events chưa xử lý & gửi thông báo cho các bên liên quan
                Outbox->>DB: Đánh dấu sự kiện Outbox đã xử lý (lỗi gửi giữ lại thử lại)
            end
        end
    end

    Note over NVKD,DB: Đã hủy là trạng thái kết thúc, không quay về Nháp hoặc khôi phục.<br/>Hợp đồng Đã hủy không dùng được để tạo Phụ lục, Bảng giá, ghi Sản lượng, lập Bảng thanh toán (PAY-01).<br/>ContractLifecycleJob bỏ qua Hợp đồng Đã hủy và hết hạn các Phụ lục Đã duyệt/Hiệu lực của Hợp đồng gốc đó.
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ trạng thái theo `CONTEXT.md`**: "Hủy" trong UC-19 là **Đã hủy** (`Cancelled`), "Hết hiệu lực" là **Hết hạn** (`Expired`), "Có hiệu lực" là **Hiệu lực** (`Active`), "Đã phê duyệt" là **Đã duyệt** (`Approved`), "Yêu cầu chỉnh sửa" là **Yêu cầu sửa** (`RevisionRequested`).
- **Tạo bản chỉnh sửa từ Hợp đồng Từ chối (UC-19 A2.2)**: chức năng sao chép Hợp đồng Từ chối thành bản Nháp mới (nhắc ở UC-15 A2.3) đang hoãn ([deferred.md](../deferred.md)).
- **Phiên ký đang hoạt động (UC-19 A3)**: `ContractsController.Cancel` (TASK-59) đã kiểm tra và chặn hủy (`409 Conflict`, `ActiveSigningSession`) khi Hợp đồng đang có Phiên ký ở trạng thái Chờ gửi ký hoặc Đang ký.
- **Hủy Hợp đồng gốc khi còn Phụ lục chưa hoàn tất**: theo UC-19 bước 3, hệ thống chỉ cảnh báo để Người phụ trách biết, không tự hủy Phụ lục; `ContractLifecycleJob` sẽ tự chuyển Phụ lục Đã duyệt/Hiệu lực sang Hết hạn khi chạy tác vụ theo ngày (`ContractLifecycle.cs`, ADR 0013).
- **Cảnh báo hồ sơ liên quan (bước 3)**: TASK-59 đã triển khai `POST /api/v1/contracts/{id}/cancel` và cảnh báo Phụ lục chưa kết thúc cùng Bảng giá đã duyệt/đang áp dụng (`relatedWarnings`); cảnh báo Kỳ sản lượng chưa khóa và Bảng thanh toán chưa phát hành bổ sung ở Sprint 4 ([deferred.md](../deferred.md)).
