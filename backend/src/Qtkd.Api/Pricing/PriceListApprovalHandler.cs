using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Pricing;

public sealed class PriceListApprovalHandler(AppDbContext db, PriceListOperations operations) : IDocumentApprovalHandler
{
    public string DocumentType => ApprovalSeed.PriceListDocumentType;

    // PRC-06, ADR 0009: Bảng giá bị Từ chối được sửa (về Nháp) và gửi lại; Hợp đồng vẫn theo ADR 0004.
    public bool AllowsResubmitAfterRejection => true;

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

    // Duyệt chỉ đặt Approved; PriceListActivationJob chuyển sang Active khi tới ngày bắt đầu.
    public async Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        // PRC-03: khóa chung với tạo Bảng giá để hai lần duyệt chồng kỳ không cùng lọt qua bước kiểm tra.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(310031)", cancellationToken);
        var price = await FindAsync(documentId, cancellationToken);
        var input = await operations.SubmissionInputAsync(price, cancellationToken);
        var errors = await operations.ValidateAsync(input, cancellationToken);
        if (errors.Count > 0)
            throw new ApprovalConflictException("Bảng giá không còn hợp lệ. Hãy yêu cầu chỉnh sửa: "
                + string.Join(" ", errors.Values.SelectMany(messages => messages)));
        var excludes = new List<Guid> { price.Id };
        if (price.PreviousVersionId.HasValue) excludes.Add(price.PreviousVersionId.Value);
        var conflicts = await operations.ConflictsAsync(input, excludes, cancellationToken);
        if (conflicts.Count > 0)
            throw new ApprovalConflictException($"Trùng thời gian hiệu lực với bảng giá {string.Join(", ", conflicts.Select(c => c.Code))} vừa được duyệt. "
                + "Hãy chọn Yêu cầu sửa để Nhân viên kinh doanh cập nhật lại ngày hiệu lực.");
        SetStatus(price, "Approved");
    }

    public async Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken)
        => SetStatus(await FindAsync(documentId, cancellationToken), "RevisionRequested");

    // Không chạm bản trước (PreviousVersionId): bảng giá đang áp dụng giữ nguyên.
    public async Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken)
        => SetStatus(await FindAsync(documentId, cancellationToken), "Rejected");

    private async Task<PriceList> FindAsync(Guid documentId, CancellationToken cancellationToken)
        => await db.Set<PriceList>().SingleOrDefaultAsync(p => p.Id == documentId, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy Bảng giá.");

    private static void SetStatus(PriceList price, string status)
    {
        price.Status = status;
        price.Version++;
        price.UpdatedAt = DateTimeOffset.UtcNow;
    }
}
