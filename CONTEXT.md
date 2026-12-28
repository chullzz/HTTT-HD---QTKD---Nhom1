# Quản trị kinh doanh — Công ty ABC (logistics)

Hệ thống tập trung quản lý vòng đời hồ sơ kinh doanh của một công ty logistics/khai thác cảng: khách hàng → hợp đồng → bảng giá → sản lượng → bảng thanh toán, kèm phê duyệt nội bộ và ký điện tử.

Thuật ngữ tiếng Việt là chuẩn khi nói và viết tài liệu; tên trong ngoặc là tên dùng trong code.

## Người dùng và phân quyền

**Người dùng** (`User`):
Nhân viên nội bộ của Công ty ABC có tài khoản trong hệ thống; thuộc đúng một Phòng ban và có đúng một Vai trò. Khách hàng không phải Người dùng: người đại diện hoặc người liên hệ của Khách hàng đăng nhập Cổng khách hàng bằng **Tài khoản khách hàng**, một loại tài khoản riêng không có Phòng ban hay Vai trò.
_Avoid_: Tài khoản (khi ý là con người), account, member

**Phòng ban** (`Department`):
Đơn vị tổ chức của công ty: Kinh doanh, Khai thác, Kế toán, Pháp chế, Ban Giám đốc, Quản trị hệ thống.

**Vai trò** (`Role`):
Gói Quyền đầy đủ gán cho Người dùng, ví dụ "Nhân viên Kế toán", "Trưởng phòng Kế toán". Vai trò cấp trên tự chứa đủ quyền cần thiết, không kế thừa từ vai trò khác.
_Avoid_: Chức vụ, nhóm quyền

**Quyền** (`Permission`):
Một chức năng cụ thể được phép dùng (ví dụ tạo hợp đồng, gửi duyệt); danh sách Quyền cố định trong `Identity/Permissions.cs`, Vai trò chọn từ danh sách đó.
_Avoid_: Role (khi ý là quyền)

Quyền của Người dùng được xác định tại lần đăng nhập hoặc làm mới Phiên đăng nhập. Trong Phê duyệt, Quyền cho phép vào chức năng, còn danh sách Người duyệt đã chốt xác định ai có thể xử lý từng Hồ sơ. Khi gỡ Quyền, phải xác nhận các Hồ sơ đang chờ duyệt bị ảnh hưởng. Nếu Hồ sơ sẽ mất Người duyệt hợp lệ cuối cùng, phải xử lý Hồ sơ trước khi gỡ Quyền.

**Quyền xem toàn bộ Hợp đồng** (`Contract.ViewAll`):
Cho phép người có Quyền xem Hợp đồng mở cả Hợp đồng do Người phụ trách khác lập.

**Quyền xem danh sách Hợp đồng** (`Contract.List`):
Cho phép người có Quyền xem Hợp đồng mở danh sách Hợp đồng trong phạm vi đã được cấp.

**Quyền khóa kỳ sản lượng** (`Volume.Lock`):
Cho phép Trưởng phòng Khai thác chốt và Khóa kỳ sản lượng sau khi Khách hàng đã đồng ý bảng kê (PB-39, UC-37); tách riêng khỏi Quyền đối soát sản lượng (`Volume.Reconcile`) của Nhân viên Khai thác (PB-38, UC-36).

**Quyền sửa sản lượng sau khóa kỳ** (`Volume.AdjustLocked`):
Quyền đặc biệt để Điều chỉnh sản lượng sau khóa kỳ (PB-48, UC-46). Chỉ Trưởng phòng Khai thác có sẵn quyền này; Quản trị hệ thống không có.

## Khách hàng

**Khách hàng** (`Customer`):
Doanh nghiệp hoặc Đơn vị phụ thuộc của doanh nghiệp sử dụng dịch vụ của Công ty ABC, định danh duy nhất bằng mã số thuế đầy đủ; dữ liệu Khách hàng được phòng Kinh doanh quản lý chung. Nghiệp vụ "Đăng ký sử dụng dịch vụ" kết thúc trong hệ thống bằng việc tạo Khách hàng.
_Avoid_: Client, đối tác, tài khoản (khi ý là doanh nghiệp), phiếu đăng ký (giấy tờ ngoài hệ thống)

**Đơn vị phụ thuộc**:
Đơn vị thuộc một doanh nghiệp, chẳng hạn chi nhánh, có mã số thuế riêng. Đơn vị này được ghi nhận là một Khách hàng riêng theo mã số thuế đầy đủ, không gộp với doanh nghiệp mẹ.

**Mã khách hàng** (`Customer.Code`):
Mã nghiệp vụ do hệ thống sinh theo mẫu `KH-YYYY-NNNN`; người dùng không nhập tay.

**Mã số thuế** (`Customer.TaxCode`):
Định danh thuế đầy đủ của doanh nghiệp hoặc Đơn vị phụ thuộc, dùng để nhận diện duy nhất Khách hàng trong hệ thống.

**Người đại diện** (`Customer.Representative`):
Cá nhân được ghi nhận là người đại diện của doanh nghiệp Khách hàng trong thông tin giao dịch với Công ty ABC.

**Người liên hệ** (`Customer.ContactPerson`):
Cá nhân làm đầu mối trao đổi nghiệp vụ giữa doanh nghiệp Khách hàng và Công ty ABC.

**Thông tin liên hệ**:
Tên Người liên hệ cùng số điện thoại và email liên lạc của Khách hàng.

**Đang hoạt động** (`Active`):
Trạng thái mặc định của Khách hàng mới tạo; chỉ Khách hàng ở trạng thái này được chọn khi lập Hồ sơ mới.

**Tạm ngưng** (`Suspended`):
Trạng thái khách hàng không được chọn khi lập hợp đồng mới; mở lại thì dùng tiếp hồ sơ cũ.
_Avoid_: Block, khóa khách hàng

**Kích hoạt lại** (`Reactivate`):
Chuyển Khách hàng Tạm ngưng về Đang hoạt động, giữ nguyên mã và hồ sơ cũ, không tạo Khách hàng mới. Cả tạm ngưng lẫn kích hoạt lại đều bắt buộc lý do (UC-21).
_Avoid_: Mở khóa khách hàng, tạo lại khách hàng

