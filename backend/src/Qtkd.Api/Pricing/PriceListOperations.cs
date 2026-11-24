using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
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

public record PriceListLineDetail(Guid ServiceId, string ServiceCode, string ServiceName, string Unit, string UnitPrice, string? Note);
public record PriceListDetail(Guid Id, string Code, Guid? CustomerId, string? CustomerName, Guid? ContractId,
    string? ContractCode, Guid? ServiceGroupId, string? ServiceGroupName, string Status, int VersionNumber, int Version, string StartDate,
    string? EndDate, string? Note, Guid OwnerId, IReadOnlyList<PriceListLineDetail> Lines,
    IReadOnlyList<ApprovalAttachmentInfo> Attachments, Guid? ApprovalInstanceId);
public record PriceListConflict(Guid Id, string Code, Guid? CustomerId, Guid? ContractId, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo);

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
    public static string Date(DateTimeOffset date) => date.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<Dictionary<string, string[]>> ValidateAsync(CreatePriceListRequest request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.CustomerId is null || !await db.Set<Customer>().AnyAsync(c => c.Id == request.CustomerId && c.Status == CustomerStatus.Active, ct))
            errors["customerId"] = ["PRC-01: Hãy chọn Khách hàng đang hoạt động."];
        if (request.ContractId is { } contractId && !await db.Set<Contract>().AnyAsync(c => c.Id == contractId
            && !c.IsAddendum && c.CustomerId == request.CustomerId && (c.Status == ContractStatus.Approved || c.Status == ContractStatus.Active), ct))
            errors["contractId"] = ["PRC-01: Hợp đồng phải thuộc Khách hàng đã chọn và đã duyệt hoặc có hiệu lực."];
        if (request.ServiceGroupId is { } group && !await db.Set<ServiceGroup>().AnyAsync(g => g.Id == group, ct))
            errors["serviceGroupId"] = ["Nhóm dịch vụ không tồn tại."];
        if (request.StartDate is null) errors["startDate"] = ["PRC-02: Hãy nhập ngày bắt đầu hiệu lực."];
        if (request.EndDate is null) errors["endDate"] = ["PRC-02: Hãy nhập ngày kết thúc hiệu lực."];
        if (request.StartDate > request.EndDate) errors["startDate"] = ["PRC-02: Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."];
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

    public async Task<List<PriceListConflict>> ConflictsAsync(CreatePriceListRequest request, Guid? excludeId, CancellationToken ct)
    {
        var services = request.Lines.Select(l => l.ServiceId).ToArray();
        var from = UtcDate(request.StartDate!.Value);
        var to = UtcDate(request.EndDate!.Value);
        // Cùng Khách hàng và Dịch vụ theo PB-31, kể cả giá gắn Hợp đồng khác. Null cũ là vô hạn.
        return await db.Set<PriceList>().AsNoTracking().Where(p => p.Id != excludeId && p.CustomerId == request.CustomerId
                && (p.Status == "Approved" || p.Status == "Active") && p.EffectiveFrom.UtcDateTime.Date <= to.UtcDateTime.Date
                && (p.EffectiveTo == null || p.EffectiveTo.Value.UtcDateTime.Date >= from.UtcDateTime.Date)
                && db.Set<PriceListLine>().Any(l => l.PriceListId == p.Id && services.Contains(l.ServiceId)))
            .Select(p => new PriceListConflict(p.Id, p.Code, p.CustomerId, p.ContractId, p.EffectiveFrom, p.EffectiveTo)).ToListAsync(ct);
    }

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
                         where price.Id == id
                         select new { Price = price, CustomerName = customer == null ? null : customer.Name, ContractCode = contract == null ? null : contract.Code })
            .SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var p = row.Price;
        var lines = await (from line in db.Set<PriceListLine>().AsNoTracking()
                           join service in db.Set<Service>() on line.ServiceId equals service.Id
                           where line.PriceListId == id
                           orderby service.Code
                           select new PriceListLineDetail(service.Id, service.Code, service.Name, line.Unit, line.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture), line.Note)).ToListAsync(ct);
        var groupName = await db.Set<ServiceGroup>().Where(g => g.Id == p.ServiceGroupId).Select(g => g.Name).SingleOrDefaultAsync(ct);
        var instance = await db.Set<ApprovalInstance>().Where(i => i.DocumentType == ApprovalSeed.PriceListDocumentType && i.DocumentId == id)
            .OrderByDescending(i => i.SubmittedAtUtc).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct);
        return new(p.Id, p.Code, p.CustomerId, row.CustomerName, p.ContractId, row.ContractCode, p.ServiceGroupId, groupName,
            p.Status, p.VersionNumber, p.Version, Date(p.EffectiveFrom), p.EffectiveTo is { } end ? Date(end) : null,
            p.Note, p.CreatedBy, lines, StoredAttachments.FromJson(p.Attachments)
                .Select(a => new ApprovalAttachmentInfo(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt)).ToList(), instance);
    }
}
