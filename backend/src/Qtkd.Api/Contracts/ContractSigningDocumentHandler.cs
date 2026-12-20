using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Cung cấp thông tin và kiểm quyền Hợp đồng cho module Ký điện tử mà không phá vỡ ranh giới module (ADR 0001, ADR 0015).
/// Hợp đồng giữ nguyên kết quả phê duyệt khi ký hoàn tất, ký lỗi hoặc hủy/từ chối ký (ADR 0003, ADR 0013, ADR 0015).
/// </summary>
public sealed class ContractSigningDocumentHandler(AppDbContext db) : ISigningDocumentHandler
{
    public string DocumentType => ApprovalSeed.ContractDocumentType;

    public string DocumentTypeName => "Hợp đồng";

    public string AlreadySignedGuidance =>
        "Muốn thay đổi nội dung Hợp đồng hoặc Phụ lục đã ký, vui lòng tạo Phụ lục hợp đồng.";

    public Task<SigningDocumentInfo?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        ContractSigningDocumentQuery.LoadAsync(db, documentId, isAddendum: false, DocumentType, DocumentTypeName, cancellationToken);

    public bool CanView(SigningDocumentInfo document, ICurrentUser user) =>
        user.HasPermission(Permissions.ContractView)
        && (user.HasPermission(Permissions.ContractViewAll) || document.OwnerId == user.Id);

    public bool CanManageSigning(SigningDocumentInfo document, ICurrentUser user) =>
        document.OwnerId == user.Id && user.HasPermission(Permissions.ContractSubmit);

    public Task LockDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM contracts WHERE id = {documentId} FOR UPDATE",
            cancellationToken);

    public Task OnDirectorDeclinedSigningAsync(
        Guid documentId,
        Guid directorUserId,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken) => Task.CompletedTask;

    public Task OnSigningCompletedAsync(Guid documentId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

/// <summary>
/// Cung cấp thông tin và kiểm quyền Phụ lục hợp đồng cho module Ký điện tử (ADR 0001, ADR 0014, ADR 0015).
/// </summary>
public sealed class AddendumSigningDocumentHandler(AppDbContext db) : ISigningDocumentHandler
{
    public string DocumentType => ApprovalSeed.AddendumDocumentType;

    public string DocumentTypeName => "Phụ lục hợp đồng";

    public string AlreadySignedGuidance =>
        "Muốn thay đổi nội dung Hợp đồng hoặc Phụ lục đã ký, vui lòng tạo Phụ lục hợp đồng.";

    public Task<SigningDocumentInfo?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        ContractSigningDocumentQuery.LoadAsync(db, documentId, isAddendum: true, DocumentType, DocumentTypeName, cancellationToken);

    public bool CanView(SigningDocumentInfo document, ICurrentUser user) =>
        user.HasPermission(Permissions.AmendmentView)
        && (user.HasPermission(Permissions.ContractViewAll) || document.OwnerId == user.Id);

    public bool CanManageSigning(SigningDocumentInfo document, ICurrentUser user) =>
        document.OwnerId == user.Id && user.HasPermission(Permissions.AmendmentSubmit);

    public Task LockDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM contracts WHERE id = {documentId} FOR UPDATE",
            cancellationToken);

    public Task OnDirectorDeclinedSigningAsync(
        Guid documentId,
        Guid directorUserId,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken) => Task.CompletedTask;

    public Task OnSigningCompletedAsync(Guid documentId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

internal static class ContractSigningDocumentQuery
{
    public static async Task<SigningDocumentInfo?> LoadAsync(
        AppDbContext db,
        Guid documentId,
        bool isAddendum,
        string documentType,
        string documentTypeName,
        CancellationToken cancellationToken)
    {
        var row = await (
            from contract in db.Set<Contract>().AsNoTracking()
            join customer in db.Set<Customer>().AsNoTracking() on contract.CustomerId equals customer.Id
            where contract.Id == documentId && contract.IsAddendum == isAddendum
            select new
            {
                contract.Id,
                contract.Code,
                contract.Name,
                contract.Status,
                contract.ContentVersion,
                contract.CreatedBy,
                contract.AssignedAccountantId,
                contract.CustomerId,
                CustomerName = customer.Name,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        // ADR 0013: Hợp đồng/Phụ lục đã duyệt có thể đã chuyển sang Hiệu lực (Active) theo ngày mà không chờ ký điện tử.
        var isApprovedForSigning = row.Status is ContractStatus.Approved or ContractStatus.Active;
        var isRevoked = row.Status is ContractStatus.Cancelled or ContractStatus.Rejected;

        return new SigningDocumentInfo(
            DocumentType: documentType,
            DocumentTypeName: documentTypeName,
            DocumentId: row.Id,
            Code: row.Code,
            Name: row.Name,
            Status: row.Status.ToString(),
            ContentVersion: row.ContentVersion,
            OwnerId: row.CreatedBy,
            AssignedUserId: row.AssignedAccountantId,
            CustomerId: row.CustomerId,
            CustomerName: row.CustomerName,
            IsApprovedForSigning: isApprovedForSigning,
            IsRevoked: isRevoked);
    }
}
