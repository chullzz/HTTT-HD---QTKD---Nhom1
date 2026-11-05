namespace Qtkd.Api.Approvals;

/// <summary>Không tìm thấy Lượt duyệt (HTTP 404 khi có tầng API).</summary>
public class ApprovalNotFoundException(string message) : Exception(message);

/// <summary>Hồ sơ chưa đủ điều kiện Gửi duyệt hoặc cấu hình Quy trình chưa hợp lệ (HTTP 400).</summary>
public class ApprovalValidationException(string message) : Exception(message);

/// <summary>Người dùng không phải Người duyệt của Bước duyệt hiện tại (APR-01, HTTP 403).</summary>
public class ApprovalForbiddenException(string message) : Exception(message);

/// <summary>Lượt duyệt đã kết thúc hoặc Bước duyệt đã được xử lý (APR-02, HTTP 409).</summary>
public class ApprovalConflictException(string message) : Exception(message);
