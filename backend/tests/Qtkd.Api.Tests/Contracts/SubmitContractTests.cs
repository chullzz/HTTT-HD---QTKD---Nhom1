using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Contracts;

/// <summary>
/// Test cho TASK-08 / PB-03: Gửi hợp đồng đến bộ phận Pháp chế để phê duyệt.
/// Kiểm tra tính đầy đủ và hợp lệ CTR-02, ngăn chặn gửi trùng (idempotent),
/// tích hợp khung phê duyệt dùng chung và phân quyền người gửi.
/// </summary>
[Collection(ApiCollection.Name)]
public class SubmitContractTests(RealContractApiFactory api) : IAsyncLifetime
{
    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-submit-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;
    private static readonly Guid VanBinh = IdentitySeed.Users.VanBinh.Id;

    private static Guid _activeCustomerId;
    private static Guid _suspendedCustomerId;

    private WebApplicationFactory<Program> Factory => LazyInitializer.EnsureInitialized(
        ref _factory,
        () => api.WithWebHostBuilder(builder => builder.UseSetting("Storage:RootPath", StorageRoot)));

    public async Task InitializeAsync()
    {
        if (_activeCustomerId != Guid.Empty)
        {
            return;
        }

        _activeCustomerId = await CreateCustomerAsync();
        _suspendedCustomerId = await CreateCustomerAsync();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Set<Customer>()
            .Where(c => c.Id == _suspendedCustomerId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Status, CustomerStatus.Suspended));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Submit_valid_draft_contract_succeeds_and_creates_approval_instance()
    {
        var contract = await CreateDraftContractAsync(withAttachment: true);

        var response = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var submitted = await response.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.NotNull(submitted);
        Assert.Equal("PendingApproval", submitted.Status);

        // Kiểm tra database: hợp đồng chuyển PendingApproval và có Lượt duyệt đang chạy
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var dbContract = await db.Set<Contract>().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal(ContractStatus.PendingApproval, dbContract.Status);

        var instance = await db.Set<ApprovalInstance>()
            .Include(i => i.Steps)
            .ThenInclude(s => s.Approvers)
            .SingleOrDefaultAsync(i => i.DocumentType == ApprovalSeed.ContractDocumentType && i.DocumentId == contract.Id);

        Assert.NotNull(instance);
        Assert.Equal(ApprovalInstanceStatus.Running, instance.Status);
        Assert.Equal(MinhAnh, instance.SubmittedByUserId);

        // Bước 1 là Pháp chế đang InProgress
        var step1 = instance.Steps.Single(s => s.OrderNo == 1);
        Assert.Equal(ApprovalStepStatus.InProgress, step1.Status);
        var expectedLegalApproverIds = await db.Set<User>()
            .Where(u => u.Role.Code == IdentitySeed.Roles.NhanVienPhapChe.Code && u.Id != MinhAnh)
            .Select(u => u.Id)
            .Order()
            .ToArrayAsync();
        Assert.Equal(expectedLegalApproverIds, step1.Approvers.Select(a => a.UserId).Order().ToArray());

        // Bước 2 là Ban Giám đốc đang Pending
        var step2 = instance.Steps.Single(s => s.OrderNo == 2);
        Assert.Equal(ApprovalStepStatus.Pending, step2.Status);
    }

    [Fact]
    public async Task Submit_twice_by_same_owner_is_idempotent_and_creates_only_one_instance()
    {
        var contract = await CreateDraftContractAsync(withAttachment: true);

        var first = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // Gửi lại lần 2 (ngăn chặn gửi trùng lặp / idempotent)
        var second = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var instancesCount = await db.Set<ApprovalInstance>()
            .CountAsync(i => i.DocumentType == ApprovalSeed.ContractDocumentType && i.DocumentId == contract.Id);
        Assert.Equal(1, instancesCount);
    }

