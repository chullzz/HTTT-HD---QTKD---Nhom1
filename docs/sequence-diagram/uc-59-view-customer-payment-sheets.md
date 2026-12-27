# [UC-59] Xem bảng thanh toán (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Mục tiêu**: Cho phép Khách hàng tra cứu danh sách và xem chi tiết các **Bảng thanh toán** (`PaymentSheet`) thuộc doanh nghiệp mình đã được gửi/hiển thị để kiểm tra, đối soát hoặc theo dõi sau phê duyệt, ký điện tử và phát hành — bao gồm các **Dòng thanh toán** (`PaymentSheetLine`) với đơn giá lưu cứng tại thời điểm tính (`PAY-03`, [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md)), sản lượng tính phí, thành tiền, thuế, tổng tiền, 3 trục trạng thái (đối soát, phê duyệt, ký điện tử) và tài liệu được phép tải — hoàn toàn ở chế độ chỉ đọc (PB-60, PAY-03, PAY-05).
- **Ràng buộc chính**:
  - **Xác thực & Cô lập phạm vi dữ liệu theo phiên (ADR 0010, PB-60)**:
    - Phiên Cổng khách hàng dùng scheme `CustomerPortal` (`user_sessions.user_type = 'CustomerPortal'`) và đọc danh tính qua `ICurrentCustomer`. Chưa đăng nhập, token hết hạn, phiên bị thu hồi hoặc token Người dùng nội bộ → `401 Unauthorized`.
    - Tài khoản khách hàng chưa liên kết 1:1 với Hồ sơ Khách hàng (`ICurrentCustomer.CustomerId == null`) → `403 Forbidden` mã `customer_portal.not_linked`, phân biệt rõ với trạng thái chưa có Bảng thanh toán (A1).
    - Mọi truy vấn lọc cứng `payment_sheets.customer_id = @customerId`, tuyệt đối không nhận `customerId` từ query string hay request body.
  - **Tiền điều kiện hiển thị & Whitelist trạng thái (UC-59, `PaymentSheet.cs`)**:
    - Không yêu cầu Bảng thanh toán phải ở trạng thái **Đã phát hành** (`Published`); ngay khi Kế toán gửi đối soát (UC-40), Bảng thanh toán được hiển thị cho Khách hàng kiểm tra, đối soát.
    - Loại bỏ tuyệt đối các trạng thái nội bộ chưa gửi Khách hàng, đang xử lý chỉnh sửa nội bộ hoặc đã bị hủy/thu hồi: `Draft`, `RevisionRequested`, `Rejected`, `Cancelled` (khớp `PaymentSheetSigningDocumentHandler.cs`, coi `Rejected`/`Cancelled` là `isRevoked`).
    - Whitelist trạng thái hiển thị trên Cổng khách hàng: `WaitingCustomer`, `CustomerDisputed`, `CustomerAgreed`, `Reconciled`, `PendingApproval`, `Approved`, `Signing`, `SigningComplete`, `Published`, `Expired` (gồm cả `Signing` để khớp `PaymentSheetSigningDocumentHandler.cs`; thực tế `PaymentSheet.Status` thường giữ `Approved` kèm `esign_sessions.Status = 'Signing'`). Bộ lọc `status` từ client luôn giao với whitelist này.
    - Với Bảng thanh toán đang ở `CustomerDisputed` (đang chờ Kế toán điều chỉnh theo UC-39) hoặc `Expired` (đã bị thay thế bởi Hồ sơ điều chỉnh theo UC-43), chỉ hiển thị trạng thái hiện tại kèm cảnh báo và liên kết tới Hồ sơ điều chỉnh mới (nếu có), **không cung cấp bản xuất cũ làm bản hiệu lực** (A2).
  - **Dữ liệu dòng dịch vụ, snapshot đơn giá & nhiều Bảng giá theo dòng (PB-60, PAY-03, ADR 0018)**:
    - Theo [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), mỗi `PaymentSheetLine` gom theo cặp `(ServiceId, PriceListId)` và lưu cứng tại thời điểm lập: `PriceListId` (truy xuất Mã `BG-YYYY-NNNN` & `VersionNumber`), Đơn vị tính (`Unit`), Sản lượng tính phí (`Quantity`), **Đơn giá tại thời điểm tính phí** (`UnitPrice`), Thành tiền (`LineTotal`), Thuế suất (`TaxRate`), Tiền thuế (`TaxAmount`); phần tổng hợp gồm Tiền trước thuế (`Subtotal`), Tổng thuế (`TotalTax`), Tổng tiền (`GrandTotal`).
    - Các phiên bản Bảng giá hoặc Thuế suất tạo sau không làm thay đổi số liệu trên Bảng thanh toán đã lập (`PAY-03`).
    - Nếu là **Hồ sơ điều chỉnh** (`IsAdjustment = true`), hiển thị rõ liên kết tới Bảng thanh toán gốc (`OriginalPaymentSheetId`) và thông tin đối chiếu số cũ (`PreviousQuantity`, `PreviousUnitPrice` nếu có).
  - **Hiển thị đầy đủ 3 trục trạng thái (PB-60, ADR 0003, ADR 0015)**:
    - **Trạng thái đối soát** (`ReconciliationStatus` / `Status`): `PaymentSheet.ReconciliationStatus` cho phép `null` và dữ liệu từ TASK-90/seed dùng xen kẽ `"PendingCustomerReconciliation"`/`"WaitingCustomer"`, `"Agreed"`/`"CustomerAgreed"`, `"Disputed"`/`"CustomerDisputed"`. API chuẩn hóa về 3 trạng thái hiển thị: Chờ khách hàng đối soát (`WaitingCustomer`), Khách hàng đã đồng ý (`CustomerAgreed`), Khách hàng báo sai (`CustomerDisputed`); khi `ReconciliationStatus` là `null`, fallback suy ra từ `PaymentSheet.Status`.
    - **Trạng thái phê duyệt nội bộ** (`Status` & tóm tắt `ApprovalInstance` mới nhất nếu đã trình duyệt): Chưa trình duyệt (`WaitingCustomer`/`CustomerAgreed`/`Reconciled`/`CustomerDisputed`), Chờ duyệt (`PendingApproval`), Đã duyệt (`Approved` / `Signing`), Ký hoàn tất (`SigningComplete`), Đã phát hành (`Published`), Hết hiệu lực do điều chỉnh (`Expired`). Không lộ nhận xét thẩm định nội bộ nhạy cảm.
    - **Trạng thái ký điện tử**: đọc Phiên ký (`esign_sessions`) mới nhất gắn `(DocumentType = 'PaymentSheet', DocumentId = paymentSheet.Id)` theo [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md) và `EsignSessionStatuses` (`CONTEXT.md`): Chưa gửi ký / Chờ gửi ký (`PendingSend`) / Đang ký (`Signing`, kèm Lượt ký hiện tại) / Ký thành công (`Signed`) / Ký thất bại (`Failed`) / Hủy ký (`Cancelled`).
  - **Bảo vệ bất biến bảng đã duyệt / đã ký (PB-60, PAY-05)**:
    - Cổng khách hàng hoàn toàn chỉ đọc đối với nội dung Bảng thanh toán; không cung cấp thao tác hay endpoint nào để sửa trực tiếp dòng dịch vụ, sản lượng, đơn giá hoặc số tiền.
    - Bảng đã duyệt (`Approved`), đã ký (`SigningComplete`) hoặc đã phát hành (`Published`) tuyệt đối không cho sửa trực tiếp; nếu phát hiện sai lệch (A3), Khách hàng chỉ gửi phản hồi thành bản ghi riêng qua [UC-54](uc-54-submit-document-feedback.md) (khi thuộc whitelist chờ Khách hàng xử lý) hoặc yêu cầu Kế toán lập **Hồ sơ điều chỉnh** (`IsAdjustment = true`, UC-43, `PAY-05`) / đề nghị đối chiếu công nợ (UC-63).
  - **Lọc tệp nội bộ & Tài liệu được phép tải (`StoredAttachment.Visibility`, `AttachmentVisibilities.IsCustomerVisible`)**:
    - Chỉ trả và chỉ cho tải các tệp thuộc phạm vi Khách hàng: các mục trong `payment_sheets.attachments` (JSONB) thỏa `AttachmentVisibilities.IsCustomerVisible(attachment)` (`Visibility = Customer`), tệp xuất đối soát PDF/Excel (UC-40), hoặc bản PDF cố định / đã ký từ `esign_sessions.pdf_file_path` (ADR 0015).
    - Loại bỏ tuyệt đối tệp nội bộ (`Visibility = Internal`, hồ sơ giải trình/đối chiếu nội bộ của phòng Kế toán) ở cả API chi tiết lẫn API tải tệp (`404 Not Found`), đồng thời chặn tải tệp của bản đã thu hồi hoặc không còn hiệu lực (`Draft`, `RevisionRequested`, `Rejected`, `Cancelled`, `CustomerDisputed`, `Expired` — A2).
  - **Chỉ đọc & Ghi nhận lượt truy cập (UC-59 bước 6)**:
    - Truy vấn dữ liệu dùng `AsNoTracking`, tuyệt đối không làm thay đổi nội dung hay trạng thái `payment_sheets`. Nếu hệ thống bật ghi nhật ký truy cập (bước 6), ghi bản ghi chỉ-thêm vào `system_audit_logs` (`Action = 'ViewPaymentSheet'` / `'DownloadPaymentSheetAttachment'`, `CustomerAccountId = @customerAccountId`).
