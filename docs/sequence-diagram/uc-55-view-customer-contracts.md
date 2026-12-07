# [UC-55] Tra cứu hợp đồng và phụ lục của tôi (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Mục tiêu**: Cho phép Khách hàng xem danh sách, tìm kiếm/lọc, mở chi tiết và xem/tải Tệp đính kèm được phép xem của các **Hợp đồng** và **Phụ lục** thuộc doanh nghiệp mình, trong đó mọi Phụ lục đều được thể hiện gắn với Hợp đồng gốc tương ứng mà không làm thay đổi dữ liệu (PB-56).
- **Ràng buộc chính**:
  - **Xác thực & Liên kết Tài khoản khách hàng (ADR 0010, TASK-24.1)**:
    - Dùng scheme `CustomerPortal` và `ICurrentCustomer`. Phiên hết hạn/chưa đăng nhập → `401 Unauthorized` (A1); token nội bộ bị từ chối ở scheme `CustomerPortal`; tài khoản chưa liên kết Hồ sơ Khách hàng (`ICurrentCustomer.CustomerId == null`) → `403 Forbidden` mã `customer_portal.not_linked` (phân biệt rõ với trạng thái không có hợp đồng A2).
    - Mọi truy vấn lọc cứng theo `contracts.customer_id = @customerId` từ phiên đăng nhập, tuyệt đối không nhận `customerId` từ query string hay request body.
  - **Mô hình Hợp đồng gốc và Phụ lục (ADR 0014)**:
    - Phụ lục là dòng trong bảng `contracts` với `IsAddendum = true`, `ParentContractId` trỏ về Hợp đồng gốc, mã `<mã HĐ gốc>-PLnn`, lưu loại thay đổi ở `ChangeTypes`. Không tách bảng riêng.
  - **Lọc trạng thái và phạm vi Tệp đính kèm được phép hiển thị cho Khách hàng (PB-56, ADR 0003, ADR 0013)**:
    - Mặc định chỉ hiển thị Hợp đồng và Phụ lục ở các trạng thái cho phép Khách hàng tra cứu khớp với triển khai TASK-24.1 (`CustomerAccountsController.Contracts` & `CustomerAccountTests`): **Đã duyệt** (`Approved`), **Hiệu lực** (`Active`), **Hết hạn** (`Expired`).
    - Tuyệt đối không lộ các bản nháp, đang trình duyệt nội bộ hoặc đã bị loại bỏ (`Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`, `Cancelled`). Mọi bộ lọc theo `status` từ giao diện đều phải giao với whitelist trạng thái cho phép.
    - **Phạm vi Tệp đính kèm được phép xem/tải**: chỉ cung cấp nhóm tệp dành cho Khách hàng của các Hợp đồng/Phụ lục ở trạng thái cho phép (tệp hợp đồng/phụ lục chính thức đã phát hành hoặc bản PDF đã ký điện tử từ `esign_sessions`); loại trừ hoàn toàn tài liệu nội bộ, tệp thẩm định/ghi chú nội bộ hoặc tệp chưa được đánh dấu phát hành cho Khách hàng.
  - **Chỉ đọc & Bảo toàn dữ liệu**: Toàn bộ truy vấn dùng `AsNoTracking`; thao tác tra cứu và tải Tệp đính kèm không làm thay đổi dữ liệu Hợp đồng hay Phụ lục.
  - **Kế thừa API sẵn có**: Mở rộng trực tiếp từ endpoint `GET /api/v1/customer-portal/contracts` đã triển khai trong `CustomerAccountsController.cs` (TASK-24.1).