**Yêu cầu đăng ký sử dụng dịch vụ** (`CustomerRequest`, `RequestType = ServiceRegistration`):
Thông tin doanh nghiệp, Mã số thuế, Người đại diện, Thông tin liên hệ và nhu cầu dịch vụ mà khách hàng gửi trực tuyến, không cần tài khoản (UC-51). Hệ thống cấp **Mã yêu cầu** `YC-YYYY-NNNN`, trạng thái ban đầu Chờ tiếp nhận (`Submitted`) và báo cho nhân viên Kinh doanh. Yêu cầu chưa phải Khách hàng: nhân viên Kinh doanh liên hệ rồi tạo Khách hàng qua UC-01.
_Avoid_: Phiếu đăng ký (giấy tờ ngoài hệ thống), đơn đăng ký, Khách hàng (khi chưa tạo qua UC-01)

**Tài khoản khách hàng** (`CustomerAccount`, bảng `customer_accounts`):
Thông tin đăng nhập của người đại diện hoặc người liên hệ của một Khách hàng vào Cổng khách hàng: email, mật khẩu băm, thông tin doanh nghiệp khai lúc đăng ký và trạng thái Chờ xác thực (`PendingVerification`), Hoạt động (`Active`) hoặc Bị khóa (`Locked`). Mỗi Tài khoản khách hàng liên kết 1:1 với tối đa một Khách hàng theo Mã số thuế; tách hoàn toàn khỏi bảng `users` và không có Phòng ban, Vai trò hay Quyền nội bộ. Tài khoản chưa xác thực email chưa đăng nhập được (UC-07.1).
_Avoid_: Người dùng, tài khoản nội bộ, tài khoản khách (khi ý là con người)

**Cổng khách hàng**:
Khu vực giao diện và API riêng cho Tài khoản khách hàng, tách khỏi ứng dụng nội bộ: đăng ký, kích hoạt qua email, đăng nhập và xem dữ liệu của Khách hàng đã liên kết. Dữ liệu trả về luôn lọc theo Khách hàng gắn với phiên đăng nhập (`ICurrentCustomer`), không nhận mã khách hàng từ tham số yêu cầu. Phiên của Cổng khách hàng dùng chung bảng `user_sessions` với `UserType = CustomerPortal` nhưng khác scheme xác thực, nên token khách hàng không gọi được API nội bộ và ngược lại. Xem [ADR 0010](docs/adr/0010-tai-khoan-khach-hang-tach-khoi-nguoi-dung-noi-bo.md).
_Avoid_: Ứng dụng khách hàng, portal khách hàng (khi viết tài liệu tiếng Việt)

**Phản hồi hồ sơ** (`CustomerRequest` với `RequestType = DocumentFeedback`):
Phản hồi hoặc đề nghị chỉnh sửa mà Khách hàng gửi trên Cổng khách hàng đối với Hồ sơ đang chờ Khách hàng xử lý (UC-54), lưu thành bản ghi riêng gắn mã tiếp nhận `YC-YYYY-NNNN` (dùng chung chuỗi với UC-51 và UC-56) và tra cứu độc lập qua `/api/v1/customer-portal/feedbacks`; không sửa trực tiếp nội dung hay trạng thái phê duyệt/hiệu lực của Hồ sơ đã duyệt hoặc đã ký (PB-55, PAY-05).

**Xác nhận hồ sơ trước khi ký** (`CustomerConfirmationStatus`):
Trạng thái phối hợp riêng trên Hợp đồng/Phụ lục (`None`, `PendingConfirmation`, `Confirmed`, `FeedbackSubmitted`), tách khỏi trạng thái phê duyệt nội bộ (`ContractStatus`, [ADR 0003](docs/adr/0003-gop-submitted-va-under-review.md), [ADR 0013](docs/adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md)). Nhân viên Kinh doanh phụ trách gửi xác nhận sau khi Hồ sơ Đã duyệt; Khách hàng xác nhận đúng phiên bản (UC-53) để sẵn sàng gửi ký điện tử (UC-16), hoặc gửi phản hồi (UC-54) làm chuyển `FeedbackSubmitted` và chặn xác nhận cho tới khi phản hồi được xử lý.

## Nhật ký

**Nhật ký thao tác** (`SystemAuditLog`, bảng `system_audit_logs`):
Bản ghi một hành động nghiệp vụ trên đối tượng trong hệ thống, gắn với người thực hiện, thời điểm và kết quả hành động. `AuditLogInterceptor` tự ghi trong cùng transaction với thao tác; không ai sửa hoặc xóa được, kể cả Quản trị hệ thống (PB-13).

Gửi duyệt và quyết định duyệt được module Phê duyệt ghi (`SubmitApproval`, `Approve`, `RequestRevision`, `Reject`); Hồ sơ đổi trạng thái theo quyết định thì không ghi thêm dòng riêng. Bảng `customer_audit_logs` chỉ giữ thông tin tạo Khách hàng.

## Hợp đồng

**Hợp đồng** (`Contract`):
Thỏa thuận cung cấp dịch vụ giữa Công ty ABC và một Khách hàng, có thời gian hiệu lực, giá trị, điều khoản thanh toán và điều khoản dịch vụ.

Thông tin lập Hợp đồng gồm Khách hàng, ngày bắt đầu và kết thúc, giá trị cùng loại tiền, điều khoản thanh toán, điều khoản dịch vụ và Tệp đính kèm. Chỉ chọn Khách hàng đang hoạt động; ngày bắt đầu phải trước hoặc trùng ngày kết thúc. Hợp đồng mới ở trạng thái Nháp (PB-02).

Sửa Hợp đồng (PB-17): chỉ Người phụ trách, chỉ khi Nháp hoặc Yêu cầu sửa; không đổi Khách hàng. Lưu xong trạng thái giữ nguyên, không tự Gửi duyệt lại. Hợp đồng đã duyệt muốn thay đổi thì tạo Phụ lục.

**Phiên bản nội dung** (`Contract.ContentVersion`):
Số lần nội dung Hợp đồng đã được lưu, bắt đầu từ 1 và tăng 1 mỗi lần sửa. Khác với `Contract.Version` là cột chống sửa đè, tăng cả khi đổi trạng thái.

**Mã hợp đồng** (`Contract.Code`):
Mã nghiệp vụ do hệ thống sinh theo mẫu `HD-YYYY-NNNN`; người dùng không nhập tay.

**Phụ lục** (`Contract.IsAddendum`, hợp đồng gốc ở `ParentContractId`):
Văn bản thay đổi đơn giá, thời hạn, điều khoản thanh toán hoặc bổ sung dịch vụ của một Hợp đồng đã duyệt/hiệu lực, thay vì sửa trực tiếp hợp đồng gốc. Mã `<mã HĐ gốc>-PLnn`, dùng chung trạng thái Hợp đồng và có Loại hồ sơ, Quy trình phê duyệt riêng. Hợp đồng gốc chỉ đổi khi Phụ lục chuyển Hiệu lực: nhận thời hạn và điều khoản thanh toán mới, có nhật ký trước/sau; đơn giá và dịch vụ bổ sung đi qua phiên bản Bảng giá mới gắn Phụ lục ([ADR 0014](docs/adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)).

