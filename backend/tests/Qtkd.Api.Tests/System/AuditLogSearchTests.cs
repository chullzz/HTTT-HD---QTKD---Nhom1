using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.System;

[Collection(ApiCollection.Name)]
public class AuditLogSearchTests(ApiFactory api)
{
    private const string BaseUrl = "/api/v1/audit-logs";

    private AppDbContext CreateDbContext() =>
        api.Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    [Fact]
    public async Task Anonymous_request_is_rejected_with_unauthorized()
    {
        using var client = api.CreateClient();
        var response = await client.GetAsync(BaseUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Staff_without_audit_log_view_permission_is_rejected_with_forbidden()
    {
        // Minh Anh là NhanVienKinhDoanh, không có quyền AuditLog.View
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var response = await client.GetAsync(BaseUrl);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Audit_log_endpoints_reject_modifications_with_method_not_allowed()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);

        var postRes = await admin.PostAsJsonAsync(BaseUrl, new { action = "FakeAction" });
        Assert.Equal(HttpStatusCode.MethodNotAllowed, postRes.StatusCode);

        var putRes = await admin.PutAsJsonAsync($"{BaseUrl}/{Guid.NewGuid()}", new { action = "FakeAction" });
        Assert.Equal(HttpStatusCode.MethodNotAllowed, putRes.StatusCode);

        var patchRes = await admin.PatchAsJsonAsync($"{BaseUrl}/{Guid.NewGuid()}", new { action = "FakeAction" });
        Assert.Equal(HttpStatusCode.MethodNotAllowed, patchRes.StatusCode);

        var deleteRes = await admin.DeleteAsync($"{BaseUrl}/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, deleteRes.StatusCode);
    }

    [Fact]
    public async Task Invalid_date_range_where_from_date_greater_than_to_date_returns_validation_error()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);

        var from = DateTimeOffset.UtcNow.AddDays(2).ToString("O");
        var to = DateTimeOffset.UtcNow.ToString("O");
        var response = await admin.GetAsync($"{BaseUrl}?fromDate={Uri.EscapeDataString(from)}&toDate={Uri.EscapeDataString(to)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Khoảng thời gian không hợp lệ", content);
    }

    [Fact]
    public async Task Metadata_endpoint_returns_actions_entity_types_and_users()
    {
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var metadata = await admin.GetFromJsonAsync<AuditLogMetadata>($"{BaseUrl}/metadata");

        Assert.NotNull(metadata);
        Assert.NotEmpty(metadata.Actions);
        Assert.NotEmpty(metadata.EntityTypes);
        Assert.NotEmpty(metadata.Users);
        Assert.Contains(metadata.Users, u => u.Id == IdentitySeed.Users.Admin.Id);
    }

    [Fact]
    public async Task Filter_audit_logs_by_user_time_range_entity_type_action_and_code()
    {
        await using var db = CreateDbContext();

        var testUserId = IdentitySeed.Users.Admin.Id;
        var uniqueCode = "CODE-" + Guid.NewGuid().ToString("N")[..8];
        var baseTime = DateTimeOffset.UtcNow;

        var targetLog = new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = testUserId,
            Action = "TestTargetAction",
            EntityType = "TestOrder",
            EntityId = Guid.NewGuid(),
            EntityCode = uniqueCode,
            StatusBefore = "Draft",
            StatusAfter = "Approved",
            ChangesJson = "{\"status\":{\"old\":\"Draft\",\"new\":\"Approved\"}}",
            Note = "Ghi chú kiểm thử tìm kiếm",
            IpAddress = "127.0.0.1",
            CreatedAt = baseTime.AddHours(-1)
        };

        var otherLog = new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = IdentitySeed.Users.MinhAnh.Id,
            Action = "OtherAction",
            EntityType = "OtherEntity",
            EntityId = Guid.NewGuid(),
            EntityCode = "OTHER-" + Guid.NewGuid().ToString("N")[..8],
            StatusBefore = null,
            StatusAfter = "Active",
            ChangesJson = null,
            CreatedAt = baseTime.AddHours(-10)
        };

        db.AddRange(targetLog, otherLog);
        await db.SaveChangesAsync();

        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);

        // 1. Lọc theo userId
        var resUser = await admin.GetFromJsonAsync<PagedResult<AuditLogListItem>>($"{BaseUrl}?userId={testUserId}&pageSize=50");
        Assert.NotNull(resUser);
        Assert.Contains(resUser.Items, i => i.Id == targetLog.Id);
        Assert.DoesNotContain(resUser.Items, i => i.Id == otherLog.Id);

        // 2. Lọc theo Action
        var resAction = await admin.GetFromJsonAsync<PagedResult<AuditLogListItem>>($"{BaseUrl}?action=TestTargetAction");
        Assert.NotNull(resAction);
        Assert.Contains(resAction.Items, i => i.Id == targetLog.Id);
        Assert.All(resAction.Items, i => Assert.Equal("TestTargetAction", i.Action));

        // 3. Lọc theo EntityType
        var resType = await admin.GetFromJsonAsync<PagedResult<AuditLogListItem>>($"{BaseUrl}?entityType=TestOrder");
        Assert.NotNull(resType);
        Assert.Contains(resType.Items, i => i.Id == targetLog.Id);
        Assert.All(resType.Items, i => Assert.Equal("TestOrder", i.EntityType));

        // 4. Lọc theo EntityCode (tìm kiếm gần đúng)
        var resCode = await admin.GetFromJsonAsync<PagedResult<AuditLogListItem>>($"{BaseUrl}?entityCode={uniqueCode}");
        Assert.NotNull(resCode);
        var foundByCode = Assert.Single(resCode.Items);
        Assert.Equal(targetLog.Id, foundByCode.Id);
        Assert.Equal(uniqueCode, foundByCode.EntityCode);

        // 5. Lọc theo khoảng thời gian kết hợp action
        var fromStr = Uri.EscapeDataString(baseTime.AddHours(-2).ToString("O"));
        var toStr = Uri.EscapeDataString(baseTime.ToString("O"));
        var resTime = await admin.GetFromJsonAsync<PagedResult<AuditLogListItem>>($"{BaseUrl}?fromDate={fromStr}&toDate={toStr}&action=TestTargetAction");
        Assert.NotNull(resTime);
        Assert.Contains(resTime.Items, i => i.Id == targetLog.Id);
        Assert.DoesNotContain(resTime.Items, i => i.Id == otherLog.Id);

        // 6. Xem chi tiết bản ghi bao gồm JSONB diff
        var detail = await admin.GetFromJsonAsync<AuditLogDetails>($"{BaseUrl}/{targetLog.Id}");
        Assert.NotNull(detail);
        Assert.Equal(targetLog.Id, detail.Id);
        Assert.Equal("TestTargetAction", detail.Action);
        Assert.Equal(uniqueCode, detail.EntityCode);
        Assert.NotNull(detail.ChangesJson);
        using var jsonDoc = JsonDocument.Parse(detail.ChangesJson);
        var statusProp = jsonDoc.RootElement.GetProperty("status");
        Assert.Equal("Draft", statusProp.GetProperty("old").GetString());
        Assert.Equal("Approved", statusProp.GetProperty("new").GetString());
        Assert.Equal("Draft", detail.StatusBefore);
        Assert.Equal("Approved", detail.StatusAfter);
        Assert.Equal("Ghi chú kiểm thử tìm kiếm", detail.Note);
    }
}
