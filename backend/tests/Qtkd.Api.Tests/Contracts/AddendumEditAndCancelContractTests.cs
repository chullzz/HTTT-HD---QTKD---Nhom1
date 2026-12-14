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

/// <summary>
/// Test cho TASK-59 / PB-28 "Sửa / hủy phụ lục chưa duyệt" và PB-21 "Hủy hợp đồng" (UC-26, UC-19, CTR-06, ADR 0005, ADR 0014).
/// </summary>
[Collection(ApiCollection.Name)]
public class AddendumEditAndCancelContractTests(RealContractApiFactory api) : IAsyncLifetime
{
    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-task59-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;

    private static readonly Guid VanBinh = IdentitySeed.Users.VanBinh.Id;

    private static int _taxCode = 870000000;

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
    [InlineData(ContractStatus.Draft)]
    [InlineData(ContractStatus.RevisionRequested)]
    public async Task Draft_or_revision_requested_addendum_can_be_edited_without_changing_parent(ContractStatus status)
    {
        var parent = await SeedContractAsync(ContractStatus.Active);
        var addendum = await SeedAddendumAsync(parent, status);

        using var form = AddendumUpdateForm(
            addendum.Version,
            ["Term", "PaymentTerms"],
            content: "Điều chỉnh gia hạn và thời hạn thanh toán sau rà soát",
            effectiveDate: "2027-04-01",
            newEndDate: "2028-09-30",
            newPaymentTerms: "Thanh toán trong 60 ngày",
            file: "phu-luc-sua.pdf");

        var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{addendum.Id}/addendum", form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
        Assert.Equal(status.ToString(), updated.Status);
        Assert.Equal(addendum.ContentVersion + 1, updated.ContentVersion);
        Assert.Equal(addendum.Version + 1, updated.Version);
        Assert.Equal(["Term", "PaymentTerms"], updated.ChangeTypes);
        Assert.Equal(new DateOnly(2027, 4, 1), updated.StartDate);
        Assert.Equal(new DateOnly(2028, 9, 30), updated.EndDate);
        Assert.Equal("Thanh toán trong 60 ngày", updated.PaymentTerms);
        Assert.Equal("Điều chỉnh gia hạn và thời hạn thanh toán sau rà soát", updated.ServiceTerms);
        Assert.Equal("phu-luc-sua.pdf", Assert.Single(updated.Attachments).FileName);

        var parentAfter = await LoadContractAsync(parent.Id);
        Assert.Equivalent(parent, parentAfter, strict: true);

        var audit = await LatestAuditAsync(addendum.Id, "UpdateAddendum");
        Assert.NotNull(audit);
        Assert.Equal(MinhAnh, audit!.UserId);
        Assert.Equal(status.ToString(), audit.StatusBefore);
        Assert.Equal(status.ToString(), audit.StatusAfter);
        Assert.NotNull(audit.ChangesJson);
        Assert.Contains("before", audit.ChangesJson);
        Assert.Contains("after", audit.ChangesJson);
    }

    [Theory]
    [InlineData(ContractStatus.PendingApproval)]
    [InlineData(ContractStatus.Approved)]
    [InlineData(ContractStatus.Active)]
    [InlineData(ContractStatus.Rejected)]
    [InlineData(ContractStatus.Expired)]
    [InlineData(ContractStatus.Cancelled)]
    public async Task Addendum_edit_is_refused_unless_draft_or_revision_requested(ContractStatus status)
    {
        var parent = await SeedContractAsync(ContractStatus.Active);
        var addendum = await SeedAddendumAsync(parent, status);

        using var form = AddendumUpdateForm(addendum.Version, ["UnitPrice"], content: "Cố sửa trái trạng thái");
        var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{addendum.Id}/addendum", form);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.Equal("StatusNotEditable", payload.GetProperty("reason").GetString());
        Assert.Equal(status.ToString(), payload.GetProperty("currentStatus").GetString());

        var stored = await LoadContractAsync(addendum.Id);
        Assert.Equal(addendum.ServiceTerms, stored.ServiceTerms);
        Assert.Equal(addendum.Version, stored.Version);
    }

