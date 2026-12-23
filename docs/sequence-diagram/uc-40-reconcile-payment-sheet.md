# [UC-40] Đối soát bảng thanh toán với khách hàng & Kiểm tra PAY-04 (Sequence Diagram)

- **Actor**: Nhân viên Kế toán (tác nhân phụ: Khách hàng trên Cổng khách hàng / kênh Email ngoài hệ thống).
- **Mục tiêu**: Xuất **Bảng thanh toán** (`PaymentSheet`) ra tệp **PDF** hoặc **Excel** (`.xlsx`), gửi đối soát với Khách hàng và ghi nhận kết quả **Đồng ý** hoặc **Báo sai** (`ReconciliationStatus`); đồng thời khóa điều kiện **PAY-04** (chặn gửi duyệt khi tổng tiền âm hoặc thiếu dòng dịch vụ bắt buộc) (`PB-42`, `PAY-04`).
- **Định nghĩa dòng dịch vụ bắt buộc (`PAY-04`)**:
  1. Bảng thanh toán phải có ít nhất một `PaymentSheetLine` (`Lines.Count > 0`).
  2. Mọi Dịch vụ có Sản lượng đã khóa & đã được Khách hàng đồng ý (`Agreed`) trong `ProductionPeriod` tương ứng của Hợp đồng (hoặc dịch vụ bắt buộc theo điều khoản Hợp đồng/Kỳ sản lượng) đều phải có mặt trong `PaymentSheetLines` (không được thiếu hoặc bị xóa mất dòng dịch vụ phát sinh trong kỳ).
  3. Không có dòng nào có `LineTotal < 0` và tổng tiền thanh toán phải không âm (`GrandTotal >= 0`, `Subtotal >= 0`).
  - Khi vi phạm bất kỳ điều kiện nào ở trên: **chặn gửi duyệt** (`POST /api/v1/payment-sheets/{id}/submit`, `UC-03`) với `400 Bad Request` (`PAY-04`) và cảnh báo ngay trên giao diện trước khi xuất/gửi đối soát.

---

## Đối chiếu `PaymentSheet.Status` trong code với đề bài mục 5.3

