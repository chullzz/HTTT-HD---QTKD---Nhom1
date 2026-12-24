using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Identity;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Billing;

/// <summary>TASK-91 (PB-43, UC-41, APR-01..APR-05): gửi duyệt và phê duyệt Bảng thanh toán qua module Phê duyệt dùng chung.</summary>
[Collection(ApiCollection.Name)]
public sealed class PaymentSheetApprovalTests(RealContractApiFactory api)
{
    private static readonly Guid Accountant = IdentitySeed.Users.ThuHuong.Id;
    private static readonly Guid Director = IdentitySeed.Users.DucHung.Id;

    [Fact]
    public async Task Submit_starts_one_approval_round_with_snapshotted_approvers_and_moves_sheet_to_pending()
    {
        var sheet = await SeedAsync("CustomerAgreed");

        using var response = await SubmitAsync(sheet.Id, Accountant);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detail = (await response.Content.ReadFromJsonAsync<PaymentSheetDetail>())!;
        var instance = await SingleInstanceAsync(sheet.Id);
        Assert.Equal("PendingApproval", detail.Status);
        Assert.Equal(sheet.Version + 1, detail.Version);
        Assert.Equal(instance.Id, detail.ApprovalInstanceId);
        Assert.Equal(ApprovalInstanceStatus.Running, instance.Status);
        var approvers = Assert.Single(instance.Steps).Approvers.Select(a => a.UserId).ToList();
        Assert.Contains(Director, approvers);
        Assert.DoesNotContain(Accountant, approvers);
        Assert.True(await api.QueryAsync(db => db.Set<SystemAuditLog>().AnyAsync(l =>
            l.EntityId == sheet.Id && l.Action == "SubmitPaymentSheet"
            && l.StatusBefore == "CustomerAgreed" && l.StatusAfter == "PendingApproval")));
    }

