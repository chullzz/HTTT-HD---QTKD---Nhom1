using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Pricing;

public sealed class CreatePriceListRequest
{
    public Guid? CustomerId { get; set; }
    public Guid? ContractId { get; set; }
    public Guid? ServiceGroupId { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Note { get; set; }
    public List<PriceListLineInput> Lines { get; set; } = [];
    public List<IFormFile> Files { get; set; } = [];
}

public sealed class PriceListLineInput
{
    public Guid ServiceId { get; set; }
    public string? UnitPrice { get; set; }
    public string? Note { get; set; }
}

/// <summary>Sửa Bảng giá chưa duyệt (UC-30). <see cref="Version"/> là phiên bản bản ghi lúc mở form (optimistic locking, A6).</summary>
public sealed class UpdatePriceListRequest
{
    public int Version { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? ContractId { get; set; }
    public Guid? ServiceGroupId { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Note { get; set; }
    public List<PriceListLineInput> Lines { get; set; } = [];
}

public sealed class CreatePriceListVersionRequest
{
    public bool IsRenewal { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Note { get; set; }
    public Guid? AddendumId { get; set; }
    public List<PriceListLineInput> Lines { get; set; } = [];
    public List<IFormFile> Files { get; set; } = [];
}

public record PriceListLineDetail(Guid ServiceId, string ServiceCode, string ServiceName, string Unit, string UnitPrice, string? Note, string? PreviousUnitPrice = null);
public record PriceListDetail(Guid Id, string Code, Guid? CustomerId, string? CustomerName, Guid? ContractId,
    string? ContractCode, Guid? ServiceGroupId, string? ServiceGroupName, string Status, int VersionNumber, int Version, string StartDate,
    string? EndDate, string? Note, Guid OwnerId, IReadOnlyList<PriceListLineDetail> Lines,
    IReadOnlyList<ApprovalAttachmentInfo> Attachments, Guid? ApprovalInstanceId,
    Guid? PreviousVersionId = null, string? PreviousVersionCode = null, int? PreviousVersionNumber = null,
    Guid? AddendumId = null, string? AddendumCode = null,
    string? LastDecisionReason = null, bool UsedByPaymentSheet = false,
    string? ContractStartDate = null, string? ContractEndDate = null,
    bool AllowsResubmitAfterRejection = false);
public record AvailableAddendumDto(Guid Id, string Code, string Name, string? EffectiveDate);
public record PriceListVersionContextDto(PriceListDetail ParentPriceList, int NextVersionNumber, IReadOnlyList<AvailableAddendumDto> AvailableAddenda);
public record PriceListConflict(Guid Id, string Code, Guid? CustomerId, Guid? ContractId, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo);
public record PriceListExpiryAlert(Guid Id, string Code, Guid CustomerId, Guid ContractId, string ContractCode,
    string CustomerName, string EndDate, string ContractEndDate, int DaysRemaining, Guid? PendingVersionId);

public static class PriceListAccess
{
    public static bool IsSales(ICurrentUser user) => user.RoleCode == IdentitySeed.Roles.NhanVienKinhDoanh.Code
        || user.RoleCode == IdentitySeed.Roles.TruongPhongKinhDoanh.Code;
    public static bool CanRead(Guid ownerId, ICurrentUser user) => IsSales(user)
        && (ownerId == user.Id || user.RoleCode == IdentitySeed.Roles.TruongPhongKinhDoanh.Code);
}

public sealed class PriceListOperations(AppDbContext db)
{
    public static decimal? ParsePrice(string? value) => decimal.TryParse(value,
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price) ? price : null;

    public static DateTimeOffset UtcDate(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
    public static string VnDate(string isoDate) =>
        DateOnly.ParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string Date(DateTimeOffset date) => date.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<Dictionary<string, string[]>> ValidateAsync(CreatePriceListRequest request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.CustomerId is null || !await db.Set<Customer>().AnyAsync(c => c.Id == request.CustomerId && c.Status == CustomerStatus.Active, ct))
            errors["customerId"] = ["Hãy chọn Khách hàng đang hoạt động."];
        var contract = await db.Set<Contract>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == request.ContractId, ct);
        if (contract is null || contract.IsAddendum || contract.CustomerId != request.CustomerId
            || contract.Status is not (ContractStatus.Approved or ContractStatus.Active))
            errors["contractId"] = ["Hãy chọn Hợp đồng đã duyệt hoặc có hiệu lực thuộc Khách hàng đã chọn."];
        else if (contract.EffectiveDate is null || contract.ExpiryDate is null)
            errors["contractId"] = ["Hợp đồng chưa có đủ ngày bắt đầu và ngày kết thúc hiệu lực."];
        else
        {
            if (request.StartDate is { } start && start < DateOnly.FromDateTime(contract.EffectiveDate.Value.UtcDateTime))
                errors["startDate"] = ["Ngày bắt đầu Bảng giá phải từ ngày bắt đầu hiệu lực của Hợp đồng."];
            if (request.EndDate is { } end && end > DateOnly.FromDateTime(contract.ExpiryDate.Value.UtcDateTime))
                errors["endDate"] = ["Ngày kết thúc Bảng giá phải trong thời hạn Hợp đồng."];
        }
        if (request.ServiceGroupId is { } group && !await db.Set<ServiceGroup>().AnyAsync(g => g.Id == group, ct))
            errors["serviceGroupId"] = ["Nhóm dịch vụ không tồn tại."];
        if (request.StartDate is null) errors["startDate"] = ["Hãy nhập ngày bắt đầu hiệu lực."];
        if (request.EndDate is null) errors["endDate"] = ["Hãy nhập ngày kết thúc hiệu lực."];
        if (request.StartDate > request.EndDate) errors["startDate"] = ["Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."];
        if (request.Note?.Length > 2000) errors["note"] = ["Ghi chú tối đa 2000 ký tự."];
        if (request.Lines.Count is < 1 or > 200) errors["lines"] = ["Bảng giá phải có từ 1 đến 200 Dòng giá."];
        var ids = request.Lines.Select(l => l.ServiceId).ToArray();
        var services = await db.Set<Service>().Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var seen = new HashSet<Guid>();
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = request.Lines[i];
            if (!services.TryGetValue(line.ServiceId, out var service) || service.Status != "Active")
                errors[$"lines[{i}].serviceId"] = ["Hãy chọn Dịch vụ đang sử dụng."];
            else if (request.ServiceGroupId is { } selectedGroup && service.ServiceGroupId != selectedGroup)
                errors[$"lines[{i}].serviceId"] = ["Dịch vụ không thuộc Nhóm dịch vụ đã chọn."];
            if (!seen.Add(line.ServiceId)) errors[$"lines[{i}].serviceId"] = ["Dịch vụ bị lặp trong Bảng giá."];
            var price = ParsePrice(line.UnitPrice);
            if (price is null or <= 0 or > 9999999999999999.99m || decimal.Round(price.Value, 2) != price)
                errors[$"lines[{i}].unitPrice"] = ["Đơn giá phải lớn hơn 0, tối đa 16 chữ số nguyên và 2 chữ số thập phân."];
            if (line.Note?.Length > 2000) errors[$"lines[{i}].note"] = ["Ghi chú dòng tối đa 2000 ký tự."];
        }
        return errors;
    }

    public async Task<Dictionary<string, string[]>> ValidateVersionAsync(PriceList parent, CreatePriceListVersionRequest request, CancellationToken ct)
    {
        var baseRequest = new CreatePriceListRequest
        {
            CustomerId = parent.CustomerId,
            ContractId = parent.ContractId,
            ServiceGroupId = parent.ServiceGroupId,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Note = request.Note,
            Lines = request.Lines,
        };
        var errors = await ValidateAsync(baseRequest, ct);
        if (request.IsRenewal)
        {
            if (parent.EffectiveTo is not { } expiry || request.StartDate is not { } renewalStart
                || renewalStart.DayNumber != DateOnly.FromDateTime(expiry.UtcDateTime).DayNumber + 1)
                errors["startDate"] = ["Phiên bản gia hạn bắt đầu từ ngày tiếp theo ngày kết thúc Bảng giá cũ."];
            var original = await SubmissionInputAsync(parent, ct);
            if (request.Lines.Count != original.Lines.Count || original.Lines.Any(line =>
                !request.Lines.Any(next => next.ServiceId == line.ServiceId && ParsePrice(next.UnitPrice) == ParsePrice(line.UnitPrice))))
                errors["lines"] = ["Gia hạn giữ nguyên Dịch vụ và đơn giá. Hãy tạo phiên bản mới nếu cần đổi giá."];
        }
        if (request.StartDate is { } start && start <= DateOnly.FromDateTime(parent.EffectiveFrom.UtcDateTime))
            errors["startDate"] = ["Ngày bắt đầu của phiên bản mới phải sau ngày bắt đầu của phiên bản hiện hành."];
        if (request.AddendumId is { } addendumId)
        {
            var addendum = await db.Set<Contract>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == addendumId, ct);
            if (addendum is null || !addendum.IsAddendum
                || (addendum.CustomerId != parent.CustomerId && (parent.ContractId == null || addendum.ParentContractId != parent.ContractId))
                || (addendum.Status != ContractStatus.Approved && addendum.Status != ContractStatus.Active))
            {
                errors["addendumId"] = ["Phụ lục hợp đồng không hợp lệ hoặc chưa được duyệt."];
            }
        }
        return errors;
    }