**Đề nghị thay đổi hợp đồng** (`CustomerRequest` với `RequestType = ContractChange`):
Yêu cầu Khách hàng gửi trên Cổng khách hàng để Công ty lập Phụ lục (UC-56); không đổi trực tiếp Hợp đồng.
_Avoid_: Bản sửa hợp đồng

**Tệp đính kèm** (`Attachment`):
Tệp (bản scan, văn bản hợp đồng…) gắn với một Hồ sơ.
_Avoid_: Hồ sơ (khi ý là tệp), file

### Trạng thái hợp đồng

**Nháp** (`Draft`): vừa tạo, được sửa, được xóa hẳn.
**Chờ duyệt** (`PendingApproval`): đã gửi duyệt, đang có một Lượt duyệt chạy. Không tách "Submitted" và "Under Review".
**Yêu cầu sửa** (`RevisionRequested`): người duyệt trả về; được sửa và gửi lại.
**Từ chối** (`Rejected`): kết thúc, không gửi lại được.
**Đã duyệt** (`Approved`): qua hết các Bước duyệt, chưa đến ngày hiệu lực.
**Hiệu lực** (`Active`): đã duyệt và đã đến ngày hiệu lực; không được xóa. Tác vụ nền `ContractLifecycleJob` tự chuyển theo ngày, không chờ ký điện tử ([ADR 0013](docs/adr/0013-hop-dong-hieu-luc-theo-ngay-khong-cho-ky.md)).
**Hết hạn** (`Expired`): quá ngày kết thúc (ngày kết thúc vẫn còn hiệu lực); không hủy được. Tự chuyển bởi `ContractLifecycleJob`; Phụ lục hết hạn cùng Hợp đồng gốc (ADR 0013).
**Đã hủy** (`Cancelled`): dừng hợp đồng, bắt buộc có lý do; từ Nháp, Chờ duyệt, Yêu cầu sửa, Đã duyệt, Hiệu lực. Hủy khi Chờ duyệt thì đóng Lượt duyệt đang chạy trong cùng transaction (ADR 0005). Đã hủy là trạng thái kết thúc, không quay về Nháp hoặc khôi phục (UC-19).

## Phê duyệt

**Hồ sơ** (`Document`):
Bất kỳ đối tượng nghiệp vụ nào phải đi qua phê duyệt: hợp đồng, phụ lục, bảng giá, bảng thanh toán.
_Avoid_: File, tài liệu

**Người phụ trách** (`Owner`):
Người dùng lập và giữ một Hồ sơ: duy nhất người này được sửa, Gửi duyệt và nhận lại Hồ sơ khi bị Yêu cầu sửa. Với Hợp đồng, đó là nhân viên Kinh doanh đã tạo nó.
_Avoid_: Người được giao, người tạo (khi ý là trách nhiệm)

**Phân công** (`AssignOwner`):
Trưởng phòng chọn Người phụ trách cho một Hồ sơ (khác với Người duyệt trong quy trình phê duyệt).
_Avoid_: Giao (dùng một mình)

**Loại hồ sơ** (`DocumentType`):
Phân loại Hồ sơ; mỗi loại gắn với một Quy trình phê duyệt. Thuộc module Phê duyệt; Quản trị hệ thống khai báo mã, tên, tiền tố đánh số (duy nhất), **thông tin bắt buộc** (`RequiredFields`), **tệp bắt buộc** (`RequiredAttachments`) và trạng thái Đang sử dụng / Ngừng sử dụng (`Active` / `Inactive`). Mã của loại đã được dùng thì không đổi được.

**Hành vi khi bị Từ chối** (`RejectionBehavior`):
Thuộc tính của Loại hồ sơ: **Kết thúc** (`Terminate`, mặc định, ADR 0004) hoặc **Cho sửa và gửi lại** (`AllowResubmit`, Bảng giá theo ADR 0009) ([ADR 0016](docs/adr/0016-cau-hinh-tu-choi-theo-loai-ho-so.md)).

**Quy trình phê duyệt** (`WorkflowDefinition`):
Cấu hình danh sách Bước duyệt theo thứ tự cho một Loại hồ sơ; là dữ liệu, không phải code.
_Avoid_: Workflow cứng, luồng if/else

**Phiên bản quy trình** (`VersionNumber`):
Mỗi lần thay đổi Quy trình phê duyệt của một Loại hồ sơ là một phiên bản mới (tên, mô tả, các Bước duyệt), đánh số tăng dần từ 1. Trạng thái: **Nháp** (`Draft`), **Đang kích hoạt** (`Active`, tối đa một bản trên mỗi Loại hồ sơ, dùng cho Hồ sơ gửi duyệt mới), **Ngừng sử dụng** (`Inactive`). Chỉ bản Nháp được sửa hoặc xóa; muốn đổi quy trình đang dùng thì tạo bản Nháp mới (trống hoặc sao chép bước từ bản cũ). Lượt duyệt đang chạy giữ phiên bản đã gửi. Loại hồ sơ Ngừng sử dụng không tạo được phiên bản mới.

**Bước duyệt** (`WorkflowStep`):
Một bước trong Quy trình phê duyệt, chỉ định một Vai trò hoặc một Người dùng cụ thể được xử lý ở bước đó.

**Người duyệt** (`Approver`):
Người dùng được phép xử lý một Bước duyệt trong một Lượt duyệt. Danh sách Người duyệt được chốt lúc Lượt duyệt vào bước đó, và không bao giờ chứa người đã Gửi duyệt.
_Avoid_: Người được giao, assignee, reviewer

**Danh sách hồ sơ chờ duyệt**:
Các Hồ sơ đang ở Bước duyệt mà Người duyệt hiện tại có thẩm quyền xử lý. Từ danh sách này, Người duyệt mở nội dung Hồ sơ, Tệp đính kèm và ý kiến của các bước trước; khi không có Hồ sơ thì hiển thị thông báo (PB-04).

**Nhận xử lý** (`Claim`):
Một Người duyệt tự chọn một Hồ sơ đang chờ ở bước của mình; người xử lý trước thì bước hoàn thành, người khác không xử lý lại được.
_Avoid_: Được giao, được phân công

