# [UC-30] Chỉnh sửa bảng giá (Sequence Diagram)

- **Actor**: Người phụ trách (`Owner` - Nhân viên Kinh doanh)
- **Mục tiêu**: Cập nhật thông tin phạm vi áp dụng, thời gian hiệu lực và các dòng giá của một bảng giá chưa duyệt (đang ở trạng thái `Draft`, `RevisionRequested` hoặc `Rejected`). Bảng giá bị từ chối hoặc yêu cầu sửa sau khi lưu sẽ chuyển về trạng thái `Draft` (Nháp) để sẵn sàng gửi duyệt lại (PRC-06, sơ đồ 5.2).
- **Ràng buộc nghiệp vụ & kỹ thuật chính**:
  - Tiền điều kiện trạng thái: Bảng giá phải ở trạng thái "Nháp" (`Draft`), "Yêu cầu sửa" (`RevisionRequested`), hoặc "Từ chối" (`Rejected`).
  - `PRC-05`: Bảng giá **chưa từng được sử dụng** để lập bất kỳ bảng thanh toán nào. Nếu đã lập bảng thanh toán, cấm sửa trực tiếp và bắt buộc tạo phiên bản mới (UC-31).
  - Chặn sửa trực tiếp theo trạng thái:
    - Đang "Chờ duyệt" (`PendingApproval`): Bị khóa, không cho chỉnh sửa.
    - Đã "Đã phê duyệt" (`Approved`) hoặc "Đang áp dụng" (`Active`): Không cho sửa trực tiếp, yêu cầu tạo phiên bản mới (UC-31, PRC-04).
    - "Bị thay thế" (`Superseded`) hoặc "Hết hiệu lực" (`Expired`): Chỉ được xem.
  - Kiểm tra điều kiện dữ liệu (`PRC-01`, `PRC-02`, `PRC-03`).
  - Kiểm soát xung đột đồng thời (**Optimistic Locking**): Sử dụng `RowVersion` để ngăn ghi đè mất mát dữ liệu (Lost Update).
  - Ghi nhật ký thao tác (`AuditLog`) kèm chi tiết các trường thay đổi (giá trị trước/sau).

