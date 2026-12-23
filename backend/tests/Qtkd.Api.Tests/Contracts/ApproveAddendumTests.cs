using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Contracts;

/// <summary>
/// Test cho TASK-61 (PB-30, UC-28): Ban Giám đốc phê duyệt Phụ lục hợp đồng qua module Phê duyệt dùng chung
/// (phiên bản quy trình và duyệt đồng thời TASK-56, phát OutboxEvent, áp thay đổi vào Hợp đồng gốc theo ADR 0014).
/// </summary>
[Collection(ApiCollection.Name)]
public class ApproveAddendumTests(RealContractApiFactory api) : IAsyncLifetime
{
    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-approve-addendum-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;

    private static readonly Guid QuocMinh = IdentitySeed.Users.QuocMinh.Id;

    private static readonly Guid DucHung = IdentitySeed.Users.DucHung.Id;

    private static int _taxCode = 890000000;

    private static Guid _customerId;

    private WebApplicationFactory<Program> Factory => LazyInitializer.EnsureInitialized(
        ref _factory,
        () => api.WithWebHostBuilder(builder => builder.UseSetting("Storage:RootPath", StorageRoot)));

    public async Task InitializeAsync()
    {
        if (_customerId == Guid.Empty)
        {
            _customerId = await CreateCustomerAsync();
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Director_approval_moves_addendum_to_approved_keeps_parent_unchanged_and_emits_outbox_event()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", "Pháp lý đạt yêu cầu.")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, DucHung, "Approve", "Đồng ý phương án gia hạn.")).StatusCode);

        var approved = await LoadAsync(addendum.Id);
        Assert.Equal(ContractStatus.Approved, approved.Status);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);

        var instance = await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking()
            .SingleAsync(i => i.Id == instanceId));
        Assert.Equal(ApprovalInstanceStatus.Approved, instance.Status);
        Assert.Equal(1, instance.WorkflowVersionNumber);

