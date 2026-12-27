using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Tests.Contracts;

namespace Qtkd.Api.Tests.Approvals;

/// <summary>
/// Test cho TASK-09 / PB-04 "Xem danh sách hồ sơ chờ tôi xử lý" trên PostgreSQL thật.
/// Dùng handler Hợp đồng thật và API Gửi duyệt của TASK-08, nên luồng giống hệt khi chạy app.
/// </summary>
[Collection(ApiCollection.Name)]
public class ApprovalInboxTests(RealContractApiFactory api) : IAsyncLifetime
{
    private const string AttachmentText = "noi dung hop dong";

    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-inbox-tests-" + Guid.NewGuid().ToString("N"));

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;
    private static readonly Guid VanBinh = IdentitySeed.Users.VanBinh.Id;
    private static readonly Guid QuocMinh = IdentitySeed.Users.QuocMinh.Id;
    private static readonly Guid ThiTrang = IdentitySeed.Users.ThiTrang.Id;
    private static readonly Guid DucHung = IdentitySeed.Users.DucHung.Id;

    // Dải mã số thuế riêng, không trùng các lớp test khác (CustomerTests 74..., CreateContractTests 81..., SubmitContractTests 82...).
    private static int _taxCode = 830000000;

    private static WebApplicationFactory<Program>? _factory;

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

    // ---- Nghiệm thu 1: chỉ hiện hồ sơ đang giao cho người đăng nhập (APR-01) ----

    [Fact]
    public async Task Pending_lists_the_document_only_for_approvers_of_the_current_step()
    {
        var (contract, instance) = await CreateAndSubmitAsync();

        var item = Assert.Single(await PendingAsync(QuocMinh), i => i.InstanceId == instance.Id);
        Assert.Contains(await PendingAsync(ThiTrang), i => i.InstanceId == instance.Id);
        Assert.DoesNotContain(await PendingAsync(DucHung), i => i.InstanceId == instance.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(MinhAnh).GetAsync("/api/v1/approvals/pending")).StatusCode);