    public async Task<List<PriceListExpiryAlert>> ExpiryAlertsAsync(ICurrentUser user, DateOnly today, CancellationToken ct)
    {
        var cutoff = UtcDate(today.AddDays(14));
        var dayStart = UtcDate(today);
        var rows = await (from p in db.Set<PriceList>().AsNoTracking()
                          join contract in db.Set<Contract>() on p.ContractId equals contract.Id
                          join customer in db.Set<Customer>() on p.CustomerId equals customer.Id
                          where (p.Status == "Approved" || p.Status == "Active" || p.Status == "Expired")
                              && p.EffectiveTo != null && p.EffectiveTo <= cutoff
                              && contract.ExpiryDate > p.EffectiveTo && contract.ExpiryDate >= dayStart
                              && (contract.Status == ContractStatus.Approved || contract.Status == ContractStatus.Active)
                              && (p.CreatedBy == user.Id || user.RoleCode == RoleCodes.TruongPhongKinhDoanh)
                          orderby p.EffectiveTo, p.Code
                          select new { Price = p, contract.Code, ContractEnd = contract.ExpiryDate!.Value, CustomerName = customer.Name })
            .ToListAsync(ct);
        var alerts = new List<PriceListExpiryAlert>();
        foreach (var row in rows)
        {
            var p = row.Price;
            var end = DateOnly.FromDateTime(p.EffectiveTo!.Value.UtcDateTime);
            var nextDay = UtcDate(end.AddDays(1));
            // Mọi Dịch vụ phải có giá kế tiếp đã duyệt, bắt đầu ngay sau kỳ cũ.
            var uncovered = await db.Set<PriceListLine>().Where(line => line.PriceListId == p.Id)
                .AnyAsync(line => !db.Set<PriceList>().Any(next => next.Id != p.Id && next.ContractId == p.ContractId
                    && (next.Status == "Approved" || next.Status == "Active")
                    && next.EffectiveFrom <= nextDay && next.EffectiveTo >= nextDay
                    && db.Set<PriceListLine>().Any(nextLine => nextLine.PriceListId == next.Id && nextLine.ServiceId == line.ServiceId)), ct);
            if (!uncovered) continue;
            var pending = await db.Set<PriceList>().Where(next => next.PreviousVersionId == p.Id
                    && (next.Status == "Draft" || next.Status == "PendingApproval" || next.Status == "RevisionRequested"))
                .Select(next => (Guid?)next.Id).FirstOrDefaultAsync(ct);
            alerts.Add(new(p.Id, p.Code, p.CustomerId!.Value, p.ContractId!.Value, row.Code, row.CustomerName, Date(p.EffectiveTo.Value),
                Date(row.ContractEnd), end.DayNumber - today.DayNumber, pending));
        }
        return alerts;
    }

