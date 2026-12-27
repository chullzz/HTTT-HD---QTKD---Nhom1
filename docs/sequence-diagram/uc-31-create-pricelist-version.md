# [UC-31] Tạo phiên bản mới bảng giá (Sequence Diagram)

Gia hạn theo [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md) dùng cùng API tạo phiên bản với `IsRenewal = true`, giữ nguyên Dịch vụ và đơn giá, bắt đầu ngày sau khi bản cũ hết hạn. Một phiên bản kế tiếp đã tồn tại sẽ được mở để tiếp tục xử lý.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    box rgb(255,255,255)
    actor Sales as Nhân viên Kinh doanh
    participant UI as Trang Bảng giá
    participant API as API Bảng giá
    participant DB as PostgreSQL
    end
    UI->>API: GET /pricelists/expiry-alerts khi mở trang và mỗi phút
    API->>DB: Tìm bảng hết hạn trong 14 ngày hoặc đã quá hạn, Hợp đồng còn hạn dài hơn
    API->>DB: Kiểm tra giá tiếp nối cho toàn bộ Dịch vụ và phiên bản đang xử lý
    API-->>UI: Cảnh báo trong phạm vi phụ trách
    Sales->>UI: Gia hạn bảng giá, chọn ngày kết thúc mới
    UI->>API: POST /pricelists/{id}/versions với IsRenewal và Idempotency-Key
    API->>DB: Khóa, kiểm Hợp đồng, ngày, giá và phiên bản kế tiếp
    API->>DB: Lưu phiên bản Nháp, Dòng giá và Nhật ký gia hạn
    API-->>UI: Chi tiết bản gia hạn để gửi Ban Giám đốc duyệt