```mermaid
sequenceDiagram
    autonumber
    actor Owner as Người phụ trách (Nhân viên Kinh doanh)
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)

    Owner->>UI: 1. Mở chi tiết Bảng giá & chọn "Chỉnh sửa"
    UI->>API: GET /api/v1/pricelists/{id}/edit
    activate API

    API->>DB: SELECT p.*, c.Status as CustomerStatus, cnt.Status as ContractStatus,<br/>(SELECT COUNT(1) FROM BillingStatements WHERE PriceListId = p.Id) as BillingCount,<br/>(SELECT Comments FROM ApprovalInstanceSteps WHERE ... ORDER BY Id DESC LIMIT 1) as LastComment<br/>FROM PriceLists p ... WHERE p.Id = @Id
    DB-->>API: Trả về dữ liệu Bảng giá, số lần dùng lập thanh toán và nhận xét duyệt gần nhất

    alt Bảng giá đang ở trạng thái "Chờ duyệt" (PendingApproval)
        API-->>UI: 403 Forbidden ("Bảng giá đang trong quy trình phê duyệt, không được chỉnh sửa")
        UI-->>Owner: Khóa form, thông báo bảng giá đang chờ duyệt
    else Bảng giá đã "Đã duyệt" (Approved) hoặc "Đang áp dụng" (Active)
        API-->>UI: 400 Bad Request ("Bảng giá đã duyệt không được sửa trực tiếp; vui lòng tạo phiên bản mới theo UC-31")
        UI-->>Owner: Thông báo không cho sửa trực tiếp, hiển thị nút "Tạo phiên bản mới (UC-31)"
    else Bảng giá đã được dùng để lập bảng thanh toán (Vi phạm PRC-05)
        API-->>UI: 400 Bad Request ("Bảng giá đã phát sinh bảng thanh toán (PRC-05); vui lòng tạo phiên bản mới")
        UI-->>Owner: Thông báo vi phạm PRC-05, gợi ý tạo phiên bản mới (UC-31)
    else Bảng giá "Bị thay thế" hoặc "Hết hiệu lực"
        API-->>UI: 400 Bad Request ("Bảng giá đã kết thúc vòng đời, chỉ được xem")
        UI-->>Owner: Hiển thị chế độ chỉ xem (Read-only)
    else Trạng thái hợp lệ (Draft, RevisionRequested, hoặc Rejected)
        API-->>UI: 200 OK (Chi tiết Bảng giá, các dòng giá, RowVersion, Lịch sử ý kiến người duyệt)
        deactivate API
        UI-->>Owner: 3. Hiển thị Form chỉnh sửa (kèm lý do/góp ý của người duyệt nếu bị Từ chối hoặc Yêu cầu sửa)
        
        Owner->>UI: 4. Điều chỉnh phạm vi áp dụng, thời gian hiệu lực, các dòng đơn giá & nhấn "Lưu"
        
        UI->>UI: Kiểm tra dữ liệu tại client (Client validation)
        alt Dữ liệu client không hợp lệ
            UI-->>Owner: Đánh dấu các trường lỗi trên form
        else Dữ liệu client hợp lệ
            UI->>API: PUT /api/v1/pricelists/{id} (Payload cập nhật + RowVersion)
            activate API

            API->>DB: SELECT Id, Status, RowVersion FROM PriceLists WHERE Id = @Id
            DB-->>API: Trả về trạng thái và RowVersion hiện tại trong DB

            alt Xung đột chỉnh sửa đồng thời (RowVersion không khớp - Optimistic Lock Conflict)
                API-->>UI: 409 Conflict ("Bảng giá đã bị người khác sửa đổi kể từ lúc mở form")
                UI-->>Owner: Thông báo xung đột, tự động tải lại dữ liệu mới nhất để người dùng cập nhật lại
            else Kiểm tra dữ liệu nghiệp vụ (PRC-01, PRC-02, Đơn giá > 0)
                alt Dữ liệu không hợp lệ (Ngày bắt đầu > Ngày kết thúc hoặc trùng dịch vụ)
                    API-->>UI: 400 Bad Request (Chi tiết các trường vi phạm PRC-01, PRC-02)
                    UI-->>Owner: Hiển thị thông báo lỗi, giữ nguyên dữ liệu trên form
                else Kiểm tra trùng lặp hiệu lực PRC-03
                    API->>DB: Kiểm tra chồng lấn thời gian hiệu lực với bảng giá đã duyệt/áp dụng khác (loại trừ chính bảng giá này)
                    DB-->>API: Danh sách bảng giá trùng (nếu có)
                    
                    alt Bị trùng thời gian hiệu lực (Vi phạm PRC-03)
                        API-->>UI: 409 Conflict (Trùng thời gian hiệu lực kèm thông tin bảng giá trùng)
                        UI-->>Owner: Báo lỗi trùng hiệu lực, yêu cầu điều chỉnh lại ngày hiệu lực
                    else Hợp lệ toàn bộ
                        rect rgb(240, 248, 255)
                            Note over API,DB: Transaction: Cập nhật Bảng giá + Chuyển trạng thái về Nháp + Audit Log
                            API->>DB: UPDATE PriceLists SET ScopeType=@ScopeType, TargetId=@TargetId,<br/>EffectiveStartDate=@StartDate, EffectiveEndDate=@EndDate,<br/>Status = 'Draft', -- Nếu trước đó là Rejected/RevisionRequested thì chuyển về Draft<br/>RowVersion = NEW_VERSION WHERE Id = @Id
                            API->>DB: DELETE FROM PriceListItems WHERE PriceListId = @Id;<br/>INSERT INTO PriceListItems (PriceListId, ServiceId, UnitPrice, ...);
                            API->>DB: INSERT INTO AuditLogs (UserId, Action='EditPriceList', StatusBefore=@OldStatus, StatusAfter='Draft', Changes=@FieldChanges, ...)
                            DB-->>API: Giao dịch thành công (Commit)
                        end

                        API-->>UI: 200 OK (Thông tin Bảng giá đã cập nhật ở trạng thái Draft)
                        deactivate API
                        UI-->>Owner: 7. Thông báo lưu thành công, hiển thị chi tiết bảng giá kèm nút "Gửi trình duyệt (UC-03)"
                    end
                end
            end
        end
    end
```
