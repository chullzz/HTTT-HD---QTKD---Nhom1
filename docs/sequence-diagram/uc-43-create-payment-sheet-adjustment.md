# [UC-43] Lập hồ sơ điều chỉnh / hủy bảng thanh toán (Sequence Diagram)

- **Actor**: Nhân viên Kế toán (có quyền `Settlement.Create`)
- **Quan hệ**: UC-39 A4 dẫn sang đây khi Bảng thanh toán đã duyệt hoặc đã ký (PAY-05). Từ hồ sơ vừa tạo, A9 chuyển sang đối soát (UC-40) rồi Gửi duyệt ([UC-03](uc-03-submit-document.md)), duyệt theo [UC-41](uc-41-approve-payment-sheet.md) và ký theo [UC-16](uc-16-send-for-electronic-signing.md) / [UC-17](uc-17-director-electronic-signing.md).
- **Mục tiêu**: Không sửa trực tiếp Bảng thanh toán đã duyệt hoặc đã ký. Nhân viên Kế toán lập **Hồ sơ điều chỉnh / hủy bảng thanh toán**: một Bảng thanh toán mới ở **Nháp** (`Draft`), `IsAdjustment = true`, `OriginalPaymentSheetId` trỏ về **Bảng thanh toán gốc** và `AdjustmentKind` = `Adjustment` (điều chỉnh) hoặc `Cancellation` (hủy). Bảng gốc giữ nguyên dữ liệu.
- **Ràng buộc chính**:
  - **PAY-05 (Trạng thái bảng gốc)**: Chỉ lập từ bảng gốc ở **Đã duyệt** (`Approved`, chưa gửi ký) hoặc **Ký hoàn tất** (`SigningComplete`).
    - Bảng gốc ở Nháp, Yêu cầu sửa hoặc đang đối soát: hướng dẫn sửa trực tiếp (UC-39) (UC-43 A4).
    - Bảng gốc **Đang ký** (`Signing`): chặn và hướng dẫn hủy phiên ký ([UC-18](uc-18-cancel-resend-signing-session.md)) trước.
    - Bảng gốc **Đã phát hành** (`Published`): chặn; điều chỉnh Công nợ đã tạo chưa thiết kế (`docs/deferred.md`, mục Bảng thanh toán).
    - Bảng gốc đã Hết hiệu lực (`Expired`), Từ chối (`Rejected`) hoặc bản thân là bảng điều chỉnh / hủy: chặn.
  - **Một hồ sơ đang xử lý**: Mỗi bảng gốc có tối đa một bảng điều chỉnh / hủy chưa kết thúc (khác `SigningComplete`, `Rejected`, `Expired`); kiểm tra lại trong transaction khi lưu.
  - **PAY-01**: Hợp đồng của bảng gốc phải còn **Hiệu lực** (`Active`) lúc lập; Hợp đồng Hết hạn hoặc Đã hủy thì chặn.
  - **PAY-02 (Số lượng không nhập tay)**: Muốn đổi số lượng thì Trưởng phòng Khai thác sửa sản lượng qua [UC-46](uc-46-adjust-locked-production-volume.md), Khách hàng đồng ý lại (UC-36, `ReconciliationStatus = 'Agreed'`), rồi bảng điều chỉnh tính lại Số lượng từ Sản lượng đã đối soát lại.
  - **PAY-03 (Giá lịch sử)**: Đơn giá, đơn vị tính, thuế suất và `PriceListId` sao chép từ Dòng thanh toán của bảng gốc, không tra Bảng giá mới.
  - **PAY-04**: Bảng điều chỉnh chứa đủ mọi dòng (số cũ và số mới), tổng tiền không âm. **Ngoại lệ ghi rõ**: Bảng hủy không có dòng, tổng bằng 0.
  - **Có nội dung điều chỉnh** (UC-43 A7a): Bảng điều chỉnh có mọi số lượng giống bảng gốc thì trả 400. Dịch vụ không có trong bảng gốc cũng trả 400 vì không có đơn giá để chép. Dòng bảng gốc không còn sản lượng được giữ lại với số lượng 0.
  - **Lý do bắt buộc** (UC-43 A7a), tối đa 1000 ký tự, lưu ở `AdjustmentReason`. Không dùng `EditReason` vì cột đó bị ghi đè khi ký thất bại hoặc bị hủy (PAY-07). Tệp đính kèm hoãn (`docs/deferred.md`).
  - **Chặn gửi ký bảng gốc**: Bảng gốc đang có hồ sơ điều chỉnh / hủy chưa kết thúc thì không gửi ký được (409, `signing.payment_sheet_has_open_adjustment`); hồ sơ bị Từ chối thì gửi lại được.
  - **Double submit (đề bài mục 5.5)**: `Idempotency-Key` như [UC-38](uc-38-create-payment-sheet.md).
  - **Vòng đời bảng gốc** (mở rộng sơ đồ 5.3): Bảng gốc **chuyển Hết hiệu lực** (`Expired`) khi bảng điều chỉnh / hủy tới Ký hoàn tất; bảng điều chỉnh / hủy bị Từ chối thì bảng gốc giữ nguyên.