    [Fact]
    public async Task Non_owner_cannot_edit_addendum()
    {
        var parent = await SeedContractAsync(ContractStatus.Active);
        var addendum = await SeedAddendumAsync(parent, ContractStatus.Draft);

        using var form = AddendumUpdateForm(addendum.Version, ["UnitPrice"], content: "Người khác sửa");
        var response = await Client(VanBinh).PutAsync($"/api/v1/contracts/{addendum.Id}/addendum", form);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Stale_version_on_addendum_edit_returns_conflict()
    {
        var parent = await SeedContractAsync(ContractStatus.Active);
        var addendum = await SeedAddendumAsync(parent, ContractStatus.Draft);

        using var form = AddendumUpdateForm(addendum.Version + 10, ["UnitPrice"], content: "Sửa với version cũ");
        var response = await Client(MinhAnh).PutAsync($"/api/v1/contracts/{addendum.Id}/addendum", form);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("VersionConflict", (await ReadJsonAsync(response)).GetProperty("reason").GetString());
    }

    [Theory]
    [InlineData(ContractStatus.Draft)]
    [InlineData(ContractStatus.RevisionRequested)]
    [InlineData(ContractStatus.Approved)]
    public async Task Cancelling_addendum_keeps_parent_unchanged_without_hard_delete_and_logs_reason(ContractStatus status)
    {
        var parent = await SeedContractAsync(ContractStatus.Active);
        var addendum = await SeedAddendumAsync(parent, status);
        var reason = "Khách hàng đổi phương án điều chỉnh";

        var response = await Client(MinhAnh).PostAsJsonAsync(
            $"/api/v1/contracts/{addendum.Id}/cancel",
            new { reason, version = addendum.Version });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cancelled = (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal(addendum.Version + 1, cancelled.Version);

        // Không xóa cứng: bản ghi phụ lục vẫn tồn tại trong DB với trạng thái Cancelled.
        var storedAddendum = await LoadContractAsync(addendum.Id);
        Assert.Equal(ContractStatus.Cancelled, storedAddendum.Status);

        // Hợp đồng gốc giữ nguyên trạng thái và toàn bộ thông tin.
        var parentAfter = await LoadContractAsync(parent.Id);
        Assert.Equivalent(parent, parentAfter, strict: true);

        // Nhật ký thao tác ghi nhận đầy đủ lý do hủy.
        var audit = await LatestAuditAsync(addendum.Id, "CancelAddendum");
        Assert.NotNull(audit);
        Assert.Equal(MinhAnh, audit!.UserId);
        Assert.Equal(status.ToString(), audit.StatusBefore);
        Assert.Equal("Cancelled", audit.StatusAfter);
        Assert.Equal(reason, audit.Note);
    }

    [Fact]
    public async Task Active_contract_cannot_be_hard_deleted_and_cancels_to_cancelled_with_audit_log_and_outbox()
    {
        var contract = await SeedContractAsync(ContractStatus.Active);

        // Không có endpoint xóa cứng hợp đồng (CTR-06).
        var deleteResponse = await Client(MinhAnh).DeleteAsync($"/api/v1/contracts/{contract.Id}");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, deleteResponse.StatusCode);

        var reason = "Hai bên thống nhất chấm dứt hợp đồng trước hạn";
        var cancelResponse = await Client(MinhAnh).PostAsJsonAsync(
            $"/api/v1/contracts/{contract.Id}/cancel",
            new { reason, version = contract.Version });

        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        var cancelled = (await cancelResponse.Content.ReadFromJsonAsync<ContractDetail>())!;
        Assert.Equal("Cancelled", cancelled.Status);

        // Không xóa cứng: bản ghi hợp đồng vẫn còn trong DB.
        var stored = await LoadContractAsync(contract.Id);
        Assert.Equal(ContractStatus.Cancelled, stored.Status);

        var audit = await LatestAuditAsync(contract.Id, "CancelContract");
        Assert.NotNull(audit);
        Assert.Equal(MinhAnh, audit!.UserId);
        Assert.Equal("Active", audit.StatusBefore);
        Assert.Equal("Cancelled", audit.StatusAfter);
        Assert.Equal(reason, audit.Note);

        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var outbox = await db.Set<OutboxEvent>()
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.RelatedEntityId == contract.Id && e.EventType == "ActiveContractCancelled");
        Assert.NotNull(outbox);
    }