**Gửi duyệt** (`Submit`):
Hành động của người lập Hồ sơ, tạo ra đúng một Lượt duyệt mới.

**Lượt duyệt** (`ApprovalInstance`):
Một lần Hồ sơ đi qua Quy trình phê duyệt, từ lúc Gửi duyệt đến khi Đồng ý ở bước cuối, Yêu cầu sửa hoặc Từ chối. Tiến độ (bước hiện tại, người đang giữ, bước đã xong/còn lại) nằm ở đây, không nằm trên Hồ sơ.
_Avoid_: Phiên duyệt, request

**Bước của lượt duyệt** (`ApprovalInstanceStep`):
Một Bước duyệt bên trong một Lượt duyệt: trạng thái (chưa tới, đang xử lý, đã xong), người xử lý, hành động và lý do/ý kiến.
_Avoid_: Task, công việc, step

**Người duyệt đã chốt** (`ApprovalStepApprover`):
Từng Người duyệt trong danh sách được chốt lúc Lượt duyệt vào bước; danh sách không đổi trong suốt thời gian bước đó đang xử lý.
_Avoid_: Assignee, người được giao

**Đồng ý** (`Approve`):
Hành động hoàn thành Bước duyệt hiện tại; ở bước cuối thì Hồ sơ chuyển Đã duyệt. Không yêu cầu nhận xét; chỉ Yêu cầu sửa và Từ chối bắt buộc lý do (APR-03).

**Yêu cầu sửa** (`RequestRevision`):
Hành động kết thúc Lượt duyệt và trả Hồ sơ về Người phụ trách; bắt buộc lý do. Gửi lại tạo Lượt duyệt mới chạy từ bước đầu.

**Từ chối** (`Reject`):
Hành động kết thúc Lượt duyệt và Hồ sơ vĩnh viễn; bắt buộc lý do. Ngoại lệ: Bảng giá bị Từ chối được sửa và gửi duyệt lại, tạo Lượt duyệt mới từ bước đầu ([ADR 0009](docs/adr/0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md)).
_Avoid_: Trả về (dùng Yêu cầu sửa)

## Danh mục dịch vụ

**Dịch vụ** (`Service`):
Hoạt động logistics Công ty ABC cung cấp, thuộc một Nhóm dịch vụ và chọn một Đơn vị tính cùng một Thuế suất mặc định từ các danh mục dùng chung.

Chỉ được xóa Dịch vụ chưa từng được dùng ở bất kỳ Hồ sơ nào. Dịch vụ đã dùng chỉ được Ngừng sử dụng, giữ nguyên dữ liệu trên Hồ sơ đã có (UC-10 A3.3, PB-10).

**Nhóm dịch vụ** (`ServiceGroup`):
Nhóm phân loại Dịch vụ, gồm vận chuyển, lưu kho, bốc xếp và vận hành thiết bị.

**Đơn vị tính** (`UnitOfMeasure`):
Mục trong danh mục dùng chung xác định cách đo lượng Dịch vụ, ví dụ container, tấn, chuyến hoặc ngày lưu kho; được quản lý độc lập với Dịch vụ.

Được sửa tên khi chưa có Dịch vụ sử dụng đơn vị này phát sinh Bảng giá, sản lượng hoặc Bảng thanh toán. Khi đã phát sinh, tên không được thay đổi; vẫn được sửa mô tả. Muốn dùng đơn vị khác thì tạo Đơn vị tính mới.

**Thuế suất** (`TaxRate`):
Mục trong danh mục dùng chung xác định tỷ lệ thuế, được quản lý độc lập với Dịch vụ. Thuế suất được chọn trên Dịch vụ là giá trị mặc định; Bảng thanh toán giữ thuế tại thời điểm lập.

Thuế suất chưa được Dịch vụ nào sử dụng được sửa tỷ lệ. Khi đã được sử dụng, tỷ lệ không được thay đổi; vẫn được sửa tên và mô tả. Muốn áp dụng tỷ lệ khác thì tạo Thuế suất mới và chọn lại trên Dịch vụ.

## Đăng nhập và phiên làm việc

**Tài khoản nội bộ** (`User`, bảng `users`):
Thông tin đăng nhập của Người dùng: tên đăng nhập hoặc email, mật khẩu băm, trạng thái. Tài khoản của Khách hàng nằm ở bảng riêng `customer_accounts`, không dùng chung với `users`.

**Phiên đăng nhập** (`UserSession`):
Một lần đăng nhập thành công, gồm hash của access token (JWT, sống 60 phút), refresh token và cờ **Ghi nhớ đăng nhập** (`RememberMe`, mặc định `false`). Phiên không ghi nhớ có refresh token sống 7 ngày (`JwtOptions.RefreshTokenLifetimeDays`); phiên ghi nhớ có refresh token sống 30 ngày (`JwtOptions.RememberMeRefreshTokenLifetimeDays`) và không áp dụng tự đăng xuất sau 30 phút không thao tác (UC-07.3 A1, [ADR 0019](docs/adr/0019-ghi-nho-dang-nhap-va-tu-dang-xuat-30-phut.md)). Làm mới token (xoay vòng) giữ nguyên `RememberMe` của phiên cũ. Mọi request chỉ được chấp nhận khi phiên của access token còn hiệu lực; đăng xuất, làm mới token, khóa tài khoản, và (với tài khoản nội bộ) đặt lại mật khẩu hoặc đổi mật khẩu (các phiên khác) làm phiên mất hiệu lực ngay đối với cả phiên ghi nhớ lẫn không ghi nhớ, không đợi token hết hạn. Code nghiệp vụ không đọc token mà hỏi `ICurrentUser` (nhân viên) hoặc `ICurrentCustomer` (Cổng khách hàng). Bảng dùng chung cho cả hai loại tài khoản, phân biệt bằng `UserType`: nhân viên có `UserId`, Tài khoản khách hàng có `CustomerAccountId` với `UserType = CustomerPortal`.

**Phiên Cổng khách hàng**:
Phiên của Tài khoản khách hàng dùng scheme xác thực `CustomerPortal` thay vì scheme mặc định của nhân viên, cùng khóa ký JWT nhưng kiểm tra `UserType`. Nhờ vậy token khách hàng bị từ chối ở API nội bộ và token nhân viên bị từ chối ở API Cổng khách hàng (UC-07.2).

**Tạm khóa** (`LockedUntil`):
Sai mật khẩu 5 lần liên tiếp thì tài khoản bị khóa đăng nhập 15 phút (UC-07.2 A3); API trả `423`. Tự hết hạn, không cần Quản trị hệ thống.

