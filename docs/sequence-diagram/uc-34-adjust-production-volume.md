# [UC-34] Điều chỉnh sản lượng khi kỳ chưa khóa (Sequence Diagram)

- **Actor**: Nhân viên Khai thác (Trưởng phòng Khai thác cũng thực hiện được vì Vai trò cấp trên chứa đủ Quyền cần thiết theo `CONTEXT.md`).
- **Mục tiêu**: Chỉnh sửa số lượng hoặc thông tin chứng từ của một bản ghi Sản lượng (`ProductionVolume`) khi Kỳ sản lượng (`ProductionPeriod`) chưa khóa (`IsLocked = false`), bắt buộc ghi lý do điều chỉnh, lưu lại số cũ và số mới cùng Nhật ký thao tác bất biến (PB-36, PB-13).
- **Ràng buộc chính**:
  - **Chỉ sửa được khi kỳ chưa khóa** (PB-36, UC-34 bước 4 & A4): `ProductionPeriod.IsLocked = false`. Nếu kỳ đã khóa, từ chối chỉnh sửa và hướng dẫn dùng chức năng điều chỉnh sản lượng sau khóa kỳ ([UC-46](uc-46-adjust-locked-production-volume.md), dành cho Trưởng phòng Khai thác). Kiểm tra lại trong transaction bằng khóa hàng `production_periods` (`SELECT ... FOR UPDATE`) để chặn race condition khi Trưởng phòng vừa bấm Khóa kỳ (`UC-37`).
  - **Bắt buộc nhập lý do điều chỉnh** (PB-36, UC-34 A7a): `AdjustmentReason` không được rỗng hoặc chỉ chứa khoảng trắng.
  - **Kiểm tra dữ liệu hợp lệ** (UC-34 A7b): `Quantity >= 0`, chặn số âm. Cho phép sửa về 0 để bỏ dòng nhập nhầm mà vẫn giữ số cũ, lý do và nhật ký, vì hệ thống không có chức năng xóa dòng Sản lượng; cùng quy tắc với [UC-46](uc-46-adjust-locked-production-volume.md). Ghi nhận mới ([UC-33](uc-33-record-production-volume.md)) vẫn yêu cầu `> 0`, thông tin chứng từ (`DocumentNumber`, `DocumentDate`, tệp đính kèm `Attachments`) hợp lệ và phải có ít nhất một giá trị thay đổi. Không cho đổi Hợp đồng, Kỳ sản lượng hay Dịch vụ sang đối tượng khác (nếu nhập nhầm Dịch vụ/Kỳ thì điều chỉnh hoặc lập lại theo quy trình kiểm soát của nhóm).
  - **Lưu lại số cũ và số mới ở hai lớp** (PB-36, PB-13):
    1. Trên bản ghi `production_volumes`: ghi số lượng trước khi sửa vào `PreviousQuantity`, cập nhật `Quantity` bằng số mới, ghi `AdjustmentReason`, `AdjustedBy`, `AdjustedAt`.
    2. Trong bảng bất biến `system_audit_logs` cùng transaction: ghi `Action = 'AdjustProductionVolume'`, `ChangesJson` chứa cặp `before` / `after` (số cũ, số mới, chứng từ cũ/mới) và `Note = AdjustmentReason` để giữ trọn lịch sử khi một bản ghi bị điều chỉnh nhiều lần.
  - **Hủy kết quả đối soát khi sửa số liệu** (UC-34 A8): Nếu `ProductionPeriod.ReconciliationStatus` đang là **Chờ khách hàng đối soát** (`PendingCustomerReconciliation`) hoặc **Đã đồng ý** (`Agreed`), hủy kết quả/bản kê đối soát trước đó (vô hiệu `StatementVersion` theo UC-36 A5d), ghi vết vào `ReconciliationLog`, chuyển trạng thái sang **Chờ đối soát lại** (`PendingReReconciliation`) và nhắc Nhân viên gửi lại đối soát (`UC-36`).
