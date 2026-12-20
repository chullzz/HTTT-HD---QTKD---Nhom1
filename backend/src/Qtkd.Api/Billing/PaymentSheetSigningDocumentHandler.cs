using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

/// <summary>
/// Cung cấp thông tin, kiểm quyền và chuyển trạng thái Bảng thanh toán cho module Ký điện tử (ADR 0001, ADR 0015):
/// - Khi Ban Giám đốc từ chối ký vì nội dung chưa đúng (UC-17 A3): chuyển Bảng thanh toán về <c>RevisionRequested</c> (Yêu cầu sửa),
///   giữ nguyên lịch sử Lượt duyệt để Kế toán chỉnh sửa (UC-39) và gửi duyệt lại (UC-03).
/// - Khi Lượt ký cuối hoàn tất qua callback (UC-17 bước 8): chuyển Bảng thanh toán sang <c>SigningComplete</c> (Ký hoàn tất).
/// </summary>
public sealed class PaymentSheetSigningDocumentHandler(AppDbContext db) : ISigningDocumentHandler
{
    public const string DocumentTypeCode = "PaymentSheet";
    public const string ApprovedStatus = "Approved";
    public const string SigningStatus = "Signing";
    public const string RevisionRequestedStatus = "RevisionRequested";
    public const string SigningCompleteStatus = "SigningComplete";

    public string DocumentType => DocumentTypeCode;

    public string DocumentTypeName => "Bảng thanh toán";

    public string AlreadySignedGuidance =>
        "Muốn điều chỉnh Bảng thanh toán đã ký, vui lòng lập Hồ sơ điều chỉnh.";

    public SigningBlockReason? GetResendBlockReason(SigningDocumentInfo document) =>
        string.Equals(document.Status, RevisionRequestedStatus, StringComparison.Ordinal)
            ? new SigningBlockReason(
                "esign.resend.payment_sheet_revision_requested",
                "Bảng thanh toán đang ở trạng thái Yêu cầu sửa. Nhân viên Kế toán cần chỉnh sửa và gửi phê duyệt lại trước khi gửi ký điện tử.")
            : null;

    public async Task<SigningDocumentInfo?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var row = await (
            from sheet in db.Set<PaymentSheet>().AsNoTracking()
            join customer in db.Set<Customer>().AsNoTracking() on sheet.CustomerId equals customer.Id
            where sheet.Id == documentId
            select new
            {
                sheet.Id,
                sheet.Code,
                sheet.Status,
                sheet.Version,
                sheet.CreatedBy,
                sheet.AssignedTo,
                sheet.CustomerId,
                CustomerName = customer.Name,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var isApprovedForSigning = row.Status is ApprovedStatus or SigningStatus;
        var isRevoked = row.Status is "Rejected" or "Cancelled";

        return new SigningDocumentInfo(
            DocumentType: DocumentType,
            DocumentTypeName: DocumentTypeName,
            DocumentId: row.Id,
            Code: row.Code,
            Name: $"Bảng thanh toán {row.Code}",
            Status: row.Status,
            ContentVersion: row.Version,
            OwnerId: row.CreatedBy,
            AssignedUserId: row.AssignedTo,
            CustomerId: row.CustomerId,
            CustomerName: row.CustomerName,
            IsApprovedForSigning: isApprovedForSigning,
            IsRevoked: isRevoked);
    }

    public bool CanView(SigningDocumentInfo document, ICurrentUser user) =>
        user.HasPermission(Permissions.SettlementView)
        && (document.OwnerId == user.Id
            || document.AssignedUserId == user.Id
            || user.HasPermission(Permissions.SettlementLock)
            || user.HasPermission(Permissions.ApprovalApprove)
            || user.HasPermission(Permissions.ApprovalView));

    public bool CanManageSigning(SigningDocumentInfo document, ICurrentUser user) =>
        (document.OwnerId == user.Id || document.AssignedUserId == user.Id)
        && user.HasPermission(Permissions.SettlementCreate);

    public Task LockDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM payment_sheets WHERE id = {documentId} FOR UPDATE",
            cancellationToken);

    public async Task OnDirectorDeclinedSigningAsync(
        Guid documentId,
        Guid directorUserId,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await LockDocumentAsync(documentId, cancellationToken);
        var sheet = await db.Set<PaymentSheet>()
            .SingleOrDefaultAsync(item => item.Id == documentId, cancellationToken);
        if (sheet is null || sheet.Status == RevisionRequestedStatus)
        {
            return;
        }

        var previousStatus = sheet.Status;
        sheet.Status = RevisionRequestedStatus;
        sheet.EditReason = reason;
        sheet.Version++;
        sheet.UpdatedAt = now;

        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = directorUserId,
            Action = "ReturnPaymentSheetOnSigningDecline",
            EntityType = nameof(PaymentSheet),
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            StatusBefore = previousStatus,
            StatusAfter = RevisionRequestedStatus,
            Note = reason,
            CreatedAt = now,
        });
    }

    public async Task OnSigningCompletedAsync(Guid documentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await LockDocumentAsync(documentId, cancellationToken);
        var sheet = await db.Set<PaymentSheet>()
            .SingleOrDefaultAsync(item => item.Id == documentId, cancellationToken);
        if (sheet is null || sheet.Status is not (ApprovedStatus or SigningStatus))
        {
            return;
        }

        var previousStatus = sheet.Status;
        sheet.Status = SigningCompleteStatus;
        sheet.Version++;
        sheet.UpdatedAt = now;

        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            Action = "CompletePaymentSheetElectronicSigning",
            EntityType = nameof(PaymentSheet),
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            StatusBefore = previousStatus,
            StatusAfter = SigningCompleteStatus,
            CreatedAt = now,
        });
    }
}
