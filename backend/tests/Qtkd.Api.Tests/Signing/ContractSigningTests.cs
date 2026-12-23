using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Signing;

/// <summary>
/// Kiểm thử tích hợp TASK-66 (PB-18, UC-16): Gửi ký điện tử từ Hợp đồng / Phụ lục đã duyệt,
/// chọn người ký theo vai trò, lưu Phiên ký + OutboxEvent + AuditLog, giữ trạng thái Đã duyệt khi dịch vụ ký lỗi.
/// </summary>
[Collection(ApiCollection.Name)]
public class ContractSigningTests(ApiFactory api)
{
    private sealed record SigningErrorResponse(string Code, string Message, Dictionary<string, string[]>? Errors);

    [Fact]
    public async Task Preview_returns_director_and_customer_candidates_and_reflects_eligibility()
    {
        var customer = SeedCustomer();
        var approved = SeedContract(customer.Id, ContractStatus.Approved, createdBy: IdentitySeed.Users.MinhAnh.Id);
        var draft = SeedContract(customer.Id, ContractStatus.Draft, createdBy: IdentitySeed.Users.MinhAnh.Id);

        using var ownerClient = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var otherSalesClient = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);

        var approvedPreview = (await ownerClient.GetFromJsonAsync<ContractSigningPreviewDto>(
            $"/api/v1/signing/contracts/{approved.Id}/preview"))!;
        Assert.True(approvedPreview.CanSend);
        Assert.Contains(approvedPreview.DirectorCandidates, d => d.UserId == IdentitySeed.Users.DucHung.Id && d.RoleCode == RoleCodes.GiamDoc);
        Assert.Contains(approvedPreview.CustomerCandidates, c => c.Email == customer.Email);

        var draftPreview = (await ownerClient.GetFromJsonAsync<ContractSigningPreviewDto>(
            $"/api/v1/signing/contracts/{draft.Id}/preview"))!;
        Assert.False(draftPreview.CanSend);