**Khóa tài khoản** (`Status = Locked`):
Do Quản trị hệ thống khóa (UC-22); API trả `403` cho tới khi được mở khóa. Khác với Tạm khóa. Khóa thu hồi mọi Phiên đăng nhập của tài khoản; mở khóa không khôi phục phiên cũ (phải đăng nhập lại); lý do khóa/mở khóa ghi trong Nhật ký thao tác. Không khóa chính mình, người quản trị cuối cùng hay Người duyệt hợp lệ cuối cùng của bước đang xử lý hoặc bước chưa tới của Hồ sơ đang chờ duyệt.

**Tài khoản mẫu**:
Bộ người dùng nạp sẵn ở môi trường dev (`IdentitySeed`, mật khẩu chung `Admin@123`) để các thành viên đăng nhập thử theo từng Vai trò. Không dùng ở môi trường thật.

**Đổi mật khẩu** (UC-24):
Người dùng đã đăng nhập tự đổi mật khẩu bằng cách nhập đúng mật khẩu hiện tại và mật khẩu mới khác mật khẩu cũ. Mật khẩu mới phải có từ 8 đến 100 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt (`PasswordPolicy`). Đổi thành công thì mật khẩu cũ hết hiệu lực, mọi Phiên đăng nhập khác của tài khoản bị thu hồi (phiên hiện tại giữ nguyên), cờ `MustChangePassword` được bỏ và Nhật ký ghi hành động `ChangePassword` không kèm mật khẩu. Khi `MustChangePassword` đang bật, backend chỉ cho đổi mật khẩu, đăng xuất hoặc xem thông tin phiên (`/api/me`).
_Avoid_: Đặt lại mật khẩu (khi ý là Quản trị hệ thống cấp mật khẩu tạm, UC-23), quên mật khẩu

**Mật khẩu tạm**:
Giá trị ngẫu nhiên cấp một lần khi Quản trị hệ thống Đặt lại mật khẩu (UC-23). Trả trong response đặt lại và hiển thị một lần (ADR 0011), chỉ lưu dạng băm, không vào Nhật ký thao tác. Đặt lại cũng thu hồi mọi Phiên đăng nhập của tài khoản; không áp dụng cho tài khoản đang bị Khóa tài khoản và không tự đặt lại cho chính mình (dùng Đổi mật khẩu, UC-24).

**Bắt buộc đổi mật khẩu** (`MustChangePassword`):
Cờ trạng thái bật khi cấp Mật khẩu tạm (và với tài khoản mới tạo). Khi cờ bật, backend chỉ cho đổi mật khẩu, đăng xuất và xem thông tin phiên (`/api/me`); cờ được bỏ khi đổi mật khẩu xong (UC-24).

**Bản nháp form** (`useFormDraft`):
Nội dung đang nhập trên một form, tự lưu trong trình duyệt theo người dùng, form và Hồ sơ, giữ tối đa 7 ngày (PB-69). Chỉ nằm trên máy của người nhập, chưa phải Hồ sơ.
_Avoid_: Nháp (đó là trạng thái `Draft` của Hồ sơ đã lưu trong hệ thống)

## Bảng giá

**Bảng giá** (`PriceList`):
Hồ sơ quy định đơn giá các dịch vụ áp dụng cho một Khách hàng hoặc Hợp đồng trong một khoảng thời gian hiệu lực xác định (PRC-01, PRC-02).
_Avoid_: Báo giá (khi ý là hồ sơ bảng giá), biểu giá

**Mã bảng giá** (`PriceList.Code`):
Mã nghiệp vụ do hệ thống sinh theo mẫu `BG-YYYY-NNNN`; người dùng không nhập tay.

**Phiên bản bảng giá** (`PriceList.VersionNumber`):
Số thứ tự phiên bản nghiệp vụ, bắt đầu từ 1. Khi tạo phiên bản mới (PB-33), liên kết với phiên bản trước bằng `PriceList.PreviousVersionId`. Đây là tên thuộc tính trong schema hiện tại; không dùng `Version` hay `ParentPriceListId` cho nghĩa này.

**Phiên bản bản ghi bảng giá** (`PriceList.Version`):
Cột chống sửa đè (EF Core concurrency token), khác với Phiên bản bảng giá. Không dùng cột này để hiển thị số phiên bản nghiệp vụ.

**Dòng giá** (`PriceListLine`):
Quy định đơn giá của một Dịch vụ trong Bảng giá: `ServiceId`, Đơn vị tính lưu tại dòng (`Unit`), `UnitPrice` và ghi chú. Đơn vị tính lấy theo Dịch vụ từ danh mục, không nhận đơn vị tùy ý từ client. UC-29 yêu cầu đơn giá lớn hơn 0 và không lặp Dịch vụ trong một Bảng giá; constraint hiện tại chỉ chặn giá âm nên API vẫn phải kiểm tra giá bằng 0.

**Thời gian hiệu lực bảng giá** (`PriceList.EffectiveFrom`, `PriceList.EffectiveTo`):
Ngày bắt đầu và ngày kết thúc áp dụng theo PRC-02. Schema dùng `DateTimeOffset`; Bảng giá mới lưu 00:00 UTC của ngày chọn và bắt buộc hai ngày. `EffectiveTo` null trên dữ liệu cũ được xem là không giới hạn khi kiểm trùng. Xem [thiết kế Bảng giá](docs/design/task-31-pricelists.md).

**Phạm vi áp dụng bảng giá**:
Hợp đồng đã duyệt hoặc có hiệu lực của Khách hàng và các Dịch vụ mà Bảng giá áp dụng. Thời hạn Bảng giá nằm trong thời hạn Hợp đồng; một Hợp đồng có thể có nhiều Bảng giá và nhiều phiên bản, tuân thủ ràng buộc chống trùng theo Khách hàng và Dịch vụ. Xem [ADR 0012](docs/adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md).

**Gia hạn bảng giá**:
Tạo phiên bản Nháp kế tiếp giữ nguyên Dịch vụ và đơn giá, từ ngày sau khi bản cũ hết hạn tới ngày kết thúc mới trong thời hạn Hợp đồng. Phiên bản gia hạn được gửi Ban Giám đốc duyệt trước khi áp dụng.