- **Đặc tả & Schema**: [UC-34 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-36 (#159), [ProductionPeriod.cs](../../backend/src/Qtkd.Api/Operations/ProductionPeriod.cs), [ProductionVolume.cs](../../backend/src/Qtkd.Api/Operations/ProductionVolume.cs), [AuditLogInterceptor.cs](../../backend/src/Qtkd.Api/System/AuditLogInterceptor.cs).
- **Triển khai**: TASK-84 (#193). Luồng gọi liên kết từ xử lý cảnh báo: [UC-35 A6a](uc-35-validate-production-volume.md).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKT as Nhân viên Khai thác
    participant UI as Giao diện Web (Frontend)
    participant API as Operations API
    participant Storage as Lưu trữ tệp (AttachmentStorage)
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    NVKT->>UI: 1. Tìm bản ghi sản lượng theo Hợp đồng, Kỳ sản lượng, Dịch vụ
    UI->>API: GET /api/v1/production-volumes?contractId=...&periodId=...&serviceId=...
    activate API
    API->>API: Xác thực JWT & kiểm tra quyền Volume.View
    API->>DB: SELECT production_volumes JOIN production_periods theo bộ lọc
    DB-->>API: Danh sách bản ghi sản lượng khớp điều kiện
    API-->>UI: 200 OK (Danh sách bản ghi sản lượng)
    deactivate API

    alt Không tìm thấy bản ghi phù hợp (UC-34 A1)
        UI-->>NVKT: Thông báo không có dữ liệu sản lượng phù hợp, kết thúc
    else Tìm thấy bản ghi
        NVKT->>UI: Chọn bản ghi sản lượng cần xem chi tiết
        UI->>API: GET /api/v1/production-volumes/{volumeId}
        activate API
        API->>DB: SELECT ProductionVolume, ProductionPeriod (IsLocked, ReconciliationStatus) & thông tin Dịch vụ
        DB-->>API: Chi tiết bản ghi sản lượng & trạng thái Kỳ
        API-->>UI: 200 OK (Chi tiết sản lượng, chứng từ, PreviousQuantity, AdjustmentReason, IsLocked)
        deactivate API
        UI-->>NVKT: 2. Hiển thị chi tiết bản ghi sản lượng

        NVKT->>UI: 3. Chọn "Điều chỉnh"
        alt Kỳ sản lượng đã bị khóa IsLocked = true (UC-34 A4)
            UI-->>NVKT: 4a. Từ chối chỉnh sửa, thông báo kỳ đã khóa & hướng dẫn dùng UC-46 (Điều chỉnh sau khóa kỳ), kết thúc
        else Kỳ sản lượng chưa khóa IsLocked = false
            UI-->>NVKT: 4b. Mở biểu mẫu điều chỉnh (Hợp đồng, Kỳ, Dịch vụ, Đơn vị tính chỉ đọc, cho sửa số lượng, chứng từ & ô bắt buộc Lý do điều chỉnh)

            NVKT->>UI: 5. Sửa số lượng và/hoặc thông tin chứng từ, nhập Lý do điều chỉnh
            alt Chọn "Hủy" (UC-34 A6)
                NVKT->>UI: 6a. Chọn "Hủy"
                UI-->>NVKT: Không lưu thay đổi, quay về chi tiết bản ghi, kết thúc
            else Chọn "Lưu"
                NVKT->>UI: 6b. Chọn "Lưu"
                UI->>UI: Kiểm tra sơ bộ tại client (Lý do không rỗng, số lượng >= 0) & khóa nút Lưu
                UI->>API: PUT /api/v1/production-volumes/{volumeId} (multipart/json: Quantity, DocumentNumber, DocumentDate, Attachments, AdjustmentReason, expectedUpdatedAt/version)
                activate API
                API->>API: Xác thực JWT & kiểm tra quyền điều chỉnh sản lượng (Volume.Import)
                API->>API: 7. Kiểm tra lý do điều chỉnh không rỗng (A7a) & tính hợp lệ của Quantity >= 0, chứng từ, tệp đính kèm (A7b)

                alt Chưa nhập lý do điều chỉnh (UC-34 A7a)
                    API-->>UI: 400 Bad Request (Bắt buộc nhập lý do điều chỉnh)
                    UI-->>NVKT: Báo lỗi tại trường Lý do điều chỉnh, giữ dữ liệu form, quay lại bước 5
                else Số lượng hoặc chứng từ không hợp lệ (UC-34 A7b)
                    API-->>UI: 400 Bad Request (Chi tiết lỗi số lượng < 0 hoặc chứng từ không hợp lệ)
                    UI-->>NVKT: Báo lỗi chi tiết theo trường, giữ dữ liệu form, quay lại bước 5
                else Dữ liệu đầu vào hợp lệ
                    opt Có tệp đính kèm chứng từ mới
                        API->>Storage: Lưu tệp chứng từ mới lên đĩa, tính SHA-256 (StoredAttachment)
                        Storage-->>API: Metadata StoredAttachment mới
                    end

                    rect rgb(240, 248, 255)
                        Note over API,DB: Transaction nguyên tử: Khóa hàng Kỳ + Kiểm tra lại IsLocked + Lưu số cũ/mới + Xử lý A8 + Ghi Nhật ký
                        API->>DB: SELECT ProductionVolume WHERE Id = @volumeId & khóa hàng ProductionPeriod (SELECT ... FOR UPDATE)
                        DB-->>API: Bản ghi ProductionVolume hiện tại & ProductionPeriod mới nhất

                        alt Không tìm thấy bản ghi sản lượng
                            API->>DB: Rollback
                            opt Đã ghi tệp chứng từ mới
                                API->>Storage: Xóa tệp vừa lưu
                            end
                            API-->>UI: 404 Not Found (Bản ghi sản lượng không còn tồn tại)
                            UI-->>NVKT: Thông báo bản ghi không tồn tại
                        else Kỳ vừa bị khóa đồng thời IsLocked = true (UC-34 A4 - Race condition với UC-37)
                            API->>DB: Rollback
                            opt Đã ghi tệp chứng từ mới
                                API->>Storage: Xóa tệp vừa lưu
                            end
                            API-->>UI: 409 Conflict (Kỳ sản lượng đã bị khóa, hướng dẫn dùng UC-46)
                            UI-->>NVKT: Từ chối lưu, thông báo kỳ đã khóa & hướng dẫn dùng UC-46
                        else Xung đột sửa đồng thời (bản ghi vừa được người khác cập nhật)
                            API->>DB: Rollback
                            opt Đã ghi tệp chứng từ mới
                                API->>Storage: Xóa tệp vừa lưu
                            end
                            API-->>UI: 409 Conflict (Dữ liệu đã thay đổi bởi người khác, yêu cầu tải lại)
                            UI-->>NVKT: Thông báo xung đột & tải lại chi tiết bản ghi mới nhất
                        else Không có thay đổi nào so với dữ liệu hiện tại
                            API->>DB: Rollback
                            API-->>UI: 400 Bad Request (Chưa có thay đổi nào để lưu)
                            UI-->>NVKT: Thông báo chưa có thay đổi, giữ form quay lại bước 5
                        else Hợp lệ để cập nhật
                            API->>DB: 8. UPDATE production_volumes SET PreviousQuantity = current.Quantity (nếu đổi số lượng),<br/>Quantity = @newQuantity, DocumentNumber = @docNo, DocumentDate = @docDate, Attachments = @attachments,<br/>AdjustmentReason = @reason, AdjustedBy = currentUser.Id, AdjustedAt = UtcNow
                            opt Kỳ đang ở trạng thái PendingCustomerReconciliation hoặc Agreed (UC-34 A8)
                                API->>DB: UPDATE production_periods SET ReconciliationStatus = 'PendingReReconciliation',<br/>ReconciliationLog = append(hủy bản kê/kết quả đối soát trước do điều chỉnh sản lượng), UpdatedAt = UtcNow
                            end
                            API->>DB: INSERT system_audit_logs (Action = 'AdjustProductionVolume', EntityType = 'ProductionVolume', EntityId = @volumeId,<br/>ChangesJson = before/after số cũ-số mới & chứng từ, Note = @reason)
                            DB-->>API: Commit thành công
                            API-->>UI: 200 OK (Chi tiết ProductionVolume sau cập nhật + cờ reconciliationReset nếu có A8)

                            alt Có kích hoạt nhánh A8
                                UI-->>NVKT: Thông báo điều chỉnh thành công & nhắc gửi lại đối soát cho Khách hàng (UC-36)
                            else Không ảnh hưởng đối soát
                                UI-->>NVKT: Thông báo điều chỉnh sản lượng thành công
                            end
                        end
                    end
                end
                deactivate API
                UI->>UI: Mở lại nút Lưu
            end
        end
    end
```

## Ghi chú đối chiếu đặc tả & Schema

- **Bảo toàn lịch sử số cũ / số mới**: Cột `ProductionVolume.PreviousQuantity` lưu giá trị ngay trước lần điều chỉnh gần nhất; đồng thời `system_audit_logs` (bất biến theo PB-13, `AuditLogInterceptor.cs`) ghi `ChangesJson` (`before` / `after`) và `Note = AdjustmentReason` trong cùng transaction để giữ trọn chuỗi lịch sử khi bản ghi bị chỉnh sửa nhiều lần.
- **Khớp liên kết với UC-35 & UC-36**:
  - Endpoint `PUT /api/v1/production-volumes/{volumeId}` thống nhất với lời gọi ở [UC-35 A6a](uc-35-validate-production-volume.md) khi Nhân viên Khai thác chọn điều chỉnh trực tiếp dòng sản lượng có cảnh báo (sau khi lưu thành công, màn hình kiểm tra sẽ tự chạy lại kiểm tra dữ liệu).
  - Nhánh **A8** chuyển `ProductionPeriod.ReconciliationStatus` từ `PendingCustomerReconciliation` hoặc `Agreed` sang `PendingReReconciliation` và ghi vết hủy bản kê trước đó trong `ReconciliationLog`, khớp hoàn toàn với kiểm tra phiên bản bản kê ở [UC-36 A5d](uc-36-reconcile-production-volume.md).
- **Phân quyền (`Identity/Permissions.cs`)**: Hiện danh mục quyền của phân hệ Sản lượng gồm `Volume.View`, `Volume.Import`, `Volume.Reconcile` (cả Nhân viên Khai thác và Trưởng phòng Khai thác đều có `Volume.View` và `Volume.Import`). Sơ đồ dùng `Volume.Import` cho quyền ghi nhận/điều chỉnh; nếu **TASK-84 (#193)** muốn tách quyền mịn hơn (`Volume.Update`), bổ sung vào `Permissions.cs` và seed vai trò tương ứng.
- **Chống sửa đè (Concurrency)**: Schema `ProductionVolume` hiện chưa có cột `Version` riêng; khi triển khai **TASK-84 (#193)**, có thể dùng `AdjustedAt`/`CreatedAt` làm mốc so sánh hoặc bổ sung cột `Version` (concurrency token giống `Contract.Version` / `Customer.Version`) kết hợp khóa hàng `production_periods` (`FOR UPDATE`) để ngăn race condition với Khóa kỳ (`UC-37`).
- **Đường dẫn API**: Các endpoint `/api/v1/production-volumes/...` là đề xuất thiết kế cho **TASK-84 (#193)**, chưa có trong mã nguồn.
