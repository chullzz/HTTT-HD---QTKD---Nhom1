using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Contracts;

/// <summary>
/// Test tích hợp TASK-11 / PB-06 trên PostgreSQL thật: Ban Giám đốc Đồng ý / Yêu cầu sửa / Từ chối
/// qua HTTP, trạng thái Hợp đồng đổi cùng transaction với Lượt duyệt (ADR 0004, ADR 0005).
/// </summary>
[Collection(ApiCollection.Name)]
public class ContractApprovalApiTests
{
    private readonly RealContractApiFactory _api;

    public ContractApprovalApiTests(RealContractApiFactory api)
    {
        _api = api;
    }

    [Fact]
    public async Task Director_approve_at_the_last_step_marks_the_contract_approved()
    {
        var contractId = await CreateContractAsync(IdentitySeed.Users.MinhAnh.Id);
        using var owner = _api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var instanceId = await SubmitAsync(owner, contractId);
        await LegalApproveAsync(instanceId);

        using var director = _api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var response = await DecideAsync(director, instanceId, "Approve", "Đồng ý ban hành hợp đồng.");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var details = await response.Content.ReadFromJsonAsync<ApprovalInstanceDetail>();
        Assert.NotNull(details);
        Assert.Equal("Approved", details.CurrentRound.Status);
        Assert.Equal(instanceId, details.InstanceId);
        Assert.Contains(details.Attachments, attachment => attachment.FileName == "hop-dong.pdf");
        Assert.Equal(ContractStatus.Approved, await ContractStatusAsync(contractId));
    }

    [Fact]
    public async Task Only_the_current_step_approver_can_decide()
    {
        var contractId = await CreateContractAsync(IdentitySeed.Users.MinhAnh.Id);
        using var owner = _api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var instanceId = await SubmitAsync(owner, contractId);
        await LegalApproveAsync(instanceId);

        using var unrelated = _api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(unrelated, instanceId, "Approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(owner, instanceId, "Approve", null)).StatusCode);

        using var previousLegal = _api.CreateClientAs(IdentitySeed.Users.QuocMinh.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await DecideAsync(previousLegal, instanceId, "Approve", null)).StatusCode);

        Assert.Equal(ContractStatus.PendingApproval, await ContractStatusAsync(contractId));
    }