Bảng ánh xạ giữa sơ đồ trạng thái ở [đề bài mục 5.3](../de-bai.md#53-trạng-thái-bảng-thanh-toán) và `PaymentSheet.Status` đang có trong [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs), [BillingDevSeed.cs](../../backend/src/Qtkd.Api/Billing/BillingDevSeed.cs), [PaymentSheetSigningDocumentHandler.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetSigningDocumentHandler.cs):

| Trạng thái đề bài 5.3 | Trạng thái trong code (`PaymentSheet.Status`) | Ghi chú đối chiếu |
| --- | --- | --- |
| `Draft` / `Calculated` | `Draft` | Gộp `Draft` và `Calculated`: `UC-38` tính tiền xong lưu thẳng `Draft` (`Subtotal`, `TotalTax`, `GrandTotal` đã tính sẵn). |
| `Reconciled` | `WaitingCustomer`, `CustomerAgreed`, `CustomerDisputed`, `Reconciled` | Code tách chi tiết các bước đối soát (`WaitingCustomer` → `CustomerAgreed` / `CustomerDisputed` → `Reconciled`) kèm cột `ReconciliationStatus` (`PendingCustomerReconciliation`, `Agreed`, `Disputed`, `PendingReReconciliation`). |
| `Submitted` | `PendingApproval` | Theo [ADR 0003](../adr/0003-gop-submitted-va-under-review.md): dùng thống nhất `PendingApproval` trên toàn hệ thống. |
| `Revision` | `RevisionRequested` | Nhất quán tên enum phê duyệt (`ContractStatus.RevisionRequested`). |
| `Rejected` | `Rejected` | Khớp 1-1. |
| `Approved` | `Approved` | Khớp 1-1 (`PAY-06`: điều kiện gửi ký điện tử). |
| `Signing` | `Signing` | Đang chờ các lượt ký điện tử (Ban Giám đốc → Khách hàng). |
| `Signed` | `SigningComplete` | Callback lượt ký cuối thành công cập nhật `SigningComplete` (`PaymentSheetSigningDocumentHandler`). |
| `Issued` | `Published` | Phát hành bảng thanh toán đã ký và ghi nhận công nợ (`TASK-79`). |
| *(Mở rộng)* | `Expired` | Trạng thái mở rộng trong comment `PaymentSheet.cs` cho bảng quá hạn; giữ dự phòng nếu áp dụng sau. |

---

## 1. Xuất PDF/Excel và Gửi đối soát Bảng thanh toán (UC-40 bước 1–6 & A6)

```mermaid
sequenceDiagram
    autonumber
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web (Frontend)
    participant API as Billing Controller
    participant Export as PDF/Excel Exporter
    participant Storage as Lưu trữ tệp (IAttachmentStorage)
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    KT->>UI: 1. Mở chi tiết Bảng thanh toán → chọn "Xuất tệp" hoặc "Gửi đối soát"
    UI->>API: GET /api/v1/payment-sheets/{id}/export?format=pdf|xlsx
    API->>DB: SELECT PaymentSheet + PaymentSheetLines + Customer + Contract
    DB-->>API: Dữ liệu Bảng thanh toán
    API->>Export: Kết xuất tệp PDF hoặc Excel (.xlsx)
    Export-->>API: Luồng tệp kết xuất
    API-->>UI: 200 OK (tải tệp PDF/Excel về máy Kế toán)

    opt Kế toán chọn "Gửi đối soát cho Khách hàng" (UC-40 bước 3–6)
        KT->>UI: 2. Chọn định dạng gửi (PDF/Excel), nhập ghi chú → bấm "Gửi đối soát"
        UI->>API: POST /api/v1/payment-sheets/{id}/send-reconciliation<br/>{Format: "pdf"|"xlsx", Note, ExpectedVersion}
        activate API

        API->>DB: SELECT PaymentSheet, PaymentSheetLines & ProductionVolumes của PeriodId
        DB-->>API: Dữ liệu Bảng thanh toán & danh sách Dịch vụ trong kỳ

        API->>API: 3. Kiểm tra trạng thái cho phép đối soát (Draft, RevisionRequested, CustomerDisputed)<br/>và kiểm tra PAY-04 (có dòng, đủ dịch vụ bắt buộc của kỳ, GrandTotal >= 0)

        alt Trạng thái không hợp lệ hoặc vi phạm PAY-04 (âm tiền / thiếu dòng bắt buộc)
            API-->>UI: 400 Bad Request / 409 Conflict (chi tiết lỗi)
            UI-->>KT: Báo lỗi, yêu cầu chỉnh sửa (UC-39) trước khi gửi
        else Đủ điều kiện gửi đối soát
            API->>Export: 4. Kết xuất tệp đối soát (PDF hoặc Excel)
            alt Xuất tệp thất bại (UC-40 A6)
                Export-->>API: Lỗi kết xuất
                API-->>UI: 500 / 503 (Xuất tệp thất bại, cho phép thử lại)
                UI-->>KT: Báo lỗi và giữ nguyên trạng thái cũ để thử lại
            else Xuất tệp thành công
                API->>Storage: Lưu tệp đối soát (Visibility = Customer)
                Storage-->>API: Metadata StoredAttachment
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: cập nhật Status, Attachments, Notification, AuditLog
                    API->>DB: 5. UPDATE payment_sheets SET Status = 'WaitingCustomer',<br/>ReconciliationStatus = 'PendingCustomerReconciliation',<br/>Attachments = append(StoredAttachment), Version = Version + 1, UpdatedAt = UtcNow
                    API->>DB: INSERT notifications cho Khách hàng (nếu có tài khoản Cổng KH)
                    API->>DB: INSERT system_audit_logs (Action = 'SendPaymentSheetReconciliation')
                    DB-->>API: Commit
                end
                API-->>UI: 200 OK (Status = WaitingCustomer, ReconciliationStatus = PendingCustomerReconciliation)
                UI-->>KT: 6. Thông báo đã gửi đối soát thành công & hiển thị tệp đã phát hành
            end
        end
        deactivate API
    end
```

---

## 2. Ghi nhận kết quả Khách hàng Đồng ý / Báo sai & Chặn gửi duyệt theo PAY-04 (UC-40 bước 7–10, A8, A9)

```mermaid
sequenceDiagram
    autonumber
    actor KH as Khách hàng
    actor KT as Nhân viên Kế toán
    participant UI as Giao diện Web / Portal
    participant API as Billing / Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    alt Khách hàng chưa phản hồi (UC-40 A8)
        Note over UI,DB: Status giữ WaitingCustomer / ReconciliationStatus = PendingCustomerReconciliation.<br/>Chưa cho phép gửi duyệt nội bộ (UC-03).
    else Khách hàng phản hồi trên Cổng KH (UC-53 / UC-54) hoặc Kế toán ghi nhận kết quả thủ công
        alt Khách hàng "Đồng ý" (UC-40 bước 9)
            KH->>UI: Xác nhận Đồng ý (UC-53) hoặc Kế toán chọn "Ghi nhận Khách hàng đồng ý"
            UI->>API: POST /api/v1/payment-sheets/{id}/reconcile-result<br/>{Outcome: "Agreed", Note, ExpectedVersion} (kèm tệp xác nhận nếu có)
            API->>DB: UPDATE payment_sheets SET Status = 'CustomerAgreed',<br/>ReconciliationStatus = 'Agreed', Version = Version + 1, UpdatedAt = UtcNow<br/>+ INSERT system_audit_logs (Action = 'ReconcilePaymentSheetAgreed')
            API-->>UI: 200 OK (CustomerAgreed / Agreed)
            UI-->>KT: Cho phép bấm "Gửi trình duyệt" (UC-03)

            KT->>UI: Bấm "Gửi trình duyệt" (UC-03)
            UI->>API: POST /api/v1/payment-sheets/{id}/submit
            API->>API: Kiểm tra PAY-04 (GrandTotal >= 0 & đủ dòng dịch vụ bắt buộc của kỳ)
            alt Tổng tiền âm hoặc thiếu dòng dịch vụ bắt buộc (PAY-04)
                API-->>UI: 400 Bad Request (Vi phạm PAY-04: tổng tiền âm hoặc thiếu dịch vụ bắt buộc)
                UI-->>KT: Chặn gửi duyệt, yêu cầu Kế toán chỉnh sửa lại (UC-39)
            else Đạt PAY-04
                API->>DB: Khởi tạo ApprovalInstance (ADR 0005), chuyển PaymentSheet.Status = 'PendingApproval'
                API-->>UI: 200 OK (PendingApproval)
                UI-->>KT: Thông báo đã gửi duyệt thành công
            end
        else Khách hàng "Báo sai" (UC-40 A9)
            KH->>UI: Gửi phản hồi Báo sai (UC-54) hoặc Kế toán chọn "Ghi nhận Khách hàng báo sai"
            UI->>API: POST /api/v1/payment-sheets/{id}/reconcile-result<br/>{Outcome: "Disputed", Note, ExpectedVersion}
            API->>DB: UPDATE payment_sheets SET Status = 'CustomerDisputed',<br/>ReconciliationStatus = 'Disputed', Version = Version + 1, UpdatedAt = UtcNow<br/>+ INSERT system_audit_logs (Action = 'ReconcilePaymentSheetDisputed')
            API-->>UI: 200 OK (CustomerDisputed / Disputed)
            UI-->>KT: Hiển thị nội dung báo sai → Kế toán quay lại UC-39 chỉnh sửa bảng và gửi đối soát lại
        end
    end
```

## Ghi chú đối chiếu đặc tả

- **Đặc tả & Rule**: [UC-39, UC-40 trong docs/suc/suc33-48.md](../suc/suc33-48.md), [UC-53](uc-53-confirm-document.md), [UC-54](uc-54-submit-document-feedback.md), PB-41 (#239), PB-42 (#240), PAY-04, PAY-05, [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md).
- **Triển khai**: Thiết kế cho TASK-90 (#285, Sprint 4).
