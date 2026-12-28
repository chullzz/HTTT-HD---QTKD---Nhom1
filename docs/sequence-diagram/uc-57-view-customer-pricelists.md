# [UC-57] Xem bảng giá đang áp dụng và lịch sử phiên bản (Sequence Diagram)

- **Actor**: Khách hàng (đã đăng nhập trên Cổng khách hàng)
- **Mục tiêu**: Cho phép Khách hàng tra cứu trực tuyến Bảng giá đang áp dụng (`Active`), Bảng giá đã duyệt chờ áp dụng (`Approved`) cũng như lịch sử các phiên bản Bảng giá trước đó (`Superseded`, `Expired`) thuộc phạm vi Khách hàng / Hợp đồng của chính mình để nắm rõ đơn giá dịch vụ theo từng thời kỳ (PB-58).
- **Ràng buộc chính**:
  - **Xác thực & Liên kết tài khoản khách hàng (PB-58, TASK-24.1, TASK-36)**:
    - Khách hàng phải đăng nhập bằng tài khoản khách hàng (`customer_accounts`, `user_type = CustomerPortal`). Chưa đăng nhập hoặc token hết hạn thì từ chối (`401 Unauthorized`) và yêu cầu đăng nhập lại.
    - Tài khoản khách hàng phải đã được liên kết 1:1 với Hồ sơ Khách hàng (`customer_accounts.customer_id IS NOT NULL`, UC-07.1 ghi chú). Nếu chưa liên kết thì không xem được bất kỳ Bảng giá nào (`403 Forbidden`).
  - **Cô lập phạm vi dữ liệu theo phiên đăng nhập (PB-58)**:
    - Mã Khách hàng (`@customerIdFromSession`) luôn đọc từ phiên đăng nhập / JWT claim của tài khoản khách hàng, tuyệt đối không nhận `customerId` từ query string hay request body để ngăn xem dữ liệu của Khách hàng khác.
  - **Phân biệt phiên bản đang áp dụng và phiên bản cũ (PB-58, UC-57)**:
    - Chỉ hiển thị các Bảng giá đã qua phê duyệt: phiên bản **Đang áp dụng** (`Status = 'Active'`), phiên bản **Đã duyệt – chờ áp dụng** (`Status = 'Approved'`, hiện ngay sau khi Ban Giám đốc duyệt, `isCurrent = false`, tách khỏi lịch sử) và các phiên bản cũ trong lịch sử gồm **Bị thay thế** (`Status = 'Superseded'`) hoặc **Hết hiệu lực** (`Status = 'Expired'`).
    - Không hiển thị cho Khách hàng các bản nháp hoặc đang trình duyệt nội bộ (`Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`).
    - Hiển thị đầy đủ: Mã bảng giá (`Code`), Phiên bản bảng giá (`VersionNumber`), phạm vi Hợp đồng (nếu gắn Hợp đồng), thời gian hiệu lực (`EffectiveFrom` – `EffectiveTo`), trạng thái phiên bản, cùng danh sách Dòng giá (`PriceListLine`: Mã/Tên Dịch vụ, Đơn vị tính, Đơn giá, Ghi chú).
  - **Bảo toàn dữ liệu**: Thao tác tra cứu chỉ đọc (`AsNoTracking`), không làm thay đổi dữ liệu Bảng giá.
