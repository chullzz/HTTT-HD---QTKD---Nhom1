using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.CustomerPortal;

/// <summary>
/// Kiểm thử tích hợp Cổng khách hàng: Xem sản lượng dịch vụ theo kỳ (UC-58, PB-59, TASK-96).
/// </summary>
[Collection(ApiCollection.Name)]
public class CustomerPortalProductionVolumesTests(ApiFactory api)
{
    private const string Password = "KhachHang@123";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static long _taxCodeSequence = (DateTimeOffset.UtcNow.Ticks + 700_000) % 1_000_000_000;
    private static int _periodOffsetSequence;

    private sealed record RegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);
    private sealed record ErrorResponse(string Code, string Message, Dictionary<string, string[]>? Errors);

    private sealed record AttachmentDto(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt);
    private sealed record ServiceSummaryDto(Guid ServiceId, string ServiceCode, string ServiceName, string Unit, decimal TotalQuantity, int EntryCount);
    private sealed record ContractFilterOptionDto(Guid Id, string Code, string Name);
    private sealed record ServiceFilterOptionDto(Guid Id, string Code, string Name);
    private sealed record FilterOptionsDto(List<ContractFilterOptionDto> Contracts, List<ServiceFilterOptionDto> Services);

    private sealed record PeriodListItemDto(
        Guid PeriodId,
        Guid ContractId,
        string ContractCode,
        string ContractName,
        string PeriodName,
        DateTimeOffset PeriodStart,
        DateTimeOffset PeriodEnd,
        string ReconciliationStatus,
        DateTimeOffset? ReconciliationDueAt,
        bool IsLocked,
        string ConfirmationState,
        int StatementVersion,
        List<ServiceSummaryDto> ServiceSummaries);

    private sealed record PeriodListResponseDto(
        List<PeriodListItemDto> Items,
        int TotalCount,
        FilterOptionsDto FilterOptions);

    private sealed record PeriodSummaryDto(
        Guid Id,
        Guid ContractId,
        string ContractCode,
        string ContractName,
        string PeriodName,
        DateTimeOffset PeriodStart,
        DateTimeOffset PeriodEnd,
        string ReconciliationStatus,
        DateTimeOffset? ReconciliationDueAt,
        bool IsLocked,
        string ConfirmationState,
        int StatementVersion,
        bool StatementDownloadable,
        List<AttachmentDto> StatementAttachments);

    private sealed record VolumeItemDto(
        Guid Id,
        Guid ServiceId,
        string ServiceCode,
        string ServiceName,
        DateTimeOffset OccurrenceDate,
        decimal Quantity,
        string Unit,
        string? DocumentNumber,
        DateTimeOffset? DocumentDate,
        List<AttachmentDto> Attachments);

    private sealed record PeriodDetailResponseDto(
        PeriodSummaryDto Period,
        List<ServiceFilterOptionDto> AvailableServices,
        List<ServiceSummaryDto> SummaryByService,
        List<VolumeItemDto> Volumes);

    [Fact]
    public async Task Anonymous_and_internal_tokens_return_401_and_unlinked_account_returns_403_not_linked()
    {
        var samplePeriodId = Guid.NewGuid();
        var sampleVolumeId = Guid.NewGuid();
        var sampleAttachmentId = Guid.NewGuid();
        var anonymous = api.CreateClient();
        var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/v1/customer-portal/production-periods")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await opsStaff.GetAsync("/api/v1/customer-portal/production-periods")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await opsStaff.GetAsync($"/api/v1/customer-portal/production-periods/{samplePeriodId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await opsStaff.GetAsync($"/api/v1/customer-portal/production-periods/{samplePeriodId}/statement?format=pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await opsStaff.GetAsync($"/api/v1/customer-portal/production-periods/{samplePeriodId}/volumes/{sampleVolumeId}/attachments/{sampleAttachmentId}")).StatusCode);

        var (unlinkedEmail, _) = await CreateActiveAccountAsync();
        var unlinkedLogin = await LoginPortalAsync(unlinkedEmail);
        var unlinkedClient = PortalClient(unlinkedLogin.AccessToken);

        var listRes = await unlinkedClient.GetAsync("/api/v1/customer-portal/production-periods");
        Assert.Equal(HttpStatusCode.Forbidden, listRes.StatusCode);
        var error = await listRes.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.Equal("customer_portal.not_linked", error?.Code);

        var detailRes = await unlinkedClient.GetAsync($"/api/v1/customer-portal/production-periods/{samplePeriodId}");
        Assert.Equal(HttpStatusCode.Forbidden, detailRes.StatusCode);
    }

    [Fact]
    public async Task List_filters_by_contract_period_service_status_and_isolates_customers()
    {
        var customerA = SeedCustomer(NextTaxCode());
        var customerB = SeedCustomer(NextTaxCode());
        var (service1, service2) = SeedServices();

        var activeContractA = SeedContract(customerA.Id, ContractStatus.Active);
        var draftContractA = SeedContract(customerA.Id, ContractStatus.Draft);
        var activeContractB = SeedContract(customerB.Id, ContractStatus.Active);

        var periodA1 = SeedPeriod(activeContractA.Id, "Kỳ 01/2026 A", ReconciliationStatuses.Agreed, isLocked: true, statementVersion: 1);
        var periodA2 = SeedPeriod(activeContractA.Id, "Kỳ 02/2026 A", ReconciliationStatuses.PendingCustomerReconciliation, isLocked: false, statementVersion: 1);
        var periodADraft = SeedPeriod(draftContractA.Id, "Kỳ Draft A", ReconciliationStatuses.Agreed, isLocked: true, statementVersion: 1);
        var periodB1 = SeedPeriod(activeContractB.Id, "Kỳ 01/2026 B", ReconciliationStatuses.Agreed, isLocked: true, statementVersion: 1);

        // 2 dòng sản lượng cùng kỳ để kiểm chứng không nhân bản kỳ
        SeedVolume(periodA1.Id, service1.Id, 10m, "Container");
        SeedVolume(periodA1.Id, service1.Id, 5m, "Container");
        SeedVolume(periodA1.Id, service2.Id, 20m, "Tấn");
        SeedVolume(periodA2.Id, service2.Id, 8m, "Tấn");
        SeedVolume(periodADraft.Id, service1.Id, 99m, "Container");
        SeedVolume(periodB1.Id, service1.Id, 50m, "Container");

        var (emailA, _) = await CreateActiveAccountAsync(customerA.TaxCode);
        var loginA = await LoginPortalAsync(emailA);
        var clientA = PortalClient(loginA.AccessToken);

        // Danh sách tổng của A: chỉ thấy periodA1, periodA2 (ẩn Draft của A và ẩn toàn bộ B)
        var allRes = await clientA.GetAsync("/api/v1/customer-portal/production-periods");
        Assert.Equal(HttpStatusCode.OK, allRes.StatusCode);
        var allData = (await allRes.Content.ReadFromJsonAsync<PeriodListResponseDto>(JsonOptions))!;
        Assert.Equal(2, allData.TotalCount);
        Assert.Equal(2, allData.Items.Count);
        Assert.Contains(allData.Items, x => x.PeriodId == periodA1.Id && x.ConfirmationState == "Confirmed" && x.IsLocked);
        Assert.Contains(allData.Items, x => x.PeriodId == periodA2.Id && x.ConfirmationState == "PendingConfirmation" && !x.IsLocked);
        Assert.DoesNotContain(allData.Items, x => x.PeriodId == periodADraft.Id || x.PeriodId == periodB1.Id);

        // Lọc theo service1 chỉ ra periodA1 và không nhân bản
        var byService = (await clientA.GetFromJsonAsync<PeriodListResponseDto>(
            $"/api/v1/customer-portal/production-periods?serviceId={service1.Id}", JsonOptions))!;
        var singleByService = Assert.Single(byService.Items);
        Assert.Equal(periodA1.Id, singleByService.PeriodId);
        var svc1Summary = Assert.Single(singleByService.ServiceSummaries, s => s.ServiceId == service1.Id);
        Assert.Equal(15m, svc1Summary.TotalQuantity);
        Assert.Equal(2, svc1Summary.EntryCount);

        // Lọc theo contractId + periodId + reconciliationStatus
        var byStatus = (await clientA.GetFromJsonAsync<PeriodListResponseDto>(
            $"/api/v1/customer-portal/production-periods?contractId={activeContractA.Id}&periodId={periodA2.Id}&reconciliationStatus={ReconciliationStatuses.PendingCustomerReconciliation}",
            JsonOptions))!;
        Assert.Equal(periodA2.Id, Assert.Single(byStatus.Items).PeriodId);

        // Truyền contractId hoặc periodId của khách hàng B phải trả danh sách rỗng
        var crossContract = (await clientA.GetFromJsonAsync<PeriodListResponseDto>(
            $"/api/v1/customer-portal/production-periods?contractId={activeContractB.Id}", JsonOptions))!;
        Assert.Empty(crossContract.Items);
        Assert.Equal(0, crossContract.TotalCount);

        var crossPeriod = (await clientA.GetFromJsonAsync<PeriodListResponseDto>(
            $"/api/v1/customer-portal/production-periods?periodId={periodB1.Id}", JsonOptions))!;
        Assert.Empty(crossPeriod.Items);
    }

    [Fact]
    public async Task Detail_returns_volumes_summary_confirmation_state_and_hides_internal_fields_and_attachments()
    {
        var customer = SeedCustomer(NextTaxCode());
        var (service1, service2) = SeedServices();
        var contract = SeedContract(customer.Id, ContractStatus.Active);

        var customerFile = await SaveAttachmentAsync("bien-ban-giao-nhan.pdf", "application/pdf", AttachmentVisibilities.Customer);
        var internalFile = await SaveAttachmentAsync("ghi-chu-noi-bo-khai-thac.pdf", "application/pdf", AttachmentVisibilities.Internal);
        var reconInternalFile = await SaveAttachmentAsync("bang-chung-noi-bo.pdf", "application/pdf", AttachmentVisibilities.Internal);
        var statementPdf = await SaveAttachmentAsync("ban-ke-san-luong-v1.pdf", "application/pdf", AttachmentVisibilities.Customer);

        var period = SeedPeriod(
            contract.Id,
            "Kỳ 03/2026",
            ReconciliationStatuses.PendingCustomerReconciliation,
            isLocked: false,
            statementVersion: 1,
            statementAttachments: [statementPdf],
            reconciliationAttachments: [reconInternalFile],
            warnings: """[{"code":"ANOMALY_SPIKE","message":"Cảnh báo nội bộ tăng đột biến"}]""");

        var vol1 = SeedVolume(
            period.Id,
            service1.Id,
            12.5m,
            "Container",
            documentNumber: "BL-2026-001",
            attachments: [customerFile, internalFile],
            adjustedBy: IdentitySeed.Users.MinhHoang.Id);
        SeedVolume(period.Id, service2.Id, 40m, "Tấn", documentNumber: "DO-2026-002");

        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var res = await client.GetAsync($"/api/v1/customer-portal/production-periods/{period.Id}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var rawJson = await res.Content.ReadAsStringAsync();

        // Không lộ cảnh báo nội bộ, chứng từ đối soát nội bộ, nhân viên thao tác hay tệp Visibility = Internal
        Assert.DoesNotContain("ANOMALY_SPIKE", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ghi-chu-noi-bo-khai-thac.pdf", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bang-chung-noi-bo.pdf", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("adjustedBy", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reconciliationAttachments", rawJson, StringComparison.OrdinalIgnoreCase);

        var detail = JsonSerializer.Deserialize<PeriodDetailResponseDto>(rawJson, JsonOptions)!;
        Assert.Equal(period.Id, detail.Period.Id);
        Assert.Equal("PendingConfirmation", detail.Period.ConfirmationState);
        Assert.True(detail.Period.StatementDownloadable);
        Assert.Single(detail.Period.StatementAttachments);
        Assert.Equal(2, detail.Volumes.Count);
        Assert.Equal(2, detail.SummaryByService.Count);

        var v1Dto = Assert.Single(detail.Volumes, v => v.Id == vol1.Id);
        Assert.Equal(12.5m, v1Dto.Quantity);
        Assert.Equal("Container", v1Dto.Unit);
        Assert.Equal("BL-2026-001", v1Dto.DocumentNumber);
        var visibleAtt = Assert.Single(v1Dto.Attachments);
        Assert.Equal(customerFile.Id, visibleAtt.Id);
        Assert.Equal("bien-ban-giao-nhan.pdf", visibleAtt.FileName);

        // Lọc theo serviceId ngay trong màn hình chi tiết nhưng AvailableServices vẫn giữ đủ dịch vụ của kỳ
        var filtered = (await client.GetFromJsonAsync<PeriodDetailResponseDto>(
            $"/api/v1/customer-portal/production-periods/{period.Id}?serviceId={service1.Id}", JsonOptions))!;
        Assert.Single(filtered.Volumes);
        Assert.Single(filtered.SummaryByService);
        Assert.Equal(2, filtered.AvailableServices.Count);
        Assert.Contains(filtered.AvailableServices, s => s.Id == service1.Id);
        Assert.Contains(filtered.AvailableServices, s => s.Id == service2.Id);
    }

    [Fact]
    public async Task Cross_customer_detail_and_internal_attachment_download_return_404()
    {
        var customerA = SeedCustomer(NextTaxCode());
        var customerB = SeedCustomer(NextTaxCode());
        var (service1, _) = SeedServices();
        var contractA = SeedContract(customerA.Id, ContractStatus.Active);
        var contractB = SeedContract(customerB.Id, ContractStatus.Active);

        var customerFileA = await SaveAttachmentAsync("chung-tu-kh-a.pdf", "application/pdf", AttachmentVisibilities.Customer, "CUSTOMER-A-FILE");
        var internalFileA = await SaveAttachmentAsync("chung-tu-noi-bo-a.pdf", "application/pdf", AttachmentVisibilities.Internal, "INTERNAL-A-FILE");
        var customerFileB = await SaveAttachmentAsync("chung-tu-kh-b.pdf", "application/pdf", AttachmentVisibilities.Customer, "CUSTOMER-B-FILE");

        var periodA = SeedPeriod(contractA.Id, "Kỳ A", ReconciliationStatuses.Agreed, isLocked: true, statementVersion: 1);
        var periodB = SeedPeriod(contractB.Id, "Kỳ B", ReconciliationStatuses.Agreed, isLocked: true, statementVersion: 1);

        var volA = SeedVolume(periodA.Id, service1.Id, 5m, "Container", attachments: [customerFileA, internalFileA]);
        var volB = SeedVolume(periodB.Id, service1.Id, 7m, "Container", attachments: [customerFileB]);

        var (emailA, _) = await CreateActiveAccountAsync(customerA.TaxCode);
        var loginA = await LoginPortalAsync(emailA);
        var clientA = PortalClient(loginA.AccessToken);

        // Chi tiết kỳ của khách hàng B → 404
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{periodB.Id}")).StatusCode);

        // Tải tệp Customer của A → 200
        var okDownload = await clientA.GetAsync(
            $"/api/v1/customer-portal/production-periods/{periodA.Id}/volumes/{volA.Id}/attachments/{customerFileA.Id}");
        Assert.Equal(HttpStatusCode.OK, okDownload.StatusCode);
        Assert.Equal("CUSTOMER-A-FILE", await okDownload.Content.ReadAsStringAsync());

        // Tải tệp Internal của A → 404
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync(
                $"/api/v1/customer-portal/production-periods/{periodA.Id}/volumes/{volA.Id}/attachments/{internalFileA.Id}")).StatusCode);

        // Tải tệp Customer của B → 404
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync(
                $"/api/v1/customer-portal/production-periods/{periodB.Id}/volumes/{volB.Id}/attachments/{customerFileB.Id}")).StatusCode);
    }

    [Fact]
    public async Task Statement_download_allowed_only_for_pending_customer_or_agreed_periods()
    {
        var customerA = SeedCustomer(NextTaxCode());
        var customerB = SeedCustomer(NextTaxCode());
        var (service1, _) = SeedServices();
        var contractA = SeedContract(customerA.Id, ContractStatus.Active);
        var contractB = SeedContract(customerB.Id, ContractStatus.Active);

        var pdfAtt = await SaveAttachmentAsync("statement-v1.pdf", "application/pdf", AttachmentVisibilities.Customer, "STATEMENT-PDF-CONTENT");
        var xlsxAtt = await SaveAttachmentAsync("statement-v1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", AttachmentVisibilities.Customer, "STATEMENT-XLSX-CONTENT");

        var agreedPeriod = SeedPeriod(contractA.Id, "Kỳ Agreed", ReconciliationStatuses.Agreed, isLocked: true, statementVersion: 1, statementAttachments: [pdfAtt, xlsxAtt]);
        var pendingCustomerPeriod = SeedPeriod(contractA.Id, "Kỳ Chờ KH xác nhận", ReconciliationStatuses.PendingCustomerReconciliation, isLocked: false, statementVersion: 1, statementAttachments: [pdfAtt, xlsxAtt]);
        var pendingReconcilePeriod = SeedPeriod(contractA.Id, "Kỳ Chưa đối soát", ReconciliationStatuses.PendingReconciliation, isLocked: false, statementVersion: 0, statementAttachments: [pdfAtt]);
        var disputedPeriod = SeedPeriod(contractA.Id, "Kỳ Báo sai", ReconciliationStatuses.Disputed, isLocked: false, statementVersion: 1, statementAttachments: [pdfAtt]);
        var reReconcilePeriod = SeedPeriod(contractA.Id, "Kỳ Chờ đối soát lại", ReconciliationStatuses.PendingReReconciliation, isLocked: false, statementVersion: 1, statementAttachments: [pdfAtt]);
        var otherPeriod = SeedPeriod(contractB.Id, "Kỳ Khách B", ReconciliationStatuses.Agreed, isLocked: true, statementVersion: 1, statementAttachments: [pdfAtt]);

        SeedVolume(agreedPeriod.Id, service1.Id, 10m, "Container");
        SeedVolume(pendingCustomerPeriod.Id, service1.Id, 10m, "Container");
        SeedVolume(pendingReconcilePeriod.Id, service1.Id, 10m, "Container");
        SeedVolume(disputedPeriod.Id, service1.Id, 10m, "Container");
        SeedVolume(reReconcilePeriod.Id, service1.Id, 10m, "Container");
        SeedVolume(otherPeriod.Id, service1.Id, 10m, "Container");

        var (emailA, _) = await CreateActiveAccountAsync(customerA.TaxCode);
        var loginA = await LoginPortalAsync(emailA);
        var clientA = PortalClient(loginA.AccessToken);

        // Agreed → tải được cả PDF và Excel
        var pdfRes = await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{agreedPeriod.Id}/statement?format=pdf");
        Assert.Equal(HttpStatusCode.OK, pdfRes.StatusCode);
        Assert.Equal("STATEMENT-PDF-CONTENT", await pdfRes.Content.ReadAsStringAsync());

        var xlsxRes = await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{agreedPeriod.Id}/statement?format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsxRes.StatusCode);
        Assert.Equal("STATEMENT-XLSX-CONTENT", await xlsxRes.Content.ReadAsStringAsync());

        // PendingCustomerReconciliation → tải được theo format lẫn attachmentId
        var pendingCustomerPdf = await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{pendingCustomerPeriod.Id}/statement?format=pdf");
        Assert.Equal(HttpStatusCode.OK, pendingCustomerPdf.StatusCode);
        Assert.Equal("STATEMENT-PDF-CONTENT", await pendingCustomerPdf.Content.ReadAsStringAsync());

        var pendingCustomerById = await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{pendingCustomerPeriod.Id}/statement?attachmentId={xlsxAtt.Id}");
        Assert.Equal(HttpStatusCode.OK, pendingCustomerById.StatusCode);
        Assert.Equal("STATEMENT-XLSX-CONTENT", await pendingCustomerById.Content.ReadAsStringAsync());

        // PendingReconciliation / Disputed / PendingReReconciliation → chặn tải 409 kèm detail/title cho frontend
        var conflictRes = await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{pendingReconcilePeriod.Id}/statement?format=pdf");
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);
        var conflictPayload = await conflictRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var conflictMsg = conflictPayload.GetProperty("message").GetString();
        Assert.False(string.IsNullOrWhiteSpace(conflictMsg));
        Assert.Equal(conflictMsg, conflictPayload.GetProperty("detail").GetString());
        Assert.Equal(conflictMsg, conflictPayload.GetProperty("title").GetString());
        Assert.Equal(StatusCodes.Status409Conflict, conflictPayload.GetProperty("status").GetInt32());

        Assert.Equal(HttpStatusCode.Conflict,
            (await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{disputedPeriod.Id}/statement?format=pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{reReconcilePeriod.Id}/statement?format=pdf")).StatusCode);

        // Kỳ của khách hàng B → 404
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/production-periods/{otherPeriod.Id}/statement?format=pdf")).StatusCode);
    }

    [Fact]
    public async Task Legacy_reconciled_period_status_is_normalized_to_agreed_and_confirmed()
    {
        var customer = SeedCustomer(NextTaxCode());
        var (service1, _) = SeedServices();
        var contract = SeedContract(customer.Id, ContractStatus.Active);
        var legacyPeriod = SeedPeriod(contract.Id, "Kỳ legacy Reconciled", "Reconciled", isLocked: true, statementVersion: 1);
        SeedVolume(legacyPeriod.Id, service1.Id, 15m, "Container");

        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var list = (await client.GetFromJsonAsync<PeriodListResponseDto>(
            $"/api/v1/customer-portal/production-periods?reconciliationStatus={ReconciliationStatuses.Agreed}", JsonOptions))!;
        var item = Assert.Single(list.Items, x => x.PeriodId == legacyPeriod.Id);
        Assert.Equal(ReconciliationStatuses.Agreed, item.ReconciliationStatus);
        Assert.Equal("Confirmed", item.ConfirmationState);

        var detail = (await client.GetFromJsonAsync<PeriodDetailResponseDto>(
            $"/api/v1/customer-portal/production-periods/{legacyPeriod.Id}", JsonOptions))!;
        Assert.Equal(ReconciliationStatuses.Agreed, detail.Period.ReconciliationStatus);
        Assert.Equal("Confirmed", detail.Period.ConfirmationState);
        Assert.True(detail.Period.StatementDownloadable);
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
        var email = $"portal-prod-{Guid.NewGuid():N}@customer.example.com";
        var register = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts", new RegisterCustomerAccountInput(
            CompanyName: "Công ty TNHH Hàng Hải Test",
            TaxCode: taxCode ?? NextTaxCode(),
            ContactName: "Nguyễn Văn Test",
            Email: email,
            Phone: "0909123456",
            Password: Password,
            ConfirmPassword: Password));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var registered = (await register.Content.ReadFromJsonAsync<RegisterResponse>(JsonOptions))!;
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
        return (await response.Content.ReadFromJsonAsync<CustomerLoginResponse>(JsonOptions))!;
    }

    private Customer SeedCustomer(string taxCode)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-2026-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = "Khách hàng Sản lượng " + taxCode,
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

    private (Service Service1, Service Service2) SeedServices()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var token = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = $"Unit-{token}" };
        var tax = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT-{token}", Rate = 0.08m };
        var s1 = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DV1-{token}",
            Name = $"Bốc xếp {token}",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
        };
        var s2 = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DV2-{token}",
            Name = $"Lưu kho {token}",
            ServiceGroupId = CatalogSeed.Groups[1].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
        };
        db.AddRange(unit, tax, s1, s2);
        db.SaveChanges();
        return (s1, s2);
    }

    private Contract SeedContract(Guid customerId, ContractStatus status)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            IsAddendum = false,
            Name = "Hợp đồng dịch vụ " + Guid.NewGuid().ToString("N")[..4],
            EffectiveDate = now.AddMonths(-6),
            ExpiryDate = now.AddMonths(6),
            ContractValue = 500_000_000m,
            Currency = "VND",
            PaymentTerms = "Thanh toán trong 15 ngày.",
            ServiceTerms = "Vận chuyển và bốc xếp.",
            Status = status,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private ProductionPeriod SeedPeriod(
        Guid contractId,
        string name,
        string reconciliationStatus,
        bool isLocked,
        int statementVersion,
        IReadOnlyList<StoredAttachment>? statementAttachments = null,
        IReadOnlyList<StoredAttachment>? reconciliationAttachments = null,
        string warnings = "[]")
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var offset = Interlocked.Increment(ref _periodOffsetSequence) * 30;
        var period = new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = contractId,
            PeriodName = name,
            PeriodStart = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(offset),
            PeriodEnd = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(offset + 25),
            IsLocked = isLocked,
            LockedBy = isLocked ? IdentitySeed.Users.MinhHoang.Id : null,
            LockedAt = isLocked ? DateTimeOffset.UtcNow.AddDays(-1) : null,
            ReconciliationStatus = reconciliationStatus,
            StatementVersion = statementVersion,
            ReconciliationSentAt = statementVersion > 0 ? DateTimeOffset.UtcNow.AddDays(-2) : null,
            ReconciliationDueAt = reconciliationStatus == ReconciliationStatuses.PendingCustomerReconciliation
                ? DateTimeOffset.UtcNow.AddDays(3)
                : null,
            StatementAttachments = statementAttachments is null ? "[]" : StoredAttachments.ToJson(statementAttachments),
            ReconciliationAttachments = reconciliationAttachments is null ? "[]" : StoredAttachments.ToJson(reconciliationAttachments),
            Warnings = warnings,
        };
        db.Add(period);
        db.SaveChanges();
        return period;
    }

    private ProductionVolume SeedVolume(
        Guid periodId,
        Guid serviceId,
        decimal quantity,
        string unit,
        string? documentNumber = null,
        IReadOnlyList<StoredAttachment>? attachments = null,
        Guid? adjustedBy = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var volume = new ProductionVolume
        {
            Id = Guid.NewGuid(),
            PeriodId = periodId,
            ServiceId = serviceId,
            OccurrenceDate = DateTimeOffset.UtcNow.AddDays(-5),
            Quantity = quantity,
            Unit = unit,
            DocumentNumber = documentNumber,
            DocumentDate = documentNumber is null ? null : DateTimeOffset.UtcNow.AddDays(-5),
            Attachments = attachments is null ? "[]" : StoredAttachments.ToJson(attachments),
            AdjustedBy = adjustedBy,
            AdjustedAt = adjustedBy.HasValue ? DateTimeOffset.UtcNow.AddDays(-1) : null,
            CreatedBy = IdentitySeed.Users.MinhHoang.Id,
        };
        db.Add(volume);
        db.SaveChanges();
        return volume;
    }

    private async Task<StoredAttachment> SaveAttachmentAsync(
        string fileName,
        string contentType,
        string visibility,
        string content = "%PDF-1.4\n%test\n")
    {
        using var scope = api.Services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
        var bytes = Encoding.UTF8.GetBytes(content);
        await using var stream = new MemoryStream(bytes);
        var formFile = new FormFile(stream, 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };
        var attachmentId = Guid.NewGuid();
        var stored = await storage.SaveAsync(attachmentId, formFile, CancellationToken.None);
        return new StoredAttachment(
            Id: attachmentId,
            FileName: fileName,
            ContentType: contentType,
            SizeBytes: stored.SizeBytes,
            ChecksumSha256: stored.ChecksumSha256,
            StoragePath: stored.StoragePath,
            UploadedById: IdentitySeed.Users.MinhHoang.Id,
            UploadedAt: DateTimeOffset.UtcNow,
            Visibility: visibility);
    }
}
