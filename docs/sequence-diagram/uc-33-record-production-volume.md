# [UC-33] Ghi nhận sản lượng thực tế (Sequence Diagram)

- **Actor**: Nhân viên Khai thác (Trưởng phòng Khai thác cũng thực hiện được vì Vai trò cấp trên chứa đủ Quyền `Volume.View` và `Volume.Import`, theo `CONTEXT.md` và `IdentitySeed.cs`).
- **Mục tiêu**: Ghi nhận Sản lượng thực tế (`ProductionVolume`) theo Hợp đồng và Kỳ sản lượng (`ProductionPeriod`) bằng hai cách: nhập tay qua biểu mẫu hoặc import tệp Excel (`.xlsx`), làm căn cứ kiểm tra dữ liệu (`UC-35`), đối soát với Khách hàng (`UC-36`), Khóa kỳ (`UC-37`) và lập Bảng thanh toán (`UC-38`).
- **Ràng buộc chính**:
  - **Chỉ nhập cho Hợp đồng đang Hiệu lực trong kỳ** (PB-35, UC-33 bước 4 & A4a): Hợp đồng gốc (`IsAddendum = false`) phải ở trạng thái **Hiệu lực** (`Active`), có khoảng `[EffectiveDate, ExpiryDate]` (đã bao gồm thay đổi thời hạn từ các Phụ lục đã chuyển Hiệu lực theo [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)) giao với Kỳ sản lượng `[PeriodStart, PeriodEnd]`.
  - **Kỳ sản lượng chưa khóa** (UC-33 A4b): `ProductionPeriod.IsLocked = false`. Nếu kỳ đã khóa, từ chối và hướng dẫn dùng chức năng điều chỉnh sản lượng sau khóa kỳ (`UC-46`). Khóa hàng `production_periods` (`SELECT ... FOR UPDATE`) trong giao dịch lưu để tránh xung đột khi Trưởng phòng Khai thác vừa bấm Khóa kỳ (`UC-37`).
  - **Dịch vụ & Đơn vị tính**: Dịch vụ phải đang hoạt động (`Service.Status = Active`); ưu tiên hiển thị các Dịch vụ thuộc Bảng giá có hiệu lực của Hợp đồng/Phụ lục trong kỳ ([ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)). Đơn vị tính (`ProductionVolume.Unit`) lấy từ danh mục `UnitOfMeasure` của Dịch vụ, không nhận đơn vị tùy ý từ client.
  - **Kiểm tra dữ liệu hợp lệ** (UC-33 A7a, A7b): Đầy đủ trường bắt buộc, `Quantity > 0` (lưu ý ràng buộc DB `chk_production_volumes_quantity` chỉ chặn `< 0` nên API phải kiểm tra `> 0`), `OccurrenceDate` thuộc `[PeriodStart, PeriodEnd]` và nằm trong thời hạn hiệu lực Hợp đồng, chứng từ (`DocumentNumber`, `DocumentDate`, `Attachments`) hợp lệ.
  - **Import Excel theo dòng** (PB-35, TASK-83): Đọc và kiểm tra từng dòng của tệp `.xlsx`, phân loại `validRows` và `errorRows` (báo rõ số dòng, trường lỗi, lý do); cho xem trước để Nhân viên có thể Hủy (A6) hoặc xác nhận lưu **chỉ các dòng hợp lệ** trong một giao dịch nguyên tử.
  - **Hủy kết quả đối soát khi bổ sung sản lượng** (UC-33 A8): Nếu Kỳ sản lượng đang ở trạng thái **Chờ khách hàng đối soát** (`PendingCustomerReconciliation`) hoặc **Đã đồng ý** (`Agreed`), hệ thống hủy kết quả/bản kê đối soát hiện hành (vô hiệu `StatementVersion` theo UC-36 A5d), ghi vết vào `ReconciliationLog`, chuyển `ReconciliationStatus` sang **Chờ đối soát lại** (`PendingReReconciliation`) và nhắc Nhân viên gửi lại đối soát (`UC-36`).
  - **Chống double submit & toàn vẹn giao dịch** (đề bài mục 5.5, hậu điều kiện UC-33): Dùng header `Idempotency-Key` khi lưu/import; ghi `ProductionPeriod` (nếu kỳ chưa tồn tại), `ProductionVolume`, cập nhật `ReconciliationStatus` (nếu A8) và `SystemAuditLog` trong cùng một transaction. Thất bại thì rollback toàn bộ và dọn tệp đính kèm vừa ghi đĩa.