    public async Task<List<PriceListConflict>> ConflictsAsync(CreatePriceListRequest request, IEnumerable<Guid>? excludeIds, CancellationToken ct)
    {
        var excludes = excludeIds?.ToList() ?? [];
        var services = request.Lines.Select(l => l.ServiceId).ToArray();
        var from = UtcDate(request.StartDate!.Value);
        var to = UtcDate(request.EndDate!.Value);
        // Cùng Khách hàng và Dịch vụ theo PB-31, kể cả giá gắn Hợp đồng khác. Null cũ là vô hạn.
        return await db.Set<PriceList>().AsNoTracking().Where(p => !excludes.Contains(p.Id) && p.CustomerId == request.CustomerId
                && (p.Status == "Approved" || p.Status == "Active") && p.EffectiveFrom.UtcDateTime.Date <= to.UtcDateTime.Date
                && (p.EffectiveTo == null || p.EffectiveTo.Value.UtcDateTime.Date >= from.UtcDateTime.Date)
                && db.Set<PriceListLine>().Any(l => l.PriceListId == p.Id && services.Contains(l.ServiceId)))
            .Select(p => new PriceListConflict(p.Id, p.Code, p.CustomerId, p.ContractId, p.EffectiveFrom, p.EffectiveTo)).ToListAsync(ct);
    }