    [Fact]
    public async Task Resubmit_pending_contract_returns_existing_approval_when_customer_is_suspended()
    {
        var contract = await CreateDraftContractAsync(withAttachment: true);

        var first = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<Contract>()
                .Where(c => c.Id == contract.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.CustomerId, _suspendedCustomerId));
        }

        var retry = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);

        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var submitted = await retry.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.NotNull(submitted);
        Assert.Equal("PendingApproval", submitted.Status);
    }

    [Fact]
    public async Task Submit_by_non_owner_returns_forbidden()
    {
        var contract = await CreateDraftContractAsync(withAttachment: true);

        // Văn Bình không phải là người phụ trách hợp đồng này (Minh Anh tạo)
        var response = await Client(VanBinh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Submit_contract_without_attachments_fails_CTR02_validation()
    {
        var contract = await CreateDraftContractAsync(withAttachment: false);

        var response = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.True(problem.Errors.ContainsKey("files"));
        Assert.Contains("tệp đính kèm", problem.Errors["files"][0]);

        // Trạng thái hợp đồng vẫn là Draft
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var dbContract = await db.Set<Contract>().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal(ContractStatus.Draft, dbContract.Status);
    }

    [Fact]
    public async Task Submit_contract_with_suspended_customer_fails_CTR02_validation()
    {
        var contract = await CreateDraftContractAsync(withAttachment: true);

        // Đổi khách hàng của hợp đồng sang khách hàng tạm ngưng
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<Contract>()
                .Where(c => c.Id == contract.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.CustomerId, _suspendedCustomerId));
        }

        var response = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.True(problem.Errors.ContainsKey("customerId"));
        Assert.Contains("tạm ngưng", problem.Errors["customerId"][0]);
    }

    [Fact]
    public async Task Submit_contract_with_missing_dates_fails_validation()
    {
        var contract = await CreateDraftContractAsync(withAttachment: true);

        // Hợp đồng có thể lưu thiếu ngày, nhưng không đủ điều kiện gửi duyệt.
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<Contract>()
                .Where(c => c.Id == contract.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.EffectiveDate, (DateTimeOffset?)null));
        }

        var response = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.True(problem.Errors.ContainsKey("startDate"));
    }

    [Fact]
    public async Task Submit_rejected_contract_returns_conflict()
    {
        var contract = await CreateDraftContractAsync(withAttachment: true);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<Contract>()
                .Where(c => c.Id == contract.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, ContractStatus.Rejected));
        }

        var response = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Submit_revision_requested_contract_succeeds()
    {
        var contract = await CreateDraftContractAsync(withAttachment: true);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<Contract>()
                .Where(c => c.Id == contract.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, ContractStatus.RevisionRequested));
        }

        var response = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var submitted = await response.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.NotNull(submitted);
        Assert.Equal("PendingApproval", submitted.Status);
    }

    private HttpClient Client(Guid userId)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add(DevUserAuthenticationHandler.HeaderName, userId.ToString());
        return client;
    }

    private async Task<ContractDetail> CreateDraftContractAsync(bool withAttachment)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Hợp đồng thử nghiệm trình duyệt"), "name");
        form.Add(new StringContent(_activeCustomerId.ToString()), "customerId");
        form.Add(new StringContent("2026-11-01"), "startDate");
        form.Add(new StringContent("2027-10-31"), "endDate");
        form.Add(new StringContent("1500000000"), "value");
        form.Add(new StringContent("VND"), "currency");
        form.Add(new StringContent("Thanh toán trong 30 ngày"), "paymentTerms");
        form.Add(new StringContent("Dịch vụ vận chuyển container"), "serviceTerms");

        if (withAttachment)
        {
            var file = new ByteArrayContent("test content"u8.ToArray());
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "files", "hop-dong-scan.pdf");
        }

        var response = await Client(MinhAnh).PostAsync("/api/v1/contracts", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.NotNull(created);
        return created;
    }

    private static int _taxCodeCounter = 820000000;

    private async Task<Guid> CreateCustomerAsync()
    {
        var taxCode = Interlocked.Increment(ref _taxCodeCounter).ToString("D10");
        var client = Client(MinhAnh);
        var response = await client.PostAsJsonAsync("/api/v1/customers", new
        {
            Name = "Công ty TNHH Vận tải " + taxCode,
            TaxCode = taxCode,
            Address = "123 Đường Cảng, Q.4, TP.HCM",
            Representative = "Trần Đại Diện",
            ContactPerson = "Lê Liên Hệ",
            Phone = "0901234567",
            Email = "contact@" + taxCode + ".local",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var doc = await response.Content.ReadFromJsonAsync<global::System.Text.Json.JsonDocument>();
        return doc!.RootElement.GetProperty("id").GetGuid();
    }
}
