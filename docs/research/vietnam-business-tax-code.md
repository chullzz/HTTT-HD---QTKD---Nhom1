# Định dạng mã số thuế Việt Nam cho Khách hàng

Ngày kiểm tra: **08/11/2026**. Tài liệu lưu căn cứ tra cứu cho TASK-06; các quy tắc sản phẩm đã được người dùng chốt tại [UC-01](../design/task-06-customers-module.md#quyết-định-làm-rõ-uc-01). Đây không phải thay đổi triển khai.

Phạm vi người dùng đã chốt: Sprint 1 quản lý Khách hàng là doanh nghiệp và đơn vị phụ thuộc có mã số thuế Việt Nam. Q8 chốt nhận đơn vị phụ thuộc làm Khách hàng riêng; Q11 chốt chuẩn hóa đầu vào và mức kiểm tra trong hệ thống. Quy định về cấu trúc mã không tự quyết định phạm vi sản phẩm.

## Căn cứ và hiệu lực

Thông tư **90/2026/TT-BTC** ngày 30/06/2026 có hiệu lực từ **01/07/2026**, thay thế Thông tư 86/2024/TT-BTC: Điều 36 khoản 1, trang 71 bản PDF chính thức. Vì vậy, ghi chú này dùng Thông tư 90, không lấy Thông tư 86 làm căn cứ hiện hành. [Trang văn bản của Chính phủ](https://vanban.chinhphu.vn/?docid=218839&pageid=27160), [bản ký, trang 71](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/90-btc.signed.pdf#page=71).

Luật Quản lý thuế **108/2025/QH15** có hiệu lực từ 01/07/2026 theo thông tin văn bản trên Cổng Chính phủ. Phần phân biệt người nộp thuế dưới đây đối chiếu trực tiếp Điều 11 của bản ký. [Trang văn bản](https://vanban.chinhphu.vn/?docid=216541&orggroupid=1&pageid=27160), [bản ký, trang 8–9](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/01/108-qh15.signed.pdf#page=8).

Đã tìm thêm trên các nguồn chính thức với số hiệu Thông tư 90 kèm từ khóa sửa đổi, bãi bỏ, hết hiệu lực; chưa tìm thấy thay đổi mới hơn liên quan đến các kết luận định dạng dưới đây. Đây là giới hạn của lượt tra cứu ngày 08/11/2026, không phải xác nhận đã rà soát toàn bộ văn bản pháp luật.

## Những điểm đã xác minh

| Nội dung | Kết luận và nguồn sơ cấp |
| --- | --- |
| Tổ chức độc lập | Mã số thuế do cơ quan thuế cấp có **10 chữ số** đối với tổ chức là đơn vị độc lập. Điều 5 khoản 2 điểm a Thông tư 90. [Bản ký, trang 6](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/90-btc.signed.pdf#page=6). |
| Đơn vị phụ thuộc | Cấu trúc thông thường gồm **13 chữ số và dấu `-`**, phân tách nhóm 10 số đầu với 3 số cuối; dạng thể hiện là `NNNNNNNNNN-NNN`, tổng cộng 14 ký tự. Điều 5 khoản 1 và khoản 2 điểm b Thông tư 90. [Bản ký, trang 5–6](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/90-btc.signed.pdf#page=5). |
| Ba số cuối | Là số thứ tự từ **`001` đến `999`**. `000` không thuộc khoảng quy định này. Điều 5 khoản 1 Thông tư 90. [Bản ký, trang 6](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/90-btc.signed.pdf#page=6). |
| Số `0` đầu | Có mã số thuế doanh nghiệp bắt đầu bằng `0`: Sách trắng doanh nghiệp Việt Nam 2023, bảng 55, liệt kê `0100109106`, `0100111948`. Đây là bằng chứng về mã đã được công bố, không phải tra cứu tình trạng hiện tại của doanh nghiệp. [Ấn phẩm cơ quan Thống kê, trang PDF 161](https://www.nso.gov.vn/wp-content/uploads/2024/01/Sach-trang-Doanh-Nghiep-2023.pdf#page=161). |
| Doanh nghiệp và cá nhân | Điều 11 khoản 2 Luật 108 quy định mã số thuế của doanh nghiệp, đơn vị phụ thuộc và các tổ chức đăng ký liên thông là mã số được cấp theo pháp luật tương ứng. Khoản 1 quy định cá nhân, hộ gia đình, hộ kinh doanh, cá nhân kinh doanh dùng số định danh cá nhân theo pháp luật về căn cước. [Bản ký, trang 8–9](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/01/108-qh15.signed.pdf#page=8). |

Không thể xác nhận loại chủ thể chỉ từ độ dài: Điều 5 khoản 2 điểm a Thông tư 90 còn cấp mã 10 số cho một số cá nhân nước ngoài hoặc người Việt Nam ở nước ngoài không có số định danh cá nhân. Điểm b còn có các đối tượng đặc thù dùng mã 13 số; điểm c giữ một số cấu trúc mã đã áp dụng cho hệ thống đơn vị phụ thuộc nhiều cấp. [Bản ký, trang 6](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/90-btc.signed.pdf#page=6).

## Áp dụng trong TASK-06

Quy tắc nhận và chuẩn hóa mã đầu vào được chốt tại điểm 8 và 11 của [UC-01](../design/task-06-customers-module.md#quyết-định-làm-rõ-uc-01), là nguồn yêu cầu sản phẩm để triển khai. Quyết định cho nhập 13 số liền rồi chuẩn hóa sang dạng có dấu `-`, hoặc bỏ khoảng trắng hai đầu, là lựa chọn nhập liệu của phần mềm; văn bản pháp luật không quy định cách form/API phải thực hiện các thao tác đó.

Mức kiểm tra đã chốt là định dạng và trùng trong hệ thống. Kết quả đúng định dạng chưa chứng minh mã đã được cấp, thuộc doanh nghiệp, đang hoạt động hoặc được phép giao kết hợp đồng. Ghi chú này không xác minh dịch vụ tra cứu hay đề xuất thuật toán checksum.

## Cách kiểm chứng và giới hạn

Đã tải bản ký Thông tư 90 và Luật 108 từ đường dẫn đính kèm trên Cổng Chính phủ, xem trực tiếp ảnh các trang được dẫn. Sách trắng doanh nghiệp được tải từ cơ quan Thống kê và đối chiếu bảng 55 bằng văn bản trích xuất. Không dùng trang tổng hợp pháp luật hay dữ liệu mã số thuế thương mại làm căn cứ kết luận. Chưa kiểm tra quy tắc cấp mã chi tiết, checksum, khả năng tích hợp tra cứu hay trạng thái thuế của bất kỳ doanh nghiệp nào; các việc đó nằm ngoài câu hỏi định dạng được giao.