- **Đặc tả**: [UC-57 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [UC-31](uc-31-create-pricelist-version.md), [UC-49](uc-49-send-pricelist.md), PB-58 (#76), TASK-36 (#98).

---

## 1. Khách hàng xem Bảng giá đang áp dụng trên Cổng khách hàng (Luồng chính bước 1–3 & Ngoại lệ A1)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant Guard as Auth & Portal Guard
    participant API as Portal Pricing API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KH->>UI: 1. Đăng nhập Cổng khách hàng và mở mục "Bảng giá" (/portal/bang-gia)
    UI->>API: GET /api/v1/portal/pricelists?contractId=&serviceGroupId=<br/>(kèm Bearer Access Token)
    API->>Guard: Kiểm tra phiên đăng nhập và quyền Cổng khách hàng
    activate Guard

    alt Chưa đăng nhập, token hết hạn hoặc phiên đã bị thu hồi
        Guard-->>UI: 401 Unauthorized
        UI-->>KH: Chuyển hướng về trang Đăng nhập Cổng khách hàng
    else Token là của Người dùng nội bộ hoặc tài khoản chưa liên kết Hồ sơ Khách hàng (customer_id IS NULL)
        Guard-->>UI: 403 Forbidden ("Tài khoản chưa liên kết Hồ sơ Khách hàng hoặc không thuộc Cổng khách hàng")
        UI-->>KH: Hiển thị thông báo từ chối truy cập, hướng dẫn liên hệ Bộ phận Kinh doanh
    else Tài khoản khách hàng hợp lệ và đã liên kết (customer_id = @customerIdFromSession)
        Guard->>API: Cho qua kèm @customerIdFromSession
        deactivate Guard
        activate API

        API->>DB: 2. SELECT price_lists JOIN price_list_lines JOIN services<br/>LEFT JOIN contracts ON price_lists.contract_id = contracts.id<br/>WHERE price_lists.customer_id = @customerIdFromSession<br/>AND price_lists.status IN ('Approved', 'Active', 'Superseded', 'Expired')<br/>ORDER BY (status = 'Active') DESC, effective_from DESC, version_number DESC
        DB-->>API: Danh sách Bảng giá hiện hành (Active), chờ áp dụng (Approved) và các phiên bản lịch sử (Superseded, Expired)

        alt Không có Bảng giá nào áp dụng cho Khách hàng / Dịch vụ (Luồng phụ A1)
            API-->>UI: 200 OK {activePriceLists: [], historyCount: 0}
            UI-->>KH: Hiển thị thông báo "Chưa có bảng giá áp dụng cho quý khách", kết thúc Use Case
        else Có dữ liệu Bảng giá
            API-->>UI: 200 OK {activePriceLists[], historicalVersionsSummary[]}
            deactivate API
            UI-->>KH: 3. Hiển thị nổi bật Bảng giá Đang áp dụng (nhãn "Đang áp dụng", Mã BG-YYYY-NNNN,<br/>Phiên bản v{N}, Thời gian hiệu lực, Hợp đồng liên kết)<br/>kèm bảng Dòng giá (Dịch vụ, Đơn vị tính, Đơn giá);<br/>Bảng giá Đã duyệt nằm ở mục riêng "Chờ áp dụng"
        end
    end
```

---

## 2. Xem lịch sử phiên bản và chi tiết một phiên bản Bảng giá theo thời kỳ (Luồng chính bước 4–6 & Ngoại lệ A2, A3)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Cổng khách hàng (Frontend)
    participant API as Portal Pricing API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    KH->>UI: 4. Chọn chức năng "Xem lịch sử phiên bản" của Bảng giá
    UI->>API: GET /api/v1/portal/pricelists/{rootOrCurrentId}/versions<br/>(kèm Bearer Access Token)
    activate API

    API->>DB: Truy vấn chuỗi phiên bản (theo PreviousVersionId / cùng phạm vi Khách hàng & Hợp đồng)<br/>WHERE customer_id = @customerIdFromSession<br/>AND status IN ('Approved', 'Active', 'Superseded', 'Expired')<br/>ORDER BY version_number DESC
    DB-->>API: Danh sách các phiên bản được phép tra cứu

    alt Không có dữ liệu lịch sử phiên bản trước đó (Luồng phụ A2)
        API-->>UI: 200 OK {versions: [currentActiveVersion], hasHistory: false}
        UI-->>KH: Hiển thị thông báo "Bảng giá này chưa có lịch sử phiên bản cũ", kết thúc Use Case
    else Có danh sách các phiên bản theo thời kỳ
        API-->>UI: 200 OK {versions: [{id, code, versionNumber, status, effectiveFrom, effectiveTo}, ...]}
        deactivate API
        UI-->>KH: 5. Hiển thị danh sách phiên bản theo dòng thời gian:<br/>Phân biệt rõ bản "Đang áp dụng" (Active), bản "Chờ áp dụng" (Approved) với các bản cũ "Bị thay thế" (Superseded) / "Hết hiệu lực" (Expired)

        KH->>UI: 6. Chọn một phiên bản trong danh sách để xem chi tiết đơn giá của thời kỳ đó
        UI->>API: GET /api/v1/portal/pricelists/{versionId} (kèm Bearer Access Token)
        activate API

        API->>DB: SELECT price_list JOIN price_list_lines JOIN services<br/>WHERE price_lists.id = @versionId
        DB-->>API: Bản ghi Bảng giá (hoặc null)

        alt Phiên bản không tồn tại, thuộc Khách hàng khác (customer_id != @customerIdFromSession),<br/>hoặc đang ở trạng thái nội bộ chưa được phép xem (Draft / PendingApproval / Rejected) (Luồng phụ A3)
            API-->>UI: 404 Not Found / 403 Forbidden ("Phiên bản bảng giá không tồn tại hoặc bạn không có quyền xem")
            UI-->>KH: Thông báo không thể mở phiên bản này và quay lại danh sách phiên bản (bước 5)
        else Phiên bản hợp lệ và thuộc Khách hàng đang đăng nhập
            API-->>UI: 200 OK {id, code, versionNumber, status, effectiveFrom, effectiveTo, contractCode, lines: [{serviceCode, serviceName, unit, unitPrice, note}]}
            deactivate API
            UI-->>KH: Hiển thị chi tiết phiên bản Bảng giá ở chế độ chỉ đọc:<br/>Ghi rõ nhãn trạng thái ("Đang áp dụng", "Đã duyệt – chờ áp dụng" hoặc "Phiên bản cũ — Bị thay thế / Hết hiệu lực"),<br/>thời gian hiệu lực và bảng Dịch vụ × Đơn vị tính × Đơn giá của thời kỳ đó
        end
    end

    Note over UI,DB: Mọi truy vấn trên Cổng khách hàng đều lọc cứng theo @customerIdFromSession từ Token.<br/>Khách hàng tuyệt đối không xem được Bảng giá của Khách hàng khác (PB-58)
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ theo CONTEXT.md**:
  - Dùng đúng các khái niệm: **Khách hàng** (`Customer`), **Bảng giá** (`PriceList`), **Mã bảng giá** (`PriceList.Code`), **Phiên bản bảng giá** (`PriceList.Version` / `VersionNumber`), **Dòng giá** (`PriceListItem` / `PriceListLine`), và các trạng thái **Đã duyệt** (`Approved`), **Đang áp dụng** (`Active`), **Bị thay thế** (`Superseded`), **Hết hiệu lực** (`Expired`).
- **Đáp ứng đủ điều kiện nghiệm thu của PB-58 (#76) & TASK-36 (#98)**:
  1. Hiển thị Bảng giá thuộc Khách hàng / Hợp đồng của mình, gồm Dịch vụ, Đơn vị tính, Đơn giá và thời gian hiệu lực.
  2. Phân biệt tường minh giữa phiên bản **Đang áp dụng** (`Active`), phiên bản **Đã duyệt – chờ áp dụng** (`Approved`) với các phiên bản cũ trong lịch sử (`Superseded`, `Expired`).
  3. Không hiển thị Bảng giá của Khách hàng khác (kiểm tra `customer_id = @customerIdFromSession` tại tầng API) và không lộ các phiên bản nội bộ chưa duyệt (`Draft`, `PendingApproval`, `RevisionRequested`, `Rejected`).
  4. Bắt buộc đăng nhập bằng tài khoản khách hàng (`customer_accounts` từ TASK-24.1); chưa đăng nhập hoặc chưa liên kết Hồ sơ Khách hàng thì không xem được.