        var directorAudit = await WithDbAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == addendum.Id && l.Action == "Approve" && l.UserId == DucHung));
        Assert.Equal("Approved", directorAudit.StatusAfter);
        Assert.Equal("Đồng ý phương án gia hạn.", directorAudit.Note);

        var outboxEvents = await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking()
            .Where(e => e.RelatedEntityId == addendum.Id)
            .ToListAsync());
        var approvedEvent = Assert.Single(outboxEvents);
        Assert.Equal("AddendumApproved", approvedEvent.EventType);
        Assert.Equal(OutboxEventStatuses.Pending, approvedEvent.Status);
        using var payload = JsonDocument.Parse(approvedEvent.Payload);
        Assert.Equal(addendum.Id, payload.RootElement.GetProperty("addendumId").GetGuid());
        Assert.Equal(parent.Id, payload.RootElement.GetProperty("parentContractId").GetGuid());
        Assert.Equal(instanceId, payload.RootElement.GetProperty("approvalInstanceId").GetGuid());
        Assert.Equal(MinhAnh, payload.RootElement.GetProperty("recipientUserId").GetGuid());
        Assert.Equal("Đồng ý phương án gia hạn.", payload.RootElement.GetProperty("reason").GetString());
    }

    [Theory]
    [InlineData("UnitPrice")]
    [InlineData("AddService")]
    public async Task Director_approval_of_unit_price_or_add_service_addendum_emits_pricelist_reminder_outbox_event(string changeType)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id, changeTypes: [changeType]);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, DucHung, "Approve", null)).StatusCode);

        var outboxEvents = await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking()
            .Where(e => e.RelatedEntityId == addendum.Id)
            .OrderBy(e => e.EventType)
            .ToListAsync());
        Assert.Equal(["AddendumApproved", "AddendumPriceListUpdateRequired"], outboxEvents.Select(e => e.EventType));
        Assert.All(outboxEvents, e => Assert.Equal(OutboxEventStatuses.Pending, e.Status));

        var reminderEvent = outboxEvents.Single(e => e.EventType == "AddendumPriceListUpdateRequired");
        using var payload = JsonDocument.Parse(reminderEvent.Payload);
        Assert.Equal(addendum.Id, payload.RootElement.GetProperty("addendumId").GetGuid());
        Assert.Equal(parent.Id, payload.RootElement.GetProperty("parentContractId").GetGuid());
        Assert.Equal(instanceId, payload.RootElement.GetProperty("approvalInstanceId").GetGuid());
        Assert.Equal(MinhAnh, payload.RootElement.GetProperty("recipientUserId").GetGuid());
        Assert.Equal([changeType], payload.RootElement.GetProperty("changeTypes").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task Director_revision_and_rejection_emit_corresponding_outbox_events()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var revisionAddendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(revisionAddendum.Id)).StatusCode);
        var revInstanceId = await RunningInstanceIdAsync(revisionAddendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(revInstanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(revInstanceId, DucHung, "RequestRevision", "Cần bổ sung phụ lục đơn giá.")).StatusCode);

        var revisionEvent = await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking()
            .SingleAsync(e => e.RelatedEntityId == revisionAddendum.Id));
        Assert.Equal("AddendumRevisionRequested", revisionEvent.EventType);
        Assert.Equal(OutboxEventStatuses.Pending, revisionEvent.Status);
        using (var revPayload = JsonDocument.Parse(revisionEvent.Payload))
        {
            Assert.Equal(revInstanceId, revPayload.RootElement.GetProperty("approvalInstanceId").GetGuid());
            Assert.Equal("Cần bổ sung phụ lục đơn giá.", revPayload.RootElement.GetProperty("reason").GetString());
        }

        var rejectedAddendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(rejectedAddendum.Id)).StatusCode);
        var rejInstanceId = await RunningInstanceIdAsync(rejectedAddendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(rejInstanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(rejInstanceId, DucHung, "Reject", "Chưa đạt biên lợi nhuận tối thiểu.")).StatusCode);

        var rejectEvent = await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking()
            .SingleAsync(e => e.RelatedEntityId == rejectedAddendum.Id));
        Assert.Equal("AddendumRejected", rejectEvent.EventType);
        Assert.Equal(OutboxEventStatuses.Pending, rejectEvent.Status);
        using (var rejPayload = JsonDocument.Parse(rejectEvent.Payload))
        {
            Assert.Equal(rejInstanceId, rejPayload.RootElement.GetProperty("approvalInstanceId").GetGuid());
            Assert.Equal("Chưa đạt biên lợi nhuận tối thiểu.", rejPayload.RootElement.GetProperty("reason").GetString());
        }
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);
    }

    [Fact]
    public async Task Director_approve_without_note_stores_null_and_note_over_1000_chars_returns_bad_request()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await DecideAsync(instanceId, DucHung, "Approve", new string('a', 1001))).StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, DucHung, "Approve", "   ")).StatusCode);
        var directorAudit = await WithDbAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == addendum.Id && l.Action == "Approve" && l.UserId == DucHung));
        Assert.Null(directorAudit.Note);
    }

    [Fact]
    public async Task Audit_log_metadata_includes_addendum_entity_type_and_actions()
    {
        var metadata = await Client(IdentitySeed.Users.Admin.Id).GetFromJsonAsync<AuditLogMetadata>("/api/v1/audit-logs/metadata");
        Assert.NotNull(metadata);
        Assert.Contains("Addendum", metadata.EntityTypes);
        Assert.Contains("CreateAddendum", metadata.Actions);
        Assert.Contains("UpdateAddendum", metadata.Actions);
        Assert.Contains("CancelAddendum", metadata.Actions);
        Assert.Contains("ApplyAddendum", metadata.Actions);
    }

    [Theory]
    [InlineData(ContractStatus.Cancelled)]
    [InlineData(ContractStatus.Expired)]
    public async Task Director_cannot_approve_addendum_after_parent_was_cancelled_or_expired(ContractStatus parentStatus)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        await SetStatusAsync(parent.Id, parentStatus);

        var response = await DecideAsync(instanceId, DucHung, "Approve", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(ApprovalInstanceStatus.Running, (await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking().SingleAsync(i => i.Id == instanceId))).Status);
        Assert.False(await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking().AnyAsync(e => e.RelatedEntityId == addendum.Id)));
    }

    [Fact]
    public async Task Director_cannot_approve_term_addendum_whose_end_date_is_no_longer_after_parent_expiry()
    {
        var parent = await SeedParentAsync(ContractStatus.Active, start: "2027-01-01", end: "2027-06-30");
        var addendum = await CreateAddendumAsync(
            parent.Id,
            changeTypes: [AddendumRules.TermChange],
            effectiveDate: "2027-04-01",
            newEndDate: "2027-09-30");
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        // Giả lập một phụ lục khác vừa gia hạn Hợp đồng gốc tới 2027-12-31 trước khi Ban Giám đốc duyệt phụ lục này.
        await WithDbAsync(db => db.Set<Contract>()
            .Where(c => c.Id == parent.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiryDate, DateTimeOffset.Parse("2027-12-31T00:00:00Z"))));

        var response = await DecideAsync(instanceId, DucHung, "Approve", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(ApprovalInstanceStatus.Running, (await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking().SingleAsync(i => i.Id == instanceId))).Status);
        Assert.False(await WithDbAsync(db => db.Set<OutboxEvent>().AsNoTracking().AnyAsync(e => e.RelatedEntityId == addendum.Id)));
    }

    [Fact]
    public async Task Director_sees_addendum_after_legal_approves_with_comparison_and_legal_comment()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", "Pháp lý hợp lệ, trình Ban Giám đốc.")).StatusCode);

        var pending = (await Client(DucHung).GetFromJsonAsync<List<PendingApprovalItem>>("/api/v1/approvals/pending"))!;
        var item = Assert.Single(pending, p => p.DocumentId == addendum.Id);
        Assert.Equal(2, item.StepOrderNo);
        Assert.Equal("Ban Giám đốc", item.StepName);

        var detail = (await Client(DucHung).GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{instanceId}"))!;
        Assert.True(detail.IsActionable);
        Assert.Equal(1, detail.CurrentRound.WorkflowVersionNumber);
        Assert.NotNull(detail.Comparison);
        Assert.Contains(detail.Comparison.Rows, r => r.Label == "Thời hạn" && r.IsChanged);
        Assert.Contains(detail.Comparison.Rows, r => r.Label == "Điều khoản thanh toán" && r.IsChanged);
        Assert.Single(detail.Attachments);

        var step1 = Assert.Single(detail.CurrentRound.Steps, s => s.OrderNo == 1);
        Assert.Equal("Completed", step1.Status);
        Assert.Equal("Approve", step1.Action);
        Assert.Equal("Pháp lý hợp lệ, trình Ban Giám đốc.", step1.Reason);
    }

    [Fact]
    public async Task Director_rejection_blocks_resubmit_and_keeps_parent_unchanged()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        var response = await DecideAsync(instanceId, DucHung, "Reject", "Chưa thống nhất điều khoản thanh toán.");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Equal(ContractStatus.Rejected, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync(addendum.Id)).StatusCode);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);

        var audit = await WithDbAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == addendum.Id && l.Action == "Reject" && l.UserId == DucHung));
        Assert.Equal("Chưa thống nhất điều khoản thanh toán.", audit.Note);
    }

    [Fact]
    public async Task Director_revision_request_returns_addendum_to_owner_and_resubmission_restarts_at_legal()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var firstInstanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(firstInstanceId, QuocMinh, "Approve", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(firstInstanceId, DucHung, "RequestRevision", "Điều chỉnh lại ngày hiệu lực.")).StatusCode);
        Assert.Equal(ContractStatus.RevisionRequested, (await LoadAsync(addendum.Id)).Status);

        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var secondInstance = await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking()
            .Include(i => i.Steps)
            .SingleAsync(i => i.DocumentId == addendum.Id && i.Status == ApprovalInstanceStatus.Running));
        Assert.NotEqual(firstInstanceId, secondInstance.Id);
        Assert.Equal(ApprovalStepStatus.InProgress, secondInstance.Steps.Single(s => s.OrderNo == 1).Status);
        Assert.Equal(ApprovalStepStatus.Pending, secondInstance.Steps.Single(s => s.OrderNo == 2).Status);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);
    }

    [Theory]
    [InlineData("RequestRevision", "")]
    [InlineData("RequestRevision", "   ")]
    [InlineData("Reject", null)]
    [InlineData("Reject", "   ")]
    public async Task Director_reject_or_revision_without_reason_returns_bad_request(string decision, string? reason)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        var response = await DecideAsync(instanceId, DucHung, decision, reason);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
    }

    [Fact]
    public async Task Director_reason_over_1000_characters_returns_bad_request()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        var response = await DecideAsync(instanceId, DucHung, "Reject", new string('a', 1001));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
    }

    [Fact]
    public async Task Non_director_or_submitter_cannot_act_at_director_step()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);

        // Chưa qua bước 1 Pháp chế: Giám đốc bị 403 Forbidden.
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(instanceId, DucHung, "Approve", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        // Đang ở bước 2 Ban Giám đốc: Người phụ trách bị 403; Pháp chế đã xử lý bước 1 bị 409.
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(instanceId, MinhAnh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
    }

    [Fact]
    public async Task Addendum_approval_uses_versioned_workflow_from_task_56_and_running_instance_keeps_submitted_version()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendumOnV1 = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendumOnV1.Id)).StatusCode);
        var v1InstanceId = await RunningInstanceIdAsync(addendumOnV1.Id);

        var v2Id = Guid.NewGuid();
        try
        {
            await WithDbAsync(async db =>
            {
                await db.Set<WorkflowDefinition>()
                    .Where(w => w.Id == ApprovalSeed.AddendumDefinitionId)
                    .ExecuteUpdateAsync(s => s.SetProperty(w => w.Status, WorkflowDefinitionStatus.Inactive));

                var v2 = new WorkflowDefinition
                {
                    Id = v2Id,
                    DocumentType = ApprovalSeed.AddendumDocumentType,
                    Name = "Quy trình Phụ lục v2 (1 bước BGĐ)",
                    VersionNumber = 2,
                    Status = WorkflowDefinitionStatus.Active,
                };
                v2.Steps.Add(new WorkflowStep
                {
                    Id = Guid.NewGuid(),
                    WorkflowDefinitionId = v2Id,
                    OrderNo = 1,
                    Name = "Ban Giám đốc",
                    ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code,
                });
                db.Add(v2);
                return await db.SaveChangesAsync();
            });

            var addendumOnV2 = await CreateAddendumAsync(parent.Id);
            Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendumOnV2.Id)).StatusCode);
            var v2InstanceId = await RunningInstanceIdAsync(addendumOnV2.Id);

            var v2Instance = await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking()
                .Include(i => i.Steps)
                .SingleAsync(i => i.Id == v2InstanceId));
            Assert.Equal(v2Id, v2Instance.WorkflowDefinitionId);
            Assert.Equal(2, v2Instance.WorkflowVersionNumber);
            Assert.Single(v2Instance.Steps);

            // Phụ lục B (v2) được Ban Giám đốc duyệt ngay trong 1 bước.
            Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(v2InstanceId, DucHung, "Approve", null)).StatusCode);
            Assert.Equal(ContractStatus.Approved, (await LoadAsync(addendumOnV2.Id)).Status);

            // Phụ lục A (v1 đang chạy) vẫn phải qua Pháp chế rồi mới tới Ban Giám đốc.
            Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(v1InstanceId, DucHung, "Approve", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(v1InstanceId, QuocMinh, "Approve", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(v1InstanceId, DucHung, "Approve", null)).StatusCode);
            Assert.Equal(ContractStatus.Approved, (await LoadAsync(addendumOnV1.Id)).Status);
            var completedV1 = await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking()
                .SingleAsync(i => i.Id == v1InstanceId));
            Assert.Equal(1, completedV1.WorkflowVersionNumber);
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                await db.Set<ApprovalInstance>().Where(i => i.WorkflowDefinitionId == v2Id).ExecuteDeleteAsync();
                await db.Set<WorkflowDefinition>().Where(w => w.Id == v2Id).ExecuteDeleteAsync();
                await db.Set<WorkflowDefinition>()
                    .Where(w => w.Id == ApprovalSeed.AddendumDefinitionId)
                    .ExecuteUpdateAsync(s => s.SetProperty(w => w.Status, WorkflowDefinitionStatus.Active));
                return true;
            });
        }
    }

    [Fact]
    public async Task Concurrent_director_approvals_allow_exactly_one_winner_and_second_gets_conflict()
    {
        var secondDirectorId = Guid.NewGuid();
        await WithDbAsync(async db =>
        {
            db.Set<User>().Add(new User
            {
                Id = secondDirectorId,
                FullName = "Phó Giám đốc Kiểm thử",
                Email = $"director-{secondDirectorId:N}@abc.local",
                Username = "director_" + secondDirectorId.ToString("N")[..8],
                DepartmentId = IdentitySeed.Departments.BanGiamDoc.Id,
                RoleId = IdentitySeed.Roles.GiamDoc.Id,
                Status = "Active",
            });
            return await db.SaveChangesAsync();
        });

        try
        {
            var parent = await SeedParentAsync(ContractStatus.Active);
            var addendum = await CreateAddendumAsync(parent.Id);
            Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
            var instanceId = await RunningInstanceIdAsync(addendum.Id);
            Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

            var versionBeforeDirector = (await LoadAsync(addendum.Id)).Version;
            var client1 = Client(DucHung);
            var client2 = Client(secondDirectorId);

            var responses = await Task.WhenAll(
                client1.PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new { decision = "Approve", reason = "Giám đốc 1 duyệt" }),
                client2.PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new { decision = "Approve", reason = "Giám đốc 2 duyệt" }));

            var statuses = responses.Select(r => r.StatusCode).Order().ToArray();
            Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], statuses);

            var approved = await LoadAsync(addendum.Id);
            Assert.Equal(ContractStatus.Approved, approved.Status);
            Assert.Equal(versionBeforeDirector + 1, approved.Version);
        }
        finally
        {
            // Gỡ khỏi vai trò Giám đốc để không ảnh hưởng danh sách Người duyệt của các test khác (giữ user để tôn trọng nhật ký bất biến).
            await WithDbAsync(db => db.Set<User>()
                .Where(u => u.Id == secondDirectorId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.RoleId, IdentitySeed.Roles.NhanVienKhaiThac.Id)
                    .SetProperty(u => u.Status, "Locked")));
        }
    }

    [Fact]
    public async Task Approved_addendum_applies_changes_to_parent_only_when_effective_date_arrives()
    {
        // Dùng năm 2019 (trước ngày hiện tại) để xác nhận kể cả khi EffectiveDate <= hôm nay, duyệt xong vẫn dừng ở Approved cho tới khi ContractLifecycle chạy.
        var parent = await SeedParentAsync(ContractStatus.Active, start: "2019-01-01", end: "2019-08-31");
        var addendum = await CreateAddendumAsync(
            parent.Id,
            effectiveDate: "2019-04-01",
            newEndDate: "2019-12-31",
            newPaymentTerms: "Thanh toán trong 45 ngày");

        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, DucHung, "Approve", null)).StatusCode);

        // Ngay sau khi Ban Giám đốc duyệt: Phụ lục ở trạng thái Đã duyệt, Hợp đồng gốc chưa thay đổi (ADR 0014).
        Assert.Equal(ContractStatus.Approved, (await LoadAsync(addendum.Id)).Status);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);

        // Khi tới ngày hiệu lực: tác vụ ngày chuyển Phụ lục sang Hiệu lực và áp Thời hạn + Điều khoản thanh toán vào Hợp đồng gốc.
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ContractLifecycle>()
                .RunAsync(DateTimeOffset.Parse("2019-04-01T00:00:00Z"), default);
        }

        Assert.Equal(ContractStatus.Active, (await LoadAsync(addendum.Id)).Status);
        var updatedParent = await LoadAsync(parent.Id);
        Assert.Equal(ContractStatus.Active, updatedParent.Status);
        Assert.Equal(DateTimeOffset.Parse("2019-12-31T00:00:00Z"), updatedParent.ExpiryDate);
        Assert.Equal("Thanh toán trong 45 ngày", updatedParent.PaymentTerms);
        Assert.Equal(parent.ContentVersion + 1, updatedParent.ContentVersion);
        Assert.Equal(parent.Version + 1, updatedParent.Version);

        var applyLog = await WithDbAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == parent.Id && l.Action == "ApplyAddendum"));
        Assert.Contains(addendum.Code, applyLog.Note);
    }

    [Fact]
    public async Task Director_approval_waits_for_parent_row_lock_and_conflicts_if_parent_is_cancelled_concurrently()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);

        using var scope = Factory.Services.CreateScope();
        var lockDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var tx = await lockDb.Database.BeginTransactionAsync();

        // Giữ khóa FOR UPDATE trên Hợp đồng gốc và chuyển sang Cancelled chưa commit.
        await lockDb.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM contracts WHERE id = {parent.Id} FOR UPDATE");
        await lockDb.Set<Contract>()
            .Where(c => c.Id == parent.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, ContractStatus.Cancelled));

        var approveTask = DecideAsync(instanceId, DucHung, "Approve", "Duyệt song song với hủy HĐ gốc");

        // Chờ ngắn để đảm bảo request duyệt đã chạm khóa FOR SHARE rồi mới commit hủy.
        await Task.Delay(250);
        Assert.False(approveTask.IsCompleted);

        await tx.CommitAsync();

        var response = await approveTask;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(ContractStatus.Cancelled, (await LoadAsync(parent.Id)).Status);
    }

    // ---- Helpers ----

    private Task<HttpResponseMessage> SubmitAsync(Guid id, Guid? user = null) =>
        Client(user ?? MinhAnh).PostAsync($"/api/v1/contracts/{id}/submit", content: null);

    private Task<HttpResponseMessage> DecideAsync(Guid instanceId, Guid userId, string decision, string? reason) =>
        Client(userId).PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new { decision, reason });

    private async Task<ContractDetail> CreateAddendumAsync(
        Guid parentId,
        string[]? changeTypes = null,
        string effectiveDate = "2027-03-01",
        string newEndDate = "2028-06-30",
        string newPaymentTerms = "Thanh toán trong 45 ngày")
    {
        changeTypes ??= ["Term", "PaymentTerms"];
        var form = new MultipartFormDataContent
        {
            { new StringContent("Gia hạn và đổi điều khoản thanh toán"), "content" },
            { new StringContent(effectiveDate), "effectiveDate" },
        };
        foreach (var type in changeTypes)
        {
            form.Add(new StringContent(type), "changeTypes");
        }

        if (changeTypes.Contains("Term"))
        {
            form.Add(new StringContent(newEndDate), "newEndDate");
        }

        if (changeTypes.Contains("PaymentTerms"))
        {
            form.Add(new StringContent(newPaymentTerms), "newPaymentTerms");
        }

        var bytes = new ByteArrayContent("addendum pdf content"u8.ToArray());
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(bytes, "files", "phu-luc-bgd.pdf");

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/contracts/{parentId}/addenda") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client(MinhAnh).SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
    }

    private async Task<Contract> SeedParentAsync(
        ContractStatus status,
        string start = "2027-01-01",
        string end = "2027-11-30",
        Guid? owner = null)
    {
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = "HD-T61-" + Guid.NewGuid().ToString("N")[..10],
            CustomerId = _customerId,
            Name = "Hợp đồng gốc duyệt phụ lục",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Status = status,
            EffectiveDate = DateTimeOffset.Parse(start + "T00:00:00Z"),
            ExpiryDate = DateTimeOffset.Parse(end + "T00:00:00Z"),
            ContractValue = 1_500_000_000m,
            PaymentTerms = "Thanh toán trong 30 ngày",
            ServiceTerms = "Dịch vụ vận chuyển container",
            CreatedBy = owner ?? MinhAnh,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        await WithDbAsync(async db =>
        {
            db.Add(contract);
            return await db.SaveChangesAsync();
        });
        return await LoadAsync(contract.Id);
    }

    private Task SetStatusAsync(Guid contractId, ContractStatus status) =>
        WithDbAsync(db => db.Set<Contract>().Where(c => c.Id == contractId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status)));

    private Task<Contract> LoadAsync(Guid contractId) =>
        WithDbAsync(db => db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId));

    private Task<Guid> RunningInstanceIdAsync(Guid addendumId) =>
        WithDbAsync(db => db.Set<ApprovalInstance>()
            .Where(i => i.DocumentType == ApprovalSeed.AddendumDocumentType && i.DocumentId == addendumId
                && i.Status == ApprovalInstanceStatus.Running)
            .Select(i => i.Id)
            .SingleAsync());

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonDocument>())!.RootElement;

    private HttpClient Client(Guid userId) => Factory.CreateClientAs(userId);

    private async Task<Guid> CreateCustomerAsync()
    {
        var taxCode = Interlocked.Increment(ref _taxCode).ToString("D10");
        var response = await Client(MinhAnh).PostAsJsonAsync("/api/v1/customers", new
        {
            Name = "Công ty TNHH Duyệt phụ lục " + taxCode,
            TaxCode = taxCode,
            Address = "45 Đường Cảng, Q.7, TP.HCM",
            Representative = "Trần Đại Diện",
            ContactPerson = "Lê Liên Hệ",
            Phone = "0901234567",
            Email = "contact@" + taxCode + ".local",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }
}