    [Fact]
    public async Task Director_request_revision_requires_a_reason_and_returns_the_contract_to_the_owner()
    {
        var contractId = await CreateContractAsync(IdentitySeed.Users.MinhAnh.Id);
        using var owner = _api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var instanceId = await SubmitAsync(owner, contractId);
        await LegalApproveAsync(instanceId);

        using var director = _api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await DecideAsync(director, instanceId, "RequestRevision", "   ")).StatusCode);

        var response = await DecideAsync(director, instanceId, "RequestRevision", "Thiếu điều khoản phạt vi phạm.");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var details = await response.Content.ReadFromJsonAsync<ApprovalInstanceDetail>();
        Assert.NotNull(details);
        Assert.Equal("RevisionRequested", details.CurrentRound.Status);
        Assert.Equal(ContractStatus.RevisionRequested, await ContractStatusAsync(contractId));
    }

    [Fact]
    public async Task Director_reject_requires_a_reason_and_a_rejected_contract_cannot_be_submitted_again()
    {
        var contractId = await CreateContractAsync(IdentitySeed.Users.MinhAnh.Id);
        using var owner = _api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var instanceId = await SubmitAsync(owner, contractId);
        await LegalApproveAsync(instanceId);

        using var director = _api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await DecideAsync(director, instanceId, "Reject", string.Empty)).StatusCode);

        var response = await DecideAsync(director, instanceId, "Reject", "Khách hàng đang có tranh chấp công nợ.");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ContractStatus.Rejected, await ContractStatusAsync(contractId));

        var resubmit = await owner.PostAsync($"/api/v1/contracts/{contractId}/submit", null);
        Assert.Equal(HttpStatusCode.Conflict, resubmit.StatusCode);
    }

    [Fact]
    public async Task Resubmit_after_revision_starts_a_new_instance_from_the_first_step()
    {
        var contractId = await CreateContractAsync(IdentitySeed.Users.MinhAnh.Id);
        using var owner = _api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var firstInstanceId = await SubmitAsync(owner, contractId);
        await LegalApproveAsync(firstInstanceId);

        using var director = _api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(director, firstInstanceId, "RequestRevision", "Sửa lại giá trị hợp đồng.")).StatusCode);

        var secondInstanceId = await SubmitAsync(owner, contractId);
        Assert.NotEqual(firstInstanceId, secondInstanceId);

        var details = await owner.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/instances/{secondInstanceId}");
        Assert.NotNull(details);
        var currentStep = Assert.Single(details.CurrentRound.Steps, step => step.Status == "InProgress");
        Assert.Equal(1, currentStep.OrderNo);
    }

    [Fact]
    public async Task Instance_details_show_the_contract_and_only_the_current_approver_can_act()
    {
        var contractId = await CreateContractAsync(IdentitySeed.Users.MinhAnh.Id);
        using var owner = _api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var instanceId = await SubmitAsync(owner, contractId);
        await LegalApproveAsync(instanceId);

        using var director = _api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var details = await director.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/instances/{instanceId}");
        Assert.NotNull(details);
        Assert.True(details.IsActionable);
        Assert.Equal(instanceId, details.InstanceId);
        Assert.Contains(details.Fields, field => field.Label == "Người phụ trách");
        Assert.Equal(2, Assert.Single(details.CurrentRound.Steps, step => step.Status == "InProgress").OrderNo);

        using var unrelated = _api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        var forbidden = await unrelated.GetAsync($"/api/v1/approvals/instances/{instanceId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task An_unknown_decision_value_returns_bad_request_instead_of_a_server_error()
    {
        var contractId = await CreateContractAsync(IdentitySeed.Users.MinhAnh.Id);
        using var owner = _api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var instanceId = await SubmitAsync(owner, contractId);
        await LegalApproveAsync(instanceId);

        using var director = _api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var response = await DecideAsync(director, instanceId, "999", "Quyết định không hợp lệ.");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(problem);
        Assert.Equal("approval.invalid_decision", problem.Code);
        Assert.Equal(ContractStatus.PendingApproval, await ContractStatusAsync(contractId));
    }

    private async Task LegalApproveAsync(Guid instanceId)
    {
        using var legal = _api.CreateClientAs(IdentitySeed.Users.QuocMinh.Id);
        var response = await DecideAsync(legal, instanceId, "Approve", "Đã thẩm định pháp lý.");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static Task<HttpResponseMessage> DecideAsync(HttpClient client, Guid instanceId, string decision, string? reason) =>
        client.PostAsJsonAsync($"/api/v1/approvals/instances/{instanceId}/decision", new { decision, reason });

    private async Task<Guid> SubmitAsync(HttpClient client, Guid contractId)
    {
        // Endpoint Gửi duyệt thuộc TASK-08 và trả ContractDetail, nên lấy Lượt duyệt đang chạy từ DB.
        var response = await client.PostAsync($"/api/v1/contracts/{contractId}/submit", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await WithDbAsync(db => db.Set<ApprovalInstance>()
            .Where(i => i.DocumentType == ApprovalSeed.ContractDocumentType
                && i.DocumentId == contractId
                && i.Status == ApprovalInstanceStatus.Running)
            .Select(i => i.Id)
            .SingleAsync());
    }

    private async Task<Guid> CreateContractAsync(Guid ownerId)
    {
        return await WithDbAsync(async db =>
        {
            var unique = Guid.NewGuid().ToString("N");
            var customer = new Customer
            {
                Id = Guid.NewGuid(),
                Code = $"KH-{unique[..9]}",
                Name = "Khách hàng test phê duyệt",
                TaxCode = $"01{unique[..10]}",
                Address = "Số 1 Cảng ABC",
                Representative = "Nguyễn Văn A",
                ContactPerson = "Nguyễn Văn A",
                Phone = "0900000000",
                Status = CustomerStatus.Active,
            };

            var now = DateTimeOffset.UtcNow;
            var attachments = StoredAttachments.ToJson(
            [
                new StoredAttachment(
                    Guid.NewGuid(),
                    "hop-dong.pdf",
                    "application/pdf",
                    1024,
                    new string('a', 64),
                    "contracts/hop-dong.pdf",
                    ownerId,
                    now),
            ]);

            var contract = new Contract
            {
                Id = Guid.NewGuid(),
                Code = $"HD-{unique}",
                CustomerId = customer.Id,
                DocumentTypeId = DocumentTypeSeed.Contract.Id,
                Name = "Hợp đồng dịch vụ logistics test",
                EffectiveDate = DateTimeOffset.UtcNow.AddDays(1),
                ExpiryDate = DateTimeOffset.UtcNow.AddDays(366),
                ContractValue = 1000000m,
                PaymentTerms = "Thanh toán chuyển khoản.",
                ServiceTerms = "Dịch vụ giao nhận vận tải.",
                Status = ContractStatus.Draft,
                Attachments = attachments,
                CreatedBy = ownerId,
            };

            db.Set<Customer>().Add(customer);
            db.Set<Contract>().Add(contract);
            await db.SaveChangesAsync();
            return contract.Id;
        });
    }

    private Task<ContractStatus> ContractStatusAsync(Guid contractId) =>
        WithDbAsync(db => db.Set<Contract>().AsNoTracking()
            .Where(c => c.Id == contractId)
            .Select(c => c.Status)
            .SingleAsync());

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await action(db);
    }

    private sealed record ErrorResponse(int Status, string Title, string Code);
}