```

- **Actor**: Nhân viên Kinh doanh (`SalesStaff`)
- **Mục tiêu**: Tạo phiên bản mới của bảng giá từ bảng giá đang dùng (`Approved`, `Active` hoặc `Expired`) để điều chỉnh đơn giá hoặc bổ sung dịch vụ (theo nhu cầu kinh doanh hoặc theo Phụ lục hợp đồng thay đổi đơn giá), trong khi vẫn giữ nguyên bảng giá hiện hành áp dụng cho đến khi phiên bản mới có hiệu lực (PB-33, PRC-04).
- **Ràng buộc nghiệp vụ & kỹ thuật chính**:
  - **Tiền điều kiện**: Bảng giá gốc phải ở trạng thái Đã phê duyệt (`Approved`), Đang áp dụng (`Active`) hoặc Hết hiệu lực (`Expired`), với Hợp đồng còn hợp lệ. Nếu bảng giá đang ở trạng thái Nháp (`Draft`) hoặc Từ chối (`Rejected`), hệ thống từ chối và hướng dẫn chỉnh sửa trực tiếp qua [UC-30](uc-30-edit-pricelist.md).
  - **Phiên bản kế tiếp**: Mỗi phiên bản chỉ có một bản kế tiếp đang xử lý hoặc đã duyệt. Khi bản kế tiếp đã tồn tại, hệ thống dẫn tới bản đó. Bản bị Từ chối có thể được sửa lại nếu chưa có bản kế tiếp khác được xử lý.
  - **Kế thừa & Tăng phiên bản**: Phiên bản mới kế thừa toàn bộ phạm vi áp dụng (`Customer` / `Contract`), sao chép các dòng giá hiện tại; số phiên bản tự động tăng (`Version = ParentVersion + 1`), trạng thái ban đầu là Nháp (`Draft`), gắn liên kết `ParentPriceListId`.
  - **Ràng buộc thời gian hiệu lực**:
    - Ngày bắt đầu không lớn hơn ngày kết thúc và cả kỳ nằm trong thời hạn Hợp đồng (`PRC-02`, [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md)).
    - Ngày bắt đầu của phiên bản mới phải sau ngày bắt đầu của phiên bản hiện hành.
    - Không chồng lấn thời gian hiệu lực với bảng giá khác ngoài phiên bản đang được thay thế (`PRC-03`).
    - Khi tạo theo Phụ lục hợp đồng (`UC-28`), hệ thống tự động điền ngày hiệu lực theo ngày hiệu lực của phụ lục (Luồng ngoại lệ A1).
  - **Tính toàn vẹn thanh toán**: Bảng thanh toán đã lập trước đó vẫn giữ nguyên đơn giá cũ theo đúng phiên bản tại thời điểm phát sinh (`PAY-03`).
  - **Idempotency-Key & Audit Logging**: Áp dụng `Idempotency-Key` chống double submit và ghi nhận lịch sử thay đổi kèm lý do vào `AuditLogs`.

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

    NVKD->>UI: 1. Mở chi tiết Bảng giá đang áp dụng và chọn "Tạo phiên bản mới"
    UI->>API: GET /api/v1/pricelists/{id}/new-version-context
    
    API->>DB: Truy vấn Bảng giá gốc, kiểm tra phiên bản con và phụ lục liên quan
    DB-->>API: Thông tin Bảng giá gốc, phiên bản con (nếu có), danh sách phụ lục

    alt Bảng giá gốc chưa được duyệt (đang là Draft, RevisionRequested, Rejected)
        API-->>UI: 400 Bad Request ("Bảng giá chưa được duyệt, vui lòng chỉnh sửa trực tiếp")
        UI-->>NVKD: Thông báo từ chối, gợi ý chuyển sang màn hình Chỉnh sửa bảng giá (UC-30)
    else Bảng giá gốc đã có phiên bản con chưa hoàn tất (đang Draft hoặc PendingApproval)
        API-->>UI: 409 Conflict ("Đã tồn tại phiên bản mới đang chờ xử lý", draftChildId)
        UI-->>NVKD: Cảnh báo phiên bản mới đang dở dang, tự động mở phiên bản đó để tiếp tục
    else Bảng giá gốc hợp lệ (Status = Approved, Active hoặc Expired)
        API-->>UI: 200 OK (Thông tin Bảng giá gốc, Dòng giá hiện tại, Phiên bản kế tiếp, Phụ lục khả dụng)
        UI-->>NVKD: 2. Hiển thị Form tạo phiên bản mới (Kế thừa phạm vi & dòng giá cũ, Version = Current + 1)
        
        opt NVKD chọn tạo phiên bản theo Phụ lục hợp đồng thay đổi đơn giá (Luồng A1)
            NVKD->>UI: Chọn Phụ lục hợp đồng tương ứng (UC-25, UC-28)
            UI->>UI: Tự động gán ngày bắt đầu hiệu lực theo ngày hiệu lực của Phụ lục
        end

        NVKD->>UI: 3. Điều chỉnh đơn giá / dòng dịch vụ, nhập ngày hiệu lực mới, lý do thay đổi và nhấn "Lưu nháp"
        
        UI->>UI: Kiểm tra dữ liệu tại client (Client-side validation)
        alt Dữ liệu không hợp lệ tại client (Thiếu lý do, ngày sai định dạng, đơn giá <= 0)
            UI-->>NVKD: Đánh dấu các trường lỗi, giữ nguyên dữ liệu đã nhập
        else Dữ liệu hợp lệ tại client
            UI->>API: POST /api/v1/pricelists/{id}/versions (Payload + Idempotency-Key)
            
            API->>API: Kiểm tra Idempotency-Key (Chống double submit)
            alt Yêu cầu đã được thực hiện trước đó (Trùng Idempotency-Key)
                API-->>UI: 200 OK (Dữ liệu phiên bản mới đã tạo)
                UI-->>NVKD: Hiển thị chi tiết phiên bản mới đã tạo
            else Yêu cầu mới hợp lệ
                API->>DB: Kiểm tra trạng thái hiện tại của Bảng giá gốc và khóa dòng (Optimistic Check)
                DB-->>API: Trạng thái và Version hiện tại của Bảng giá gốc

                alt Bảng giá gốc đã bị thay đổi trạng thái hoặc không còn hợp lệ
                    API-->>UI: 400 Bad Request ("Trạng thái bảng giá gốc đã thay đổi")
                    UI-->>NVKD: Báo lỗi, yêu cầu tải lại dữ liệu mới nhất
                else Bảng giá gốc hợp lệ
                    API->>API: Kiểm tra quy tắc nghiệp vụ thời gian hiệu lực (PRC-02)
                    alt Ngày bắt đầu > Ngày kết thúc hoặc Ngày bắt đầu <= Ngày bắt đầu bản gốc
                        API-->>UI: 400 Bad Request ("Thời gian hiệu lực không hợp lệ so với phiên bản hiện hành")
                        UI-->>NVKD: Báo lỗi thời gian hiệu lực, yêu cầu nhập lại
                    else Thời gian hợp lệ cơ bản
                        API->>DB: Kiểm tra chồng lấn thời gian hiệu lực với các bảng giá khác ngoài bản gốc (PRC-03)
                        DB-->>API: Danh sách bảng giá trùng (nếu có)

                        alt Bị chồng lấn hiệu lực với bảng giá khác đang áp dụng (Vi phạm PRC-03)
                            API-->>UI: 409 Conflict ("Trùng thời gian hiệu lực với bảng giá khác", mã bảng giá trùng)
                            UI-->>NVKD: Cảnh báo trùng hiệu lực, hiển thị mã bảng giá bị trùng và yêu cầu điều chỉnh
                        else Không bị trùng thời gian hiệu lực (Hợp lệ)
                            rect rgb(240, 248, 255)
                                Note over API,DB: Transaction: Tạo Bảng giá phiên bản mới + Dòng giá + Ghi Audit Log
                                API->>DB: INSERT INTO PriceLists (Code, Version=Parent.Version+1, ParentPriceListId, Status='Draft', EffectiveStartDate, EffectiveEndDate, ScopeType, TargetId, ChangeReason, ...)
                                API->>DB: INSERT INTO PriceListItems (PriceListId, ServiceId, Unit, UnitPrice, Note, ...)
                                API->>DB: INSERT INTO AuditLogs (UserId, Action='CreatePriceListVersion', OldVersion=Parent.Version, NewVersion, Reason, Status='Draft', ...)
                                DB-->>API: Giao dịch thành công (Commit)
                            end

                            API-->>UI: 201 Created (Chi tiết Bảng giá phiên bản mới ở trạng thái Draft)
                            UI-->>NVKD: 4. Thông báo tạo thành công, hiển thị màn hình so sánh đơn giá cũ/mới (Diff View) kèm nút "Gửi trình duyệt" (UC-03)
                        end
                    end
                end
            end
        end
    end
```
