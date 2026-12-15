using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Xử lý tích hợp giữa module Hợp đồng và module Phê duyệt dùng chung (ADR 0005).
/// Kiểm tra điều kiện gửi duyệt theo quy tắc nghiệp vụ CTR-02 và đồng bộ trạng thái
/// hợp đồng trong cùng transaction với Lượt duyệt.
/// </summary>
public sealed class ContractApprovalHandler(AppDbContext db) : IDocumentApprovalHandler
{
    public string DocumentType => ApprovalSeed.ContractDocumentType;

    /// <summary>
    /// Kiểm tra hợp đồng đã đủ điều kiện gửi duyệt chưa (CTR-02, SUC-03):
    /// - Đúng Người phụ trách gửi duyệt (contract.CreatedBy == submittedByUserId).
    /// - Trạng thái hợp đồng là Nháp (Draft) hoặc Yêu cầu sửa (RevisionRequested).
    /// - Có tên hợp đồng hợp lệ.
    /// - Khách hàng tồn tại và đang hoạt động (không tạm ngưng).
    /// - Thời gian hiệu lực hợp lệ (ngày bắt đầu trước hoặc trùng ngày kết thúc).
    /// - Giá trị hợp đồng lớn hơn 0 và đơn vị tiền tệ hợp lệ.
    /// - Đầy đủ điều khoản thanh toán và điều khoản dịch vụ.
    /// - Có ít nhất một tệp đính kèm theo CTR-02.
    /// </summary>
    public async Task<bool> CanSubmitAsync(Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().SingleOrDefaultAsync(c => c.Id == documentId, cancellationToken);
        if (contract is null)
        {
            return false;
        }

        // Chỉ Người phụ trách mới được gửi duyệt (CONTEXT.md)
        if (contract.CreatedBy != submittedByUserId)
        {
            return false;
        }

        // Chỉ hợp đồng ở trạng thái Nháp hoặc Yêu cầu sửa mới được gửi duyệt
        if (contract.Status != ContractStatus.Draft && contract.Status != ContractStatus.RevisionRequested)
        {
            return false;
        }

        var errors = await ContractSubmissionValidator.ValidateAsync(db, contract, cancellationToken);
        return errors.Count == 0;
    }

    public async Task OnSubmittedAsync(Guid documentId, CancellationToken cancellationToken)
        => await SetStatusAsync(documentId, ContractStatus.PendingApproval, cancellationToken);

    public async Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken)
        => await SetStatusAsync(documentId, ContractStatus.Approved, cancellationToken);

    public async Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken)
        => await SetStatusAsync(documentId, ContractStatus.RevisionRequested, cancellationToken);

    public async Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken)
        => await SetStatusAsync(documentId, ContractStatus.Rejected, cancellationToken);

    private async Task SetStatusAsync(Guid documentId, ContractStatus status, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>()
            .SingleOrDefaultAsync(c => c.Id == documentId, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy Hợp đồng.");

        contract.Status = status;
        contract.UpdatedAt = DateTimeOffset.UtcNow;

        // Đổi trạng thái cũng tăng Version để form sửa đang mở (đọc lúc còn Nháp) không lưu đè được (PB-17).
        contract.Version++;
    }
}
