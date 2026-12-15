using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.CustomerPortal;

/// <summary>
/// Kiểm thử tích hợp Cổng khách hàng: Tra cứu Hợp đồng &amp; Phụ lục của mình (UC-55, PB-56)
/// và Gửi đề nghị thay đổi hợp đồng để lập Phụ lục (UC-56, PB-57; TASK-70).
/// </summary>
[Collection(ApiCollection.Name)]
public class CustomerPortalContractsTests(ApiFactory api)
{
    private const string Password = "KhachHang@123";
    private static long _taxCodeSequence = (DateTimeOffset.UtcNow.Ticks + 900_000) % 1_000_000_000;

    private sealed record RegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);
    private sealed record ErrorResponse(string Code, string Message, Dictionary<string, string[]>? Errors);

    [Fact]
    public async Task Anonymous_and_internal_tokens_receive_401_while_unlinked_account_receives_403()
    {
        var sampleId = Guid.NewGuid();
        var anonymous = api.CreateClient();
        var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/customer-portal/contracts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await sales.GetAsync($"/api/v1/customer-portal/contracts/{sampleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await sales.PostAsJsonAsync($"/api/v1/customer-portal/contracts/{sampleId}/change-requests",
                new SubmitContractChangeRequest("ExtendTerm", "Gia hạn 6 tháng", "Tiếp tục hợp tác"))).StatusCode);

        var (unlinkedEmail, _) = await CreateActiveAccountAsync();
        var unlinkedLogin = await LoginPortalAsync(unlinkedEmail);
        var unlinkedClient = PortalClient(unlinkedLogin.AccessToken);

        var listRes = await unlinkedClient.GetAsync("/api/v1/customer-portal/contracts");
        Assert.Equal(HttpStatusCode.Forbidden, listRes.StatusCode);
        var error = await listRes.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_portal.not_linked", error?.Code);

        var changeRes = await unlinkedClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/contracts/{sampleId}/change-requests",
            new SubmitContractChangeRequest("ExtendTerm", "Gia hạn 6 tháng", "Tiếp tục hợp tác"));
        Assert.Equal(HttpStatusCode.Forbidden, changeRes.StatusCode);
    }

    [Fact]
    public async Task List_contracts_groups_addenda_under_parent_hides_internal_statuses_and_filters_by_query_and_status()
    {
        var ownTaxCode = NextTaxCode();
        var otherTaxCode = NextTaxCode();
        var ownCustomer = SeedCustomer(ownTaxCode);
        var otherCustomer = SeedCustomer(otherTaxCode);

        var activeContract = SeedContract(ownCustomer.Id, ContractStatus.Active, code: $"HD-2026-{Guid.NewGuid():N}"[..12]);
        var approvedAddendum = SeedContract(
            ownCustomer.Id,
            ContractStatus.Approved,
            isAddendum: true,
            parentContractId: activeContract.Id,
            code: $"{activeContract.Code}-PL01",
            changeTypes: """["ExtendTerm","AdjustValue"]""");
        var draftAddendum = SeedContract(
            ownCustomer.Id,
            ContractStatus.Draft,
            isAddendum: true,
            parentContractId: activeContract.Id,
            code: $"{activeContract.Code}-PL02");

        var expiredContract = SeedContract(ownCustomer.Id, ContractStatus.Expired, code: $"HD-2025-{Guid.NewGuid():N}"[..12]);
        _ = SeedContract(ownCustomer.Id, ContractStatus.Draft);
        _ = SeedContract(ownCustomer.Id, ContractStatus.PendingApproval);
        _ = SeedContract(ownCustomer.Id, ContractStatus.Cancelled);
        var otherContract = SeedContract(otherCustomer.Id, ContractStatus.Active);

        var (email, _) = await CreateActiveAccountAsync(ownTaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var list = (await client.GetFromJsonAsync<List<PortalContractSummaryDto>>("/api/v1/customer-portal/contracts"))!;
        Assert.Equal(2, list.Count);
        Assert.DoesNotContain(list, c => c.Id == otherContract.Id);
        Assert.All(list, c => Assert.Contains(c.Status, new[] { "Approved", "Active", "Expired" }));

        var parentItem = Assert.Single(list, c => c.Id == activeContract.Id);
        var addendumItem = Assert.Single(parentItem.Addenda);
        Assert.Equal(approvedAddendum.Id, addendumItem.Id);
        Assert.Equal(activeContract.Id, addendumItem.ParentContractId);
        Assert.Equal(["ExtendTerm", "AdjustValue"], addendumItem.ChangeTypes);
        Assert.DoesNotContain(parentItem.Addenda, a => a.Id == draftAddendum.Id);

        var filteredByAddendumCode = (await client.GetFromJsonAsync<List<PortalContractSummaryDto>>(
            $"/api/v1/customer-portal/contracts?q={Uri.EscapeDataString(approvedAddendum.Code)}"))!;
        var matchedParent = Assert.Single(filteredByAddendumCode);
        Assert.Equal(activeContract.Id, matchedParent.Id);
        Assert.Equal(approvedAddendum.Id, Assert.Single(matchedParent.Addenda).Id);

        var filteredByStatus = (await client.GetFromJsonAsync<List<PortalContractSummaryDto>>(
            "/api/v1/customer-portal/contracts?status=Expired"))!;
        Assert.Equal(expiredContract.Id, Assert.Single(filteredByStatus).Id);

        var disallowedStatus = (await client.GetFromJsonAsync<List<PortalContractSummaryDto>>(
            "/api/v1/customer-portal/contracts?status=Draft"))!;
        Assert.Empty(disallowedStatus);
    }

    [Fact]
    public async Task Get_detail_returns_parent_for_addendum_addenda_for_contract_and_blocks_other_customers_or_hidden_statuses()
    {
        var ownTaxCode = NextTaxCode();
        var otherTaxCode = NextTaxCode();
        var ownCustomer = SeedCustomer(ownTaxCode);
        var otherCustomer = SeedCustomer(otherTaxCode);

        var activeContract = SeedContract(ownCustomer.Id, ContractStatus.Active, createdBy: IdentitySeed.Users.MinhAnh.Id);
        var addendum = SeedContract(
            ownCustomer.Id,
            ContractStatus.Active,
            isAddendum: true,
            parentContractId: activeContract.Id,
            code: $"{activeContract.Code}-PL01",
            changeTypes: """["ChangePaymentTerms"]""");
        var draftContract = SeedContract(ownCustomer.Id, ContractStatus.Draft);
        var otherContract = SeedContract(otherCustomer.Id, ContractStatus.Active);

        var (email, _) = await CreateActiveAccountAsync(ownTaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var parentDetail = (await client.GetFromJsonAsync<PortalContractDetailDto>($"/api/v1/customer-portal/contracts/{activeContract.Id}"))!;
        Assert.False(parentDetail.IsAddendum);
        Assert.True(parentDetail.CanRequestChange);
        Assert.Equal(IdentitySeed.Users.MinhAnh.FullName, parentDetail.OwnerName);
        Assert.Equal(addendum.Id, Assert.Single(parentDetail.Addenda).Id);

        var addendumDetail = (await client.GetFromJsonAsync<PortalContractDetailDto>($"/api/v1/customer-portal/contracts/{addendum.Id}"))!;
        Assert.True(addendumDetail.IsAddendum);
        Assert.False(addendumDetail.CanRequestChange);
        Assert.NotNull(addendumDetail.ParentContract);
        Assert.Equal(activeContract.Id, addendumDetail.ParentContract.Id);
        Assert.Equal(activeContract.Code, addendumDetail.ParentContract.Code);
        Assert.Equal(["ChangePaymentTerms"], addendumDetail.ChangeTypes);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/customer-portal/contracts/{draftContract.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/customer-portal/contracts/{otherContract.Id}")).StatusCode);
    }

    [Fact]
    public async Task Download_attachment_serves_customer_visible_file_and_blocks_internal_or_missing_file()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);

        var customerFile = await SaveAttachmentAsync("hop-dong-chinh-thuc.pdf", AttachmentVisibilities.Customer);
        var internalFile = await SaveAttachmentAsync("ghi-chu-tham-dinh-noi-bo.pdf", AttachmentVisibilities.Internal);
        var missingPhysicalFile = new StoredAttachment(
            Id: Guid.NewGuid(),
            FileName: "missing.pdf",
            ContentType: "application/pdf",
            SizeBytes: 128,
            ChecksumSha256: new string('0', 64),
            StoragePath: "2026-12/does-not-exist.pdf",
            UploadedById: IdentitySeed.Users.MinhAnh.Id,
            UploadedAt: DateTimeOffset.UtcNow,
            Visibility: AttachmentVisibilities.Customer);

        var contract = SeedContract(
            customer.Id,
            ContractStatus.Active,
            attachments: [customerFile, internalFile, missingPhysicalFile]);

        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var detail = (await client.GetFromJsonAsync<PortalContractDetailDto>($"/api/v1/customer-portal/contracts/{contract.Id}"))!;
        Assert.Equal(2, detail.Attachments.Count);
        Assert.Contains(detail.Attachments, a => a.Id == customerFile.Id);
        Assert.DoesNotContain(detail.Attachments, a => a.Id == internalFile.Id);

        var downloadCustomerFile = await client.GetAsync($"/api/v1/customer-portal/contracts/{contract.Id}/attachments/{customerFile.Id}");
        Assert.Equal(HttpStatusCode.OK, downloadCustomerFile.StatusCode);

        var downloadInternalFile = await client.GetAsync($"/api/v1/customer-portal/contracts/{contract.Id}/attachments/{internalFile.Id}");
        Assert.Equal(HttpStatusCode.NotFound, downloadInternalFile.StatusCode);

        var downloadMissingFile = await client.GetAsync($"/api/v1/customer-portal/contracts/{contract.Id}/attachments/{missingPhysicalFile.Id}");
        Assert.Equal(HttpStatusCode.NotFound, downloadMissingFile.StatusCode);
    }

    [Fact]
    public async Task Submit_change_request_validates_required_fields_and_rejects_non_changeable_contracts()
    {
        var ownTaxCode = NextTaxCode();
        var otherTaxCode = NextTaxCode();
        var ownCustomer = SeedCustomer(ownTaxCode);
        var otherCustomer = SeedCustomer(otherTaxCode);

        var activeContract = SeedContract(ownCustomer.Id, ContractStatus.Active);
        var expiredContract = SeedContract(ownCustomer.Id, ContractStatus.Expired);
        var addendum = SeedContract(ownCustomer.Id, ContractStatus.Active, isAddendum: true, parentContractId: activeContract.Id);
        var otherContract = SeedContract(otherCustomer.Id, ContractStatus.Active);

        var (email, _) = await CreateActiveAccountAsync(ownTaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var missingFields = await client.PostAsJsonAsync(
            $"/api/v1/customer-portal/contracts/{activeContract.Id}/change-requests",
            new SubmitContractChangeRequest("ExtendTerm", "  ", ""));
        Assert.Equal(HttpStatusCode.BadRequest, missingFields.StatusCode);
        var validationError = await missingFields.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_portal.validation_failed", validationError?.Code);
        Assert.NotNull(validationError?.Errors);
        Assert.True(validationError.Errors.ContainsKey("content"));
        Assert.True(validationError.Errors.ContainsKey("reason"));

        var expiredRes = await client.PostAsJsonAsync(
            $"/api/v1/customer-portal/contracts/{expiredContract.Id}/change-requests",
            new SubmitContractChangeRequest("ExtendTerm", "Gia hạn 6 tháng", "Mở rộng thời gian"));
        Assert.Equal(HttpStatusCode.Conflict, expiredRes.StatusCode);

        var addendumRes = await client.PostAsJsonAsync(
            $"/api/v1/customer-portal/contracts/{addendum.Id}/change-requests",
            new SubmitContractChangeRequest("ExtendTerm", "Gia hạn 6 tháng", "Mở rộng thời gian"));
        Assert.Equal(HttpStatusCode.Conflict, addendumRes.StatusCode);

        var otherRes = await client.PostAsJsonAsync(
            $"/api/v1/customer-portal/contracts/{otherContract.Id}/change-requests",
            new SubmitContractChangeRequest("ExtendTerm", "Gia hạn 6 tháng", "Mở rộng thời gian"));
        Assert.Equal(HttpStatusCode.NotFound, otherRes.StatusCode);
    }

    [Fact]
    public async Task Submit_change_request_creates_yc_code_notifies_owner_writes_audit_log_supports_idempotency_and_keeps_contract_unchanged()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var contract = SeedContract(customer.Id, ContractStatus.Approved, createdBy: IdentitySeed.Users.MinhAnh.Id);

        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var idempotencyKey = Guid.NewGuid().ToString();
        using var reqMessage = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/contracts/{contract.Id}/change-requests")
        {
            Content = JsonContent.Create(new SubmitContractChangeRequest(
                "ExtendTerm",
                "Đề nghị gia hạn thời hạn hợp đồng thêm 12 tháng đến hết năm 2027.",
                "Nhu cầu vận chuyển tuyến cảng Cái Mép tăng cao."))
        };
        reqMessage.Headers.Add("Idempotency-Key", idempotencyKey);

        var response = await client.SendAsync(reqMessage);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = (await response.Content.ReadFromJsonAsync<SubmitContractChangeResponse>())!;
        Assert.StartsWith($"YC-{DateTimeOffset.UtcNow.Year}-", created.RequestCode);
        Assert.Equal("Submitted", created.Status);
        Assert.Equal(contract.Id, created.ContractId);

        // Gửi lại cùng Idempotency-Key + cùng payload phải trả lại đúng response cũ, không tạo bản ghi mới.
        using var replayMessage = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/contracts/{contract.Id}/change-requests")
        {
            Content = JsonContent.Create(new SubmitContractChangeRequest(
                "ExtendTerm",
                "Đề nghị gia hạn thời hạn hợp đồng thêm 12 tháng đến hết năm 2027.",
                "Nhu cầu vận chuyển tuyến cảng Cái Mép tăng cao."))
        };
        replayMessage.Headers.Add("Idempotency-Key", idempotencyKey);
        var replayRes = await client.SendAsync(replayMessage);
        Assert.Equal(HttpStatusCode.Created, replayRes.StatusCode);
        var replayed = (await replayRes.Content.ReadFromJsonAsync<SubmitContractChangeResponse>())!;
        Assert.Equal(created.Id, replayed.Id);
        Assert.Equal(created.RequestCode, replayed.RequestCode);

        // Kiểm tra danh sách lịch sử đề nghị thay đổi và chi tiết hợp đồng.
        var changeRequests = (await client.GetFromJsonAsync<List<PortalContractChangeRequestItemDto>>(
            $"/api/v1/customer-portal/change-requests?contractId={contract.Id}"))!;
        Assert.Equal(created.RequestCode, Assert.Single(changeRequests).RequestCode);

        var detail = (await client.GetFromJsonAsync<PortalContractDetailDto>($"/api/v1/customer-portal/contracts/{contract.Id}"))!;
        Assert.Equal(created.RequestCode, Assert.Single(detail.ChangeRequests).RequestCode);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var persistedContract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal(contract.Status, persistedContract.Status);
        Assert.Equal(contract.Version, persistedContract.Version);
        Assert.Equal(contract.ContentVersion, persistedContract.ContentVersion);
        Assert.Equal(contract.ContractValue, persistedContract.ContractValue);

        var savedRequest = await db.Set<CustomerRequest>().AsNoTracking().SingleAsync(r => r.Id == created.Id);
        Assert.Equal(CustomerPortalContractsService.ContractChangeRequestType, savedRequest.RequestType);
        Assert.Equal(CustomerPortalContractsService.ContractRelatedEntityType, savedRequest.RelatedEntityType);
        Assert.Equal(contract.Id, savedRequest.RelatedEntityId);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, savedRequest.AssignedTo);

        var notification = await db.Set<Notification>().AsNoTracking()
            .SingleOrDefaultAsync(n => n.RelatedEntityId == created.Id && n.NotificationType == "ContractChangeRequested");
        Assert.NotNull(notification);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, notification.RecipientUserId);

        var auditLog = await db.Set<SystemAuditLog>().AsNoTracking()
            .SingleOrDefaultAsync(l => l.EntityId == created.Id && l.Action == "SubmitContractChangeRequest");
        Assert.NotNull(auditLog);
        Assert.Equal(created.RequestCode, auditLog.EntityCode);
    }

    private static string NextTaxCode()
    {
        var next = Interlocked.Increment(ref _taxCodeSequence);
        return (1_000_000_000L + (next % 8_999_999_999L)).ToString();
    }

    private HttpClient PortalClient(string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private async Task<(string Email, RegisterResponse Registered)> CreateActiveAccountAsync(string? taxCode = null)
    {
        var client = api.CreateClient();
        var email = $"portal-contract-{Guid.NewGuid():N}@customer.example.com";
        var register = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts", new RegisterCustomerAccountInput(
            CompanyName: "Công ty TNHH Hàng Hải Test",
            TaxCode: taxCode ?? NextTaxCode(),
            ContactName: "Nguyễn Văn Test",
            Email: email,
            Phone: "0909123456",
            Password: Password,
            ConfirmPassword: Password));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var registered = (await register.Content.ReadFromJsonAsync<RegisterResponse>())!;
        var token = registered.ActivationUrl!.Split("token=")[1];
        var activate = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(Uri.UnescapeDataString(token)));
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);
        return (email, registered);
    }

    private async Task<CustomerLoginResponse> LoginPortalAsync(string email)
    {
        var client = api.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(email, Password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerLoginResponse>())!;
    }

    private Customer SeedCustomer(string taxCode)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-2026-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = "Khách hàng Hợp đồng " + taxCode,
            TaxCode = taxCode,
            Address = "TP. Hồ Chí Minh",
            Representative = "Nguyễn Văn A",
            ContactPerson = "Nguyễn Văn Liên Hệ",
            Phone = "0281234567",
            Email = $"corp-{taxCode}@customer.local",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(customer);
        db.SaveChanges();
        return customer;
    }

    private async Task<StoredAttachment> SaveAttachmentAsync(string fileName, string visibility)
    {
        using var scope = api.Services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
        var bytes = Encoding.UTF8.GetBytes("%PDF-1.4\n%portal-contract-test\n");
        await using var stream = new MemoryStream(bytes);
        var formFile = new FormFile(stream, 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };
        var attachmentId = Guid.NewGuid();
        var stored = await storage.SaveAsync(attachmentId, formFile, CancellationToken.None);
        return new StoredAttachment(
            Id: attachmentId,
            FileName: fileName,
            ContentType: "application/pdf",
            SizeBytes: stored.SizeBytes,
            ChecksumSha256: stored.ChecksumSha256,
            StoragePath: stored.StoragePath,
            UploadedById: IdentitySeed.Users.MinhAnh.Id,
            UploadedAt: DateTimeOffset.UtcNow,
            Visibility: visibility);
    }

    private Contract SeedContract(
        Guid customerId,
        ContractStatus status,
        bool isAddendum = false,
        Guid? parentContractId = null,
        string? code = null,
        string? changeTypes = null,
        Guid? createdBy = null,
        IReadOnlyList<StoredAttachment>? attachments = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = code ?? (isAddendum
                ? $"HD-{Guid.NewGuid():N}"[..10].ToUpperInvariant() + "-PL01"
                : $"HD-{Guid.NewGuid():N}"[..12].ToUpperInvariant()),
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            IsAddendum = isAddendum,
            ParentContractId = parentContractId,
            Name = (isAddendum ? "Phụ lục hợp đồng " : "Hợp đồng dịch vụ ") + Guid.NewGuid().ToString("N")[..4],
            EffectiveDate = now.AddDays(-5),
            ExpiryDate = now.AddMonths(12),
            ContractValue = 750_000_000m,
            Currency = "VND",
            PaymentTerms = "Thanh toán trong 15 ngày.",
            ServiceTerms = "Vận chuyển và bốc xếp hàng hóa.",
            ChangeTypes = changeTypes,
            Status = status,
            Attachments = attachments is not null ? StoredAttachments.ToJson(attachments) : "[]",
            CreatedBy = createdBy ?? IdentitySeed.Users.MinhAnh.Id,
            CreatedAt = now
        };
        db.Add(contract);
        db.SaveChanges();
        return contract;
    }
}
