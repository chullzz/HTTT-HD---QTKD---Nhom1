using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Pricing;

[ApiController]
[Route("api/v1/pricelists")]
public sealed class PriceListsController(AppDbContext db, ICurrentUser user, PriceListOperations operations,
    IApprovalService approvals, IAttachmentStorage storage) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        var rows = db.Set<PriceList>().AsNoTracking();
        if (user.RoleCode != Identity.IdentitySeed.Roles.TruongPhongKinhDoanh.Code) rows = rows.Where(p => p.CreatedBy == user.Id);
        return Ok(await (from p in rows
                         join c in db.Set<Customer>() on p.CustomerId equals c.Id into customers
                         from c in customers.DefaultIfEmpty()
                         orderby p.CreatedAt descending, p.Id
                         select new { p.Id, p.Code, CustomerName = c == null ? null : c.Name, p.Status, p.VersionNumber, p.EffectiveFrom, p.EffectiveTo }).ToListAsync(ct));
    }

    [HttpGet("lookups")]
    public async Task<IActionResult> Lookups(CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        var customerIds = db.Set<Customer>().Where(c => c.Status == CustomerStatus.Active).Select(c => c.Id);
        var contracts = db.Set<Contract>().Where(c => !c.IsAddendum && customerIds.Contains(c.CustomerId)
            && (c.Status == ContractStatus.Approved || c.Status == ContractStatus.Active));
        if (user.RoleCode != Identity.IdentitySeed.Roles.TruongPhongKinhDoanh.Code) contracts = contracts.Where(c => c.CreatedBy == user.Id);
        var workflow = await db.Set<WorkflowDefinition>().AsNoTracking().Where(w => w.DocumentType == ApprovalSeed.PriceListDocumentType && w.IsActive)
            .Select(w => new { w.Name, Steps = w.Steps.OrderBy(s => s.OrderNo).Select(s => s.Name).ToArray() }).SingleOrDefaultAsync(ct);
        return Ok(new
        {
            Customers = await db.Set<Customer>().Where(c => c.Status == CustomerStatus.Active).OrderBy(c => c.Name).Select(c => new { c.Id, c.Code, c.Name }).ToListAsync(ct),
            Contracts = await contracts.OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.CustomerId, c.EffectiveDate, c.ExpiryDate }).ToListAsync(ct),
            Groups = await db.Set<ServiceGroup>().OrderBy(g => g.Name).Select(g => new { g.Id, g.Name }).ToListAsync(ct),
            Services = await (from s in db.Set<Service>()
                              join u in db.Set<UnitOfMeasure>() on s.UnitOfMeasureId equals u.Id
                              where s.Status == "Active"
                              orderby s.Code
                              select new { s.Id, s.Code, s.Name, s.ServiceGroupId, Unit = u.Name }).ToListAsync(ct),
            Workflow = workflow,
        });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var p = await operations.DetailAsync(id, ct);
        return p is null || !PriceListAccess.CanRead(p.OwnerId, user) ? NotFound() : Ok(p);
    }

    [HttpGet("expiry-alerts")]
    [RequirePermission(Permissions.PriceListView)]
    public async Task<IActionResult> ExpiryAlerts(CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        return Ok(await operations.ExpiryAlertsAsync(user, today, ct));
    }

    [HttpPost]
    [RequestSizeLimit(105906176)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105906176, ValueCountLimit = 1500)]
    public async Task<IActionResult> Create([FromForm] CreatePriceListRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        if (!Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
            return BadRequest(new { title = "Idempotency-Key phải là UUID, giữ nguyên khóa khi thử lưu lại." });
        var files = request.Files;
        if (files.Count > AttachmentRules.MaxFilesPerUpload || files.Any(f => f.Length == 0 || f.Length > AttachmentRules.MaxFileSizeBytes
            || !AttachmentRules.AllowedExtensions.Contains(Path.GetExtension(AttachmentRules.SafeFileName(f.FileName)).ToLowerInvariant())))
            return BadRequest(new { errors = new { files = new[] { "Tối đa 10 tệp, mỗi tệp 1 byte đến 10 MB, đúng định dạng cho phép." } } });
        var fileHashes = new List<object>();
        foreach (var file in files)
        {
            await using var input = file.OpenReadStream();
            fileHashes.Add(new { Name = AttachmentRules.SafeFileName(file.FileName), file.ContentType, Hash = Convert.ToHexString(await SHA256.HashDataAsync(input, ct)) });
        }
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            request.CustomerId,
            request.ContractId,
            request.ServiceGroupId,
            request.StartDate,
            request.EndDate,
            request.Note,
            request.Lines,
            Files = fileHashes,
        }))));
        var now = DateTimeOffset.UtcNow;
        var saved = new List<StoredAttachment>();
        var committed = false;
        try
        {
            // Ghi tệp trước khi lấy khóa danh mục để upload lớn không chặn thao tác sửa danh mục dịch vụ.
            foreach (var file in files)
            {
                var fileId = Guid.NewGuid();
                var stored = await storage.SaveAsync(fileId, file, ct);
                saved.Add(new(fileId, AttachmentRules.SafeFileName(file.FileName), file.ContentType, stored.SizeBytes,
                    stored.ChecksumSha256, stored.StoragePath, user.Id, now));
            }
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // Coordinate with catalog edits before checking service usage and taking unit snapshots.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(300030)", ct);
            // Serialize creation/code allocation across API processes; retries observe the committed request.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(310031)", ct);
            var existing = await db.Set<PriceList>().AsNoTracking().SingleOrDefaultAsync(p => p.CreatedBy == user.Id && p.CreateKey == key, ct);
            if (existing is not null)
                return existing.CreateRequestHash == hash ? Ok(await operations.DetailAsync(existing.Id, ct))
                    : Conflict(new { title = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới." });
            var errors = await operations.ValidateAsync(request, ct);
            if (await IsContractOutsideScopeAsync(request.ContractId, ct))
                errors["contractId"] = [ContractOutsideScopeMessage];
            if (errors.Count > 0) return ValidationProblem(new ValidationProblemDetails(errors));
            var conflicts = await operations.ConflictsAsync(request, null, ct);
            if (conflicts.Count > 0) return Conflict(new { title = "Trùng thời gian hiệu lực với bảng giá đã duyệt.", conflicts });
            var prefix = $"BG-{now.Year}-";
            var codes = await db.Set<PriceList>().Where(p => p.Code.StartsWith(prefix)).Select(p => p.Code).ToListAsync(ct);
            var next = codes.Select(c => int.TryParse(c[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty().Max() + 1;
            var p = new PriceList
            {
                Id = Guid.NewGuid(),
                Code = prefix + next.ToString("D4"),
                CustomerId = request.CustomerId,
                ContractId = request.ContractId,
                ServiceGroupId = request.ServiceGroupId,
                EffectiveFrom = PriceListOperations.UtcDate(request.StartDate!.Value),
                EffectiveTo = PriceListOperations.UtcDate(request.EndDate!.Value),
                DocumentTypeId = DocumentTypeSeed.PriceList.Id,
                Note = request.Note?.Trim(),
                CreatedBy = user.Id,
                CreatedAt = now,
                CreateKey = key,
                CreateRequestHash = hash,
            };
            p.Attachments = StoredAttachments.ToJson(saved);
            db.Add(p);
            foreach (var line in request.Lines)
            {
                var unit = await (from service in db.Set<Service>()
                                  join u in db.Set<UnitOfMeasure>() on service.UnitOfMeasureId equals u.Id
                                  where service.Id == line.ServiceId
                                  select u.Name).SingleAsync(ct);
                db.Add(new PriceListLine { Id = Guid.NewGuid(), PriceListId = p.Id, ServiceId = line.ServiceId, Unit = unit, UnitPrice = PriceListOperations.ParsePrice(line.UnitPrice)!.Value, Note = line.Note?.Trim() });
            }
            db.Add(new SystemAuditLog { Id = Guid.NewGuid(), UserId = user.Id, EntityType = "PriceList", EntityId = p.Id, EntityCode = p.Code, Action = "CreatePriceList", StatusAfter = "Draft" });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            committed = true;
            return CreatedAtAction(nameof(Get), new { id = p.Id }, await operations.DetailAsync(p.Id, ct));
        }
        finally
        {
            // Mọi lối thoát chưa commit (lỗi, validate thất bại, replay) đều dọn tệp đã ghi.
            if (!committed) foreach (var file in saved) storage.Delete(file.StoragePath);
        }
    }

    // UC-30: Người phụ trách sửa Bảng giá Nháp, Yêu cầu sửa hoặc Từ chối chưa dùng để lập Bảng thanh toán (PRC-05);
    // lưu xong Bảng giá về Nháp để gửi duyệt lại (PRC-06, ADR 0009).
    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.PriceListUpdate)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdatePriceListRequest request, CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        var p = await db.Set<PriceList>().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (p is null || !PriceListAccess.CanRead(p.CreatedBy, user)) return NotFound();
        if (p.CreatedBy != user.Id) return Forbid();
        switch (p.Status)
        {
            case "PendingApproval":
                return StatusCode(StatusCodes.Status403Forbidden, new { title = "Bảng giá đang trong quy trình phê duyệt, không được sửa." });
            case "Approved" or "Active":
                return BadRequest(new { title = "Bảng giá đã duyệt không được sửa trực tiếp. Hãy tạo phiên bản mới." });
            case not ("Draft" or "RevisionRequested" or "Rejected"):
                return BadRequest(new { title = "Bảng giá đã kết thúc vòng đời, chỉ được xem." });
        }
        if (await db.Set<PaymentSheet>().AnyAsync(s => s.PriceListId == id, ct))
            return BadRequest(new { title = "Bảng giá đã được dùng để lập Bảng thanh toán nên không sửa được. Hãy tạo phiên bản mới." });
        if (request.Version != p.Version) return Conflict(new { title = StaleMessage });

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Cùng khóa danh mục với tạo Bảng giá: kiểm tra Dịch vụ và chụp Đơn vị tính không lệch với thao tác sửa danh mục.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(300030)", ct);
        var input = new CreatePriceListRequest
        {
            CustomerId = request.CustomerId,
            ContractId = request.ContractId,
            ServiceGroupId = request.ServiceGroupId,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Note = request.Note,
            Lines = request.Lines,
        };
        Dictionary<string, string[]> errors;
        if (p.PreviousVersionId is { } parentId)
        {
            // Phiên bản mới giữ phạm vi và phụ lục kế thừa từ bản trước (UC-31); chỉ sửa ngày, ghi chú và Dòng giá.
            var parent = await db.Set<PriceList>().AsNoTracking().SingleAsync(x => x.Id == parentId, ct);
            // UC-31, ADR 0012: phiên bản kế tiếp lấy nguồn đã duyệt, đang áp dụng hoặc hết hiệu lực.
            if (parent.Status is not ("Approved" or "Active" or "Expired"))
                return Conflict(new { title = "Bảng giá gốc không còn ở trạng thái cho phép tạo phiên bản kế tiếp." });
            if (await db.Set<PriceList>().AnyAsync(c => c.PreviousVersionId == parentId && c.Id != id && ExistingVersionStatuses.Contains(c.Status), ct))
                return Conflict(new { title = "Bảng giá gốc đã có phiên bản mới khác đang xử lý." });
            (input.CustomerId, input.ContractId, input.ServiceGroupId) = (parent.CustomerId, parent.ContractId, parent.ServiceGroupId);
            errors = await operations.ValidateVersionAsync(parent, new CreatePriceListVersionRequest
            {
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                Note = request.Note,
                AddendumId = p.AddendumId,
                Lines = request.Lines,
            }, ct);
        }
        else
        {
            errors = await operations.ValidateAsync(input, ct);
            if (await IsContractOutsideScopeAsync(input.ContractId, ct))
                errors["contractId"] = [ContractOutsideScopeMessage];
        }
        if (errors.Count > 0) return ValidationProblem(new ValidationProblemDetails(errors));
        var excludes = new List<Guid> { id };
        if (p.PreviousVersionId.HasValue) excludes.Add(p.PreviousVersionId.Value);
        var conflicts = await operations.ConflictsAsync(input, excludes, ct);
        if (conflicts.Count > 0) return Conflict(new { title = "Trùng thời gian hiệu lực với bảng giá đã duyệt.", conflicts });

        var before = await operations.SubmissionInputAsync(p, ct);
        input.Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        db.RemoveRange(await db.Set<PriceListLine>().Where(l => l.PriceListId == id).ToListAsync(ct));
        var serviceIds = input.Lines.Select(l => l.ServiceId).ToArray();
        var units = await (from service in db.Set<Service>()
                           join u in db.Set<UnitOfMeasure>() on service.UnitOfMeasureId equals u.Id
                           where serviceIds.Contains(service.Id)
                           select new { service.Id, u.Name }).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        foreach (var line in input.Lines)
            db.Add(new PriceListLine { Id = Guid.NewGuid(), PriceListId = id, ServiceId = line.ServiceId, Unit = units[line.ServiceId], UnitPrice = PriceListOperations.ParsePrice(line.UnitPrice)!.Value, Note = line.Note?.Trim() });
        var statusBefore = p.Status;
        p.CustomerId = input.CustomerId;
        p.ContractId = input.ContractId;
        p.ServiceGroupId = input.ServiceGroupId;
        p.EffectiveFrom = PriceListOperations.UtcDate(input.StartDate!.Value);
        p.EffectiveTo = PriceListOperations.UtcDate(input.EndDate!.Value);
        p.Note = input.Note;
        p.Status = "Draft";
        p.Version++;
        p.UpdatedAt = DateTimeOffset.UtcNow;
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            EntityType = "PriceList",
            EntityId = p.Id,
            EntityCode = p.Code,
            Action = "UpdatePriceList",
            StatusBefore = statusBefore,
            StatusAfter = "Draft",
            ChangesJson = JsonSerializer.Serialize(new { before = AuditContent(before), after = AuditContent(input) }),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { title = StaleMessage }); }
        await transaction.CommitAsync(ct);
        return Ok(await operations.DetailAsync(id, ct));
    }

    [HttpGet("{id:guid}/new-version-context")]
    public async Task<IActionResult> NewVersionContext(Guid id, CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        var p = await db.Set<PriceList>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (p is null || !PriceListAccess.CanRead(p.CreatedBy, user)) return NotFound();
        if (p.Status is not ("Approved" or "Active" or "Expired"))
            return BadRequest(new { title = "Bảng giá chưa được duyệt, vui lòng chỉnh sửa trực tiếp." });
        var draftChild = await db.Set<PriceList>().AsNoTracking()
            .FirstOrDefaultAsync(c => c.PreviousVersionId == id && ExistingVersionStatuses.Contains(c.Status), ct);
        if (draftChild is not null)
            return Conflict(new { title = "Đã tồn tại phiên bản mới đang chờ xử lý.", draftChildId = draftChild.Id });

        var parentDetail = await operations.DetailAsync(id, ct);
        var addenda = await db.Set<Contract>().AsNoTracking()
            .Where(c => c.IsAddendum && (c.CustomerId == p.CustomerId || (p.ContractId != null && c.ParentContractId == p.ContractId))
                && (c.Status == ContractStatus.Approved || c.Status == ContractStatus.Active))
            .OrderBy(c => c.Code)
            .Select(c => new AvailableAddendumDto(c.Id, c.Code, c.Name, c.EffectiveDate != null ? PriceListOperations.Date(c.EffectiveDate.Value) : null))
            .ToListAsync(ct);

        return Ok(new PriceListVersionContextDto(parentDetail!, p.VersionNumber + 1, addenda));
    }

    [HttpPost("{id:guid}/versions")]
    [RequirePermission(Permissions.PriceListCreate)]
    [RequestSizeLimit(105906176)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105906176, ValueCountLimit = 1500)]
    public async Task<IActionResult> CreateVersion(Guid id, [FromForm] CreatePriceListVersionRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        var parent = await db.Set<PriceList>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (parent is null || !PriceListAccess.CanRead(parent.CreatedBy, user)) return NotFound();

        if (!Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
            return BadRequest(new { title = "Idempotency-Key phải là UUID, giữ nguyên khóa khi thử lưu lại." });

        var files = request.Files;
        if (files.Count > AttachmentRules.MaxFilesPerUpload || files.Any(f => f.Length == 0 || f.Length > AttachmentRules.MaxFileSizeBytes
            || !AttachmentRules.AllowedExtensions.Contains(Path.GetExtension(AttachmentRules.SafeFileName(f.FileName)).ToLowerInvariant())))
            return BadRequest(new { errors = new { files = new[] { "Tối đa 10 tệp, mỗi tệp 1 byte đến 10 MB, đúng định dạng cho phép." } } });

        var fileHashes = new List<object>();
        foreach (var file in files)
        {
            await using var input = file.OpenReadStream();
            fileHashes.Add(new { Name = AttachmentRules.SafeFileName(file.FileName), file.ContentType, Hash = Convert.ToHexString(await SHA256.HashDataAsync(input, ct)) });
        }
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            parentId = id,
            request.StartDate,
            request.EndDate,
            request.Note,
            request.AddendumId,
            request.Lines,
            Files = fileHashes,
        }))));

        if (request.IsRenewal)
            hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("Renewal:" + hash)));
        var existingQuick = await db.Set<PriceList>().AsNoTracking().SingleOrDefaultAsync(p => p.CreatedBy == user.Id && p.CreateKey == key, ct);
        if (existingQuick is not null)
            return existingQuick.CreateRequestHash == hash ? Ok(await operations.DetailAsync(existingQuick.Id, ct))
                : Conflict(new { title = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới." });

        if (parent.Status is not ("Approved" or "Active" or "Expired"))
            return BadRequest(new { title = "Bảng giá chưa được duyệt, vui lòng chỉnh sửa trực tiếp." });

        var draftChild = await db.Set<PriceList>().AsNoTracking()
            .FirstOrDefaultAsync(c => c.PreviousVersionId == id && ExistingVersionStatuses.Contains(c.Status), ct);
        if (draftChild is not null)
            return Conflict(new { title = "Đã tồn tại phiên bản mới đang chờ xử lý.", draftChildId = draftChild.Id });

        var now = DateTimeOffset.UtcNow;
        var saved = new List<StoredAttachment>();
        var committed = false;
        try
        {
            foreach (var file in files)
            {
                var fileId = Guid.NewGuid();
                var stored = await storage.SaveAsync(fileId, file, ct);
                saved.Add(new(fileId, AttachmentRules.SafeFileName(file.FileName), file.ContentType, stored.SizeBytes,
                    stored.ChecksumSha256, stored.StoragePath, user.Id, now));
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(300030)", ct);
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(310031)", ct);

            var existing = await db.Set<PriceList>().AsNoTracking().SingleOrDefaultAsync(p => p.CreatedBy == user.Id && p.CreateKey == key, ct);
            if (existing is not null)
                return existing.CreateRequestHash == hash ? Ok(await operations.DetailAsync(existing.Id, ct))
                    : Conflict(new { title = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới." });

            var currentParent = await db.Set<PriceList>().SingleAsync(p => p.Id == id, ct);
            if (currentParent.Status is not ("Approved" or "Active" or "Expired"))
                return BadRequest(new { title = "Bảng giá chưa được duyệt, vui lòng chỉnh sửa trực tiếp." });
            var childCheck = await db.Set<PriceList>().AsNoTracking()
                .FirstOrDefaultAsync(c => c.PreviousVersionId == id && ExistingVersionStatuses.Contains(c.Status), ct);
            if (childCheck is not null)
                return Conflict(new { title = "Đã tồn tại phiên bản mới đang chờ xử lý.", draftChildId = childCheck.Id });

            var errors = await operations.ValidateVersionAsync(currentParent, request, ct);
            if (errors.Count > 0) return ValidationProblem(new ValidationProblemDetails(errors));

            var checkRequest = new CreatePriceListRequest
            {
                CustomerId = currentParent.CustomerId,
                ContractId = currentParent.ContractId,
                ServiceGroupId = currentParent.ServiceGroupId,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                Lines = request.Lines,
            };
            var conflicts = await operations.ConflictsAsync(checkRequest, new[] { currentParent.Id }, ct);
            if (conflicts.Count > 0) return Conflict(new { title = "Trùng thời gian hiệu lực với bảng giá đã duyệt.", conflicts });

            var prefix = $"BG-{now.Year}-";
            var codes = await db.Set<PriceList>().Where(p => p.Code.StartsWith(prefix)).Select(p => p.Code).ToListAsync(ct);
            var next = codes.Select(c => int.TryParse(c[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty().Max() + 1;
            var p = new PriceList
            {
                Id = Guid.NewGuid(),
                Code = prefix + next.ToString("D4"),
                CustomerId = currentParent.CustomerId,
                ContractId = currentParent.ContractId,
                ServiceGroupId = currentParent.ServiceGroupId,
                DocumentTypeId = currentParent.DocumentTypeId,
                VersionNumber = currentParent.VersionNumber + 1,
                PreviousVersionId = currentParent.Id,
                AddendumId = request.AddendumId,
                EffectiveFrom = PriceListOperations.UtcDate(request.StartDate!.Value),
                EffectiveTo = PriceListOperations.UtcDate(request.EndDate!.Value),
                Status = "Draft",
                Note = request.Note?.Trim(),
                CreatedBy = user.Id,
                CreatedAt = now,
                CreateKey = key,
                CreateRequestHash = hash,
            };
            p.Attachments = StoredAttachments.ToJson(saved);
            db.Add(p);

            foreach (var line in request.Lines)
            {
                var unit = await (from service in db.Set<Service>()
                                  join u in db.Set<UnitOfMeasure>() on service.UnitOfMeasureId equals u.Id
                                  where service.Id == line.ServiceId
                                  select u.Name).SingleAsync(ct);
                db.Add(new PriceListLine
                {
                    Id = Guid.NewGuid(),
                    PriceListId = p.Id,
                    ServiceId = line.ServiceId,
                    Unit = unit,
                    UnitPrice = PriceListOperations.ParsePrice(line.UnitPrice)!.Value,
                    Note = line.Note?.Trim(),
                });
            }

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                EntityType = "PriceList",
                EntityId = p.Id,
                EntityCode = p.Code,
                Action = request.IsRenewal ? "RenewPriceList" : "CreatePriceListVersion",
                StatusAfter = "Draft",
                Note = $"Tạo phiên bản {p.VersionNumber} từ bảng giá {currentParent.Code} v{currentParent.VersionNumber}",
            });

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            committed = true;
            return CreatedAtAction(nameof(Get), new { id = p.Id }, await operations.DetailAsync(p.Id, ct));
        }
        finally
        {
            if (!committed) foreach (var file in saved) storage.Delete(file.StoragePath);
        }
    }

    [HttpPost("{id:guid}/activate")]
    public async Task<IActionResult> Activate(Guid id, [FromQuery] string? asOf, CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user) && user.RoleCode != Identity.IdentitySeed.Roles.GiamDoc.Code) return Forbid();
        var p = await db.Set<PriceList>().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (p is null || !PriceListAccess.CanRead(p.CreatedBy, user)) return NotFound();
        DateTimeOffset effectiveTime = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(asOf))
        {
            if (DateTimeOffset.TryParse(asOf, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                effectiveTime = parsed;
            else if (DateTimeOffset.TryParse(asOf.Replace(" ", "+"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var plusParsed))
                effectiveTime = plusParsed;
        }
        if (p.Status != "Approved") return Conflict(new { title = "Chỉ Bảng giá Đã duyệt mới có thể kích hoạt." });
        if (p.EffectiveFrom > effectiveTime) return Conflict(new { title = "Chưa đến thời điểm hiệu lực của Bảng giá." });
        await operations.ActivateVersionAsync(id, effectiveTime, ct);
        return Ok(await operations.DetailAsync(id, ct));
    }

    [HttpPost("activate-due")]
    public async Task<IActionResult> ActivateDue([FromQuery] string? asOf, CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user) && user.RoleCode != Identity.IdentitySeed.Roles.GiamDoc.Code) return Forbid();
        DateTimeOffset effectiveTime = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(asOf))
        {
            if (DateTimeOffset.TryParse(asOf, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                effectiveTime = parsed;
            else if (DateTimeOffset.TryParse(asOf.Replace(" ", "+"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var plusParsed))
                effectiveTime = plusParsed;
        }
        var activatedCount = await operations.ActivateDuePriceListsAsync(effectiveTime, ct);
        return Ok(new { activatedCount });
    }

    [HttpPost("{id:guid}/submit")]
    public async Task<IActionResult> Submit(Guid id, CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        var p = await db.Set<PriceList>().SingleOrDefaultAsync(p => p.Id == id, ct);
        // Không để người không có quyền đọc dò id: cùng 404 với GET; chỉ người xem được nhưng không phải chủ mới nhận 403.
        if (p is null || !PriceListAccess.CanRead(p.CreatedBy, user)) return NotFound();
        if (p.CreatedBy != user.Id) return Forbid();
        var running = await db.Set<ApprovalInstance>().AnyAsync(i => i.DocumentType == ApprovalSeed.PriceListDocumentType && i.DocumentId == id && i.Status == ApprovalInstanceStatus.Running, ct);
        if (!running)
        {
            if (p.Status != "Draft") return Conflict(new { title = "Chỉ Bảng giá Nháp được gửi duyệt trong chức năng này." });
            var input = await operations.SubmissionInputAsync(p, ct);
            var errors = await operations.ValidateAsync(input, ct);
            if (errors.Count > 0) return ValidationProblem(new ValidationProblemDetails(errors));
            var excludes = new List<Guid> { id };
            if (p.PreviousVersionId.HasValue) excludes.Add(p.PreviousVersionId.Value);
            var conflicts = await operations.ConflictsAsync(input, excludes, ct);
            if (conflicts.Count > 0) return Conflict(new { title = "Trùng thời gian hiệu lực với bảng giá đã duyệt.", conflicts });
        }
        try { await approvals.SubmitAsync(ApprovalSeed.PriceListDocumentType, id, user.Id, ct); }
        catch (ApprovalForbiddenException) { return Forbid(); }
        catch (Exception ex) when (ex is ApprovalValidationException or ApprovalConflictException or DbUpdateConcurrencyException)
        {
            // A concurrent submit may have committed after this request's first read.
            db.ChangeTracker.Clear();
            var committed = await db.Set<ApprovalInstance>().AnyAsync(i => i.DocumentType == ApprovalSeed.PriceListDocumentType
                && i.DocumentId == id && i.Status == ApprovalInstanceStatus.Running && i.SubmittedByUserId == user.Id, ct);
            if (!committed) return ex is ApprovalConflictException ? Conflict(new { title = ex.Message }) : BadRequest(new { title = ex.Message });
        }
        return Ok(await operations.DetailAsync(id, ct));
    }

    [HttpGet("{id:guid}/export-pdf")]
    public async Task<IActionResult> ExportPdf(Guid id, CancellationToken ct)
    {
        if (!PriceListAccess.IsSales(user)) return Forbid();
        var p = await operations.DetailAsync(id, ct);
        if (p is null || !PriceListAccess.CanRead(p.OwnerId, user)) return NotFound();
        if (p.Status != "Active") return BadRequest(new { title = "Chỉ xuất được Bảng giá đang áp dụng." });
        // Chưa có tác vụ chuyển Hết hiệu lực nên tự chặn Bảng giá đã qua ngày kết thúc (UC-49 A4).
        if (p.EndDate is { } end && string.CompareOrdinal(end, PriceListOperations.Date(DateTimeOffset.UtcNow)) < 0)
            return BadRequest(new { title = "Bảng giá đã hết hạn hoặc bị thay thế bởi phiên bản mới, hãy tải lại danh sách." });
        var bytes = PriceListPdf.Render(p, DateTimeOffset.UtcNow);
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            EntityType = "PriceList",
            EntityId = p.Id,
            EntityCode = p.Code,
            Action = "ExportPriceListPdf",
            StatusAfter = p.Status,
            Note = $"Xuất PDF {PriceListPdf.VersionText(p)}",
        });
        await db.SaveChangesAsync(ct);
        return File(bytes, "application/pdf", PriceListPdf.FileName(p));
    }

    private static readonly string[] ExistingVersionStatuses = ["Draft", "PendingApproval", "RevisionRequested", "Approved", "Active", "Expired", "Superseded"];
    private const string StaleMessage = "Bảng giá đã được cập nhật bởi người khác. Hãy tải lại dữ liệu mới nhất.";
    private const string ContractOutsideScopeMessage = "Không được lập Bảng giá cho Hợp đồng ngoài phạm vi phụ trách.";

    private async Task<bool> IsContractOutsideScopeAsync(Guid? contractId, CancellationToken ct)
        => contractId is { } id && user.RoleCode != Identity.IdentitySeed.Roles.TruongPhongKinhDoanh.Code
            && !await db.Set<Contract>().AnyAsync(c => c.Id == id && c.CreatedBy == user.Id, ct);

    // Nội dung Bảng giá ghi vào nhật ký trước/sau khi sửa; đơn giá chuẩn hóa hai chữ số để so được với nhau.
    private static object AuditContent(CreatePriceListRequest content) => new
    {
        content.CustomerId,
        content.ContractId,
        content.ServiceGroupId,
        content.StartDate,
        content.EndDate,
        content.Note,
        Lines = content.Lines.Select(l => new { l.ServiceId, UnitPrice = PriceListOperations.ParsePrice(l.UnitPrice)?.ToString("0.00", CultureInfo.InvariantCulture), l.Note }),
    };

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var p = await db.Set<PriceList>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (p is null || !PriceListAccess.CanRead(p.CreatedBy, user)) return NotFound();
        var file = StoredAttachments.FromJson(p.Attachments).SingleOrDefault(a => a.Id == attachmentId);
        if (file is null || storage.OpenRead(file.StoragePath) is not { } stream) return NotFound();
        return File(stream, file.ContentType, file.FileName);
    }
}
