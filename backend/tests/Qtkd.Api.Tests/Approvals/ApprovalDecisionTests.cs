using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Tests.Contracts;

namespace Qtkd.Api.Tests.Approvals;

/// <summary>
/// Test cho TASK-10 / PB-05 "Pháp chế kiểm tra hợp đồng" qua API quyết định, trên PostgreSQL thật.
/// Dùng handler Hợp đồng thật và API Gửi duyệt của TASK-08 nên trạng thái Hợp đồng đổi như khi chạy app.
/// </summary>
[Collection(ApiCollection.Name)]
public class ApprovalDecisionTests(RealContractApiFactory api) : IAsyncLifetime
{
    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;
    private static readonly Guid QuocMinh = IdentitySeed.Users.QuocMinh.Id;
    private static readonly Guid ThiTrang = IdentitySeed.Users.ThiTrang.Id;
    private static readonly Guid DucHung = IdentitySeed.Users.DucHung.Id;

    // Dải mã số thuế riêng, không trùng các lớp test khác (74..., 81..., 82..., 83...).
    private static int _taxCode = 840000000;

    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-decision-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static Guid _customerId;

    private WebApplicationFactory<Program> Factory => LazyInitializer.EnsureInitialized(
        ref _factory,
        () => api.WithWebHostBuilder(builder => builder.UseSetting("Storage:RootPath", StorageRoot)));