    [Fact]
    public async Task Cancelling_pending_approval_contract_closes_running_approval_instance_in_same_transaction()
    {
        var contract = await SeedContractAsync(ContractStatus.Draft);
        var submitResponse = await Client(MinhAnh).PostAsJsonAsync($"/api/v1/contracts/{contract.Id}/submit", new { });
        Assert.Equal(HttpStatusCode.OK, submitResponse.StatusCode);
        var submitted = (await submitResponse.Content.ReadFromJsonAsync<ContractDetail>())!;
        Assert.Equal("PendingApproval", submitted.Status);

        var reason = "Tạm dừng thương thảo để lập phương án khác";
        var cancelResponse = await Client(MinhAnh).PostAsJsonAsync(
            $"/api/v1/contracts/{contract.Id}/cancel",
            new { reason, version = submitted.Version });

        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);

        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var instance = await db.Set<ApprovalInstance>()
            .AsNoTracking()
            .Include(i => i.Steps)
            .SingleAsync(i => i.DocumentType == ApprovalSeed.ContractDocumentType && i.DocumentId == contract.Id);
        Assert.Equal(ApprovalInstanceStatus.Cancelled, instance.Status);
        Assert.NotNull(instance.CompletedAtUtc);
        Assert.DoesNotContain(instance.Steps, s => s.Status is ApprovalStepStatus.InProgress or ApprovalStepStatus.Pending);
        Assert.All(instance.Steps, s =>
        {
            Assert.Equal(ApprovalStepStatus.Cancelled, s.Status);
            Assert.Equal(reason, s.Reason);
        });

