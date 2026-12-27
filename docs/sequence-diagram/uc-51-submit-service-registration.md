# [UC-51] Gửi yêu cầu đăng ký sử dụng dịch vụ (Sequence Diagram)

- **Actor**: Khách hàng (truy cập Cổng khách hàng hoặc trang đăng ký trực tuyến công khai)
- **Tác nhân phụ**: Nhân viên Kinh doanh (tiếp nhận, xử lý yêu cầu và tạo Hồ sơ Khách hàng qua [UC-01](uc-01-create-customer.md))
- **Mục tiêu**: Cho phép Khách hàng (kể cả khi chưa có tài khoản trên hệ thống) kê khai thông tin doanh nghiệp, Mã số thuế, Người đại diện, Thông tin liên hệ và nhu cầu dịch vụ để gửi yêu cầu đăng ký sử dụng dịch vụ; hệ thống cấp mã yêu cầu tiếp nhận và chuyển cho Nhân viên Kinh doanh xử lý (PB-52).
- **Ràng buộc chính**:
  - **Không bắt buộc đăng nhập**: Khách hàng có thể gửi yêu cầu từ trang đăng ký công khai trước khi có tài khoản (PB-52, UC-51 tiền điều kiện 1); nếu Khách hàng đang đăng nhập trên Cổng khách hàng thì hệ thống tự động điền sẵn thông tin doanh nghiệp và gắn `customer_account_id` / `customer_id` (nếu có).
  - **Thông tin bắt buộc (PB-52, UC-51)**: Tên doanh nghiệp (`CompanyName`), Mã số thuế (`TaxCode` — định dạng 10 chữ số cho doanh nghiệp hoặc `10 số-3 số` cho Đơn vị phụ thuộc), Người đại diện (`Representative`), Thông tin liên hệ (`ContactName`, `ContactPhone`, `ContactEmail` hợp lệ) và Nhu cầu dịch vụ (`Content` / nhóm dịch vụ đăng ký).
  - **Sinh mã yêu cầu & Lưu trữ**: Yêu cầu hợp lệ được lưu vào bảng `customer_requests` với `RequestType = 'ServiceRegistration'`, mã tiếp nhận duy nhất `RequestCode` (mẫu `YC-YYYY-NNNN`), trạng thái ban đầu `Submitted` ("Chờ tiếp nhận").
  - **Chống gửi trùng (đề bài mục 5.5)**: `Idempotency-Key` bắt buộc dạng UUID, giao diện sinh mỗi lần mở form và giữ nguyên khi thử gửi lại. Vì người gửi không đăng nhập, khóa là duy nhất trên toàn bảng `customer_requests`.
  - **Chuyển yêu cầu cho Nhân viên Kinh doanh**: Ghi bản ghi `customer_requests` kèm thông báo (`notifications` / `outbox_events`) gửi tới bộ phận Kinh doanh trong cùng transaction. Nhân viên Kinh doanh tra cứu danh sách yêu cầu đăng ký để liên hệ làm việc và chuyển sang lập Hồ sơ Khách hàng chính thức theo [UC-01](uc-01-create-customer.md).
