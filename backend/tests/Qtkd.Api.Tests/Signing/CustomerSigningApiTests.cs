using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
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
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Signing;

/// <summary>
/// Kiểm thử tích hợp trên PostgreSQL thật cho API Khách hàng ký điện tử từ xa (OTP / liên kết ký an toàn)
/// và Từ chối ký / Đề nghị gửi lại (TASK-68, PB-61, PB-62, UC-60, UC-61, PAY-07, ADR 0015).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CustomerSigningApiTests : IAsyncLifetime
{
    private const string TestWebhookSigningKey = "test-only-mock-webhook-signing-key-task68"; // gitleaks:allow
    private const string PortalPassword = "KhachHang@123";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _connectionString = BuildIsolatedConnectionString("_customer_signing_task68");
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), "qtkd-customer-signing-tests-" + Guid.NewGuid().ToString("N"));

    private sealed record RegisterPortalResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);

    public async Task InitializeAsync()
    {
        await DropDatabaseIfExistsAsync(_connectionString);
    }

    public async Task DisposeAsync()
    {
        await DropDatabaseIfExistsAsync(_connectionString);
        if (Directory.Exists(_storageRoot))
        {
            try { Directory.Delete(_storageRoot, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task Customer_portal_account_can_review_pdf_verify_otp_and_complete_signing_while_keeping_contract_approved()
    {
        await using var factory = CreateAppFactory();

        var customerA = await SeedCustomerAsync(factory, "0312345601", "khachhang.a@tancang.vn");
        var customerB = await SeedCustomerAsync(factory, "0312345602", "khachhang.b@haian.vn");

        var (emailA, _) = await RegisterAndActivatePortalAccountAsync(factory, "khachhang.a@tancang.vn", "0312345601");
        var (emailB, _) = await RegisterAndActivatePortalAccountAsync(factory, "khachhang.b@haian.vn", "0312345602");
        var (unlinkedEmail, _) = await RegisterAndActivatePortalAccountAsync(factory, "unlinked@demo.vn", "0399999999");

        var (_, contractId, sessionId, pdfHash) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            customerA,
            customerSignerEmail: emailA,
            sessionStatus: EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.InProgress);

        using var anonymousClient = factory.CreateClient();
        using var internalSalesClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var unlinkedClient = await CreatePortalClientAsync(factory, unlinkedEmail);
        using var customerAClient = await CreatePortalClientAsync(factory, emailA);
        using var customerBClient = await CreatePortalClientAsync(factory, emailB);

        // 1. Chặn anonymous (401), token nội bộ (401), tài khoản chưa liên kết (403), và Khách hàng khác (403)
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymousClient.GetAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await internalSalesClient.GetAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await unlinkedClient.GetAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customerBClient.GetAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customerBClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}/otp", new { })).StatusCode);

        // 2. Danh sách Hồ sơ chờ xử lý trên Cổng KH (UC-52) trả kèm SigningSessionId để mở trang ký
        var pendingResp = await customerAClient.GetAsync("/api/v1/customer-portal/pending-documents");
        pendingResp.EnsureSuccessStatusCode();
        var pendingList = await pendingResp.Content.ReadFromJsonAsync<PortalPendingDocumentListDto>(JsonOptions);
        Assert.NotNull(pendingList);
        var pendingItem = Assert.Single(pendingList.Items, i => i.DocumentId == contractId);
        Assert.Equal(sessionId, pendingItem.SigningSessionId);
        Assert.Contains(PortalPendingActions.Sign, pendingItem.AllowedActions);

        // 3. Xem lại hồ sơ và tải PDF đúng mã băm trước khi ký
        var detailResp = await customerAClient.GetAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}");
        detailResp.EnsureSuccessStatusCode();
        var detail = await detailResp.Content.ReadFromJsonAsync<CustomerSigningSessionDetailDto>(JsonOptions);
        Assert.NotNull(detail);
        Assert.True(detail.CanSign);
        Assert.True(detail.CanDecline);
        Assert.True(detail.CanRequestResend);
        Assert.Equal(pdfHash, detail.PdfHash);
        Assert.Equal("Approved", detail.DocumentStatus);
        Assert.EndsWith(sessionId.ToString("N")[..8].ToUpperInvariant(), detail.Code);
        var directorRound = Assert.Single(detail.SignRounds, r => r.Party == EsignSignerParties.Director);
        Assert.Null(directorRound.SignerUserId);

        var pdfResp = await customerAClient.GetAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}/pdf");
        pdfResp.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
        Assert.Equal(pdfHash, pdfResp.Headers.GetValues("X-Document-Sha256").Single());
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfBytes));

        // 4. Kiểm tra các điều kiện chặn trước khi ký: chưa xem tài liệu (400), sai hash (409), sai version (409), chưa yêu cầu OTP (400)
        var unreviewedResp = await customerAClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/sign",
            new SubmitCustomerSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: false, OtpCode: "123456"));
        Assert.Equal(HttpStatusCode.BadRequest, unreviewedResp.StatusCode);

        var badHashResp = await customerAClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/sign",
            new SubmitCustomerSignRequest(new string('f', 64), DocumentVersion: 1, HasReviewedDocument: true, OtpCode: "123456"));
        Assert.Equal(HttpStatusCode.Conflict, badHashResp.StatusCode);

        var badVersionResp = await customerAClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/sign",
            new SubmitCustomerSignRequest(pdfHash, DocumentVersion: 99, HasReviewedDocument: true, OtpCode: "123456"));
        Assert.Equal(HttpStatusCode.Conflict, badVersionResp.StatusCode);

        var noOtpResp = await customerAClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/sign",
            new SubmitCustomerSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: true, OtpCode: "123456"));
        Assert.Equal(HttpStatusCode.BadRequest, noOtpResp.StatusCode);

        // 5. Yêu cầu OTP -> nhập sai OTP bị từ chối (400) nhưng phiên vẫn giữ Signing để thử lại
        var otpResp = await customerAClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}/otp", new { });
        otpResp.EnsureSuccessStatusCode();
        var otpPayload = await otpResp.Content.ReadFromJsonAsync<RequestCustomerOtpResponse>(JsonOptions);
        Assert.NotNull(otpPayload);
        Assert.True(otpPayload.Sent);
        Assert.NotNull(otpPayload.DevOtpCode);
        Assert.Equal(6, otpPayload.DevOtpCode!.Length);

        var wrongOtp = otpPayload.DevOtpCode == "000000" ? "111111" : "000000";
        var wrongOtpResp = await customerAClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/sign",
            new SubmitCustomerSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: true, OtpCode: wrongOtp));
        Assert.Equal(HttpStatusCode.BadRequest, wrongOtpResp.StatusCode);

        // 6. Nhập đúng OTP kèm Idempotency-Key -> ký thành công, lưu thời điểm ký, Hợp đồng vẫn giữ Approved
        var idemKey = $"cust-sign-{Guid.NewGuid():N}";
        using var signReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/customer-portal/signing-sessions/{sessionId}/sign")
        {
            Content = JsonContent.Create(new SubmitCustomerSignRequest(
                pdfHash,
                DocumentVersion: 1,
                HasReviewedDocument: true,
                OtpCode: otpPayload.DevOtpCode,
                SignatureMethod: "stamp")),
        };
        signReq.Headers.Add("Idempotency-Key", idemKey);
        var signResp = await customerAClient.SendAsync(signReq);
        signResp.EnsureSuccessStatusCode();
        var signResult = await signResp.Content.ReadFromJsonAsync<SubmitCustomerSignResponse>(JsonOptions);
        Assert.NotNull(signResult);
        Assert.Equal(EsignSessionStatuses.Signed, signResult.Status);
        Assert.False(signResult.AwaitingCallback);
        Assert.NotNull(signResult.SignedAtUtc);

        // Gửi lại cùng Idempotency-Key trả kết quả idempotent (200)
        using var replayReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/customer-portal/signing-sessions/{sessionId}/sign")
        {
            Content = JsonContent.Create(new SubmitCustomerSignRequest(
                pdfHash,
                DocumentVersion: 1,
                HasReviewedDocument: true,
                OtpCode: otpPayload.DevOtpCode)),
        };
        replayReq.Headers.Add("Idempotency-Key", idemKey);
        var replayResp = await customerAClient.SendAsync(replayReq);
        replayResp.EnsureSuccessStatusCode();

        // Kiểm tra dữ liệu DB: Phiên ký Signed + có SignedAt; Hợp đồng giữ Approved; OTP không nằm trong audit log
        await using var verifyScope = factory.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
        Assert.Equal(EsignSessionStatuses.Signed, session.Status);
        var rounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions)!;
        var customerRound = rounds.Single(r => r.Party == EsignSignerParties.Customer);
        Assert.Equal(EsignSignRoundStatuses.Signed, customerRound.Status);
        Assert.NotNull(customerRound.SignedAt);
        Assert.False(string.IsNullOrWhiteSpace(customerRound.CallbackEventId));

        var contract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
        Assert.Equal(ContractStatus.Approved, contract.Status);

        var auditLogs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == sessionId)
            .ToListAsync();
        Assert.Contains(auditLogs, l => l.Action == "CustomerConfirmElectronicSigning");
        Assert.DoesNotContain(auditLogs, l =>
            (l.Note?.Contains(otpPayload.DevOtpCode, StringComparison.Ordinal) ?? false) ||
            (l.ChangesJson?.Contains(otpPayload.DevOtpCode, StringComparison.Ordinal) ?? false));
    }

    [Fact]
    public async Task Customer_can_sign_via_secure_link_token_and_invalid_or_expired_link_tokens_are_rejected()
    {
        await using var factory = CreateAppFactory();

        var customerId = await SeedCustomerAsync(factory, "0312345611", "link.signer@tancang.vn");
        var (_, contractId, sessionId, pdfHash) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            customerId,
            customerSignerEmail: "link.signer@tancang.vn",
            sessionStatus: EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.InProgress);

        string validToken;
        string expiredToken;
        string wrongSessionToken;
        using (var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id))
        {
            var linkResp = await ownerClient.PostAsync($"/api/v1/dev/esign/mock-webhook/sessions/{sessionId}/customer-link", content: null);
            linkResp.EnsureSuccessStatusCode();
            var built = await linkResp.Content.ReadFromJsonAsync<BuildCustomerSigningLinkResponse>(JsonOptions);
            Assert.NotNull(built);
            Assert.Equal(sessionId, built.SessionId);
            Assert.Equal(2, built.RoundOrder);
            Assert.Contains(sessionId.ToString("D"), built.SigningPath);
            validToken = built.Token;
        }
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tokenService = scope.ServiceProvider.GetRequiredService<CustomerSigningLinkTokenService>();
            expiredToken = tokenService.CreateToken(sessionId, roundOrder: 2, signerEmail: "link.signer@tancang.vn", lifetime: TimeSpan.FromSeconds(-5));
            wrongSessionToken = tokenService.CreateToken(Guid.NewGuid(), roundOrder: 2, signerEmail: "link.signer@tancang.vn");
        }

        // 1. Token giả mạo, hết hạn, hoặc sai phiên ký đều bị từ chối 401
        foreach (var badToken in new[] { "invalid.token", expiredToken, wrongSessionToken })
        {
            using var badClient = CreateLinkTokenClient(factory, badToken);
            var res = await badClient.GetAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}");
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        // 2. Token hợp lệ xem được phiên ký, tải PDF, yêu cầu OTP và ký hoàn tất không cần Bearer JWT
        using var linkClient = CreateLinkTokenClient(factory, validToken);
        var detail = await linkClient.GetFromJsonAsync<CustomerSigningSessionDetailDto>(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}", JsonOptions);
        Assert.NotNull(detail);
        Assert.True(detail.CanSign);

        var pdfResp = await linkClient.GetAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}/pdf");
        pdfResp.EnsureSuccessStatusCode();

        var otpResp = await linkClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sessionId}/otp", new { });
        otpResp.EnsureSuccessStatusCode();
        var otp = await otpResp.Content.ReadFromJsonAsync<RequestCustomerOtpResponse>(JsonOptions);
        Assert.NotNull(otp?.DevOtpCode);

        var signResp = await linkClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/sign",
            new SubmitCustomerSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: true, OtpCode: otp!.DevOtpCode));
        signResp.EnsureSuccessStatusCode();
        var signed = await signResp.Content.ReadFromJsonAsync<SubmitCustomerSignResponse>(JsonOptions);
        Assert.Equal(EsignSessionStatuses.Signed, signed?.Status);

        // Hợp đồng vẫn giữ trạng thái phê duyệt nội bộ Approved
        await using var verifyScope = factory.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
        Assert.Equal(ContractStatus.Approved, contract.Status);
    }

    [Fact]
    public async Task Customer_cannot_sign_before_director_round_or_when_not_designated_signer_or_on_non_signing_sessions()
    {
        await using var factory = CreateAppFactory();

        var customerId = await SeedCustomerAsync(factory, "0312345622", "designated@tancang.vn");
        var (portalEmail, _) = await RegisterAndActivatePortalAccountAsync(factory, "other.contact@tancang.vn", "0312345622");
        using var nonDesignatedClient = await CreatePortalClientAsync(factory, portalEmail);

        // 1. Cùng Khách hàng nhưng email tài khoản KHÔNG khớp người ký được chỉ định -> xem được nhưng không được ký/từ chối (403)
        var (_, _, sessionOtherSigner, hashOther) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            customerId,
            customerSignerEmail: "designated@tancang.vn",
            sessionStatus: EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.InProgress);

        var detailOther = await nonDesignatedClient.GetFromJsonAsync<CustomerSigningSessionDetailDto>(
            $"/api/v1/customer-portal/signing-sessions/{sessionOtherSigner}", JsonOptions);
        Assert.NotNull(detailOther);
        Assert.False(detailOther.CanSign);
        Assert.False(detailOther.CanDecline);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await nonDesignatedClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sessionOtherSigner}/otp", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await nonDesignatedClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sessionOtherSigner}/sign",
                new SubmitCustomerSignRequest(hashOther, DocumentVersion: 1, HasReviewedDocument: true, OtpCode: "123456"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await nonDesignatedClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sessionOtherSigner}/decline",
                new DeclineCustomerSignRequest("Không đúng người ký"))).StatusCode);

        // 2. Đúng người ký nhưng đang ở Lượt 1 Ban Giám đốc -> 409 Conflict
        var (_, _, sessionDirectorTurn, hashDir) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            customerId,
            customerSignerEmail: portalEmail,
            sessionStatus: EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.InProgress,
            round2Status: EsignSignRoundStatuses.Pending);

        var detailDirTurn = await nonDesignatedClient.GetFromJsonAsync<CustomerSigningSessionDetailDto>(
            $"/api/v1/customer-portal/signing-sessions/{sessionDirectorTurn}", JsonOptions);
        Assert.NotNull(detailDirTurn);
        Assert.False(detailDirTurn.CanSign);
        Assert.False(detailDirTurn.CanDecline);
        Assert.False(detailDirTurn.CanRequestResend);

        Assert.Equal(HttpStatusCode.Conflict,
            (await nonDesignatedClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sessionDirectorTurn}/otp", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await nonDesignatedClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sessionDirectorTurn}/sign",
                new SubmitCustomerSignRequest(hashDir, DocumentVersion: 1, HasReviewedDocument: true, OtpCode: "123456"))).StatusCode);

        // 3. Phiên ký đã Signed -> chặn ký / từ chối / đề nghị gửi lại (409)
        var (_, _, signedSessionId, hashSigned) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            customerId,
            customerSignerEmail: portalEmail,
            sessionStatus: EsignSessionStatuses.Signed,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.Signed);

        Assert.Equal(HttpStatusCode.Conflict,
            (await nonDesignatedClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{signedSessionId}/sign",
                new SubmitCustomerSignRequest(hashSigned, DocumentVersion: 1, HasReviewedDocument: true, OtpCode: "123456"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await nonDesignatedClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{signedSessionId}/decline",
                new DeclineCustomerSignRequest("Đã ký rồi"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await nonDesignatedClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{signedSessionId}/resend-request",
                new RequestCustomerResendRequest("Xin gửi lại"))).StatusCode);
    }

    [Fact]
    public async Task Customer_decline_requires_reason_cancels_session_preserves_internal_approval_and_allows_owner_resend()
    {
        await using var factory = CreateAppFactory();

        var customerId = await SeedCustomerAsync(factory, "0312345633", "decline.customer@tancang.vn");
        var (portalEmail, _) = await RegisterAndActivatePortalAccountAsync(factory, "decline.customer@tancang.vn", "0312345633");
        using var customerClient = await CreatePortalClientAsync(factory, portalEmail);
        using var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        var (_, contractId, sessionId, _) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            customerId,
            customerSignerEmail: portalEmail,
            sessionStatus: EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.InProgress);

        // 1. Từ chối không nhập lý do -> 400 Bad Request
        var missingReasonResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/decline",
            new DeclineCustomerSignRequest("   "));
        Assert.Equal(HttpStatusCode.BadRequest, missingReasonResp.StatusCode);

        // 2. Từ chối kèm lý do -> Phiên ký chuyển Cancelled, Lượt KH chuyển Declined, Hợp đồng vẫn Approved
        var declineReason = "Sai tên người đại diện pháp luật trên trang 1 bản PDF.";
        var declineResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/decline",
            new DeclineCustomerSignRequest(declineReason));
        declineResp.EnsureSuccessStatusCode();
        var declinedDetail = await declineResp.Content.ReadFromJsonAsync<CustomerSigningSessionDetailDto>(JsonOptions);
        Assert.NotNull(declinedDetail);
        Assert.Equal(EsignSessionStatuses.Cancelled, declinedDetail.Status);
        Assert.Equal(declineReason, declinedDetail.FailureReason);
        Assert.Equal("Approved", declinedDetail.DocumentStatus);

        var customerRound = declinedDetail.SignRounds.Single(r => r.Party == EsignSignerParties.Customer);
        Assert.Equal(EsignSignRoundStatuses.Declined, customerRound.Status);
        Assert.Equal(declineReason, customerRound.Reason);

        // Kiểm tra OutboxEvent hủy giao dịch + thông báo Người phụ trách và Hợp đồng giữ Approved
        await using (var verifyScope = factory.Services.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var contract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
            Assert.Equal(ContractStatus.Approved, contract.Status);

            var outboxTypes = await db.Set<OutboxEvent>().AsNoTracking()
                .Where(e => e.RelatedEntityId == sessionId)
                .Select(e => e.EventType)
                .ToListAsync();
            Assert.Contains(EsignOutboxEventTypes.CancelTransaction, outboxTypes);
            Assert.Contains(EsignOutboxEventTypes.SendNotification, outboxTypes);
        }

        // 3. Bộ phận phụ trách (MinhAnh) xử lý tiếp: gửi lại Phiên ký mới liên kết phiên cũ (UC-18)
        var resendResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/resend",
            new ResendSigningSessionRequest(Note: "Đã cập nhật tên người đại diện và gửi lại."));
        Assert.Equal(HttpStatusCode.Created, resendResp.StatusCode);
        var resent = await resendResp.Content.ReadFromJsonAsync<ResendSigningSessionResponse>(JsonOptions);
        Assert.NotNull(resent);
        Assert.Equal(sessionId, resent.PreviousSessionId);
        Assert.NotEqual(sessionId, resent.Session.Id);

        // Phiên ký cũ đã bị thay thế bởi phiên mới -> Khách hàng không được đề nghị gửi lại trên phiên cũ nữa (409)
        var supersededResendResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sessionId}/resend-request",
            new RequestCustomerResendRequest("Thử đề nghị trên phiên cũ đã được thay thế."));
        Assert.Equal(HttpStatusCode.Conflict, supersededResendResp.StatusCode);

        // 4. Với Bảng thanh toán (PAY-07, ADR 0015): Khách hàng từ chối ký thì bảng về Yêu cầu sửa
        var (sheetId, sheetSessionId) = await SeedApprovedPaymentSheetWaitingCustomerAsync(factory, customerId, portalEmail);
        var sheetDeclineResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sheetSessionId}/decline",
            new DeclineCustomerSignRequest("Chưa khớp số liệu phụ phí bến bãi."));
        sheetDeclineResp.EnsureSuccessStatusCode();

        await using (var sheetScope = factory.Services.CreateAsyncScope())
        {
            var db = sheetScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var sheet = await db.Set<PaymentSheet>().AsNoTracking().SingleAsync(p => p.Id == sheetId);
            Assert.Equal("RevisionRequested", sheet.Status);
            Assert.Equal("Chưa khớp số liệu phụ phí bến bãi.", sheet.EditReason);
        }
    }

    [Fact]
    public async Task Customer_resend_request_requires_reason_works_on_failed_session_preserves_approval_and_is_idempotent()
    {
        await using var factory = CreateAppFactory();

        var customerId = await SeedCustomerAsync(factory, "0312345644", "resend.customer@tancang.vn");
        var (portalEmail, _) = await RegisterAndActivatePortalAccountAsync(factory, "resend.customer@tancang.vn", "0312345644");
        using var customerClient = await CreatePortalClientAsync(factory, portalEmail);

        var (_, contractId, failedSessionId, _) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            customerId,
            customerSignerEmail: portalEmail,
            sessionStatus: EsignSessionStatuses.Failed,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.Failed);

        // 1. Đề nghị gửi lại thiếu lý do -> 400 Bad Request
        var noReasonResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{failedSessionId}/resend-request",
            new RequestCustomerResendRequest(""));
        Assert.Equal(HttpStatusCode.BadRequest, noReasonResp.StatusCode);

        // 2. Đề nghị gửi lại hợp lệ kèm Idempotency-Key -> 201 Created, giữ nguyên Failed và Approved
        var reason = "Phiên ký trước đã hết hạn xác thực OTP, đề nghị gửi lại phiên ký mới.";
        var idemKey = $"resend-req-{Guid.NewGuid():N}";
        using var req1 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/customer-portal/signing-sessions/{failedSessionId}/resend-request")
        {
            Content = JsonContent.Create(new RequestCustomerResendRequest(reason)),
        };
        req1.Headers.Add("Idempotency-Key", idemKey);
        var resp1 = await customerClient.SendAsync(req1);
        Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);
        var created = await resp1.Content.ReadFromJsonAsync<RequestCustomerResendResponse>(JsonOptions);
        Assert.NotNull(created);
        Assert.False(created.Duplicate);
        Assert.StartsWith("YC-", created.RequestCode);
        Assert.Equal(EsignSessionStatuses.Failed, created.SessionStatus);

        // 3. Gửi lại cùng Idempotency-Key -> 200 OK (Duplicate = true), không tạo bản ghi thứ hai
        using var req2 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/customer-portal/signing-sessions/{failedSessionId}/resend-request")
        {
            Content = JsonContent.Create(new RequestCustomerResendRequest(reason)),
        };
        req2.Headers.Add("Idempotency-Key", idemKey);
        var resp2 = await customerClient.SendAsync(req2);
        Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
        var replayed = await resp2.Content.ReadFromJsonAsync<RequestCustomerResendResponse>(JsonOptions);
        Assert.NotNull(replayed);
        Assert.True(replayed.Duplicate);
        Assert.Equal(created.RequestId, replayed.RequestId);

        // 4. GET chi tiết phiên ký hiển thị ResendRequestStatus; Hợp đồng giữ nguyên Approved
        var detail = await customerClient.GetFromJsonAsync<CustomerSigningSessionDetailDto>(
            $"/api/v1/customer-portal/signing-sessions/{failedSessionId}", JsonOptions);
        Assert.NotNull(detail);
        Assert.Contains(created.RequestCode, detail.ResendRequestStatus ?? string.Empty);
        Assert.Equal("Approved", detail.DocumentStatus);

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
        Assert.Equal(ContractStatus.Approved, contract.Status);
        var requestCount = await db.Set<CustomerRequest>().AsNoTracking()
            .CountAsync(r => r.RelatedEntityId == failedSessionId && r.RequestType == CustomerSigningService.SigningResendRequestType);
        Assert.Equal(1, requestCount);
    }

    [Fact]
    public async Task Payment_sheet_signing_completes_to_signing_complete_and_otp_lockout_keeps_cooldown()
    {
        await using var factory = CreateAppFactory();

        var customerId = await SeedCustomerAsync(factory, "0312345655", "portal.pay@tancang.vn");
        var (portalEmail, accountId) = await RegisterAndActivatePortalAccountAsync(factory, "portal.pay@tancang.vn", "0312345655");
        using var customerClient = await CreatePortalClientAsync(factory, portalEmail);

        // 1. Nhập sai OTP 5 lần bị khóa mã OTP và gọi ngay POST /otp vẫn bị chặn 409 esign.otp.cooldown
        var (_, contractId, otpSessionId, otpPdfHash) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            customerId,
            customerSignerEmail: "representative.other@tancang.vn",
            sessionStatus: EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.InProgress,
            customerSignerAccountId: accountId);

        // Tài khoản Cổng KH khớp theo SignerUserId dù email đại diện khác email đăng nhập (tương thích TASK-66 + UC-52)
        var pendingResp = await customerClient.GetAsync("/api/v1/customer-portal/pending-documents");
        pendingResp.EnsureSuccessStatusCode();
        var pending = await pendingResp.Content.ReadFromJsonAsync<PortalPendingDocumentListDto>(JsonOptions);
        Assert.NotNull(pending);
        var matchedPending = Assert.Single(pending.Items, i => i.DocumentId == contractId);
        Assert.Equal(otpSessionId, matchedPending.SigningSessionId);

        var otpResp = await customerClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{otpSessionId}/otp", new { });
        otpResp.EnsureSuccessStatusCode();
        var issuedOtp = await otpResp.Content.ReadFromJsonAsync<RequestCustomerOtpResponse>(JsonOptions);
        Assert.NotNull(issuedOtp?.DevOtpCode);

        var wrongOtp = issuedOtp!.DevOtpCode == "111111" ? "222222" : "111111";
        for (var attempt = 1; attempt <= CustomerSigningOtpStore.MaxFailedAttempts; attempt++)
        {
            var failResp = await customerClient.PostAsJsonAsync(
                $"/api/v1/customer-portal/signing-sessions/{otpSessionId}/sign",
                new SubmitCustomerSignRequest(otpPdfHash, DocumentVersion: 1, HasReviewedDocument: true, OtpCode: wrongOtp));
            Assert.Equal(HttpStatusCode.BadRequest, failResp.StatusCode);
        }

        // Sau 5 lần sai, mã OTP cũ đã bị vô hiệu hóa (nhập lại mã đúng cũng bị từ chối 400)
        var lockedRetry = await customerClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{otpSessionId}/sign",
            new SubmitCustomerSignRequest(otpPdfHash, DocumentVersion: 1, HasReviewedDocument: true, OtpCode: issuedOtp.DevOtpCode));
        Assert.Equal(HttpStatusCode.BadRequest, lockedRetry.StatusCode);

        // Gọi lại POST /otp ngay lập tức vẫn bị chặn cooldown 60 giây (409 esign.otp.cooldown)
        var cooldownResp = await customerClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{otpSessionId}/otp", new { });
        Assert.Equal(HttpStatusCode.Conflict, cooldownResp.StatusCode);
        var cooldownBody = await cooldownResp.Content.ReadAsStringAsync();
        Assert.Contains("esign.otp.cooldown", cooldownBody, StringComparison.Ordinal);

        // 2. Khách hàng ký hoàn tất lượt cuối của PaymentSheet -> PaymentSheet.Status == "SigningComplete" (PAY-07)
        var (sheetId, sheetSessionId) = await SeedApprovedPaymentSheetWaitingCustomerAsync(factory, customerId, portalEmail);
        var sheetDetail = await customerClient.GetFromJsonAsync<CustomerSigningSessionDetailDto>(
            $"/api/v1/customer-portal/signing-sessions/{sheetSessionId}", JsonOptions);
        Assert.NotNull(sheetDetail);
        Assert.True(sheetDetail.CanSign);

        var sheetOtpResp = await customerClient.PostAsJsonAsync($"/api/v1/customer-portal/signing-sessions/{sheetSessionId}/otp", new { });
        sheetOtpResp.EnsureSuccessStatusCode();
        var sheetOtp = await sheetOtpResp.Content.ReadFromJsonAsync<RequestCustomerOtpResponse>(JsonOptions);
        Assert.NotNull(sheetOtp?.DevOtpCode);

        var sheetSignResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/customer-portal/signing-sessions/{sheetSessionId}/sign",
            new SubmitCustomerSignRequest(sheetDetail.PdfHash, DocumentVersion: sheetDetail.DocumentVersion, HasReviewedDocument: true, OtpCode: sheetOtp!.DevOtpCode));
        sheetSignResp.EnsureSuccessStatusCode();
        var sheetSignResult = await sheetSignResp.Content.ReadFromJsonAsync<SubmitCustomerSignResponse>(JsonOptions);
        Assert.Equal(EsignSessionStatuses.Signed, sheetSignResult?.Status);

        await using var sheetVerifyScope = factory.Services.CreateAsyncScope();
        var sheetDb = sheetVerifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sheet = await sheetDb.Set<PaymentSheet>().AsNoTracking().SingleAsync(p => p.Id == sheetId);
        Assert.Equal("SigningComplete", sheet.Status);
    }

    private async Task<Guid> SeedCustomerAsync(WebApplicationFactory<Program> factory, string taxCode, string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid();
        db.Set<Customer>().Add(new Customer
        {
            Id = id,
            Code = $"KH-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = $"Công ty TNHH Kiểm thử {taxCode[^4..]}",
            TaxCode = taxCode,
            Address = "123 Lê Lợi, TP.HCM",
            Representative = "Trần Minh Khôi",
            ContactPerson = "Trần Minh Khôi",
            Phone = "0909123456",
            Email = email,
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<(string Email, Guid AccountId)> RegisterAndActivatePortalAccountAsync(
        WebApplicationFactory<Program> factory,
        string email,
        string taxCode)
    {
        using var client = factory.CreateClient();
        var regResp = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts", new
        {
            Email = email,
            Password = PortalPassword,
            ConfirmPassword = PortalPassword,
            CompanyName = $"Công ty TNHH Kiểm thử {taxCode[^4..]}",
            TaxCode = taxCode,
            ContactName = "Trần Minh Khôi",
            Phone = "0909123456",
        });
        regResp.EnsureSuccessStatusCode();
        var reg = await regResp.Content.ReadFromJsonAsync<RegisterPortalResponse>(JsonOptions);
        Assert.NotNull(reg?.ActivationUrl);

        var uri = new Uri(reg!.ActivationUrl!);
        var token = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query)["token"].ToString();
        Assert.False(string.IsNullOrWhiteSpace(token));

        var actResp = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate", new { Token = token });
        actResp.EnsureSuccessStatusCode();
        return (email, reg.Id);
    }

    private async Task<HttpClient> CreatePortalClientAsync(WebApplicationFactory<Program> factory, string email)
    {
        using var anon = factory.CreateClient();
        var loginResp = await anon.PostAsJsonAsync("/api/v1/customer-portal/auth/login", new
        {
            Email = email,
            Password = PortalPassword,
        });
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<CustomerLoginResponse>(JsonOptions);
        Assert.NotNull(login?.AccessToken);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        return client;
    }

    private static HttpClient CreateLinkTokenClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(CustomerSigningController.SigningTokenHeader, token);
        return client;
    }

    private async Task<(Guid CustomerId, Guid ContractId, Guid SessionId, string PdfHash)> SeedApprovedContractWithSigningSessionAsync(
        WebApplicationFactory<Program> factory,
        Guid customerId,
        string customerSignerEmail,
        string sessionStatus,
        string round1Status,
        string round2Status,
        Guid? customerSignerAccountId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();

        var stored = await SaveSamplePdfAsync(storage);
        var contractId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.Set<Contract>().Add(new Contract
        {
            Id = contractId,
            Code = $"HD-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Name = "Hợp đồng dịch vụ xếp dỡ container 2026",
            EffectiveDate = now.AddDays(-5),
            ExpiryDate = now.AddMonths(12),
            ContractValue = 850_000_000m,
            Currency = "VND",
            PaymentTerms = "Thanh toán trong vòng 15 ngày.",
            ServiceTerms = "Xếp dỡ và lưu bãi container.",
            Status = ContractStatus.Approved,
            ContentVersion = 1,
            Attachments = StoredAttachments.ToJson([
                new StoredAttachment(
                    Id: Guid.NewGuid(),
                    FileName: "hop-dong-ky.pdf",
                    ContentType: "application/pdf",
                    SizeBytes: stored.SizeBytes,
                    ChecksumSha256: stored.ChecksumSha256,
                    StoragePath: stored.StoragePath,
                    UploadedById: IdentitySeed.Users.MinhAnh.Id,
                    UploadedAt: now,
                    Visibility: AttachmentVisibilities.Customer),
            ]),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            CreatedAt = now.AddDays(-2),
        });

        var sessionId = Guid.NewGuid();
        var rounds = new List<EsignSignRoundItem>
        {
            new(1, EsignSignerParties.Director, IdentitySeed.Users.DucHung.FullName, IdentitySeed.Users.DucHung.Email,
                IdentitySeed.Users.DucHung.Id, round1Status,
                round1Status == EsignSignRoundStatuses.Signed ? now.AddHours(-1) : null),
            new(2, EsignSignerParties.Customer, "Trần Minh Khôi", customerSignerEmail,
                customerSignerAccountId, round2Status,
                round2Status == EsignSignRoundStatuses.Signed ? now.AddMinutes(-10) : null),
        };

        db.Set<EsignSession>().Add(new EsignSession
        {
            Id = sessionId,
            DocumentType = ApprovalSeed.ContractDocumentType,
            DocumentId = contractId,
            PdfFilePath = stored.StoragePath,
            PdfHash = stored.ChecksumSha256,
            ExternalTransactionId = sessionStatus == EsignSessionStatuses.PendingSend ? null : $"MOCK-ESIGN-TX-{sessionId:N}",
            IdempotencyKey = $"seed-cust-key-{sessionId:N}",
            Status = sessionStatus,
            SignRounds = JsonSerializer.Serialize(rounds, JsonOptions),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            CreatedAt = now.AddHours(-2),
        });

        await db.SaveChangesAsync();
        return (customerId, contractId, sessionId, stored.ChecksumSha256);
    }

    private async Task<(Guid SheetId, Guid SessionId)> SeedApprovedPaymentSheetWaitingCustomerAsync(
        WebApplicationFactory<Program> factory,
        Guid customerId,
        string customerSignerEmail)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();

        var stored = await SaveSamplePdfAsync(storage);
        var now = DateTimeOffset.UtcNow;
        var contractId = Guid.NewGuid();
        var periodId = Guid.NewGuid();
        var sheetId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        db.Set<Contract>().Add(new Contract
        {
            Id = contractId,
            Code = $"HD-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Name = "Hợp đồng cho Bảng thanh toán kiểm thử",
            EffectiveDate = now.AddDays(-30),
            ExpiryDate = now.AddMonths(12),
            ContractValue = 300_000_000m,
            Currency = "VND",
            PaymentTerms = "Thanh toán trong 15 ngày.",
            ServiceTerms = "Vận tải biển.",
            Status = ContractStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            CreatedAt = now.AddDays(-30),
        });

        db.Set<ProductionPeriod>().Add(new ProductionPeriod
        {
            Id = periodId,
            ContractId = contractId,
            PeriodName = "Tháng 11/2026",
            PeriodStart = now.AddDays(-20),
            PeriodEnd = now.AddDays(-1),
            IsLocked = true,
            LockedBy = IdentitySeed.Users.MinhHoang.Id,
            LockedAt = now.AddDays(-1),
            ReconciliationStatus = "Agreed",
        });

        db.Set<PaymentSheet>().Add(new PaymentSheet
        {
            Id = sheetId,
            Code = $"TT-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            ContractId = contractId,
            PeriodId = periodId,
            DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
            CustomerId = customerId,
            Status = PaymentSheetSigningDocumentHandler.ApprovedStatus,
            CreatedBy = IdentitySeed.Users.ThuHuong.Id,
            CreatedAt = now.AddDays(-2),
        });

        var rounds = new List<EsignSignRoundItem>
        {
            new(1, EsignSignerParties.Director, IdentitySeed.Users.DucHung.FullName, IdentitySeed.Users.DucHung.Email,
                IdentitySeed.Users.DucHung.Id, EsignSignRoundStatuses.Signed, now.AddHours(-1)),
            new(2, EsignSignerParties.Customer, "Trần Minh Khôi", customerSignerEmail,
                null, EsignSignRoundStatuses.InProgress, null),
        };

        db.Set<EsignSession>().Add(new EsignSession
        {
            Id = sessionId,
            DocumentType = PaymentSheetSigningDocumentHandler.DocumentTypeCode,
            DocumentId = sheetId,
            PdfFilePath = stored.StoragePath,
            PdfHash = stored.ChecksumSha256,
            ExternalTransactionId = $"MOCK-ESIGN-TX-{sessionId:N}",
            IdempotencyKey = $"seed-sheet-cust-key-{sessionId:N}",
            Status = EsignSessionStatuses.Signing,
            SignRounds = JsonSerializer.Serialize(rounds, JsonOptions),
            CreatedBy = IdentitySeed.Users.ThuHuong.Id,
            CreatedAt = now.AddHours(-2),
        });

        await db.SaveChangesAsync();
        return (sheetId, sessionId);
    }

    private static async Task<StoredFile> SaveSamplePdfAsync(IAttachmentStorage storage)
    {
        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj <<>> endobj\ntrailer <<>>\n%%EOF\n");
        await using var ms = new MemoryStream(pdfBytes);
        IFormFile file = new FormFile(ms, 0, pdfBytes.Length, "file", "customer-signing-doc.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf",
        };
        return await storage.SaveAsync(Guid.NewGuid(), file, CancellationToken.None);
    }

    private WebApplicationFactory<Program> CreateAppFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", _connectionString);
            builder.UseSetting("Jwt:Key", TestAuth.JwtKey);
            builder.UseSetting("Storage:RootPath", _storageRoot);
            builder.UseSetting("Pricing:ActivationJobEnabled", "false");
            builder.UseSetting("Contracts:LifecycleJobEnabled", "false");
            builder.UseSetting(DevBusinessSeedRunner.EnabledConfigKey, "false");
            builder.UseSetting("Esign:MockWebhook:Enabled", "true");
            builder.UseSetting("Esign:MockWebhook:SigningKey", TestWebhookSigningKey);
        });

    private static string BuildIsolatedConnectionString(string suffix)
    {
        DotNetEnv.Env.NoClobber().TraversePath().Load();
        var baseConnection = Environment.GetEnvironmentVariable("ConnectionStrings__Test")
            ?? throw new InvalidOperationException("Thiếu biến môi trường ConnectionStrings__Test.");
        var csb = new NpgsqlConnectionStringBuilder(baseConnection);
        csb.Database = (csb.Database ?? "qtkd_test") + suffix;
        return csb.ConnectionString;
    }

    private static async Task DropDatabaseIfExistsAsync(string connectionString)
    {
        await using (var poolConn = new NpgsqlConnection(connectionString))
        {
            NpgsqlConnection.ClearPool(poolConn);
        }

        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.EnsureDeletedAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
        }
    }
}