**Xuất bảng giá** (`GET /api/v1/pricelists/{id}/export-pdf`):
Tải tệp PDF của Bảng giá Đang áp dụng và chưa qua ngày kết thúc, ghi Mã bảng giá, Phiên bản bảng giá và Thời gian áp dụng để gửi Khách hàng (PB-50). Chỉ Người phụ trách và Trưởng phòng Kinh doanh xuất được; mỗi lần xuất ghi nhật ký `ExportPriceListPdf`. Khác Gửi bảng giá cho Khách hàng qua Cổng khách hàng (UC-49).

**Người phụ trách bảng giá** (`PriceList.CreatedBy`):
Người tạo Bảng giá, được kiểm tra khi Gửi duyệt. Tạo Nháp không tự sinh Lượt duyệt; Gửi duyệt dùng module Phê duyệt chung (ADR 0005, 0006).

### Trạng thái bảng giá

**Nháp** (`Draft`): vừa tạo mới (phiên bản 1) hoặc vừa tạo phiên bản mới từ bảng giá cũ, hoặc được lưu sau khi sửa từ Từ chối / Yêu cầu sửa; được phép sửa, xóa hoặc gửi duyệt.
**Chờ duyệt** (`PendingApproval`): đã gửi duyệt, đang có một Lượt duyệt chạy; bị khóa không được chỉnh sửa trực tiếp.
**Yêu cầu sửa** (`RevisionRequested`): người duyệt trả về kèm góp ý; Người phụ trách được sửa và gửi lại.
**Từ chối** (`Rejected`): bị người duyệt từ chối kèm lý do; được sửa và gửi lại (PRC-06). Bảng giá gốc đang áp dụng không bị ảnh hưởng (PB-34).
**Đã duyệt** (`Approved`): Ban Giám đốc đã phê duyệt, chờ đến ngày hiệu lực. Phê duyệt luôn dừng ở trạng thái này, kể cả khi ngày bắt đầu đã tới. Khách hàng xem được ngay trên Cổng khách hàng với nhãn "Đã duyệt – chờ áp dụng", nhưng chưa phải bảng giá hiện hành (UC-57).
**Đang áp dụng** (`Active`): đã duyệt và đến ngày bắt đầu hiệu lực (`EffectiveFrom`), còn trong khoảng áp dụng; tương ứng `Effective` trong đề bài. **Kích hoạt hiệu lực** do tác vụ nền `PriceListActivationJob` chạy lúc khởi động rồi mỗi giờ: Bảng giá Đã duyệt có `EffectiveFrom` ≤ thời điểm hiện tại (UTC) chuyển sang Đang áp dụng.
**Bị thay thế** (`Superseded`): phiên bản cũ tự động chuyển sang trạng thái này khi phiên bản mới chuyển sang Đang áp dụng (PRC-04). Các bảng thanh toán đã lập trước đó vẫn giữ nguyên đơn giá cũ (PAY-03).
**Hết hiệu lực** (`Expired`): đã qua ngày kết thúc áp dụng (`EffectiveTo`); `PriceListActivationJob` tự chuyển sau bước kích hoạt (ADR 0013).

## Ký điện tử

**Phiên ký** (`EsignSession`):
Một lần gửi Hồ sơ Đã duyệt sang dịch vụ ký điện tử, gồm tệp PDF, mã băm và các Lượt ký. Mỗi Hồ sơ chỉ có một Phiên ký đang hoạt động; gửi lại thì tạo phiên mới liên kết với phiên cũ (UC-16, UC-18).

Phiên ký có trạng thái riêng (`EsignSessionStatuses`): Chờ gửi ký (`PendingSend`), Đang ký (`Signing`), Ký thành công (`Signed`), Ký thất bại (`Failed`), Hủy ký (`Cancelled`). Kết quả ký không làm đổi trạng thái phê duyệt của Hợp đồng (ADR 0003, ADR 0015).
_Avoid_: Giao dịch ký, hồ sơ ký

**Hồ sơ chờ ký**:
Danh sách Phiên ký Đang ký mà Lượt ký hiện tại thuộc về thành viên Ban Giám đốc đang đăng nhập (UC-17). Khác với Hồ sơ chờ duyệt, là việc của Người duyệt trong Lượt duyệt.

**Lượt ký** (`EsignSession.SignRounds`):
Phần ký của một người trong Phiên ký, theo thứ tự đã định. Khi Dịch vụ ký điện tử xác nhận, Lượt ký lưu thời điểm ký (`SignedAt`) và mã sự kiện đã ghi nhận (`CallbackEventId`). Sau khi xác nhận lượt hiện tại, hệ thống mới mở lượt kế tiếp.
_Avoid_: Bước duyệt (thuộc Lượt duyệt)

**Đề nghị gửi lại phiên ký** (`CustomerRequest` với `RequestType = SigningResend`):
Yêu cầu do người ký phía Khách hàng gửi khi Phiên ký đang ở lượt Khách hàng hoặc ở trạng thái Ký thất bại / Hủy ký chưa bị thay thế (UC-61, PB-62), cấp mã `YC-YYYY-NNNN` và lưu tách biệt với trạng thái Phiên ký lẫn kết quả phê duyệt nội bộ để Người phụ trách xử lý gửi lại qua UC-18.

## Thông báo

**Thông báo** (`Notification`):
Tin gửi tới một Người dùng hoặc một Tài khoản khách hàng về Hồ sơ hay sự kiện liên quan, có trạng thái đã đọc. Người dùng chỉ xem và đánh dấu đã đọc Thông báo gửi cho mình.

**Sự kiện chờ gửi** (`OutboxEvent`):
Sự kiện lưu cùng transaction với thao tác nghiệp vụ để tác vụ nền gửi đi sau, nhờ vậy dịch vụ ngoài lỗi không làm hỏng dữ liệu đã lưu (APR-07, ADR 0005). Module Ký điện tử chạy `SigningOutboxWorker` để xử lý các sự kiện `EsignSession.CreateTransaction`, `EsignSession.CancelTransaction`, `EsignSession.SendNotification` theo cơ chế giữ khóa có thời hạn (`LockedUntil`), thử lại giãn cách lũy thừa (`NextAttemptAt`, `LastError`), và tra cứu trạng thái gửi qua `GET /api/v1/esign/sessions/{id}/dispatch-status` (PAY-07).

## Sản lượng

**Kỳ sản lượng** (`ProductionPeriod`):
Khoảng thời gian ghi nhận và đối soát Sản lượng của một Hợp đồng. Các Kỳ sản lượng của cùng một Hợp đồng không chồng lấn ngày.

**Sản lượng** (`ProductionVolume`):
Lượng Dịch vụ thực tế đã thực hiện trong một Kỳ sản lượng, do phòng Khai thác ghi nhận kèm chứng từ.