- **Đặc tả & Schema**: [UC-43 trong docs/suc/suc33-48.md](../suc/suc33-48.md), [UC-39](../suc/suc33-48.md) (A4), PB-45, PAY-01 đến PAY-07, [ADR 0005](../adr/0005-phe-duyet-dung-chung-cung-transaction.md), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md), [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs), [PaymentSheetLine.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetLine.cs), [PaymentSheetSigningDocumentHandler.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetSigningDocumentHandler.cs).
- **Triển khai**: TASK-93 (#288): [PaymentSheetAdjustments.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetAdjustments.cs), `PaymentSheetsController`, `PaymentSheetSigningDocumentHandler.OnSigningCompletedAsync`. Phần `PUT` (UC-39) và đối soát (UC-40) thuộc TASK-90.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as PaymentSheetsController /<br/>Calculation Engine
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    opt Sửa trực tiếp bảng đã duyệt hoặc đã ký (UC-39 A4, PAY-05)
        KT->>UI: Chọn "Chỉnh sửa" trên Bảng thanh toán
        UI->>API: PUT /api/v1/payment-sheets/{id}
        API->>DB: SELECT PaymentSheet.Status
        DB-->>API: PendingApproval / Approved / Signing / SigningComplete / Published
        API-->>UI: 409 Conflict (không sửa trực tiếp, dữ liệu bảng không đổi)
        UI-->>KT: Hướng dẫn lập Hồ sơ điều chỉnh / hủy (UC-43)
    end

    KT->>UI: 1. Chọn Bảng thanh toán gốc cần xử lý
    UI->>API: GET /api/v1/payment-sheets/{id}
    API->>DB: SELECT PaymentSheet, PaymentSheetLines, Contract
    DB-->>API: Chi tiết bảng gốc
    API-->>UI: 200 OK
    UI-->>KT: 2. Hiển thị chi tiết bảng gốc

    KT->>UI: 3. Chọn "Lập hồ sơ điều chỉnh / hủy" và chọn loại: Điều chỉnh / Hủy
    UI->>API: POST /api/v1/payment-sheets/{id}/adjustments/preview<br/>{AdjustmentKind}
    activate API
    Note over API: Kiểm tra quyền Settlement.Create (403 nếu thiếu)
    API->>DB: 4. SELECT bảng gốc, bảng điều chỉnh / hủy đang xử lý của bảng gốc,<br/>Contract, ProductionPeriod
    DB-->>API: Dữ liệu kiểm tra

    alt Bảng gốc ở Nháp / đang đối soát / Yêu cầu sửa (UC-43 A4)
        API-->>UI: 400 Bad Request
        UI-->>KT: Hướng dẫn sửa trực tiếp (UC-39), kết thúc
    else Bảng gốc Đang ký - Status = Signing
        API-->>UI: 409 Conflict
        UI-->>KT: Hướng dẫn hủy phiên ký trước (UC-18), kết thúc
    else Bảng gốc Published / Expired / Rejected / PendingApproval, hoặc IsAdjustment = true
        API-->>UI: 409 Conflict (nêu trạng thái hiện tại)
        UI-->>KT: Báo không lập được hồ sơ từ bảng này, kết thúc
    else Đã có bảng điều chỉnh / hủy đang xử lý của bảng gốc
        API-->>UI: 409 Conflict (kèm existingAdjustmentId)
        UI-->>KT: Thông báo & mở hồ sơ đang xử lý
    else Hợp đồng không còn Hiệu lực - Status != Active (PAY-01)
        API-->>UI: 400 Bad Request
        UI-->>KT: Báo Hợp đồng hết hạn hoặc đã hủy, kết thúc
    else Bảng gốc Approved hoặc SigningComplete & đủ điều kiện (PAY-05)
        alt AdjustmentKind = Adjustment
            API->>DB: SELECT ProductionPeriod & ProductionVolumes của PeriodId
            alt Kỳ đang Chờ đối soát lại - ReconciliationStatus != Agreed (PAY-02)
                API-->>UI: 400 Bad Request
                UI-->>KT: Yêu cầu chờ Khách hàng đồng ý lại sản lượng (UC-46, UC-36), kết thúc
            else Không có số lượng nào đổi, hoặc có Dịch vụ không có đơn giá ở bảng gốc (UC-43 A7a)
                API-->>UI: 400 Bad Request
                UI-->>KT: Báo không có nội dung điều chỉnh hoặc nêu dịch vụ thiếu đơn giá, kết thúc
            else Sản lượng đã đối soát lại (Agreed)
                API->>API: 5. Tính lại Quantity theo (ServiceId, PriceListId) từ Sản lượng,<br/>chép Unit, UnitPrice, TaxRate, PriceListId từ dòng bảng gốc (PAY-03),<br/>giữ OldQuantity / OldLineTotal của bảng gốc cho từng dòng
                API-->>UI: 200 OK (bản xem trước: số cũ / số mới, tổng tiền)
            end
        else AdjustmentKind = Cancellation
            API-->>UI: 200 OK (bản xem trước không có dòng, tổng = 0)
        end
    end
    deactivate API

    UI-->>KT: Hiển thị bản xem trước (khi bước 4 hợp lệ)
    KT->>UI: 5. Nhập lý do

    alt Nhân viên chọn "Hủy" (UC-43 A6)
        KT->>UI: 6. Chọn "Hủy"
        UI-->>KT: Đóng biểu mẫu, không lưu hồ sơ
    else Nhân viên chọn "Lưu nháp"
        KT->>UI: 6. Chọn "Lưu nháp"
        UI->>API: POST /api/v1/payment-sheets/{id}/adjustments<br/>{AdjustmentKind, Reason} + Header Idempotency-Key (UUID)
        activate API

        alt Thiếu lý do hoặc lý do > 1000 ký tự (UC-43 A7a)
            API-->>UI: 400 Bad Request
            UI-->>KT: Báo lỗi, quay lại bước 5
        else Đầu vào hợp lệ
            rect rgb(240, 248, 255)
                Note over API,DB: Transaction: Chống double submit + Kiểm tra lại + Tính lại từ nguồn + Lưu Nháp + Nhật ký
                API->>DB: BeginTransaction, giữ khóa lập bảng, SELECT bảng gốc FOR UPDATE<br/>& SELECT production_periods của bảng gốc FOR UPDATE
                API->>DB: Kiểm tra Idempotency-Key, trạng thái bảng gốc,<br/>bảng điều chỉnh đang xử lý và Hợp đồng Active
                alt Trùng Idempotency-Key cùng nội dung (Double submit - mục 5.5)
                    API->>DB: Rollback
                    API-->>UI: 200 OK (trả hồ sơ đã tạo trước đó)
                else Bảng gốc vừa đổi trạng thái hoặc vừa có hồ sơ khác (race condition)
                    API->>DB: Rollback
                    API-->>UI: 409 Conflict
                else Hợp lệ
                    API->>DB: 7. Tái đọc Sản lượng (Agreed) & dòng bảng gốc, tính lại như bước 5
                    alt Tổng tiền âm hoặc bảng Điều chỉnh không có dòng (UC-43 A7b, PAY-04)
                        API->>DB: Rollback
                        API-->>UI: 400 Bad Request
                        UI-->>KT: Báo lỗi dữ liệu điều chỉnh, quay lại bước 5
                    else Dữ liệu hợp lệ
                        API->>DB: 8. Cấp mã TT-YYYY-NNNN & INSERT payment_sheets<br/>(IsAdjustment = true, OriginalPaymentSheetId, AdjustmentKind,<br/>CustomerId, ContractId, PeriodId, DocumentTypeId = PaymentSheet,<br/>AdjustmentReason = Reason, Status = 'Draft', CreatedBy = currentUser.Id)
                        opt AdjustmentKind = Adjustment
                            API->>DB: INSERT payment_sheet_lines (đủ mọi dòng, số mới,<br/>UnitPrice, TaxRate, PriceListId chép từ bảng gốc)
                        end
                        Note over API,DB: Bảng thanh toán gốc giữ nguyên dữ liệu và trạng thái
                        API->>DB: 9. INSERT system_audit_logs (Action = 'CreatePaymentSheetAdjustment',<br/>EntityType = 'PaymentSheet', StatusAfter = 'Draft', Note = Reason, kèm OriginalPaymentSheetId)
                        DB-->>API: Commit
                        API-->>UI: 201 Created (chi tiết hồ sơ Nháp)
                        UI-->>KT: Thông báo thành công kèm nút "Gửi trình duyệt"
                    end
                end
            end
        end
        deactivate API
    end

    opt A9: Nhân viên chọn "Gửi trình duyệt"
        KT->>UI: Gửi đối soát (UC-40), Khách hàng đồng ý, rồi Gửi duyệt (UC-03)
        Note over UI,DB: Hồ sơ đi qua Phê duyệt (UC-41) và Ký điện tử (UC-16, UC-17) riêng như Bảng thanh toán thường
    end

    Note over KT,DB: Vòng đời sau duyệt: hồ sơ điều chỉnh / hủy tới Ký hoàn tất (SigningComplete) thì trong cùng transaction<br/>bảng gốc chuyển Hết hiệu lực (Expired). Hồ sơ bị Từ chối thì bảng gốc giữ nguyên.<br/>Ký thất bại hoặc bị hủy thì hồ sơ về Yêu cầu sửa (sơ đồ 5.3, PAY-07), xem docs/deferred.md mục Ký điện tử.
```

## Ghi chú đối chiếu đặc tả

- **Hậu điều kiện UC-43 "bảng gốc chuyển thành Hết hạn"**: đặc tả ghi bảng gốc đổi trạng thái ngay khi tạo hồ sơ. Sơ đồ giữ nguyên bảng gốc tới khi hồ sơ điều chỉnh / hủy Ký hoàn tất (PAY-05: hồ sơ phải đi hết quy trình duyệt và ký), để bảng gốc vẫn dùng được nếu hồ sơ bị Từ chối. Nhãn tiếng Việt dùng **Hết hiệu lực** (`Expired`) để không nhầm với Hợp đồng Hết hạn.
- **Tiền điều kiện "Đã ký"**: theo `CONTEXT.md` là **Ký hoàn tất** (`SigningComplete`). Đặc tả liệt kê hồ sơ đang xử lý là Draft, Pending Approval, Đang ký; sơ đồ mở rộng thành mọi trạng thái chưa kết thúc.
- **Bước 5 "các dòng thay đổi, số cũ/số mới"**: số mới không nhập tay mà lấy từ Sản lượng đã đối soát lại (PAY-02); đơn giá không đổi (PAY-03). Muốn đổi giá thì thuộc Phụ lục / phiên bản Bảng giá mới, không thuộc UC-43.
- **Loại hồ sơ và mã**: dùng chung Loại hồ sơ `PaymentSheet`, tiền tố `TT`; phân biệt bằng `IsAdjustment` và `AdjustmentKind`.
- **Đối soát trước khi gửi duyệt**: A9 đặc tả chuyển thẳng sang UC-03; sơ đồ đi qua UC-40 trước theo sơ đồ trạng thái 5.3 (Khách hàng đồng ý mới được gửi duyệt).
