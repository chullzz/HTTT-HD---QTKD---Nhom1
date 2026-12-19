using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Contracts;

/// <summary>
/// Test cho TASK-61 (PB-30, UC-28): Ban Giám đốc phê duyệt Phụ lục hợp đồng qua module Phê duyệt dùng chung
/// (phiên bản quy trình và duyệt đồng thời TASK-56, phát OutboxEvent, áp thay đổi vào Hợp đồng gốc theo ADR 0014).
/// </summary>
[Collection(ApiCollection.Name)]
public class ApproveAddendumTests(RealContractApiFactory api) : IAsyncLifetime
{
    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-approve-addendum-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;

    private static readonly Guid QuocMinh = IdentitySeed.Users.QuocMinh.Id;

    private static readonly Guid DucHung = IdentitySeed.Users.DucHung.Id;

    private static int _taxCode = 890000000;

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

    [Fact]
    public async Task Director_approval_moves_addendum_to_approved_keeps_parent_unchanged_and_emits_outbox_event()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", "Pháp lý đạt yêu cầu.")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, DucHung, "Approve", "Đồng ý phương án gia hạn.")).StatusCode);

        var approved = await LoadAsync(addendum.Id);
        Assert.Equal(ContractStatus.Approved, approved.Status);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);

        var instance = await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking()
            .SingleAsync(i => i.Id == instanceId));
        Assert.Equal(ApprovalInstanceStatus.Approved, instance.Status);
        Assert.Equal(1, instance.WorkflowVersionNumber);

        var directorAudit = await WithDbAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == addendum.Id && l.Action == "Approve" && l.UserId == DucHung));
        Assert.Equal("Approved", directorAudit.StatusAfter);
        Assert.Equal("Đồng ý phương án gia hạn.", directorAudit.Note);

        var outboxEvents = await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking()
            .Where(e => e.RelatedEntityId == addendum.Id)
            .ToListAsync());
        var approvedEvent = Assert.Single(outboxEvents);
        Assert.Equal("AddendumApproved", approvedEvent.EventType);
        Assert.Equal(OutboxEventStatuses.Pending, approvedEvent.Status);
        using var payload = JsonDocument.Parse(approvedEvent.Payload);
        Assert.Equal(addendum.Id, payload.RootElement.GetProperty("addendumId").GetGuid());
        Assert.Equal(parent.Id, payload.RootElement.GetProperty("parentContractId").GetGuid());
        Assert.Equal(MinhAnh, payload.RootElement.GetProperty("recipientUserId").GetGuid());
    }

    [Theory]
    [InlineData("UnitPrice")]
    [InlineData("AddService")]
    public async Task Director_approval_of_unit_price_or_add_service_addendum_emits_pricelist_reminder_outbox_event(string changeType)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id, changeTypes: [changeType]);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, DucHung, "Approve", null)).StatusCode);

        var eventTypes = await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking()
            .Where(e => e.RelatedEntityId == addendum.Id)
            .Select(e => e.EventType)
            .OrderBy(t => t)
            .ToListAsync());
        Assert.Equal(["AddendumApproved", "AddendumPriceListUpdateRequired"], eventTypes);
    }

    [Fact]
    public async Task Director_revision_and_rejection_emit_corresponding_outbox_events()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var revisionAddendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(revisionAddendum.Id)).StatusCode);
        var revInstanceId = await RunningInstanceIdAsync(revisionAddendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(revInstanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(revInstanceId, DucHung, "RequestRevision", "Cần bổ sung phụ lục đơn giá.")).StatusCode);

        var revisionEvent = await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking()
            .SingleAsync(e => e.RelatedEntityId == revisionAddendum.Id));
        Assert.Equal("AddendumRevisionRequested", revisionEvent.EventType);

        var rejectedAddendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(rejectedAddendum.Id)).StatusCode);
        var rejInstanceId = await RunningInstanceIdAsync(rejectedAddendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(rejInstanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(rejInstanceId, DucHung, "Reject", "Chưa đạt biên lợi nhuận tối thiểu.")).StatusCode);

        var rejectEvent = await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking()
            .SingleAsync(e => e.RelatedEntityId == rejectedAddendum.Id));
        Assert.Equal("AddendumRejected", rejectEvent.EventType);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);
    }

    [Theory]
    [InlineData(ContractStatus.Cancelled)]
    [InlineData(ContractStatus.Expired)]
    public async Task Director_cannot_approve_addendum_after_parent_was_cancelled_or_expired(ContractStatus parentStatus)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        await SetStatusAsync(parent.Id, parentStatus);

        var response = await DecideAsync(instanceId, DucHung, "Approve", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(ApprovalInstanceStatus.Running, (await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking().SingleAsync(i => i.Id == instanceId))).Status);
    }

    // ---- Helpers ----

    private Task<HttpResponseMessage> SubmitAsync(Guid id, Guid? user = null) =>
        Client(user ?? MinhAnh).PostAsync($"/api/v1/contracts/{id}/submit", content: null);

    private Task<HttpResponseMessage> DecideAsync(Guid instanceId, Guid userId, string decision, string? reason) =>
        Client(userId).PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new { decision, reason });

    private async Task<ContractDetail> CreateAddendumAsync(
        Guid parentId,
        string[]? changeTypes = null,
        string effectiveDate = "2027-03-01",
        string newEndDate = "2028-06-30",
        string newPaymentTerms = "Thanh toán trong 45 ngày")
    {
        changeTypes ??= ["Term", "PaymentTerms"];
        var form = new MultipartFormDataContent
        {
            { new StringContent("Gia hạn và đổi điều khoản thanh toán"), "content" },
            { new StringContent(effectiveDate), "effectiveDate" },
        };
        foreach (var type in changeTypes)
        {
            form.Add(new StringContent(type), "changeTypes");
        }

        if (changeTypes.Contains("Term"))
        {
            form.Add(new StringContent(newEndDate), "newEndDate");
        }

        if (changeTypes.Contains("PaymentTerms"))
        {
            form.Add(new StringContent(newPaymentTerms), "newPaymentTerms");
        }

        var bytes = new ByteArrayContent("addendum pdf content"u8.ToArray());
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(bytes, "files", "phu-luc-bgd.pdf");

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/contracts/{parentId}/addenda") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client(MinhAnh).SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
    }

    private async Task<Contract> SeedParentAsync(
        ContractStatus status,
        string start = "2027-01-01",
        string end = "2027-11-30",
        Guid? owner = null)
    {
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = "HD-T61-" + Guid.NewGuid().ToString("N")[..10],
            CustomerId = _customerId,
            Name = "Hợp đồng gốc duyệt phụ lục",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Status = status,
            EffectiveDate = DateTimeOffset.Parse(start + "T00:00:00Z"),
            ExpiryDate = DateTimeOffset.Parse(end + "T00:00:00Z"),
            ContractValue = 1_500_000_000m,
            PaymentTerms = "Thanh toán trong 30 ngày",
            ServiceTerms = "Dịch vụ vận chuyển container",
            CreatedBy = owner ?? MinhAnh,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        await WithDbAsync(async db =>
        {
            db.Add(contract);
            return await db.SaveChangesAsync();
        });
        return await LoadAsync(contract.Id);
    }

    private Task SetStatusAsync(Guid contractId, ContractStatus status) =>
        WithDbAsync(db => db.Set<Contract>().Where(c => c.Id == contractId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status)));

    private Task<Contract> LoadAsync(Guid contractId) =>
        WithDbAsync(db => db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId));

    private Task<Guid> RunningInstanceIdAsync(Guid addendumId) =>
        WithDbAsync(db => db.Set<ApprovalInstance>()
            .Where(i => i.DocumentType == ApprovalSeed.AddendumDocumentType && i.DocumentId == addendumId
                && i.Status == ApprovalInstanceStatus.Running)
            .Select(i => i.Id)
            .SingleAsync());

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement;

    private HttpClient Client(Guid userId) => Factory.CreateClientAs(userId);

    private async Task<Guid> CreateCustomerAsync()
    {
        var taxCode = Interlocked.Increment(ref _taxCode).ToString("D10");
        var response = await Client(MinhAnh).PostAsJsonAsync("/api/v1/customers", new
        {
            Name = "Công ty TNHH Duyệt phụ lục " + taxCode,
            TaxCode = taxCode,
            Address = "45 Đường Cảng, Q.7, TP.HCM",
            Representative = "Trần Đại Diện",
            ContactPerson = "Lê Liên Hệ",
            Phone = "0901234567",
            Email = "contact@" + taxCode + ".local",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }
}
