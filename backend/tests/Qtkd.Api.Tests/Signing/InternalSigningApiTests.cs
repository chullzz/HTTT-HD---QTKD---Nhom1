using System.Net;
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
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Signing;

/// <summary>
/// Kiểm thử tích hợp trên PostgreSQL thật cho API Ký điện tử nội bộ (TASK-67, PB-19, PB-20, UC-17, UC-18):
/// - Chặn ký sai quyền / sai Lượt ký
/// - Xem lại PDF đúng mã băm trước khi ký
/// - Lưu kết quả ký qua callback và cập nhật trạng thái Phiên ký
/// - Ban Giám đốc từ chối ký (Hợp đồng giữ nguyên Đã duyệt; Bảng thanh toán chuyển Yêu cầu sửa)
/// - Hủy Phiên ký đang chờ có lý do, Gửi lại khi hết hạn/lỗi/hủy, Đổi người ký và chống gửi trùng
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class InternalSigningApiTests : IAsyncLifetime
{
    private const string TestWebhookSigningKey = "test-only-mock-webhook-signing-key-task67"; // gitleaks:allow

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _connectionString = BuildIsolatedConnectionString("_internal_signing_task67");
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), "qtkd-internal-signing-tests-" + Guid.NewGuid().ToString("N"));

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
    public async Task Director_can_review_pdf_sign_via_callback_and_non_designated_signers_are_blocked()
    {
        await using var factory = CreateAppFactory();
        using var directorClient = factory.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        using var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var otherSalesClient = factory.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        using var legalClient = factory.CreateClientAs(IdentitySeed.Users.QuocMinh.Id);
        using var webhookClient = factory.CreateClient();

        var (_, contractId, sessionId, pdfHash) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.InProgress,
            round2Status: EsignSignRoundStatuses.Pending);

        // 1. Tạo một Giám đốc thứ hai có ApprovalApprove nhưng KHÔNG được chỉ định trong Phiên ký
        var secondDirectorId = await SeedAdditionalDirectorAsync(factory, "director2@abc.local");
        using var secondDirectorClient = factory.CreateClientAs(secondDirectorId);

        // 2. Xem lại văn bản trước khi ký (UC-17 bước 2)
        var detailResp = await directorClient.GetAsync($"/api/v1/signing-sessions/{sessionId}");
        detailResp.EnsureSuccessStatusCode();
        var detail = await detailResp.Content.ReadFromJsonAsync<SigningSessionDetailDto>();
        Assert.NotNull(detail);
        Assert.True(detail.CanSign);
        Assert.True(detail.CanDecline);
        Assert.False(detail.CanCancel);
        Assert.Equal(pdfHash, detail.PdfHash);

        var pdfResp = await directorClient.GetAsync($"/api/v1/signing-sessions/{sessionId}/pdf");
        pdfResp.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
        Assert.Equal(pdfHash, pdfResp.Headers.GetValues("X-Document-Sha256").Single());
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfBytes));

        // 3. Chặn ký sai quyền: Người phụ trách (MinhAnh), Pháp chế (QuocMinh), Kinh doanh khác (VanBinh), Giám đốc khác (secondDirector)
        foreach (var client in new[] { ownerClient, otherSalesClient, legalClient, secondDirectorClient })
        {
            var forbiddenSign = await client.PostAsJsonAsync(
                $"/api/v1/signing-sessions/{sessionId}/sign",
                new InitiateDirectorSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: true));
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenSign.StatusCode);

            var forbiddenDecline = await client.PostAsJsonAsync(
                $"/api/v1/signing-sessions/{sessionId}/decline",
                new DeclineDirectorSignRequest("Không đúng người ký."));
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenDecline.StatusCode);
        }

        // Người không liên quan (VanBinh) xem Phiên ký cũng bị chặn 403
        var forbiddenView = await otherSalesClient.GetAsync($"/api/v1/signing-sessions/{sessionId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenView.StatusCode);

        // 4. Kiểm tra xác nhận đã xem tài liệu & đối chiếu mã băm, phiên bản (kể cả khi HasReviewedDocument = null)
        var nullReviewed = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/sign",
            new InitiateDirectorSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: null));
        Assert.Equal(HttpStatusCode.BadRequest, nullReviewed.StatusCode);

        var notReviewed = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/sign",
            new InitiateDirectorSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: false));
        Assert.Equal(HttpStatusCode.BadRequest, notReviewed.StatusCode);

        var hashMismatch = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/sign",
            new InitiateDirectorSignRequest(new string('a', 64), DocumentVersion: 1, HasReviewedDocument: true));
        Assert.Equal(HttpStatusCode.Conflict, hashMismatch.StatusCode);

        var versionMismatch = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/sign",
            new InitiateDirectorSignRequest(pdfHash, DocumentVersion: 99, HasReviewedDocument: true));
        Assert.Equal(HttpStatusCode.Conflict, versionMismatch.StatusCode);

        // 5. Ban Giám đốc được chỉ định xác nhận ký -> nhận SigningUrl & AwaitingCallback=true
        var initResp = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/sign",
            new InitiateDirectorSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: true, SignatureMethod: "stamp"));
        initResp.EnsureSuccessStatusCode();
        var initiated = await initResp.Content.ReadFromJsonAsync<InitiateDirectorSignResponse>();
        Assert.NotNull(initiated);
        Assert.True(initiated.AwaitingCallback);
        Assert.Equal(1, initiated.RoundOrder);
        Assert.Equal(EsignSessionStatuses.Signing, initiated.Status);
        Assert.False(string.IsNullOrWhiteSpace(initiated.SigningUrl));

        // 6. Callback Signed cho Lượt 1 -> lưu kết quả ký Lượt 1, mở Lượt 2 (Khách hàng), giữ Hợp đồng Approved
        await DeliverSignedCallbackAsync(factory, webhookClient, sessionId, roundOrder: 1, IdentitySeed.Users.DucHung.Email);

        var afterRound1 = await directorClient.GetFromJsonAsync<SigningSessionDetailDto>($"/api/v1/signing-sessions/{sessionId}");
        Assert.NotNull(afterRound1);
        Assert.Equal(EsignSessionStatuses.Signing, afterRound1.Status);
        Assert.False(afterRound1.CanSign); // Đã qua lượt Ban Giám đốc
        Assert.Equal(EsignSignRoundStatuses.Signed, afterRound1.SignRounds[0].Status);
        Assert.NotNull(afterRound1.SignRounds[0].SignedAtUtc);
        Assert.Equal(EsignSignRoundStatuses.InProgress, afterRound1.SignRounds[1].Status);

        // Đã sang lượt Khách hàng -> Ban Giám đốc gọi lại /sign bị chặn 403
        var lateDirectorSign = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/sign",
            new InitiateDirectorSignRequest(pdfHash, DocumentVersion: 1, HasReviewedDocument: true));
        Assert.Equal(HttpStatusCode.Forbidden, lateDirectorSign.StatusCode);

        // 7. Callback Signed cho Lượt 2 -> Phiên ký chuyển Signed, Hợp đồng vẫn giữ Approved
        await DeliverSignedCallbackAsync(factory, webhookClient, sessionId, roundOrder: 2, "tancang@demo.vn");

        var afterRound2 = await directorClient.GetFromJsonAsync<SigningSessionDetailDto>($"/api/v1/signing-sessions/{sessionId}");
        Assert.NotNull(afterRound2);
        Assert.Equal(EsignSessionStatuses.Signed, afterRound2.Status);
        Assert.NotNull(afterRound2.CompletedAtUtc);
        Assert.All(afterRound2.SignRounds, r => Assert.Equal(EsignSignRoundStatuses.Signed, r.Status));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
        Assert.Equal(ContractStatus.Approved, contract.Status);
    }

    [Fact]
    public async Task PaymentSheet_signing_completion_and_director_decline_via_webhook_update_sheet_status_and_block_resend()
    {
        await using var factory = CreateAppFactory();
        using var accountantClient = factory.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);
        using var webhookClient = factory.CreateClient();

        // 1. Callback Signed lượt cuối cho Bảng thanh toán -> chuyển SigningComplete
        var (completedSheetId, completedSessionId) = await SeedApprovedPaymentSheetWithSigningSessionAsync(factory);
        await DeliverSignedCallbackAsync(factory, webhookClient, completedSessionId, roundOrder: 1, IdentitySeed.Users.DucHung.Email);
        await DeliverSignedCallbackAsync(factory, webhookClient, completedSessionId, roundOrder: 2, "nam@haian.vn");

        await using (var verifyScope1 = factory.Services.CreateAsyncScope())
        {
            var db = verifyScope1.ServiceProvider.GetRequiredService<AppDbContext>();
            var completedSheet = await db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == completedSheetId);
            Assert.Equal(PaymentSheetSigningDocumentHandler.SigningCompleteStatus, completedSheet.Status);
        }

        // 2. Callback Declined từ Ban Giám đốc -> Phiên ký Cancelled, lượt sau Cancelled, Bảng thanh toán chuyển RevisionRequested, và POST /resend trả 409 (UC-18 A6)
        var (declinedSheetId, declinedSessionId) = await SeedApprovedPaymentSheetWithSigningSessionAsync(factory);
        var declinedPayload = new MockEsignWebhookPayload(
            EventId: $"evt-decline-{Guid.NewGuid():N}",
            ExternalTransactionId: $"MOCK-ESIGN-TX-{declinedSessionId:N}",
            SessionId: declinedSessionId,
            PdfHash: await GetSessionHashAsync(factory, declinedSessionId),
            RoundOrder: 1,
            SignerEmail: IdentitySeed.Users.DucHung.Email,
            Outcome: EsignSignRoundStatuses.Declined,
            FailureReason: "Số liệu thuế chưa khớp kỳ đối soát.",
            OccurredAtUtc: DateTimeOffset.UtcNow);
        await SendWebhookAsync(webhookClient, declinedPayload);

        await using (var verifyScope2 = factory.Services.CreateAsyncScope())
        {
            var db = verifyScope2.ServiceProvider.GetRequiredService<AppDbContext>();
            var declinedSession = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == declinedSessionId);
            Assert.Equal(EsignSessionStatuses.Cancelled, declinedSession.Status);
            var rounds = JsonSerializer.Deserialize<EsignSignRoundItem[]>(declinedSession.SignRounds, JsonOptions);
            Assert.NotNull(rounds);
            Assert.Equal(EsignSignRoundStatuses.Declined, rounds[0].Status);
            Assert.Equal(EsignSignRoundStatuses.Cancelled, rounds[1].Status);

            var declinedSheet = await db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == declinedSheetId);
            Assert.Equal(PaymentSheetSigningDocumentHandler.RevisionRequestedStatus, declinedSheet.Status);
        }

        var resendBlockedResp = await accountantClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{declinedSessionId}/resend",
            new ResendSigningSessionRequest());
        Assert.Equal(HttpStatusCode.Conflict, resendBlockedResp.StatusCode);
    }

    [Theory]
    [InlineData(EsignSignRoundStatuses.Failed)]
    [InlineData(EsignCallback.Expired)]
    [InlineData("OwnerCancel")]
    public async Task PaymentSheet_moves_to_revision_and_blocks_resend_when_signing_fails_expires_or_is_cancelled(string cause)
    {
        await using var factory = CreateAppFactory();
        using var accountantClient = factory.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);
        var (sheetId, sessionId) = await SeedApprovedPaymentSheetWithSigningSessionAsync(factory);

        if (cause == "OwnerCancel")
        {
            using var cancelled = await accountantClient.PostAsJsonAsync(
                $"/api/v1/signing-sessions/{sessionId}/cancel", new CancelSigningSessionRequest("Dừng ký để kiểm tra."));
            cancelled.EnsureSuccessStatusCode();
        }
        else
        {
            using var webhookClient = factory.CreateClient();
            await SendWebhookAsync(webhookClient, new MockEsignWebhookPayload(
                EventId: $"evt-stop-{Guid.NewGuid():N}",
                ExternalTransactionId: $"MOCK-ESIGN-TX-{sessionId:N}",
                SessionId: sessionId,
                PdfHash: await GetSessionHashAsync(factory, sessionId),
                RoundOrder: 1,
                SignerEmail: IdentitySeed.Users.DucHung.Email,
                Outcome: cause,
                FailureReason: "Phiên ký dừng.",
                OccurredAtUtc: DateTimeOffset.UtcNow));
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var sheet = await db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == sheetId);
            Assert.Equal(PaymentSheetSigningDocumentHandler.RevisionRequestedStatus, sheet.Status);
        }

        using var resend = await accountantClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/resend", new ResendSigningSessionRequest());
        Assert.Equal(HttpStatusCode.Conflict, resend.StatusCode);
    }

    [Fact]
    public async Task Cancel_pending_send_marks_create_outbox_processed_and_resend_enforces_director_role_and_round_structure()
    {
        await using var factory = CreateAppFactory();
        using var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        var (_, contractId, pendingSessionId, _) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            EsignSessionStatuses.PendingSend,
            round1Status: EsignSignRoundStatuses.Pending,
            round2Status: EsignSignRoundStatuses.Pending);

        Guid createOutboxId;
        await using (var seedOutboxScope = factory.Services.CreateAsyncScope())
        {
            var db = seedOutboxScope.ServiceProvider.GetRequiredService<AppDbContext>();
            createOutboxId = Guid.NewGuid();
            db.Set<OutboxEvent>().Add(new OutboxEvent
            {
                Id = createOutboxId,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = pendingSessionId,
                Status = OutboxEventStatuses.Pending,
                Payload = "{}",
            });
            await db.SaveChangesAsync();
        }

        // 1. CandidateDirectors không bao gồm admin (QuanTriHeThong)
        var docSessions = await ownerClient.GetFromJsonAsync<DocumentSigningSessionsDto>(
            $"/api/v1/signing-sessions?documentType={ApprovalSeed.ContractDocumentType}&documentId={contractId}");
        Assert.NotNull(docSessions);
        Assert.DoesNotContain(docSessions.CandidateDirectors, d => d.UserId == IdentitySeed.Users.Admin.Id);
        Assert.Contains(docSessions.CandidateDirectors, d => d.UserId == IdentitySeed.Users.DucHung.Id);

        // 2. Hủy phiên đang PendingSend -> OutboxEvent CreateTransaction chuyển Processed
        var cancelPendingResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{pendingSessionId}/cancel",
            new CancelSigningSessionRequest("Hủy trước khi worker tạo giao dịch."));
        cancelPendingResp.EnsureSuccessStatusCode();

        await using (var verifyOutboxScope = factory.Services.CreateAsyncScope())
        {
            var db = verifyOutboxScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Set<OutboxEvent>().AsNoTracking().SingleAsync(e => e.Id == createOutboxId);
            Assert.Equal(OutboxEventStatuses.Processed, evt.Status);
        }

        // 3. Gửi lại gán admin làm Director -> 400 Bad Request
        var adminDirectorResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{pendingSessionId}/resend",
            new ResendSigningSessionRequest(
            [
                new(Order: 1, Party: EsignSignerParties.Director, SignerUserId: IdentitySeed.Users.Admin.Id),
            ]));
        Assert.Equal(HttpStatusCode.BadRequest, adminDirectorResp.StatusCode);

        // 4. Đổi Party hoặc thêm lượt -> 400 Bad Request
        var swapPartyResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{pendingSessionId}/resend",
            new ResendSigningSessionRequest(
            [
                new(Order: 1, Party: EsignSignerParties.Customer, SignerName: "Khách", SignerEmail: "k@demo.vn"),
            ]));
        Assert.Equal(HttpStatusCode.BadRequest, swapPartyResp.StatusCode);

        var extraRoundResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{pendingSessionId}/resend",
            new ResendSigningSessionRequest(
            [
                new(Order: 1, Party: EsignSignerParties.Director, SignerUserId: IdentitySeed.Users.DucHung.Id),
                new(Order: 2, Party: EsignSignerParties.Customer, SignerName: "Khách", SignerEmail: "k@demo.vn"),
                new(Order: 3, Party: EsignSignerParties.Customer, SignerName: "Thêm", SignerEmail: "them@demo.vn"),
            ]));
        Assert.Equal(HttpStatusCode.BadRequest, extraRoundResp.StatusCode);

        // 5. Gửi đủ mảng nhưng bỏ trống SignerName/SignerEmail ở lượt Customer -> fallback từ phiên trước
        var fallbackResendResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{pendingSessionId}/resend",
            new ResendSigningSessionRequest(
            [
                new(Order: 1, Party: EsignSignerParties.Director),
                new(Order: 2, Party: EsignSignerParties.Customer, SignerName: null, SignerEmail: "moi@tancang.vn"),
            ]));
        Assert.Equal(HttpStatusCode.Created, fallbackResendResp.StatusCode);
        var fallbackResent = await fallbackResendResp.Content.ReadFromJsonAsync<ResendSigningSessionResponse>();
        Assert.NotNull(fallbackResent);
        Assert.Equal("Trần Minh Khôi", fallbackResent.Session.SignRounds[1].SignerName);
        Assert.Equal("moi@tancang.vn", fallbackResent.Session.SignRounds[1].SignerEmail);
    }

    [Fact]
    public async Task Director_decline_cancels_session_while_contract_keeps_approved_and_paymentsheet_moves_to_revision()
    {
        await using var factory = CreateAppFactory();
        using var directorClient = factory.CreateClientAs(IdentitySeed.Users.DucHung.Id);

        // 1. Hợp đồng: Từ chối ký thiếu lý do -> 400; có lý do -> Cancelled, Hợp đồng vẫn Approved
        var (_, contractId, contractSessionId, _) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.InProgress,
            round2Status: EsignSignRoundStatuses.Pending);

        var missingReason = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{contractSessionId}/decline",
            new DeclineDirectorSignRequest("   "));
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);

        var declineContractResp = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{contractSessionId}/decline",
            new DeclineDirectorSignRequest("Sai thông tin điều khoản phạt chậm thanh toán."));
        declineContractResp.EnsureSuccessStatusCode();
        var declinedContractSession = await declineContractResp.Content.ReadFromJsonAsync<SigningSessionDetailDto>();
        Assert.NotNull(declinedContractSession);
        Assert.Equal(EsignSessionStatuses.Cancelled, declinedContractSession.Status);
        Assert.Equal(EsignSignRoundStatuses.Declined, declinedContractSession.SignRounds[0].Status);
        Assert.Equal(EsignSignRoundStatuses.Cancelled, declinedContractSession.SignRounds[1].Status);

        // 2. Bảng thanh toán: Ban Giám đốc từ chối ký -> Phiên ký Cancelled, Bảng thanh toán chuyển RevisionRequested (UC-17 A3, ADR 0015)
        var (sheetId, sheetSessionId) = await SeedApprovedPaymentSheetWithSigningSessionAsync(factory);

        var declineSheetResp = await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sheetSessionId}/decline",
            new DeclineDirectorSignRequest("Đơn giá trên PDF chưa khớp kỳ đối soát."));
        declineSheetResp.EnsureSuccessStatusCode();
        var declinedSheetSession = await declineSheetResp.Content.ReadFromJsonAsync<SigningSessionDetailDto>();
        Assert.NotNull(declinedSheetSession);
        Assert.Equal(EsignSessionStatuses.Cancelled, declinedSheetSession.Status);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var contract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
        Assert.Equal(ContractStatus.Approved, contract.Status);

        var sheet = await db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == sheetId);
        Assert.Equal(PaymentSheetSigningDocumentHandler.RevisionRequestedStatus, sheet.Status);
        Assert.Equal("Đơn giá trên PDF chưa khớp kỳ đối soát.", sheet.EditReason);
    }

    [Fact]
    public async Task Owner_can_cancel_waiting_session_and_resend_with_updated_signers_while_keeping_approval()
    {
        await using var factory = CreateAppFactory();
        using var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var otherClient = factory.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        using var directorClient = factory.CreateClientAs(IdentitySeed.Users.DucHung.Id);

        var secondDirectorId = await SeedAdditionalDirectorAsync(factory, "director-backup@abc.local");

        var (_, contractId, sessionId, _) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.InProgress);

        // 1. Người không phụ trách (VanBinh, DucHung) không được hủy phiên ký
        Assert.Equal(HttpStatusCode.Forbidden, (await otherClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/cancel",
            new CancelSigningSessionRequest("Thử hủy trái phép."))).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await directorClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/cancel",
            new CancelSigningSessionRequest("Giám đốc không phải người phụ trách."))).StatusCode);

        // 2. Hủy thiếu lý do -> 400 Bad Request
        var blankCancel = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/cancel",
            new CancelSigningSessionRequest(" "));
        Assert.Equal(HttpStatusCode.BadRequest, blankCancel.StatusCode);

        // 3. Không được gửi lại khi phiên đang ở trạng thái Đang ký
        var resendWhileSigning = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/resend",
            new ResendSigningSessionRequest());
        Assert.Equal(HttpStatusCode.Conflict, resendWhileSigning.StatusCode);

        // 4. Người phụ trách hủy phiên ký đang chờ kèm lý do -> 200 OK, trạng thái Cancelled
        var cancelResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/cancel",
            new CancelSigningSessionRequest("Đổi người đại diện ký phía Khách hàng."));
        cancelResp.EnsureSuccessStatusCode();
        var cancelled = await cancelResp.Content.ReadFromJsonAsync<SigningSessionDetailDto>();
        Assert.NotNull(cancelled);
        Assert.Equal(EsignSessionStatuses.Cancelled, cancelled.Status);
        Assert.Equal("Đổi người đại diện ký phía Khách hàng.", cancelled.FailureReason);
        Assert.Equal(EsignSignRoundStatuses.Signed, cancelled.SignRounds[0].Status); // Lượt đã ký giữ lịch sử
        Assert.Equal(EsignSignRoundStatuses.Cancelled, cancelled.SignRounds[1].Status);
        Assert.True(cancelled.CanResend);

        // 5. Gửi lại với người ký mới (đổi cả Giám đốc sang secondDirectorId và Khách hàng sang email mới) + kiểm tra validation
        var invalidEmailResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/resend",
            new ResendSigningSessionRequest(
            [
                new(Order: 2, Party: EsignSignerParties.Customer, SignerName: "Trần Văn Mới", SignerEmail: "not-an-email"),
            ]));
        Assert.Equal(HttpStatusCode.BadRequest, invalidEmailResp.StatusCode);

        var nonApproverDirectorResp = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/resend",
            new ResendSigningSessionRequest(
            [
                new(Order: 1, Party: EsignSignerParties.Director, SignerUserId: IdentitySeed.Users.VanBinh.Id),
            ]));
        Assert.Equal(HttpStatusCode.BadRequest, nonApproverDirectorResp.StatusCode);

        // Gửi lại hợp lệ kèm Idempotency-Key
        var idempotencyKey = $"resend-{Guid.NewGuid():N}";
        var resendPayload = new ResendSigningSessionRequest(
            SignRounds:
            [
                new(Order: 1, Party: EsignSignerParties.Director, SignerUserId: secondDirectorId),
                new(Order: 2, Party: EsignSignerParties.Customer, SignerName: "Nguyễn Đại Diện Mới", SignerEmail: "daidien.moi@tancang.vn"),
            ],
            Note: "Gửi lại sau khi cập nhật người đại diện.");

        using var resendReq1 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/signing-sessions/{sessionId}/resend")
        {
            Content = JsonContent.Create(resendPayload),
        };
        resendReq1.Headers.Add("Idempotency-Key", idempotencyKey);
        var resendResp1 = await ownerClient.SendAsync(resendReq1);
        Assert.Equal(HttpStatusCode.Created, resendResp1.StatusCode);
        var resent1 = await resendResp1.Content.ReadFromJsonAsync<ResendSigningSessionResponse>();
        Assert.NotNull(resent1);
        Assert.False(resent1.Duplicate);
        Assert.Equal(sessionId, resent1.PreviousSessionId);
        Assert.Equal(EsignSessionStatuses.PendingSend, resent1.Session.Status);
        Assert.Equal(secondDirectorId, resent1.Session.SignRounds[0].SignerUserId);
        Assert.Equal("Nguyễn Đại Diện Mới", resent1.Session.SignRounds[1].SignerName);
        Assert.Equal("daidien.moi@tancang.vn", resent1.Session.SignRounds[1].SignerEmail);

        // 6. Double submit với cùng Idempotency-Key -> trả về đúng phiên mới, Duplicate=true
        using var resendReq2 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/signing-sessions/{sessionId}/resend")
        {
            Content = JsonContent.Create(resendPayload),
        };
        resendReq2.Headers.Add("Idempotency-Key", idempotencyKey);
        var resendResp2 = await ownerClient.SendAsync(resendReq2);
        Assert.Equal(HttpStatusCode.OK, resendResp2.StatusCode);
        var resent2 = await resendResp2.Content.ReadFromJsonAsync<ResendSigningSessionResponse>();
        Assert.NotNull(resent2);
        Assert.True(resent2.Duplicate);
        Assert.Equal(resent1.Session.Id, resent2.Session.Id);

        // 7. Gửi lại lần nữa với key khác khi phiên mới đang PendingSend -> 409 Conflict
        var resendDuplicateActive = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{sessionId}/resend",
            resendPayload);
        Assert.Equal(HttpStatusCode.Conflict, resendDuplicateActive.StatusCode);

        // 8. Tra cứu lịch sử theo Hồ sơ + kiểm tra Hợp đồng vẫn giữ trạng thái Approved
        var docSessions = await ownerClient.GetFromJsonAsync<DocumentSigningSessionsDto>(
            $"/api/v1/signing-sessions?documentType={ApprovalSeed.ContractDocumentType}&documentId={contractId}");
        Assert.NotNull(docSessions);
        Assert.Equal(2, docSessions.History.Count);
        Assert.Equal(resent1.Session.Id, docSessions.CurrentSession?.Id);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
        Assert.Equal(ContractStatus.Approved, contract.Status);
        Assert.True(await db.Set<OutboxEvent>().AnyAsync(e =>
            e.RelatedEntityId == resent1.Session.Id && e.EventType == EsignOutboxEventTypes.CreateTransaction));
    }

    [Fact]
    public async Task Failed_or_expired_session_can_be_resent_and_signed_session_cannot_be_cancelled_or_resent()
    {
        await using var factory = CreateAppFactory();
        using var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var webhookClient = factory.CreateClient();

        // 1. Phiên đang Signing nhận callback Expired -> Failed, Hợp đồng giữ Approved, Người phụ trách gửi lại được
        var (_, contractId, expiredSessionId, _) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            EsignSessionStatuses.Signing,
            round1Status: EsignSignRoundStatuses.InProgress,
            round2Status: EsignSignRoundStatuses.Pending);

        var expiredPayload = new MockEsignWebhookPayload(
            EventId: $"evt-exp-{Guid.NewGuid():N}",
            ExternalTransactionId: $"MOCK-ESIGN-TX-{expiredSessionId:N}",
            SessionId: expiredSessionId,
            PdfHash: await GetSessionHashAsync(factory, expiredSessionId),
            RoundOrder: 1,
            SignerEmail: IdentitySeed.Users.DucHung.Email,
            Outcome: EsignCallback.Expired,
            FailureReason: "Phiên ký đã hết hạn.",
            OccurredAtUtc: DateTimeOffset.UtcNow);
        await SendWebhookAsync(webhookClient, expiredPayload);

        var resendFromExpired = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{expiredSessionId}/resend",
            new ResendSigningSessionRequest(Note: "Gửi lại do hết hạn."));
        Assert.Equal(HttpStatusCode.Created, resendFromExpired.StatusCode);

        // 2. Phiên đã Signed -> Không cho hủy hoặc gửi lại (409 Conflict)
        var (_, _, signedSessionId, _) = await SeedApprovedContractWithSigningSessionAsync(
            factory,
            EsignSessionStatuses.Signed,
            round1Status: EsignSignRoundStatuses.Signed,
            round2Status: EsignSignRoundStatuses.Signed);

        var cancelSigned = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{signedSessionId}/cancel",
            new CancelSigningSessionRequest("Muốn hủy phiên đã ký xong."));
        Assert.Equal(HttpStatusCode.Conflict, cancelSigned.StatusCode);

        var resendSigned = await ownerClient.PostAsJsonAsync(
            $"/api/v1/signing-sessions/{signedSessionId}/resend",
            new ResendSigningSessionRequest());
        Assert.Equal(HttpStatusCode.Conflict, resendSigned.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId);
        Assert.Equal(ContractStatus.Approved, contract.Status);
    }

    [Fact]
    public async Task Pending_list_only_returns_sessions_waiting_for_the_current_director()
    {
        await using var factory = CreateAppFactory();
        using var director = factory.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        using var owner = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        var (_, contractId, contractSessionId, _) = await SeedApprovedContractWithSigningSessionAsync(factory,
            EsignSessionStatuses.Signing, EsignSignRoundStatuses.InProgress, EsignSignRoundStatuses.Pending);
        var (_, paymentSessionId) = await SeedApprovedPaymentSheetWithSigningSessionAsync(factory);
        // Không được liệt kê: Giám đốc đã ký, đang chờ gửi, đã hủy, hoặc Hợp đồng không còn Đã duyệt.
        await SeedApprovedContractWithSigningSessionAsync(factory,
            EsignSessionStatuses.Signing, EsignSignRoundStatuses.Signed, EsignSignRoundStatuses.InProgress);
        await SeedApprovedContractWithSigningSessionAsync(factory,
            EsignSessionStatuses.PendingSend, EsignSignRoundStatuses.InProgress, EsignSignRoundStatuses.Pending);
        await SeedApprovedContractWithSigningSessionAsync(factory,
            EsignSessionStatuses.Cancelled, EsignSignRoundStatuses.InProgress, EsignSignRoundStatuses.Pending);
        var (_, cancelledContractId, _, _) = await SeedApprovedContractWithSigningSessionAsync(factory,
            EsignSessionStatuses.Signing, EsignSignRoundStatuses.InProgress, EsignSignRoundStatuses.Pending);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>()
                .Where(c => c.Id == cancelledContractId)
                .ExecuteUpdateAsync(update => update.SetProperty(c => c.Status, ContractStatus.Cancelled));
        }

        var pending = await director.GetFromJsonAsync<List<PendingSigningSessionDto>>("/api/v1/signing-sessions/pending");

        Assert.Equal(new[] { contractSessionId, paymentSessionId }.Order(), pending!.Select(item => item.Id).Order());
        var contract = pending!.Single(item => item.Id == contractSessionId);
        Assert.Equal((contractId, 1, 2), (contract.DocumentId, contract.RoundOrder, contract.RoundCount));
        Assert.Empty((await owner.GetFromJsonAsync<List<PendingSigningSessionDto>>("/api/v1/signing-sessions/pending"))!);
    }

    private async Task<(Guid CustomerId, Guid ContractId, Guid SessionId, string PdfHash)> SeedApprovedContractWithSigningSessionAsync(
        WebApplicationFactory<Program> factory,
        string sessionStatus,
        string round1Status,
        string round2Status)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();

        var stored = await SaveSamplePdfAsync(storage);

        var customerId = Guid.NewGuid();
        var taxDigits = Random.Shared.Next(1000000000, 1999999999).ToString();
        db.Set<Customer>().Add(new Customer
        {
            Id = customerId,
            Code = $"KH-2026-{Random.Shared.Next(1000, 9999)}",
            Name = "Công ty TNHH Tân Cảng Test",
            TaxCode = taxDigits,
            Address = "123 Lê Lợi, TP.HCM",
            Representative = "Trần Minh Khôi",
            ContactPerson = "Trần Minh Khôi",
            Phone = "0901234567",
            Email = "tancang@demo.vn",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        });

        var contractId = Guid.NewGuid();
        db.Set<Contract>().Add(new Contract
        {
            Id = contractId,
            Code = $"HD-2026-{Random.Shared.Next(1000, 9999)}",
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Name = "Hợp đồng kiểm thử ký điện tử",
            Status = ContractStatus.Approved,
            ContentVersion = 1,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        });

        var sessionId = Guid.NewGuid();
        var rounds = new List<EsignSignRoundItem>
        {
            new(1, EsignSignerParties.Director, IdentitySeed.Users.DucHung.FullName, IdentitySeed.Users.DucHung.Email,
                IdentitySeed.Users.DucHung.Id, round1Status, round1Status == EsignSignRoundStatuses.Signed ? DateTimeOffset.UtcNow.AddMinutes(-5) : null),
            new(2, EsignSignerParties.Customer, "Trần Minh Khôi", "tancang@demo.vn", null, round2Status,
                round2Status == EsignSignRoundStatuses.Signed ? DateTimeOffset.UtcNow.AddMinutes(-1) : null),
        };

        db.Set<EsignSession>().Add(new EsignSession
        {
            Id = sessionId,
            DocumentType = ApprovalSeed.ContractDocumentType,
            DocumentId = contractId,
            PdfFilePath = stored.StoragePath,
            PdfHash = stored.ChecksumSha256,
            ExternalTransactionId = sessionStatus == EsignSessionStatuses.PendingSend ? null : $"MOCK-ESIGN-TX-{sessionId:N}",
            IdempotencyKey = $"seed-key-{sessionId:N}",
            Status = sessionStatus,
            SignRounds = JsonSerializer.Serialize(rounds, JsonOptions),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
        });

        await db.SaveChangesAsync();
        return (customerId, contractId, sessionId, stored.ChecksumSha256);
    }

    private async Task<(Guid PaymentSheetId, Guid SessionId)> SeedApprovedPaymentSheetWithSigningSessionAsync(
        WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();

        var stored = await SaveSamplePdfAsync(storage);

        var customerId = Guid.NewGuid();
        db.Set<Customer>().Add(new Customer
        {
            Id = customerId,
            Code = $"KH-2026-{Random.Shared.Next(1000, 9999)}",
            Name = "Công ty CP Hải An Test",
            TaxCode = Random.Shared.Next(1000000000, 1999999999).ToString(),
            Address = "456 Điện Biên Phủ, Hải Phòng",
            Representative = "Lê Hoàng Nam",
            ContactPerson = "Lê Hoàng Nam",
            Phone = "0902345678",
            Email = "haian@demo.vn",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        });

        var contractId = Guid.NewGuid();
        db.Set<Contract>().Add(new Contract
        {
            Id = contractId,
            Code = $"HD-2026-{Random.Shared.Next(1000, 9999)}",
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Name = "Hợp đồng cho bảng thanh toán",
            Status = ContractStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        });

        var periodId = Guid.NewGuid();
        db.Set<ProductionPeriod>().Add(new ProductionPeriod
        {
            Id = periodId,
            ContractId = contractId,
            PeriodName = "Tháng 11/2026",
            PeriodStart = DateTimeOffset.UtcNow.AddDays(-30),
            PeriodEnd = DateTimeOffset.UtcNow,
            ReconciliationStatus = "Agreed",
            IsLocked = true,
            LockedBy = IdentitySeed.Users.MinhHoang.Id,
            LockedAt = DateTimeOffset.UtcNow,
        });

        var sheetId = Guid.NewGuid();
        db.Set<PaymentSheet>().Add(new PaymentSheet
        {
            Id = sheetId,
            Code = $"TT-2026-{Random.Shared.Next(1000, 9999)}",
            CustomerId = customerId,
            ContractId = contractId,
            PeriodId = periodId,
            DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
            Status = PaymentSheetSigningDocumentHandler.ApprovedStatus,
            CreatedBy = IdentitySeed.Users.ThuHuong.Id,
        });

        var sessionId = Guid.NewGuid();
        var rounds = new List<EsignSignRoundItem>
        {
            new(1, EsignSignerParties.Director, IdentitySeed.Users.DucHung.FullName, IdentitySeed.Users.DucHung.Email,
                IdentitySeed.Users.DucHung.Id, EsignSignRoundStatuses.InProgress, null),
            new(2, EsignSignerParties.Customer, "Lê Hoàng Nam", "nam@haian.vn", null, EsignSignRoundStatuses.Pending, null),
        };

        db.Set<EsignSession>().Add(new EsignSession
        {
            Id = sessionId,
            DocumentType = PaymentSheetSigningDocumentHandler.DocumentTypeCode,
            DocumentId = sheetId,
            PdfFilePath = stored.StoragePath,
            PdfHash = stored.ChecksumSha256,
            ExternalTransactionId = $"MOCK-ESIGN-TX-{sessionId:N}",
            IdempotencyKey = $"seed-sheet-key-{sessionId:N}",
            Status = EsignSessionStatuses.Signing,
            SignRounds = JsonSerializer.Serialize(rounds, JsonOptions),
            CreatedBy = IdentitySeed.Users.ThuHuong.Id,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
        });

        await db.SaveChangesAsync();
        return (sheetId, sessionId);
    }

    private static async Task<StoredFile> SaveSamplePdfAsync(IAttachmentStorage storage)
    {
        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj <<>> endobj\ntrailer <<>>\n%%EOF\n");
        await using var ms = new MemoryStream(pdfBytes);
        IFormFile file = new FormFile(ms, 0, pdfBytes.Length, "file", "signing-document.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf",
        };
        return await storage.SaveAsync(Guid.NewGuid(), file, CancellationToken.None);
    }

    private static async Task<Guid> SeedAdditionalDirectorAsync(WebApplicationFactory<Program> factory, string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid();
        db.Set<User>().Add(new User
        {
            Id = id,
            FullName = "Phó Giám đốc Kiểm thử",
            Email = email,
            Username = $"dir_{id.ToString("N")[..8]}",
            PasswordHash = IdentitySeed.DefaultPasswordHash,
            Status = "Active",
            DepartmentId = IdentitySeed.Departments.BanGiamDoc.Id,
            RoleId = IdentitySeed.Roles.GiamDoc.Id,
        });
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<string> GetSessionHashAsync(WebApplicationFactory<Program> factory, Guid sessionId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<EsignSession>().AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => s.PdfHash)
            .SingleAsync();
    }

    private static async Task DeliverSignedCallbackAsync(
        WebApplicationFactory<Program> factory,
        HttpClient webhookClient,
        Guid sessionId,
        int roundOrder,
        string signerEmail)
    {
        var hash = await GetSessionHashAsync(factory, sessionId);
        var payload = new MockEsignWebhookPayload(
            EventId: $"evt-{Guid.NewGuid():N}",
            ExternalTransactionId: $"MOCK-ESIGN-TX-{sessionId:N}",
            SessionId: sessionId,
            PdfHash: hash,
            RoundOrder: roundOrder,
            SignerEmail: signerEmail,
            Outcome: EsignSignRoundStatuses.Signed,
            FailureReason: null,
            OccurredAtUtc: DateTimeOffset.UtcNow);
        await SendWebhookAsync(webhookClient, payload);
    }

    private static async Task SendWebhookAsync(HttpClient webhookClient, MockEsignWebhookPayload payload)
    {
        var raw = JsonSerializer.Serialize(payload, JsonOptions);
        var sig = EsignWebhookSignature.ComputeSignature(raw, TestWebhookSigningKey);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/esign/webhook/callback")
        {
            Content = new StringContent(raw, Encoding.UTF8, "application/json"),
        };
        req.Headers.Add("X-Esign-Signature", sig);
        using var resp = await webhookClient.SendAsync(req);
        resp.EnsureSuccessStatusCode();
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
