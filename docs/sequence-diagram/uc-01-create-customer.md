# [UC-01] Tạo hồ sơ khách hàng (Sequence Diagram)

- **Actor**: Nhân viên Kinh doanh, Trưởng phòng Kinh doanh.
- **Mục tiêu**: Tạo Khách hàng với mã tự sinh `KH-YYYY-NNNN`, trạng thái `Active`; xem chi tiết chỉ đọc sau khi tạo hoặc mở hồ sơ cũ.
- **Ràng buộc chính**: chuẩn hóa Mã số thuế trước khi kiểm tra trùng; cơ sở dữ liệu bảo đảm duy nhất theo mã đã chuẩn hóa; tạo Khách hàng và Nhật ký thao tác trong cùng giao dịch.
- **Phạm vi**: chưa dùng `Idempotency-Key`. Yêu cầu đã chốt nằm tại [UC-01 — TASK-06](../design/task-06-customers-module.md#quyết-định-làm-rõ-uc-01); phần hoãn tại [docs/deferred.md](../deferred.md).
- **Trạng thái tài liệu**: thiết kế để triển khai; các endpoint dưới đây chưa phải xác nhận đã tồn tại trong code.

```mermaid
%%{init: {"theme":"default"}}%%
sequenceDiagram
    autonumber
    box rgb(255,255,255)
    actor Staff as Nhân viên / Trưởng phòng Kinh doanh
    participant UI as Giao diện Web
    participant API as Backend API
    participant DB as PostgreSQL
    end

    Staff->>UI: Mở chức năng tạo Khách hàng
    UI-->>Staff: Form nhập liệu, mã Khách hàng hiển thị Tự động sinh

    alt Chọn Hủy
        UI-->>Staff: Xác nhận bỏ dữ liệu chưa lưu
        alt Chọn Ở lại
            UI-->>Staff: Giữ nguyên form
        else Chọn Bỏ thông tin
            UI-->>Staff: Xóa dữ liệu chưa lưu, quay về trang trước
            Note over Staff,UI: Nếu mở trực tiếp, trở về màn hình Khách hàng với form trống
        end
    else Chọn Lưu
        Staff->>UI: Nhập thông tin bắt buộc và thông tin tùy chọn
        UI->>UI: Chuẩn hóa và kiểm tra sơ bộ theo quy tắc UC-01
        alt Dữ liệu không hợp lệ tại giao diện
            UI-->>Staff: Đánh dấu trường lỗi, giữ nguyên dữ liệu
        else Gửi yêu cầu lưu
            UI->>UI: Khóa nút Lưu
            UI->>API: POST /api/v1/customers
            API->>API: Xác thực và kiểm tra Vai trò của người thực hiện
            API->>API: Chuẩn hóa và kiểm tra dữ liệu tại backend
            alt Thiếu dữ liệu hoặc sai định dạng
                API-->>UI: 400 Bad Request, danh sách trường lỗi
                UI-->>Staff: Hiển thị lỗi cụ thể, giữ nguyên form
            else Dữ liệu hợp lệ
                API->>DB: Tra cứu Khách hàng bằng Mã số thuế đã chuẩn hóa
                DB-->>API: Khách hàng đã có hoặc không có kết quả
                alt Mã số thuế đã tồn tại
                    API-->>UI: 409 Conflict, id, mã, tên và trạng thái Khách hàng
                    UI-->>Staff: Khách hàng đã tồn tại, nút Mở hồ sơ cũ
                    Note over Staff,UI: Giữ nguyên form. Nếu Tạm ngưng thì gợi ý UC-21, không tự kích hoạt
                    opt Bấm Mở hồ sơ cũ
                        UI->>API: GET /api/v1/customers/{id}
                        API->>API: Kiểm tra quyền xem dữ liệu Khách hàng dùng chung
                        API->>DB: Đọc Khách hàng theo id
                        DB-->>API: Chi tiết Khách hàng
                        API-->>UI: 200 OK, chi tiết Khách hàng
                        UI-->>Staff: Hiển thị chi tiết chỉ đọc
                    end
                else Mã số thuế chưa tồn tại
                    API->>DB: Bắt đầu giao dịch
                    API->>API: Sinh mã Khách hàng duy nhất
                    API->>DB: Lưu Khách hàng Active, áp dụng ràng buộc duy nhất Mã số thuế
                    API->>DB: Lưu Nhật ký thao tác tạo thành công
                    alt Giao dịch thành công
                        DB-->>API: Commit
                        API-->>UI: 201 Created, chi tiết Khách hàng
                        UI-->>Staff: Tạo thành công, hiển thị chi tiết chỉ đọc
                    else Xung đột Mã số thuế do yêu cầu khác vừa tạo
                        DB-->>API: Giao dịch không được ghi nhận
                        API->>DB: Đọc Khách hàng theo Mã số thuế đã chuẩn hóa
                        DB-->>API: Khách hàng đã có
                        API-->>UI: 409 Conflict, thông tin Khách hàng đã có
                        UI-->>Staff: Xử lý theo cùng luồng Khách hàng đã tồn tại
                    else Lỗi hệ thống khi lưu
                        DB-->>API: Rollback toàn bộ giao dịch
                        API-->>UI: Thông báo lưu thất bại
                        UI-->>Staff: Giữ nguyên dữ liệu để thử lại
                    end
                end
            end
            UI->>UI: Kết thúc trạng thái gửi, mở lại thao tác khi phù hợp
        end
    end
```

## Các điểm cần giữ khi triển khai

- Backend kiểm tra quyền và dữ liệu độc lập với giao diện. Người chưa xác thực không được tạo hoặc đọc Khách hàng; phạm vi Vai trò của TASK-06 theo UC-01.
- Tra cứu trước khi lưu phục vụ phản hồi cho người dùng; ràng buộc duy nhất trong cơ sở dữ liệu vẫn phải bảo vệ trường hợp hai yêu cầu cùng tạo một Mã số thuế.
- Khách hàng và Nhật ký thao tác chỉ được ghi nhận khi toàn bộ giao dịch thành công. Không tạo thêm nhật ký tạo thành công khi trả về Khách hàng đã tồn tại.
- Nếu đã commit nhưng mất phản hồi, lần thử lại đi theo luồng Mã số thuế đã tồn tại; không tạo bản ghi mới.
- Chuẩn hóa Mã số thuế, số điện thoại, phạm vi Khách hàng và hành vi Hủy tuân theo UC-01; sơ đồ không định nghĩa một bộ quy tắc nhập liệu khác.
- Dữ liệu Khách hàng được phòng Kinh doanh dùng chung; chi tiết chỉ đọc trong TASK-06, không thực hiện UC-11 hoặc UC-21.
- Kiểm thử tự động chính gọi API với PostgreSQL dành riêng cho test; các luồng giao diện có kịch bản kiểm tra tương ứng.
