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
/// Test cho TASK-58.1: Gửi duyệt Phụ lục hợp đồng qua module Phê duyệt dùng chung
/// (UC-03, UC-25 bước 7, PB-03, PB-27, CTR-02, CTR-07, ADR 0004, ADR 0005, ADR 0006, ADR 0014).
/// </summary>
[Collection(ApiCollection.Name)]
public class SubmitAddendumTests(RealContractApiFactory api) : IAsyncLifetime
{
    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-submit-addendum-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;

    private static readonly Guid VanBinh = IdentitySeed.Users.VanBinh.Id;

    private static readonly Guid QuocMinh = IdentitySeed.Users.QuocMinh.Id;

    private static readonly Guid DucHung = IdentitySeed.Users.DucHung.Id;

    private static int _taxCode = 880000000;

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

    // ---- Gửi thành công: Chờ duyệt, Lượt duyệt Phụ lục, Hợp đồng gốc giữ nguyên ----

    [Fact]
    public async Task Valid_draft_addendum_is_submitted_to_legal_and_parent_stays_unchanged()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);

        var response = await SubmitAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var submitted = (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
        Assert.Equal("PendingApproval", submitted.Status);
        Assert.Equal(addendum.Version + 1, submitted.Version);

        var instance = await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking()
            .Include(i => i.Steps).ThenInclude(s => s.Approvers)
            .SingleAsync(i => i.DocumentType == ApprovalSeed.AddendumDocumentType && i.DocumentId == addendum.Id));
        Assert.Equal(ApprovalInstanceStatus.Running, instance.Status);
        Assert.Equal(MinhAnh, instance.SubmittedByUserId);
        var steps = instance.Steps.OrderBy(s => s.OrderNo).ToArray();
        Assert.Equal(ApprovalStepStatus.InProgress, steps[0].Status);
        Assert.Equal(ApprovalStepStatus.Pending, steps[1].Status);
        var legalApprovers = await WithDbAsync(db => db.Set<User>()
            .Where(u => u.Role.Code == IdentitySeed.Roles.NhanVienPhapChe.Code && u.Id != MinhAnh)
            .Select(u => u.Id).Order().ToArrayAsync());
        Assert.Equal(legalApprovers, steps[0].Approvers.Select(a => a.UserId).Order().ToArray());

        var audit = await WithDbAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == addendum.Id && l.Action == "SubmitApproval"));
        Assert.Equal(ApprovalSeed.AddendumDocumentType, audit.EntityType);
        Assert.Equal("PendingApproval", audit.StatusAfter);

        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);
    }

    [Fact]
    public async Task Submitting_twice_creates_only_one_approval_instance()
    {
        var parent = await SeedParentAsync(ContractStatus.Approved);
        var addendum = await CreateAddendumAsync(parent.Id);

        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        Assert.Equal(1, await CountInstancesAsync(addendum.Id));
    }

    // ---- Chỉ Người phụ trách có quyền Amendment.Submit ----

    [Fact]
    public async Task Only_the_owner_with_amendment_submit_permission_can_submit()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await SubmitAsync(addendum.Id, VanBinh)).StatusCode);

        // Pháp chế không có Amendment.Submit: bị chặn dù là Người phụ trách.
        await WithDbAsync(db => db.Set<Contract>().Where(c => c.Id == addendum.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CreatedBy, QuocMinh)));
        Assert.Equal(HttpStatusCode.Forbidden, (await SubmitAsync(addendum.Id, QuocMinh)).StatusCode);

        Assert.Equal(ContractStatus.Draft, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(0, await CountInstancesAsync(addendum.Id));
    }

    [Fact]
    public async Task Contract_submission_still_requires_contract_submit_permission()
    {
        var contract = await SeedParentAsync(ContractStatus.Draft, owner: QuocMinh);

        Assert.Equal(HttpStatusCode.Forbidden, (await SubmitAsync(contract.Id, QuocMinh)).StatusCode);
        Assert.Equal(ContractStatus.Draft, (await LoadAsync(contract.Id)).Status);
    }

    // ---- Chỉ gửi Phụ lục Nháp hoặc Yêu cầu sửa ----

    [Theory]
    [InlineData(ContractStatus.Rejected, HttpStatusCode.Conflict)]
    [InlineData(ContractStatus.Approved, HttpStatusCode.BadRequest)]
    [InlineData(ContractStatus.Active, HttpStatusCode.BadRequest)]
    [InlineData(ContractStatus.Expired, HttpStatusCode.BadRequest)]
    [InlineData(ContractStatus.Cancelled, HttpStatusCode.BadRequest)]
    public async Task Addendum_outside_draft_or_revision_cannot_be_submitted(ContractStatus status, HttpStatusCode expected)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        await SetStatusAsync(addendum.Id, status);

        Assert.Equal(expected, (await SubmitAsync(addendum.Id)).StatusCode);

        Assert.Equal(status, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(0, await CountInstancesAsync(addendum.Id));
    }

    [Theory]
    [InlineData(ContractStatus.Cancelled)]
    [InlineData(ContractStatus.Expired)]
    public async Task Addendum_cannot_be_submitted_when_parent_is_no_longer_approved_or_active(ContractStatus parentStatus)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        await SetStatusAsync(parent.Id, parentStatus);

        var response = await SubmitAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(parentStatus.ToString(), (await ReadJsonAsync(response)).GetProperty("parentStatus").GetString());
        Assert.Equal(ContractStatus.Draft, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(0, await CountInstancesAsync(addendum.Id));
    }

    // ---- Thiếu thông tin bắt buộc (UC-25 bước 5, CTR-02) ----

    [Theory]
    [InlineData("files")]
    [InlineData("customerId")]
    [InlineData("content")]
    [InlineData("effectiveDate")]
    [InlineData("newPaymentTerms")]
    [InlineData("changeTypes")]
    [InlineData("newEndDate")]
    public async Task Incomplete_addendum_returns_field_error_and_stays_draft(string field)
    {
        var customerId = field == "customerId" ? await CreateCustomerAsync() : _customerId;
        var parent = await SeedParentAsync(ContractStatus.Active, customerId: customerId);
        var addendum = await CreateAddendumAsync(parent.Id, withFile: field != "files");
        await WithDbAsync(db => field switch
        {
            "customerId" => db.Set<Customer>().Where(c => c.Id == customerId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, CustomerStatus.Suspended)),
            "content" => db.Set<Contract>().Where(c => c.Id == addendum.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ServiceTerms, " ")),
            // Trước ngày hiệu lực 2027-01-01 của Hợp đồng gốc.
            "effectiveDate" => db.Set<Contract>().Where(c => c.Id == addendum.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.EffectiveDate, new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero))),
            "newPaymentTerms" => db.Set<Contract>().Where(c => c.Id == addendum.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.PaymentTerms, (string?)null)),
            "changeTypes" => db.Set<Contract>().Where(c => c.Id == addendum.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ChangeTypes, "[]")),
            // Gia hạn mà ngày kết thúc mới không sau ngày kết thúc 2027-11-30 của Hợp đồng gốc.
            "newEndDate" => db.Set<Contract>().Where(c => c.Id == addendum.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiryDate, new DateTimeOffset(2027, 11, 30, 0, 0, 0, TimeSpan.Zero))),
            _ => Task.FromResult(0),
        });

        var response = await SubmitAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty(field, out _), $"Thiếu lỗi cho ô {field}");
        Assert.Equal(ContractStatus.Draft, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(0, await CountInstancesAsync(addendum.Id));
    }

    [Fact]
    public async Task Without_an_active_addendum_workflow_submission_is_refused_and_addendum_stays_draft()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        var activeIds = await WithDbAsync(db => db.Set<WorkflowDefinition>()
            .Where(d => d.DocumentType == ApprovalSeed.AddendumDocumentType && d.Status == WorkflowDefinitionStatus.Active)
            .Select(d => d.Id).ToListAsync());
        await SetWorkflowStatusAsync(activeIds, WorkflowDefinitionStatus.Inactive);
        try
        {
            var response = await SubmitAsync(addendum.Id);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(ContractStatus.Draft, (await LoadAsync(addendum.Id)).Status);
            Assert.Equal(0, await CountInstancesAsync(addendum.Id));
        }
        finally
        {
            await SetWorkflowStatusAsync(activeIds, WorkflowDefinitionStatus.Active);
        }
    }

    [Fact]
    public async Task When_step_one_has_no_valid_approver_submission_is_refused_and_addendum_stays_draft()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        var step = await WithDbAsync(db => db.Set<WorkflowStep>().AsNoTracking()
            .SingleAsync(s => s.OrderNo == 1
                && s.WorkflowDefinition.DocumentType == ApprovalSeed.AddendumDocumentType
                && s.WorkflowDefinition.Status == WorkflowDefinitionStatus.Active));
        // Bước 1 chỉ định đích danh người gửi; người gửi bị loại khỏi Người duyệt (ADR 0006), nên không còn ai (UC-03 A5).
        await SetStepApproverAsync(step.Id, null, MinhAnh);
        try
        {
            var response = await SubmitAsync(addendum.Id);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(ContractStatus.Draft, (await LoadAsync(addendum.Id)).Status);
            Assert.Equal(0, await CountInstancesAsync(addendum.Id));
        }
        finally
        {
            await SetStepApproverAsync(step.Id, step.ApproverRoleCode, step.ApproverUserId);
        }
    }

    // ---- Người duyệt bước 1 nhận Phụ lục và được quyết định (TASK-60) ----

    [Fact]
    public async Task Legal_sees_the_submitted_addendum_in_pending_documents()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        var pending = (await Client(QuocMinh).GetFromJsonAsync<List<PendingApprovalItem>>("/api/v1/approvals/pending"))!;
        var item = Assert.Single(pending, p => p.DocumentId == addendum.Id);
        Assert.Equal(addendum.Code, item.DocumentCode);
        Assert.Equal("Phụ lục hợp đồng", item.DocumentTypeName);
        Assert.Equal(1, item.StepOrderNo);

        var detail = (await Client(QuocMinh).GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{item.InstanceId}"))!;
        Assert.True(detail.IsActionable);
        Assert.Contains(detail.Fields, f => f.Label == "Hợp đồng gốc" && f.Value.StartsWith(parent.Code));
        Assert.Contains(detail.Fields, f => f.Label == "Loại thay đổi" && f.Value == "Thời hạn, Điều khoản thanh toán");
        Assert.Contains(detail.Fields, f => f.Label == "Ngày hiệu lực" && f.Value == "01/03/2027");
        Assert.Contains(detail.Fields, f => f.Label == "Ngày kết thúc mới" && f.Value == "30/06/2028");
        Assert.Contains(detail.Fields, f => f.Label == "Điều khoản thanh toán mới" && f.Value == "Thanh toán trong 45 ngày");
        Assert.Equal("phu-luc.pdf", Assert.Single(detail.Attachments).FileName);
    }

    // ---- Quyết định qua module Phê duyệt đổi trạng thái Phụ lục, Hợp đồng gốc giữ nguyên ----

    [Fact]
    public async Task Revision_request_returns_addendum_to_owner_and_resubmission_starts_a_new_round()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        var decision = await DecideAsync(await RunningInstanceIdAsync(addendum.Id), QuocMinh, "RequestRevision", "Bổ sung điều khoản phạt.");

        Assert.Equal(HttpStatusCode.NoContent, decision.StatusCode);
        Assert.Equal(ContractStatus.RevisionRequested, (await LoadAsync(addendum.Id)).Status);

        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(2, await CountInstancesAsync(addendum.Id));
        var round = await WithDbAsync(db => db.Set<ApprovalInstance>().AsNoTracking().Include(i => i.Steps)
            .SingleAsync(i => i.DocumentId == addendum.Id && i.Status == ApprovalInstanceStatus.Running));
        Assert.Equal(ApprovalStepStatus.InProgress, round.Steps.Single(s => s.OrderNo == 1).Status);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);
    }

    [Fact]
    public async Task Reject_ends_the_addendum_and_the_parent_stays_unchanged()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        var decision = await DecideAsync(await RunningInstanceIdAsync(addendum.Id), QuocMinh, "Reject", "Khách hàng chưa đồng ý gia hạn.");

        Assert.Equal(HttpStatusCode.NoContent, decision.StatusCode);
        Assert.Equal(ContractStatus.Rejected, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync(addendum.Id)).StatusCode);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);
    }

    [Fact]
    public async Task Legal_then_director_approval_moves_the_addendum_to_approved_and_parent_stays_unchanged()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, DucHung, "Approve", null)).StatusCode);

        Assert.Equal(ContractStatus.Approved, (await LoadAsync(addendum.Id)).Status);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);
    }

    // ---- TASK-60: Pháp chế so sánh song song Hợp đồng gốc và Phụ lục (UC-27, PB-29) ----

    [Fact]
    public async Task Legal_sees_parent_contract_and_addendum_side_by_side_with_changed_rows_flagged()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        var comparison = (await LegalDetailAsync(addendum.Id)).Comparison!;

        Assert.Equal($"Hợp đồng gốc {parent.Code}", comparison.OriginalTitle);
        Assert.Equal($"Phụ lục {addendum.Code}", comparison.ProposedTitle);
        Assert.Collection(comparison.Rows,
            r => Assert.Equal(new ApprovalComparisonRow("Thời hạn", "01/01/2027 – 30/11/2027", "01/01/2027 – 30/06/2028", true), r),
            r => Assert.Equal(new ApprovalComparisonRow("Điều khoản thanh toán", "Thanh toán trong 30 ngày", "Thanh toán trong 45 ngày", true), r),
            r => Assert.Equal(new ApprovalComparisonRow("Đơn giá / Dịch vụ", "Dịch vụ vận chuyển container", "Không đổi", false), r),
            r => Assert.Equal(new ApprovalComparisonRow("Ngày hiệu lực", "—", "01/03/2027", false), r));
        Assert.Empty(comparison.RelatedItems);
        Assert.Equivalent(parent, await LoadAsync(parent.Id), strict: true);
    }

    [Theory]
    [InlineData("UnitPrice")]
    [InlineData("AddService")]
    public async Task Unit_price_or_added_service_compares_service_terms(string changeType)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id, changeTypes: [changeType]);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        var rows = (await LegalDetailAsync(addendum.Id)).Comparison!.Rows;

        Assert.Equal(new ApprovalComparisonRow("Đơn giá / Dịch vụ", "Dịch vụ vận chuyển container", "Gia hạn và đổi hạn thanh toán", true), rows[2]);
        Assert.False(rows[0].IsChanged);
        Assert.Equal("Không đổi", rows[1].ProposedValue);
    }

    [Fact]
    public async Task Comparison_lists_active_addenda_of_the_parent_contract()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var active = await CreateAddendumAsync(parent.Id, changeTypes: ["UnitPrice"]);
        await SetStatusAsync(active.Id, ContractStatus.Active);
        var draft = await CreateAddendumAsync(parent.Id, changeTypes: ["AddService"]);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        var related = (await LegalDetailAsync(addendum.Id)).Comparison!.RelatedItems;

        var item = Assert.Single(related);
        Assert.Equal(new ApprovalDocumentField(active.Code, "Hiệu lực từ 01/03/2027 · Đơn giá"), item);
        Assert.DoesNotContain(related, r => r.Label == draft.Code);
    }

    [Theory]
    [InlineData("RequestRevision", "")]
    [InlineData("Reject", "   ")]
    [InlineData("Reject", null)]
    public async Task Revision_or_reject_without_reason_is_refused_and_addendum_stays_pending(string decision, string? reason)
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        var response = await DecideAsync(await RunningInstanceIdAsync(addendum.Id), QuocMinh, decision, reason);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
    }

    [Fact]
    public async Task Reason_over_1000_characters_is_refused()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);

        var response = await DecideAsync(await RunningInstanceIdAsync(addendum.Id), QuocMinh, "Reject", new string('x', 1001));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
    }

    [Fact]
    public async Task Non_assigned_user_is_forbidden_and_second_decision_conflicts()
    {
        var parent = await SeedParentAsync(ContractStatus.Active);
        var addendum = await CreateAddendumAsync(parent.Id);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(addendum.Id)).StatusCode);
        var instanceId = await RunningInstanceIdAsync(addendum.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(instanceId, DucHung, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DecideAsync(instanceId, QuocMinh, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await DecideAsync(instanceId, QuocMinh, "Reject", "Bấm lại.")).StatusCode);
        Assert.Equal(ContractStatus.PendingApproval, (await LoadAsync(addendum.Id)).Status);
    }

    // ---- Helpers ----

    private async Task<ApprovalInstanceDetail> LegalDetailAsync(Guid addendumId) =>
        (await Client(QuocMinh).GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{await RunningInstanceIdAsync(addendumId)}"))!;

    private Task<HttpResponseMessage> SubmitAsync(Guid id, Guid? user = null) =>
        Client(user ?? MinhAnh).PostAsync($"/api/v1/contracts/{id}/submit", content: null);

    private Task<HttpResponseMessage> DecideAsync(Guid instanceId, Guid userId, string decision, string? reason) =>
        Client(userId).PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new { decision, reason });

    /// <summary>Phụ lục ngày hiệu lực 2027-03-01, tạo qua API như UC-25. Mặc định gia hạn đến 2028-06-30 và đổi hạn thanh toán.</summary>
    private async Task<ContractDetail> CreateAddendumAsync(Guid parentId, bool withFile = true, string[]? changeTypes = null)
    {
        changeTypes ??= ["Term", "PaymentTerms"];
        var form = new MultipartFormDataContent
        {
            { new StringContent("Gia hạn và đổi hạn thanh toán"), "content" },
            { new StringContent("2027-03-01"), "effectiveDate" },
        };
        foreach (var type in changeTypes)
        {
            form.Add(new StringContent(type), "changeTypes");
        }

        if (changeTypes.Contains("Term"))
        {
            form.Add(new StringContent("2028-06-30"), "newEndDate");
        }

        if (changeTypes.Contains("PaymentTerms"))
        {
            form.Add(new StringContent("Thanh toán trong 45 ngày"), "newPaymentTerms");
        }

        if (withFile)
        {
            var bytes = new ByteArrayContent("addendum content"u8.ToArray());
            bytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(bytes, "files", "phu-luc.pdf");
        }

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/contracts/{parentId}/addenda") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client(MinhAnh).SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
    }

    /// <summary>Hợp đồng gốc 2027-01-01 đến 2027-11-30, dựng thẳng trong DB ở trạng thái cần thử.</summary>
    private async Task<Contract> SeedParentAsync(ContractStatus status, Guid? owner = null, Guid? customerId = null)
    {
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = "HD-T581-" + Guid.NewGuid().ToString("N")[..10],
            CustomerId = customerId ?? _customerId,
            Name = "Hợp đồng gốc gửi duyệt phụ lục",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Status = status,
            EffectiveDate = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ExpiryDate = new DateTimeOffset(2027, 11, 30, 0, 0, 0, TimeSpan.Zero),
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

    private Task SetWorkflowStatusAsync(List<Guid> ids, WorkflowDefinitionStatus status) =>
        WithDbAsync(db => db.Set<WorkflowDefinition>().Where(d => ids.Contains(d.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, status)));

    private Task SetStepApproverAsync(Guid stepId, string? roleCode, Guid? userId) =>
        WithDbAsync(db => db.Set<WorkflowStep>().Where(s => s.Id == stepId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ApproverRoleCode, roleCode).SetProperty(x => x.ApproverUserId, userId)));

    private Task<Contract> LoadAsync(Guid contractId) =>
        WithDbAsync(db => db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == contractId));

    private Task<int> CountInstancesAsync(Guid addendumId) =>
        WithDbAsync(db => db.Set<ApprovalInstance>()
            .CountAsync(i => i.DocumentType == ApprovalSeed.AddendumDocumentType && i.DocumentId == addendumId));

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
            Name = "Công ty TNHH Gửi duyệt phụ lục " + taxCode,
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
