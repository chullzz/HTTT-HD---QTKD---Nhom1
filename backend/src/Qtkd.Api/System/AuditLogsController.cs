using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.System;

public record AuditLogListItem(
    Guid Id,
    Guid? UserId,
    string? UserFullName,
    string? UserEmail,
    Guid? CustomerAccountId,
    string Action,
    string EntityType,
    Guid EntityId,
    string? EntityCode,
    string? StatusBefore,
    string? StatusAfter,
    string? Note,
    string? IpAddress,
    DateTimeOffset CreatedAt);

public record AuditLogDetails(
    Guid Id,
    Guid? UserId,
    string? UserFullName,
    string? UserEmail,
    Guid? CustomerAccountId,
    string Action,
    string EntityType,
    Guid EntityId,
    string? EntityCode,
    string? StatusBefore,
    string? StatusAfter,
    string? ChangesJson,
    string? Note,
    string? IpAddress,
    DateTimeOffset CreatedAt);

public record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public record AuditLogFilterQuery
{
    public Guid? UserId { get; init; }
    public DateTimeOffset? FromDate { get; init; }
    public DateTimeOffset? ToDate { get; init; }
    public string? EntityType { get; init; }
    public string? EntityCode { get; init; }
    public string? Action { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public record AuditUserOption(
    Guid Id,
    string FullName,
    string? Username,
    string Email,
    string? DepartmentName);

public record AuditLogMetadata(
    IReadOnlyList<string> Actions,
    IReadOnlyList<string> EntityTypes,
    IReadOnlyList<AuditUserOption> Users);

/// <summary>
/// API Tra cứu nhật ký hệ thống (PB-49, TASK-41, UC-48):
/// Phục vụ Quản trị hệ thống tra cứu, lọc lịch sử thao tác toàn hệ thống và xem chi tiết JSONB diff.
/// Tuyệt đối chỉ đọc (chỉ hỗ trợ GET, cấm POST/PUT/PATCH/DELETE).
/// </summary>
[ApiController]
[Route("api/v1/audit-logs")]
[Authorize]
[RequirePermission(Permissions.AuditLogView)]
public class AuditLogsController(AppDbContext db) : ControllerBase
{
    private static readonly string[] DefaultActions =
    [
        "AdminLogin",
        "CreateCustomer", "UpdateCustomer", "SuspendCustomer", "ReactivateCustomer", "SubmitServiceRegistration",
        "SubmitContract", "CancelContract", "ActivateContract", "ExpireContract",
        "CreateAddendum", "UpdateAddendum", "CancelAddendum", "ApplyAddendum", "SkipAddendumChange",
        "SubmitPriceList", "ApprovePriceList", "RejectPriceList", "ActivatePriceList", "SupersedePriceList", "ExpirePriceList",
        "SubmitApproval", "ReviewApproval", "Approve", "Reject", "RequestRevision",
        "CreateUser", "LockUser", "UnlockUser", "ResetPassword", "UpdateRole",
        "AccountTemporarilyLocked", "LoginFailed"
    ];

    private static readonly string[] DefaultEntityTypes =
    [
        "Customer", "Contract", "Addendum", "PriceList", "User", "Role", "CustomerRequest", "ApprovalInstance"
    ];

    private static readonly HashSet<string> ExcludedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "CreateUserSession", "LoginSuccess", "Logout"
    };

    private static readonly HashSet<string> ExcludedEntityTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "UserSession", "OutboxEvent", "ApprovalStepApprover", "WorkflowDefinition", "WorkflowStep"
    };

    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogListItem>>> List(
        [FromQuery] AuditLogFilterQuery query,
        CancellationToken cancellationToken)
    {
        if (query.FromDate.HasValue && query.ToDate.HasValue && query.FromDate.Value > query.ToDate.Value)
        {
            ModelState.AddModelError("fromDate", "Khoảng thời gian không hợp lệ, Từ ngày phải trước hoặc bằng Đến ngày.");
            return ValidationProblem(ModelState);
        }

        var baseQuery = db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.Action != "CreateUserSession" && l.Action != "LoginSuccess" && l.Action != "Logout" && l.EntityType != "UserSession");

        if (query.UserId.HasValue)
        {
            baseQuery = baseQuery.Where(l => l.UserId == query.UserId.Value);
        }

        if (query.FromDate.HasValue)
        {
            baseQuery = baseQuery.Where(l => l.CreatedAt >= query.FromDate.Value);
        }