- **Đặc tả & Schema**: [UC-59 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [UC-38](uc-38-create-payment-sheet.md), [UC-52](uc-52-view-customer-pending-documents.md), [UC-53](uc-53-confirm-document.md), [UC-54](uc-54-submit-document-feedback.md), [UC-60](uc-60-customer-electronic-signing.md), [UC-61](uc-61-customer-decline-request-resend.md), [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), [ADR 0015 (đề xuất)](../adr/0015-shared-electronic-signing-session.md), [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md), PB-60 (#248), PAY-03, PAY-05, [PaymentSheet.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheet.cs), [PaymentSheetLine.cs](../../backend/src/Qtkd.Api/Billing/PaymentSheetLine.cs), [EsignSession.cs](../../backend/src/Qtkd.Api/System/EsignSession.cs), [StoredAttachment.cs](../../backend/src/Qtkd.Api/Attachments/StoredAttachment.cs).
- **Triển khai**: Các endpoint `/api/v1/customer-portal/payment-sheets...` đã triển khai ở TASK-96 (#291), thống nhất prefix với `CustomerAccountsController.cs` và `CustomerPortalDocumentsController.cs`.

---

## 1. Mở mục Bảng thanh toán và tra cứu danh sách (Luồng chính bước 1–2 & Ngoại lệ Auth, A1)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant Guard as Auth & Portal Guard
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KH->>UI: 1. Mở mục "Bảng thanh toán" trên Cổng khách hàng<br/>(có thể lọc theo Hợp đồng, Kỳ thanh toán hoặc Trạng thái)
    UI->>API: GET /api/v1/customer-portal/payment-sheets?contractId=&periodId=&status=<br/>(kèm Bearer Access Token)
    API->>Guard: Xác thực scheme CustomerPortal, kiểm tra user_sessions và ICurrentCustomer

    alt Chưa đăng nhập, token hết hạn, phiên đã bị thu hồi hoặc token Người dùng nội bộ
        Guard-->>UI: 401 Unauthorized ("Phiên đăng nhập không hợp lệ hoặc không thuộc Cổng khách hàng")
        UI-->>KH: Chuyển hướng về trang Đăng nhập Cổng khách hàng
    else Tài khoản khách hàng chưa liên kết Hồ sơ Khách hàng (ICurrentCustomer.CustomerId IS NULL)
        Guard-->>UI: 403 Forbidden {code: "customer_portal.not_linked"}
        UI-->>KH: Thông báo tài khoản chưa liên kết Hồ sơ Khách hàng, hướng dẫn liên hệ Bộ phận Kinh doanh
    else Phiên Cổng khách hàng hợp lệ và đã liên kết (@customerId = ICurrentCustomer.CustomerId)
        Guard->>API: Cho qua kèm @customerId
        activate API

        API->>DB: 2. Truy vấn chỉ đọc (AsNoTracking):<br/>SELECT ps.id, ps.code, ps.contract_id, c.code AS contract_code, ps.period_id, pp.period_name,<br/>pp.period_start, pp.period_end, ps.is_adjustment, ps.original_payment_sheet_id,<br/>ps.subtotal, ps.total_tax, ps.grand_total, ps.status, ps.reconciliation_status,<br/>es.status AS esign_status<br/>FROM payment_sheets ps<br/>JOIN contracts c ON ps.contract_id = c.id<br/>JOIN production_periods pp ON ps.period_id = pp.id<br/>LEFT JOIN LATERAL (SELECT status FROM esign_sessions WHERE document_type = 'PaymentSheet' AND document_id = ps.id ORDER BY created_at DESC LIMIT 1) es ON true<br/>WHERE ps.customer_id = @customerId<br/>AND (@contractId IS NULL OR ps.contract_id = @contractId)<br/>AND (@periodId IS NULL OR ps.period_id = @periodId)<br/>AND ps.status IN ('WaitingCustomer', 'CustomerDisputed', 'CustomerAgreed', 'Reconciled',<br/>'PendingApproval', 'Approved', 'Signing', 'SigningComplete', 'Published', 'Expired')<br/>AND (@status IS NULL OR ps.status = @status)<br/>(Khóa cứng whitelist: loại bỏ tuyệt đối Draft, RevisionRequested, Rejected, Cancelled)<br/>ORDER BY ps.created_at DESC
        DB-->>API: Danh sách Bảng thanh toán thuộc @customerId (hoặc rỗng)

        alt Không có Bảng thanh toán nào thuộc Khách hàng (Luồng phụ A1)
            API-->>UI: 200 OK {items: [], totalCount: 0}
            UI-->>KH: Hiển thị thông báo "Quý khách chưa có bảng thanh toán nào", kết thúc Use Case
        else Có dữ liệu Bảng thanh toán
            API-->>UI: 200 OK {items: [{id, code, contractCode, periodName, periodStart, periodEnd, isAdjustment,<br/>subtotal, totalTax, grandTotal, reconciliationStatus, approvalStatus, esignStatus, status}], totalCount}
            UI-->>KH: Hiển thị danh sách Bảng thanh toán (mã TT-YYYY-NNNN, Hợp đồng, Kỳ thanh toán, Tổng tiền,<br/>cờ Hồ sơ điều chỉnh nếu có) cùng 3 cột trạng thái: Đối soát / Phê duyệt / Ký điện tử
        end
        deactivate API
    end
```

---

## 2. Xem chi tiết Bảng thanh toán, tải tài liệu được phép, ghi nhận lượt truy cập và xử lý ngoại lệ (Luồng chính bước 3–6 & Ngoại lệ A2, A3)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Storage as Lưu trữ tệp (IAttachmentStorage)
    end

    KH->>UI: 3. Chọn một Bảng thanh toán cần xem chi tiết (@id)
    UI->>API: GET /api/v1/customer-portal/payment-sheets/{id}<br/>(kèm Bearer Access Token)
    activate API

    API->>DB: Truy vấn chỉ đọc (AsNoTracking) bản ghi payment_sheets:<br/>WHERE id = @id AND customer_id = @customerId
    DB-->>API: Bản ghi PaymentSheet (hoặc null)

    alt Bảng thanh toán không tồn tại hoặc thuộc Khách hàng khác
        API-->>UI: 404 Not Found ("Bảng thanh toán không tồn tại hoặc không thuộc quyền truy cập")
        UI-->>KH: Thông báo không tìm thấy Bảng thanh toán (không lộ sự tồn tại bản ghi của Khách hàng khác)
    else Bảng thanh toán thuộc @customerId nhưng đã bị thu hồi / hủy / về trạng thái nội bộ (Draft / RevisionRequested / Rejected / Cancelled — Luồng phụ A2)
        API-->>UI: 409 Conflict ("Bảng thanh toán đang cập nhật hoặc đã thu hồi")
        UI-->>KH: Thông báo không thể mở và không cung cấp bản không còn hiệu lực
    else Bảng thanh toán hợp lệ thuộc @customerId và nằm trong whitelist hiển thị
        API->>DB: Truy vấn chỉ đọc (AsNoTracking) dữ liệu chi tiết:<br/>- payment_sheet_lines psl JOIN services s JOIN price_lists pl ON psl.price_list_id = pl.id (PAY-03, ADR 0018)<br/>- contracts c & production_periods pp (thông tin Hợp đồng & Kỳ thanh toán)<br/>- esign_sessions mới nhất theo (DocumentType = 'PaymentSheet', DocumentId = @id) (ADR 0015)<br/>- tóm tắt trạng thái duyệt & liên kết Hồ sơ điều chỉnh (OriginalPaymentSheetId / bản điều chỉnh mới nếu có)
        DB-->>API: Chi tiết dòng dịch vụ (đơn giá snapshot), 3 trục trạng thái, liên kết điều chỉnh & danh sách tệp

        API->>API: Lọc tệp nội bộ & kiểm tra hiệu lực bản xuất:<br/>- Với payment_sheets.attachments (JSONB): chỉ giữ StoredAttachment thỏa AttachmentVisibilities.IsCustomerVisible (Visibility = 'Customer'),<br/>loại bỏ tuyệt đối tệp Visibility = 'Internal'<br/>- Bổ sung tệp xuất đối soát (UC-40) và bản PDF cố định / đã ký từ esign_sessions (nếu có)<br/>- Nếu status IN ('CustomerDisputed', 'Expired') (Luồng phụ A2): đánh dấu isEffective = false, chặn tải bản cũ làm bản hiệu lực

        opt 6. Ghi nhận lượt truy cập (nếu chức năng nhật ký xem được bật — không sửa payment_sheets)
            API->>DB: INSERT INTO system_audit_logs<br/>(Action = 'ViewPaymentSheet', CustomerAccountId = @customerAccountId,<br/>EntityType = 'PaymentSheet', EntityId = @id, CreatedAt = UTC_NOW)
            DB-->>API: Đã lưu nhật ký truy cập
        end

        API-->>UI: 200 OK {id, code, contractCode, periodName, periodStart, periodEnd, isAdjustment, adjustmentKind, adjustmentReason, originalPaymentSheet?,<br/>adjustmentPaymentSheet?, isEffective, reconciliationStatus, approvalStatus, esignSessionSummary,<br/>lines: [{serviceCode, serviceName, priceListCode, priceListVersion, unit, quantity, unitPrice, lineTotal, taxRate, taxAmount}],<br/>subtotal, totalTax, grandTotal, attachments: [chỉ tệp phạm vi Customer / PDF ký điện tử], allowedActions[]}

        alt Bảng đang bị báo sai (CustomerDisputed) hoặc đã hết hiệu lực do điều chỉnh (Expired) (Luồng phụ A2)
            UI-->>KH: 4. Hiển thị trạng thái hiện tại ở chế độ chỉ đọc kèm cảnh báo bản cũ không còn hiệu lực<br/>(và liên kết mở Hồ sơ điều chỉnh mới nếu đã lập), không cung cấp nút tải bản cũ làm bản hiệu lực
        else Bảng thanh toán còn hiệu lực (WaitingCustomer / CustomerAgreed / Reconciled / PendingApproval / Approved / Signing / SigningComplete / Published)
            UI-->>KH: 4. Hiển thị chi tiết ở chế độ chỉ đọc (không cho sửa trực tiếp — PB-60, PAY-05):<br/>- Kỳ thanh toán, Hợp đồng, cờ Hồ sơ điều chỉnh (nếu có)<br/>- Bảng Dòng thanh toán: Dịch vụ, Mã/Phiên bản Bảng giá (ADR 0018), ĐVT, Sản lượng tính phí,<br/>Đơn giá tại thời điểm tính (PAY-03), Thành tiền, Thuế suất, Tiền thuế<br/>- Tổng hợp: Tiền trước thuế (Subtotal), Tổng thuế (TotalTax), Tổng tiền (GrandTotal)<br/>- 3 trục trạng thái: Đối soát / Phê duyệt nội bộ / Ký điện tử (PendingSend | Signing | Signed | Failed | Cancelled)<br/>- Lối tắt phù hợp trạng thái: Xác nhận (UC-53) khi WaitingCustomer, Ký (UC-60) / Từ chối ký (UC-61) khi Approved + Signing lượt KH khớp người ký được chỉ định (ADR 0015)

            opt 5. Khách hàng chọn xem hoặc tải tài liệu được phép (tệp đối soát, tệp Customer hoặc bản PDF đã ký)
                KH->>UI: Chọn xem / tải tài liệu (@attachmentId)
                UI->>API: GET /api/v1/customer-portal/payment-sheets/{id}/attachments/{attachmentId}
                API->>DB: Xác minh payment_sheets.id = @id thuộc @customerId,<br/>status NOT IN ('Draft', 'RevisionRequested', 'Rejected', 'Cancelled', 'CustomerDisputed', 'Expired') (A2),<br/>và attachmentId thuộc nhóm Visibility = 'Customer' hoặc tệp đối soát / PDF từ esign_sessions
                DB-->>API: Metadata tệp (storagePath, fileName, contentType) hoặc null

                alt Bảng không tồn tại / không thuộc @customerId hoặc tệp là Visibility = 'Internal'
                    API-->>UI: 404 Not Found ("Tài liệu không khả dụng")
                    UI-->>KH: Thông báo không thể mở tài liệu và không cung cấp tệp
                else Bảng thuộc @customerId nhưng không còn hiệu lực (A2)
                    API-->>UI: 409 Conflict ("Bản thanh toán không còn hiệu lực")
                    UI-->>KH: Thông báo bản thanh toán không còn hiệu lực và không cung cấp tệp
                else Metadata hợp lệ thuộc phạm vi Khách hàng
                    API->>Storage: OpenRead(storagePath)
                    alt IAttachmentStorage.OpenRead trả null (tệp vật lý không tồn tại hoặc ngoài thư mục lưu trữ)
                        Storage-->>API: null
                        API-->>UI: 404 Not Found ("Tài liệu không còn khả dụng")
                        UI-->>KH: Thông báo tài liệu không còn khả dụng
                    else Mở luồng đọc tệp thành công
                        Storage-->>API: Stream nội dung tệp
                        opt 6. Ghi nhận lượt tải tài liệu (nếu bật nhật ký truy cập)
                            API->>DB: INSERT INTO system_audit_logs<br/>(Action = 'DownloadPaymentSheetAttachment', CustomerAccountId = @customerAccountId,<br/>EntityType = 'PaymentSheet', EntityId = @id, ChangesJson = {attachmentId, fileName})
                        end
                        API-->>UI: 200 OK (stream nội dung tệp kèm Content-Type và Content-Disposition)
                        UI-->>KH: Mở xem trước hoặc tải xuống tài liệu
                    end
                end
            end

            opt Khách hàng phát hiện sai lệch trên Bảng thanh toán (Luồng phụ A3)
                alt Đang chờ đối soát (WaitingCustomer) hoặc Đã duyệt đang ở lượt Khách hàng ký khớp người ký được chỉ định (Approved + esign_sessions.Status = 'Signing', ADR 0015)
                    KH->>UI: Chọn "Phản hồi / Đề nghị chỉnh sửa"
                    UI-->>KH: Chuyển sang [UC-54] Phản hồi / đề nghị chỉnh sửa hồ sơ<br/>(lưu bản ghi riêng customer_requests, không sửa trực tiếp bảng đã duyệt/ký — PAY-05), kết thúc UC-59
                else Đã duyệt / Đã ký / Đã phát hành và không nằm trong whitelist chờ xử lý của UC-54
                    UI-->>KH: Hiển thị thông báo "Bảng thanh toán đã duyệt/ký không thể sửa trực tiếp (PAY-05)",<br/>hướng dẫn liên hệ Bộ phận Kế toán lập Hồ sơ điều chỉnh (UC-43) hoặc gửi đề nghị đối chiếu công nợ (UC-63)
                end
            end
        end
    end
    deactivate API

    Note over UI,DB: Mọi truy vấn UC-59 lọc cứng theo @customerId (ADR 0010), hiển thị đơn giá snapshot bất biến theo từng PaymentSheetLine (PAY-03, ADR 0018),<br/>lọc bỏ tuyệt đối tệp Visibility = 'Internal' và không cho sửa trực tiếp Bảng thanh toán đã duyệt/ký (PB-60, PAY-05).
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ theo `CONTEXT.md`**:
  - Dùng đúng các khái niệm: **Khách hàng** (`Customer`), **Tài khoản khách hàng** (`CustomerAccount`), **Cổng khách hàng**, **Phiên Cổng khách hàng** (`UserSession`, `UserType = CustomerPortal`), **Hợp đồng** (`Contract`), **Kỳ sản lượng** (`ProductionPeriod`), **Bảng giá** (`PriceList`), **Bảng thanh toán** (`PaymentSheet`), **Dòng thanh toán** (`PaymentSheetLine`), **Hồ sơ điều chỉnh** (`PaymentSheet.IsAdjustment`), **Trạng thái đối soát bảng thanh toán** (`PaymentSheet.ReconciliationStatus`), **Phiên ký** (`EsignSession`), **Lượt ký** (`SignRounds`), **Tệp đính kèm** (`Attachment`), và **Nhật ký thao tác** (`SystemAuditLog`).
- **Đồng bộ trạng thái Phiên ký (`EsignSessionStatuses`) & Schema `PaymentSheet`**:
  - Sử dụng chính xác 5 trạng thái Phiên ký trong `CONTEXT.md` và `EsignDevSeed.cs` (TASK-62): `PendingSend` (Chờ gửi ký), `Signing` (Đang ký), `Signed` (Ký thành công), `Failed` (Ký thất bại), `Cancelled` (Hủy ký).
  - Liên kết `PriceListId` trên từng `PaymentSheetLine` (unique `(PaymentSheetId, ServiceId, PriceListId)`) theo [ADR 0018](../adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md) để hiển thị rõ đơn giá snapshot từng Bảng giá kể cả khi đổi giá giữa kỳ (`PAY-03`); EF Core migration đã triển khai ở TASK-89.
  - Cột `payment_sheets.attachments` (JSONB) áp dụng nhất quán cơ chế `StoredAttachment.Visibility` (`Customer` | `Internal`) và `AttachmentVisibilities.IsCustomerVisible` từ TASK-69 (`Attachments/StoredAttachment.cs`), đã triển khai đồng bộ cho cả UC-58 và UC-59.
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-60 (#248), `PAY-03`, `PAY-05` & đặc tả UC-59**:
  1. **Hiển thị các dòng dịch vụ, đơn giá tại thời điểm tính phí, sản lượng tính phí, thành tiền, thuế và tổng tiền**: trả đầy đủ `PaymentSheetLine` (`Service`, `PriceListCode/Version`, `Unit`, `Quantity`, `UnitPrice` snapshot, `LineTotal`, `TaxRate`, `TaxAmount`) cùng `Subtotal`, `TotalTax`, `GrandTotal`.
  2. **Xem được trạng thái đối soát, phê duyệt và ký**: tách rõ 3 trục trạng thái Đối soát (`ReconciliationStatus`), Phê duyệt nội bộ (`PaymentSheet.Status`) và Ký điện tử (`esign_sessions.Status` + Lượt ký hiện tại).
  3. **Chỉ xem bảng thanh toán của khách hàng mình**: xác thực `CustomerPortal`, kiểm tra `ICurrentCustomer.CustomerId` (`401` / `403 customer_portal.not_linked`), lọc cứng `payment_sheets.customer_id = @customerId`, loại trạng thái nội bộ/đã hủy (`Draft`, `RevisionRequested`, `Rejected`, `Cancelled`) và lọc bỏ tuyệt đối tệp `Visibility = Internal`.
  4. **Bảng đã duyệt/ký không cho sửa trực tiếp**: toàn bộ luồng chỉ đọc (`AsNoTracking`), không có thao tác chỉnh sửa trực tiếp; sai lệch xử lý qua [UC-54](uc-54-submit-document-feedback.md) (khi thuộc whitelist) hoặc quy trình Hồ sơ điều chỉnh (UC-43, `PAY-05`), còn bản đang cập nhật/đã thu hồi/hết hiệu lực bị chặn tải làm bản hiệu lực (A2).