- **Đặc tả**: [UC-55 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [UC-56](uc-56-request-contract-change.md), [UC-57](uc-57-view-customer-pricelists.md), [ADR 0010](../adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md), [ADR 0013](../adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md), [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md), PB-56 (#154).

---

## 1. Tra cứu, tìm kiếm và lọc danh sách Hợp đồng cùng Phụ lục gắn theo (Luồng chính bước 1–4 & Ngoại lệ A1, A2)

```mermaid
sequenceDiagram
    autonumber
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant Guard as Auth & Portal Guard
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    KH->>UI: 1. Mở mục "Hợp đồng và phụ lục của tôi" trên Cổng khách hàng
    UI->>API: GET /api/v1/customer-portal/contracts?q=&status=&includeAddenda=true<br/>(kèm Bearer Access Token)
    API->>Guard: Xác thực scheme CustomerPortal, kiểm tra user_sessions và ICurrentCustomer
    activate Guard

    alt Chưa đăng nhập, token hết hạn, phiên đã bị thu hồi hoặc token Người dùng nội bộ (Luồng phụ A1)
        Guard-->>UI: 401 Unauthorized ("Phiên đăng nhập đã hết hạn hoặc không thuộc Cổng khách hàng")
        deactivate Guard
        UI-->>KH: Chuyển hướng về trang Đăng nhập Cổng khách hàng (quay lại bước 1)
    else Tài khoản khách hàng chưa liên kết Hồ sơ Khách hàng (ICurrentCustomer.CustomerId IS NULL)
        Guard-->>UI: 403 Forbidden {code: "customer_portal.not_linked"}
        deactivate Guard
        UI-->>KH: Thông báo tài khoản chưa liên kết Hồ sơ Khách hàng, hướng dẫn liên hệ Bộ phận Kinh doanh
    else Phiên Cổng khách hàng hợp lệ và đã liên kết (@customerId = ICurrentCustomer.CustomerId)
        Guard->>API: Cho qua kèm @customerId
        deactivate Guard
        activate API

        API->>DB: 2. Truy vấn chỉ đọc (AsNoTracking) trên bảng contracts:<br/>SELECT id, code, name, is_addendum, parent_contract_id, status,<br/>effective_date, expiry_date, contract_value, currency, change_types<br/>FROM contracts<br/>WHERE customer_id = @customerId<br/>AND status IN ('Approved', 'Active', 'Expired')<br/>ORDER BY created_at DESC<br/>(Gom các Phụ lục IsAddendum = true gắn với Hợp đồng gốc qua ParentContractId — ADR 0014)
        DB-->>API: Danh sách Hợp đồng gốc kèm danh sách Phụ lục liên kết

        alt Không có Hợp đồng / Phụ lục nào thuộc Khách hàng (Luồng phụ A2)
            API-->>UI: 200 OK [] (danh sách rỗng)
            deactivate API
            UI-->>KH: Hiển thị thông báo "Quý khách chưa có hợp đồng hoặc phụ lục nào", kết thúc Use Case
        else Có dữ liệu Hợp đồng / Phụ lục
            API-->>UI: 200 OK [{id, code, name, status, effectiveDate, expiryDate, contractValue, currency,<br/>addenda: [{id, code, name, parentContractId, status, effectiveDate, expiryDate, changeTypes}]}]
            deactivate API
            UI-->>KH: 3. Hiển thị danh sách Hợp đồng (mã HD-YYYY-NNNN, trạng thái, thời gian hiệu lực, thông tin chính)<br/>cùng các Phụ lục (<mã HĐ gốc>-PLnn) thể hiện gắn trực tiếp với Hợp đồng gốc tương ứng

            opt 4. Khách hàng tìm kiếm theo mã/tên hoặc lọc theo trạng thái
                KH->>UI: Nhập từ khóa (q) hoặc chọn trạng thái lọc (Approved / Active / Expired)
                UI->>API: GET /api/v1/customer-portal/contracts?q=...&status=...&includeAddenda=true
                activate API
                API->>DB: Truy vấn lại bảng contracts (AsNoTracking) với customer_id = @customerId,<br/>khóa cứng whitelist status IN ('Approved', 'Active', 'Expired') giao với bộ lọc q / status<br/>(từ chối hoặc trả rỗng nếu status nằm ngoài whitelist như Draft / PendingApproval)
                DB-->>API: Danh sách khớp điều kiện (giữ nguyên liên kết Phụ lục -> Hợp đồng gốc)
                API-->>UI: 200 OK (danh sách đã lọc hoặc rỗng nếu không có kết quả phù hợp)
                deactivate API
                UI-->>KH: Cập nhật danh sách hiển thị (hoặc báo không tìm thấy kết quả phù hợp bộ lọc)
            end
        end
    end
```

---

## 2. Xem chi tiết Hợp đồng hoặc Phụ lục và xem/tải Tệp đính kèm (Luồng chính bước 5–6 & Ngoại lệ A3)

```mermaid
sequenceDiagram
    autonumber
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant API as Customer Portal API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Storage as Lưu trữ tệp (AttachmentStorage)

    KH->>UI: 5. Chọn một Hợp đồng hoặc một Phụ lục trong danh sách
    UI->>API: GET /api/v1/customer-portal/contracts/{id}<br/>(kèm Bearer Access Token; dùng chung cho cả Hợp đồng gốc và Phụ lục theo ADR 0014)
    activate API

    API->>DB: Truy vấn chỉ đọc (AsNoTracking) bản ghi contracts WHERE id = @id<br/>AND customer_id = @customerId AND status IN ('Approved', 'Active', 'Expired')
    DB-->>API: Bản ghi Hợp đồng / Phụ lục (hoặc null)

    alt Hồ sơ không tồn tại, thuộc Khách hàng khác hoặc đang ở trạng thái nội bộ chưa được xem (Luồng phụ A3)
        API-->>UI: 404 Not Found / 403 Forbidden ("Hồ sơ không khả dụng hoặc bạn không có quyền truy cập")
        deactivate API
        UI-->>KH: Hiển thị thông báo không thể mở hồ sơ và không cung cấp tài liệu
    else Hồ sơ hợp lệ và thuộc Khách hàng đang đăng nhập
        alt Là Phụ lục (IsAddendum = true)
            API->>DB: Truy vấn kèm thông tin Hợp đồng gốc theo id = ParentContractId AND customer_id = @customerId
            DB-->>API: Thông tin Hợp đồng gốc liên quan
        else Là Hợp đồng gốc (IsAddendum = false)
            API->>DB: Truy vấn danh sách Phụ lục con theo ParentContractId = @id AND customer_id = @customerId<br/>AND status IN ('Approved', 'Active', 'Expired')
            DB-->>API: Danh sách Phụ lục gắn với Hợp đồng gốc
        end

        API-->>UI: 200 OK {id, code, name, isAddendum, parentContract?, addenda[], status,<br/>effectiveDate, expiryDate, contractValue, currency, paymentTerms, serviceTerms,<br/>changeTypes, attachments: [chỉ tệp phạm vi Customer / bản đã ký]}
        deactivate API
        UI-->>KH: 6. Hiển thị chi tiết ở chế độ chỉ đọc kèm danh sách Tệp đính kèm được phép xem/tải:<br/>- Nếu là Phụ lục: hiển thị rõ khối liên kết Hợp đồng gốc và loại thay đổi (ChangeTypes)<br/>- Nếu là Hợp đồng gốc (Approved/Active): hiển thị danh sách Phụ lục con và lối tắt "Đề nghị thay đổi" (UC-56)

        opt Khách hàng chọn xem hoặc tải một Tệp đính kèm
            KH->>UI: Chọn xem trước hoặc tải xuống Tệp đính kèm
            UI->>API: GET /api/v1/customer-portal/contracts/{id}/attachments/{attachmentId}
            activate API
            API->>DB: Xác minh contracts.id = @id thuộc @customerId, status IN ('Approved','Active','Expired'),<br/>và attachmentId thuộc nhóm tệp phạm vi Customer trong attachments (JSONB) hoặc bản PDF đã ký (esign_sessions)
            DB-->>API: Metadata tệp (storagePath, fileName, contentType) hoặc null

            alt Tệp không còn khả dụng, bị gỡ hoặc Khách hàng không có quyền truy cập (Luồng phụ A3)
                API-->>UI: 404 Not Found / 403 Forbidden ("Tài liệu không còn khả dụng hoặc không có quyền truy cập")
                UI-->>KH: Hiển thị thông báo và không cung cấp tài liệu
            else Tệp hợp lệ và tồn tại trong kho lưu trữ
                API->>Storage: Đọc luồng tệp theo storagePath
                alt Tệp vật lý không tồn tại trên lưu trữ (Luồng phụ A3)
                    Storage-->>API: FileNotFound
                    API-->>UI: 404 Not Found ("Tài liệu không còn khả dụng")
                    UI-->>KH: Thông báo tài liệu không còn khả dụng
                else Đọc tệp thành công
                    Storage-->>API: Nội dung tệp
                    API-->>UI: 200 OK (stream nội dung tệp kèm Content-Type và Content-Disposition)
                    UI-->>KH: Mở xem trước hoặc tải xuống Tệp đính kèm
                end
            end
            deactivate API
        end
    end

    Note over UI,DB: Mọi thao tác tra cứu và tải tài liệu trên Cổng khách hàng đều lọc cứng theo @customerId<br/>và chỉ đọc (AsNoTracking), không làm thay đổi dữ liệu Hợp đồng hay Phụ lục (PB-56, UC-55).
```

## Ghi chú đối chiếu đặc tả

- **Khớp nối với code hiện hữu trên `main` và các ADR**:
  - Endpoint `GET /api/v1/customer-portal/contracts` đã có bản nền từ TASK-24.1 (`CustomerAccountsController.cs`, đang trả mảng JSON cho trạng thái `Approved`/`Active`/`Expired` và được khóa bằng integration test `CustomerAccountTests.Linked_account_sees_only_its_own_contracts`). Khi triển khai TASK-70 (PB-56) sẽ mở rộng hỗ trợ tìm kiếm/lọc (`q`, `status`), gom nhóm Phụ lục (`IsAddendum`, `ParentContractId` theo [ADR 0014](../adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)), xem chi tiết và tải Tệp đính kèm mà vẫn giữ tương thích ngược với test hiện hữu (nếu nhóm quyết định hiển thị thêm trạng thái `Cancelled` hoặc bọc response `{items, totalCount}` thì cần cập nhật kèm `CustomerAccountTests`).
  - **Phân loại phạm vi Tệp đính kèm khi triển khai TASK-70**: `StoredAttachment` (`Attachments/StoredAttachment.cs`) hiện chưa có trường phân biệt tệp nội bộ và tệp cung cấp cho Khách hàng. Khi triển khai PB-56, bổ sung thuộc tính phân loại phạm vi (ví dụ `Visibility = Customer | Internal` hoặc cờ `IsCustomerVisible`, không trả tệp nội bộ ra Cổng khách hàng) và lọc cứng ngay tại cả API chi tiết lẫn API tải tệp.
  - Từ chi tiết Hợp đồng ở trạng thái `Approved` hoặc `Active`, Khách hàng có thể chuyển trực tiếp sang [UC-56 Gửi đề nghị thay đổi hợp đồng](uc-56-request-contract-change.md).
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-56 (#154) & UC-55**:
  1. Chỉ xem được Hợp đồng và Phụ lục thuộc Khách hàng đang đăng nhập (`ICurrentCustomer.CustomerId`); tách biệt lỗi chưa liên kết (`customer_portal.not_linked`) với trạng thái chưa có dữ liệu (A2) và chặn lộ các bản nội bộ (`Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`).
  2. Hiển thị đầy đủ mã hồ sơ (`HD-YYYY-NNNN` / `<mã HĐ gốc>-PLnn`), trạng thái, thời gian hiệu lực và thông tin chính; hỗ trợ tìm kiếm/lọc.
  3. Mở được chi tiết và xem/tải Tệp đính kèm được phép xem; xử lý ngoại lệ A3 khi tài liệu không còn khả dụng hoặc không đủ quyền.
  4. Phụ lục được liên kết rõ ràng với Hợp đồng gốc ở cả màn hình danh sách lẫn màn hình chi tiết mà không làm thay đổi dữ liệu Hợp đồng/Phụ lục.
