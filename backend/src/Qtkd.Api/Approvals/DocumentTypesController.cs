using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>
/// UC-12, PB-14: Quản trị hệ thống khai báo Loại hồ sơ (thông tin, tệp bắt buộc, hành vi khi bị Từ chối).
/// Gán và kích hoạt Quy trình phê duyệt ở UC-13/UC-20; ở đây chỉ hiển thị quy trình đang kích hoạt.
/// Nhật ký trước/sau do <c>AuditLogInterceptor</c> ghi trong cùng SaveChanges.
/// </summary>
[ApiController]
[Route("api/v1/document-types")]
[RequirePermission(Permissions.SystemManage)]
public class DocumentTypesController(AppDbContext db) : ControllerBase
{
    // Mã của các Loại hồ sơ này được code dùng trực tiếp (handler, ApprovalSeed), nên không được đổi.
    private static readonly Guid[] SeedIds = [DocumentTypeSeed.Contract.Id, DocumentTypeSeed.PriceList.Id, DocumentTypeSeed.PaymentSheet.Id];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await Details.OrderBy(t => t.Name).ToListAsync(ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        await Details.SingleOrDefaultAsync(t => t.Id == id, ct) is { } row ? Ok(row) : NotFound();

    [HttpPost]
    public Task<IActionResult> Create(DocumentTypeInput input, CancellationToken ct) => Save(null, input, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update(Guid id, DocumentTypeInput input, CancellationToken ct) => Save(id, input, ct);

    private async Task<IActionResult> Save(Guid? id, DocumentTypeInput input, CancellationToken ct)
    {
        var type = id.HasValue ? await db.Set<DocumentType>().SingleOrDefaultAsync(t => t.Id == id, ct) : null;
        if (id.HasValue && type is null) return NotFound();
        if (type is not null && input.Version != type.Version) return StaleConflict();

        var code = input.Code?.Trim() ?? "";
        var name = input.Name?.Trim() ?? "";
        var prefix = input.NumberPrefix?.Trim().ToUpperInvariant() ?? "";
        var errors = new Dictionary<string, string[]>();
        if (code.Length is 0 or > 30) errors["code"] = ["Mã loại bắt buộc, tối đa 30 ký tự."];
        if (name.Length is 0 or > 150) errors["name"] = ["Tên loại bắt buộc, tối đa 150 ký tự."];
        if (prefix.Length is 0 or > 10) errors["numberPrefix"] = ["Tiền tố đánh số bắt buộc, tối đa 10 ký tự."];
        if (input.Status is not ("Active" or "Inactive")) errors["status"] = ["Trạng thái không hợp lệ."];
        if (errors.Count > 0) return BadRequest(new { title = "Thông tin Loại hồ sơ không hợp lệ.", errors });

        if (type is not null && type.Code != code && await Details.Where(t => t.Id == type.Id).Select(t => t.IsCodeLocked).SingleAsync(ct))
            return Conflict(new { title = "Loại hồ sơ đã được sử dụng nên không đổi được mã.", code = "document_type.code_locked", errors = new { code = new[] { "Không đổi được mã của Loại hồ sơ đã được sử dụng." } } });
        var otherId = id ?? Guid.Empty;
        if (await db.Set<DocumentType>().AnyAsync(t => t.Code == code && t.Id != otherId, ct))
            return Duplicate("code", "Mã loại đã tồn tại.");
        if (await db.Set<DocumentType>().AnyAsync(t => t.NumberPrefix == prefix && t.Id != otherId, ct))
            return Duplicate("numberPrefix", "Tiền tố đánh số đã được Loại hồ sơ khác sử dụng.");

        if (type is null)
        {
            type = new DocumentType { Id = Guid.NewGuid(), Code = code, Name = name, NumberPrefix = prefix };
            db.Add(type);
        }
        else
        {
            type.Version++;
        }
        type.Code = code;
        type.Name = name;
        type.NumberPrefix = prefix;
        type.RequiredFields = Clean(input.RequiredFields);
        type.RequiredAttachments = Clean(input.RequiredAttachments);
        type.RejectionBehavior = input.RejectionBehavior;
        type.Status = input.Status!;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return StaleConflict();
        }
        // Chỉ ánh xạ đúng 2 unique index của bảng; vi phạm khác để lọt ra thành lỗi 500 thay vì báo sai trường.
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_document_types_code" })
        {
            return Duplicate("code", "Mã loại đã tồn tại.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_document_types_number_prefix" })
        {
            return Duplicate("numberPrefix", "Tiền tố đánh số đã được Loại hồ sơ khác sử dụng.");
        }

        var saved = await Details.SingleAsync(t => t.Id == type.Id, ct);
        return id.HasValue ? Ok(saved) : CreatedAtAction(nameof(Get), new { id = type.Id }, saved);
    }

    private IQueryable<DocumentTypeDetails> Details =>
        db.Set<DocumentType>().AsNoTracking().Select(t => new DocumentTypeDetails
        {
            Id = t.Id,
            Code = t.Code,
            Name = t.Name,
            NumberPrefix = t.NumberPrefix,
            RequiredFields = t.RequiredFields,
            RequiredAttachments = t.RequiredAttachments,
            RejectionBehavior = t.RejectionBehavior,
            Status = t.Status,
            Version = t.Version,
            IsCodeLocked = SeedIds.Contains(t.Id)
                || db.Set<WorkflowDefinition>().Any(w => w.DocumentType == t.Code)
                || db.Set<ApprovalInstance>().Any(i => i.DocumentType == t.Code),
            // A7: null nghĩa là chưa Gửi duyệt được cho tới khi có quy trình kích hoạt (UC-13, UC-20).
            ActiveWorkflow = db.Set<WorkflowDefinition>()
                .Where(w => w.DocumentType == t.Code && w.Status == WorkflowDefinitionStatus.Active)
                .Select(w => new ActiveWorkflowSummary { Id = w.Id, Name = w.Name, VersionNumber = w.VersionNumber })
                .FirstOrDefault(),
        });

    private static string[] Clean(string[]? items) =>
        (items ?? []).Select(i => i.Trim()).Where(i => i.Length > 0).Distinct().ToArray();

    private ConflictObjectResult Duplicate(string field, string message) =>
        Conflict(new { title = message, code = "document_type.duplicate", errors = new Dictionary<string, string[]> { [field] = [message] } });

    private ConflictObjectResult StaleConflict() =>
        Conflict(new { title = "Loại hồ sơ vừa được người khác cập nhật. Hãy tải lại.", code = "document_type.stale" });
}

public sealed record DocumentTypeInput(
    string? Code,
    string? Name,
    string? NumberPrefix,
    string[]? RequiredFields,
    string[]? RequiredAttachments,
    RejectionBehavior RejectionBehavior,
    string? Status,
    int? Version);

public sealed class DocumentTypeDetails
{
    public Guid Id { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string NumberPrefix { get; init; }
    public required string[] RequiredFields { get; init; }
    public required string[] RequiredAttachments { get; init; }
    public RejectionBehavior RejectionBehavior { get; init; }
    public required string Status { get; init; }
    public int Version { get; init; }
    public bool IsCodeLocked { get; init; }
    public ActiveWorkflowSummary? ActiveWorkflow { get; init; }
}

public sealed class ActiveWorkflowSummary
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public int VersionNumber { get; init; }
}
