# [UC-25] Tạo phụ lục hợp đồng (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh
- **Mục tiêu**: Tạo Phụ lục ở trạng thái Nháp để thay đổi đơn giá, thời hạn, điều khoản thanh toán hoặc bổ sung dịch vụ của một Hợp đồng đã duyệt mà không sửa Hợp đồng gốc (CTR-07, PB-27).
- **Ràng buộc chính**:
  - Hợp đồng gốc phải Đã duyệt hoặc Hiệu lực.
  - Phụ lục là một dòng `contracts` với `IsAddendum = true`, `ParentContractId` là Hợp đồng gốc, mã `<mã HĐ gốc>-PLnn` ([ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)).
  - Lưu nhiều lần chỉ tạo một Phụ lục (Idempotency-Key, đề bài 5.5).
  - Hợp đồng gốc giữ nguyên.
- **Đặc tả**: [UC-25 trong docs/suc/suc17-32.md](../suc/suc17-32.md), PB-27, [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), [ADR 0003](../adr/0003-gop-submitted-va-under-review.md).
- **Triển khai**: TASK-58 (`ContractsController.CreateAddendum`, quyền `Amendment.Create`, test `CreateAddendumTests`). Loại hồ sơ và Quy trình phê duyệt Phụ lục seed ở TASK-52. Gửi duyệt Phụ lục từ chi tiết Phụ lục: TASK-58.1 (`POST /api/v1/contracts/{id}/submit`, quyền `Amendment.Submit`, test `SubmitAddendumTests`), xem [sequence UC-03](uc-03-submit-document.md). Quy tắc bước 5 nằm ở `AddendumRules`, dùng chung khi tạo, sửa và Gửi duyệt.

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

    alt Tạo từ Đề nghị thay đổi của Khách hàng (A1, UC-56)
        NVKD->>UI: Mở Đề nghị thay đổi, chọn "Tạo phụ lục"
        UI-->>NVKD: Điền sẵn Hợp đồng gốc và nội dung đề nghị, sang bước 3
    else Tạo từ Hợp đồng
        NVKD->>UI: 1. Mở chi tiết Hợp đồng gốc, chọn "Tạo phụ lục"
    end
    UI->>API: GET /api/v1/contracts/{id}
    API->>DB: SELECT Contract gốc + các Phụ lục đã có
    DB-->>API: Hợp đồng gốc, danh sách Phụ lục
    API-->>UI: 200 OK

    alt Hợp đồng gốc Nháp hoặc Yêu cầu sửa (A2.1)
        UI-->>NVKD: Không cho tạo, gợi ý sửa trực tiếp Hợp đồng (UC-15)
    else Chờ duyệt, Từ chối, Đã hủy hoặc Hết hạn (A2.2)
        UI-->>NVKD: Không cho tạo, hiện trạng thái Hợp đồng gốc
    else Đã duyệt hoặc Hiệu lực (bước 2)
        UI-->>NVKD: 3. Form: Hợp đồng gốc (chỉ đọc), loại thay đổi, nội dung, ngày hiệu lực, tệp đính kèm
        NVKD->>UI: 4. Chọn loại thay đổi, nhập nội dung, ngày hiệu lực, tệp → "Lưu nháp"
        UI->>API: POST /api/v1/contracts/{id}/addenda (multipart + Idempotency-Key)
        activate API

        API->>DB: SELECT Hợp đồng gốc (không phải Phụ lục)
        alt Không có hoặc người dùng không được xem
            API-->>UI: 404 Not Found
        else Thiếu hoặc sai Idempotency-Key
            API-->>UI: 400 Bad Request
        end
        API->>DB: SELECT Phụ lục theo (CreatedBy, Idempotency-Key)
        alt Đã có Phụ lục cùng khóa, cùng nội dung (A4.2, double submit)
            API-->>UI: 200 OK (Phụ lục đã tạo trước đó)
        else Cùng khóa, khác nội dung
            API-->>UI: 409 Conflict
        else Lần lưu mới
            alt Gốc không còn Đã duyệt hoặc Hiệu lực
                API-->>UI: 409 Conflict (kèm trạng thái hiện tại)
            end
            API->>API: 5. Kiểm tra: có ít nhất một loại thay đổi, có nội dung, ngày hiệu lực Phụ lục nằm trong thời hạn Hợp đồng (kể cả thời hạn mới),<br/>gia hạn thì ngày kết thúc mới sau ngày kết thúc hiện tại, đổi điều khoản thanh toán thì có điều khoản mới, tệp đúng định dạng và dung lượng
            alt Dữ liệu không hợp lệ (A5)
                API-->>UI: 400 Bad Request (lỗi theo trường)
                UI-->>NVKD: Đánh dấu lỗi, giữ dữ liệu, quay lại bước 4
            else Hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Một lần SaveChanges: tạo Phụ lục + Nhật ký thao tác
                    API->>DB: 6. Đếm Phụ lục của gốc để cấp mã [mã HĐ gốc]-PLnn
                    API->>DB: INSERT Contracts (IsAddendum = true, ParentContractId, ChangeTypes, EffectiveDate, ExpiryDate?, PaymentTerms?, ServiceTerms = nội dung, Status = Draft, CreateKey)
                    API->>DB: INSERT AuditLogs (Action = 'CreateAddendum', StatusAfter = 'Draft')
                    alt Trùng mã (hai người tạo cùng lúc)
                        DB-->>API: Unique violation trên mã
                        API->>DB: Cấp mã lại và lưu lại
                    else Trùng khóa (hai lần lưu cùng khóa chạy song song)
                        DB-->>API: Unique violation trên (CreatedBy, CreateKey)
                        API-->>UI: Trả Phụ lục của lần lưu trước
                    end
                    DB-->>API: Commit
                end
                API-->>UI: 201 Created (Phụ lục)
                UI-->>NVKD: 7. Mở chi tiết Phụ lục (Nháp) kèm nút "Gửi duyệt" (UC-03)
            end
        end
        deactivate API
    end

    Note over NVKD,DB: Hợp đồng gốc không đổi. Thời hạn và điều khoản thanh toán chỉ áp vào gốc khi Phụ lục Hiệu lực.<br/>đơn giá và dịch vụ bổ sung đi qua phiên bản Bảng giá mới gắn Phụ lục (ADR 0014)
```

## Ghi chú đối chiếu đặc tả

- Tên trạng thái theo CONTEXT.md: "Có hiệu lực" là **Hiệu lực** (`Active`), "Đã phê duyệt" là **Đã duyệt** (`Approved`), "Hủy" là **Đã hủy** (`Cancelled`).
- Bước 5 của đặc tả kiểm "dịch vụ bổ sung đang sử dụng": Phụ lục không lưu dịch vụ hay đơn giá; các thay đổi này nhập ở phiên bản Bảng giá mới gắn Phụ lục nên được kiểm ở đó (ADR 0014).
- Bước 6 không khóa Hợp đồng gốc: mã do đếm Phụ lục cấp, ràng buộc duy nhất trên mã chặn hai lần cấp trùng và API cấp lại, cùng cách Tạo Hợp đồng.
- Luồng A1 (tạo từ Đề nghị thay đổi) chưa làm ở TASK-58, xem docs/deferred.md.
