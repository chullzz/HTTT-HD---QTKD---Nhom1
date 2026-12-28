# Hợp đồng chuyển Hiệu lực theo ngày, không chờ ký điện tử

CTR-05: Hợp đồng Đã duyệt chỉ chuyển Hiệu lực khi đến ngày hiệu lực. Nhóm chọn **chỉ xét ngày**, không chờ ký điện tử. Lý do: Phiên ký (TASK-63, TASK-66, TASK-67) chưa có. Ngoài ra ADR 0003 đã tách trạng thái ký khỏi trạng thái Hợp đồng ("Đã ký" không phải trạng thái Hợp đồng).

Một tác vụ nền (TASK-103) chạy lúc khởi động rồi mỗi giờ. Riêng phần Hợp đồng và Phụ lục đổi được chu kỳ bằng `Contracts:LifecycleJobIntervalSeconds` (mặc định 3600), dùng cho E2E. Chạy lại không đổi gì thêm. Tác vụ làm các việc sau:

- Hợp đồng và Phụ lục **Đã duyệt** có ngày hiệu lực ≤ thời điểm chạy thì chuyển **Hiệu lực**.
- Hợp đồng **Đã duyệt** hoặc **Hiệu lực** đã qua ngày kết thúc thì chuyển **Hết hạn**. Ngày kết thúc vẫn còn hiệu lực. Hợp đồng duyệt muộn, đã qua hạn, sẽ đi qua Hiệu lực rồi Hết hạn trong cùng lần chạy.
- Phụ lục **Đã duyệt** hoặc **Hiệu lực** chuyển **Hết hạn** khi Hợp đồng gốc Hết hạn hoặc Đã hủy.
- Bảng giá **Đang áp dụng** (hoặc Đã duyệt nhưng chưa kịp kích hoạt) đã qua `EffectiveTo` thì chuyển **Hết hiệu lực** (PRC-04, "hết hiệu lực theo ngày").

Mỗi lần chuyển đều tăng `Version` và ghi Nhật ký thao tác: `ActivateContract`, `ExpireContract`, `ExpirePriceList`, người thực hiện để trống (hệ thống). Mốc ngày là 00:00 UTC, cùng cách lưu ngày của Hợp đồng và Bảng giá và cùng tác vụ kích hoạt Bảng giá có sẵn.

Mỗi module tự chuyển trạng thái của mình: Hợp đồng có `ContractLifecycleJob`, Bảng giá mở rộng `PriceListActivationJob` (ADR 0001).

## Hệ quả

- Mỗi Hợp đồng hoặc Bảng giá được lưu riêng cùng dòng nhật ký của nó. Bản ghi vừa bị sửa đồng thời (`Version`) được bỏ qua và lần chạy sau xử lý lại. Không gói cả lượt chạy trong một transaction, vì một lỗi sẽ hủy cả transaction và chặn mọi bản ghi còn lại. Các bước chạy theo thứ tự (kích hoạt, hết hạn Hợp đồng, rồi hết hạn Phụ lục), nên trạng thái dở dang chỉ kéo dài tới lần chạy kế tiếp.
- Kích hoạt Bảng giá do tác vụ chạy cũng ghi người thực hiện để trống; khi người dùng bấm kích hoạt thì ghi đúng người đó.
- Hợp đồng có thể Hiệu lực khi chưa ký xong. Khi có ký điện tử, nhóm xem lại bằng một ADR khác, ví dụ chờ ký nếu Loại hồ sơ yêu cầu ký (UC-12).
- Mốc 00:00 UTC chậm 7 giờ so với ngày Việt Nam. Hợp đồng chuyển trạng thái trễ tối đa 1 giờ sau mốc vì tác vụ chạy mỗi giờ.
- Áp thay đổi của Phụ lục vào Hợp đồng gốc khi Phụ lục Hiệu lực chưa làm ở đây, vì cần ADR Phụ lục (TASK-47) và Phụ lục chưa có (TASK-58, TASK-61). Việc này ghi trong `docs/deferred.md`.

## Considered Options

- Phải ký xong mới Hiệu lực: đúng thực tế pháp lý hơn, nhưng ký điện tử chưa có nên mọi Hợp đồng sẽ đứng ở Đã duyệt. Tác vụ sẽ phụ thuộc dữ liệu Phiên ký chưa tồn tại.
- Tùy Loại hồ sơ (chờ ký nếu loại yêu cầu ký): linh hoạt nhất, nhưng phụ thuộc màn hình Loại hồ sơ (TASK-53) và ký điện tử, đều chưa có.
- Một tác vụ chung trong module Bảng giá cập nhật cả Hợp đồng: ít lớp hơn, nhưng module Bảng giá ghi dữ liệu Hợp đồng, trái ADR 0001.
- Dùng thư viện lập lịch (Quartz, Hangfire): thêm phụ thuộc không cần cho hai tác vụ đơn giản.
