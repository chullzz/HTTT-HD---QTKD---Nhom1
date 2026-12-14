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
/// Kiểm thử tích hợp Cổng khách hàng: Danh sách hồ sơ chờ xử lý, Xem chi tiết & tệp đính kèm,
/// Xác nhận hồ sơ và Phản hồi / đề nghị chỉnh sửa cho Hợp đồng và Phụ lục
/// (TASK-69, PB-53, PB-54, PB-55, UC-52, UC-53, UC-54).
/// </summary>
[Collection(ApiCollection.Name)]
public class CustomerPortalDocumentsTests(ApiFactory api)
{
    private const string Password = "KhachHang@123";
    private static long _taxCodeSequence = (DateTimeOffset.UtcNow.Ticks + 700_000) % 1_000_000_000;

    private sealed record RegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);
    private sealed record ErrorResponse(int Status, string Title, string Detail, string Code, Dictionary<string, string[]>? Errors);

    [Fact]
    public async Task Anonymous_internal_and_logged_out_tokens_receive_401_on_pending_and_feedback_endpoints()
    {
        var sampleId = Guid.NewGuid();
        var endpoints = new[]
        {
            "/api/v1/customer-portal/pending-documents",
            $"/api/v1/customer-portal/pending-documents/Contract/{sampleId}",
            "/api/v1/customer-portal/feedbacks"
        };

        var anonymousClient = api.CreateClient();
        var salesClient = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        var (email, _) = await CreateActiveAccountAsync();
        var login = await LoginPortalAsync(email);
        var revokedClient = PortalClient(login.AccessToken);
        var logout = await api.CreateClient().PostAsJsonAsync(
            "/api/v1/customer-portal/auth/logout",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        foreach (var endpoint in endpoints)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymousClient.GetAsync(endpoint)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await salesClient.GetAsync(endpoint)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await revokedClient.GetAsync(endpoint)).StatusCode);
        }
    }

    [Fact]
    public async Task Unlinked_account_receives_403_not_linked_while_linked_without_pending_receives_empty_list()
    {
        var (unlinkedEmail, _) = await CreateActiveAccountAsync();
        var unlinkedLogin = await LoginPortalAsync(unlinkedEmail);
        var unlinkedPortal = PortalClient(unlinkedLogin.AccessToken);

        var unlinkedRes = await unlinkedPortal.GetAsync("/api/v1/customer-portal/pending-documents");
        Assert.Equal(HttpStatusCode.Forbidden, unlinkedRes.StatusCode);
        var unlinkedError = await unlinkedRes.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_portal.not_linked", unlinkedError?.Code);

        var taxCode = NextTaxCode();
        _ = SeedCustomer(taxCode);
        var (linkedEmail, _) = await CreateActiveAccountAsync(taxCode);
        var linkedLogin = await LoginPortalAsync(linkedEmail);
        var linkedPortal = PortalClient(linkedLogin.AccessToken);

        var emptyRes = await linkedPortal.GetAsync("/api/v1/customer-portal/pending-documents");
        Assert.Equal(HttpStatusCode.OK, emptyRes.StatusCode);
        var emptyList = await emptyRes.Content.ReadFromJsonAsync<PortalPendingDocumentListDto>();
        Assert.NotNull(emptyList);
        Assert.Empty(emptyList!.Items);
        Assert.Equal(0, emptyList.TotalCount);
    }

    [Fact]
    public async Task Pending_list_isolates_customer_filters_status_and_returns_metadata_and_actions()
    {
        var taxA = NextTaxCode();
        var taxB = NextTaxCode();
        var customerA = SeedCustomer(taxA);
        var customerB = SeedCustomer(taxB);

        var (emailA, accountIdA) = await CreateActiveAccountAsync(taxA);
        var loginA = await LoginPortalAsync(emailA);
        var portalA = PortalClient(loginA.AccessToken);

        var dueSoon = DateTimeOffset.UtcNow.AddDays(2);
        var dueLater = DateTimeOffset.UtcNow.AddDays(5);

        // Hợp đồng của A đang chờ xác nhận -> phải xuất hiện
        var pendingContract = SeedContract(
            customerA.Id,
            ContractStatus.Approved,
            confirmationStatus: CustomerConfirmationStatus.PendingConfirmation,
            confirmationDueAt: dueLater);

        // Phụ lục của A đang chờ xác nhận, hạn sớm hơn -> phải xuất hiện đầu tiên
        var pendingAddendum = SeedContract(
            customerA.Id,
            ContractStatus.Active,
            isAddendum: true,
            parentContractId: pendingContract.Id,
            confirmationStatus: CustomerConfirmationStatus.PendingConfirmation,
            confirmationDueAt: dueSoon);

        // Hợp đồng của A vừa duyệt nội bộ (chưa gửi xác nhận, CustomerConfirmationStatus = None) -> không xuất hiện ở danh sách chờ
        var newlyApprovedContract = SeedContract(
            customerA.Id,
            ContractStatus.Approved,
            confirmationStatus: CustomerConfirmationStatus.None);

        // Hợp đồng của A đã ký điện tử hoàn tất (Signed) -> không xuất hiện ở danh sách chờ
        var signedContract = SeedContract(customerA.Id, ContractStatus.Active, confirmationStatus: CustomerConfirmationStatus.Confirmed);
        SeedSignedSession(signedContract.Id, PortalDocumentTypes.Contract);

        // Hợp đồng của A ở trạng thái nội bộ hoặc đã xác nhận/phản hồi -> không được xuất hiện ở danh sách chờ
        _ = SeedContract(customerA.Id, ContractStatus.Draft, confirmationStatus: CustomerConfirmationStatus.PendingConfirmation);
        _ = SeedContract(customerA.Id, ContractStatus.PendingApproval, confirmationStatus: CustomerConfirmationStatus.None);
        _ = SeedContract(customerA.Id, ContractStatus.Approved, confirmationStatus: CustomerConfirmationStatus.Confirmed);
        _ = SeedContract(customerA.Id, ContractStatus.Approved, confirmationStatus: CustomerConfirmationStatus.FeedbackSubmitted);

        // Hợp đồng của B đang chờ xác nhận -> không được xuất hiện cho A
        _ = SeedContract(customerB.Id, ContractStatus.Approved, confirmationStatus: CustomerConfirmationStatus.PendingConfirmation);

        // Hợp đồng của A đang ở lượt Khách hàng ký điện tử -> xuất hiện với hành động Sign & Feedback
        var signingContract = SeedContract(customerA.Id, ContractStatus.Approved, confirmationStatus: CustomerConfirmationStatus.Confirmed);
        SeedCustomerSignSession(signingContract.Id, PortalDocumentTypes.Contract, accountIdA, emailA);

        var res = await portalA.GetAsync("/api/v1/customer-portal/pending-documents");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var list = await res.Content.ReadFromJsonAsync<PortalPendingDocumentListDto>();
        Assert.NotNull(list);
        Assert.Equal(3, list!.TotalCount);

        // Hạn sớm hơn (pendingAddendum) đứng trước pendingContract; các hồ sơ không có dueDate đứng sau.
        Assert.Equal(pendingAddendum.Id, list.Items[0].DocumentId);
        Assert.Equal(PortalDocumentTypes.Addendum, list.Items[0].DocumentType);
        Assert.Equal(pendingContract.Code, list.Items[0].ParentContractCode);
        Assert.Contains(PortalPendingActions.Confirm, list.Items[0].AllowedActions);
        Assert.Contains(PortalPendingActions.Feedback, list.Items[0].AllowedActions);

        Assert.Equal(pendingContract.Id, list.Items[1].DocumentId);
        Assert.Equal(PortalDocumentTypes.Contract, list.Items[1].DocumentType);

        Assert.DoesNotContain(list.Items, i => i.DocumentId == newlyApprovedContract.Id);
        Assert.Contains(list.Items, i => i.DocumentId == signingContract.Id
            && i.AllowedActions.Contains(PortalPendingActions.Sign)
            && i.AllowedActions.Contains(PortalPendingActions.Feedback)
            && !i.AllowedActions.Contains(PortalPendingActions.Confirm));
        Assert.DoesNotContain(list.Items, i => i.DocumentId == signedContract.Id);

        // Mục "Hợp đồng của Khách hàng" (ADR 0013 / UC-55) hiển thị Hợp đồng Approved / Active / Expired không phụ thuộc EsignSession Signed
        var contractsRes = await portalA.GetAsync("/api/v1/customer-portal/contracts");
        Assert.Equal(HttpStatusCode.OK, contractsRes.StatusCode);
        var customerContracts = await contractsRes.Content.ReadFromJsonAsync<List<JsonElement>>();
        Assert.NotNull(customerContracts);
        var returnedCodes = customerContracts!.Select(c => c.GetProperty("code").GetString()).ToHashSet();
        Assert.Contains(signedContract.Code, returnedCodes);
        Assert.Contains(newlyApprovedContract.Code, returnedCodes);
        Assert.Contains(pendingContract.Code, returnedCodes);

        // Lọc theo loại hồ sơ = Addendum
        var addendumOnlyRes = await portalA.GetAsync("/api/v1/customer-portal/pending-documents?documentType=Addendum");
        var addendumOnly = await addendumOnlyRes.Content.ReadFromJsonAsync<PortalPendingDocumentListDto>();
        Assert.Single(addendumOnly!.Items);
        Assert.Equal(pendingAddendum.Id, addendumOnly.Items[0].DocumentId);
    }

    [Fact]
    public async Task Pending_detail_and_attachments_hide_internal_files_and_reject_non_pending_or_foreign_documents()
    {
        var taxA = NextTaxCode();
        var taxB = NextTaxCode();
        var customerA = SeedCustomer(taxA);
        var customerB = SeedCustomer(taxB);

        var (emailA, _) = await CreateActiveAccountAsync(taxA);
        var portalA = PortalClient((await LoginPortalAsync(emailA)).AccessToken);

        var customerAttachment = await SavePhysicalAttachmentAsync("hop-dong-chinh-thuc.pdf", "Noi dung hop dong khach hang", AttachmentVisibilities.Customer);
        var internalAttachment = await SavePhysicalAttachmentAsync("phieu-tham-dinh-noi-bo.pdf", "Tai lieu noi bo", AttachmentVisibilities.Internal);

        var contractA = SeedContract(
            customerA.Id,
            ContractStatus.Approved,
            confirmationStatus: CustomerConfirmationStatus.PendingConfirmation,
            attachments: [customerAttachment, internalAttachment]);

        var nonPendingA = SeedContract(customerA.Id, ContractStatus.Approved, confirmationStatus: CustomerConfirmationStatus.Confirmed);
        var contractB = SeedContract(customerB.Id, ContractStatus.Approved, confirmationStatus: CustomerConfirmationStatus.PendingConfirmation);

        // Mở chi tiết hợp đồng A -> chỉ trả tệp Customer, ẩn tệp Internal
        var detailRes = await portalA.GetAsync($"/api/v1/customer-portal/pending-documents/Contract/{contractA.Id}");
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detail = await detailRes.Content.ReadFromJsonAsync<PortalPendingDocumentDetailDto>();
        Assert.NotNull(detail);
        Assert.Equal(contractA.Code, detail!.DocumentCode);
        Assert.Single(detail.Attachments);
        Assert.Equal(customerAttachment.Id, detail.Attachments[0].Id);

        // Tải tệp Customer -> 200 OK
        var dlCustomer = await portalA.GetAsync($"/api/v1/customer-portal/pending-documents/Contract/{contractA.Id}/attachments/{customerAttachment.Id}");
        Assert.Equal(HttpStatusCode.OK, dlCustomer.StatusCode);
        Assert.Equal("Noi dung hop dong khach hang", await dlCustomer.Content.ReadAsStringAsync());

        // Tải tệp Internal -> 404 Not Found
        var dlInternal = await portalA.GetAsync($"/api/v1/customer-portal/pending-documents/Contract/{contractA.Id}/attachments/{internalAttachment.Id}");
        Assert.Equal(HttpStatusCode.NotFound, dlInternal.StatusCode);

        // Hồ sơ không còn chờ xử lý -> 409 Conflict
        var nonPendingRes = await portalA.GetAsync($"/api/v1/customer-portal/pending-documents/Contract/{nonPendingA.Id}");
        Assert.Equal(HttpStatusCode.Conflict, nonPendingRes.StatusCode);

        // Hồ sơ của khách hàng khác -> 404 Not Found
        var foreignRes = await portalA.GetAsync($"/api/v1/customer-portal/pending-documents/Contract/{contractB.Id}");
        Assert.Equal(HttpStatusCode.NotFound, foreignRes.StatusCode);
    }

    [Fact]
    public async Task Confirm_document_records_actor_timestamp_version_audit_notification_and_supports_idempotency()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var (email, accountId) = await CreateActiveAccountAsync(taxCode);
        var portal = PortalClient((await LoginPortalAsync(email)).AccessToken);

        var contract = SeedContract(
            customer.Id,
            ContractStatus.Approved,
            confirmationStatus: CustomerConfirmationStatus.PendingConfirmation,
            createdBy: IdentitySeed.Users.MinhAnh.Id);

        // Lệch phiên bản -> 409 Conflict
        using (var wrongVersionReq = CreateConfirmRequest(contract.Id, "Contract", Guid.NewGuid().ToString(), expectedVersion: 99, contentVersion: contract.ContentVersion))
        {
            var wrongRes = await portal.SendAsync(wrongVersionReq);
            Assert.Equal(HttpStatusCode.Conflict, wrongRes.StatusCode);
        }

        // Xác nhận hợp lệ kèm Idempotency-Key
        var idempotencyKey = Guid.NewGuid().ToString();
        ConfirmDocumentResponse? firstResponse;
        using (var req1 = CreateConfirmRequest(contract.Id, "Contract", idempotencyKey, contract.Version, contract.ContentVersion, "Đã rà soát đầy đủ"))
        {
            var res1 = await portal.SendAsync(req1);
            Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
            firstResponse = await res1.Content.ReadFromJsonAsync<ConfirmDocumentResponse>();
            Assert.NotNull(firstResponse);
            Assert.Equal(accountId, firstResponse!.ConfirmedBy);
            Assert.Equal(contract.ContentVersion, firstResponse.ConfirmedVersion);
            Assert.Equal("Confirmed", firstResponse.Result);
        }

        // Replay cùng Idempotency-Key & cùng payload -> 200 OK trả lại đúng kết quả cũ, không ghi trùng
        using (var reqReplay = CreateConfirmRequest(contract.Id, "Contract", idempotencyKey, contract.Version, contract.ContentVersion, "Đã rà soát đầy đủ"))
        {
            var resReplay = await portal.SendAsync(reqReplay);
            Assert.Equal(HttpStatusCode.OK, resReplay.StatusCode);
            var replayed = await resReplay.Content.ReadFromJsonAsync<ConfirmDocumentResponse>();
            Assert.Equal(firstResponse!.ConfirmedAt, replayed!.ConfirmedAt);
        }

        // Dùng lại Idempotency-Key với payload khác -> 409 Conflict
        using (var reqConflict = CreateConfirmRequest(contract.Id, "Contract", idempotencyKey, contract.Version, contract.ContentVersion, "Ghi chú khác"))
        {
            var resConflict = await portal.SendAsync(reqConflict);
            Assert.Equal(HttpStatusCode.Conflict, resConflict.StatusCode);
        }

        // Xác nhận lần nữa với key mới khi đã Confirmed -> 409 Conflict
        using (var reqAgain = CreateConfirmRequest(contract.Id, "Contract", Guid.NewGuid().ToString(), contract.Version + 1, contract.ContentVersion))
        {
            var resAgain = await portal.SendAsync(reqAgain);
            Assert.Equal(HttpStatusCode.Conflict, resAgain.StatusCode);
        }

        // Kiểm tra CSDL: giữ nguyên ContractStatus & ContentVersion, tăng Version, lưu ConfirmedBy/At/Version, audit log & notification
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var updated = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal(ContractStatus.Approved, updated.Status);
        Assert.Equal(contract.ContentVersion, updated.ContentVersion);
        Assert.Equal(contract.Version + 1, updated.Version);
        Assert.Equal(CustomerConfirmationStatus.Confirmed, updated.CustomerConfirmationStatus);
        Assert.Equal(accountId, updated.ConfirmedBy);
        Assert.NotNull(updated.ConfirmedAt);
        Assert.Equal(contract.ContentVersion, updated.ConfirmedVersion);

        var auditLogs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == contract.Id && l.Action == "ConfirmDocument")
            .ToListAsync();
        Assert.Single(auditLogs);
        Assert.Equal(accountId, auditLogs[0].CustomerAccountId);

        var notifications = await db.Set<Notification>().AsNoTracking()
            .Where(n => n.RelatedEntityId == contract.Id && n.NotificationType == "DocumentConfirmed")
            .ToListAsync();
        Assert.Single(notifications);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, notifications[0].RecipientUserId);

        var notifAuditLogs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityType == nameof(Notification) && l.EntityId == notifications[0].Id)
            .ToListAsync();
        Assert.Empty(notifAuditLogs);

        var outboxEvents = await db.Set<OutboxEvent>().AsNoTracking()
            .Where(e => e.RelatedEntityId == contract.Id && e.EventType == "DocumentConfirmed")
            .ToListAsync();
        Assert.Single(outboxEvents);
    }

    [Fact]
    public async Task Feedback_validates_inputs_saves_request_and_attachment_preserves_approved_contract_and_blocks_confirm()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var (email, accountId) = await CreateActiveAccountAsync(taxCode);
        var portal = PortalClient((await LoginPortalAsync(email)).AccessToken);

        var contract = SeedContract(
            customer.Id,
            ContractStatus.Active,
            confirmationStatus: CustomerConfirmationStatus.PendingConfirmation,
            createdBy: IdentitySeed.Users.MinhAnh.Id);

        // Thiếu nội dung bắt buộc -> 400 Bad Request
        using (var invalidReq = CreateFeedbackRequest(
            contract.Id,
            "Contract",
            Guid.NewGuid().ToString(),
            feedbackType: PortalFeedbackTypes.InfoCorrection,
            content: "",
            expectedVersion: contract.Version,
            contentVersion: contract.ContentVersion))
        {
            var invalidRes = await portal.SendAsync(invalidReq);
            Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);
        }

        // Loại phản hồi ngoài danh mục cho phép -> 400 Bad Request
        using (var invalidTypeReq = CreateFeedbackRequest(
            contract.Id,
            "Contract",
            Guid.NewGuid().ToString(),
            feedbackType: "InvalidCategory",
            content: "Nội dung hợp lệ nhưng loại phản hồi không hợp lệ",
            expectedVersion: contract.Version,
            contentVersion: contract.ContentVersion))
        {
            var invalidTypeRes = await portal.SendAsync(invalidTypeReq);
            Assert.Equal(HttpStatusCode.BadRequest, invalidTypeRes.StatusCode);
        }

        // Tệp đính kèm sai định dạng (.exe) -> 400 Bad Request
        using (var badFileReq = CreateFeedbackRequest(
            contract.Id,
            "Contract",
            Guid.NewGuid().ToString(),
            feedbackType: PortalFeedbackTypes.AttachmentIssue,
            content: "Đề nghị kiểm tra tệp",
            expectedVersion: contract.Version,
            contentVersion: contract.ContentVersion,
            files: [("virus.exe", "application/octet-stream", "bad")]))
        {
            var badFileRes = await portal.SendAsync(badFileReq);
            Assert.Equal(HttpStatusCode.BadRequest, badFileRes.StatusCode);
        }

        // Gửi phản hồi hợp lệ kèm tệp minh chứng .pdf
        var feedbackKey = Guid.NewGuid().ToString();
        SubmitFeedbackResponse? createdFeedback;
        using (var validReq = CreateFeedbackRequest(
            contract.Id,
            "Contract",
            feedbackKey,
            feedbackType: PortalFeedbackTypes.TermsClarification,
            content: "Đề nghị làm rõ điều khoản thanh toán tại mục 4.2",
            expectedVersion: contract.Version,
            contentVersion: contract.ContentVersion,
            targetSection: "Điều 4.2",
            files: [("minh-chung.pdf", "application/pdf", "Noi dung minh chung PDF")]))
        {
            var validRes = await portal.SendAsync(validReq);
            Assert.Equal(HttpStatusCode.Created, validRes.StatusCode);
            createdFeedback = await validRes.Content.ReadFromJsonAsync<SubmitFeedbackResponse>();
            Assert.NotNull(createdFeedback);
            Assert.StartsWith($"YC-{DateTimeOffset.UtcNow.Year}-", createdFeedback!.RequestCode);
            Assert.Equal("Submitted", createdFeedback.Status);
            Assert.Single(createdFeedback.Attachments);
        }

        // Replay cùng Idempotency-Key -> trả lại đúng RequestCode, không tạo bản ghi trùng
        using (var replayReq = CreateFeedbackRequest(
            contract.Id,
            "Contract",
            feedbackKey,
            feedbackType: PortalFeedbackTypes.TermsClarification,
            content: "Đề nghị làm rõ điều khoản thanh toán tại mục 4.2",
            expectedVersion: contract.Version,
            contentVersion: contract.ContentVersion,
            targetSection: "Điều 4.2",
            files: [("minh-chung.pdf", "application/pdf", "Noi dung minh chung PDF")]))
        {
            var replayRes = await portal.SendAsync(replayReq);
            Assert.Equal(HttpStatusCode.Created, replayRes.StatusCode);
            var replayed = await replayRes.Content.ReadFromJsonAsync<SubmitFeedbackResponse>();
            Assert.Equal(createdFeedback!.RequestCode, replayed!.RequestCode);
        }

        // Sau khi gửi phản hồi, hồ sơ không còn xác nhận được (409 Conflict)
        using (var confirmAfterFeedback = CreateConfirmRequest(
            contract.Id, "Contract", Guid.NewGuid().ToString(), contract.Version + 1, contract.ContentVersion))
        {
            var confirmRes = await portal.SendAsync(confirmAfterFeedback);
            Assert.Equal(HttpStatusCode.Conflict, confirmRes.StatusCode);
        }

        // Khách hàng vẫn tra cứu được lịch sử phản hồi và tải tệp minh chứng sau khi hồ sơ rời danh sách chờ
        var historyRes = await portal.GetAsync("/api/v1/customer-portal/feedbacks");
        Assert.Equal(HttpStatusCode.OK, historyRes.StatusCode);
        var history = await historyRes.Content.ReadFromJsonAsync<PortalFeedbackListDto>();
        Assert.NotNull(history);
        Assert.Contains(history!.Items, item => item.RequestCode == createdFeedback!.RequestCode && item.DocumentCode == contract.Code);

        var attachmentId = createdFeedback!.Attachments[0].Id;
        var dlFeedbackFile = await portal.GetAsync($"/api/v1/customer-portal/feedbacks/{createdFeedback.Id}/attachments/{attachmentId}");
        Assert.Equal(HttpStatusCode.OK, dlFeedbackFile.StatusCode);
        Assert.Equal("Noi dung minh chung PDF", await dlFeedbackFile.Content.ReadAsStringAsync());

        // Kiểm tra bảo toàn bất biến hồ sơ đã duyệt/hiệu lực (PB-55): ContractStatus & ContentVersion giữ nguyên
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var updated = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal(ContractStatus.Active, updated.Status);
        Assert.Equal(contract.ContentVersion, updated.ContentVersion);
        Assert.Equal(contract.Name, updated.Name);
        Assert.Equal(CustomerConfirmationStatus.FeedbackSubmitted, updated.CustomerConfirmationStatus);

        var savedRequest = await db.Set<CustomerRequest>().AsNoTracking().SingleAsync(r => r.Id == createdFeedback.Id);
        Assert.Equal(CustomerPortalDocumentService.DocumentFeedbackRequestType, savedRequest.RequestType);
        Assert.Equal(accountId, savedRequest.CustomerAccountId);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, savedRequest.AssignedTo);

        var notifications = await db.Set<Notification>().AsNoTracking()
            .Where(n => n.RelatedEntityId == createdFeedback.Id && n.NotificationType == "DocumentFeedbackSubmitted")
            .ToListAsync();
        Assert.Single(notifications);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, notifications[0].RecipientUserId);
    }

    [Fact]
    public async Task Feedback_on_signing_contract_keeps_contract_completely_unchanged()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var (email, accountId) = await CreateActiveAccountAsync(taxCode);
        var portal = PortalClient((await LoginPortalAsync(email)).AccessToken);

        var contract = SeedContract(
            customer.Id,
            ContractStatus.Approved,
            confirmationStatus: CustomerConfirmationStatus.Confirmed,
            createdBy: IdentitySeed.Users.MinhAnh.Id);
        SeedCustomerSignSession(contract.Id, PortalDocumentTypes.Contract, accountId, email);

        using var req = CreateFeedbackRequest(
            contract.Id,
            "Contract",
            Guid.NewGuid().ToString(),
            feedbackType: PortalFeedbackTypes.Other,
            content: "Phát hiện lỗi đánh máy tên người đại diện trên bản ký",
            expectedVersion: contract.Version,
            contentVersion: contract.ContentVersion);

        var res = await portal.SendAsync(req);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var unchanged = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal(ContractStatus.Approved, unchanged.Status);
        Assert.Equal(CustomerConfirmationStatus.Confirmed, unchanged.CustomerConfirmationStatus);
        Assert.Equal(contract.Version, unchanged.Version);
        Assert.Equal(contract.ContentVersion, unchanged.ContentVersion);
    }

    [Fact]
    public async Task Sales_owner_can_send_approved_contract_for_customer_confirmation()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var (email, accountId) = await CreateActiveAccountAsync(taxCode);

        var contract = SeedContract(
            customer.Id,
            ContractStatus.Approved,
            confirmationStatus: CustomerConfirmationStatus.None,
            createdBy: IdentitySeed.Users.MinhAnh.Id);

        // Nhân viên khác không phải Người phụ trách -> 403 Forbidden
        var otherSalesClient = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        var forbiddenRes = await otherSalesClient.PostAsJsonAsync(
            $"/api/v1/contracts/{contract.Id}/send-confirmation",
            new SendContractConfirmationRequest(DateTimeOffset.UtcNow.AddDays(3)));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);

        // Đúng Người phụ trách -> 200 OK và hiện trên Cổng khách hàng
        var ownerClient = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var dueDate = DateTimeOffset.UtcNow.AddDays(3);
        var sendRes = await ownerClient.PostAsJsonAsync(
            $"/api/v1/contracts/{contract.Id}/send-confirmation",
            new SendContractConfirmationRequest(dueDate));
        Assert.Equal(HttpStatusCode.OK, sendRes.StatusCode);

        var portal = PortalClient((await LoginPortalAsync(email)).AccessToken);
        var listRes = await portal.GetAsync("/api/v1/customer-portal/pending-documents");
        var list = await listRes.Content.ReadFromJsonAsync<PortalPendingDocumentListDto>();
        Assert.NotNull(list);
        Assert.Contains(list!.Items, item => item.DocumentId == contract.Id);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customerNotif = await db.Set<Notification>().AsNoTracking()
            .SingleOrDefaultAsync(n => n.RecipientCustomerAccountId == accountId && n.RelatedEntityId == contract.Id);
        Assert.NotNull(customerNotif);

        // AuditLogInterceptor không tạo bản ghi nhiễu EntityType = "Notification"
        var notifAuditLogs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == customerNotif!.Id || (l.EntityType == nameof(Notification) && l.EntityId == customerNotif.Id))
            .ToListAsync();
        Assert.Empty(notifAuditLogs);
    }

    [Fact]
    public async Task Pending_list_does_not_match_customer_round_while_director_round_1_is_not_signed()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var (email, accountId) = await CreateActiveAccountAsync(taxCode);
        var portal = PortalClient((await LoginPortalAsync(email)).AccessToken);

        // Lượt 1 Ban Giám đốc đang InProgress, Lượt 2 Khách hàng Pending -> chưa tới lượt Khách hàng
        var directorInProgressContract = SeedContract(customer.Id, ContractStatus.Active, confirmationStatus: CustomerConfirmationStatus.None);
        SeedSignSessionWithRounds(directorInProgressContract.Id, PortalDocumentTypes.Contract, EsignSessionStatuses.Signing, new object[]
        {
            new { order = 1, party = EsignSignerParties.Director, signerEmail = IdentitySeed.Users.DucHung.Email, status = EsignSignRoundStatuses.InProgress },
            new { order = 2, party = EsignSignerParties.Customer, signerAccountId = accountId.ToString(), signerEmail = email, status = EsignSignRoundStatuses.Pending }
        });

        // Mảng đảo thứ tự JSON (order 2 đứng trước order 1) -> vẫn phải sắp theo order, chưa tới lượt Khách hàng
        var reversedOrderContract = SeedContract(customer.Id, ContractStatus.Active, confirmationStatus: CustomerConfirmationStatus.None);
        SeedSignSessionWithRounds(reversedOrderContract.Id, PortalDocumentTypes.Contract, EsignSessionStatuses.Signing, new object[]
        {
            new { order = 2, party = EsignSignerParties.Customer, signerAccountId = accountId.ToString(), signerEmail = email, status = EsignSignRoundStatuses.Pending },
            new { order = 1, party = EsignSignerParties.Director, signerEmail = IdentitySeed.Users.DucHung.Email, status = EsignSignRoundStatuses.InProgress }
        });

        // Lượt 1 Ban Giám đốc đang InProgress và email trùng với CustomerAccount.Email -> vẫn phải bị loại vì party = Director
        var directorSameEmailContract = SeedContract(customer.Id, ContractStatus.Active, confirmationStatus: CustomerConfirmationStatus.None);
        SeedSignSessionWithRounds(directorSameEmailContract.Id, PortalDocumentTypes.Contract, EsignSessionStatuses.Signing, new object[]
        {
            new { order = 1, party = EsignSignerParties.Director, signerEmail = email, status = EsignSignRoundStatuses.InProgress },
            new { order = 2, party = EsignSignerParties.Customer, signerAccountId = accountId.ToString(), signerEmail = email, status = EsignSignRoundStatuses.Pending }
        });

        // Lượt 1 Ban Giám đốc đã Signed, Lượt 2 Khách hàng InProgress -> đúng lượt Khách hàng
        var customerTurnExpiresAt = DateTimeOffset.UtcNow.AddDays(4);
        var customerTurnContract = SeedContract(customer.Id, ContractStatus.Active, confirmationStatus: CustomerConfirmationStatus.None);
        SeedSignSessionWithRounds(customerTurnContract.Id, PortalDocumentTypes.Contract, EsignSessionStatuses.Signing, new object[]
        {
            new { order = 1, party = EsignSignerParties.Director, signerEmail = IdentitySeed.Users.DucHung.Email, status = EsignSignRoundStatuses.Signed },
            new { order = 2, party = EsignSignerParties.Customer, signerAccountId = accountId.ToString(), signerEmail = email, status = EsignSignRoundStatuses.InProgress, expiresAt = customerTurnExpiresAt }
        });

        var res = await portal.GetAsync("/api/v1/customer-portal/pending-documents");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var list = await res.Content.ReadFromJsonAsync<PortalPendingDocumentListDto>();
        Assert.NotNull(list);

        var item = Assert.Single(list!.Items);
        Assert.Equal(customerTurnContract.Id, item.DocumentId);
        Assert.Equal("WaitingCustomerSign", item.Status);
        Assert.Equal(customerTurnExpiresAt, item.DueDate);
        Assert.Contains(PortalPendingActions.Sign, item.AllowedActions);
        Assert.Contains(PortalPendingActions.Feedback, item.AllowedActions);
        Assert.DoesNotContain(PortalPendingActions.Confirm, item.AllowedActions);
        Assert.DoesNotContain(list.Items, i => i.DocumentId == directorInProgressContract.Id);
        Assert.DoesNotContain(list.Items, i => i.DocumentId == reversedOrderContract.Id);
        Assert.DoesNotContain(list.Items, i => i.DocumentId == directorSameEmailContract.Id);
    }

    [Fact]
    public async Task Signing_contract_with_confirmation_none_rejects_confirm_and_preserves_immutability_on_feedback()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var (email, accountId) = await CreateActiveAccountAsync(taxCode);
        var portal = PortalClient((await LoginPortalAsync(email)).AccessToken);

        var signExpiresAt = DateTimeOffset.UtcNow.AddDays(3);
        var contract = SeedContract(
            customer.Id,
            ContractStatus.Active,
            confirmationStatus: CustomerConfirmationStatus.None,
            createdBy: IdentitySeed.Users.MinhAnh.Id);
        SeedSignSessionWithRounds(contract.Id, PortalDocumentTypes.Contract, EsignSessionStatuses.Signing, new object[]
        {
            new { order = 1, party = EsignSignerParties.Director, signerEmail = IdentitySeed.Users.DucHung.Email, status = EsignSignRoundStatuses.Signed },
            new { order = 2, party = EsignSignerParties.Customer, signerAccountId = accountId.ToString(), signerEmail = email, status = EsignSignRoundStatuses.InProgress, expiresAt = signExpiresAt }
        });

        // Chi tiết hiển thị đúng WaitingCustomerSign, dueDate = signExpiresAt, không có hành động Confirm
        var detailRes = await portal.GetAsync($"/api/v1/customer-portal/pending-documents/Contract/{contract.Id}");
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detail = await detailRes.Content.ReadFromJsonAsync<PortalPendingDocumentDetailDto>();
        Assert.NotNull(detail);
        Assert.Equal("WaitingCustomerSign", detail!.Status);
        Assert.Equal(signExpiresAt, detail.DueDate);
        Assert.Contains(PortalPendingActions.Sign, detail.AllowedActions);
        Assert.Contains(PortalPendingActions.Feedback, detail.AllowedActions);
        Assert.DoesNotContain(PortalPendingActions.Confirm, detail.AllowedActions);

        // Gọi Confirm trực tiếp khi CustomerConfirmationStatus = None -> 409 Conflict
        using (var confirmReq = CreateConfirmRequest(contract.Id, "Contract", Guid.NewGuid().ToString(), contract.Version, contract.ContentVersion))
        {
            var confirmRes = await portal.SendAsync(confirmReq);
            Assert.Equal(HttpStatusCode.Conflict, confirmRes.StatusCode);
        }

        // Gửi Feedback khi đang chờ ký -> 201 Created và giữ nguyên hoàn toàn Hợp đồng (PB-55)
        using (var feedbackReq = CreateFeedbackRequest(
            contract.Id,
            "Contract",
            Guid.NewGuid().ToString(),
            feedbackType: PortalFeedbackTypes.InfoCorrection,
            content: "Kiểm tra lại chức danh người ký trên bản điện tử",
            expectedVersion: contract.Version,
            contentVersion: contract.ContentVersion))
        {
            var feedbackRes = await portal.SendAsync(feedbackReq);
            Assert.Equal(HttpStatusCode.Created, feedbackRes.StatusCode);
        }

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var unchanged = await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal(ContractStatus.Active, unchanged.Status);
        Assert.Equal(CustomerConfirmationStatus.None, unchanged.CustomerConfirmationStatus);
        Assert.Equal(contract.Version, unchanged.Version);
        Assert.Equal(contract.ContentVersion, unchanged.ContentVersion);

        // AuditLogInterceptor không tạo bản ghi nhiễu cho Notification
        var feedbackNotifIds = await db.Set<Notification>().AsNoTracking()
            .Where(n => n.NotificationType == "DocumentFeedbackSubmitted" && n.RecipientUserId == IdentitySeed.Users.MinhAnh.Id)
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => n.Id)
            .Take(5)
            .ToListAsync();
        var noisyLogs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityType == nameof(Notification) && feedbackNotifIds.Contains(l.EntityId))
            .ToListAsync();
        Assert.Empty(noisyLogs);
    }

    private static HttpRequestMessage CreateConfirmRequest(
        Guid documentId,
        string documentType,
        string idempotencyKey,
        int expectedVersion,
        int contentVersion,
        string? note = null)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/pending-documents/{documentType}/{documentId}/confirm")
        {
            Content = JsonContent.Create(new ConfirmPortalDocumentRequest(expectedVersion, contentVersion, note))
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return request;
    }

    private static HttpRequestMessage CreateFeedbackRequest(
        Guid documentId,
        string documentType,
        string idempotencyKey,
        string feedbackType,
        string content,
        int expectedVersion,
        int contentVersion,
        string? targetSection = null,
        IReadOnlyList<(string FileName, string ContentType, string Body)>? files = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(feedbackType), "feedbackType" },
            { new StringContent(content), "content" },
            { new StringContent(expectedVersion.ToString()), "expectedVersion" },
            { new StringContent(contentVersion.ToString()), "contentVersion" }
        };

        if (!string.IsNullOrWhiteSpace(targetSection))
        {
            form.Add(new StringContent(targetSection), "targetSection");
        }

        if (files is not null)
        {
            foreach (var (fileName, contentType, body) in files)
            {
                var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(body));
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                form.Add(fileContent, "files", fileName);
            }
        }

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/pending-documents/{documentType}/{documentId}/feedback")
        {
            Content = form
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return request;
    }

    private static string NextTaxCode()
    {
        var value = Interlocked.Increment(ref _taxCodeSequence);
        return $"0{(value % 900_000_000L) + 100_000_000L:D9}";
    }

    private static string UniqueEmail() => $"portal-doc-{Guid.NewGuid():N}@customer.example.com";

    private static string TokenFrom(string? activationUrl)
    {
        Assert.False(string.IsNullOrWhiteSpace(activationUrl));
        const string marker = "token=";
        var index = activationUrl!.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(index >= 0, $"Đường dẫn kích hoạt thiếu tham số token: {activationUrl}");
        return Uri.UnescapeDataString(activationUrl[(index + marker.Length)..]);
    }

    private async Task<(string Email, Guid AccountId)> CreateActiveAccountAsync(string? taxCode = null)
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        var registerRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: email,
                Password: Password,
                ConfirmPassword: Password,
                CompanyName: "Công ty TNHH Khách Hàng Hồ Sơ",
                TaxCode: taxCode ?? NextTaxCode(),
                Phone: "0901234567",
                ContactName: "Nguyễn Văn Khách"));
        registerRes.EnsureSuccessStatusCode();
        var registered = await registerRes.Content.ReadFromJsonAsync<RegisterResponse>();

        var activateRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(TokenFrom(registered!.ActivationUrl)));
        activateRes.EnsureSuccessStatusCode();
        return (email, registered.Id);
    }

    private async Task<CustomerLoginResponse> LoginPortalAsync(string email)
    {
        var res = await api.CreateClient().PostAsJsonAsync(
            "/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(email, Password));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<CustomerLoginResponse>())!;
    }

    private HttpClient PortalClient(string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private Customer SeedCustomer(string taxCode)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = "Khách hàng " + taxCode,
            TaxCode = taxCode,
            Address = "TP. Hồ Chí Minh",
            Representative = "Nguyễn Văn Đại Diện",
            ContactPerson = "Nguyễn Văn Liên Hệ",
            Phone = "0901234567"
        };
        db.Add(customer);
        db.SaveChanges();
        return customer;
    }

    private async Task<StoredAttachment> SavePhysicalAttachmentAsync(string fileName, string content, string visibility)
    {
        using var scope = api.Services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
        var bytes = Encoding.UTF8.GetBytes(content);
        await using var stream = new MemoryStream(bytes);
        IFormFile formFile = new FormFile(stream, 0, bytes.Length, "files", fileName)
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
        CustomerConfirmationStatus confirmationStatus = CustomerConfirmationStatus.None,
        DateTimeOffset? confirmationDueAt = null,
        Guid? createdBy = null,
        IReadOnlyList<StoredAttachment>? attachments = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = isAddendum
                ? $"HD-{Guid.NewGuid():N}"[..10].ToUpperInvariant() + "-PL01"
                : $"HD-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            IsAddendum = isAddendum,
            ParentContractId = parentContractId,
            Name = (isAddendum ? "Phụ lục dịch vụ " : "Hợp đồng dịch vụ ") + Guid.NewGuid().ToString("N")[..4],
            EffectiveDate = now.AddDays(-1),
            ExpiryDate = now.AddMonths(12),
            ContractValue = 500_000_000m,
            Currency = "VND",
            PaymentTerms = "Thanh toán trong vòng 15 ngày kể từ ngày xuất bảng thanh toán.",
            ServiceTerms = "Cung cấp dịch vụ bốc xếp và vận chuyển container.",
            Status = status,
            CustomerConfirmationStatus = confirmationStatus,
            ConfirmationSentAt = confirmationStatus == CustomerConfirmationStatus.PendingConfirmation ? now : null,
            ConfirmationDueAt = confirmationDueAt,
            Attachments = attachments is not null ? StoredAttachments.ToJson(attachments) : "[]",
            CreatedBy = createdBy ?? IdentitySeed.Users.MinhAnh.Id,
            CreatedAt = now
        };
        db.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private void SeedCustomerSignSession(Guid documentId, string documentType, Guid customerAccountId, string customerEmail) =>
        SeedSignSessionWithRounds(documentId, documentType, "InProgress", new object[]
        {
            new
            {
                round = 1,
                status = "Pending",
                signerAccountId = customerAccountId.ToString(),
                signerEmail = customerEmail
            }
        });

    private void SeedSignSessionWithRounds(Guid documentId, string documentType, string sessionStatus, object[] rounds)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var session = new EsignSession
        {
            Id = Guid.NewGuid(),
            DocumentType = documentType,
            DocumentId = documentId,
            PdfFilePath = "2026-12/sample-esign.pdf",
            PdfHash = new string('a', 64),
            IdempotencyKey = Guid.NewGuid().ToString(),
            Status = sessionStatus,
            SignRounds = JsonSerializer.Serialize(rounds),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id
        };
        db.Add(session);
        db.SaveChanges();
    }

    private void SeedSignedSession(Guid documentId, string documentType)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var session = new EsignSession
        {
            Id = Guid.NewGuid(),
            DocumentType = documentType,
            DocumentId = documentId,
            PdfFilePath = "2026-12/sample-signed.pdf",
            PdfHash = new string('b', 64),
            IdempotencyKey = Guid.NewGuid().ToString(),
            Status = "Signed",
            SignRounds = "[]",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id
        };
        db.Add(session);
        db.SaveChanges();
    }
}