        if (query.ToDate.HasValue)
        {
            baseQuery = baseQuery.Where(l => l.CreatedAt <= query.ToDate.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityType))
        {
            var type = query.EntityType.Trim();
            baseQuery = baseQuery.Where(l => l.EntityType == type);
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            baseQuery = baseQuery.Where(l => l.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityCode))
        {
            var code = query.EntityCode.Trim();
            baseQuery = baseQuery.Where(l => l.EntityCode != null && EF.Functions.ILike(l.EntityCode, $"%{code}%"));
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);

        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;

        var rawLogs = await baseQuery
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var userIds = rawLogs.Where(l => l.UserId.HasValue).Select(l => l.UserId!.Value).Distinct().ToList();
        var userDict = userIds.Count > 0
            ? await db.Set<User>().AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => (u.FullName, u.Email), cancellationToken)
            : new Dictionary<Guid, (string FullName, string Email)>();

        var accountIds = rawLogs.Where(l => l.CustomerAccountId.HasValue).Select(l => l.CustomerAccountId!.Value).Distinct().ToList();
        var accountDict = accountIds.Count > 0
            ? await db.Set<CustomerAccount>().AsNoTracking()
                .Where(ca => accountIds.Contains(ca.Id))
                .ToDictionaryAsync(ca => ca.Id, ca => (ca.ContactName, ca.CompanyName, ca.Email), cancellationToken)
            : new Dictionary<Guid, (string ContactName, string CompanyName, string Email)>();

        var items = rawLogs.Select(l =>
        {
            string? userFullName = null;
            string? userEmail = null;

            if (l.UserId.HasValue && userDict.TryGetValue(l.UserId.Value, out var u))
            {
                userFullName = u.FullName;
                userEmail = u.Email;
            }
            else if (l.CustomerAccountId.HasValue && accountDict.TryGetValue(l.CustomerAccountId.Value, out var ca))
            {
                userFullName = $"{ca.ContactName} ({ca.CompanyName})";
                userEmail = ca.Email;
            }

            return new AuditLogListItem(
                l.Id,
                l.UserId,
                userFullName,
                userEmail,
                l.CustomerAccountId,
                l.Action,
                l.EntityType,
                l.EntityId,
                l.EntityCode,
                l.StatusBefore,
                l.StatusAfter,
                l.Note,
                l.IpAddress,
                l.CreatedAt);
        }).ToList();

        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);

        return new PagedResult<AuditLogListItem>(items, totalCount, page, pageSize, totalPages);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AuditLogDetails>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var log = await db.Set<SystemAuditLog>().AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

        if (log is null)
        {
            return NotFound(new { status = 404, title = "Không tìm thấy bản ghi nhật ký", code = "audit_log.not_found" });
        }

        string? userFullName = null;
        string? userEmail = null;

        if (log.UserId.HasValue)
        {
            var user = await db.Set<User>().AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == log.UserId.Value, cancellationToken);
            userFullName = user?.FullName;
            userEmail = user?.Email;
        }
        else if (log.CustomerAccountId.HasValue)
        {
            var ca = await db.Set<CustomerAccount>().AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == log.CustomerAccountId.Value, cancellationToken);
            if (ca is not null)
            {
                userFullName = $"{ca.ContactName} ({ca.CompanyName})";
                userEmail = ca.Email;
            }
        }

        return new AuditLogDetails(
            log.Id,
            log.UserId,
            userFullName,
            userEmail,
            log.CustomerAccountId,
            log.Action,
            log.EntityType,
            log.EntityId,
            log.EntityCode,
            log.StatusBefore,
            log.StatusAfter,
            log.ChangesJson,
            log.Note,
            log.IpAddress,
            log.CreatedAt);
    }

    [HttpGet("metadata")]
    public async Task<ActionResult<AuditLogMetadata>> GetMetadata(CancellationToken cancellationToken)
    {
        var dbActions = await db.Set<SystemAuditLog>().AsNoTracking()
            .Select(l => l.Action)
            .Distinct()
            .ToListAsync(cancellationToken);

        var actions = DefaultActions.Union(dbActions)
            .Where(a => !ExcludedActions.Contains(a))
            .OrderBy(a => a).ToList();

        var dbEntityTypes = await db.Set<SystemAuditLog>().AsNoTracking()
            .Select(l => l.EntityType)
            .Distinct()
            .ToListAsync(cancellationToken);

        var entityTypes = DefaultEntityTypes.Union(dbEntityTypes)
            .Where(e => !ExcludedEntityTypes.Contains(e))
            .OrderBy(e => e).ToList();

        var users = await db.Set<User>().AsNoTracking()
            .Include(u => u.Department)
            .OrderBy(u => u.FullName)
            .Select(u => new AuditUserOption(
                u.Id,
                u.FullName,
                u.Username,
                u.Email,
                u.Department.Name))
            .ToListAsync(cancellationToken);

        return new AuditLogMetadata(actions, entityTypes, users);
    }
}