        var otherPreview = (await otherSalesClient.GetFromJsonAsync<ContractSigningPreviewDto>(
            $"/api/v1/signing/contracts/{approved.Id}/preview"))!;
        Assert.False(otherPreview.CanSend);
    }

    [Fact]
    public async Task Send_rejects_non_approved_contracts_and_unauthorized_users()
    {
        var customer = SeedCustomer();
        var draft = SeedContract(customer.Id, ContractStatus.Draft, createdBy: IdentitySeed.Users.MinhAnh.Id);
        var active = SeedContract(customer.Id, ContractStatus.Active, createdBy: IdentitySeed.Users.MinhAnh.Id);
        var approved = SeedContract(customer.Id, ContractStatus.Approved, createdBy: IdentitySeed.Users.MinhAnh.Id);

        using var ownerClient = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var otherSalesClient = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        using var legalClient = api.CreateClientAs(IdentitySeed.Users.QuocMinh.Id);

        var payload = new SendContractForSigningRequest(
            ExpectedVersion: 1,
            DirectorUserId: IdentitySeed.Users.DucHung.Id,
            CustomerSignerName: "Nguyễn Văn Ký",
            CustomerSignerEmail: customer.Email);

        Assert.Equal(HttpStatusCode.Conflict,
            (await ownerClient.PostAsJsonAsync($"/api/v1/signing/contracts/{draft.Id}/send", payload)).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict,
            (await ownerClient.PostAsJsonAsync($"/api/v1/signing/contracts/{active.Id}/send", payload)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await otherSalesClient.PostAsJsonAsync($"/api/v1/signing/contracts/{approved.Id}/send", payload)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await legalClient.PostAsJsonAsync($"/api/v1/signing/contracts/{approved.Id}/send", payload)).StatusCode);
    }

    [Fact]
    public async Task Send_validates_selected_director_role_and_customer_signer_fields()
    {
        var customer = SeedCustomer();
        var approved = SeedContract(customer.Id, ContractStatus.Approved, createdBy: IdentitySeed.Users.MinhAnh.Id);

        using var ownerClient = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        // Chọn người dùng không thuộc vai trò Ban Giám đốc và thiếu email khách hàng
        var invalidRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing/contracts/{approved.Id}/send",
            new SendContractForSigningRequest(
                ExpectedVersion: 1,
                DirectorUserId: IdentitySeed.Users.QuocMinh.Id,
                CustomerSignerName: " ",
                CustomerSignerEmail: "not-an-email"));

        Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);
        var error = (await invalidRes.Content.ReadFromJsonAsync<SigningErrorResponse>())!;
        Assert.Equal("signing.validation_failed", error.Code);
        Assert.NotNull(error.Errors);
        Assert.True(error.Errors.ContainsKey("directorUserId"));
        Assert.True(error.Errors.ContainsKey("customerSignerName"));
        Assert.True(error.Errors.ContainsKey("customerSignerEmail"));
    }

    [Fact]
    public async Task Send_succeeds_supports_idempotency_and_blocks_duplicate_active_session()
    {
        var customer = SeedCustomer();
        var approved = SeedContract(customer.Id, ContractStatus.Approved, createdBy: IdentitySeed.Users.MinhAnh.Id);

        using var customApi = api.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEsignProvider>();
                services.AddSingleton<IEsignProvider>(new StubEsignProvider(shouldFail: false));
            });
        });

        using var ownerClient = customApi.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var idempotencyKey = Guid.NewGuid().ToString("N");
        var body = new SendContractForSigningRequest(
            ExpectedVersion: 1,
            DirectorUserId: IdentitySeed.Users.DucHung.Id,
            CustomerSignerName: "Trần Đại Diện",
            CustomerSignerEmail: customer.Email);

        using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/signing/contracts/{approved.Id}/send")
        {
            Content = JsonContent.Create(body)
        };
        req.Headers.Add("Idempotency-Key", idempotencyKey);

        var res = await ownerClient.SendAsync(req);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);

        var sent = (await res.Content.ReadFromJsonAsync<SendContractForSigningResultDto>())!;
        Assert.True(!sent.DispatchPending, $"DispatchPending=true, FailureReason={sent.Session.FailureReason}");
        Assert.Equal(EsignSessionStatuses.Signing, sent.Session.Status);
        Assert.StartsWith("STUB-TX-", sent.Session.ExternalTransactionId);
        Assert.Equal(2, sent.Session.Rounds.Count);
        Assert.Equal(EsignSignerParties.Director, sent.Session.Rounds[0].Party);
        Assert.Equal(EsignSignRoundStatuses.InProgress, sent.Session.Rounds[0].Status);
        Assert.Equal(EsignSignerParties.Customer, sent.Session.Rounds[1].Party);
        Assert.Equal(EsignSignRoundStatuses.Pending, sent.Session.Rounds[1].Status);

        // Gửi lại cùng Idempotency-Key trả lại phiên cũ, không tạo trùng
        using var replayReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/signing/contracts/{approved.Id}/send")
        {
            Content = JsonContent.Create(body)
        };
        replayReq.Headers.Add("Idempotency-Key", idempotencyKey);
        var replayRes = await ownerClient.SendAsync(replayReq);
        Assert.Equal(HttpStatusCode.OK, replayRes.StatusCode);
        var replayed = (await replayRes.Content.ReadFromJsonAsync<SendContractForSigningResultDto>())!;
        Assert.Equal(sent.Session.Id, replayed.Session.Id);

        // Gửi với key khác khi phiên đang hoạt động bị chặn 409 Conflict
        using var dupReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/signing/contracts/{approved.Id}/send")
        {
            Content = JsonContent.Create(body)
        };
        dupReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Conflict, (await ownerClient.SendAsync(dupReq)).StatusCode);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contractRow = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == approved.Id);
        Assert.Equal(ContractStatus.Approved, contractRow.Status);

        var outbox = await db.Set<OutboxEvent>().AsNoTracking()
            .SingleAsync(o => o.RelatedEntityId == sent.Session.Id && o.EventType == EsignOutboxEventTypes.CreateTransaction);
        Assert.Equal(OutboxEventStatuses.Processed, outbox.Status);

        var audit = await db.Set<SystemAuditLog>().AsNoTracking()
            .SingleOrDefaultAsync(l => l.EntityId == sent.Session.Id && l.Action == "SendForElectronicSigning");
        Assert.NotNull(audit);
    }

    [Fact]
    public async Task Send_keeps_session_pending_with_outbox_retry_and_contract_approved_when_provider_fails()
    {
        var customer = SeedCustomer();
        var approved = SeedContract(customer.Id, ContractStatus.Approved, createdBy: IdentitySeed.Users.MinhAnh.Id);

        using var failingApi = api.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEsignProvider>();
                services.AddSingleton<IEsignProvider>(new StubEsignProvider(shouldFail: true));
            });
        });

        using var ownerClient = failingApi.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var res = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing/contracts/{approved.Id}/send",
            new SendContractForSigningRequest(
                ExpectedVersion: 1,
                DirectorUserId: IdentitySeed.Users.DucHung.Id,
                CustomerSignerName: "Lê Người Ký",
                CustomerSignerEmail: customer.Email));

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var result = (await res.Content.ReadFromJsonAsync<SendContractForSigningResultDto>())!;
        Assert.True(result.DispatchPending);
        Assert.Equal(EsignSessionStatuses.PendingSend, result.Session.Status);
        Assert.Equal(1, result.Session.RetryCount);
        Assert.Contains("tạm thời gián đoạn", result.Session.FailureReason);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var contractRow = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == approved.Id);
        Assert.Equal(ContractStatus.Approved, contractRow.Status);

        var outbox = await db.Set<OutboxEvent>().AsNoTracking()
            .SingleAsync(o => o.RelatedEntityId == result.Session.Id && o.EventType == EsignOutboxEventTypes.CreateTransaction);
        Assert.Equal(OutboxEventStatuses.Pending, outbox.Status);
        Assert.Equal(1, outbox.RetryCount);
        Assert.NotNull(outbox.LastAttemptAt);
    }

    private Customer SeedCustomer()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var taxCode = (1_000_000_000L + (Math.Abs(Guid.NewGuid().GetHashCode()) % 8_999_999_999L)).ToString();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = "Khách hàng Ký số " + taxCode,
            TaxCode = taxCode,
            Address = "TP. Hồ Chí Minh",
            Representative = "Nguyễn Văn Đại Diện",
            ContactPerson = "Nguyễn Văn Liên Hệ",
            Phone = "0901234567",
            Email = $"sign-{Guid.NewGuid():N}@customer.example.com",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(customer);
        db.SaveChanges();
        return customer;
    }

    private Contract SeedContract(Guid customerId, ContractStatus status, Guid createdBy)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"CT-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            IsAddendum = false,
            Name = "Hợp đồng ký điện tử " + Guid.NewGuid().ToString("N")[..4],
            EffectiveDate = now.AddDays(-1),
            ExpiryDate = now.AddMonths(12),
            ContractValue = 300_000_000m,
            Currency = "VND",
            PaymentTerms = "Thanh toán trong 15 ngày.",
            ServiceTerms = "Dịch vụ vận tải đường biển.",
            Status = status,
            CreatedBy = createdBy,
            CreatedAt = now,
        };
        db.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private sealed class StubEsignProvider(bool shouldFail) : IEsignProvider
    {
        public bool Enabled => true;

        public Task<string> CreateTransactionAsync(EsignTransactionRequest request, CancellationToken cancellationToken)
        {
            if (shouldFail)
            {
                throw new HttpRequestException("Dịch vụ ký điện tử tạm thời gián đoạn.");
            }

            return Task.FromResult($"STUB-TX-{request.SessionId:N}"[..24]);
        }

        public Task CancelTransactionAsync(EsignCancelTransactionRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public EsignCallback ReadCallback(byte[] body, Microsoft.AspNetCore.Http.IHeaderDictionary headers) =>
            throw new NotSupportedException();
    }
}
