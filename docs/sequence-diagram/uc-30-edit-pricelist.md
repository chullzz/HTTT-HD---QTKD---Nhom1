# [UC-30] Chỉnh sửa bảng giá (Sequence Diagram)

- **Actor**: Người phụ trách (`Owner` - Nhân viên Kinh doanh)
- **Mục tiêu**: Cập nhật thông tin phạm vi áp dụng, thời gian hiệu lực và các dòng giá của một bảng giá chưa duyệt (đang ở trạng thái `Draft`, `RevisionRequested` hoặc `Rejected`). Bảng giá bị từ chối hoặc yêu cầu sửa sau khi lưu sẽ chuyển về trạng thái `Draft` (Nháp) để sẵn sàng gửi duyệt lại (PRC-06, sơ đồ 5.2).
- **Ràng buộc nghiệp vụ & kỹ thuật chính**:
  - Tiền điều kiện trạng thái: Bảng giá phải ở trạng thái Nháp (`Draft`), Yêu cầu sửa (`RevisionRequested`), hoặc Từ chối (`Rejected`).
  - `PRC-05`: Bảng giá **chưa từng được sử dụng** để lập bất kỳ bảng thanh toán nào. Nếu đã lập bảng thanh toán, cấm sửa trực tiếp và bắt buộc tạo phiên bản mới (UC-31).
  - Chặn sửa trực tiếp theo trạng thái:
    - Đang Chờ duyệt (`PendingApproval`): Bị khóa, không cho chỉnh sửa.
    - Đã duyệt (`Approved`) hoặc Đang áp dụng (`Active`): Không cho sửa trực tiếp, yêu cầu tạo phiên bản mới (UC-31, PRC-04).
    - Bị thay thế (`Superseded`) hoặc Hết hiệu lực (`Expired`): Chỉ được xem.
  - Kiểm tra điều kiện dữ liệu (`PRC-01`, `PRC-02`, `PRC-03`), Hợp đồng bắt buộc và thời hạn Bảng giá trong Hợp đồng theo [ADR 0012](../adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md).
  - Kiểm soát xung đột đồng thời (**Optimistic Locking**): Sử dụng `RowVersion` để ngăn ghi đè mất mát dữ liệu (Lost Update).
  - Ghi nhật ký thao tác (`AuditLog`) kèm chi tiết các trường thay đổi (giá trị trước/sau).

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Owner as Người phụ trách (Nhân viên Kinh doanh)
    participant UI as Giao diện Web (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    Owner->>UI: 1. Mở chi tiết Bảng giá và bấm Chỉnh sửa
    UI->>API: GET /api/v1/pricelists/{id}/edit

    API->>DB: Đọc Bảng giá, kiểm tra số bảng thanh toán liên quan và ý kiến duyệt gần nhất
    DB-->>API: Dữ liệu Bảng giá, số lần lập thanh toán, nhận xét duyệt gần nhất

    alt Bảng giá đang ở trạng thái Chờ duyệt (PendingApproval)
        API-->>UI: 403 Forbidden (Bảng giá đang trong quy trình phê duyệt, không được sửa)
        UI-->>Owner: Khóa form, thông báo hồ sơ đang chờ duyệt
    else Bảng giá Đã duyệt (Approved) hoặc Đang áp dụng (Active)
        API-->>UI: 400 Bad Request (Bảng giá đã duyệt không được sửa trực tiếp, cần tạo phiên bản mới)
        UI-->>Owner: Thông báo không cho sửa trực tiếp, gợi ý tạo phiên bản mới (UC-31)
    else Bảng giá đã được dùng để lập bảng thanh toán (Vi phạm PRC-05)
        API-->>UI: 400 Bad Request (Bảng giá đã phát sinh bảng thanh toán, không được sửa)
        UI-->>Owner: Thông báo vi phạm PRC-05, hướng dẫn tạo phiên bản mới (UC-31)
    else Bảng giá Bị thay thế hoặc Hết hiệu lực
        API-->>UI: 400 Bad Request (Bảng giá đã kết thúc vòng đời, chỉ được xem)
        UI-->>Owner: Hiển thị chế độ chỉ đọc
    else Trạng thái cho phép sửa (Draft, RevisionRequested, Rejected)
        API-->>UI: 200 OK (Chi tiết Bảng giá, các dòng giá, RowVersion, nhận xét trước)
        UI-->>Owner: 3. Hiển thị Form chỉnh sửa (kèm lý do và góp ý của đợt duyệt trước nếu có)
        
        Owner->>UI: 4. Điều chỉnh phạm vi, ngày hiệu lực, đơn giá và nhấn Lưu
        
        UI->>UI: Kiểm tra dữ liệu tại client (Client validation)
        alt Dữ liệu client không hợp lệ
            UI-->>Owner: Đánh dấu các trường lỗi trên form
        else Dữ liệu client hợp lệ
            UI->>API: PUT /api/v1/pricelists/{id} (Payload cập nhật + RowVersion)

            API->>DB: Đọc Bảng giá theo Id để so khớp RowVersion
            DB-->>API: Trạng thái và RowVersion hiện tại trong DB

            alt Xung đột chỉnh sửa đồng thời (RowVersion không khớp - Optimistic Lock Conflict)
                API-->>UI: 409 Conflict (Bảng giá đã bị cập nhật bởi người khác)
                UI-->>Owner: Thông báo xung đột, tự động tải lại dữ liệu mới nhất
            else Kiểm tra dữ liệu nghiệp vụ (PRC-01, PRC-02, Đơn giá hợp lệ)
                alt Dữ liệu không hợp lệ (Ngày bắt đầu lớn hơn ngày kết thúc hoặc trùng dịch vụ)
                    API-->>UI: 400 Bad Request (Chi tiết các trường vi phạm PRC-01, PRC-02)
                    UI-->>Owner: Hiển thị thông báo lỗi, giữ nguyên dữ liệu trên form
                else Kiểm tra trùng lặp hiệu lực PRC-03
                    API->>DB: Kiểm tra chồng lấn thời gian hiệu lực với bảng giá đã duyệt khác
                    DB-->>API: Kết quả kiểm tra thời gian hiệu lực
                    
                    alt Bị trùng thời gian hiệu lực (Vi phạm PRC-03)
                        API-->>UI: 409 Conflict (Trùng thời gian hiệu lực với bảng giá đã có)
                        UI-->>Owner: Báo lỗi trùng hiệu lực, yêu cầu điều chỉnh lại ngày hiệu lực
                    else Hợp lệ toàn bộ
                        rect rgb(240, 248, 255)
                            Note over API,DB: Transaction: Cập nhật Bảng giá + Đưa về trạng thái Nháp + Ghi Audit Log
                            API->>DB: Cập nhật PriceLists (Phạm vi, Thời hạn, Status='Draft', RowVersion mới)
                            API->>DB: Cập nhật PriceListItems (Xóa dòng giá cũ, chèn danh sách dòng giá mới)
                            API->>DB: Ghi AuditLog (UserId, Action='EditPriceList', StatusBefore, StatusAfter='Draft', Thay đổi)
                            DB-->>API: Giao dịch thành công (Commit)
                        end

                        API-->>UI: 200 OK (Thông tin Bảng giá đã cập nhật ở trạng thái Draft)
                        UI-->>Owner: 7. Thông báo lưu thành công, hiển thị chi tiết kèm nút Gửi trình duyệt (UC-03)
                    end
                end
            end
        end
    end
```