**Import sản lượng**:
Ghi nhận Sản lượng từ tệp Excel (`.xlsx`) theo 2 bước: xem trước (kiểm tra từng dòng, báo dòng lỗi, chưa lưu gì) rồi xác nhận lưu chỉ các dòng hợp lệ trong một giao dịch (UC-33, PB-35).
_Avoid_: Nhập hàng loạt, upload sản lượng

**Lần ghi nhận sản lượng** (`ProductionEntryRequest`):
Bản ghi một lần ghi nhận hoặc import Sản lượng đã xử lý, khóa theo `(Người dùng, Idempotency-Key)`; gửi lại cùng khóa và cùng nội dung thì trả kết quả cũ, không ghi trùng (đề bài mục 5.5).

**Kiểm tra dữ liệu sản lượng** (`ProductionPeriod.Warnings`, `ProductionVolumeDataValidator`):
Đối chiếu các dòng Sản lượng trong một Kỳ sản lượng theo bốn quy tắc trước khi chốt đối soát (UC-35, PB-37): trùng số chứng từ trong cùng Hợp đồng / Kỳ (`DuplicateDocumentNumber`), ngày phát sinh ngoài thời hạn hiệu lực Hợp đồng (tính cả Phụ lục Hiệu lực theo [ADR 0014](docs/adr/0014-phu-luc-la-hop-dong-con-ap-thay-doi-khi-hieu-luc.md)) hoặc ngoài khoảng ngày của kỳ (`OutOfContractTerm`), Dịch vụ không thuộc phạm vi Hợp đồng / Bảng giá hiệu lực áp dụng tại ngày phát sinh (`ServiceOutOfScope`, [ADR 0012](docs/adr/0012-bang-gia-bat-buoc-hop-dong-va-gia-han.md), [ADR 0018](docs/adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md)), và khối lượng theo Dịch vụ biến động vượt ngưỡng `%` cấu hình (`Operations:AbnormalVolumeThresholdPercent`, mặc định `50%`) so với kỳ trước liền kề (`AbnormalQuantity`). Nhân viên Khai thác có thể xác nhận đã xem xét cảnh báo (`Acknowledged`) kèm ghi chú bắt buộc khi kỳ chưa khóa; kỳ đã khóa chỉ cho xem cảnh báo.

**Khóa kỳ** (`ProductionPeriod.IsLocked`):
Chốt Sản lượng của kỳ. Chỉ Kỳ sản lượng đã khóa và được Khách hàng đồng ý mới dùng để lập Bảng thanh toán (UC-37, PAY-02).

**Điều chỉnh sản lượng sau khóa kỳ** (`LockedVolumeAdjustmentController`):
Sửa số lượng của một dòng Sản lượng khi kỳ đã khóa, bắt buộc có lý do (UC-46, PB-48). Dòng Sản lượng giữ số ngay trước lần sửa (`PreviousQuantity`), lý do, người và thời điểm sửa; mọi lần sửa nằm trong Nhật ký thao tác (`AdjustLockedProductionVolume`). Kỳ vẫn khóa và chuyển Chờ đối soát lại. Bảng thanh toán đã lập từ kỳ không tự thay đổi: bảng chưa duyệt thì Kế toán tính lại, bảng đã duyệt hoặc đã ký thì lập Hồ sơ điều chỉnh / hủy (PAY-05), bảng đang ký thì hủy phiên ký rồi tính lại (PAY-07).
_Avoid_: Mở khóa kỳ

**Phiên bản bản kê sản lượng** (`ProductionPeriod.StatementVersion`):
Số thứ tự bản kê sản lượng đã phát hành để gửi đối soát với Khách hàng, bắt đầu từ 1 ở lần gửi đầu và tăng 1 mỗi lần gửi lại (UC-36); Cổng khách hàng kiểm tra khớp phiên bản này khi Khách hàng xác nhận đồng ý hoặc gửi phản hồi báo sai (UC-53, UC-54).

### Trạng thái đối soát kỳ sản lượng

Lưu ở cột `ProductionPeriod.ReconciliationStatus`:

**Chưa đối soát** (`PendingReconciliation`): trạng thái mặc định của Kỳ sản lượng mới tạo, chưa gửi bản kê cho Khách hàng.
**Chờ khách hàng đối soát** (`PendingCustomerReconciliation`): đã gửi bản kê sản lượng cho Khách hàng (UC-36), đang chờ phản hồi.
**Đã đồng ý** (`Agreed`): Khách hàng xác nhận khớp số liệu; kỳ chưa khóa đủ điều kiện Khóa kỳ (UC-37), kỳ đã khóa (sau UC-46) đủ điều kiện lập Bảng thanh toán.
**Khách hàng báo sai** (`Disputed`): Khách hàng phản hồi sai lệch kèm minh chứng; phòng Khai thác điều chỉnh (UC-34 hoặc UC-46) rồi gửi lại đối soát.
**Chờ đối soát lại** (`PendingReReconciliation`): số liệu sản lượng của kỳ bị thêm hoặc điều chỉnh sau khi đã gửi đối soát hoặc đã đồng ý (UC-33 A8, UC-34 A8, UC-46); bản kê cũ bị hủy và kỳ phải được đối soát lại (UC-36) trước khi khóa kỳ hoặc lập Bảng thanh toán.

## Bảng thanh toán và công nợ

**Bảng thanh toán** (`PaymentSheet`):
Hồ sơ tính tiền một Kỳ sản lượng từ Hợp đồng Hiệu lực, các Bảng giá phù hợp và Sản lượng đã khóa/được Khách hàng đồng ý (PAY-01, PAY-02). Người lập (`CreatedBy`) là Người phụ trách; một Bảng thanh toán có thể sử dụng nhiều Bảng giá thông qua liên kết `PriceListId` trên từng Dòng thanh toán ([ADR 0018](docs/adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md)).
_Avoid_: Hóa đơn, quyết toán

**Dòng thanh toán** (`PaymentSheetLine`):
Tiền của một Dịch vụ theo từng nguồn Bảng giá (`PriceListId`) trong Bảng thanh toán, gom theo `(ServiceId, PriceListId)` căn cứ ngày phát sinh sản lượng (`OccurrenceDate`); giữ cứng đơn vị tính, đơn giá và thuế suất tại thời điểm tính (PAY-03, [ADR 0018](docs/adr/0018-bang-thanh-toan-nhieu-bang-gia-va-dong-uc-50.md)).

