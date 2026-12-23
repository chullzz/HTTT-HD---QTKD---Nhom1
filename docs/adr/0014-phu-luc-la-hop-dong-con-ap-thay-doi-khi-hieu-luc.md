# Phụ lục là Hợp đồng con; thay đổi áp vào Hợp đồng gốc khi Phụ lục Hiệu lực

CTR-07: Hợp đồng Đã duyệt hoặc Hiệu lực muốn thay đổi điều khoản quan trọng thì phải tạo Phụ lục, không sửa trực tiếp. Bảng `contracts` đã có `IsAddendum`, `ParentContractId` và `ChangeTypes`.

Phụ lục là một dòng Hợp đồng với `IsAddendum = true` và `ParentContractId` trỏ về Hợp đồng gốc.

- Phụ lục có Loại hồ sơ riêng "Phụ lục hợp đồng" và Quy trình phê duyệt riêng (UC-27 Pháp chế, UC-28 Ban Giám đốc), seed ở TASK-52.
- Phụ lục dùng chung tám trạng thái Hợp đồng (ADR 0003).
- Mã Phụ lục là mã Hợp đồng gốc kèm số thứ tự: `<mã HĐ gốc>-PL01`, `-PL02`… (UC-25 bước 6).
- Phụ lục chỉ tạo được khi Hợp đồng gốc Đã duyệt hoặc Hiệu lực.

Phụ lục lưu thay đổi bằng các cột sẵn có:

- `ChangeTypes`: các loại thay đổi đã chọn, gồm Đơn giá, Thời hạn, Điều khoản thanh toán, Bổ sung dịch vụ.
- `EffectiveDate`: ngày hiệu lực của Phụ lục.
- `ExpiryDate`: ngày hết hạn mới khi gia hạn.
- `PaymentTerms`: điều khoản thanh toán mới.
- `ServiceTerms`: nội dung thay đổi.

Hợp đồng gốc **không đổi** khi tạo, sửa, duyệt hay từ chối Phụ lục. Khi Phụ lục chuyển **Hiệu lực** theo ngày (ADR 0013), cùng một transaction:

- Thời hạn: Hợp đồng gốc nhận `ExpiryDate` của Phụ lục nếu sau ngày kết thúc hiện tại (không rút ngắn ngày kết thúc đã dài hơn; nếu bỏ qua thì ghi log máy chủ và Nhật ký thao tác `SkipAddendumChange`).
- Điều khoản thanh toán: Hợp đồng gốc nhận `PaymentTerms` của Phụ lục, trừ khi đã có Phụ lục đổi điều khoản thanh toán `Active` khác có thứ tự `(EffectiveDate, CreatedAt, Code)` mới hơn (không ghi đè ngược khi Phụ lục cũ được duyệt muộn; nếu bỏ qua thì ghi log máy chủ và Nhật ký thao tác `SkipAddendumChange`).
- Hợp đồng gốc tăng `ContentVersion` và `Version`, giữ nguyên trạng thái. Nhật ký thao tác `ApplyAddendum` ghi giá trị trước và sau.
- Nhiều Phụ lục cùng tới ngày thì áp theo thứ tự ngày hiệu lực.

Đơn giá và Bổ sung dịch vụ không ghi vào Hợp đồng. Phụ lục Đã duyệt là căn cứ để tạo phiên bản Bảng giá mới, gắn `PriceList.AddendumId`, bắt đầu từ ngày hiệu lực của Phụ lục (UC-25 hậu điều kiện, UC-31, ADR 0012).

Phụ lục bị Từ chối kết thúc như Hợp đồng (ADR 0004). Muốn làm lại thì "Tạo bản chỉnh sửa": sao chép thành Phụ lục Nháp mới cùng Hợp đồng gốc (UC-26 A2.3). Phụ lục Đã duyệt cần đổi trước khi ký thì hủy rồi tạo Phụ lục mới (UC-26 A2.2).

Đề nghị thay đổi hợp đồng của Khách hàng (UC-56) dùng lại Yêu cầu của Khách hàng (`customer_requests`) với `RequestType = ContractChange`, `RelatedEntityType = Contract`. Mã yêu cầu theo cùng chuỗi `YC-YYYY-NNNN` của TASK-38. Đề nghị không đổi Hợp đồng.

## Hệ quả

- Giá trị trên Hợp đồng gốc đổi theo thời gian. Muốn biết thời hạn hay điều khoản ban đầu thì xem Nhật ký thao tác và chuỗi Phụ lục.
- Áp thay đổi dựa vào tác vụ theo ngày của ADR 0013. Bước áp được thêm khi làm Phê duyệt Phụ lục (TASK-61), cùng chỗ chuyển Phụ lục sang Hiệu lực.
- Phụ lục Hiệu lực hết hạn cùng Hợp đồng gốc (ADR 0013).
- Liên kết từ Phụ lục về Đề nghị thay đổi chưa có cột riêng. Cách lưu liên kết này chốt khi làm TASK-58, theo `docs/deferred.md`.

## Considered Options

- Không sửa Hợp đồng gốc, tính điều khoản hiện hành lúc đọc (Hợp đồng gốc + các Phụ lục Hiệu lực): đúng nhất với "không sửa Hợp đồng gốc", nhưng mọi nơi dùng thời hạn Hợp đồng (tác vụ hết hạn, PAY-01, Bảng giá theo ADR 0012) đều phải tự cộng dồn Phụ lục. Nhiều code và dễ lệch nhau.
- Áp ngay khi Phụ lục được duyệt: đơn giản nhất, nhưng sai khi ngày hiệu lực Phụ lục ở tương lai, vì Hợp đồng gốc đổi trước ngày áp dụng.
- Bảng `addenda` riêng: tách rõ, nhưng lặp lại cột, trạng thái và tích hợp phê duyệt sẵn có của Hợp đồng, và cần thêm migration.
