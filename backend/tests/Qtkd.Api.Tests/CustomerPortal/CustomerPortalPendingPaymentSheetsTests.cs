using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;
using Qtkd.Api.Tests.Billing;

namespace Qtkd.Api.Tests.CustomerPortal;

/// <summary>
/// Khách hàng xem, xác nhận và phản hồi Bảng thanh toán chờ đối soát trong Hồ sơ chờ xử lý
/// (UC-40, UC-52, UC-53, UC-54, PB-53, PB-54, PB-55, TASK-90.1).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CustomerPortalPendingPaymentSheetsTests(ApiFactory api)
{
    private const string Password = "KhachHang@123";
    private const string PendingUrl = "/api/v1/customer-portal/pending-documents";
    private static readonly Guid Accountant = IdentitySeed.Users.ThuHuong.Id;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static long _taxCodeSequence = (DateTimeOffset.UtcNow.Ticks + 7_000_000) % 10_000_000_000;

    private sealed record RegisterResponse(Guid Id, string? ActivationUrl);
    private sealed record ErrorResponse(string Code);

    [Fact]
    public async Task Waiting_sheet_is_listed_with_detail_lines_and_customer_files_only()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();
        var internalFile = Guid.NewGuid();
        await UpdateSheetAsync(sheet.Id, s =>
        {
            var files = StoredAttachments.FromJson(s.Attachments);
            files.Add(files[0] with { Id = internalFile, FileName = "noi-bo.pdf", Visibility = AttachmentVisibilities.Internal });
            s.Attachments = StoredAttachments.ToJson(files);
        });

        var all = (await client.GetFromJsonAsync<PortalPendingDocumentListDto>(PendingUrl, JsonOptions))!;
        var item = Assert.Single(all.Items);
        Assert.Equal(PortalDocumentTypes.PaymentSheet, item.DocumentType);
        Assert.Equal(sheet.Code, item.DocumentCode);
        Assert.Equal("WaitingCustomer", item.Status);
        Assert.Equal(sheet.Version, item.Version);
        Assert.Null(item.DueDate);
        Assert.Equal(["Confirm", "Feedback"], item.AllowedActions);

        Assert.Single((await ListAsync(client, "?documentType=PaymentSheet&actionType=Confirm")).Items);
        Assert.Empty((await ListAsync(client, "?documentType=PaymentSheet&actionType=Sign")).Items);
        Assert.Empty((await ListAsync(client, "?documentType=Contract")).Items);

        var detail = (await client.GetFromJsonAsync<PortalPendingDocumentDetailDto>(DocumentUrl(sheet.Id), JsonOptions))!;
        Assert.Equal(sheet.GrandTotal, detail.PaymentSheet!.GrandTotal);
        Assert.Equal(2, detail.PaymentSheet.Lines.Count);
        var file = Assert.Single(detail.Attachments);

        using var download = await client.GetAsync($"{DocumentUrl(sheet.Id)}/attachments/{file.Id}");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        using var hidden = await client.GetAsync($"{DocumentUrl(sheet.Id)}/attachments/{internalFile}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task Confirming_marks_sheet_agreed_notifies_accountant_and_replays_the_same_key()
    {
        var (sheet, client, accountId) = await SendSheetToCustomerAsync();
        var key = Guid.NewGuid().ToString();

        using var response = await ConfirmAsync(client, sheet.Id, sheet.Version, key);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var confirmed = (await response.Content.ReadFromJsonAsync<ConfirmDocumentResponse>(JsonOptions))!;
        Assert.Equal(accountId, confirmed.ConfirmedBy);
        Assert.Equal(sheet.Version, confirmed.ConfirmedVersion);

        var saved = await LoadSheetAsync(sheet.Id);
        Assert.Equal("CustomerAgreed", saved.Status);
        Assert.Equal(ReconciliationStatuses.Agreed, saved.ReconciliationStatus);
        Assert.Equal(sheet.Version + 1, saved.Version);
        Assert.Empty((await ListAsync(client)).Items);

        // Gửi lại cùng khóa nhận kết quả cũ, không ghi nhận lần hai.
        using var replay = await ConfirmAsync(client, sheet.Id, sheet.Version, key);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(sheet.Version + 1, (await LoadSheetAsync(sheet.Id)).Version);

        var notification = await api.QueryAsync(db => db.Set<Notification>().AsNoTracking()
            .SingleAsync(n => n.RelatedEntityId == sheet.Id && n.NotificationType == "DocumentConfirmed"));
        Assert.Equal(Accountant, notification.RecipientUserId);
        var audit = await api.QueryAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == sheet.Id && l.Action == "ConfirmDocument"));
        Assert.Equal(accountId, audit.CustomerAccountId);
        Assert.Equal("WaitingCustomer", audit.StatusBefore);
        Assert.Equal("CustomerAgreed", audit.StatusAfter);
    }

    [Fact]
    public async Task Concurrent_confirmations_with_the_same_key_are_recorded_once()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();
        var key = Guid.NewGuid().ToString();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => ConfirmAsync(client, sheet.Id, sheet.Version, key)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(sheet.Version + 1, (await LoadSheetAsync(sheet.Id)).Version);
    }

    [Fact]
    public async Task Feedback_is_saved_marks_sheet_disputed_and_reaches_the_accountant_with_evidence()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();

        using var response = await FeedbackAsync(client, sheet.Id, sheet.Version, "Sai đơn giá bốc xếp.", "Dòng 1");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var feedback = (await response.Content.ReadFromJsonAsync<SubmitFeedbackResponse>(JsonOptions))!;

        var saved = await LoadSheetAsync(sheet.Id);
        Assert.Equal("CustomerDisputed", saved.Status);
        Assert.Equal(ReconciliationStatuses.Disputed, saved.ReconciliationStatus);
        Assert.Equal(sheet.Version + 1, saved.Version);
        Assert.Equal(sheet.GrandTotal, saved.GrandTotal);
        Assert.Empty((await ListAsync(client)).Items);

        var history = (await client.GetFromJsonAsync<PortalFeedbackListDto>(
            "/api/v1/customer-portal/feedbacks?documentType=PaymentSheet", JsonOptions))!;
        Assert.Equal(sheet.Code, Assert.Single(history.Items).DocumentCode);

        var notification = await api.QueryAsync(db => db.Set<Notification>().AsNoTracking()
            .SingleAsync(n => n.RelatedEntityId == feedback.Id));
        Assert.Equal(Accountant, notification.RecipientUserId);
        Assert.Contains(sheet.Code, notification.Message);

        // Nhân viên Kế toán đọc được nội dung và tải tệp minh chứng ở chi tiết Bảng thanh toán.
        var accountant = api.CreateClientAs(Accountant);
        var detail = (await accountant.GetFromJsonAsync<PaymentSheetDetail>($"/api/v1/payment-sheets/{sheet.Id}"))!;
        var received = Assert.Single(detail.CustomerFeedbacks!);
        Assert.Equal(feedback.RequestCode, received.RequestCode);
        Assert.Equal("Đề nghị kiểm tra giá trị / thanh toán", received.FeedbackTypeLabel);
        Assert.Equal("Dòng 1", received.TargetSection);
        Assert.Equal("Sai đơn giá bốc xếp.", received.Content);
        var fileUrl = $"customer-feedback-attachments/{Assert.Single(received.Attachments).Id}";
        using var evidence = await accountant.GetAsync($"/api/v1/payment-sheets/{sheet.Id}/{fileUrl}");
        Assert.Equal(HttpStatusCode.OK, evidence.StatusCode);
        using var otherSheet = await accountant.GetAsync($"/api/v1/payment-sheets/{Guid.NewGuid()}/{fileUrl}");
        Assert.Equal(HttpStatusCode.NotFound, otherSheet.StatusCode);
    }

    [Fact]
    public async Task Confirmation_note_reaches_the_accountant()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();

        using var response = await ConfirmAsync(client, sheet.Id, sheet.Version, note: "Xuất hóa đơn trước ngày 05.");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var notification = await api.QueryAsync(db => db.Set<Notification>().AsNoTracking()
            .SingleAsync(n => n.RelatedEntityId == sheet.Id && n.NotificationType == "DocumentConfirmed"));
        Assert.Contains("Xuất hóa đơn trước ngày 05.", notification.Message);
    }

    [Fact]
    public async Task Sheet_of_a_period_being_reconciled_again_can_be_disputed_but_not_confirmed()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();
        await api.QueryAsync(db => db.Set<ProductionPeriod>().Where(p => p.Id == sheet.PeriodId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.ReconciliationStatus, ReconciliationStatuses.PendingReReconciliation)));

        using var confirm = await ConfirmAsync(client, sheet.Id, sheet.Version);
        await AssertConflictAsync(confirm, "customer_portal.document_not_confirmable");
        using var feedback = await FeedbackAsync(client, sheet.Id, sheet.Version, "Sản lượng đã đổi.");
        Assert.Equal(HttpStatusCode.Created, feedback.StatusCode);
    }

    [Fact]
    public async Task Cancellation_sheet_shows_its_kind_reason_and_original()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();
        var original = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");
        await UpdateSheetAsync(sheet.Id, s =>
        {
            s.IsAdjustment = true;
            s.AdjustmentKind = PaymentSheetAdjustmentKinds.Cancellation;
            s.AdjustmentReason = "Lập nhầm kỳ";
            s.OriginalPaymentSheetId = original.Id;
        });

        var detail = (await client.GetFromJsonAsync<PortalPendingDocumentDetailDto>(DocumentUrl(sheet.Id), JsonOptions))!;

        Assert.Equal(
            (PaymentSheetAdjustmentKinds.Cancellation, "Lập nhầm kỳ", original.Code),
            (detail.PaymentSheet!.AdjustmentKind, detail.PaymentSheet.AdjustmentReason, detail.PaymentSheet.OriginalPaymentSheetCode));
    }

    [Fact]
    public async Task Resent_sheet_only_offers_the_latest_reconciliation_file()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();
        var firstFile = (await client.GetFromJsonAsync<PortalPendingDocumentDetailDto>(DocumentUrl(sheet.Id), JsonOptions))!.Attachments.Single();
        using var feedback = await FeedbackAsync(client, sheet.Id, sheet.Version, "Sai đơn giá.");
        using var resend = await api.CreateClientAs(Accountant).PostAsJsonAsync(
            $"/api/v1/payment-sheets/{sheet.Id}/send-reconciliation", new SendReconciliationRequest("pdf", null, sheet.Version + 1));
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        // Hai lần gửi trùng thời điểm vẫn phải chọn đúng tệp của lần gửi sau.
        await UpdateSheetAsync(sheet.Id, s => s.Attachments = StoredAttachments.ToJson(
            [.. StoredAttachments.FromJson(s.Attachments).Select(a => a with { UploadedAt = firstFile.UploadedAt })]));

        var resent = (await client.GetFromJsonAsync<PortalPendingDocumentDetailDto>(DocumentUrl(sheet.Id), JsonOptions))!;

        var latestFile = Assert.Single(resent.Attachments);
        Assert.NotEqual(firstFile.Id, latestFile.Id);
        using var latest = await client.GetAsync($"{DocumentUrl(sheet.Id)}/attachments/{latestFile.Id}");
        Assert.Equal(HttpStatusCode.OK, latest.StatusCode);
        using var outdated = await client.GetAsync($"{DocumentUrl(sheet.Id)}/attachments/{firstFile.Id}");
        Assert.Equal(HttpStatusCode.NotFound, outdated.StatusCode);
        Assert.Single(resent.FeedbackHistory);
    }

    [Fact]
    public async Task Concurrent_feedback_with_the_same_key_is_recorded_once()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();
        var key = Guid.NewGuid().ToString();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => FeedbackAsync(client, sheet.Id, sheet.Version, "Sai số lượng.", key: key)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var request = await api.QueryAsync(db => db.Set<CustomerRequest>().AsNoTracking()
            .SingleAsync(r => r.RelatedEntityId == sheet.Id));
        Assert.Equal(Accountant, request.AssignedTo);
    }

    [Fact]
    public async Task Reusing_a_key_with_different_content_is_rejected()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();
        var key = Guid.NewGuid().ToString();
        using var first = await FeedbackAsync(client, sheet.Id, sheet.Version, "Sai số lượng.", key: key);

        using var second = await FeedbackAsync(client, sheet.Id, sheet.Version, "Nội dung khác.", key: key);

        await AssertConflictAsync(second, "customer_portal.idempotency_conflict");
    }

    [Fact]
    public async Task Feedback_without_content_is_rejected_and_keeps_the_sheet_waiting()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();

        using var response = await FeedbackAsync(client, sheet.Id, sheet.Version, " ");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("WaitingCustomer", (await LoadSheetAsync(sheet.Id)).Status);
    }

    [Fact]
    public async Task Another_customer_cannot_see_open_confirm_or_give_feedback()
    {
        var (sheet, owner, _) = await SendSheetToCustomerAsync();
        var (_, stranger, _) = await SendSheetToCustomerAsync();
        var fileId = (await owner.GetFromJsonAsync<PortalPendingDocumentDetailDto>(DocumentUrl(sheet.Id), JsonOptions))!.Attachments[0].Id;

        Assert.DoesNotContain((await ListAsync(stranger)).Items, i => i.DocumentId == sheet.Id);
        HttpResponseMessage[] responses =
        [
            await stranger.GetAsync(DocumentUrl(sheet.Id)),
            await stranger.GetAsync($"{DocumentUrl(sheet.Id)}/attachments/{fileId}"),
            await ConfirmAsync(stranger, sheet.Id, sheet.Version),
            await FeedbackAsync(stranger, sheet.Id, sheet.Version, "Không phải hồ sơ của tôi."),
        ];

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Equal("WaitingCustomer", (await LoadSheetAsync(sheet.Id)).Status);
    }

    [Fact]
    public async Task Stale_version_is_rejected_for_confirm_and_feedback()
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();

        using var confirm = await ConfirmAsync(client, sheet.Id, sheet.Version - 1);
        using var feedback = await FeedbackAsync(client, sheet.Id, sheet.Version - 1, "Sai số lượng.");

        await AssertConflictAsync(confirm, "customer_portal.version_mismatch");
        await AssertConflictAsync(feedback, "customer_portal.version_mismatch");
        Assert.Equal("WaitingCustomer", (await LoadSheetAsync(sheet.Id)).Status);
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("CustomerAgreed")]
    [InlineData("CustomerDisputed")]
    [InlineData("PendingApproval")]
    [InlineData("Published")]
    public async Task Sheet_not_waiting_for_the_customer_is_hidden_and_blocked(string status)
    {
        var (sheet, client, _) = await SendSheetToCustomerAsync();
        await UpdateSheetAsync(sheet.Id, s => s.Status = status);

        Assert.Empty((await ListAsync(client)).Items);
        using var open = await client.GetAsync(DocumentUrl(sheet.Id));
        using var confirm = await ConfirmAsync(client, sheet.Id, sheet.Version);
        using var feedback = await FeedbackAsync(client, sheet.Id, sheet.Version, "Sai số lượng.");

        await AssertConflictAsync(open, "customer_portal.document_not_pending");
        await AssertConflictAsync(confirm, "customer_portal.document_not_confirmable");
        await AssertConflictAsync(feedback, "customer_portal.document_not_feedbackable");
        Assert.Equal(status, (await LoadSheetAsync(sheet.Id)).Status);
    }

    private async Task<(PaymentSheetDetail Sheet, HttpClient Client, Guid AccountId)> SendSheetToCustomerAsync()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Draft");
        // Đăng ký tài khoản tự liên kết Khách hàng theo mã số thuế, nên cần mã 10 chữ số hợp lệ.
        var taxCode = (Interlocked.Increment(ref _taxCodeSequence) % 10_000_000_000).ToString("D10");
        await api.QueryAsync(db => db.Set<Customer>()
            .Where(c => c.Id == sheet.CustomerId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.TaxCode, taxCode)));
        var (client, accountId) = await CreatePortalClientAsync(taxCode);

        using var response = await api.CreateClientAs(Accountant).PostAsJsonAsync(
            $"/api/v1/payment-sheets/{sheet.Id}/send-reconciliation",
            new SendReconciliationRequest("pdf", null, sheet.Version));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<PaymentSheetDetail>())!, client, accountId);
    }

    private async Task<(HttpClient Client, Guid AccountId)> CreatePortalClientAsync(string taxCode)
    {
        var client = api.CreateClient();
        var email = $"portal-btt-{Guid.NewGuid():N}@customer.example.com";
        var register = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts", new RegisterCustomerAccountInput(
            CompanyName: "Công ty Đối soát Test",
            TaxCode: taxCode,
            ContactName: "Nguyễn Văn Test",
            Email: email,
            Phone: "0909123456",
            Password: Password,
            ConfirmPassword: Password));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var registered = (await register.Content.ReadFromJsonAsync<RegisterResponse>(JsonOptions))!;
        var activate = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(Uri.UnescapeDataString(registered.ActivationUrl!.Split("token=")[1])));
        Assert.True(activate.IsSuccessStatusCode);

        var login = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login", new CustomerLoginRequest(email, Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var session = (await login.Content.ReadFromJsonAsync<CustomerLoginResponse>(JsonOptions))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return (client, registered.Id);
    }

    private static string DocumentUrl(Guid sheetId) => $"{PendingUrl}/PaymentSheet/{sheetId}";

    private static async Task<PortalPendingDocumentListDto> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<PortalPendingDocumentListDto>(PendingUrl + query, JsonOptions))!;

    private static async Task<HttpResponseMessage> ConfirmAsync(HttpClient client, Guid sheetId, int version, string? key = null, string? note = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{DocumentUrl(sheetId)}/confirm")
        {
            Content = JsonContent.Create(new { expectedVersion = version, note }),
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> FeedbackAsync(
        HttpClient client, Guid sheetId, int version, string content, string targetSection = "", string? key = null)
    {
        var evidence = new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-1.4 minh-chung"));
        evidence.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{DocumentUrl(sheetId)}/feedback")
        {
            Content = new MultipartFormDataContent
            {
                { new StringContent(PortalFeedbackTypes.PriceOrValue), "feedbackType" },
                { new StringContent(targetSection), "targetSection" },
                { new StringContent(content), "content" },
                { new StringContent(version.ToString()), "expectedVersion" },
                { evidence, "files", "minh-chung.pdf" },
            },
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await client.SendAsync(request);
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ErrorResponse>(JsonOptions))!.Code);
    }

    private Task<PaymentSheet> LoadSheetAsync(Guid id) =>
        api.QueryAsync(db => db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == id));

    private Task UpdateSheetAsync(Guid id, Action<PaymentSheet> change) =>
        api.QueryAsync(async db =>
        {
            change(await db.Set<PaymentSheet>().SingleAsync(s => s.Id == id));
            return await db.SaveChangesAsync();
        });
}