        var outbox = await db.Set<OutboxEvent>()
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.RelatedEntityId == contract.Id && e.EventType == "ContractCancelledWhilePending");
        Assert.NotNull(outbox);
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(false, "   ")]
    [InlineData(true, "")]
    [InlineData(true, "   ")]
    public async Task Cancel_requires_non_empty_reason(bool isAddendum, string reason)
    {
        var parent = await SeedContractAsync(ContractStatus.Active);
        var target = isAddendum ? await SeedAddendumAsync(parent, ContractStatus.Draft) : parent;

        var response = await Client(MinhAnh).PostAsJsonAsync(
            $"/api/v1/contracts/{target.Id}/cancel",
            new { reason, version = target.Version });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.True(payload.GetProperty("errors").TryGetProperty("reason", out _));

        var stored = await LoadContractAsync(target.Id);
        Assert.Equal(target.Status, stored.Status);
    }

    [Theory]
    [InlineData(ContractStatus.Expired)]
    [InlineData(ContractStatus.Cancelled)]
    [InlineData(ContractStatus.Rejected)]
    public async Task Expired_cancelled_or_rejected_contract_cannot_be_cancelled(ContractStatus status)
    {
        var contract = await SeedContractAsync(status);

        var response = await Client(MinhAnh).PostAsJsonAsync(
            $"/api/v1/contracts/{contract.Id}/cancel",
            new { reason = "Muốn hủy hợp đồng đã kết thúc", version = contract.Version });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.Equal("StatusNotCancellable", payload.GetProperty("reason").GetString());
        Assert.Equal(status.ToString(), payload.GetProperty("currentStatus").GetString());

        var stored = await LoadContractAsync(contract.Id);
        Assert.Equal(status, stored.Status);
        Assert.Null(await LatestAuditAsync(contract.Id, "CancelContract"));
    }

    [Fact]
    public async Task Non_owner_cannot_cancel_contract_or_addendum()
    {
        var contract = await SeedContractAsync(ContractStatus.Active);
        var addendum = await SeedAddendumAsync(contract, ContractStatus.Draft);

        var contractResponse = await Client(VanBinh).PostAsJsonAsync(
            $"/api/v1/contracts/{contract.Id}/cancel",
            new { reason = "Người khác hủy hợp đồng", version = contract.Version });
        Assert.Equal(HttpStatusCode.Forbidden, contractResponse.StatusCode);

        var addendumResponse = await Client(VanBinh).PostAsJsonAsync(
            $"/api/v1/contracts/{addendum.Id}/cancel",
            new { reason = "Người khác hủy phụ lục", version = addendum.Version });
        Assert.Equal(HttpStatusCode.Forbidden, addendumResponse.StatusCode);
    }

    [Fact]
    public async Task Cancel_with_stale_version_returns_conflict()
    {
        var contract = await SeedContractAsync(ContractStatus.Active);

        var response = await Client(MinhAnh).PostAsJsonAsync(
            $"/api/v1/contracts/{contract.Id}/cancel",
            new { reason = "Hủy với version cũ", version = contract.Version + 5 });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("VersionConflict", (await ReadJsonAsync(response)).GetProperty("reason").GetString());
        Assert.Equal(ContractStatus.Active, (await LoadContractAsync(contract.Id)).Status);
    }

    [Theory]
    [InlineData(false, EsignSessionStatuses.PendingSend)]
    [InlineData(false, EsignSessionStatuses.Signing)]
    [InlineData(true, EsignSessionStatuses.PendingSend)]
    [InlineData(true, EsignSessionStatuses.Signing)]
    public async Task Cancel_is_blocked_when_active_esign_session_exists(bool isAddendum, string sessionStatus)
    {
        var parent = await SeedContractAsync(ContractStatus.Approved);
        var target = isAddendum ? await SeedAddendumAsync(parent, ContractStatus.Approved) : parent;
        var docType = isAddendum ? ApprovalSeed.AddendumDocumentType : ApprovalSeed.ContractDocumentType;

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Add(new EsignSession
            {
                Id = Guid.NewGuid(),
                DocumentType = docType,
                DocumentId = target.Id,
                PdfFilePath = $"/esign/{target.Code}.pdf",
                PdfHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
                IdempotencyKey = Guid.NewGuid().ToString(),
                Status = sessionStatus,
                CreatedBy = MinhAnh,
                CreatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        var response = await Client(MinhAnh).PostAsJsonAsync(
            $"/api/v1/contracts/{target.Id}/cancel",
            new { reason = "Hủy khi đang có phiên ký", version = target.Version });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("ActiveSigningSession", (await ReadJsonAsync(response)).GetProperty("reason").GetString());
        Assert.Equal(ContractStatus.Approved, (await LoadContractAsync(target.Id)).Status);
    }

    private HttpClient Client(Guid userId) => Factory.CreateClientAs(userId);

    private async Task<Guid> CreateCustomerAsync()
    {
        var tax = Interlocked.Increment(ref _taxCode).ToString("D10");
        var response = await Client(MinhAnh).PostAsJsonAsync("/api/v1/customers", new
        {
            name = "Công ty TNHH Kiểm thử TASK-59",
            taxCode = tax,
            address = "100 Bạch Đằng, Hải Phòng",
            representative = "Nguyễn Văn A",
            contactPerson = "Trần Thị B",
            phone = "0909595959",
            email = $"task59-{tax}@example.com",
        });
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Contract> SeedContractAsync(ContractStatus status)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(_customerId.ToString()), "customerId");
        form.Add(new StringContent("Hợp đồng kiểm thử TASK-59"), "name");
        form.Add(new StringContent("2027-01-01"), "startDate");
        form.Add(new StringContent("2027-12-31"), "endDate");
        form.Add(new StringContent("1500000000"), "value");
        form.Add(new StringContent("VND"), "currency");
        form.Add(new StringContent("Thanh toán trong 30 ngày"), "paymentTerms");
        form.Add(new StringContent("Vận chuyển và lưu kho container"), "serviceTerms");

        var fileBytes = new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray());
        fileBytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(fileBytes, "files", "hop-dong.pdf");

        var createResponse = await Client(MinhAnh).PostAsync("/api/v1/contracts", form);
        createResponse.EnsureSuccessStatusCode();
        var detail = (await createResponse.Content.ReadFromJsonAsync<ContractDetail>())!;

        if (status != ContractStatus.Draft)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.Set<Contract>().SingleAsync(c => c.Id == detail.Id);
            entity.Status = status;
            await db.SaveChangesAsync();
        }

        return await LoadContractAsync(detail.Id);
    }

    private async Task<Contract> SeedAddendumAsync(Contract parent, ContractStatus status)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("UnitPrice"), "changeTypes");
        form.Add(new StringContent("Điều chỉnh đơn giá bốc xếp"), "content");
        form.Add(new StringContent("2027-03-01"), "effectiveDate");

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/contracts/{parent.Id}/addenda") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client(MinhAnh).SendAsync(request);
        response.EnsureSuccessStatusCode();
        var detail = (await response.Content.ReadFromJsonAsync<ContractDetail>())!;

        if (status != ContractStatus.Draft)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.Set<Contract>().SingleAsync(c => c.Id == detail.Id);
            entity.Status = status;
            await db.SaveChangesAsync();
        }

        return await LoadContractAsync(detail.Id);
    }

    private static MultipartFormDataContent AddendumUpdateForm(
        int version,
        string[] changeTypes,
        string content,
        string effectiveDate = "2027-03-15",
        string? newEndDate = null,
        string? newPaymentTerms = null,
        string? file = null)
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(version.ToString()), "version");
        foreach (var type in changeTypes)
        {
            form.Add(new StringContent(type), "changeTypes");
        }

        form.Add(new StringContent(content), "content");
        form.Add(new StringContent(effectiveDate), "effectiveDate");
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
            var bytes = new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray());
            bytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(bytes, "files", file);
        }

        return form;
    }

    private async Task<Contract> LoadContractAsync(Guid id)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == id);
    }

    private async Task<SystemAuditLog?> LatestAuditAsync(Guid entityId, string action)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<SystemAuditLog>()
            .AsNoTracking()
            .Where(l => l.EntityId == entityId && l.Action == action)
            .OrderByDescending(l => l.CreatedAt)
            .FirstOrDefaultAsync();
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }
}
