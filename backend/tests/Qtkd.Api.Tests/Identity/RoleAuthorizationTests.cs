using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Identity;

[Collection(ApiCollection.Name)]
public class RoleAuthorizationTests(ApiFactory api)
{
    private const string RolesUrl = "/api/v1/roles";

    [Fact]
    public async Task Administrator_can_list_seeded_roles_and_the_fixed_permissions()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var list = await admin.GetFromJsonAsync<RoleDetails[]>(RolesUrl);
        Assert.NotNull(list);
        Assert.All(IdentitySeed.Roles.All, seed => Assert.Contains(list, role => role.Code == seed.Code));
        Assert.Equal(Permissions.All, await admin.GetFromJsonAsync<string[]>("/api/v1/permissions"));

        var filtered = await admin.GetFromJsonAsync<RoleDetails[]>(RolesUrl + "?q=quan_tri");
        var systemRole = Assert.Single(filtered!);
        Assert.True(systemRole.UserCount > 0);
    }

    [Fact]
    public async Task Create_and_edit_role_audits_permission_changes_and_rejects_duplicate_codes()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var code = NewCode();
        var payload = new CreateRoleRequest(code.ToLowerInvariant(), "Vai trò thử nghiệm", null, [Permissions.CustomerView]);
        var response = await admin.PostAsJsonAsync(RolesUrl, payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var role = (await response.Content.ReadFromJsonAsync<RoleDetails>())!;
        Assert.Equal(code, role.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(RolesUrl, payload)).StatusCode);

        var update = new UpdateRoleRequest("Tên mới", "Mô tả mới", [Permissions.ContractView], null);
        response = await admin.PutAsJsonAsync(RoleUrl(role.Id), update);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = (await admin.GetFromJsonAsync<RoleDetails>(RoleUrl(role.Id)))!;
        Assert.Equal(code, saved.Code);
        Assert.Equal("Tên mới", saved.Name);
        Assert.Equal([Permissions.ContractView], saved.PermissionCodes);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logs = await db.Set<SystemAuditLog>().Where(log => log.EntityId == role.Id)
            .ToDictionaryAsync(log => log.Action);
        Assert.Equal(2, logs.Count);
        using var changes = JsonDocument.Parse(logs["UpdateRole"].ChangesJson!);
        Assert.Equal(Permissions.CustomerView, changes.RootElement.GetProperty("Before").GetProperty("PermissionCodes")[0].GetString());
        Assert.Equal(Permissions.ContractView, changes.RootElement.GetProperty("After").GetProperty("PermissionCodes")[0].GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Customer.Unlisted")]
    public async Task Create_and_edit_reject_empty_or_unknown_permissions(string? permission)
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var codes = permission is null ? [] : new[] { permission };
        var create = new CreateRoleRequest(NewCode(), "Vai trò", null, codes);
        var update = new UpdateRoleRequest("Vai trò", null, codes, null);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(RolesUrl, create)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(RoleUrl(IdentitySeed.Roles.QuanTriHeThong.Id), update)).StatusCode);
    }

    [Fact]
    public async Task Guard_rejects_missing_grants_and_refresh_applies_the_updated_role()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var role = await CreateRole(admin, Permissions.ContractView);
        var employee = await CreateEmployee(role.Id);

        using var client = api.CreateClient();
        var loginResponse = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(employee.Email, IdentitySeed.DefaultPassword));
        loginResponse.EnsureSuccessStatusCode();
        var login = (await loginResponse.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.Equal([Permissions.ContractView], login.User.Permissions);
        Authenticate(client, login.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(RolesUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/approvals/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/services")).StatusCode);

        var update = new UpdateRoleRequest(role.Name, null, [Permissions.CustomerView], null);
        (await admin.PutAsJsonAsync(RoleUrl(role.Id), update)).EnsureSuccessStatusCode();

        var original = (await client.GetFromJsonAsync<UserSummary>("/api/me"))!;
        Assert.Equal([Permissions.ContractView], original.Permissions);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/customers")).StatusCode);

        var refreshResponse = await client.PostAsJsonAsync("/api/v1/auth/refresh-token", new RefreshTokenRequest(login.RefreshToken));
        refreshResponse.EnsureSuccessStatusCode();
        var refresh = (await refreshResponse.Content.ReadFromJsonAsync<RefreshTokenResponse>())!;
        Authenticate(client, refresh.AccessToken);

        var refreshed = (await client.GetFromJsonAsync<UserSummary>("/api/me"))!;
        Assert.Equal([Permissions.CustomerView], refreshed.Permissions);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/customers", new { })).StatusCode);
    }

    [Fact]
    public async Task Custom_contract_viewer_needs_an_explicit_grant_to_view_another_owners_contract()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var role = await CreateRole(admin, Permissions.ContractView, Permissions.ContractList);
        var employee = await CreateEmployee(role.Id);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = Guid.NewGuid().ToString("N")[..12],
            TaxCode = Random.Shared.Next(910000000, 919999999).ToString("D10"),
            Name = "Khách hàng kiểm thử phạm vi",
            Address = "Địa chỉ kiểm thử",
            Representative = "Người đại diện",
            ContactPerson = "Người liên hệ",
            Phone = "0901000001"
        };
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = NewCode(),
            Name = "Hợp đồng của Người phụ trách khác",
            CustomerId = customer.Id,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id
        };
        db.AddRange(customer, contract);
        await db.SaveChangesAsync();

        using var client = api.CreateClientAs(employee.Id);
        var url = $"/api/v1/contracts/{contract.Id}";
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<ContractListItem[]>("/api/v1/contracts"))!);

        var update = new UpdateRoleRequest(role.Name, null,
            [Permissions.ContractView, Permissions.ContractList, Permissions.ContractViewAll], null);
        (await admin.PutAsJsonAsync(RoleUrl(role.Id), update)).EnsureSuccessStatusCode();

        using var refreshed = api.CreateClientAs(employee.Id);
        Assert.Equal(HttpStatusCode.OK, (await refreshed.GetAsync(url)).StatusCode);
        Assert.Contains((await refreshed.GetFromJsonAsync<ContractListItem[]>("/api/v1/contracts"))!, item => item.Id == contract.Id);
    }

    [Fact]
    public async Task Cannot_remove_the_last_administrators_role_permissions()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var role = IdentitySeed.Roles.QuanTriHeThong;
        var response = await admin.PutAsJsonAsync(RoleUrl(role.Id),
            new UpdateRoleRequest(role.Name, null, [Permissions.RoleView], null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var saved = (await admin.GetFromJsonAsync<RoleDetails>(RoleUrl(role.Id)))!;
        Assert.Contains(Permissions.RoleManage, saved.PermissionCodes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Removing_review_permission_requires_confirmation_and_preserves_an_eligible_approver(bool hasReplacement)
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var role = await CreateRole(admin, Permissions.ApprovalView, Permissions.ApprovalReview);
        var reviewer = await CreateEmployee(role.Id);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workflow = await db.Set<WorkflowDefinition>().Include(item => item.Steps)
            .SingleAsync(item => item.DocumentType == ApprovalSeed.ContractDocumentType);
        var approvalId = Guid.NewGuid();
        var stepId = Guid.NewGuid();
        var snapshot = new List<ApprovalStepApprover>
        {
            new() { Id = Guid.NewGuid(), ApprovalInstanceStepId = stepId, UserId = reviewer.Id }
        };
        if (hasReplacement)
        {
            snapshot.Add(new ApprovalStepApprover
            {
                Id = Guid.NewGuid(),
                ApprovalInstanceStepId = stepId,
                UserId = IdentitySeed.Users.QuocMinh.Id
            });
        }

        db.Add(new ApprovalInstance
        {
            Id = approvalId,
            DocumentId = Guid.NewGuid(),
            DocumentType = workflow.DocumentType,
            WorkflowDefinitionId = workflow.Id,
            SubmittedByUserId = IdentitySeed.Users.MinhAnh.Id,
            SubmittedAtUtc = DateTimeOffset.UtcNow,
            Status = ApprovalInstanceStatus.Running,
            Steps =
            [
                new ApprovalInstanceStep
                {
                    Id = stepId,
                    WorkflowStepId = workflow.Steps.MinBy(step => step.OrderNo)!.Id,
                    OrderNo = workflow.Steps.Min(step => step.OrderNo),
                    Status = ApprovalStepStatus.InProgress,
                    Approvers = snapshot
                }
            ]
        });
        await db.SaveChangesAsync();

        var update = new UpdateRoleRequest(role.Name, null, [Permissions.ApprovalView], null);
        var response = await admin.PutAsJsonAsync(RoleUrl(role.Id), update);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        var affected = Assert.Single(problem.GetProperty("affectedDocuments").EnumerateArray());
        Assert.Equal(approvalId, affected.GetProperty("approvalInstanceId").GetGuid());
        Assert.Equal(hasReplacement, affected.GetProperty("hasOtherApprover").GetBoolean());

        response = await admin.PutAsJsonAsync(RoleUrl(role.Id), update with { ConfirmedApprovalInstanceIds = [approvalId] });
        Assert.Equal(hasReplacement ? HttpStatusCode.OK : HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(snapshot.Count, await db.Set<ApprovalStepApprover>().CountAsync(item => item.ApprovalInstanceStepId == stepId));
    }

    private static string NewCode() => $"TEST_{Guid.NewGuid():N}".ToUpperInvariant();

    private static string RoleUrl(Guid id) => $"{RolesUrl}/{id}";

    private static void Authenticate(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task<RoleDetails> CreateRole(HttpClient admin, params string[] permissions)
    {
        var response = await admin.PostAsJsonAsync(RolesUrl, new CreateRoleRequest(NewCode(), "Vai trò thử nghiệm", null, permissions));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RoleDetails>())!;
    }

    private async Task<User> CreateEmployee(Guid roleId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Người dùng thử nghiệm",
            Email = $"{Guid.NewGuid():N}@test.local",
            DepartmentId = IdentitySeed.Departments.PhapChe.Id,
            RoleId = roleId,
            PasswordHash = IdentitySeed.DefaultPasswordHash,
            Status = "Active"
        };
        db.Add(user);
        await db.SaveChangesAsync();
        return user;
    }
}
