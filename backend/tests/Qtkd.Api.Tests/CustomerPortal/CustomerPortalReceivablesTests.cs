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
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.CustomerPortal;

/// <summary>
/// Kiểm thử tích hợp Cổng khách hàng: Xem công nợ &amp; lịch sử thanh toán (UC-62, PB-63)
/// và Gửi / xử lý đề nghị đối chiếu công nợ / bổ sung chứng từ (UC-63, PB-64; TASK-97).
/// </summary>
[Collection(ApiCollection.Name)]
public class CustomerPortalReceivablesTests(ApiFactory api)
{
    private const string Password = "KhachHang@123";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static long _taxCodeSequence = (DateTimeOffset.UtcNow.Ticks + 700_000) % 1_000_000_000;
    private static int _periodOffsetSequence;

    private sealed record RegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);
    private sealed record ErrorResponse(string Code, string Message, Dictionary<string, string[]>? Errors);

    [Fact]
    public async Task Anonymous_and_internal_tokens_return_401_and_unlinked_account_returns_403_not_linked()
    {
        var sampleId = Guid.NewGuid();
        var sampleAttachmentId = Guid.NewGuid();
        var anonymous = api.CreateClient();
        var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/v1/customer-portal/receivables")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await accountant.GetAsync("/api/v1/customer-portal/receivables")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await accountant.GetAsync($"/api/v1/customer-portal/receivables/{sampleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await accountant.GetAsync($"/api/v1/customer-portal/receivables/{sampleId}/payments/legacy-1/attachments/{sampleAttachmentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await accountant.GetAsync("/api/v1/customer-portal/receivables/reconciliation-requests")).StatusCode);

        var (unlinkedEmail, _) = await CreateActiveAccountAsync();
        var unlinkedLogin = await LoginPortalAsync(unlinkedEmail);
        var unlinkedClient = PortalClient(unlinkedLogin.AccessToken);

        var listRes = await unlinkedClient.GetAsync("/api/v1/customer-portal/receivables");
        Assert.Equal(HttpStatusCode.Forbidden, listRes.StatusCode);
        var error = await listRes.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.Equal("customer_portal.not_linked", error?.Code);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await unlinkedClient.GetAsync($"/api/v1/customer-portal/receivables/{sampleId}")).StatusCode);

        using var submitForm = BuildReconciliationForm(receivableId: sampleId, content: "Đối chiếu");
        using var submitReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = submitForm,
        };
        submitReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await unlinkedClient.SendAsync(submitReq)).StatusCode);
    }

    [Fact]
    public async Task List_and_detail_validate_date_filters_and_sync_immediately_with_recorded_payments()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period1 = SeedPeriod(contract.Id, "Kỳ 01/2026");
        var period2 = SeedPeriod(contract.Id, "Kỳ 02/2026");
        var sheet1 = SeedPaymentSheet(customer.Id, contract.Id, period1.Id, grandTotal: 10_000_000m);
        var sheet2 = SeedPaymentSheet(customer.Id, contract.Id, period2.Id, grandTotal: 5_000_000m);

        var todayVn = ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow);
        var duePast = ReceivableStatuses.ToStoredDueDate(todayVn.AddDays(-5));
        var dueFuture = ReceivableStatuses.ToStoredDueDate(todayVn.AddDays(10));

        // Cố tình lưu status DB là Outstanding dù quá hạn để kiểm tra tính Quá hạn lúc đọc
        var rec1 = SeedReceivable(customer.Id, sheet1.Id, 10_000_000m, 0m, 10_000_000m, duePast, ReceivableStatuses.Outstanding, "[]");
        var rec2 = SeedReceivable(customer.Id, sheet2.Id, 5_000_000m, 5_000_000m, 0m, dueFuture, ReceivableStatuses.Settled,
            JsonSerializer.Serialize(new[]
            {
                new
                {
                    id = Guid.NewGuid(),
                    paidAt = ReceivableStatuses.ToStoredDueDate(todayVn.AddDays(-1)),
                    amount = 5_000_000m,
                    method = "BankTransfer",
                    documentNumber = "UNC-2026-001",
                    note = "Thanh toán đủ",
                }
            }, JsonOptions));

        var client = await CreateLinkedPortalClientAsync(customer.TaxCode);

        // Kiểm tra validation khoảng ngày sai
        var badRange = await client.GetAsync("/api/v1/customer-portal/receivables?fromDate=2026-05-10&toDate=2026-05-01");
        Assert.Equal(HttpStatusCode.BadRequest, badRange.StatusCode);
        var badRangeError = await badRange.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.NotNull(badRangeError?.Errors);
        Assert.True(badRangeError!.Errors!.ContainsKey("fromDate"));

        var badDetailRange = await client.GetAsync($"/api/v1/customer-portal/receivables/{rec1.Id}?paidFrom=2026-05-10&paidTo=2026-05-01");
        Assert.Equal(HttpStatusCode.BadRequest, badDetailRange.StatusCode);

        // Lọc theo danh sách tổng hợp
        var list = (await client.GetFromJsonAsync<PortalReceivablesListResponse>("/api/v1/customer-portal/receivables", JsonOptions))!;
        Assert.Equal(2, list.Items.Count);
        Assert.Equal(15_000_000m, list.Summary.TotalReceivable);
        Assert.Equal(5_000_000m, list.Summary.TotalPaid);
        Assert.Equal(10_000_000m, list.Summary.TotalRemaining);
        Assert.Equal(10_000_000m, list.Summary.OverdueAmount);
        Assert.Equal(1, list.Summary.OverdueCount);
        Assert.Equal(ReceivableStatuses.Overdue, list.Items[0].Status);
        Assert.Equal(rec1.Id, list.Items[0].Id);

        // Lọc theo Bảng thanh toán
        var bySheet = (await client.GetFromJsonAsync<PortalReceivablesListResponse>(
            $"/api/v1/customer-portal/receivables?paymentSheetId={sheet2.Id}", JsonOptions))!;
        Assert.Single(bySheet.Items);
        Assert.Equal(rec2.Id, bySheet.Items[0].Id);
        Assert.Equal(ReceivableStatuses.Settled, bySheet.Items[0].Status);

        // Lọc theo khoảng ngày hạn thanh toán
        var fromStr = todayVn.AddDays(1).ToString("yyyy-MM-dd");
        var toStr = todayVn.AddDays(15).ToString("yyyy-MM-dd");
        var byDate = (await client.GetFromJsonAsync<PortalReceivablesListResponse>(
            $"/api/v1/customer-portal/receivables?fromDate={fromStr}&toDate={toStr}", JsonOptions))!;
        Assert.Single(byDate.Items);
        Assert.Equal(rec2.Id, byDate.Items[0].Id);

        // Kế toán ghi nhận khoản thanh toán 4.000.000 cho rec1 -> Cổng KH đồng bộ ngay
        var paymentId = Guid.NewGuid();
        UpdateReceivablePayment(rec1.Id, 4_000_000m, 6_000_000m, ReceivableStatuses.PartiallyPaid,
            JsonSerializer.Serialize(new[]
            {
                new
                {
                    id = paymentId,
                    paidAt = ReceivableStatuses.ToStoredDueDate(todayVn),
                    amount = 4_000_000m,
                    method = "BankTransfer",
                    documentNumber = "UNC-2026-009",
                    note = "Thanh toán đợt 1",
                }
            }, JsonOptions));

        var afterSyncList = (await client.GetFromJsonAsync<PortalReceivablesListResponse>("/api/v1/customer-portal/receivables", JsonOptions))!;
        Assert.Equal(9_000_000m, afterSyncList.Summary.TotalPaid);
        Assert.Equal(6_000_000m, afterSyncList.Summary.TotalRemaining);

        var afterSyncDetail = (await client.GetFromJsonAsync<PortalReceivableDetailDto>(
            $"/api/v1/customer-portal/receivables/{rec1.Id}", JsonOptions))!;
        Assert.Equal(4_000_000m, afterSyncDetail.PaidAmount);
        Assert.Equal(6_000_000m, afterSyncDetail.RemainingAmount);
        var payment = Assert.Single(afterSyncDetail.Payments);
        Assert.Equal(paymentId, payment.Id);
        Assert.Equal("UNC-2026-009", payment.DocumentNumber);
        Assert.Equal(4_000_000m, payment.Amount);
    }

    [Fact]
    public async Task Detail_handles_legacy_payment_records_and_date_filter_preserves_receivable_totals()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ Legacy");
        var sheet = SeedPaymentSheet(customer.Id, contract.Id, period.Id, grandTotal: 12_000_000m);

        var todayVn = ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow);
        var dueFuture = ReceivableStatuses.ToStoredDueDate(todayVn.AddDays(15));
        var legacyDay1 = ReceivableStatuses.ToStoredDueDate(new DateOnly(2026, 2, 10));
        var legacyDay2 = ReceivableStatuses.ToStoredDueDate(new DateOnly(2026, 3, 15));

        // Dữ liệu mẫu cũ chỉ có paidAt, amount, method, note (không có id, documentNumber, attachments)
        var legacyJson = JsonSerializer.Serialize(new[]
        {
            new { paidAt = legacyDay1, amount = 3_000_000m, method = "BankTransfer", note = "Đợt 1 legacy" },
            new { paidAt = legacyDay2, amount = 4_000_000m, method = "Cash", note = "Đợt 2 legacy" },
        }, JsonOptions);

        var rec = SeedReceivable(customer.Id, sheet.Id, 12_000_000m, 7_000_000m, 5_000_000m, dueFuture, ReceivableStatuses.PartiallyPaid, legacyJson);
        var client = await CreateLinkedPortalClientAsync(customer.TaxCode);

        // Lọc lịch sử chỉ trong tháng 3/2026 -> chỉ trả 1 giao dịch nhưng Tổng / Đã thu / Còn nợ giữ nguyên trên toàn bộ khoản
        var detail = (await client.GetFromJsonAsync<PortalReceivableDetailDto>(
            $"/api/v1/customer-portal/receivables/{rec.Id}?paidFrom=2026-03-01&paidTo=2026-03-31", JsonOptions))!;

        Assert.Equal(12_000_000m, detail.TotalAmount);
        Assert.Equal(7_000_000m, detail.PaidAmount);
        Assert.Equal(5_000_000m, detail.RemainingAmount);
        Assert.Equal(ReceivableStatuses.PartiallyPaid, detail.Status);
        Assert.Equal(2, detail.TotalPaymentCount);
        var filteredPayment = Assert.Single(detail.Payments);
        Assert.Null(filteredPayment.Id);
        Assert.Equal("legacy-2", filteredPayment.ReferenceKey);
        Assert.Equal(4_000_000m, filteredPayment.Amount);
        Assert.Empty(filteredPayment.Attachments);
    }

    [Fact]
    public async Task Customer_isolation_blocks_viewing_or_submitting_for_other_customers_receivables()
    {
        var customerA = SeedCustomer(NextTaxCode());
        var customerB = SeedCustomer(NextTaxCode());
        var contractA = SeedContract(customerA.Id);
        var contractB = SeedContract(customerB.Id);
        var periodA = SeedPeriod(contractA.Id, "Kỳ A");
        var periodB = SeedPeriod(contractB.Id, "Kỳ B");
        var sheetA = SeedPaymentSheet(customerA.Id, contractA.Id, periodA.Id, grandTotal: 3_000_000m);
        var sheetB = SeedPaymentSheet(customerB.Id, contractB.Id, periodB.Id, grandTotal: 9_000_000m);

        var due = ReceivableStatuses.ToStoredDueDate(ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).AddDays(7));
        var recA = SeedReceivable(customerA.Id, sheetA.Id, 3_000_000m, 0m, 3_000_000m, due, ReceivableStatuses.Outstanding, "[]");
        var recB = SeedReceivable(customerB.Id, sheetB.Id, 9_000_000m, 0m, 9_000_000m, due, ReceivableStatuses.Outstanding, "[]");

        var clientA = await CreateLinkedPortalClientAsync(customerA.TaxCode);
        var clientB = await CreateLinkedPortalClientAsync(customerB.TaxCode);

        var listA = (await clientA.GetFromJsonAsync<PortalReceivablesListResponse>("/api/v1/customer-portal/receivables", JsonOptions))!;
        Assert.Single(listA.Items);
        Assert.Equal(recA.Id, listA.Items[0].Id);
        Assert.DoesNotContain(listA.Items, x => x.Id == recB.Id);

        // Khách hàng A không xem được công nợ của B
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/receivables/{recB.Id}")).StatusCode);

        // Khách hàng A không gửi được đề nghị đối chiếu cho công nợ hoặc bảng thanh toán của B
        using var formByRec = BuildReconciliationForm(receivableId: recB.Id, content: "Thử gửi cho công nợ KH khác");
        using var reqByRec = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = formByRec,
        };
        reqByRec.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await clientA.SendAsync(reqByRec)).StatusCode);

        using var formBySheet = BuildReconciliationForm(paymentSheetId: sheetB.Id, content: "Thử gửi cho BTT KH khác");
        using var reqBySheet = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = formBySheet,
        };
        reqBySheet.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await clientA.SendAsync(reqBySheet)).StatusCode);

        // Khách hàng B tạo đề nghị của riêng mình -> Khách hàng A không xem hay nhắn tin hay tải tệp được
        using var formB = BuildReconciliationForm(
            receivableId: recB.Id,
            content: "Đề nghị riêng của KH B",
            files: [("unc-b.pdf", "application/pdf", "%PDF-1.4\n%B\n")]);
        using var reqB = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = formB,
        };
        reqB.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var resB = await clientB.SendAsync(reqB);
        Assert.Equal(HttpStatusCode.Created, resB.StatusCode);
        var createdB = (await resB.Content.ReadFromJsonAsync<PortalReconciliationRequestDetailDto>(JsonOptions))!;
        var attB = Assert.Single(createdB.Attachments);

        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/receivables/reconciliation-requests/{createdB.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/receivables/reconciliation-requests/{createdB.Id}/attachments/{attB.Id}")).StatusCode);
    }

    [Fact]
    public async Task Payment_attachment_download_enforces_ownership_and_customer_visibility()
    {
        var customerA = SeedCustomer(NextTaxCode());
        var customerB = SeedCustomer(NextTaxCode());
        var contractA = SeedContract(customerA.Id);
        var periodA = SeedPeriod(contractA.Id, "Kỳ Chứng Từ");
        var sheetA = SeedPaymentSheet(customerA.Id, contractA.Id, periodA.Id, grandTotal: 4_000_000m);

        var customerFile = await SaveAttachmentAsync("unc-khach-hang.pdf", "application/pdf", AttachmentVisibilities.Customer, "%PDF-1.4\n%customer-visible\n");
        var internalFile = await SaveAttachmentAsync("ghi-chu-noi-bo.pdf", "application/pdf", AttachmentVisibilities.Internal, "%PDF-1.4\n%internal-only\n");
        var paymentId = Guid.NewGuid();
        var todayVn = ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow);

        var recordsJson = JsonSerializer.Serialize(new[]
        {
            new
            {
                id = paymentId,
                paidAt = ReceivableStatuses.ToStoredDueDate(todayVn),
                amount = 4_000_000m,
                method = "BankTransfer",
                documentNumber = "UNC-VIS-01",
                note = "Có 2 tệp khác phạm vi",
                attachments = new[] { customerFile, internalFile },
            }
        }, JsonOptions);

        var recA = SeedReceivable(customerA.Id, sheetA.Id, 4_000_000m, 4_000_000m, 0m,
            ReceivableStatuses.ToStoredDueDate(todayVn.AddDays(5)), ReceivableStatuses.Settled, recordsJson);

        var clientA = await CreateLinkedPortalClientAsync(customerA.TaxCode);
        var clientB = await CreateLinkedPortalClientAsync(customerB.TaxCode);

        var detailA = (await clientA.GetFromJsonAsync<PortalReceivableDetailDto>(
            $"/api/v1/customer-portal/receivables/{recA.Id}", JsonOptions))!;
        var payment = Assert.Single(detailA.Payments);
        var visibleAtt = Assert.Single(payment.Attachments);
        Assert.Equal(customerFile.Id, visibleAtt.Id);

        // Khách hàng A tải tệp Customer -> 200 OK
        var okDownload = await clientA.GetAsync(
            $"/api/v1/customer-portal/receivables/{recA.Id}/payments/{paymentId}/attachments/{customerFile.Id}");
        Assert.Equal(HttpStatusCode.OK, okDownload.StatusCode);
        Assert.Contains("%customer-visible", await okDownload.Content.ReadAsStringAsync());

        // Tệp Internal -> 404 Not Found
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientA.GetAsync($"/api/v1/customer-portal/receivables/{recA.Id}/payments/{paymentId}/attachments/{internalFile.Id}")).StatusCode);

        // Khách hàng B tải tệp của A -> 404 Not Found
        Assert.Equal(HttpStatusCode.NotFound,
            (await clientB.GetAsync($"/api/v1/customer-portal/receivables/{recA.Id}/payments/{paymentId}/attachments/{customerFile.Id}")).StatusCode);
    }

    [Fact]
    public async Task Submit_reconciliation_creates_code_attachments_notification_outbox_and_audit_log_from_receivable_or_payment_sheet()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ Đối Chiếu");
        var sheet = SeedPaymentSheet(customer.Id, contract.Id, period.Id, grandTotal: 8_000_000m);

        var paymentId = Guid.NewGuid();
        var todayVn = ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow);
        var recordsJson = JsonSerializer.Serialize(new[]
        {
            new
            {
                id = paymentId,
                paidAt = ReceivableStatuses.ToStoredDueDate(todayVn.AddDays(-2)),
                amount = 3_000_000m,
                method = "BankTransfer",
                documentNumber = "UNC-DC-001",
                note = "Đợt 1",
            }
        }, JsonOptions);

        var rec = SeedReceivable(customer.Id, sheet.Id, 8_000_000m, 3_000_000m, 5_000_000m,
            ReceivableStatuses.ToStoredDueDate(todayVn.AddDays(5)), ReceivableStatuses.PartiallyPaid, recordsJson);

        var client = await CreateLinkedPortalClientAsync(customer.TaxCode);

        // Gửi chỉ bằng PaymentSheetId + PaymentRecordReference (DocumentNumber) + tệp chứng từ
        using var form = BuildReconciliationForm(
            paymentSheetId: sheet.Id,
            paymentRecordReference: "UNC-DC-001",
            content: "Chúng tôi đã chuyển bổ sung 2.000.000 VND theo UNC đính kèm, đề nghị Kế toán đối chiếu.",
            files: [("unc-bo-sung.pdf", "application/pdf", "%PDF-1.4\n%proof-1\n")]);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = form,
        };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var created = (await res.Content.ReadFromJsonAsync<PortalReconciliationRequestDetailDto>(JsonOptions))!;

        Assert.StartsWith("YC-", created.RequestCode);
        Assert.Equal(ReceivableReconciliationConstants.StatusSubmitted, created.Status);
        Assert.Equal(rec.Id, created.ReceivableId);
        Assert.Equal(sheet.Id, created.PaymentSheetId);
        Assert.Equal(paymentId.ToString(), created.PaymentRecordReference);
        var attachment = Assert.Single(created.Attachments);
        Assert.Equal("unc-bo-sung.pdf", attachment.FileName);

        // Kiểm tra dữ liệu DB: CustomerRequest, Notification Kế toán, OutboxEvent, SystemAuditLog; và Receivable không đổi
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var savedReq = await db.Set<CustomerRequest>().AsNoTracking().SingleAsync(r => r.Id == created.Id);
            Assert.Equal(ReceivableReconciliationConstants.RequestType, savedReq.RequestType);
            Assert.Equal(ReceivableReconciliationConstants.RelatedEntityType, savedReq.RelatedEntityType);
            Assert.Equal(rec.Id, savedReq.RelatedEntityId);
            Assert.Equal(IdentitySeed.Users.ThuHuong.Id, savedReq.AssignedTo);

            Assert.True(await db.Set<Notification>().AsNoTracking().AnyAsync(
                n => n.RelatedEntityId == created.Id
                    && n.RecipientUserId == IdentitySeed.Users.ThuHuong.Id
                    && n.NotificationType == "ReceivableReconciliationRequested"));

            Assert.True(await db.Set<OutboxEvent>().AsNoTracking().AnyAsync(
                o => o.RelatedEntityId == created.Id
                    && o.EventType == "ReceivableReconciliationRequested"));

            Assert.True(await db.Set<SystemAuditLog>().AsNoTracking().AnyAsync(
                a => a.EntityId == created.Id
                    && a.Action == "SubmitReceivableReconciliation"));

            var unchangedRec = await db.Set<Receivable>().AsNoTracking().SingleAsync(r => r.Id == rec.Id);
            Assert.Equal(3_000_000m, unchangedRec.PaidAmount);
            Assert.Equal(5_000_000m, unchangedRec.RemainingAmount);
        }

        // Tải lại tệp chứng từ từ đề nghị
        var attDownload = await client.GetAsync(
            $"/api/v1/customer-portal/receivables/reconciliation-requests/{created.Id}/attachments/{attachment.Id}");
        Assert.Equal(HttpStatusCode.OK, attDownload.StatusCode);
        Assert.Contains("%proof-1", await attDownload.Content.ReadAsStringAsync());

        // Tra cứu danh sách theo mã yêu cầu
        var searchRes = (await client.GetFromJsonAsync<PortalReconciliationRequestListResponse>(
            $"/api/v1/customer-portal/receivables/reconciliation-requests?requestCode={Uri.EscapeDataString(created.RequestCode)}",
            JsonOptions))!;
        Assert.Single(searchRes.Items);
        Assert.Equal(created.Id, searchRes.Items[0].Id);
    }

    [Fact]
    public async Task Submit_reconciliation_validates_missing_fields_and_invalid_attachments()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ Validate");
        var sheet = SeedPaymentSheet(customer.Id, contract.Id, period.Id, grandTotal: 2_000_000m);
        var rec = SeedReceivable(customer.Id, sheet.Id, 2_000_000m, 0m, 2_000_000m,
            ReceivableStatuses.ToStoredDueDate(ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).AddDays(5)),
            ReceivableStatuses.Outstanding, "[]");

        var client = await CreateLinkedPortalClientAsync(customer.TaxCode);

        // Thiếu Idempotency-Key, thiếu ReceivableId/PaymentSheetId, thiếu Content -> 400 với lỗi từng ô
        using var missingForm = BuildReconciliationForm(content: "   ");
        var missingRes = await client.PostAsync("/api/v1/customer-portal/receivables/reconciliation-requests", missingForm);
        Assert.Equal(HttpStatusCode.BadRequest, missingRes.StatusCode);
        var missingErr = await missingRes.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.True(missingErr?.Errors?.ContainsKey("idempotencyKey"));
        Assert.True(missingErr?.Errors?.ContainsKey("receivableId"));
        Assert.True(missingErr?.Errors?.ContainsKey("content"));

        // Tệp sai định dạng (.exe) -> 400
        using var badFileForm = BuildReconciliationForm(
            receivableId: rec.Id,
            content: "Gửi tệp sai định dạng",
            files: [("virus.exe", "application/octet-stream", "MZ-bad")]);
        using var badFileReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = badFileForm,
        };
        badFileReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var badFileRes = await client.SendAsync(badFileReq);
        Assert.Equal(HttpStatusCode.BadRequest, badFileRes.StatusCode);
        var badFileErr = await badFileRes.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.True(badFileErr?.Errors?.ContainsKey("files"));
    }

    [Fact]
    public async Task Submit_reconciliation_rejects_foreign_or_mismatched_references_without_saving_files()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period1 = SeedPeriod(contract.Id, "Kỳ Mismatch 1");
        var period2 = SeedPeriod(contract.Id, "Kỳ Mismatch 2");
        var sheet1 = SeedPaymentSheet(customer.Id, contract.Id, period1.Id, grandTotal: 1_000_000m);
        var sheet2 = SeedPaymentSheet(customer.Id, contract.Id, period2.Id, grandTotal: 2_000_000m);

        var due = ReceivableStatuses.ToStoredDueDate(ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).AddDays(5));
        var rec1 = SeedReceivable(customer.Id, sheet1.Id, 1_000_000m, 0m, 1_000_000m, due, ReceivableStatuses.Outstanding, "[]");
        _ = SeedReceivable(customer.Id, sheet2.Id, 2_000_000m, 0m, 2_000_000m, due, ReceivableStatuses.Outstanding, "[]");

        var client = await CreateLinkedPortalClientAsync(customer.TaxCode);

        // ReceivableId của sheet1 nhưng truyền PaymentSheetId của sheet2 -> 404
        using var mismatchSheetForm = BuildReconciliationForm(
            receivableId: rec1.Id,
            paymentSheetId: sheet2.Id,
            content: "Sai cặp công nợ và bảng thanh toán",
            files: [("proof.pdf", "application/pdf", "%PDF-1.4\n%no-save\n")]);
        using var mismatchSheetReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = mismatchSheetForm,
        };
        mismatchSheetReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(mismatchSheetReq)).StatusCode);

        // PaymentRecordReference không tồn tại trên rec1 -> 404
        using var badPaymentRefForm = BuildReconciliationForm(
            receivableId: rec1.Id,
            paymentRecordReference: "UNC-KHONG-TON-TAI",
            content: "Sai tham chiếu giao dịch",
            files: [("proof2.pdf", "application/pdf", "%PDF-1.4\n%no-save-2\n")]);
        using var badPaymentRefReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = badPaymentRefForm,
        };
        badPaymentRefReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(badPaymentRefReq)).StatusCode);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Set<CustomerRequest>().AsNoTracking().AnyAsync(
            r => r.RelatedEntityId == rec1.Id && r.RequestType == ReceivableReconciliationConstants.RequestType));
    }

    [Fact]
    public async Task Submit_reconciliation_is_idempotent_and_rejects_conflicting_payload_or_files()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ Idempotent");
        var sheet = SeedPaymentSheet(customer.Id, contract.Id, period.Id, grandTotal: 6_000_000m);
        var rec = SeedReceivable(customer.Id, sheet.Id, 6_000_000m, 0m, 6_000_000m,
            ReceivableStatuses.ToStoredDueDate(ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).AddDays(7)),
            ReceivableStatuses.Outstanding, "[]");

        var client = await CreateLinkedPortalClientAsync(customer.TaxCode);
        var idemKey = Guid.NewGuid().ToString();

        // Lần 1
        using var form1 = BuildReconciliationForm(
            receivableId: rec.Id,
            content: "Đề nghị kiểm tra số dư đợt 1",
            files: [("unc-1.pdf", "application/pdf", "%PDF-1.4\n%same-bytes\n")]);
        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = form1,
        };
        req1.Headers.Add("Idempotency-Key", idemKey);
        var res1 = await client.SendAsync(req1);
        Assert.Equal(HttpStatusCode.Created, res1.StatusCode);
        var first = (await res1.Content.ReadFromJsonAsync<PortalReconciliationRequestDetailDto>(JsonOptions))!;

        // Lần 2: cùng khóa, cùng nội dung và cùng bytes tệp -> trả lại đúng mã yêu cầu cũ, không tạo trùng
        using var form2 = BuildReconciliationForm(
            receivableId: rec.Id,
            content: "Đề nghị kiểm tra số dư đợt 1",
            files: [("unc-1.pdf", "application/pdf", "%PDF-1.4\n%same-bytes\n")]);
        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = form2,
        };
        req2.Headers.Add("Idempotency-Key", idemKey);
        var res2 = await client.SendAsync(req2);
        Assert.Equal(HttpStatusCode.Created, res2.StatusCode);
        var replay = (await res2.Content.ReadFromJsonAsync<PortalReconciliationRequestDetailDto>(JsonOptions))!;
        Assert.Equal(first.Id, replay.Id);
        Assert.Equal(first.RequestCode, replay.RequestCode);

        // Lần 3: cùng khóa nhưng khác nội dung -> 409 Conflict
        using var formDiffContent = BuildReconciliationForm(
            receivableId: rec.Id,
            content: "Nội dung khác hoàn toàn",
            files: [("unc-1.pdf", "application/pdf", "%PDF-1.4\n%same-bytes\n")]);
        using var reqDiffContent = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = formDiffContent,
        };
        reqDiffContent.Headers.Add("Idempotency-Key", idemKey);
        var resDiffContent = await client.SendAsync(reqDiffContent);
        Assert.Equal(HttpStatusCode.Conflict, resDiffContent.StatusCode);
        var conflictErr = await resDiffContent.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions);
        Assert.Equal("customer_portal.idempotency_conflict", conflictErr?.Code);

        // Lần 4: cùng khóa, cùng text nhưng đổi bytes tệp -> 409 Conflict
        using var formDiffFile = BuildReconciliationForm(
            receivableId: rec.Id,
            content: "Đề nghị kiểm tra số dư đợt 1",
            files: [("unc-1.pdf", "application/pdf", "%PDF-1.4\n%DIFFERENT-BYTES\n")]);
        using var reqDiffFile = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = formDiffFile,
        };
        reqDiffFile.Headers.Add("Idempotency-Key", idemKey);
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(reqDiffFile)).StatusCode);

        // Chỉ có đúng 1 CustomerRequest và 1 OutboxEvent cho rec này
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Set<CustomerRequest>().AsNoTracking().CountAsync(
            r => r.RelatedEntityId == rec.Id && r.RequestType == ReceivableReconciliationConstants.RequestType));
        Assert.Equal(1, await db.Set<OutboxEvent>().AsNoTracking().CountAsync(
            o => o.RelatedEntityId == first.Id && o.EventType == "ReceivableReconciliationRequested"));
    }

    [Fact]
    public async Task Accountant_handles_reconciliation_and_customer_sees_exchanges_and_resolution_without_mutating_receivable()
    {
        var customer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(customer.Id);
        var period = SeedPeriod(contract.Id, "Kỳ Xử Lý Kế Toán");
        var sheet = SeedPaymentSheet(customer.Id, contract.Id, period.Id, grandTotal: 7_500_000m);
        var rec = SeedReceivable(customer.Id, sheet.Id, 7_500_000m, 2_500_000m, 5_000_000m,
            ReceivableStatuses.ToStoredDueDate(ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).AddDays(8)),
            ReceivableStatuses.PartiallyPaid, "[]");

        var customerClient = await CreateLinkedPortalClientAsync(customer.TaxCode);
        var salesClient = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var accountantClient = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        // 1. Khách hàng gửi đề nghị
        using var submitForm = BuildReconciliationForm(
            receivableId: rec.Id,
            content: "Đề nghị kiểm tra giao dịch chuyển khoản 2.500.000 ngày 10/12.");
        using var submitReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/customer-portal/receivables/reconciliation-requests")
        {
            Content = submitForm,
        };
        submitReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var submitRes = await customerClient.SendAsync(submitReq);
        Assert.Equal(HttpStatusCode.Created, submitRes.StatusCode);
        var created = (await submitRes.Content.ReadFromJsonAsync<PortalReconciliationRequestDetailDto>(JsonOptions))!;

        // 2. Nhân viên không có quyền Kế toán (Kinh doanh) bị chặn 403
        Assert.Equal(HttpStatusCode.Forbidden,
            (await salesClient.GetAsync("/api/v1/receivable-reconciliations")).StatusCode);
        using var forbiddenForm = new MultipartFormDataContent { { new StringContent("InProgress"), "Status" } };
        Assert.Equal(HttpStatusCode.Forbidden,
            (await salesClient.PostAsync($"/api/v1/receivable-reconciliations/{created.Id}/respond", forbiddenForm)).StatusCode);

        // 3. Kế toán thấy yêu cầu trong danh sách nội bộ
        var internalList = (await accountantClient.GetFromJsonAsync<ReceivableReconciliationListResponse>(
            $"/api/v1/receivable-reconciliations?requestCode={Uri.EscapeDataString(created.RequestCode)}", JsonOptions))!;
        Assert.Single(internalList.Items);
        Assert.Equal(created.Id, internalList.Items[0].Id);

        // 4. Kế toán chuyển Đang xử lý và nhắn trao đổi kèm biên bản đối chiếu
        using var inProgressForm = new MultipartFormDataContent
        {
            { new StringContent("InProgress"), "Status" },
            { new StringContent("Kế toán đã tiếp nhận, đang đối chiếu sao kê ngân hàng ngày 10/12."), "Message" },
        };
        var accPdfBytes = Encoding.UTF8.GetBytes("%PDF-1.4\n%sao-ke-ke-toan\n");
        var accFile = new ByteArrayContent(accPdfBytes);
        accFile.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        inProgressForm.Add(accFile, "Files", "sao-ke-doi-chieu.pdf");

        var inProgressRes = await accountantClient.PostAsync(
            $"/api/v1/receivable-reconciliations/{created.Id}/respond", inProgressForm);
        Assert.Equal(HttpStatusCode.OK, inProgressRes.StatusCode);

        // 5. Khách hàng gửi bổ sung lời nhắn trên đề nghị đang xử lý
        using var replyForm = new MultipartFormDataContent
        {
            { new StringContent("Gửi thêm mã giao dịch FT2634500123 để Kế toán tiện tra soát."), "Message" },
        };
        using var replyReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/receivables/reconciliation-requests/{created.Id}/messages")
        {
            Content = replyForm,
        };
        replyReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var replyRes = await customerClient.SendAsync(replyReq);
        Assert.Equal(HttpStatusCode.Created, replyRes.StatusCode);

        // 6. Kế toán cố gắng chuyển Resolved mà không ghi ResolutionResult -> 400
        using var missingResolutionForm = new MultipartFormDataContent
        {
            { new StringContent("Resolved"), "Status" },
        };
        Assert.Equal(HttpStatusCode.BadRequest,
            (await accountantClient.PostAsync($"/api/v1/receivable-reconciliations/{created.Id}/respond", missingResolutionForm)).StatusCode);

        // 7. Kế toán ghi kết quả xử lý & hoàn tất Resolved
        using var resolveForm = new MultipartFormDataContent
        {
            { new StringContent("Resolved"), "Status" },
            { new StringContent("Đã khớp sao kê ngân hàng và ghi nhận kết quả đối chiếu."), "Message" },
            { new StringContent("Đã đối chiếu khớp giao dịch FT2634500123; kế toán sẽ hạch toán giảm trừ công nợ theo chứng từ hợp lệ."), "ResolutionResult" },
        };
        var resolveRes = await accountantClient.PostAsync(
            $"/api/v1/receivable-reconciliations/{created.Id}/respond", resolveForm);
        Assert.Equal(HttpStatusCode.OK, resolveRes.StatusCode);

        // 8. Khách hàng xem tiến độ thấy đủ 3 lượt trao đổi, kết quả xử lý, tải được tệp Kế toán đính kèm, và không nhắn thêm khi đã Resolved
        var portalDetail = (await customerClient.GetFromJsonAsync<PortalReconciliationRequestDetailDto>(
            $"/api/v1/customer-portal/receivables/reconciliation-requests/{created.Id}", JsonOptions))!;
        Assert.Equal(ReceivableReconciliationConstants.StatusResolved, portalDetail.Status);
        Assert.Equal("Đã đối chiếu khớp giao dịch FT2634500123; kế toán sẽ hạch toán giảm trừ công nợ theo chứng từ hợp lệ.", portalDetail.ResolutionResult);
        Assert.Equal(IdentitySeed.Users.ThuHuong.FullName, portalDetail.ResolvedByName);
        Assert.NotNull(portalDetail.ResolvedAt);
        Assert.Equal(3, portalDetail.Exchanges.Count);
        Assert.Equal(ReceivableReconciliationConstants.AuthorAccountant, portalDetail.Exchanges[0].AuthorType);
        Assert.Equal(ReceivableReconciliationConstants.AuthorCustomer, portalDetail.Exchanges[1].AuthorType);
        Assert.Equal(ReceivableReconciliationConstants.AuthorAccountant, portalDetail.Exchanges[2].AuthorType);

        var accountantAttachment = Assert.Single(portalDetail.Exchanges[0].Attachments);
        var downloadAccFile = await customerClient.GetAsync(
            $"/api/v1/customer-portal/receivables/reconciliation-requests/{created.Id}/attachments/{accountantAttachment.Id}");
        Assert.Equal(HttpStatusCode.OK, downloadAccFile.StatusCode);
        Assert.Contains("%sao-ke-ke-toan", await downloadAccFile.Content.ReadAsStringAsync());

        // Nhắn thêm sau khi đã Resolved -> 409 Conflict
        using var lateReplyForm = new MultipartFormDataContent { { new StringContent("Nhắn muộn"), "Message" } };
        using var lateReplyReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/receivables/reconciliation-requests/{created.Id}/messages")
        {
            Content = lateReplyForm,
        };
        lateReplyReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await customerClient.SendAsync(lateReplyReq)).StatusCode);

        // 9. Xác nhận Receivable không bị tự ý sửa số tiền (UC-63 / CONTEXT.md)
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var finalRec = await db.Set<Receivable>().AsNoTracking().SingleAsync(r => r.Id == rec.Id);
        Assert.Equal(2_500_000m, finalRec.PaidAmount);
        Assert.Equal(5_000_000m, finalRec.RemainingAmount);
        Assert.Equal(ReceivableStatuses.PartiallyPaid, finalRec.Status);
    }

    private static MultipartFormDataContent BuildReconciliationForm(
        Guid? receivableId = null,
        Guid? paymentSheetId = null,
        string? paymentRecordReference = null,
        string? content = null,
        (string FileName, string ContentType, string Body)[]? files = null)
    {
        var form = new MultipartFormDataContent();
        if (receivableId.HasValue) form.Add(new StringContent(receivableId.Value.ToString()), "ReceivableId");
        if (paymentSheetId.HasValue) form.Add(new StringContent(paymentSheetId.Value.ToString()), "PaymentSheetId");
        if (paymentRecordReference is not null) form.Add(new StringContent(paymentRecordReference), "PaymentRecordReference");
        if (content is not null) form.Add(new StringContent(content), "Content");
        if (files is not null)
        {
            foreach (var (fileName, contentType, body) in files)
            {
                var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(body));
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                form.Add(fileContent, "Files", fileName);
            }
        }

        return form;
    }

    private async Task<HttpClient> CreateLinkedPortalClientAsync(string taxCode)
    {
        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await LoginPortalAsync(email);
        return PortalClient(login.AccessToken);
    }

    private HttpClient PortalClient(string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private async Task<(string Email, Guid AccountId)> CreateActiveAccountAsync(string? taxCode = null)
    {
        var client = api.CreateClient();
        var email = $"portal-rec-{Guid.NewGuid():N}@example.test";
        var register = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts", new
        {
            email,
            phone = "0909123456",
            password = Password,
            confirmPassword = Password,
            companyName = "Công ty Kiểm Thử Công Nợ",
            taxCode = taxCode ?? NextTaxCode(),
            contactName = "Nguyễn Khách Hàng",
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var body = (await register.Content.ReadFromJsonAsync<RegisterResponse>(JsonOptions))!;
        var token = Uri.UnescapeDataString(body.ActivationUrl!.Split("token=", 2)[1]);
        var activate = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate", new { token });
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);
        return (email, body.Id);
    }

    private async Task<CustomerLoginResponse> LoginPortalAsync(string email)
    {
        var client = api.CreateClient();
        var res = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<CustomerLoginResponse>(JsonOptions))!;
    }

    private static string NextTaxCode() =>
        $"0{(Interlocked.Increment(ref _taxCodeSequence) % 900_000_000) + 100_000_000:D9}";

    private Customer SeedCustomer(string taxCode)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = $"Khách hàng {taxCode}",
            TaxCode = taxCode,
            Address = "TP. Hồ Chí Minh",
            Representative = "Đại diện",
            ContactPerson = "Liên hệ",
            Phone = "0909123456",
            Email = $"c-{taxCode}@example.test",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(customer);
        db.SaveChanges();
        return customer;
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
            Name = "Hợp đồng dịch vụ cảng biển",
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            EffectiveDate = now.AddMonths(-2),
            ExpiryDate = now.AddMonths(10),
            ContractValue = 500_000_000m,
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

    private PaymentSheet SeedPaymentSheet(Guid customerId, Guid contractId, Guid periodId, decimal grandTotal)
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
            Subtotal = grandTotal,
            TotalTax = 0m,
            GrandTotal = grandTotal,
            Status = PaymentSheetSigningDocumentHandler.PublishedStatus,
            ReconciliationStatus = ReconciliationStatuses.Agreed,
            CreatedBy = IdentitySeed.Users.ThuHuong.Id,
        };
        db.Add(sheet);
        db.SaveChanges();
        return sheet;
    }

    private Receivable SeedReceivable(
        Guid customerId,
        Guid paymentSheetId,
        decimal total,
        decimal paid,
        decimal remaining,
        DateTimeOffset dueDate,
        string status,
        string paymentRecordsJson)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rec = new Receivable
        {
            Id = Guid.NewGuid(),
            PaymentSheetId = paymentSheetId,
            CustomerId = customerId,
            TotalAmount = total,
            PaidAmount = paid,
            RemainingAmount = remaining,
            DueDate = dueDate,
            Status = status,
            PaymentRecords = paymentRecordsJson,
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-10),
        };
        db.Add(rec);
        db.SaveChanges();
        return rec;
    }

    private void UpdateReceivablePayment(
        Guid receivableId,
        decimal paid,
        decimal remaining,
        string status,
        string paymentRecordsJson)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rec = db.Set<Receivable>().Single(r => r.Id == receivableId);
        rec.PaidAmount = paid;
        rec.RemainingAmount = remaining;
        rec.Status = status;
        rec.PaymentRecords = paymentRecordsJson;
        rec.UpdatedAt = DateTimeOffset.UtcNow;
        db.SaveChanges();
    }

    private async Task<StoredAttachment> SaveAttachmentAsync(
        string fileName,
        string contentType,
        string visibility,
        string content)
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
