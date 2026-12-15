using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Contracts;

/// <summary>Test cho TASK-58 / PB-27 "Tạo phụ lục hợp đồng" (UC-25, ADR 0014).</summary>
[Collection(ApiCollection.Name)]
public class CreateAddendumTests(RealContractApiFactory api) : IAsyncLifetime
{
    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-addendum-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;

    private static readonly Guid VanBinh = IdentitySeed.Users.VanBinh.Id;

    private static readonly Guid ThuHa = IdentitySeed.Users.ThuHa.Id;

    private static int _taxCode = 860000000;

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

    [Theory]
    [InlineData(ContractStatus.Approved)]
    [InlineData(ContractStatus.Active)]
    public async Task Approved_or_active_contract_gets_draft_addendum_and_stays_unchanged(ContractStatus status)
    {
        var parent = await SeedParentAsync(status);

        var response = await PostAsync(parent.Id, AddendumForm(["Term", "PaymentTerms"], newEndDate: "2028-06-30", newPaymentTerms: "Thanh toán trong 45 ngày", file: "phu-luc.pdf"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var addendum = (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
        Assert.True(addendum.IsAddendum);
        Assert.Equal("Draft", addendum.Status);
        Assert.Equal(parent.Code + "-PL01", addendum.Code);
        Assert.Equal(new ContractRef(parent.Id, parent.Code), addendum.ParentContract);
        Assert.Equal(["Term", "PaymentTerms"], addendum.ChangeTypes);
        Assert.Equal(new DateOnly(2027, 3, 1), addendum.StartDate);
        Assert.Equal(new DateOnly(2028, 6, 30), addendum.EndDate);
        Assert.Equal("Thanh toán trong 45 ngày", addendum.PaymentTerms);
        Assert.Equal("Gia hạn và đổi hạn thanh toán", addendum.ServiceTerms);
        Assert.Equal(parent.CustomerId, addendum.Customer.Id);
        Assert.Equal("phu-luc.pdf", Assert.Single(addendum.Attachments).FileName);

        var stored = await LoadAsync(addendum.Id);
        Assert.Equal(DocumentTypeSeed.Addendum.Id, stored.DocumentTypeId);
        var after = await LoadAsync(parent.Id);
        Assert.Equivalent(parent, after, strict: true);
    }

    [Theory]
    [InlineData(ContractStatus.Draft)]
    [InlineData(ContractStatus.RevisionRequested)]
    [InlineData(ContractStatus.PendingApproval)]
    [InlineData(ContractStatus.Rejected)]
    [InlineData(ContractStatus.Cancelled)]
    [InlineData(ContractStatus.Expired)]
    public async Task Addendum_is_refused_unless_contract_is_approved_or_active(ContractStatus status)
    {
        var parent = await SeedParentAsync(status);

        var response = await PostAsync(parent.Id, AddendumForm(["UnitPrice"]));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(status.ToString(), (await ReadJsonAsync(response)).GetProperty("currentStatus").GetString());
        Assert.Equal(0, await CountAddendaAsync(parent.Id));
    }

    [Fact]
    public async Task Codes_are_numbered_per_parent_and_parent_detail_lists_addenda()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(parent.Id, AddendumForm(["UnitPrice"]))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(parent.Id, AddendumForm(["AddService"]))).StatusCode);

        var detail = (await Client(MinhAnh).GetFromJsonAsync<ContractDetail>($"/api/v1/contracts/{parent.Id}"))!;
        Assert.False(detail.IsAddendum);
        Assert.Equal([parent.Code + "-PL01", parent.Code + "-PL02"], detail.Addenda!.Select(a => a.Code));
        Assert.All(detail.Addenda!, a => Assert.Equal("Draft", a.Status));
    }