- **Đặc tả & Schema**: [UC-33 trong docs/suc/suc33-48.md](../suc/suc33-48.md), PB-35 (#158), [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), [ProductionPeriod.cs](../../backend/src/Qtkd.Api/Operations/ProductionPeriod.cs), [ProductionVolume.cs](../../backend/src/Qtkd.Api/Operations/ProductionVolume.cs), [StoredAttachment.cs](../../backend/src/Qtkd.Api/Attachments/StoredAttachment.cs).
- **Triển khai**: TASK-83 (#192), code ở `backend/src/Qtkd.Api/Operations/` và `frontend/src/pages/ProductionVolumePage.jsx`.

---

## 1. Ghi nhận sản lượng thực tế bằng biểu mẫu nhập tay

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKT as Nhân viên Khai thác
    participant UI as Giao diện Web (Frontend)
    participant API as Operations API
    participant Storage as Lưu trữ tệp (AttachmentStorage)
    participant DB as Cơ sở dữ liệu hệ thống (PostgreSQL)
    end

    NVKT->>UI: 1. Chọn chức năng "Ghi nhận sản lượng"
    UI->>API: GET /api/v1/production-volumes/lookups
    activate API
    API->>API: Xác thực JWT & kiểm tra quyền Volume.View / Volume.Import
    API->>DB: SELECT Hợp đồng gốc (IsAddendum = false, Status = Active) kèm thời hạn hiện hành
    DB-->>API: Danh sách Hợp đồng đang Hiệu lực
    API-->>UI: 200 OK (Danh sách Hợp đồng khả dụng)
    deactivate API
    UI-->>NVKT: 2. Hiển thị biểu mẫu nhập sản lượng (Hợp đồng, Kỳ, Dịch vụ, ngày phát sinh, số lượng, đơn vị tính, chứng từ)

    NVKT->>UI: 3. Chọn Hợp đồng và Kỳ sản lượng cần ghi nhận (PeriodName, PeriodStart, PeriodEnd)
    UI->>API: GET /api/v1/production-periods/context?contractId=...&periodStart=...&periodEnd=...
    activate API
    API->>DB: SELECT Contract (+ Phụ lục đã Hiệu lực theo ADR 0014), ProductionPeriod (nếu đã có) & Bảng giá hiệu lực của Hợp đồng trong kỳ (ADR 0012)
    DB-->>API: Thông tin Hợp đồng, Kỳ sản lượng, danh sách Dịch vụ & Đơn vị tính
    API->>API: 4. Kiểm tra Hợp đồng còn Hiệu lực trong kỳ & Kỳ chưa khóa (IsLocked = false)
    API-->>UI: Kết quả kiểm tra (400 A4a / 409 A4b / 200 OK kèm ngữ cảnh Kỳ & danh sách Dịch vụ)
    deactivate API

    alt Hợp đồng không còn Hiệu lực trong kỳ (UC-33 A4a)
        UI-->>NVKT: Thông báo không thể ghi nhận (400), quay lại bước 3 chọn lại Hợp đồng / Kỳ
    else Kỳ sản lượng đã khóa IsLocked = true (UC-33 A4b)
        UI-->>NVKT: Từ chối ghi nhận (409), hiển thị thông báo & gợi ý chuyển UC-46 (Điều chỉnh sau khóa kỳ), quay lại bước 3
    else Hợp đồng Hiệu lực & Kỳ chưa khóa (200 OK)
        UI-->>NVKT: Hiển thị danh sách Dịch vụ (Đơn vị tính tự điền theo Dịch vụ) và biểu mẫu nhập chi tiết

        NVKT->>UI: 5. Nhập Dịch vụ, ngày phát sinh, số lượng, số chứng từ, ngày chứng từ, tệp đính kèm
        alt Chọn "Hủy" (UC-33 A6)
            NVKT->>UI: 6a. Chọn "Hủy"
            UI-->>NVKT: Không lưu dữ liệu, kết thúc
        else Chọn "Lưu"
            NVKT->>UI: 6b. Chọn "Lưu"
            UI->>UI: Kiểm tra sơ bộ tại client & khóa nút Lưu
            UI->>API: POST /api/v1/production-volumes (multipart/form-data + Idempotency-Key)
            activate API
            API->>API: Xác thực JWT, kiểm tra quyền Volume.Import & tra cứu Idempotency-Key

            alt Retry của lần ghi nhận đã thành công (Double submit - mục 5.5)
                API-->>UI: 200 OK (Trả lại bản ghi ProductionVolume đã tạo trước đó)
                UI-->>NVKT: Hiển thị kết quả đã lưu, không tạo bản ghi trùng
            else Yêu cầu mới
                API->>API: 7. Kiểm tra trường bắt buộc (A7a) & tính hợp lệ của Quantity > 0, OccurrenceDate thuộc kỳ/hạn HĐ, DocumentDate, định dạng/dung lượng tệp (A7b)

                alt Thiếu trường bắt buộc (UC-33 A7a)
                    API-->>UI: 400 Bad Request (Danh sách trường bắt buộc bị thiếu)
                    UI-->>NVKT: Đánh dấu các trường thiếu, giữ dữ liệu form, quay lại bước 5
                else Dữ liệu hoặc chứng từ không hợp lệ (UC-33 A7b)
                    API-->>UI: 400 Bad Request (Chi tiết lỗi số lượng / ngày phát sinh / chứng từ / Dịch vụ ngừng sử dụng)
                    UI-->>NVKT: Báo lỗi chi tiết theo trường, giữ dữ liệu form, quay lại bước 5
                else Dữ liệu hợp lệ
                    opt Có tệp đính kèm chứng từ
                        API->>Storage: Lưu tệp chứng từ lên đĩa, tính SHA-256 (StoredAttachment)
                        Storage-->>API: Metadata StoredAttachment
                    end

                    rect rgb(240, 248, 255)
                        Note over API,DB: Transaction nguyên tử: Kiểm tra lại HĐ/Kỳ + Lưu ProductionVolume + Xử lý A8 + Ghi Nhật ký thao tác
                        API->>DB: Kiểm tra lại Contract.Status = Active & khóa hàng ProductionPeriod<br/>(SELECT ... FOR UPDATE hoặc INSERT kỳ mới<br/>theo unique contract_id + period_start + period_end)
                        DB-->>API: ProductionPeriod (IsLocked, ReconciliationStatus)

                        alt Hợp đồng vừa hết hiệu lực hoặc Kỳ vừa bị khóa đồng thời (A4a / A4b)
                            API->>DB: Rollback
                            opt Đã ghi tệp chứng từ mới
                                API->>Storage: Xóa tệp vừa lưu để tránh rác
                            end
                            API-->>UI: 409 Conflict (Hợp đồng không còn hiệu lực hoặc Kỳ đã bị khóa)
                            UI-->>NVKT: Thông báo lỗi, không lưu dữ liệu
                        else Hợp lệ trong transaction
                            API->>DB: 8. INSERT production_volumes (PeriodId, ServiceId, OccurrenceDate, Quantity, Unit từ danh mục, DocumentNumber, DocumentDate, Attachments JSONB, CreatedBy)
                            opt Kỳ đang ở trạng thái Chờ khách hàng đối soát hoặc Đã đồng ý (UC-33 A8)
                                API->>DB: UPDATE production_periods SET ReconciliationStatus = 'PendingReReconciliation',<br/>ReconciliationLog = append(hủy bản kê/kết quả đối soát trước do thêm sản lượng), UpdatedAt = UtcNow
                            end
                            API->>DB: INSERT system_audit_logs (Action = 'CreateProductionVolume', EntityType = 'ProductionVolume',<br/>thông tin trước/sau trạng thái đối soát nếu có A8)
                            DB-->>API: Commit thành công
                            API-->>UI: 201 Created (Chi tiết ProductionVolume + cờ reconciliationReset nếu có A8)
                            alt Có kích hoạt nhánh A8
                                UI-->>NVKT: Thông báo ghi nhận thành công & nhắc gửi lại đối soát cho Khách hàng (UC-36)
                            else Không ảnh hưởng đối soát
                                UI-->>NVKT: Thông báo ghi nhận sản lượng thành công
                            end
                        end
                    end
                end
            end
            deactivate API
            UI->>UI: Mở lại nút Lưu
        end
    end
```

---

## 2. Ghi nhận sản lượng thực tế bằng Import tệp Excel (PB-35, TASK-83)

Luồng thiết kế theo mô hình **2 bước (Xem trước & Kiểm tra từng dòng → Xác nhận lưu các dòng hợp lệ)** nhằm đáp ứng đồng thời:
- Yêu cầu TASK-83: *"Import Excel kiểm tra từng dòng, báo dòng lỗi; dòng hợp lệ mới được lưu"*.
- Nhánh **UC-33 A6**: Nhân viên có quyền bấm **Hủy** sau khi xem báo cáo dòng lỗi mà không làm ghi dữ liệu ngoài ý muốn.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKT as Nhân viên Khai thác
    participant UI as Giao diện Web (Frontend)
    participant API as Operations API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    NVKT->>UI: 1. Chọn "Import Excel sản lượng", chọn Hợp đồng & Kỳ sản lượng (có thể tải tệp mẫu .xlsx)
    UI->>API: GET /api/v1/production-periods/context?contractId=...&periodStart=...&periodEnd=...
    activate API
    API->>DB: Kiểm tra Contract (Status = Active, thời hạn gồm Phụ lục Hiệu lực) & ProductionPeriod (IsLocked)
    DB-->>API: Kết quả kiểm tra Hợp đồng & Kỳ
    API-->>UI: Kết quả kiểm tra (400 A4a / 409 A4b / 200 OK)
    deactivate API

    alt Hợp đồng không Hiệu lực trong kỳ (A4a) hoặc Kỳ đã khóa (A4b)
        UI-->>NVKT: Báo lỗi (400/409), hướng dẫn UC-46 nếu kỳ đã khóa, không cho tải tệp lên
    else Hợp đồng Hiệu lực & Kỳ chưa khóa (200 OK)
        UI-->>NVKT: 2. Hiển thị khu vực tải tệp Excel (.xlsx)

        NVKT->>UI: 3. Chọn tệp Excel sản lượng & nhấn "Kiểm tra tệp"
        UI->>UI: Kiểm tra sơ bộ phần mở rộng (.xlsx) và giới hạn dung lượng tệp
        UI->>API: POST /api/v1/production-volumes/import/preview (multipart: file + contractId + period)
        activate API
        API->>API: Xác thực JWT, kiểm tra quyền Volume.Import & kiểm tra cấu trúc cột bắt buộc của tệp Excel

        alt Tệp hỏng, sai định dạng, vượt dung lượng hoặc thiếu cột bắt buộc (A7b)
            API-->>UI: 400 Bad Request (Tệp Excel không đúng mẫu quy định)
        else Tệp đọc được
            API->>DB: Tải danh sách Dịch vụ Active (+ Đơn vị tính) & Bảng giá hiệu lực của Hợp đồng trong kỳ
            DB-->>API: Danh mục tham chiếu để đối chiếu từng dòng

            loop Kiểm tra từng dòng dữ liệu trong tệp Excel (row 2 .. N)
                API->>API: 4. Kiểm tra trường bắt buộc (A7a): Mã dịch vụ, Ngày phát sinh, Số lượng, Số chứng từ
                API->>API: Kiểm tra dữ liệu hợp lệ (A7b): Mã dịch vụ tồn tại & Active, OccurrenceDate thuộc kỳ & hạn HĐ,<br/>Quantity là số > 0, DocumentDate đúng định dạng
                Note over API: Phân loại từng dòng vào validRows (kèm Unit từ danh mục)<br/>hoặc errorRows (số dòng Excel, cột lỗi, thông báo chi tiết)
            end

            API-->>UI: Kết quả kiểm tra (422 nếu 0 dòng hợp lệ / 200 OK kèm totalRows, validRows, errorRows)
        end
        deactivate API

        alt Tệp không đúng mẫu (400)
            UI-->>NVKT: Báo lỗi cấu trúc tệp, yêu cầu chọn lại tệp
        else Không có dòng hợp lệ nào (422 - validRows rỗng hoặc tệp không có dữ liệu)
            UI-->>NVKT: Hiển thị toàn bộ danh sách dòng lỗi theo số dòng Excel, không lưu dữ liệu
        else Có ít nhất 1 dòng hợp lệ (200 OK - toàn bộ hợp lệ hoặc một phần hợp lệ + một phần lỗi)
            UI-->>NVKT: 5. Hiển thị bảng xem trước: tóm tắt số dòng hợp lệ / dòng lỗi & chi tiết từng dòng lỗi

            alt Nhân viên chọn "Hủy" (UC-33 A6)
                NVKT->>UI: Chọn "Hủy" (để sửa lại tệp Excel trước khi nhập)
                UI-->>NVKT: Không lưu dữ liệu nào, kết thúc
            else Nhân viên chọn "Xác nhận lưu các dòng hợp lệ"
                NVKT->>UI: 6. Chọn "Xác nhận lưu các dòng hợp lệ"
                UI->>UI: Khóa nút Xác nhận
                UI->>API: POST /api/v1/production-volumes/import (validRows + contractId + period + Idempotency-Key)
                activate API
                API->>API: Kiểm tra quyền Volume.Import, Idempotency-Key & tái kiểm tra dữ liệu từng dòng hợp lệ

                alt Retry của lần import đã thành công (Double submit - mục 5.5)
                    API-->>UI: 200 OK (Kết quả đợt import đã thực hiện trước đó)
                    UI-->>NVKT: Hiển thị kết quả đợt import, không lưu trùng
                else Đợt import mới
                    rect rgb(240, 248, 255)
                        Note over API,DB: Transaction nguyên tử: Khóa kỳ + Lưu chỉ các dòng hợp lệ + Xử lý A8 + Ghi Nhật ký thao tác
                        API->>DB: Kiểm tra lại Contract.Status = Active & khóa hàng ProductionPeriod<br/>(SELECT ... FOR UPDATE hoặc tạo mới)
                        DB-->>API: ProductionPeriod (IsLocked, ReconciliationStatus)

                        alt Kỳ vừa bị khóa hoặc Hợp đồng hết hiệu lực đồng thời (A4a / A4b)
                            API->>DB: Rollback
                            API-->>UI: 409 Conflict (Không thể lưu vì Kỳ đã bị khóa hoặc Hợp đồng không còn hiệu lực)
                            UI-->>NVKT: Thông báo lỗi, không có dòng nào được lưu
                        else Hợp lệ
                            API->>DB: 7. INSERT hàng loạt chỉ các dòng validRows vào production_volumes (Unit từ danh mục)
                            opt Kỳ đang ở trạng thái PendingCustomerReconciliation hoặc Agreed (UC-33 A8)
                                API->>DB: UPDATE production_periods SET ReconciliationStatus = 'PendingReReconciliation',<br/>ReconciliationLog = append(hủy kết quả đối soát trước do import sản lượng), UpdatedAt = UtcNow
                            end
                            API->>DB: INSERT system_audit_logs (Action = 'ImportProductionVolumes', EntityType = 'ProductionPeriod',<br/>Note = tên tệp + số dòng đã lưu / số dòng bỏ qua)
                            DB-->>API: Commit thành công
                            API-->>UI: 201 Created (savedCount, skippedErrorCount, errorRows, cờ reconciliationReset nếu có A8)
                            alt Có kích hoạt nhánh A8
                                UI-->>NVKT: 8. Thông báo đã lưu {savedCount} dòng hợp lệ (bỏ qua {skippedErrorCount} dòng lỗi) & nhắc gửi lại đối soát (UC-36)
                            else Không ảnh hưởng đối soát
                                UI-->>NVKT: 8. Thông báo đã lưu {savedCount} dòng hợp lệ (và hiển thị các dòng lỗi bị bỏ qua nếu có)
                            end
                        end
                    end
                end
                deactivate API
                UI->>UI: Mở lại nút Xác nhận
            end
        end
    end
```

---

## Ghi chú đối chiếu đặc tả & Schema

- **Ánh xạ bảng và cột hiện có**:
  - `ProductionPeriod` (`production_periods`): `ContractId`, `PeriodName`, `PeriodStart`, `PeriodEnd`, `IsLocked`, `ReconciliationStatus` (mặc định `PendingReconciliation`), `ReconciliationLog` (JSONB), `Warnings` (JSONB). Unique index `(contract_id, period_start, period_end)` bảo đảm không tạo trùng kỳ khi nhiều request tới đồng thời.
  - `ProductionVolume` (`production_volumes`): `PeriodId`, `ServiceId`, `OccurrenceDate`, `Quantity` (`decimal(18,4)`), `Unit` (lấy từ `UnitOfMeasure` của `Service`), `DocumentNumber`, `DocumentDate`, `Attachments` (JSONB danh sách `StoredAttachment`), `CreatedBy`, `CreatedAt`.
- **Liên kết Hợp đồng, Phụ lục & Bảng giá**:
  - Thời hạn Hợp đồng gốc đã được cập nhật khi Phụ lục gia hạn chuyển sang **Hiệu lực** ([ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)).
  - Dịch vụ được cung cấp theo Hợp đồng (kể cả dịch vụ bổ sung từ Phụ lục) nằm trong các Bảng giá có hiệu lực gắn với Hợp đồng ([ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md)). Trường hợp phát sinh dịch vụ ngoài phạm vi Hợp đồng/Bảng giá (ví dụ dữ liệu cũ hoặc đổi bảng giá sau khi nhập) sẽ tiếp tục được thuật toán kiểm tra ở [UC-35](uc-35-validate-production-volume.md).
- **Đồng bộ trạng thái đối soát với UC-36**: Nhánh **A8** chuyển `ReconciliationStatus` từ `PendingCustomerReconciliation` hoặc `Agreed` sang `PendingReReconciliation` và ghi vết hủy phiên bản bản kê trước vào `ReconciliationLog` để đảm bảo Khách hàng không thể phản hồi trên bản kê cũ ([UC-36 A5d](uc-36-reconcile-production-volume.md)).
- **Nhật ký thao tác**: Ghi qua `system_audit_logs` trong cùng transaction. Khi ghi bản ghi tổng hợp cho đợt import thủ công (hoặc qua `AuditLogInterceptor`), bảo đảm không sinh trùng log theo quy tắc `AuditLogInterceptor.cs`.
- **Đường dẫn API** (đã triển khai trong TASK-83, `ProductionVolumesController`):
  - `GET /api/v1/production-volumes/lookups`, `GET /api/v1/production-periods/context`, `GET /api/v1/production-volumes` (liệt kê sản lượng của kỳ), quyền `Volume.View`.
  - `POST /api/v1/production-volumes`, `POST /api/v1/production-volumes/import/preview`, `POST /api/v1/production-volumes/import`, `GET /api/v1/production-volumes/import/template`, quyền `Volume.Import`.
- **Điểm triển khai khác với sơ đồ gốc**:
  - Số lượng người dùng gõ dạng `1.000` (form hoặc ô Excel kiểu chữ) bị từ chối theo A7b thay vì đọc thành 1; ô Excel kiểu số không bị ảnh hưởng.
  - Chống double submit lưu ở bảng mới `production_entry_requests` (`UNIQUE (CreatedBy, IdempotencyKey)` kèm `RequestHash`, lưu sẵn phản hồi để trả lại khi gửi lại). Cùng khóa khác nội dung thì 409; thiếu khóa thì 400. Kiểm tra khóa nằm trong transaction, trước khi kiểm tra Hợp đồng/Kỳ, nên gửi lại sau khi kỳ đã khóa vẫn nhận kết quả cũ.
  - Các Kỳ sản lượng của một Hợp đồng không chồng lấn ngày. Khoảng ngày giao với một kỳ đã có mà không trùng đúng hai đầu thì trả 409: `PeriodLocked` nếu kỳ đó đã khóa, `PeriodOverlap` nếu chưa khóa. Khóa advisory khi tạo/khóa kỳ tính theo Hợp đồng; luồng Khóa kỳ (UC-37) phải dùng cùng khóa `production-period:{contractId}`.
  - Hợp đồng không tồn tại trả 404. Bước xác nhận import nhận thêm `periodName`, `fileName`, `skippedRowCount` (số dòng lỗi người dùng đã thấy và bỏ qua, chỉ để ghi nhật ký và báo kết quả); `skippedErrorCount` trả về gồm cả dòng lỗi phát hiện khi kiểm tra lại.
  - Dòng gửi lại ở bước xác nhận luôn được kiểm tra lại; dòng không còn hợp lệ bị bỏ qua và trả trong `errorRows`; không còn dòng nào hợp lệ thì 422, không lưu gì.
  - Tệp Excel đọc trang tính đầu tiên, tiêu đề ở dòng 1: `Mã dịch vụ`, `Ngày phát sinh`, `Số lượng`, `Số chứng từ` (bắt buộc), `Ngày chứng từ` (không bắt buộc); tối đa 2.000 dòng, 10 MB.
  - Nhật ký: nhập tay ghi một bản `CreateProductionVolume`; import ghi một bản `ImportProductionVolumes` cho cả đợt (`AuditLogInterceptor` bỏ qua nhật ký tự sinh của từng `ProductionVolume`).