        Assert.Equal(contract.Code, item.DocumentCode);
        Assert.Equal(contract.Name, item.DocumentName);
        Assert.Equal("Hợp đồng", item.DocumentTypeName);
        Assert.Equal(contract.Customer.Name, item.CustomerName);
        Assert.Equal(IdentitySeed.Users.MinhAnh.FullName, item.SubmittedByName);
        Assert.Equal(1, item.StepOrderNo);
        Assert.Equal(item.SubmittedAtUtc, item.WaitingSinceUtc);
    }

    [Fact]
    public async Task Pending_moves_to_the_director_after_legal_approves()
    {
        var (_, instance) = await CreateAndSubmitAsync();

        var approved = await ApproveAsync(instance.Id, QuocMinh, "Điều khoản ổn");

        Assert.DoesNotContain(await PendingAsync(QuocMinh), i => i.InstanceId == instance.Id);
        Assert.DoesNotContain(await PendingAsync(ThiTrang), i => i.InstanceId == instance.Id);
        var item = Assert.Single(await PendingAsync(DucHung), i => i.InstanceId == instance.Id);
        Assert.Equal(2, item.StepOrderNo);
        Assert.Equal(
            approved.Steps.Single(s => s.OrderNo == 1).CompletedAtUtc!.Value.ToUnixTimeSeconds(),
            item.WaitingSinceUtc.ToUnixTimeSeconds());
    }

    [Fact]
    public async Task Pending_leaves_the_list_after_the_last_step_finishes()
    {
        var (_, instance) = await CreateAndSubmitAsync();
        await ApproveAsync(instance.Id, QuocMinh, null);
        await ApproveAsync(instance.Id, DucHung, null);

        Assert.DoesNotContain(await PendingAsync(DucHung), i => i.InstanceId == instance.Id);
    }

    [Fact]
    public async Task Pending_does_not_include_a_user_who_got_the_role_after_the_list_was_fixed()
    {
        var (_, instance) = await CreateAndSubmitAsync();
        var newcomerId = Guid.NewGuid();
        await WithServicesAsync(async (_, db) =>
        {
            db.Set<User>().Add(new User
            {
                Id = newcomerId,
                FullName = "Pháp chế mới",
                Email = $"inbox-{newcomerId:N}@abc.local",
                DepartmentId = IdentitySeed.Departments.PhapChe.Id,
                RoleId = IdentitySeed.Roles.NhanVienPhapChe.Id,
            });
            await db.SaveChangesAsync();
            return true;
        });

        try
        {
            Assert.DoesNotContain(await PendingAsync(newcomerId), i => i.InstanceId == instance.Id);
        }
        finally
        {
            await WithServicesAsync((_, db) => db.Set<User>().Where(u => u.Id == newcomerId).ExecuteDeleteAsync());
        }
    }

    // ---- Nghiệm thu 2: mở được chi tiết, tệp đính kèm và ý kiến người duyệt trước ----

    [Fact]
    public async Task Detail_shows_content_attachments_and_step_progress()
    {
        var (contract, instance) = await CreateAndSubmitAsync();

        var detail = await DetailAsync(instance.Id, QuocMinh);

        Assert.True(detail.IsActionable);
        Assert.Null(detail.StatusMessage);
        Assert.Equal(contract.Code, detail.DocumentCode);
        Assert.Contains(detail.Fields, f => f.Label == "Điều khoản thanh toán" && f.Value == contract.PaymentTerms);
        Assert.Contains(detail.Fields, f => f.Label == "Giá trị" && f.Value == "2.400.000.000 VND");
        Assert.Contains(detail.Fields, f => f.Label == "Thời gian hiệu lực" && f.Value == "01/11/2026 - 31/10/2027");
        Assert.Equal("hop-dong.pdf", Assert.Single(detail.Attachments).FileName);

        Assert.Equal(nameof(ApprovalInstanceStatus.Running), detail.CurrentRound.Status);
        var first = detail.CurrentRound.Steps[0];
        Assert.Equal(nameof(ApprovalStepStatus.InProgress), first.Status);
        Assert.Contains(IdentitySeed.Users.QuocMinh.FullName, first.ApproverNames);
        Assert.Contains(IdentitySeed.Users.ThiTrang.FullName, first.ApproverNames);
        Assert.Equal(nameof(ApprovalStepStatus.Pending), detail.CurrentRound.Steps[1].Status);
        Assert.Empty(detail.PreviousRounds);
    }

    [Fact]
    public async Task Detail_shows_the_comment_of_the_previous_approver()
    {
        var (_, instance) = await CreateAndSubmitAsync();
        await ApproveAsync(instance.Id, QuocMinh, "Điều khoản ổn");

        var detail = await DetailAsync(instance.Id, DucHung);

        Assert.True(detail.IsActionable);
        var first = detail.CurrentRound.Steps.Single(s => s.OrderNo == 1);
        Assert.Equal(IdentitySeed.Users.QuocMinh.FullName, first.CompletedByName);
        Assert.Equal(nameof(ApprovalAction.Approve), first.Action);
        Assert.Equal("Điều khoản ổn", first.Reason);
    }

    [Fact]
    public async Task Detail_keeps_the_revision_reason_after_the_document_is_resubmitted()
    {
        var (contract, instance) = await CreateAndSubmitAsync();
        await WithServicesAsync((approvals, _) => approvals.RequestRevisionAsync(instance.Id, QuocMinh, "Thiếu phụ lục"));
        var resubmitted = await SubmitAsync(contract.Id);

        var detail = await DetailAsync(resubmitted.Id, ThiTrang);

        Assert.True(detail.IsActionable);
        var previous = Assert.Single(detail.PreviousRounds);
        Assert.Equal(nameof(ApprovalInstanceStatus.RevisionRequested), previous.Status);
        Assert.Contains(previous.Steps, s => s.Action == nameof(ApprovalAction.RequestRevision) && s.Reason == "Thiếu phụ lục");
    }

    [Fact]
    public async Task Attachment_downloads_the_stored_content_with_its_file_name()
    {
        var (_, instance) = await CreateAndSubmitAsync();
        var attachment = Assert.Single((await DetailAsync(instance.Id, QuocMinh)).Attachments);

        var response = await Client(QuocMinh).GetAsync($"/api/v1/approvals/{instance.Id}/attachments/{attachment.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AttachmentText, await response.Content.ReadAsStringAsync());
        Assert.Equal("hop-dong.pdf", response.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
    }

    [Fact]
    public async Task Attachment_of_another_document_cannot_be_opened_through_this_instance()
    {
        var (_, instance) = await CreateAndSubmitAsync();
        var (_, other) = await CreateAndSubmitAsync();
        var otherAttachment = Assert.Single((await DetailAsync(other.Id, QuocMinh)).Attachments);

        var response = await Client(QuocMinh).GetAsync($"/api/v1/approvals/{instance.Id}/attachments/{otherAttachment.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---- Nghiệm thu 3: không có hồ sơ thì trả danh sách rỗng để giao diện hiện thông báo ----

    [Fact]
    public async Task Pending_is_empty_for_a_user_with_nothing_to_process()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var role = IdentitySeed.Roles.TruongPhongPhapChe;
        var reader = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Người dùng không có Hồ sơ chờ duyệt",
            Email = $"{Guid.NewGuid():N}@test.local",
            DepartmentId = IdentitySeed.Departments.PhapChe.Id,
            RoleId = role.Id
        };
        db.Add(reader);
        await db.SaveChangesAsync();

        var response = await Client(reader.Id).GetAsync("/api/v1/approvals/pending");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<PendingApprovalItem[]>())!);
    }

    // ---- UC-04 A5, A6: hồ sơ đã xử lý và phân quyền theo ngữ cảnh (APR-02, đề bài mục 5.5) ----

    [Fact]
    public async Task Detail_is_read_only_for_an_approver_whose_step_was_already_processed()
    {
        var (_, instance) = await CreateAndSubmitAsync();
        await ApproveAsync(instance.Id, QuocMinh, null);

        var detail = await DetailAsync(instance.Id, ThiTrang);

        Assert.False(detail.IsActionable);
        Assert.Contains("đã được xử lý", detail.StatusMessage);
    }

    [Fact]
    public async Task Detail_is_read_only_once_the_instance_has_finished()
    {
        var (_, instance) = await CreateAndSubmitAsync();
        await WithServicesAsync((approvals, _) => approvals.RejectAsync(instance.Id, QuocMinh, "Sai điều khoản"));

        var detail = await DetailAsync(instance.Id, QuocMinh);

        Assert.False(detail.IsActionable);
        Assert.Contains("đã kết thúc", detail.StatusMessage);
    }

    [Fact]
    public async Task Detail_is_read_only_for_a_later_approver_before_the_step_reaches_them()
    {
        var (_, instance) = await CreateAndSubmitAsync();

        var detail = await DetailAsync(instance.Id, DucHung);

        Assert.False(detail.IsActionable);
        Assert.Contains("chỉ được xem", detail.StatusMessage);
    }

    [Fact]
    public async Task Detail_and_attachment_are_forbidden_for_a_sales_employee_who_does_not_own_the_document()
    {
        var (_, instance) = await CreateAndSubmitAsync();
        var attachment = Assert.Single((await DetailAsync(instance.Id, QuocMinh)).Attachments);
        var client = Client(VanBinh);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/approvals/{instance.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/approvals/{instance.Id}/attachments/{attachment.Id}")).StatusCode);
    }

    [Fact]
    public async Task Detail_is_available_to_the_submitter()
    {
        var (_, instance) = await CreateAndSubmitAsync();

        Assert.False((await DetailAsync(instance.Id, MinhAnh)).IsActionable);
    }

    [Fact]
    public async Task Detail_of_an_unknown_instance_is_not_found()
    {
        var response = await Client(QuocMinh).GetAsync($"/api/v1/approvals/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Pending_requires_a_signed_in_user()
    {
        var response = await Factory.CreateClient().GetAsync("/api/v1/approvals/pending");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---- Dựng dữ liệu ----

    private HttpClient Client(Guid userId)
    {
        return Factory.CreateClientAs(userId);
    }

    private async Task<Guid> CreateCustomerAsync()
    {
        var taxCode = Interlocked.Increment(ref _taxCode).ToString("D10");
        var response = await Client(MinhAnh).PostAsJsonAsync("/api/v1/customers", new
        {
            Name = "Công ty TNHH Hộp thư " + taxCode,
            TaxCode = taxCode,
            Address = "12 Nguyễn Tất Thành, Q.4, TP.HCM",
            Representative = "Trần Đại Diện",
            ContactPerson = "Lê Liên Hệ",
            Phone = "0901234567",
            Email = "inbox@" + taxCode + ".local",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<global::System.Text.Json.JsonDocument>();
        return created!.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<(ContractDetail Contract, ApprovalInstance Instance)> CreateAndSubmitAsync()
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Hợp đồng vận chuyển container"), "name" },
            { new StringContent(_customerId.ToString()), "customerId" },
            { new StringContent("2026-11-01"), "startDate" },
            { new StringContent("2027-10-31"), "endDate" },
            { new StringContent("2400000000"), "value" },
            { new StringContent("VND"), "currency" },
            { new StringContent("Thanh toán trong 30 ngày."), "paymentTerms" },
            { new StringContent("Vận chuyển container nội địa."), "serviceTerms" },
        };
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(AttachmentText));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "files", "hop-dong.pdf");

        var response = await Client(MinhAnh).PostContractAsync(form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var contract = (await response.Content.ReadFromJsonAsync<ContractDetail>())!;

        return (contract, await SubmitAsync(contract.Id));
    }

    /// <summary>Gửi duyệt bằng API của TASK-08, rồi lấy Lượt duyệt đang chạy của Hợp đồng.</summary>
    private async Task<ApprovalInstance> SubmitAsync(Guid contractId)
    {
        var response = await Client(MinhAnh).PostAsync($"/api/v1/contracts/{contractId}/submit", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await WithServicesAsync((_, db) => db.Set<ApprovalInstance>()
            .AsNoTracking()
            .Include(i => i.Steps)
            .SingleAsync(i => i.DocumentType == ApprovalSeed.ContractDocumentType
                && i.DocumentId == contractId
                && i.Status == ApprovalInstanceStatus.Running));
    }

    private Task<ApprovalInstance> ApproveAsync(Guid instanceId, Guid userId, string? note) =>
        WithServicesAsync((approvals, _) => approvals.ApproveAsync(instanceId, userId, note));

    private async Task<PendingApprovalItem[]> PendingAsync(Guid userId) =>
        (await Client(userId).GetFromJsonAsync<PendingApprovalItem[]>("/api/v1/approvals/pending"))!;

    private async Task<ApprovalInstanceDetail> DetailAsync(Guid instanceId, Guid userId) =>
        (await Client(userId).GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{instanceId}"))!;

    private async Task<T> WithServicesAsync<T>(Func<IApprovalService, AppDbContext, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(
            scope.ServiceProvider.GetRequiredService<IApprovalService>(),
            scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
