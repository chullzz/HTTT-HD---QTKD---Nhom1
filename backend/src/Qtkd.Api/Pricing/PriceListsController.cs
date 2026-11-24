using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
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
            Contracts = await contracts.OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.CustomerId }).ToListAsync(ct),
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
            if (request.ContractId is { } contractId && user.RoleCode != Identity.IdentitySeed.Roles.TruongPhongKinhDoanh.Code
                && !await db.Set<Contract>().AnyAsync(c => c.Id == contractId && c.CreatedBy == user.Id, ct))
                errors["contractId"] = ["Không được lập Bảng giá cho Hợp đồng ngoài phạm vi phụ trách."];
            if (errors.Count > 0) return ValidationProblem(new ValidationProblemDetails(errors));
            var conflicts = await operations.ConflictsAsync(request, null, ct);
            if (conflicts.Count > 0) return Conflict(new { title = "Trùng thời gian hiệu lực (PRC-03).", conflicts });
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
            var conflicts = await operations.ConflictsAsync(input, id, ct);
            if (conflicts.Count > 0) return Conflict(new { title = "Trùng thời gian hiệu lực (PRC-03).", conflicts });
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