    public Task<List<PriceListConflict>> ConflictsAsync(CreatePriceListRequest request, Guid excludeId, CancellationToken ct)
        => ConflictsAsync(request, [excludeId], ct);

    public async Task<CreatePriceListRequest> SubmissionInputAsync(PriceList priceList, CancellationToken ct)
    {
        // Cùng thứ tự theo mã dịch vụ với DetailAsync để lines[i] trong lỗi khớp dòng trên màn hình.
        var rows = await (from l in db.Set<PriceListLine>().AsNoTracking()
                          join s in db.Set<Service>() on l.ServiceId equals s.Id
                          where l.PriceListId == priceList.Id
                          orderby s.Code
                          select new { l.ServiceId, l.UnitPrice, l.Note }).ToListAsync(ct);
        return new()
        {
            CustomerId = priceList.CustomerId,
            ContractId = priceList.ContractId,
            ServiceGroupId = priceList.ServiceGroupId,
            StartDate = DateOnly.FromDateTime(priceList.EffectiveFrom.UtcDateTime),
            EndDate = priceList.EffectiveTo is { } end ? DateOnly.FromDateTime(end.UtcDateTime) : null,
            Note = priceList.Note,
            Lines = rows.Select(r => new PriceListLineInput { ServiceId = r.ServiceId, UnitPrice = r.UnitPrice.ToString(CultureInfo.InvariantCulture), Note = r.Note }).ToList(),
        };
    }

