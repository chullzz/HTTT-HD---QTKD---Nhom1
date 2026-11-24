using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;

namespace Qtkd.Api.Identity;

public record CreateRoleRequest(string? Code, string? Name, string? Description, string[]? PermissionCodes);

public record UpdateRoleRequest(
    string? Name, string? Description, string[]? PermissionCodes, Guid[]? ConfirmedApprovalInstanceIds);

[ApiController]
[Route("api/v1/roles")]
public partial class RolesController(RoleManagement roles) : ControllerBase
{
    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,49}$")]
    private static partial Regex RoleCodePattern();

    [HttpGet("/api/v1/permissions")]
    [RequirePermission(Permissions.RoleView)]
    public IReadOnlyList<string> GetPermissions() => Permissions.All;

    [HttpGet]
    [RequirePermission(Permissions.RoleView)]
    public Task<IReadOnlyList<RoleDetails>> List([FromQuery] string? q, CancellationToken ct) =>
        roles.ListAsync(q, ct);

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.RoleView)]
    public async Task<ActionResult<RoleDetails>> Get(Guid id, CancellationToken ct)
    {
        var role = await roles.GetAsync(id, ct);
        return role is null ? NotFound() : role;
    }

    [HttpPost]
    [RequirePermission(Permissions.RoleManage)]
    public async Task<ActionResult<RoleDetails>> Create(CreateRoleRequest request, CancellationToken ct)
    {
        var code = request.Code?.Trim().ToUpperInvariant();
        ValidateRole(request.Name, request.PermissionCodes);
        if (code is null || !RoleCodePattern().IsMatch(code))
        {
            ModelState.AddModelError("code", "Mã Vai trò phải bắt đầu bằng chữ cái và chỉ gồm chữ cái, chữ số hoặc dấu gạch dưới, tối đa 50 ký tự.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var values = BuildRoleValues(request.Name!, request.Description, request.PermissionCodes!);
        try
        {
            var role = await roles.CreateAsync(code!, values, ct);
            return CreatedAtAction(nameof(Get), new { id = role.Id }, role);
        }
        catch (RoleConflictException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.RoleManage)]
    public async Task<ActionResult<RoleDetails>> Update(Guid id, UpdateRoleRequest request, CancellationToken ct)
    {
        ValidateRole(request.Name, request.PermissionCodes);
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var values = BuildRoleValues(request.Name!, request.Description, request.PermissionCodes!);
        try
        {
            var role = await roles.UpdateAsync(id, values, request.ConfirmedApprovalInstanceIds ?? [], ct);
            return role is null ? NotFound() : role;
        }
        catch (RoleConflictException ex) when (ex.AffectedDocuments is not null)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = ex.Message,
                Extensions = { ["affectedDocuments"] = ex.AffectedDocuments }
            });
        }
        catch (RoleConflictException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    private void ValidateRole(string? name, string[]? permissionCodes)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)
        {
            ModelState.AddModelError("name", "Tên Vai trò phải có từ 1 đến 200 ký tự.");
        }

        if (permissionCodes is null || permissionCodes.Length == 0 || permissionCodes.Any(code => !Permissions.All.Contains(code)))
        {
            ModelState.AddModelError("permissionCodes", "Chọn ít nhất một Quyền hợp lệ từ danh sách.");
        }
    }

    private static RoleValues BuildRoleValues(string name, string? description, string[] permissionCodes) =>
        new(name.Trim(), string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            permissionCodes.Distinct(StringComparer.Ordinal).ToArray());
}
