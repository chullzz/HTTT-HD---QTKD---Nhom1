using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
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

        // Ràng buộc CTR-02: Tên hợp đồng
        if (string.IsNullOrWhiteSpace(contract.Name) || contract.Name.Length > ContractRules.MaxNameLength)
        {
            return false;
        }

        // Ràng buộc CTR-02: Thời gian hiệu lực
        if (contract.EffectiveDate is null || contract.ExpiryDate is null || contract.EffectiveDate > contract.ExpiryDate)
        {
            return false;
        }

        // Ràng buộc CTR-02: Giá trị hợp đồng
        if (contract.ContractValue is null || contract.ContractValue <= 0)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(contract.Currency) || !ContractRules.Currencies.Contains(contract.Currency))
        {
            return false;
        }

        // Ràng buộc CTR-02: Điều khoản hợp đồng
        if (string.IsNullOrWhiteSpace(contract.PaymentTerms) || string.IsNullOrWhiteSpace(contract.ServiceTerms))
        {
            return false;
        }

        // Ràng buộc CTR-02: Khách hàng phải đang hoạt động
        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == contract.CustomerId, cancellationToken);
        if (customer is null || customer.Status != CustomerStatus.Active)
        {
            return false;
        }

        // Ràng buộc CTR-02: Có ít nhất một tệp đính kèm bắt buộc
        var attachments = StoredAttachments.FromJson(contract.Attachments);
        if (attachments.Count == 0)
        {
            return false;
        }

        return true;
    }

    public async Task OnSubmittedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().FindAsync([documentId], cancellationToken);
        if (contract is not null)
        {
            contract.Status = ContractStatus.PendingApproval;
            contract.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }

    public async Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().FindAsync([documentId], cancellationToken);
        if (contract is not null)
        {
            contract.Status = ContractStatus.Approved;
            contract.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }

    public async Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().FindAsync([documentId], cancellationToken);
        if (contract is not null)
        {
            contract.Status = ContractStatus.RevisionRequested;
            contract.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }

    public async Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().FindAsync([documentId], cancellationToken);
        if (contract is not null)
        {
            contract.Status = ContractStatus.Rejected;
            contract.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }
}