    public async Task InitializeAsync()
    {
        if (_customerId == Guid.Empty)
        {
            _customerId = await CreateCustomerAsync();
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ---- Đồng ý → chuyển Ban Giám đốc ----

    [Fact]
    public async Task Legal_approve_without_a_comment_moves_the_contract_to_the_director()
    {
        var (contractId, instanceId) = await CreateAndSubmitAsync();

        var response = await DecideAsync(instanceId, QuocMinh, "Approve", reason: null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var instance = await LoadInstanceAsync(instanceId);
        Assert.Equal(ApprovalInstanceStatus.Running, instance.Status);
        var steps = instance.Steps.OrderBy(s => s.OrderNo).ToArray();
        Assert.Equal(ApprovalStepStatus.Completed, steps[0].Status);
        Assert.Equal(ApprovalAction.Approve, steps[0].Action);
        Assert.Equal(ApprovalStepStatus.InProgress, steps[1].Status);
        Assert.Contains(steps[1].Approvers, a => a.UserId == DucHung);
        Assert.Equal(ContractStatus.PendingApproval, await ContractStatusAsync(contractId));
    }

    // ---- Yêu cầu sửa → trả về Kinh doanh; Từ chối → kết thúc ----

    [Fact]
    public async Task Legal_request_revision_returns_the_contract_to_the_owner_with_the_reason()
    {
        var (contractId, instanceId) = await CreateAndSubmitAsync();

        var response = await DecideAsync(instanceId, QuocMinh, "RequestRevision", "  Thiếu điều khoản phạt.  ");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var instance = await LoadInstanceAsync(instanceId);
        Assert.Equal(ApprovalInstanceStatus.RevisionRequested, instance.Status);
        Assert.Equal("Thiếu điều khoản phạt.", instance.Steps.Single(s => s.OrderNo == 1).Reason);
        Assert.Equal(ContractStatus.RevisionRequested, await ContractStatusAsync(contractId));
    }

    [Fact]
    public async Task Legal_reject_ends_the_contract()
    {
        var (contractId, instanceId) = await CreateAndSubmitAsync();

        var response = await DecideAsync(instanceId, QuocMinh, "Reject", "Khách hàng đang tranh chấp công nợ.");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(ApprovalInstanceStatus.Rejected, (await LoadInstanceAsync(instanceId)).Status);
        Assert.Equal(ContractStatus.Rejected, await ContractStatusAsync(contractId));
    }

    // ---- Yêu cầu sửa và Từ chối bắt buộc lý do (APR-03) ----

    [Theory]
    [InlineData("RequestRevision", null)]
    [InlineData("RequestRevision", "")]
    [InlineData("Reject", "   ")]
    public async Task Request_revision_and_reject_without_a_reason_are_rejected_and_change_nothing(string decision, string? reason)
    {
        var (contractId, instanceId) = await CreateAndSubmitAsync();

        var response = await DecideAsync(instanceId, QuocMinh, decision, reason);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var instance = await LoadInstanceAsync(instanceId);
        Assert.Equal(ApprovalInstanceStatus.Running, instance.Status);
        Assert.Equal(ApprovalStepStatus.InProgress, instance.Steps.Single(s => s.OrderNo == 1).Status);
        Assert.Equal(ContractStatus.PendingApproval, await ContractStatusAsync(contractId));
    }

    // ---- Chỉ Người duyệt của bước hiện tại (APR-01, APR-02) ----

    [Fact]
    public async Task A_second_legal_approver_gets_a_conflict_after_the_step_was_processed()
    {
        var (_, instanceId) = await CreateAndSubmitAsync();
        await DecideAsync(instanceId, QuocMinh, "Approve", reason: null);

        var response = await DecideAsync(instanceId, ThiTrang, "Reject", "Không đồng ý.");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ApprovalInstanceStatus.Running, (await LoadInstanceAsync(instanceId)).Status);
    }

    [Fact]
    public async Task Concurrent_decisions_on_the_same_step_return_one_no_content_and_one_conflict()
    {
        var (_, instanceId) = await CreateAndSubmitAsync();

        var responses = await Task.WhenAll(
            DecideAsync(instanceId, QuocMinh, "Approve", reason: null),
            DecideAsync(instanceId, ThiTrang, "Approve", reason: null));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        var conflict = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var body = await conflict.Content.ReadAsStringAsync();
        Assert.Contains("Bước duyệt này đã được xử lý.", body);
    }

    [Theory]
    [MemberData(nameof(NonApproversOfTheLegalStep))]
    public async Task Users_who_are_not_approvers_of_the_legal_step_are_forbidden(Guid userId)
    {
        var (_, instanceId) = await CreateAndSubmitAsync();

        var response = await DecideAsync(instanceId, userId, "Approve", reason: null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    public static TheoryData<Guid> NonApproversOfTheLegalStep() => new() { DucHung, MinhAnh };

    [Theory]
    [InlineData("""{ "reason": "Thiếu điều khoản phạt." }""")]
    [InlineData("""{ "decision": null, "reason": "Thiếu điều khoản phạt." }""")]
    public async Task A_missing_or_null_decision_fails_model_validation_and_changes_nothing(string json)
    {
        var (contractId, instanceId) = await CreateAndSubmitAsync();

        var response = await Client(QuocMinh).PostAsync(
            $"/api/v1/approvals/{instanceId}/decision",
            new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        // Lỗi đến từ model validation ([ApiController] + Decision không nullable), không phải từ action.
        var problem = await response.Content.ReadFromJsonAsync<global::System.Text.Json.JsonDocument>();
        Assert.True(problem!.RootElement.GetProperty("errors").TryGetProperty("Decision", out _));
        var instance = await LoadInstanceAsync(instanceId);
        Assert.Equal(ApprovalStepStatus.InProgress, instance.Steps.Single(s => s.OrderNo == 1).Status);
        Assert.Equal(ContractStatus.PendingApproval, await ContractStatusAsync(contractId));
    }

    [Theory]
    [InlineData("999")]
    [InlineData("0")]
    [InlineData("Approved")]
    public async Task An_unknown_decision_is_a_bad_request(string decision)
    {
        var (_, instanceId) = await CreateAndSubmitAsync();

        var response = await DecideAsync(instanceId, QuocMinh, decision, reason: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_decision_name_is_case_insensitive()
    {
        var (contractId, instanceId) = await CreateAndSubmitAsync();

        var response = await DecideAsync(instanceId, QuocMinh, "reject", "Khách hàng đang tranh chấp công nợ.");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(ContractStatus.Rejected, await ContractStatusAsync(contractId));
    }

    [Fact]
    public async Task A_decision_on_an_unknown_instance_is_not_found()
    {
        var response = await DecideAsync(Guid.NewGuid(), QuocMinh, "Approve", reason: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---- Dựng dữ liệu ----

    private HttpClient Client(Guid userId)
    {
        return Factory.CreateClientAs(userId);
    }

    private Task<HttpResponseMessage> DecideAsync(Guid instanceId, Guid userId, string decision, string? reason) =>
        Client(userId).PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new { decision, reason });

    private async Task<Guid> CreateCustomerAsync()
    {
        var taxCode = Interlocked.Increment(ref _taxCode).ToString("D10");
        var response = await Client(MinhAnh).PostAsJsonAsync("/api/v1/customers", new
        {
            Name = "Công ty TNHH Quyết định " + taxCode,
            TaxCode = taxCode,
            Address = "12 Nguyễn Tất Thành, Q.4, TP.HCM",
            Representative = "Trần Đại Diện",
            ContactPerson = "Lê Liên Hệ",
            Phone = "0901234567",
            Email = "decision@" + taxCode + ".local",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<global::System.Text.Json.JsonDocument>();
        return created!.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<(Guid ContractId, Guid InstanceId)> CreateAndSubmitAsync()
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Hợp đồng vận chuyển container"), "name" },
            { new StringContent(_customerId.ToString()), "customerId" },
            { new StringContent("2026-11-01"), "startDate" },
            { new StringContent("2027-10-31"), "endDate" },
            { new StringContent("2400000000"), "value" },
            { new StringContent("VND"), "currency" },
            { new StringContent("Thanh toán trong 30 ngày."), "paymentTerms" },
            { new StringContent("Vận chuyển container nội địa."), "serviceTerms" },
        };
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("noi dung hop dong"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "files", "hop-dong.pdf");

        var created = await Client(MinhAnh).PostContractAsync(form);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var contractId = (await created.Content.ReadFromJsonAsync<ContractDetail>())!.Id;

        var submitted = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contractId}/submit", content: null);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        var instanceId = await WithDbAsync(db => db.Set<ApprovalInstance>()
            .Where(i => i.DocumentType == ApprovalSeed.ContractDocumentType && i.DocumentId == contractId)
            .Select(i => i.Id)
            .SingleAsync());
        return (contractId, instanceId);
    }

    private Task<ApprovalInstance> LoadInstanceAsync(Guid instanceId) =>
        WithDbAsync(db => db.Set<ApprovalInstance>()
            .AsNoTracking()
            .Include(i => i.Steps)
            .ThenInclude(s => s.Approvers)
            .SingleAsync(i => i.Id == instanceId));

    private Task<ContractStatus> ContractStatusAsync(Guid contractId) =>
        WithDbAsync(db => db.Set<Contract>().Where(c => c.Id == contractId).Select(c => c.Status).SingleAsync());

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
