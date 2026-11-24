using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Pricing;

public sealed class PriceListApprovalHandler(AppDbContext db, PriceListOperations operations) : IDocumentApprovalHandler
{
    public string DocumentType => ApprovalSeed.PriceListDocumentType;

    public async Task<bool> CanSubmitAsync(Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken)
    {
        var price = await db.Set<PriceList>().SingleOrDefaultAsync(p => p.Id == documentId, cancellationToken);
        if (price is null || price.CreatedBy != submittedByUserId || price.Status != "Draft") return false;
        var request = await operations.SubmissionInputAsync(price, cancellationToken);
        var excludes = new List<Guid> { price.Id };
        if (price.PreviousVersionId.HasValue) excludes.Add(price.PreviousVersionId.Value);
        return (await operations.ValidateAsync(request, cancellationToken)).Count == 0
            && (await operations.ConflictsAsync(request, excludes, cancellationToken)).Count == 0;
    }

    public async Task OnSubmittedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        // Cùng transaction với Lượt duyệt: khóa danh mục rồi kiểm lại, để Dịch vụ vừa bị ngừng không lọt sang Chờ duyệt.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(300030)", cancellationToken);
        var price = await db.Set<PriceList>().SingleAsync(p => p.Id == documentId, cancellationToken);
        var errors = await operations.ValidateAsync(await operations.SubmissionInputAsync(price, cancellationToken), cancellationToken);
        if (errors.Count > 0)
            throw new ApprovalValidationException("Danh mục đã thay đổi, Bảng giá không còn đủ điều kiện gửi duyệt: "
                + string.Join(" ", errors.Values.SelectMany(v => v)));
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = price.CreatedBy,
            EntityType = "PriceList",
            EntityId = price.Id,
            EntityCode = price.Code,
            Action = "SubmitPriceList",
            StatusBefore = price.Status,
            StatusAfter = "PendingApproval",
        });
        price.Status = "PendingApproval";
        price.Version++;
        price.UpdatedAt = DateTimeOffset.UtcNow;
    }

    // TASK-34 adds validation/activation rules before allowing decisions on PriceList.
    public Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken) => DecisionNotAvailable();
    public Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken) => DecisionNotAvailable();
    public Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken) => DecisionNotAvailable();
    private static Task DecisionNotAvailable() => throw new ApprovalValidationException("Chức năng xử lý Bảng giá được triển khai tại TASK-34; Hồ sơ vẫn Chờ duyệt.");
}