- **Đặc tả**: [UC-51 trong docs/suc/suc49-66.md](../suc/suc49-66.md), [UC-01 trong docs/suc/suc01-16.md](../suc/suc01-16.md), PB-52 (#75), TASK-38 (#100).

---

## 1. Khách hàng gửi yêu cầu đăng ký sử dụng dịch vụ trực tuyến (Luồng chính & Ngoại lệ A1, A2, A3)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor KH as Khách hàng
    participant UI as Trang Đăng ký / Cổng KH (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    participant Worker as Background Outbox Worker
    participant NVKD as Nhân viên Kinh doanh
    end

    KH->>UI: 1. Chọn chức năng "Đăng ký sử dụng dịch vụ" trên trang công khai hoặc Cổng khách hàng
    UI-->>KH: 2. Hiển thị biểu mẫu đăng ký:<br/>Tên doanh nghiệp, Mã số thuế, Địa chỉ, Người đại diện,<br/>Họ tên Người liên hệ, Số điện thoại, Email liên hệ, Nhu cầu dịch vụ

    KH->>UI: 3. Nhập thông tin doanh nghiệp, Mã số thuế, Người đại diện,<br/>Thông tin liên hệ và nhu cầu dịch vụ

    alt Khách hàng nhấn "Hủy" trước khi gửi (Luồng phụ A2)
        KH->>UI: Nhấn "Hủy" và xác nhận hủy thao tác
        UI-->>KH: Xóa dữ liệu trên biểu mẫu, không tạo yêu cầu, kết thúc Use Case
    else Khách hàng kiểm tra thông tin và nhấn "Gửi yêu cầu đăng ký" (Bước 4)
        KH->>UI: 4. Nhấn "Gửi yêu cầu đăng ký" (kèm khóa nút gửi chống double submit)
        UI->>UI: Kiểm tra sơ bộ trường bắt buộc và định dạng tại client
        alt Thiếu thông tin hoặc sai định dạng tại client (Luồng phụ A1)
            UI-->>KH: Đánh dấu trường cần sửa, hiển thị thông báo lỗi, giữ dữ liệu để sửa tại bước 3
        else Dữ liệu client hợp lệ
            UI->>API: POST /api/v1/service-registrations<br/>{companyName, taxCode, address, representative, contactName, contactPhone, contactEmail, serviceNeeds} (kèm Idempotency-Key)
            activate API

            API->>API: 5. Chuẩn hóa Mã số thuế, Số điện thoại và kiểm tra toàn bộ trường bắt buộc,<br/>định dạng Mã số thuế (10 số hoặc 10 số-3 số), Số điện thoại, Email
            alt Thiếu thông tin bắt buộc hoặc dữ liệu không hợp lệ (Luồng phụ A1)
                API-->>UI: 400 Bad Request (Chi tiết lỗi theo từng trường)
                UI-->>KH: Đánh dấu trường lỗi, giữ nguyên dữ liệu đã nhập, quay lại bước 3
            else Dữ liệu hợp lệ
                rect rgb(240, 248, 255)
                    Note over API,DB: Transaction: Sinh mã tiếp nhận + Lưu yêu cầu đăng ký + Phát thông báo cho Kinh doanh
                    API->>DB: Khóa giao dịch, tìm yêu cầu theo Idempotency-Key
                    opt Khóa đã dùng (gửi lại hoặc bấm gửi nhiều lần)
                        API-->>UI: 200 OK (biên nhận cũ) nếu cùng nội dung, 409 Conflict nếu khác nội dung
                        Note over UI,API: Kết thúc, không tạo yêu cầu hay thông báo thứ hai
                    end
                    API->>DB: 6a. Sinh mã yêu cầu duy nhất RequestCode (YC-YYYY-NNNN)
                    API->>DB: 6b. INSERT INTO customer_requests<br/>(RequestCode, RequestType='ServiceRegistration', CompanyName, TaxCode,<br/>ContactName, ContactPhone, ContactEmail, Content, Status='Submitted',<br/>CreateKey, CreateRequestHash)
                    API->>DB: 6c. INSERT INTO notifications / outbox_events<br/>(EventType='ServiceRegistrationSubmitted', RecipientRole='NV_KINH_DOANH', RequestCode)
                    API->>DB: 6d. INSERT INTO system_audit_logs<br/>(Action='SubmitServiceRegistration', EntityType='CustomerRequest', ChangesJson={After})
                    DB-->>API: Commit
                end

                alt Lỗi hệ thống khi lưu hoặc chuyển yêu cầu (Luồng phụ A3)
                    DB-->>API: Lỗi cơ sở dữ liệu -> Rollback toàn bộ transaction
                    API-->>UI: 500 Internal Server Error ("Không thể gửi yêu cầu đăng ký. Vui lòng thử lại.")
                    UI-->>KH: Thông báo lỗi hệ thống, giữ nguyên dữ liệu trên form và cho phép thử gửi lại (quay lại bước 4)
                else Lưu và ghi nhận chuyển yêu cầu thành công
                    API-->>UI: 201 Created {id, requestCode, status: 'Submitted', createdAt}
                    deactivate API
                    UI-->>KH: 7. Hiển thị thông báo tiếp nhận thành công kèm Mã yêu cầu (YC-YYYY-NNNN)<br/>và trạng thái "Đã tiếp nhận — Chờ bộ phận Kinh doanh xử lý"

                    par Thông báo bất đồng bộ tới Nhân viên Kinh doanh
                        Worker->>DB: Đọc sự kiện ServiceRegistrationSubmitted từ outbox_events
                        Worker-->>NVKD: Hiển thị thông báo "Có yêu cầu đăng ký dịch vụ mới (YC-YYYY-NNNN)"
                        Worker->>DB: Cập nhật outbox_events.status = 'Processed'
                    end
                end
            end
        end
    end
```

---

## 2. Nhân viên Kinh doanh tiếp nhận yêu cầu và chuyển sang tạo Hồ sơ Khách hàng (Liên kết PB-52 → UC-01)

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor NVKD as Nhân viên Kinh doanh
    participant UI as Giao diện Nội bộ (Frontend)
    participant API as Backend API
    participant DB as Cơ sở dữ liệu (PostgreSQL)
    end

    NVKD->>UI: 1. Mở danh sách "Yêu cầu đăng ký dịch vụ" (yêu cầu quyền Customer.View / Customer.Create)
    UI->>API: GET /api/v1/service-registrations?status=Submitted&q=
    activate API
    API->>DB: SELECT * FROM customer_requests WHERE request_type = 'ServiceRegistration' ORDER BY created_at DESC
    DB-->>API: Danh sách yêu cầu đăng ký kèm Mã yêu cầu, Doanh nghiệp, Mã số thuế, Người liên hệ, Trạng thái
    API-->>UI: 200 OK
    deactivate API
    UI-->>NVKD: 2. Hiển thị danh sách yêu cầu đăng ký của Khách hàng

    NVKD->>UI: 3. Chọn một yêu cầu đăng ký để xem chi tiết và liên hệ làm việc
    UI->>API: GET /api/v1/service-registrations/{id}
    API->>DB: SELECT customer_request + kiểm tra Mã số thuế đã có trong bảng customers chưa
    DB-->>API: Chi tiết yêu cầu + existingCustomer (nếu Mã số thuế đã tồn tại)
    API-->>UI: 200 OK
    UI-->>NVKD: 4. Hiển thị chi tiết yêu cầu (Doanh nghiệp, Mã số thuế, Người đại diện, Thông tin liên hệ, Nhu cầu dịch vụ)

    NVKD->>UI: 5. Nhấn "Tiếp nhận & Tạo hồ sơ khách hàng"
    UI-->>NVKD: 6. Chuyển sang biểu mẫu Tạo hồ sơ khách hàng (UC-01),<br/>tự động điền sẵn Tên khách hàng, Mã số thuế, Địa chỉ, Người đại diện, Thông tin liên hệ từ yêu cầu

    Note over NVKD,DB: Nghiệp vụ "Đăng ký sử dụng dịch vụ" kết thúc trong hệ thống bằng việc<br/>Nhân viên Kinh doanh lưu Hồ sơ Khách hàng chính thức ở UC-01 (CONTEXT.md)
```

## Ghi chú đối chiếu đặc tả

- **Thuật ngữ theo CONTEXT.md**:
  - Bản ghi tiếp nhận ở UC-51 là **Yêu cầu đăng ký sử dụng dịch vụ** (`CustomerRequest` với `RequestType = 'ServiceRegistration'`); không gọi là "phiếu đăng ký" hay tạo thẳng bản ghi `Customer` khi chưa qua Nhân viên Kinh doanh kiểm tra.
  - Theo CONTEXT.md (mục *Khách hàng*): *"Nghiệp vụ 'Đăng ký sử dụng dịch vụ' kết thúc trong hệ thống bằng việc tạo Khách hàng"*; và theo tiền điều kiện 2 của UC-01: *"Người thực hiện đã có thông tin khách hàng cần tạo: nhận từ yêu cầu đăng ký sử dụng dịch vụ của khách hàng (UC-51) hoặc tự thu thập trực tiếp"*.
- **Đáp ứng đủ 4 điều kiện nghiệm thu của PB-52 (#75) & TASK-38 (#100)**:
  1. Nhập đủ thông tin doanh nghiệp, Mã số thuế, Người đại diện, Thông tin liên hệ và nhu cầu dịch vụ.
  2. Kiểm tra chặt chẽ các trường bắt buộc và định dạng (Mã số thuế 10 hoặc 13 chữ số theo quy tắc chuẩn hóa của dự án, số điện thoại, email).
  3. Gửi thành công sinh mã yêu cầu duy nhất (`RequestCode`) và hiển thị thông báo tiếp nhận.
  4. Yêu cầu được lưu và chuyển tới danh sách tiếp nhận của Nhân viên Kinh doanh kèm thông báo để xử lý.
