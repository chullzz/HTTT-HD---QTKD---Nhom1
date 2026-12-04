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

namespace Qtkd.Api.Tests.Contracts;

/// <summary>Test cho TASK-39 / PB-17 "Sửa hợp đồng chưa duyệt": mỗi điều kiện nghiệm thu có ít nhất một test.</summary>
[Collection(ApiCollection.Name)]
public class UpdateContractTests(RealContractApiFactory api) : IAsyncLifetime
{
    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-update-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;

    private static readonly Guid VanBinh = IdentitySeed.Users.VanBinh.Id;

    private static readonly Guid QuocMinh = IdentitySeed.Users.QuocMinh.Id;

    private static int _taxCode = 850000000;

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

    // N1: sửa được ở Nháp; trạng thái giữ nguyên, phiên bản nội dung và Version tăng 1.
    [Fact]
    public async Task Draft_creation_and_edit_record_actor_and_content_changes()
    {
        var contract = await CreateDraftAsync();
        using var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Audited contract edit"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = Factory.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Qtkd.Api.System.SystemAuditLog>()
            .Where(log => log.EntityId == contract.Id).ToListAsync();
        Assert.Contains(logs, log => log.Action == "CreateContract" && log.UserId == MinhAnh && log.EntityCode == contract.Code);
        var edited = Assert.Single(logs, log => log.Action == "UpdateContract");
        Assert.Equal(MinhAnh, edited.UserId);
        Assert.Equal("Draft", edited.StatusBefore);
        Assert.Equal("Draft", edited.StatusAfter);
        using var changes = JsonDocument.Parse(edited.ChangesJson!);
        Assert.Equal("Audited contract edit", changes.RootElement.GetProperty("after").GetProperty("name").GetString());
        Assert.NotEqual("Audited contract edit", changes.RootElement.GetProperty("before").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Update_draft_saves_content_keeps_status_and_bumps_versions()
    {
        var contract = await CreateDraftAsync();

        var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Tên đã sửa", value: "2000000000"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.NotNull(updated);
        Assert.Equal("Tên đã sửa", updated.Name);
        Assert.Equal(2_000_000_000m, updated.Value);
        Assert.Equal("Draft", updated.Status);
        Assert.Equal(contract.Version + 1, updated.Version);
        Assert.Equal(contract.ContentVersion + 1, updated.ContentVersion);
        Assert.Equal(contract.Customer.Id, updated.Customer.Id);
    }

    // N1: sửa được ở Yêu cầu sửa; chi tiết kèm góp ý của người duyệt (UC-15 bước 3).
    [Fact]
    public async Task Update_revision_requested_contract_succeeds_and_detail_shows_reviewer_comment()
    {
        var contract = await CreateDraftAsync(withAttachment: true);
        Assert.Equal(HttpStatusCode.OK, (await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", null)).StatusCode);

        Guid instanceId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            instanceId = await db.Set<ApprovalInstance>()
                .Where(i => i.DocumentId == contract.Id && i.Status == ApprovalInstanceStatus.Running)
                .Select(i => i.Id)
                .SingleAsync();
        }

        var decision = await Client(QuocMinh).PostAsJsonAsync(
            $"/api/v1/approvals/{instanceId}/decision",
            new ApprovalDecisionRequest("RequestRevision", "Bổ sung điều khoản phạt."));
        Assert.Equal(HttpStatusCode.NoContent, decision.StatusCode);

        var detail = await Client(MinhAnh).GetFromJsonAsync<ContractDetail>($"/api/v1/contracts/{contract.Id}");
        Assert.NotNull(detail);
        Assert.Equal("RevisionRequested", detail.Status);
        Assert.Equal("Bổ sung điều khoản phạt.", detail.RevisionReason);

        var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(detail.Version, name: "Đã bổ sung điều khoản phạt"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.Equal("RevisionRequested", updated!.Status);
        Assert.Equal("Đã bổ sung điều khoản phạt", updated.Name);
    }

    // N1: các trạng thái khác Nháp/Yêu cầu sửa không sửa được, dữ liệu giữ nguyên.
    [Theory]
    [InlineData(ContractStatus.PendingApproval)]
    [InlineData(ContractStatus.Rejected)]
    [InlineData(ContractStatus.Cancelled)]
    [InlineData(ContractStatus.Expired)]
    public async Task Update_is_refused_outside_draft_and_revision_requested(ContractStatus status)
    {
        var contract = await CreateDraftAsync();
        await SetStatusAsync(contract.Id, status);

        var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Không được lưu"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await ReadJsonAsync(response);
        Assert.Equal("StatusNotEditable", problem.GetProperty("reason").GetString());
        Assert.Equal(status.ToString(), problem.GetProperty("currentStatus").GetString());
        Assert.False(problem.TryGetProperty("suggestion", out _));
        Assert.Equal(contract.Name, (await LoadAsync(contract.Id)).Name);
    }

    // N2: Đã duyệt (và Hiệu lực) không sửa được, được hướng dẫn tạo phụ lục.
    [Theory]
    [InlineData(ContractStatus.Approved)]
    [InlineData(ContractStatus.Active)]
    public async Task Update_of_approved_contract_is_refused_with_addendum_guidance(ContractStatus status)
    {
        var contract = await CreateDraftAsync();
        await SetStatusAsync(contract.Id, status);

        var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Không được lưu"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await ReadJsonAsync(response);
        Assert.Equal("CreateAddendum", problem.GetProperty("suggestion").GetString());
        Assert.Contains("phụ lục", problem.GetProperty("detail").GetString());
        Assert.Equal(contract.Name, (await LoadAsync(contract.Id)).Name);
    }

    // N3: lưu bằng version cũ (người khác đã lưu trước) thì 409, không ghi đè.
    [Fact]
    public async Task Update_with_stale_version_is_refused_and_keeps_the_earlier_save()
    {
        var contract = await CreateDraftAsync();
        var first = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Lần lưu thứ nhất"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Lần lưu từ tab cũ"));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("VersionConflict", (await ReadJsonAsync(second)).GetProperty("reason").GetString());
        Assert.Equal("Lần lưu thứ nhất", (await LoadAsync(contract.Id)).Name);
    }

    // N3: hai lần lưu song song cùng version thì đúng một lần thành công.
    [Fact]
    public async Task Concurrent_updates_with_the_same_version_let_exactly_one_win()
    {
        var contract = await CreateDraftAsync();

        var responses = await Task.WhenAll(
            Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Tab A")),
            Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Tab B")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var saved = await LoadAsync(contract.Id);
        Assert.Equal(contract.Version + 1, saved.Version);
        Assert.Equal(contract.ContentVersion + 1, saved.ContentVersion);
    }

    // N3: đổi trạng thái (Gửi duyệt) cũng tăng Version, form mở từ trước không lưu đè được.
    [Fact]
    public async Task Submitting_bumps_version_so_a_form_opened_before_cannot_overwrite()
    {
        var contract = await CreateDraftAsync(withAttachment: true);

        Assert.Equal(HttpStatusCode.OK, (await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contract.Id}/submit", null)).StatusCode);

        Assert.True((await LoadAsync(contract.Id)).Version > contract.Version);
    }

    [Fact]
    public async Task Update_by_someone_other_than_the_owner_is_forbidden()
    {
        var contract = await CreateDraftAsync();

        var response = await Client(VanBinh).PutAsync($"/api/v1/contracts/{contract.Id}", UpdateForm(contract.Version, name: "Người khác sửa"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(contract.Name, (await LoadAsync(contract.Id)).Name);
    }

    // UC-15 A5: dữ liệu kiểm tra như UC-02; thiếu version cũng là lỗi nhập.
    [Fact]
    public async Task Update_with_invalid_data_returns_field_errors_and_changes_nothing()
    {
        var contract = await CreateDraftAsync();

        var response = await Client(MinhAnh).PutAsync(
            $"/api/v1/contracts/{contract.Id}",
            UpdateForm(version: null, startDate: "2027-12-31", endDate: "2027-01-01", value: "0"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("startDate", out _));
        Assert.True(errors.TryGetProperty("value", out _));
        Assert.True(errors.TryGetProperty("version", out _));
        Assert.Equal(contract.Version, (await LoadAsync(contract.Id)).Version);
    }

    [Fact]
    public async Task Update_can_add_new_files_and_remove_old_ones()
    {
        var contract = await CreateDraftAsync(withAttachment: true);
        var old = Assert.Single(contract.Attachments);

        var form = UpdateForm(contract.Version);
        form.Add(new StringContent(old.Id.ToString()), "removedAttachmentIds");
        AddFile(form, "phu-luc-gia.pdf");

        var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{contract.Id}", form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<ContractDetail>();
        var attachment = Assert.Single(updated!.Attachments);
        Assert.Equal("phu-luc-gia.pdf", attachment.FileName);
    }

    private static MultipartFormDataContent UpdateForm(
        int? version,
        string name = "Hợp đồng vận chuyển",
        string startDate = "2026-12-01",
        string endDate = "2027-11-30",
        string value = "1500000000")
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(name), "name" },
            { new StringContent(startDate), "startDate" },
            { new StringContent(endDate), "endDate" },
            { new StringContent(value), "value" },
            { new StringContent("VND"), "currency" },
            { new StringContent("Thanh toán trong 30 ngày"), "paymentTerms" },
            { new StringContent("Dịch vụ vận chuyển container"), "serviceTerms" },
        };
        if (version is not null)
        {
            form.Add(new StringContent(version.Value.ToString()), "version");
        }

        return form;
    }

    private static void AddFile(MultipartFormDataContent form, string fileName)
    {
        var file = new ByteArrayContent("test content"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "files", fileName);
    }

    private async Task<ContractDetail> CreateDraftAsync(bool withAttachment = false)
    {
        var form = UpdateForm(version: null, name: "Hợp đồng gốc " + Guid.NewGuid().ToString("N")[..8]);
        form.Add(new StringContent(_customerId.ToString()), "customerId");
        if (withAttachment)
        {
            AddFile(form, "hop-dong-scan.pdf");
        }

        var response = await Client(MinhAnh).PostAsync("/api/v1/contracts", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
    }

    /// <summary>Chỉ để dựng dữ liệu: các trạng thái này chưa có API chuyển tới (Hiệu lực, Hủy, Hết hạn).</summary>
    private async Task SetStatusAsync(Guid contractId, ContractStatus status)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Set<Contract>()
            .Where(c => c.Id == contractId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Status, status));
    }

    private async Task<Contract> LoadAsync(Guid contractId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement;

    private HttpClient Client(Guid userId)
    {
        return Factory.CreateClientAs(userId);
    }

    private async Task<Guid> CreateCustomerAsync()
    {
        var taxCode = Interlocked.Increment(ref _taxCode).ToString("D10");
        var response = await Client(MinhAnh).PostAsJsonAsync("/api/v1/customers", new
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
        return (await ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }
}
