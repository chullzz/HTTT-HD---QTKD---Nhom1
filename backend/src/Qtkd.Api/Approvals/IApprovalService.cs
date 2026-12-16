namespace Qtkd.Api.Approvals;

/// <summary>
/// Nghiệp vụ phê duyệt dùng chung cho mọi Loại hồ sơ (ADR 0005). Tầng API của từng module
/// (TASK-08..11) truyền vào <c>ICurrentUser.Id</c> ở tham số người thao tác.
/// </summary>
public interface IApprovalService
{
    /// <summary>
    /// Gửi duyệt: tạo đúng một Lượt duyệt mới chạy từ Bước duyệt đầu tiên. Nếu Hồ sơ đang có Lượt duyệt
    /// chạy thì trả về Lượt duyệt đó (PB-03).
    /// </summary>
    Task<ApprovalInstance> SubmitAsync(string documentType, Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken = default);

    /// <summary>Đồng ý ở Bước duyệt hiện tại; bước cuối thì Hồ sơ chuyển Đã duyệt (APR-01, APR-02).</summary>
    Task<ApprovalInstance> ApproveAsync(Guid approvalInstanceId, Guid approverUserId, string? note = null, CancellationToken cancellationToken = default);

    /// <summary>Yêu cầu sửa: kết thúc Lượt duyệt và trả Hồ sơ về Người phụ trách; bắt buộc lý do (APR-03).</summary>
    Task<ApprovalInstance> RequestRevisionAsync(Guid approvalInstanceId, Guid approverUserId, string reason, CancellationToken cancellationToken = default);

    /// <summary>Từ chối: kết thúc Lượt duyệt và Hồ sơ vĩnh viễn; bắt buộc lý do (ADR 0004, APR-03).</summary>
    Task<ApprovalInstance> RejectAsync(Guid approvalInstanceId, Guid approverUserId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Đóng Lượt duyệt đang chạy của Hồ sơ khi Hồ sơ bị hủy (ADR 0005, UC-19). Chạy trên cùng DbContext
    /// để bên gọi commit trong cùng transaction; trả danh sách UserId của Người duyệt ở bước hiện tại.
    /// </summary>
    Task<IReadOnlyList<Guid>> CancelRunningInstanceAsync(string documentType, Guid documentId, Guid cancelledByUserId, string reason, CancellationToken cancellationToken = default);
}