    [Fact]
    public async Task Failed_submit_leaves_no_approval_round_and_keeps_sheet_status()
    {
        var sheet = await SeedAsync("CustomerAgreed");
        await PaymentSheetScenario.SetWorkflowActiveAsync(api, false);
        try
        {
            using var response = await SubmitAsync(sheet.Id, Accountant);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        finally
        {
            await PaymentSheetScenario.SetWorkflowActiveAsync(api, true);
        }

        Assert.Equal("CustomerAgreed", await StatusAsync(sheet.Id));
        Assert.False(await api.QueryAsync(db => db.Set<ApprovalInstance>().AnyAsync(i => i.DocumentId == sheet.Id)));
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("CustomerDisputed")]
    [InlineData("RevisionRequested")]
    [InlineData("Approved")]
    public async Task Submit_is_blocked_unless_customer_agreed(string status)
    {
        var sheet = await SeedAsync(status);
        using var response = await SubmitAsync(sheet.Id, Accountant);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(status, await StatusAsync(sheet.Id));
    }

    [Fact]
    public async Task Only_the_responsible_accountant_can_submit()
    {
        var sheet = await SeedAsync("CustomerAgreed");
        foreach (var other in new[] { IdentitySeed.Users.BaoNgoc.Id, Director, IdentitySeed.Users.MinhAnh.Id })
        {
            using var response = await SubmitAsync(sheet.Id, other);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using var missing = await SubmitAsync(Guid.NewGuid(), Accountant);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Concurrent_submits_create_only_one_approval_round()
    {
        var sheet = await SeedAsync("CustomerAgreed");

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SubmitAsync(sheet.Id, Accountant)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        await SingleInstanceAsync(sheet.Id);
    }

    [Fact]
    public async Task Approve_moves_sheet_to_approved_and_a_finished_step_cannot_be_decided_again()
    {
        var (sheet, instanceId) = await SeedPendingAsync();

        using var approved = await DecideAsync(instanceId, Director, "Approve", null);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal("Approved", await StatusAsync(sheet.Id));
        Assert.True(await api.QueryAsync(db => db.Set<SystemAuditLog>().AnyAsync(l =>
            l.UserId == Director && l.Action == "Approve" && (l.EntityId == sheet.Id || l.EntityId == instanceId))));

        using var again = await DecideAsync(instanceId, Director, "Reject", "Đổi ý");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("Approved", await StatusAsync(sheet.Id));
    }

    [Theory]
    [InlineData("Approve", "PaymentSheetApproved", "đã được phê duyệt")]
    [InlineData("RequestRevision", "PaymentSheetRevisionRequested", "được yêu cầu sửa")]
    [InlineData("Reject", "PaymentSheetRejected", "đã bị từ chối")]
    public async Task Decision_notifies_the_responsible_accountant_once(string decision, string type, string outcome)
    {
        var (sheet, instanceId) = await SeedPendingAsync();

        using var response = await DecideAsync(instanceId, Director, decision, "Lý do kiểm thử");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var notification = await api.QueryAsync(db => db.Set<Notification>().AsNoTracking().SingleAsync(n => n.RelatedEntityId == sheet.Id));
        Assert.Equal((Accountant, type), (notification.RecipientUserId, notification.NotificationType));
        Assert.Contains($"{sheet.Code} {outcome}", notification.Title);
    }

    [Fact]
    public async Task Concurrent_decisions_accept_exactly_one()
    {
        var (sheet, instanceId) = await SeedPendingAsync();

        var responses = await Task.WhenAll(
            DecideAsync(instanceId, Director, "Approve", null),
            DecideAsync(instanceId, Director, "Reject", "Sai đơn giá"));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains(await StatusAsync(sheet.Id), new[] { "Approved", "Rejected" });
    }

    [Fact]
    public async Task Only_the_assigned_approver_can_decide()
    {
        var (sheet, instanceId) = await SeedPendingAsync();
        foreach (var other in new[] { Accountant, IdentitySeed.Users.QuocMinh.Id })
        {
            using var response = await DecideAsync(instanceId, other, "Approve", null);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal("PendingApproval", await StatusAsync(sheet.Id));
    }

    [Theory]
    [InlineData("Reject")]
    [InlineData("RequestRevision")]
    public async Task Reject_and_revision_require_a_reason_of_at_most_1000_characters(string decision)
    {
        var (sheet, instanceId) = await SeedPendingAsync();
        foreach (var reason in new[] { null, "   ", new string('a', 1001) })
        {
            using var response = await DecideAsync(instanceId, Director, decision, reason);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal("PendingApproval", await StatusAsync(sheet.Id));
    }

    [Fact]
    public async Task Revision_request_returns_sheet_to_accountant_with_the_reason()
    {
        var (sheet, instanceId) = await SeedPendingAsync();

        using var response = await DecideAsync(instanceId, Director, "RequestRevision", "Kiểm tra lại số lượng");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("RevisionRequested", await StatusAsync(sheet.Id));
        using var client = api.CreateClientAs(Accountant);
        var detail = (await client.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{instanceId}"))!;
        Assert.Equal("Kiểm tra lại số lượng", Assert.Single(detail.CurrentRound.Steps).Reason);
    }

    [Fact]
    public async Task Rejected_sheet_is_final_and_cannot_be_submitted_again()
    {
        var (sheet, instanceId) = await SeedPendingAsync();

        using var response = await DecideAsync(instanceId, Director, "Reject", "Không đúng hợp đồng");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Rejected", await StatusAsync(sheet.Id));

        using var resubmit = await SubmitAsync(sheet.Id, Accountant);
        Assert.Equal(HttpStatusCode.Conflict, resubmit.StatusCode);

        // Loại hồ sơ cấu hình Terminate: kể cả trạng thái bị đưa về đủ điều kiện, engine vẫn chặn (ADR 0016).
        await api.QueryAsync(db => db.Set<PaymentSheet>().Where(s => s.Id == sheet.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, "CustomerAgreed")));
        using var forced = await SubmitAsync(sheet.Id, Accountant);
        Assert.Equal(HttpStatusCode.Conflict, forced.StatusCode);
    }

    [Fact]
    public async Task Approving_an_adjustment_leaves_the_original_unchanged_and_shows_a_comparison()
    {
        var original = await SeedAsync("Published");
        var adjustment = await PaymentSheetScenario.SeedSheetAsync(api, "CustomerAgreed", adjustmentOf: original);
        using var submitted = await SubmitAsync(adjustment.Id, Accountant);
        var instanceId = (await SingleInstanceAsync(adjustment.Id)).Id;

        using var client = api.CreateClientAs(Director);
        var detail = (await client.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{instanceId}"))!;
        Assert.NotNull(detail.Comparison);
        Assert.Contains(original.Code, detail.Comparison.OriginalTitle);
        Assert.Contains(detail.Comparison.Rows, r => r.Label == "Tổng cộng" && !r.IsChanged);
        Assert.Contains(detail.Comparison.Rows, r => r.OriginalValue == "—" && r.IsChanged);

        using var approved = await DecideAsync(instanceId, Director, "Approve", null);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal("Approved", await StatusAsync(adjustment.Id));
        var after = await api.QueryAsync(db => db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == original.Id));
        Assert.Equal(("Published", original.Version, original.GrandTotal), (after.Status, after.Version, after.GrandTotal));
    }

    [Fact]
    public async Task Director_sees_the_sheet_in_the_inbox_with_lines_taxes_totals_and_reconciliation_history()
    {
        var (sheet, instanceId) = await SeedPendingAsync();
        using var client = api.CreateClientAs(Director);

        var pending = (await client.GetFromJsonAsync<List<PendingApprovalItem>>("/api/v1/approvals/pending"))!;
        var item = Assert.Single(pending, i => i.InstanceId == instanceId);
        Assert.Equal((sheet.Code, "Bảng thanh toán"), (item.DocumentCode, item.DocumentTypeName));

        var detail = (await client.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{instanceId}"))!;
        Assert.True(detail.IsActionable);
        Assert.Null(detail.Comparison);
        var fields = detail.Fields.ToDictionary(f => f.Label, f => f.Value);
        Assert.Equal("20.000.000", fields["Tổng tiền trước thuế"]);
        Assert.Equal("1.700.000", fields["Tiền thuế"]);
        Assert.Equal("21.700.000", fields["Tổng cộng"]);
        Assert.Equal("Khách hàng đồng ý", fields["Đối soát Bảng thanh toán"]);

        Assert.Equal(2, detail.Tables!.Count);
        var lines = detail.Tables[0];
        Assert.Equal(2, lines.Rows.Count);
        Assert.All(lines.Rows, row => Assert.Equal(lines.Columns.Count, row.Count));
        Assert.Equal(["15", "1.000.000", "15.000.000", "8%", "1.200.000"], lines.Rows[0].Skip(3));
        Assert.Equal(["20", "250.000", "5.000.000", "10%", "500.000"], lines.Rows[1].Skip(3));
        var history = Assert.Single(detail.Tables[1].Rows);
        Assert.Equal(["01/12/2026 09:00", "—", "Khách hàng đồng ý", "Khách đồng ý qua email"], history);

        // Người không có quyền xem Bảng thanh toán và không tham gia duyệt thì không mở được.
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var forbidden = await sales.GetAsync($"/api/v1/approvals/{instanceId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private Task<PaymentSheet> SeedAsync(string status) => PaymentSheetScenario.SeedSheetAsync(api, status);

    private async Task<(PaymentSheet Sheet, Guid InstanceId)> SeedPendingAsync()
    {
        var sheet = await SeedAsync("CustomerAgreed");
        using var response = await SubmitAsync(sheet.Id, Accountant);
        response.EnsureSuccessStatusCode();
        return (sheet, (await SingleInstanceAsync(sheet.Id)).Id);
    }

    private async Task<HttpResponseMessage> SubmitAsync(Guid sheetId, Guid userId)
    {
        using var client = api.CreateClientAs(userId);
        return await client.PostAsync($"/api/v1/payment-sheets/{sheetId}/submit", null);
    }

    private async Task<HttpResponseMessage> DecideAsync(Guid instanceId, Guid userId, string decision, string? reason)
    {
        using var client = api.CreateClientAs(userId);
        return await client.PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new ApprovalDecisionRequest(decision, reason));
    }

    private Task<string> StatusAsync(Guid sheetId) =>
        api.QueryAsync(db => db.Set<PaymentSheet>().Where(s => s.Id == sheetId).Select(s => s.Status).SingleAsync());

    private Task<ApprovalInstance> SingleInstanceAsync(Guid sheetId) =>
        api.QueryAsync(db => db.Set<ApprovalInstance>().AsNoTracking()
            .Include(i => i.Steps).ThenInclude(s => s.Approvers)
            .SingleAsync(i => i.DocumentId == sheetId));
}
