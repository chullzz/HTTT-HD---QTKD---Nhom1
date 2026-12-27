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
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.CustomerPortal;

/// <summary>
/// Kiểm thử tích hợp Cổng khách hàng: Xem danh sách và chi tiết Bảng thanh toán (UC-59, PB-60, PAY-03, PAY-05, TASK-96).
/// </summary>
[Collection(ApiCollection.Name)]
public class CustomerPortalPaymentSheetsTests(ApiFactory api)
{
    private const string Password = "KhachHang@123";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static long _taxCodeSequence = (DateTimeOffset.UtcNow.Ticks + 800_000) % 1_000_000_000;
    private static int _periodOffsetSequence;

    private sealed record RegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);
    private sealed record ErrorResponse(string Code, string Message, Dictionary<string, string[]>? Errors);

    private sealed record PaymentSheetLinkDto(Guid Id, string Code, string Status, bool IsAdjustment, string? AdjustmentKind);

    private sealed record PaymentSheetLineDto(
        Guid Id,
        Guid ServiceId,
        string ServiceCode,
        string ServiceName,
        Guid PriceListId,
        string PriceListCode,
        int PriceListVersion,
        string Unit,
        decimal Quantity,
        decimal UnitPrice,
        decimal LineTotal,
        decimal TaxRate,
        decimal TaxAmount,
        decimal? PreviousQuantity,
        decimal? PreviousUnitPrice);

    private sealed record EsignSummaryDto(
        Guid SessionId,
        string Status,
        int? CurrentRoundOrder,
        string? CurrentRoundParty,
        string? CurrentRoundSignerName,
        bool CanCustomerSign);

    private sealed record AttachmentDto(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt, string Source);

    private sealed record ListItemDto(
        Guid Id,
        string Code,
        Guid ContractId,
        string ContractCode,
        Guid PeriodId,
        string PeriodName,
        DateTimeOffset PeriodStart,
        DateTimeOffset PeriodEnd,
        bool IsAdjustment,
        string? AdjustmentKind,
        Guid? OriginalPaymentSheetId,
        decimal Subtotal,
        decimal TotalTax,
        decimal GrandTotal,
        string Status,
        string? ReconciliationStatus,
        string ApprovalStatus,
        string? EsignStatus,
        bool IsEffective);

    private sealed record ListResponseDto(List<ListItemDto> Items, int TotalCount);

    private sealed record DetailResponseDto(
        Guid Id,
        string Code,
        Guid ContractId,
        string ContractCode,
        string ContractName,
        Guid PeriodId,
        string PeriodName,
        DateTimeOffset PeriodStart,
        DateTimeOffset PeriodEnd,
        bool IsAdjustment,
        string? AdjustmentKind,
        string? AdjustmentReason,
        PaymentSheetLinkDto? OriginalPaymentSheet,
        PaymentSheetLinkDto? AdjustmentPaymentSheet,
        bool IsEffective,
        bool IsReadOnly,
        string Status,
        string? ReconciliationStatus,
        string ApprovalStatus,
        EsignSummaryDto? EsignSessionSummary,
        decimal Subtotal,
        decimal TotalTax,
        decimal GrandTotal,
        List<PaymentSheetLineDto> Lines,
        List<AttachmentDto> Attachments,
        List<string> AllowedActions);

    [Fact]
    public async Task Anonymous_and_internal_tokens_return_401_and_unlinked_account_returns_403_not_linked()
    {
        var sampleId = Guid.NewGuid();
        var sampleAttachmentId = Guid.NewGuid();
        var anonymous = api.CreateClient();
        var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/v1/customer-portal/payment-sheets")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await accountant.GetAsync("/api/v1/customer-portal/payment-sheets")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await accountant.GetAsync($"/api/v1/customer-portal/payment-sheets/{sampleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await accountant.GetAsync($"/api/v1/customer-portal/payment-sheets/{sampleId}/attachments/{sampleAttachmentId}")).StatusCode);

        var (unlinkedEmail, _) = await CreateActiveAccountAsync();
        var unlinkedLogin = await LoginPortalAsync(unlinkedEmail);
        var unlinkedClient = PortalClient(unlinkedLogin.AccessToken);

        var listRes = await unlinkedClient.GetAsync("/api/v1/customer-portal/payment-sheets");
        Assert.Equal(HttpStatusCode.Forbidden, listRes.StatusCode);
        var error = await listRes.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.Equal("customer_portal.not_linked", error?.Code);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await unlinkedClient.GetAsync($"/api/v1/customer-portal/payment-sheets/{sampleId}")).StatusCode);

        var attachmentRes = await unlinkedClient.GetAsync(
            $"/api/v1/customer-portal/payment-sheets/{sampleId}/attachments/{sampleAttachmentId}");
        Assert.Equal(HttpStatusCode.Forbidden, attachmentRes.StatusCode);
        var attachmentError = await attachmentRes.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.Equal("customer_portal.not_linked", attachmentError?.Code);
    }

    [Fact]
    public async Task List_filters_by_contract_period_status_whitelist_and_isolates_customers()
    {
        var customerA = SeedCustomer(NextTaxCode());
        var customerB = SeedCustomer(NextTaxCode());
        var contractA = SeedContract(customerA.Id);
        var contractB = SeedContract(customerB.Id);
        var periodA1 = SeedPeriod(contractA.Id, "Kỳ 01/2026 A");
        var periodA2 = SeedPeriod(contractA.Id, "Kỳ 02/2026 A");
        var periodA3 = SeedPeriod(contractA.Id, "Kỳ 03/2026 A");
        var periodADraft = SeedPeriod(contractA.Id, "Kỳ Draft A");
        var periodARev = SeedPeriod(contractA.Id, "Kỳ Revision A");
        var periodARej = SeedPeriod(contractA.Id, "Kỳ Rejected A");
        var periodACancel = SeedPeriod(contractA.Id, "Kỳ Cancelled A");
        var periodB1 = SeedPeriod(contractB.Id, "Kỳ 01/2026 B");

        var waitingSheet = SeedPaymentSheet(customerA.Id, contractA.Id, periodA1.Id, "WaitingCustomer", reconciliationStatus: null);
        var approvedSheet = SeedPaymentSheet(customerA.Id, contractA.Id, periodA2.Id, "Approved", reconciliationStatus: "Agreed");
        var publishedSheet = SeedPaymentSheet(customerA.Id, contractA.Id, periodA3.Id, "Published", reconciliationStatus: "CustomerAgreed");

        // 4 trạng thái nội bộ / hủy phải bị loại khỏi danh sách Cổng KH
        var draftSheet = SeedPaymentSheet(customerA.Id, contractA.Id, periodADraft.Id, "Draft");
        var revisionSheet = SeedPaymentSheet(customerA.Id, contractA.Id, periodARev.Id, "RevisionRequested");
        var rejectedSheet = SeedPaymentSheet(customerA.Id, contractA.Id, periodARej.Id, "Rejected");
        var cancelledSheet = SeedPaymentSheet(customerA.Id, contractA.Id, periodACancel.Id, "Cancelled");

        // Bảng thanh toán của Khách hàng B
        var otherSheet = SeedPaymentSheet(customerB.Id, contractB.Id, periodB1.Id, "Published", reconciliationStatus: "CustomerAgreed");

        var (emailA, _) = await CreateActiveAccountAsync(customerA.TaxCode);
        var loginA = await LoginPortalAsync(emailA);
        var clientA = PortalClient(loginA.AccessToken);

        var allRes = await clientA.GetAsync("/api/v1/customer-portal/payment-sheets");
        Assert.Equal(HttpStatusCode.OK, allRes.StatusCode);
        var all = (await allRes.Content.ReadFromJsonAsync<ListResponseDto>(JsonOptions))!;
        Assert.Equal(3, all.TotalCount);
        Assert.Contains(all.Items, x => x.Id == waitingSheet.Id && x.ReconciliationStatus == "WaitingCustomer");
        Assert.Contains(all.Items, x => x.Id == approvedSheet.Id && x.ReconciliationStatus == "CustomerAgreed");
        Assert.Contains(all.Items, x => x.Id == publishedSheet.Id && x.ReconciliationStatus == "CustomerAgreed");
        Assert.DoesNotContain(all.Items, x =>
            x.Id == draftSheet.Id || x.Id == revisionSheet.Id || x.Id == rejectedSheet.Id || x.Id == cancelledSheet.Id || x.Id == otherSheet.Id);

        // Lọc ?status=Draft phải giao với whitelist → trả rỗng
        var draftFilter = (await clientA.GetFromJsonAsync<ListResponseDto>(
            "/api/v1/customer-portal/payment-sheets?status=Draft", JsonOptions))!;
        Assert.Empty(draftFilter.Items);

        // Lọc theo contractId + periodId + status hợp lệ
        var specific = (await clientA.GetFromJsonAsync<ListResponseDto>(
            $"/api/v1/customer-portal/payment-sheets?contractId={contractA.Id}&periodId={periodA1.Id}&status=WaitingCustomer",
            JsonOptions))!;
        Assert.Equal(waitingSheet.Id, Assert.Single(specific.Items).Id);

        // Truyền contractId của khách hàng B trả rỗng
        var cross = (await clientA.GetFromJsonAsync<ListResponseDto>(
            $"/api/v1/customer-portal/payment-sheets?contractId={contractB.Id}", JsonOptions))!;
        Assert.Empty(cross.Items);
    }

    [Fact]
    public async Task List_status_filter_merges_legacy_reconciled_into_customer_agreed_and_supports_signing()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var periodAgreed = SeedPeriod(contract.Id, "Kỳ CustomerAgreed");
        var periodLegacy = SeedPeriod(contract.Id, "Kỳ Legacy Reconciled");
        var periodSigning = SeedPeriod(contract.Id, "Kỳ Signing");
        var periodApprovedSigning = SeedPeriod(contract.Id, "Kỳ Approved Đang Ký");
        var periodApprovedCancelledSession = SeedPeriod(contract.Id, "Kỳ Approved Phiên Hủy");
        var periodWaiting = SeedPeriod(contract.Id, "Kỳ WaitingCustomer");

        var agreedSheet = SeedPaymentSheet(customer.Id, contract.Id, periodAgreed.Id, "CustomerAgreed", reconciliationStatus: "CustomerAgreed");
        var legacyReconciledSheet = SeedPaymentSheet(customer.Id, contract.Id, periodLegacy.Id, "Reconciled", reconciliationStatus: null);
        var signingSheet = SeedPaymentSheet(customer.Id, contract.Id, periodSigning.Id, "Signing", reconciliationStatus: "Agreed");
        var approvedSigningSheet = SeedPaymentSheet(customer.Id, contract.Id, periodApprovedSigning.Id, "Approved", reconciliationStatus: "CustomerAgreed");
        var approvedCancelledSessionSheet = SeedPaymentSheet(customer.Id, contract.Id, periodApprovedCancelledSession.Id, "Approved", reconciliationStatus: "CustomerAgreed");
        var waitingSheet = SeedPaymentSheet(customer.Id, contract.Id, periodWaiting.Id, "WaitingCustomer", reconciliationStatus: null);

        var esignPdf = await SaveAttachmentAsync("signing-filter.pdf", "application/pdf", AttachmentVisibilities.Customer, "PDF");
        SeedEsignSession(approvedSigningSheet.Id, EsignSessionStatuses.Signing, esignPdf.StoragePath, []);
        SeedEsignSession(approvedCancelledSessionSheet.Id, EsignSessionStatuses.Cancelled, esignPdf.StoragePath, []);

        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var agreedFilter = (await client.GetFromJsonAsync<ListResponseDto>(
            "/api/v1/customer-portal/payment-sheets?status=CustomerAgreed", JsonOptions))!;
        Assert.Equal(2, agreedFilter.TotalCount);
        Assert.Contains(agreedFilter.Items, x => x.Id == agreedSheet.Id && x.ReconciliationStatus == "CustomerAgreed" && x.ApprovalStatus == "NotSubmitted");
        Assert.Contains(agreedFilter.Items, x => x.Id == legacyReconciledSheet.Id && x.ReconciliationStatus == "CustomerAgreed" && x.ApprovalStatus == "NotSubmitted");
        Assert.DoesNotContain(agreedFilter.Items, x => x.Id == signingSheet.Id || x.Id == approvedSigningSheet.Id || x.Id == waitingSheet.Id);

        var signingFilter = (await client.GetFromJsonAsync<ListResponseDto>(
            "/api/v1/customer-portal/payment-sheets?status=Signing", JsonOptions))!;
        Assert.Equal(2, signingFilter.TotalCount);
        Assert.Contains(signingFilter.Items, x => x.Id == signingSheet.Id && x.ApprovalStatus == "Approved" && x.IsEffective);
        Assert.Contains(signingFilter.Items, x => x.Id == approvedSigningSheet.Id && x.EsignStatus == EsignSessionStatuses.Signing && x.IsEffective);
        Assert.DoesNotContain(signingFilter.Items, x => x.Id == approvedCancelledSessionSheet.Id || x.Id == agreedSheet.Id || x.Id == waitingSheet.Id);

        // Kiểm tra payload lỗi từ controller có đủ title/detail khớp message cho toApiError ở frontend
        var missingRes = await client.GetAsync($"/api/v1/customer-portal/payment-sheets/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missingRes.StatusCode);
        var missingPayload = await missingRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var msg = missingPayload.GetProperty("message").GetString();
        Assert.False(string.IsNullOrWhiteSpace(msg));
        Assert.Equal(msg, missingPayload.GetProperty("detail").GetString());
        Assert.Equal(msg, missingPayload.GetProperty("title").GetString());
        Assert.Equal(StatusCodes.Status404NotFound, missingPayload.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Detail_returns_snapshot_lines_across_multiple_price_lists_and_three_status_axes()
    {
        var customer = SeedCustomer(NextTaxCode());
        var service = SeedService();
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ 03/2026");

        var plV1 = SeedPriceList(customer.Id, contract.Id, versionNumber: 1, status: "Superseded");
        var plV2 = SeedPriceList(customer.Id, contract.Id, versionNumber: 2, status: "Superseded", previousVersionId: plV1.Id);
        // Phiên bản Bảng giá v3 mới hơn đang Active không được ảnh hưởng tới snapshot PAY-03
        _ = SeedPriceList(customer.Id, contract.Id, versionNumber: 3, status: "Active", previousVersionId: plV2.Id);

        var (email, registered) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var sheet = SeedPaymentSheet(
            customer.Id,
            contract.Id,
            period.Id,
            status: "Approved",
            reconciliationStatus: "CustomerAgreed",
            subtotal: 2_200_000m,
            totalTax: 176_000m,
            grandTotal: 2_376_000m);

        SeedPaymentSheetLine(sheet.Id, service.Id, plV1.Id, "Container", 10m, 100_000m, 1_000_000m, 0.08m, 80_000m);
        SeedPaymentSheetLine(sheet.Id, service.Id, plV2.Id, "Container", 10m, 120_000m, 1_200_000m, 0.08m, 96_000m);

        var esignPdf = await SaveAttachmentAsync("payment-sheet-esign.pdf", "application/pdf", AttachmentVisibilities.Customer, "ESIGN-PDF-BYTES");
        var session = SeedEsignSession(
            sheet.Id,
            status: EsignSessionStatuses.Signing,
            pdfFilePath: esignPdf.StoragePath,
            rounds:
            [
                new EsignSignRoundItem(1, EsignSignerParties.Director, "Hoàng Đức Hùng", "duchung@abc.local", IdentitySeed.Users.DucHung.Id, EsignSignRoundStatuses.Signed, DateTimeOffset.UtcNow.AddHours(-2)),
                new EsignSignRoundItem(2, EsignSignerParties.Customer, "Nguyễn Văn Test", email, registered.Id, EsignSignRoundStatuses.InProgress, null),
            ]);

        var res = await client.GetAsync($"/api/v1/customer-portal/payment-sheets/{sheet.Id}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var detail = (await res.Content.ReadFromJsonAsync<DetailResponseDto>(JsonOptions))!;

        Assert.Equal(sheet.Id, detail.Id);
        Assert.True(detail.IsEffective);
        Assert.True(detail.IsReadOnly);
        Assert.Equal("CustomerAgreed", detail.ReconciliationStatus);
        Assert.Equal("Approved", detail.ApprovalStatus);
        Assert.Equal(2_200_000m, detail.Subtotal);
        Assert.Equal(176_000m, detail.TotalTax);
        Assert.Equal(2_376_000m, detail.GrandTotal);

        // PAY-03 & ADR 0018: đủ 2 dòng cùng ServiceId nhưng khác PriceListId giữ nguyên snapshot
        Assert.Equal(2, detail.Lines.Count);
        var lineV1 = Assert.Single(detail.Lines, l => l.PriceListId == plV1.Id);
        Assert.Equal(plV1.Code, lineV1.PriceListCode);
        Assert.Equal(1, lineV1.PriceListVersion);
        Assert.Equal(100_000m, lineV1.UnitPrice);
        Assert.Equal(1_000_000m, lineV1.LineTotal);
        Assert.Equal(0.08m, lineV1.TaxRate);
        Assert.Equal(80_000m, lineV1.TaxAmount);

        var lineV2 = Assert.Single(detail.Lines, l => l.PriceListId == plV2.Id);
        Assert.Equal(plV2.Code, lineV2.PriceListCode);
        Assert.Equal(2, lineV2.PriceListVersion);
        Assert.Equal(120_000m, lineV2.UnitPrice);
        Assert.Equal(1_200_000m, lineV2.LineTotal);

        // Trục 3: Phiên ký điện tử
        Assert.NotNull(detail.EsignSessionSummary);
        Assert.Equal(session.Id, detail.EsignSessionSummary.SessionId);
        Assert.Equal(EsignSessionStatuses.Signing, detail.EsignSessionSummary.Status);
        Assert.Equal(2, detail.EsignSessionSummary.CurrentRoundOrder);
        Assert.Equal(EsignSignerParties.Customer, detail.EsignSessionSummary.CurrentRoundParty);
        Assert.True(detail.EsignSessionSummary.CanCustomerSign);
        Assert.Contains("Sign", detail.AllowedActions);
        Assert.DoesNotContain("Edit", detail.AllowedActions);

        // Tải được PDF ký điện tử
        var pdfAtt = Assert.Single(detail.Attachments, a => a.Source == "EsignPdf");
        var pdfRes = await client.GetAsync($"/api/v1/customer-portal/payment-sheets/{sheet.Id}/attachments/{pdfAtt.Id}");
        Assert.Equal(HttpStatusCode.OK, pdfRes.StatusCode);
        Assert.Equal("ESIGN-PDF-BYTES", await pdfRes.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Legacy_and_null_reconciliation_status_are_normalized_and_adjustment_links_resolved()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var periodOrig = SeedPeriod(contract.Id, "Kỳ 04/2026 Gốc");
        var periodDisp = SeedPeriod(contract.Id, "Kỳ 05/2026 Báo sai");
        var periodWait = SeedPeriod(contract.Id, "Kỳ 06/2026 Chờ đối soát");

        var expiredOriginal = SeedPaymentSheet(customer.Id, contract.Id, periodOrig.Id, "Expired", reconciliationStatus: "Agreed");
        var adjustment = SeedPaymentSheet(
            customer.Id,
            contract.Id,
            periodOrig.Id,
            "SigningComplete",
            reconciliationStatus: "Agreed",
            isAdjustment: true,
            originalPaymentSheetId: expiredOriginal.Id);
        var disputedSheet = SeedPaymentSheet(customer.Id, contract.Id, periodDisp.Id, "CustomerDisputed", reconciliationStatus: "Disputed");
        var waitingNullRecon = SeedPaymentSheet(customer.Id, contract.Id, periodWait.Id, "WaitingCustomer", reconciliationStatus: null);

        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var origDetail = (await client.GetFromJsonAsync<DetailResponseDto>($"/api/v1/customer-portal/payment-sheets/{expiredOriginal.Id}", JsonOptions))!;
        Assert.False(origDetail.IsEffective);
        Assert.Equal("CustomerAgreed", origDetail.ReconciliationStatus);
        Assert.NotNull(origDetail.AdjustmentPaymentSheet);
        Assert.Equal(adjustment.Id, origDetail.AdjustmentPaymentSheet.Id);

        var adjDetail = (await client.GetFromJsonAsync<DetailResponseDto>($"/api/v1/customer-portal/payment-sheets/{adjustment.Id}", JsonOptions))!;
        Assert.True(adjDetail.IsEffective);
        Assert.True(adjDetail.IsAdjustment);
        Assert.NotNull(adjDetail.OriginalPaymentSheet);
        Assert.Equal(expiredOriginal.Id, adjDetail.OriginalPaymentSheet.Id);

        var dispDetail = (await client.GetFromJsonAsync<DetailResponseDto>($"/api/v1/customer-portal/payment-sheets/{disputedSheet.Id}", JsonOptions))!;
        Assert.False(dispDetail.IsEffective);
        Assert.Equal("CustomerDisputed", dispDetail.ReconciliationStatus);

        var waitDetail = (await client.GetFromJsonAsync<DetailResponseDto>($"/api/v1/customer-portal/payment-sheets/{waitingNullRecon.Id}", JsonOptions))!;
        Assert.True(waitDetail.IsEffective);
        Assert.Equal("WaitingCustomer", waitDetail.ReconciliationStatus);
    }

    [Fact]
    public async Task Cross_customer_revoked_and_internal_attachment_rules_enforced()
    {
        var customerA = SeedCustomer(NextTaxCode());
        var customerB = SeedCustomer(NextTaxCode());
        var contractA = SeedContract(customerA.Id);
        var contractB = SeedContract(customerB.Id);
        var periodA1 = SeedPeriod(contractA.Id, "Kỳ A1");
        var periodA2 = SeedPeriod(contractA.Id, "Kỳ A2");
        var periodA3 = SeedPeriod(contractA.Id, "Kỳ A3");
        var periodA4 = SeedPeriod(contractA.Id, "Kỳ A4");
        var periodB = SeedPeriod(contractB.Id, "Kỳ B");

        var customerFile = await SaveAttachmentAsync("bang-thanh-toan-kh.pdf", "application/pdf", AttachmentVisibilities.Customer, "VISIBLE-PDF");
        var internalFile = await SaveAttachmentAsync("giai-trinh-noi-bo-kt.pdf", "application/pdf", AttachmentVisibilities.Internal, "SECRET-INTERNAL");

        var approvedA = SeedPaymentSheet(customerA.Id, contractA.Id, periodA1.Id, "Approved", "CustomerAgreed", attachments: [customerFile, internalFile]);
        var draftA = SeedPaymentSheet(customerA.Id, contractA.Id, periodA2.Id, "Draft", attachments: [customerFile]);
        var expiredA = SeedPaymentSheet(customerA.Id, contractA.Id, periodA3.Id, "Expired", "CustomerAgreed", attachments: [customerFile]);
        var disputedA = SeedPaymentSheet(customerA.Id, contractA.Id, periodA4.Id, "CustomerDisputed", "Disputed", attachments: [customerFile]);
        var publishedB = SeedPaymentSheet(customerB.Id, contractB.Id, periodB.Id, "Published", "CustomerAgreed", attachments: [customerFile]);

        var (emailA, registeredA) = await CreateActiveAccountAsync(customerA.TaxCode);
        var loginA = await LoginPortalAsync(emailA);
        var clientA = PortalClient(loginA.AccessToken);

        // Truy cập bảng thanh toán của khách hàng B → 404
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/payment-sheets/{publishedB.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/payment-sheets/{publishedB.Id}/attachments/{customerFile.Id}")).StatusCode);

        // Truy cập bản nội bộ Draft → 409
        Assert.Equal(HttpStatusCode.Conflict,
            (await clientA.GetAsync($"/api/v1/customer-portal/payment-sheets/{draftA.Id}")).StatusCode);

        // Chi tiết bảng Approved không chứa tệp Internal
        var detailRaw = await (await clientA.GetAsync($"/api/v1/customer-portal/payment-sheets/{approvedA.Id}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("giai-trinh-noi-bo-kt.pdf", detailRaw, StringComparison.OrdinalIgnoreCase);

        // Tải tệp Internal → 404
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/payment-sheets/{approvedA.Id}/attachments/{internalFile.Id}")).StatusCode);

        // Tải tệp Customer của bảng Approved → 200 + ghi SystemAuditLog DownloadPaymentSheetAttachment
        var okDownload = await clientA.GetAsync($"/api/v1/customer-portal/payment-sheets/{approvedA.Id}/attachments/{customerFile.Id}");
        Assert.Equal(HttpStatusCode.OK, okDownload.StatusCode);
        Assert.Equal("VISIBLE-PDF", await okDownload.Content.ReadAsStringAsync());

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var dlAudit = await db.Set<SystemAuditLog>().AsNoTracking()
                .FirstOrDefaultAsync(l => l.EntityId == approvedA.Id
                    && l.Action == "DownloadPaymentSheetAttachment"
                    && l.CustomerAccountId == registeredA.Id);
            Assert.NotNull(dlAudit);
        }

        // Bảng Expired hoặc CustomerDisputed không cho tải bản cũ làm bản hiệu lực → 409 (A2)
        Assert.Equal(HttpStatusCode.Conflict,
            (await clientA.GetAsync($"/api/v1/customer-portal/payment-sheets/{expiredA.Id}/attachments/{customerFile.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await clientA.GetAsync($"/api/v1/customer-portal/payment-sheets/{disputedA.Id}/attachments/{customerFile.Id}")).StatusCode);
    }

    [Fact]
    public async Task Esign_pdf_is_hidden_and_blocked_when_session_is_pending_send_failed_or_cancelled()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var pdf = await SaveAttachmentAsync("obsolete-esign.pdf", "application/pdf", AttachmentVisibilities.Customer, "OBSOLETE-PDF");
        foreach (var blockedStatus in new[] { EsignSessionStatuses.PendingSend, EsignSessionStatuses.Failed, EsignSessionStatuses.Cancelled })
        {
            var period = SeedPeriod(contract.Id, $"Kỳ {blockedStatus}");
            var sheet = SeedPaymentSheet(customer.Id, contract.Id, period.Id, "Approved", "CustomerAgreed");
            var session = SeedEsignSession(sheet.Id, blockedStatus, pdf.StoragePath, []);

            var detail = (await client.GetFromJsonAsync<DetailResponseDto>(
                $"/api/v1/customer-portal/payment-sheets/{sheet.Id}", JsonOptions))!;
            Assert.DoesNotContain(detail.Attachments, a => a.Source == "EsignPdf");

            var dlRes = await client.GetAsync($"/api/v1/customer-portal/payment-sheets/{sheet.Id}/attachments/{session.Id}");
            Assert.Equal(HttpStatusCode.NotFound, dlRes.StatusCode);
        }
    }

    [Fact]
    public async Task Approved_and_signed_payment_sheets_reject_direct_modification_and_record_view_audit()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ 05/2026");
        var signedSheet = SeedPaymentSheet(customer.Id, contract.Id, period.Id, "SigningComplete", "CustomerAgreed");

        var (email, registered) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        // PAY-05: Không có endpoint sửa/xóa trực tiếp trên Cổng KH (bị chặn 405 hoặc 401 khi khớp fallback scheme)
        var putRes = await client.PutAsJsonAsync($"/api/v1/customer-portal/payment-sheets/{signedSheet.Id}", new { grandTotal = 0 });
        var patchRes = await client.PatchAsJsonAsync($"/api/v1/customer-portal/payment-sheets/{signedSheet.Id}", new { grandTotal = 0 });
        var deleteRes = await client.DeleteAsync($"/api/v1/customer-portal/payment-sheets/{signedSheet.Id}");
        Assert.Contains(putRes.StatusCode, new[] { HttpStatusCode.MethodNotAllowed, HttpStatusCode.Unauthorized });
        Assert.Contains(patchRes.StatusCode, new[] { HttpStatusCode.MethodNotAllowed, HttpStatusCode.Unauthorized });
        Assert.Contains(deleteRes.StatusCode, new[] { HttpStatusCode.MethodNotAllowed, HttpStatusCode.Unauthorized });

        // Xem chi tiết chỉ đọc và ghi nhật ký ViewPaymentSheet mà không thay đổi PaymentSheet
        var res = await client.GetAsync($"/api/v1/customer-portal/payment-sheets/{signedSheet.Id}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var persisted = await db.Set<PaymentSheet>().AsNoTracking().SingleAsync(p => p.Id == signedSheet.Id);
        Assert.Equal("SigningComplete", persisted.Status);
        Assert.Equal(signedSheet.Version, persisted.Version);
        Assert.Equal(signedSheet.GrandTotal, persisted.GrandTotal);

        var viewAudit = await db.Set<SystemAuditLog>().AsNoTracking()
            .FirstOrDefaultAsync(l => l.EntityId == signedSheet.Id
                && l.Action == "ViewPaymentSheet"
                && l.CustomerAccountId == registered.Id);
        Assert.NotNull(viewAudit);
        Assert.Equal("PaymentSheet", viewAudit.EntityType);
        Assert.Equal(signedSheet.Code, viewAudit.EntityCode);
    }

    [Fact]
    public async Task Cancellation_sheet_returns_adjustment_kind_reason_zero_totals_and_expired_original_links_to_cancellation()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ 07/2026 Hủy");

        var original = SeedPaymentSheet(
            customer.Id,
            contract.Id,
            period.Id,
            status: "Expired",
            reconciliationStatus: "CustomerAgreed",
            subtotal: 500_000m,
            totalTax: 40_000m,
            grandTotal: 540_000m);

        var cancellation = SeedPaymentSheet(
            customer.Id,
            contract.Id,
            period.Id,
            status: "SigningComplete",
            reconciliationStatus: "CustomerAgreed",
            subtotal: 0m,
            totalTax: 0m,
            grandTotal: 0m,
            isAdjustment: true,
            originalPaymentSheetId: original.Id,
            adjustmentKind: "Cancellation",
            adjustmentReason: "Hủy do lập trùng kỳ sản lượng.");

        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var list = (await client.GetFromJsonAsync<ListResponseDto>(
            "/api/v1/customer-portal/payment-sheets", JsonOptions))!;
        var listCancellation = Assert.Single(list.Items, x => x.Id == cancellation.Id);
        Assert.True(listCancellation.IsAdjustment);
        Assert.Equal("Cancellation", listCancellation.AdjustmentKind);
        Assert.Equal(0m, listCancellation.GrandTotal);

        var cancelDetail = (await client.GetFromJsonAsync<DetailResponseDto>(
            $"/api/v1/customer-portal/payment-sheets/{cancellation.Id}", JsonOptions))!;
        Assert.True(cancelDetail.IsAdjustment);
        Assert.Equal("Cancellation", cancelDetail.AdjustmentKind);
        Assert.Equal("Hủy do lập trùng kỳ sản lượng.", cancelDetail.AdjustmentReason);
        Assert.Empty(cancelDetail.Lines);
        Assert.Equal(0m, cancelDetail.Subtotal);
        Assert.Equal(0m, cancelDetail.TotalTax);
        Assert.Equal(0m, cancelDetail.GrandTotal);
        Assert.NotNull(cancelDetail.OriginalPaymentSheet);
        Assert.Equal(original.Id, cancelDetail.OriginalPaymentSheet.Id);
        Assert.Null(cancelDetail.OriginalPaymentSheet.AdjustmentKind);

        var originalDetail = (await client.GetFromJsonAsync<DetailResponseDto>(
            $"/api/v1/customer-portal/payment-sheets/{original.Id}", JsonOptions))!;
        Assert.False(originalDetail.IsEffective);
        Assert.NotNull(originalDetail.AdjustmentPaymentSheet);
        Assert.Equal(cancellation.Id, originalDetail.AdjustmentPaymentSheet.Id);
        Assert.Equal("Cancellation", originalDetail.AdjustmentPaymentSheet.AdjustmentKind);
    }

    [Fact]
    public async Task Signing_round_for_different_customer_email_disables_can_customer_sign_and_trims_matching_email()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var periodOther = SeedPeriod(contract.Id, "Kỳ Ký Người Khác");
        var periodPadded = SeedPeriod(contract.Id, "Kỳ Ký Email Có Khoảng Trắng");

        var sheetOtherSigner = SeedPaymentSheet(customer.Id, contract.Id, periodOther.Id, "Approved", "CustomerAgreed");
        var sheetPaddedSigner = SeedPaymentSheet(customer.Id, contract.Id, periodPadded.Id, "Approved", "CustomerAgreed");

        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var pdf = await SaveAttachmentAsync("round-check.pdf", "application/pdf", AttachmentVisibilities.Customer, "ROUND-PDF");
        SeedEsignSession(
            sheetOtherSigner.Id,
            EsignSessionStatuses.Signing,
            pdf.StoragePath,
            [
                new EsignSignRoundItem(1, EsignSignerParties.Director, "Hoàng Đức Hùng", "duchung@abc.local", IdentitySeed.Users.DucHung.Id, EsignSignRoundStatuses.Signed, DateTimeOffset.UtcNow.AddHours(-1)),
                new EsignSignRoundItem(2, EsignSignerParties.Customer, "Người ký khác", "other-signer@customer.example.com", null, EsignSignRoundStatuses.InProgress, null),
            ]);
        SeedEsignSession(
            sheetPaddedSigner.Id,
            EsignSessionStatuses.Signing,
            pdf.StoragePath,
            [
                new EsignSignRoundItem(1, EsignSignerParties.Director, "Hoàng Đức Hùng", "duchung@abc.local", IdentitySeed.Users.DucHung.Id, EsignSignRoundStatuses.Signed, DateTimeOffset.UtcNow.AddHours(-1)),
                new EsignSignRoundItem(2, EsignSignerParties.Customer, "Nguyễn Văn Test", $"  {email.ToUpperInvariant()}  ", null, EsignSignRoundStatuses.InProgress, null),
            ]);

        var otherDetail = (await client.GetFromJsonAsync<DetailResponseDto>(
            $"/api/v1/customer-portal/payment-sheets/{sheetOtherSigner.Id}", JsonOptions))!;
        Assert.NotNull(otherDetail.EsignSessionSummary);
        Assert.False(otherDetail.EsignSessionSummary.CanCustomerSign);
        Assert.DoesNotContain("Sign", otherDetail.AllowedActions);
        Assert.DoesNotContain("DeclineSign", otherDetail.AllowedActions);

        var paddedDetail = (await client.GetFromJsonAsync<DetailResponseDto>(
            $"/api/v1/customer-portal/payment-sheets/{sheetPaddedSigner.Id}", JsonOptions))!;
        Assert.NotNull(paddedDetail.EsignSessionSummary);
        Assert.True(paddedDetail.EsignSessionSummary.CanCustomerSign);
        Assert.Contains("Sign", paddedDetail.AllowedActions);
        Assert.Contains("DeclineSign", paddedDetail.AllowedActions);
    }

    [Fact]
    public async Task Missing_physical_attachment_file_returns_404_attachment_missing()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ Tệp Bị Thiếu");
        var missingAttachment = new StoredAttachment(
            Id: Guid.NewGuid(),
            FileName: "missing-file.pdf",
            ContentType: "application/pdf",
            SizeBytes: 128,
            ChecksumSha256: "abc123",
            StoragePath: $"nonexistent/{Guid.NewGuid():N}.pdf",
            UploadedById: IdentitySeed.Users.ThuHuong.Id,
            UploadedAt: DateTimeOffset.UtcNow,
            Visibility: AttachmentVisibilities.Customer);

        var sheet = SeedPaymentSheet(customer.Id, contract.Id, period.Id, "Approved", "CustomerAgreed", attachments: [missingAttachment]);

        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var res = await client.GetAsync($"/api/v1/customer-portal/payment-sheets/{sheet.Id}/attachments/{missingAttachment.Id}");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        var error = await res.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.Equal("customer_portal.attachment_missing", error?.Code);
    }

    [Fact]
    public async Task Pending_customer_reconciliation_status_normalizes_to_waiting_customer_in_list_and_detail()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ Chờ KH Đối Soát TASK-90");
        var sheet = SeedPaymentSheet(
            customer.Id,
            contract.Id,
            period.Id,
            status: "WaitingCustomer",
            reconciliationStatus: ReconciliationStatuses.PendingCustomerReconciliation);

        var (email, _) = await CreateActiveAccountAsync(customer.TaxCode);
        var login = await LoginPortalAsync(email);
        var client = PortalClient(login.AccessToken);

        var list = (await client.GetFromJsonAsync<ListResponseDto>(
            "/api/v1/customer-portal/payment-sheets", JsonOptions))!;
        var listItem = Assert.Single(list.Items, x => x.Id == sheet.Id);
        Assert.Equal("WaitingCustomer", listItem.ReconciliationStatus);
        Assert.Equal("NotSubmitted", listItem.ApprovalStatus);

        var detail = (await client.GetFromJsonAsync<DetailResponseDto>(
            $"/api/v1/customer-portal/payment-sheets/{sheet.Id}", JsonOptions))!;
        Assert.Equal("WaitingCustomer", detail.ReconciliationStatus);
        Assert.Equal("NotSubmitted", detail.ApprovalStatus);
        Assert.True(detail.IsEffective);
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
        var email = $"portal-pay-{Guid.NewGuid():N}@customer.example.com";
        var register = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts", new RegisterCustomerAccountInput(
            CompanyName: "Công ty TNHH Thanh Toán Test",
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
            Code = $"KH-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = "Khách hàng Thanh toán " + taxCode,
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

    private Service SeedService()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var token = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = $"Cont-{token}" };
        var tax = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT-{token}", Rate = 0.08m };
        var service = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DV-{token}",
            Name = $"Bốc xếp container {token}",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
        };
        db.AddRange(unit, tax, service);
        db.SaveChanges();
        return service;
    }

    private Contract SeedContract(Guid customerId)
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
            Name = "Hợp đồng thanh toán " + Guid.NewGuid().ToString("N")[..4],
            EffectiveDate = now.AddMonths(-6),
            ExpiryDate = now.AddMonths(6),
            ContractValue = 1_000_000_000m,
            Currency = "VND",
            PaymentTerms = "Thanh toán trong 15 ngày.",
            ServiceTerms = "Bốc xếp và lưu kho.",
            Status = ContractStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private ProductionPeriod SeedPeriod(Guid contractId, string name)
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
            IsLocked = true,
            LockedBy = IdentitySeed.Users.MinhHoang.Id,
            LockedAt = DateTimeOffset.UtcNow.AddDays(-2),
            ReconciliationStatus = ReconciliationStatuses.Agreed,
            StatementVersion = 1,
        };
        db.Add(period);
        db.SaveChanges();
        return period;
    }

    private PriceList SeedPriceList(Guid customerId, Guid contractId, int versionNumber, string status, Guid? previousVersionId = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pl = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BG-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            ContractId = contractId,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = versionNumber,
            PreviousVersionId = previousVersionId,
            EffectiveFrom = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            EffectiveTo = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero),
            Status = status,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(pl);
        db.SaveChanges();
        return pl;
    }

    private PaymentSheet SeedPaymentSheet(
        Guid customerId,
        Guid contractId,
        Guid periodId,
        string status,
        string? reconciliationStatus = null,
        decimal subtotal = 1_000_000m,
        decimal totalTax = 80_000m,
        decimal grandTotal = 1_080_000m,
        bool isAdjustment = false,
        Guid? originalPaymentSheetId = null,
        IReadOnlyList<StoredAttachment>? attachments = null,
        string? adjustmentKind = null,
        string? adjustmentReason = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sheet = new PaymentSheet
        {
            Id = Guid.NewGuid(),
            Code = $"TT-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            ContractId = contractId,
            PeriodId = periodId,
            DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
            IsAdjustment = isAdjustment,
            OriginalPaymentSheetId = originalPaymentSheetId,
            AdjustmentKind = adjustmentKind,
            AdjustmentReason = adjustmentReason,
            Subtotal = subtotal,
            TotalTax = totalTax,
            GrandTotal = grandTotal,
            Status = status,
            ReconciliationStatus = reconciliationStatus,
            Attachments = attachments is null ? "[]" : StoredAttachments.ToJson(attachments),
            CreatedBy = IdentitySeed.Users.ThuHuong.Id,
        };
        db.Add(sheet);
        db.SaveChanges();
        return sheet;
    }

    private void SeedPaymentSheetLine(
        Guid paymentSheetId,
        Guid serviceId,
        Guid priceListId,
        string unit,
        decimal quantity,
        decimal unitPrice,
        decimal lineTotal,
        decimal taxRate,
        decimal taxAmount)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Add(new PaymentSheetLine
        {
            Id = Guid.NewGuid(),
            PaymentSheetId = paymentSheetId,
            ServiceId = serviceId,
            PriceListId = priceListId,
            Unit = unit,
            Quantity = quantity,
            UnitPrice = unitPrice,
            LineTotal = lineTotal,
            TaxRate = taxRate,
            TaxAmount = taxAmount,
        });
        db.SaveChanges();
    }

    private EsignSession SeedEsignSession(
        Guid paymentSheetId,
        string status,
        string pdfFilePath,
        IReadOnlyList<EsignSignRoundItem> rounds)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var session = new EsignSession
        {
            Id = Guid.NewGuid(),
            DocumentType = "PaymentSheet",
            DocumentId = paymentSheetId,
            PdfFilePath = pdfFilePath,
            PdfHash = "sha256-test-hash",
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Status = status,
            SignRounds = JsonSerializer.Serialize(rounds, JsonOptions),
            CreatedBy = IdentitySeed.Users.ThuHuong.Id,
        };
        db.Add(session);
        db.SaveChanges();
        return session;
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
            UploadedById: IdentitySeed.Users.ThuHuong.Id,
            UploadedAt: DateTimeOffset.UtcNow,
            Visibility: visibility);
    }
}
