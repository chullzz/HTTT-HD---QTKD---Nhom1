namespace Qtkd.Api.Approvals;

/// <summary>
/// Loại hồ sơ cắm vào module Phê duyệt qua interface này (ADR 0005). Module Phê duyệt gọi các hàm
/// dưới đây TRONG CÙNG transaction với việc cập nhật Lượt duyệt, nên trạng thái Hồ sơ và Lượt duyệt
/// không bao giờ lệch nhau. Hàm nào sửa Hồ sơ thì sửa qua <c>AppDbContext</c> dùng chung; service gọi
/// <c>SaveChanges</c> sau khi hàm trả về nên thay đổi của Hồ sơ được commit cùng Lượt duyệt (hoặc
/// rollback cùng nếu một bên lỗi).
/// </summary>
public interface IDocumentApprovalHandler
{
    /// <summary>Mã Loại hồ sơ, khớp <see cref="WorkflowDefinition.DocumentType"/>.</summary>
    string DocumentType { get; }

    /// <summary>
    /// Kiểm tra Hồ sơ đã đủ điều kiện Gửi duyệt chưa: đủ thông tin bắt buộc và đúng Người phụ trách
    /// đang gửi. Trả <c>false</c> thì Hồ sơ không được Gửi duyệt.
    /// </summary>
    Task<bool> CanSubmitAsync(Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken);

    /// <summary>Gửi duyệt thành công: chuyển Hồ sơ sang trạng thái Chờ duyệt.</summary>
    Task OnSubmittedAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Đồng ý ở bước cuối: chuyển Hồ sơ sang trạng thái đã duyệt.</summary>
    Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Yêu cầu sửa: trả Hồ sơ về Người phụ trách (ADR 0004).</summary>
    Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>
    /// Từ chối: kết thúc Hồ sơ (ADR 0004). Được sửa và Gửi duyệt lại hay không do
    /// <see cref="DocumentType.RejectionBehavior"/> quyết định (ADR 0016).
    /// </summary>
    Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken);
}
