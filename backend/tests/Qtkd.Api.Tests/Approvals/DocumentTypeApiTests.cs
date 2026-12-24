using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Approvals;

// TASK-53 (PB-14, UC-12): khai báo Loại hồ sơ.
[Collection(ApiCollection.Name)]
public class DocumentTypeApiTests(ApiFactory api)
{
    private const string Url = "/api/v1/document-types";

    private HttpClient Admin() => api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);

    private static DocumentTypeInput NewInput() => new(
        $"Type{Guid.NewGuid():N}"[..20],
        "Phụ lục hợp đồng",
        Guid.NewGuid().ToString("N")[..8],
        [" Số hợp đồng gốc ", "Số hợp đồng gốc", ""],
        ["Bản scan phụ lục"],
        RejectionBehavior.Terminate,
        "Active",
        null);

    [Fact]
    public async Task List_shows_seed_document_types_with_their_active_workflow()
    {
        using var client = Admin();

        var types = (await client.GetFromJsonAsync<List<DocumentTypeDetails>>(Url))!;

        var contract = types.Single(t => t.Code == ApprovalSeed.ContractDocumentType);
        Assert.Equal(RejectionBehavior.Terminate, contract.RejectionBehavior);
        Assert.NotNull(contract.ActiveWorkflow);
        Assert.True(contract.IsCodeLocked);
        Assert.Equal(RejectionBehavior.AllowResubmit, types.Single(t => t.Code == ApprovalSeed.PriceListDocumentType).RejectionBehavior);
        Assert.NotNull(types.Single(t => t.Code == DocumentTypeSeed.PaymentSheet.Code).ActiveWorkflow);
    }

    [Fact]
    public async Task Admin_creates_and_updates_a_document_type_and_the_change_is_audited()
    {
        using var client = Admin();
        var input = NewInput();

        using var created = await client.PostAsJsonAsync(Url, input);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var type = (await created.Content.ReadFromJsonAsync<DocumentTypeDetails>())!;
        Assert.Equal(input.NumberPrefix!.ToUpperInvariant(), type.NumberPrefix);
        Assert.Equal(["Số hợp đồng gốc"], type.RequiredFields);
        Assert.Equal(["Bản scan phụ lục"], type.RequiredAttachments);
        Assert.Equal(RejectionBehavior.Terminate, type.RejectionBehavior);
        Assert.Null(type.ActiveWorkflow); // A7: chưa có Quy trình phê duyệt đang kích hoạt
        Assert.False(type.IsCodeLocked);

        var changed = input with
        {
            Code = $"{input.Code}_V2",
            Name = "Phụ lục",
            RequiredAttachments = ["Bản scan phụ lục", "Biên bản thỏa thuận"],
            RejectionBehavior = RejectionBehavior.AllowResubmit,
            Status = "Inactive",
            Version = type.Version,
        };
        using var updated = await client.PutAsJsonAsync($"{Url}/{type.Id}", changed);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var saved = (await client.GetFromJsonAsync<DocumentTypeDetails>($"{Url}/{type.Id}"))!;
        Assert.Equal((changed.Code, "Phụ lục", RejectionBehavior.AllowResubmit, "Inactive", type.Version + 1),
            (saved.Code, saved.Name, saved.RejectionBehavior, saved.Status, saved.Version));
        Assert.Equal(["Bản scan phụ lục", "Biên bản thỏa thuận"], saved.RequiredAttachments);

        // Sửa bằng phiên bản cũ: người khác vừa cập nhật.
        using var stale = await client.PutAsJsonAsync($"{Url}/{type.Id}", changed with { Name = "Sửa đè" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var scope = api.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
            .CountAsync(l => l.EntityId == type.Id);
        Assert.Equal(2, logs);
    }

    [Fact]
    public async Task Invalid_or_duplicate_input_is_rejected_with_field_errors()
    {
        using var client = Admin();

        using var missing = await client.PostAsJsonAsync(Url, NewInput() with { Code = " ", Name = "", Status = "Unknown" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var body = await missing.Content.ReadAsStringAsync();
        Assert.Contains("\"code\"", body);
        Assert.Contains("\"name\"", body);
        Assert.Contains("\"status\"", body);

        using var duplicateCode = await client.PostAsJsonAsync(Url, NewInput() with { Code = ApprovalSeed.ContractDocumentType });
        Assert.Equal(HttpStatusCode.Conflict, duplicateCode.StatusCode);

        using var duplicatePrefix = await client.PostAsJsonAsync(Url, NewInput() with { NumberPrefix = "hd" });
        Assert.Equal(HttpStatusCode.Conflict, duplicatePrefix.StatusCode);
        Assert.Contains("numberPrefix", await duplicatePrefix.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Code_of_a_document_type_in_use_cannot_be_changed()
    {
        using var client = Admin();
        var contract = (await client.GetFromJsonAsync<DocumentTypeDetails>($"{Url}/{DocumentTypeSeed.Contract.Id}"))!;

        using var response = await client.PutAsJsonAsync($"{Url}/{contract.Id}", new DocumentTypeInput(
            "ContractRenamed", contract.Name, contract.NumberPrefix, contract.RequiredFields, contract.RequiredAttachments,
            contract.RejectionBehavior, contract.Status, contract.Version));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("document_type.code_locked", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Only_users_with_system_manage_permission_can_call_the_api()
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.GetAsync($"{Url}/{DocumentTypeSeed.Contract.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.PostAsJsonAsync(Url, NewInput())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.PutAsJsonAsync($"{Url}/{DocumentTypeSeed.Contract.Id}", NewInput())).StatusCode);

        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url)).StatusCode);
    }
}