    [Theory]
    [InlineData(new string[0], "changeTypes")]
    [InlineData(new[] { "Price" }, "changeTypes")]
    public async Task Change_type_must_be_chosen_from_the_list(string[] changeTypes, string field)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);

        var response = await PostAsync(parent.Id, AddendumForm(changeTypes));

        await AssertFieldErrorAsync(response, field);
    }

    [Theory]
    [InlineData("content", "", "2027-03-01", null, null)]
    [InlineData("effectiveDate", "Nội dung", "", null, null)]
    [InlineData("effectiveDate", "Nội dung", "2026-12-31", null, null)] // trước ngày hiệu lực hợp đồng gốc
    [InlineData("effectiveDate", "Nội dung", "2027-12-01", null, null)] // sau ngày kết thúc hợp đồng gốc
    [InlineData("newEndDate", "Nội dung", "2027-03-01", "", null)]
    [InlineData("newEndDate", "Nội dung", "2027-03-01", "2027-11-30", null)] // không sau ngày kết thúc hiện tại
    [InlineData("newPaymentTerms", "Nội dung", "2027-03-01", null, " ")]
    public async Task Invalid_input_returns_field_error_and_creates_nothing(
        string field, string content, string effectiveDate, string? newEndDate, string? newPaymentTerms)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        string[] changeTypes = newEndDate is not null ? ["Term"] : newPaymentTerms is not null ? ["PaymentTerms"] : ["UnitPrice"];

        var response = await PostAsync(parent.Id, AddendumForm(changeTypes, content, effectiveDate, newEndDate, newPaymentTerms));

        await AssertFieldErrorAsync(response, field);
        Assert.Equal(0, await CountAddendaAsync(parent.Id));
    }

    [Fact]
    public async Task Extension_allows_effective_date_within_the_new_term()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);

        var response = await PostAsync(parent.Id, AddendumForm(["Term"], effectiveDate: "2027-12-01", newEndDate: "2028-11-30"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_file_is_rejected()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);

        var response = await PostAsync(parent.Id, AddendumForm(["UnitPrice"], file: "virus.exe"));

        await AssertFieldErrorAsync(response, "files");
    }

    [Fact]
    public async Task Same_key_and_content_returns_the_first_addendum_without_duplicate()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var key = Guid.NewGuid();

        var first = await PostAsync(parent.Id, AddendumForm(["UnitPrice"], file: "bang-gia.pdf"), key);
        var replay = await PostAsync(parent.Id, AddendumForm(["UnitPrice"], file: "bang-gia.pdf"), key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(
            (await first.Content.ReadFromJsonAsync<ContractDetail>())!.Id,
            (await replay.Content.ReadFromJsonAsync<ContractDetail>())!.Id);
        Assert.Equal(1, await CountAddendaAsync(parent.Id));
    }

    [Fact]
    public async Task Same_key_with_other_content_is_refused()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(parent.Id, AddendumForm(["UnitPrice"]), key)).StatusCode);

        var response = await PostAsync(parent.Id, AddendumForm(["UnitPrice"], content: "Nội dung khác"), key);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, await CountAddendaAsync(parent.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public async Task Missing_or_invalid_key_is_refused(string? key)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/contracts/{parent.Id}/addenda") { Content = AddendumForm(["UnitPrice"]) };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        var response = await Client(MinhAnh).SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountAddendaAsync(parent.Id));
    }

    [Fact]
    public async Task Other_staff_cannot_see_contract_but_manager_can_add_addendum()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(parent.Id, AddendumForm(["UnitPrice"]), user: VanBinh)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(parent.Id, AddendumForm(["UnitPrice"]), user: ThuHa)).StatusCode);
    }

    [Fact]
    public async Task Addendum_cannot_be_parent_nor_edited_or_submitted_as_contract()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = (await (await PostAsync(parent.Id, AddendumForm(["UnitPrice"]))).Content.ReadFromJsonAsync<ContractDetail>())!;

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(addendum.Id, AddendumForm(["UnitPrice"]))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Client(MinhAnh).PostAsync($"/api/v1/contracts/{addendum.Id}/submit", null)).StatusCode);
        var update = new MultipartFormDataContent { { new StringContent(addendum.Version.ToString()), "version" } };
        Assert.Equal(HttpStatusCode.Conflict, (await Client(MinhAnh).PutAsync($"/api/v1/contracts/{addendum.Id}", update)).StatusCode);
        Assert.Equal("Draft", (await LoadAsync(addendum.Id)).Status.ToString());
    }

    [Fact]
    public async Task Creation_is_audited_once()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = (await (await PostAsync(parent.Id, AddendumForm(["UnitPrice"]))).Content.ReadFromJsonAsync<ContractDetail>())!;

        using var scope = Factory.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
            .Where(log => log.EntityId == addendum.Id).ToListAsync();
        var log = Assert.Single(logs);
        Assert.Equal("CreateAddendum", log.Action);
        Assert.Equal(MinhAnh, log.UserId);
        Assert.Equal(addendum.Code, log.EntityCode);
        Assert.Equal("Draft", log.StatusAfter);
    }

    private static MultipartFormDataContent AddendumForm(
        string[] changeTypes,
        string content = "Gia hạn và đổi hạn thanh toán",
        string effectiveDate = "2027-03-01",
        string? newEndDate = null,
        string? newPaymentTerms = null,
        string? file = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(content), "content" },
            { new StringContent(effectiveDate), "effectiveDate" },
        };
        foreach (var type in changeTypes)
        {
            form.Add(new StringContent(type), "changeTypes");
        }

        if (newEndDate is not null)
        {
            form.Add(new StringContent(newEndDate), "newEndDate");
        }

        if (newPaymentTerms is not null)
        {
            form.Add(new StringContent(newPaymentTerms), "newPaymentTerms");
        }

        if (file is not null)
        {
            var bytes = new ByteArrayContent("addendum content"u8.ToArray());
            bytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(bytes, "files", file);
        }

        return form;
    }

    private Task<HttpResponseMessage> PostAsync(Guid contractId, MultipartFormDataContent form, Guid? key = null, Guid? user = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/contracts/{contractId}/addenda") { Content = form };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return Client(user ?? MinhAnh).SendAsync(request);
    }

    private static async Task AssertFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty(field, out _), $"Thiếu lỗi cho ô {field}");
    }

    /// <summary>Hợp đồng gốc 2027-01-01 đến 2027-11-30 của MinhAnh, dựng thẳng trong DB ở trạng thái cần thử.</summary>
    private async Task<Contract> SeedParentAsync(ContractStatus status)
    {
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = "HD-T58-" + Guid.NewGuid().ToString("N")[..10],
            CustomerId = _customerId,
            Name = "Hợp đồng gốc phụ lục",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Status = status,
            EffectiveDate = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ExpiryDate = new DateTimeOffset(2027, 11, 30, 0, 0, 0, TimeSpan.Zero),
            ContractValue = 1_500_000_000m,
            PaymentTerms = "Thanh toán trong 30 ngày",
            ServiceTerms = "Dịch vụ vận chuyển container",
            CreatedBy = MinhAnh,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Add(contract);
        await db.SaveChangesAsync();
        return await LoadAsync(contract.Id);
    }

    private async Task<Contract> LoadAsync(Guid contractId)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
    }

    private async Task<int> CountAddendaAsync(Guid parentId)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().CountAsync(c => c.ParentContractId == parentId);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement;

    private HttpClient Client(Guid userId) => Factory.CreateClientAs(userId);

    private async Task<Guid> CreateCustomerAsync()
    {
        var taxCode = Interlocked.Increment(ref _taxCode).ToString("D10");
        var response = await Client(MinhAnh).PostAsJsonAsync("/api/v1/customers", new
        {
            Name = "Công ty TNHH Phụ lục " + taxCode,
            TaxCode = taxCode,
            Address = "123 Đường Cảng, Q.4, TP.HCM",
            Representative = "Trần Đại Diện",
            ContactPerson = "Lê Liên Hệ",
            Phone = "0901234567",
            Email = "contact@" + taxCode + ".local",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }
}