    public async Task<PriceListDetail?> DetailAsync(Guid id, CancellationToken ct)
    {
        var row = await (from price in db.Set<PriceList>().AsNoTracking()
                         join customer in db.Set<Customer>() on price.CustomerId equals customer.Id into customers
                         from customer in customers.DefaultIfEmpty()
                         join contract in db.Set<Contract>() on price.ContractId equals contract.Id into contracts
                         from contract in contracts.DefaultIfEmpty()
                         join prev in db.Set<PriceList>() on price.PreviousVersionId equals prev.Id into prevs
                         from prev in prevs.DefaultIfEmpty()
                         join addendum in db.Set<Contract>() on price.AddendumId equals addendum.Id into addenda
                         from addendum in addenda.DefaultIfEmpty()
                         where price.Id == id
                         select new
                         {
                             Price = price,
                             CustomerName = customer == null ? null : customer.Name,
                             ContractCode = contract == null ? null : contract.Code,
                             ContractStart = contract == null ? null : contract.EffectiveDate,
                             ContractEnd = contract == null ? null : contract.ExpiryDate,
                             PreviousVersionCode = prev == null ? null : prev.Code,
                             PreviousVersionNumber = prev == null ? (int?)null : prev.VersionNumber,
                             AddendumCode = addendum == null ? null : addendum.Code,
                         })
            .SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var p = row.Price;
        Dictionary<Guid, decimal>? prevPrices = null;
        if (p.PreviousVersionId is { } prevId)
        {
            prevPrices = await db.Set<PriceListLine>().AsNoTracking()
                .Where(l => l.PriceListId == prevId)
                .ToDictionaryAsync(l => l.ServiceId, l => l.UnitPrice, ct);
        }
        var rawLines = await (from line in db.Set<PriceListLine>().AsNoTracking()
                              join service in db.Set<Service>() on line.ServiceId equals service.Id
                              where line.PriceListId == id
                              orderby service.Code
                              select new
                              {
                                  line.ServiceId,
                                  service.Code,
                                  service.Name,
                                  line.Unit,
                                  line.UnitPrice,
                                  line.Note,
                              }).ToListAsync(ct);
        var lines = rawLines.Select(line =>
        {
            string? prevPriceStr = null;
            if (prevPrices is not null && prevPrices.TryGetValue(line.ServiceId, out var pp))
                prevPriceStr = pp.ToString("0.00", CultureInfo.InvariantCulture);
            return new PriceListLineDetail(
                line.ServiceId,
                line.Code,
                line.Name,
                line.Unit,
                line.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture),
                line.Note,
                prevPriceStr);
        }).ToList();
        var groupName = await db.Set<ServiceGroup>().Where(g => g.Id == p.ServiceGroupId).Select(g => g.Name).SingleOrDefaultAsync(ct);
        var instance = await db.Set<ApprovalInstance>().Where(i => i.DocumentType == ApprovalSeed.PriceListDocumentType && i.DocumentId == id)
            .OrderByDescending(i => i.SubmittedAtUtc).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct);
        // UC-30 bước 3: Bảng giá bị Từ chối hoặc trả về thì kèm lý do của người duyệt ở Lượt duyệt gần nhất.
        var lastDecisionReason = p.Status is "Rejected" or "RevisionRequested" && instance is { } instanceId
            ? await db.Set<ApprovalInstanceStep>().Where(s => s.ApprovalInstanceId == instanceId
                    && (s.Action == ApprovalAction.Reject || s.Action == ApprovalAction.RequestRevision))
                .Select(s => s.Reason).FirstOrDefaultAsync(ct)
            : null;
        // UC-30 bước 2, PRC-05, ADR 0018: báo trước khi mở form sửa (kiểm theo từng Dòng thanh toán).
        var usedByPaymentSheet = await db.Set<PaymentSheetLine>().AnyAsync(l => l.PriceListId == id, ct);
        var allowsResubmitAfterRejection = await db.Set<DocumentType>()
            .AnyAsync(t => t.Id == p.DocumentTypeId && t.RejectionBehavior == RejectionBehavior.AllowResubmit, ct);
        return new(p.Id, p.Code, p.CustomerId, row.CustomerName, p.ContractId, row.ContractCode, p.ServiceGroupId, groupName,
            p.Status, p.VersionNumber, p.Version, Date(p.EffectiveFrom), p.EffectiveTo is { } end ? Date(end) : null,
            p.Note, p.CreatedBy, lines, StoredAttachments.FromJson(p.Attachments)
                .Select(a => new ApprovalAttachmentInfo(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt)).ToList(), instance,
            p.PreviousVersionId, row.PreviousVersionCode, row.PreviousVersionNumber, p.AddendumId, row.AddendumCode,
            lastDecisionReason, usedByPaymentSheet,
            row.ContractStart is { } contractStart ? Date(contractStart) : null,
            row.ContractEnd is { } contractEnd ? Date(contractEnd) : null,
            allowsResubmitAfterRejection);
    }

    /// <param name="actorUserId">Người kích hoạt; null khi tác vụ hệ thống chạy (ADR 0013).</param>
    public async Task<bool> ActivateVersionAsync(Guid id, DateTimeOffset asOf, CancellationToken ct, Guid? actorUserId = null)
    {
        var p = await db.Set<PriceList>().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return false;
        if (p.Status == "Approved" && p.EffectiveFrom <= asOf)
        {
            p.Status = "Active";
            p.Version++;
            p.UpdatedAt = asOf;
            db.Add(new Qtkd.Api.System.SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = actorUserId,
                EntityType = "PriceList",
                EntityId = p.Id,
                EntityCode = p.Code,
                Action = "ActivatePriceList",
                StatusBefore = "Approved",
                StatusAfter = "Active",
                Note = $"Kích hoạt bảng giá {p.Code} v{p.VersionNumber}",
                CreatedAt = asOf,
            });

            if (p.PreviousVersionId is { } prevId)
            {
                var prev = await db.Set<PriceList>().SingleOrDefaultAsync(x => x.Id == prevId, ct);
                if (prev is not null && (prev.Status == "Active" || prev.Status == "Approved" || prev.Status == "Expired"))
                {
                    var oldStatus = prev.Status;
                    prev.Status = "Superseded";
                    prev.Version++;
                    prev.UpdatedAt = asOf;
                    db.Add(new Qtkd.Api.System.SystemAuditLog
                    {
                        Id = Guid.NewGuid(),
                        UserId = actorUserId,
                        EntityType = "PriceList",
                        EntityId = prev.Id,
                        EntityCode = prev.Code,
                        Action = "SupersedePriceList",
                        StatusBefore = oldStatus,
                        StatusAfter = "Superseded",
                        Note = $"Bảng giá {prev.Code} v{prev.VersionNumber} bị thay thế bởi {p.Code} v{p.VersionNumber}",
                        CreatedAt = asOf,
                    });
                }
            }
            await db.SaveChangesAsync(ct);
            return true;
        }
        return false;
    }

    /// <summary>Đang áp dụng (hoặc Đã duyệt chưa kịp kích hoạt) → Hết hiệu lực khi qua ngày kết thúc; ngày kết thúc vẫn áp dụng (ADR 0013).</summary>
    public async Task<int> ExpireDuePriceListsAsync(DateTimeOffset asOf, CancellationToken ct)
    {
        var lastValidDay = asOf.AddDays(-1);
        var due = await db.Set<PriceList>()
            .Where(p => (p.Status == "Active" || p.Status == "Approved") && p.EffectiveTo <= lastValidDay)
            .ToListAsync(ct);
        var count = 0;
        foreach (var p in due)
        {
            var log = new Qtkd.Api.System.SystemAuditLog
            {
                Id = Guid.NewGuid(),
                EntityType = "PriceList",
                EntityId = p.Id,
                EntityCode = p.Code,
                Action = "ExpirePriceList",
                StatusBefore = p.Status,
                StatusAfter = "Expired",
                CreatedAt = asOf,
            };
            db.Add(log);
            p.Status = "Expired";
            p.Version++;
            p.UpdatedAt = asOf;
            // Lưu từng Bảng giá: bản ghi vừa bị sửa đồng thời được bỏ qua, lần chạy sau xử lý lại.
            try { await db.SaveChangesAsync(ct); count++; }
            catch (DbUpdateConcurrencyException)
            {
                db.Entry(p).State = EntityState.Detached;
                db.Entry(log).State = EntityState.Detached;
            }
        }
        return count;
    }

    public async Task<int> ActivateDuePriceListsAsync(DateTimeOffset asOf, CancellationToken ct, Guid? actorUserId = null)
    {
        var dueIds = await db.Set<PriceList>()
            .Where(p => p.Status == "Approved" && p.EffectiveFrom <= asOf)
            .OrderBy(p => p.EffectiveFrom)
            .Select(p => p.Id)
            .ToListAsync(ct);
        var count = 0;
        foreach (var id in dueIds)
        {
            if (await ActivateVersionAsync(id, asOf, ct, actorUserId)) count++;
        }
        return count;
    }
}
