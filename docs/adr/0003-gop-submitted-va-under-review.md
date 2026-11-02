# Gộp Submitted và Under Review thành một trạng thái "Chờ duyệt"

Đề bài (mục 5.1) liệt kê Draft → Submitted → Under Review → Approved. Nhóm gộp hai trạng thái giữa thành **Chờ duyệt** (`PendingApproval`) vì "đang ở bước nào, ai đang giữ, bước nào xong/còn lại" (yêu cầu 4.7) là thông tin của **Lượt duyệt**, không phải của Hồ sơ; giữ hai trạng thái thì phải đồng bộ cùng một sự thật ở hai nơi. Đề cho phép điều chỉnh trạng thái nếu giải thích trong tài liệu thiết kế.

Danh sách trạng thái hợp đồng: Nháp, Chờ duyệt, Yêu cầu sửa, Từ chối, Đã duyệt, Hiệu lực, Hết hạn, Đã hủy. "Đã ký" không phải trạng thái hợp đồng: phiên ký có mô hình trạng thái riêng (đề bài mục 5.5).