**Hồ sơ điều chỉnh / hủy bảng thanh toán** (`PaymentSheet.IsAdjustment = true`):
Bảng thanh toán lập để điều chỉnh hoặc hủy một Bảng thanh toán gốc đã duyệt hoặc đã ký, thay vì sửa trực tiếp (PAY-05, UC-43). Liên kết với bảng gốc qua `OriginalPaymentSheetId`; loại hồ sơ ghi ở `AdjustmentKind`: **Điều chỉnh** (`Adjustment`) hoặc **Hủy** (`Cancellation`); lý do ghi ở `AdjustmentReason`, khác `EditReason` (lý do sửa hoặc ký thất bại). Dùng chung Loại hồ sơ, mã `TT-YYYY-NNNN` và các trạng thái của Bảng thanh toán, đi qua đối soát, phê duyệt và ký riêng. Chỉ lập từ bảng gốc ở Đã duyệt hoặc Ký hoàn tất, Hợp đồng còn Hiệu lực; bảng **Đã phát hành** chưa hỗ trợ ([deferred.md](docs/deferred.md), mục Bảng thanh toán). Mỗi bảng gốc có tối đa một hồ sơ đang xử lý, trong lúc đó bảng gốc không gửi ký được. Bảng điều chỉnh tính lại Số lượng từ Sản lượng đã đối soát lại (PAY-02), chép đơn giá và thuế từ bảng gốc (PAY-03), chứa đủ mọi dòng với số cũ và số mới. Bảng hủy không có dòng, tổng tiền bằng 0 ([sequence UC-43](docs/sequence-diagram/uc-43-create-payment-sheet-adjustment.md)).
_Avoid_: Hồ sơ điều chỉnh (khi nói chung cả hủy), hóa đơn điều chỉnh

**Bảng thanh toán gốc** (`PaymentSheet.OriginalPaymentSheetId` trỏ tới):
Bảng thanh toán bị một Hồ sơ điều chỉnh / hủy thay thế. Giữ nguyên dữ liệu; chuyển Hết hiệu lực khi hồ sơ điều chỉnh / hủy tới Ký hoàn tất, giữ nguyên nếu hồ sơ bị Từ chối.

**Trạng thái Bảng thanh toán liên quan phê duyệt, ký và điều chỉnh** (`PaymentSheet.Status`):
**Chờ duyệt** (`PendingApproval`) → **Đã duyệt** (`Approved`, đủ điều kiện gửi ký, PAY-06), **Yêu cầu sửa** (`RevisionRequested`) hoặc **Từ chối** (`Rejected`, kết thúc theo ADR 0016) qua UC-41 ([sequence UC-41](docs/sequence-diagram/uc-41-approve-payment-sheet.md)). **Đang ký** (`Signing`) → **Ký hoàn tất** (`SigningComplete`); ký thất bại hoặc bị hủy thì về Yêu cầu sửa (sơ đồ 5.3, PAY-07). **Hết hiệu lực** (`Expired`): Bảng thanh toán gốc đã bị Hồ sơ điều chỉnh / hủy Ký hoàn tất thay thế.
_Avoid_: Hết hạn (dành cho Hợp đồng, Bảng giá)

**Trạng thái đối soát bảng thanh toán** (`PaymentSheet.ReconciliationStatus`):
Ghi nhận kết quả đối soát giữa Kế toán và Khách hàng trước khi trình duyệt (`Agreed`, `Disputed`), tương ứng các trạng thái Bảng thanh toán `WaitingCustomer`, `CustomerAgreed`, `CustomerDisputed` (UC-40, UC-53, UC-54).

**Phát hành** (`PaymentSheet.Status`: `SigningComplete` → `Published`):
Nhân viên Kế toán lập bảng đưa Bảng thanh toán đã Ký hoàn tất vào theo dõi thu tiền: lưu bản PDF đã ký và tạo đúng một khoản Công nợ trong cùng transaction (PB-44, [sequence UC-42](docs/sequence-diagram/uc-42-publish-payment-sheet.md)). Kế toán xác nhận hạn thanh toán lúc phát hành, đối chiếu điều khoản thanh toán của Hợp đồng. Không phát hành Bảng hủy hoặc bảng gốc đang có Hồ sơ điều chỉnh / hủy chưa kết thúc. Trạng thái sau phát hành: **Đã phát hành**.
_Avoid_: Xuất bản, xuất hóa đơn

**Công nợ** (`Receivable`):
Khoản phải thu phát sinh từ một Bảng thanh toán đã phát hành, gồm số phải thu, đã thu, còn lại và hạn thanh toán.
Trạng thái: **Chưa thanh toán** (`Outstanding`), **Thanh toán một phần** (`PartiallyPaid`), **Đã thanh toán** (`Settled`, còn nợ bằng 0) và **Quá hạn** (`Overdue`) *(tính lúc đọc, không ghi mới vào DB)*.
_Avoid_: Đã tất toán

**Quá hạn** (`Overdue`):
Khoản Công nợ còn nợ và đã qua ngày hạn thanh toán theo giờ Việt Nam; đúng ngày hạn thì chưa quá hạn. Tính lúc đọc từ `RemainingAmount` và `DueDate`, được ưu tiên hiển thị trước Chưa thanh toán và Thanh toán một phần (PB-46, [sequence UC-44](docs/sequence-diagram/uc-44-track-receivables.md)).
_Avoid_: Hết hạn

**Khoản thanh toán của khách hàng** (phần tử của `Receivable.PaymentRecords`):
Một lần Nhân viên Kế toán ghi nhận tiền Khách hàng đã trả cho một khoản Công nợ: số tiền, ngày thanh toán, chứng từ và người ghi. Được trả một phần nhiều lần, không vượt số còn nợ (PB-47, [sequence UC-45](docs/sequence-diagram/uc-45-record-customer-payment.md)).
_Avoid_: Phiếu thu, Bảng thanh toán

**Đề nghị đối chiếu công nợ** (`CustomerRequest` với `RequestType = ReceivableReconciliation`):
Yêu cầu Khách hàng gửi Nhân viên Kế toán để làm rõ chênh lệch hoặc bổ sung chứng từ thanh toán (UC-63). Lưu tại `customer_requests`, liên kết Công nợ (`RelatedEntityType = Receivable`, `RelatedEntityId` là mã định danh Công nợ), kèm tham chiếu giao dịch nếu có. Mã yêu cầu `YC-YYYY-NNNN` dùng chung chuỗi với UC-51. Đề nghị và kết quả xử lý không tự thay đổi số đã thu.
