using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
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

/// <summary>Test cho TASK-07 / PB-02 "Tạo hợp đồng mới": mỗi điều kiện nghiệm thu có ít nhất một test.</summary>
[Collection(ApiCollection.Name)]
public partial class CreateContractTests(ApiFactory api) : IAsyncLifetime
{
    private static readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "qtkd-tests-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program>? _factory;

    private static readonly Guid MinhAnh = IdentitySeed.Users.MinhAnh.Id;

    private static int _taxCode = 810000000;

    private static Guid _activeCustomerId;

    private static Guid _suspendedCustomerId;

    private WebApplicationFactory<Program> Factory => LazyInitializer.EnsureInitialized(
        ref _factory,
        () => api.WithWebHostBuilder(builder => builder.UseSetting("Storage:RootPath", StorageRoot)));

    [GeneratedRegex(@"^HD-\d{4}-\d{4}$")]
    private static partial Regex ContractCodePattern();

    /// <summary>Tạo Khách hàng qua API của TASK-06, dùng chung cho cả lớp test.</summary>
    public async Task InitializeAsync()
    {
        if (_activeCustomerId != Guid.Empty)
        {
            return;
        }

        _activeCustomerId = await CreateCustomerAsync();
        _suspendedCustomerId = await CreateCustomerAsync();

        // Chỉ để dựng dữ liệu: đổi trạng thái Khách hàng nằm ngoài phạm vi API hiện tại (UC-21).
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Set<Customer>()
            .Where(c => c.Id == _suspendedCustomerId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Status, CustomerStatus.Suspended));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ---- Nghiệm thu 1: lưu được khách hàng, thời gian hiệu lực, giá trị, điều khoản, tệp đính kèm ----

    [Fact]
    public async Task Create_saves_customer_dates_value_terms_and_attachments()
    {
        using var form = ValidForm();
        AddFile(form, "hop-dong.pdf", "application/pdf", "noi dung hop dong"u8.ToArray());
        AddFile(form, "phu-luc.docx", "application/octet-stream", "phu luc"u8.ToArray());

        var response = await Client(MinhAnh).PostContractAsync(form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.NotNull(created);
        Assert.Equal("Hợp đồng vận chuyển container", created.Name);
        Assert.Equal(_activeCustomerId, created.Customer.Id);
        Assert.Equal(new DateOnly(2026, 11, 1), created.StartDate);
        Assert.Equal(new DateOnly(2027, 10, 31), created.EndDate);
        Assert.Equal(2_400_000_000m, created.Value);
        Assert.Equal("VND", created.Currency);
        Assert.Equal("Thanh toán trong 30 ngày kể từ ngày nhận hóa đơn.", created.PaymentTerms);
        Assert.Equal("Cung cấp dịch vụ vận chuyển container nội địa.", created.ServiceTerms);
        Assert.Equal(["hop-dong.pdf", "phu-luc.docx"], created.Attachments.Select(a => a.FileName).Order());

        // Đọc lại bằng GET để chắc chắn dữ liệu đã nằm trong database, không chỉ nằm trong phản hồi.
        var loaded = await Client(MinhAnh).GetFromJsonAsync<ContractDetail>($"/api/v1/contracts/{created.Id}");
        Assert.NotNull(loaded);
        Assert.Equal(created.Code, loaded.Code);
        Assert.Equal(2, loaded.Attachments.Count);
        Assert.Equal(IdentitySeed.Users.MinhAnh.FullName, loaded.Owner.FullName);
        Assert.Equal("Kinh doanh", loaded.Owner.DepartmentName);
    }

    [Fact]
    public async Task Create_writes_attachment_files_to_disk_with_matching_checksum()
    {
        var content = "noi dung kiem tra checksum"u8.ToArray();
        using var form = ValidForm();
        AddFile(form, "kiem-tra.pdf", "application/pdf", content);

        var created = await CreateAsync(form);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = db.Set<Contract>().Single(c => c.Id == created.Id);
        var saved = Assert.Single(StoredAttachments.FromJson(contract.Attachments));
        Assert.Equal("kiem-tra.pdf", saved.FileName);
        Assert.Equal(MinhAnh, saved.UploadedById);
        Assert.Equal(content.Length, saved.SizeBytes);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(content)), saved.ChecksumSha256);
        Assert.Equal(content, await File.ReadAllBytesAsync(Path.Combine(StorageRoot, saved.StoragePath)));
    }

    [Fact]
    public async Task Create_without_attachments_is_allowed_for_a_draft()
    {
        using var form = ValidForm();

        var created = await CreateAsync(form);

        Assert.Empty(created.Attachments);
    }

    // ---- Nghiệm thu 2: hợp đồng mới ở trạng thái Nháp ----

    [Fact]
    public async Task Create_starts_as_draft_with_generated_code_and_current_user_as_owner()
    {
        using var form = ValidForm();

        var created = await CreateAsync(form);

        Assert.Equal("Draft", created.Status);
        Assert.Matches(ContractCodePattern(), created.Code);
        Assert.Equal(MinhAnh, created.Owner.Id);
    }

    [Fact]
    public async Task Create_ignores_a_code_or_status_sent_by_the_client()
    {
        using var form = ValidForm();
        form.Add(new StringContent("HD-2000-9999"), "code");
        form.Add(new StringContent("Approved"), "status");

        var created = await CreateAsync(form);

        Assert.NotEqual("HD-2000-9999", created.Code);
        Assert.Equal("Draft", created.Status);
    }

    [Fact]
    public async Task Create_generates_distinct_increasing_codes()
    {
        using var first = ValidForm();
        using var second = ValidForm();

        var a = await CreateAsync(first);
        var b = await CreateAsync(second);

        Assert.NotEqual(a.Code, b.Code);
        Assert.True(string.CompareOrdinal(b.Code, a.Code) > 0);
    }

    [Fact]
    public async Task Create_in_parallel_never_produces_a_duplicate_code()
    {
        var tasks = Enumerable.Range(0, 6).Select(async _ =>
        {
            using var form = ValidForm();
            return await CreateAsync(form);
        });

        var created = await Task.WhenAll(tasks);

        Assert.Equal(created.Length, created.Select(c => c.Code).Distinct().Count());
    }

    // ---- Nghiệm thu 3: ngày bắt đầu sau ngày kết thúc thì báo lỗi ----

    [Fact]
    public async Task Create_rejects_start_date_after_end_date()
    {
        using var form = ValidForm(start: "2027-11-01", end: "2027-10-31");

        var errors = await PostExpectingValidationErrorAsync(form);

        Assert.Contains("startDate", errors.Keys);
        Assert.Contains("Ngày bắt đầu", errors["startDate"][0]);
    }

    [Fact]
    public async Task Create_accepts_start_date_equal_to_end_date()
    {
        using var form = ValidForm(start: "2026-11-01", end: "2026-11-01");

        var created = await CreateAsync(form);

        Assert.Equal(created.StartDate, created.EndDate);
    }

    [Fact]
    public async Task Database_rejects_an_expiry_date_before_the_effective_date()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Add(new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-TEST-{Guid.NewGuid():N}"[..20],
            Name = "Sai ngày",
            CustomerId = _activeCustomerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            EffectiveDate = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ExpiryDate = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            CreatedBy = MinhAnh,
        });

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Contains("chk_contracts_dates", exception.InnerException?.Message);
    }

    // ---- Nghiệm thu 4: chỉ chọn được khách hàng đang hoạt động ----

    [Fact]
    public async Task Create_rejects_a_suspended_customer()
    {
        using var form = ValidForm(customerId: _suspendedCustomerId);

        var errors = await PostExpectingValidationErrorAsync(form);

        Assert.Contains("tạm ngưng", errors["customerId"][0]);
    }

    [Fact]
    public async Task Create_rejects_an_unknown_customer()
    {
        using var form = ValidForm(customerId: Guid.NewGuid());

        var errors = await PostExpectingValidationErrorAsync(form);

        Assert.Contains("customerId", errors.Keys);
    }

    [Fact]
    public async Task Customer_list_filtered_by_active_excludes_suspended_customers()
    {
        var customers = await Client(MinhAnh).GetFromJsonAsync<List<CustomerSummary>>("/api/v1/customers?status=Active");

        Assert.NotNull(customers);
        Assert.Contains(customers, c => c.Id == _activeCustomerId);
        Assert.DoesNotContain(customers, c => c.Id == _suspendedCustomerId);
        Assert.All(customers, c => Assert.Equal("Active", c.Status));
    }

    [Fact]
    public async Task Customer_list_is_forbidden_outside_the_sales_department()
    {
        var response = await Client(IdentitySeed.Users.QuocMinh.Id).GetAsync("/api/v1/customers?status=Active");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---- Kiểm tra nhập liệu khác ----

    [Fact]
    public async Task Create_reports_every_missing_required_field()
    {
        // Trình duyệt luôn gửi các ô người dùng để trống dưới dạng chuỗi rỗng.
        string[] keys = ["name", "customerId", "startDate", "endDate", "value", "currency", "paymentTerms", "serviceTerms"];
        using var form = new MultipartFormDataContent();
        foreach (var key in keys)
        {
            form.Add(new StringContent(string.Empty), key);
        }

        var errors = await PostExpectingValidationErrorAsync(form);

        foreach (var key in keys)
        {
            Assert.Contains(key, errors.Keys);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("abc")]
    [InlineData("10.123")]
    public async Task Create_rejects_an_invalid_value(string value)
    {
        using var form = ValidForm(value: value);

        var errors = await PostExpectingValidationErrorAsync(form);

        Assert.Contains("value", errors.Keys);
    }

    [Fact]
    public async Task Create_rejects_an_unsupported_currency()
    {
        using var form = ValidForm(currency: "EUR");

        var errors = await PostExpectingValidationErrorAsync(form);

        Assert.Contains("currency", errors.Keys);
    }

    [Fact]
    public async Task Create_rejects_an_attachment_with_a_disallowed_extension_and_stores_nothing()
    {
        var filesBefore = CountStoredFiles();
        using var form = ValidForm();
        AddFile(form, "virus.exe", "application/octet-stream", "x"u8.ToArray());

        var errors = await PostExpectingValidationErrorAsync(form);

        Assert.Contains("files", errors.Keys);
        Assert.Equal(filesBefore, CountStoredFiles());
    }

    [Fact]
    public async Task Create_rejects_an_attachment_that_is_too_large()
    {
        using var form = ValidForm();
        AddFile(form, "lon.pdf", "application/pdf", new byte[AttachmentRules.MaxFileSizeBytes + 1]);

        var errors = await PostExpectingValidationErrorAsync(form);

        Assert.Contains("files", errors.Keys);
    }

    [Fact]
    public async Task Create_stores_only_the_file_name_never_a_client_supplied_path()
    {
        using var form = ValidForm();
        AddFile(form, @"..\..\etc\passwd.pdf", "application/pdf", "x"u8.ToArray());

        var created = await CreateAsync(form);

        Assert.Equal("passwd.pdf", created.Attachments.Single().FileName);
        Assert.DoesNotContain(Directory.EnumerateFiles(StorageRoot, "*", SearchOption.AllDirectories), f => f.Contains("passwd"));
    }

    // ---- Chống lưu hai lần (UC-02 A4.3, đề bài mục 5.5) ----

    [Fact]
    public async Task Same_key_and_content_returns_the_first_contract_without_duplicate()
    {
        var customerId = await CreateCustomerAsync();
        var key = Guid.NewGuid();

        var first = await Client(MinhAnh).PostContractAsync(FormWithFile(customerId), key);
        var filesAfterFirst = CountStoredFiles();
        var replay = await Client(MinhAnh).PostContractAsync(FormWithFile(customerId), key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(await ReadIdAsync(first), await ReadIdAsync(replay));
        Assert.Equal(1, await CountContractsAsync(customerId));
        Assert.Equal(filesAfterFirst, CountStoredFiles());
    }

    [Fact]
    public async Task Different_keys_create_two_contracts()
    {
        var customerId = await CreateCustomerAsync();

        var first = await Client(MinhAnh).PostContractAsync(ValidForm(customerId));
        var second = await Client(MinhAnh).PostContractAsync(ValidForm(customerId));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(2, await CountContractsAsync(customerId));
    }

    [Fact]
    public async Task Concurrent_requests_with_the_same_key_create_one_contract_and_leave_no_orphan_file()
    {
        var customerId = await CreateCustomerAsync();
        var key = Guid.NewGuid();
        var filesBefore = CountStoredFiles();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => Client(MinhAnh).PostContractAsync(FormWithFile(customerId), key)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Single((await Task.WhenAll(responses.Select(ReadIdAsync))).Distinct());
        Assert.Equal(1, await CountContractsAsync(customerId));
        Assert.Equal(filesBefore + 1, CountStoredFiles());
    }

    [Fact]
    public async Task Same_key_with_other_content_or_file_is_refused()
    {
        var customerId = await CreateCustomerAsync();
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Client(MinhAnh).PostContractAsync(FormWithFile(customerId), key)).StatusCode);

        var otherValue = await Client(MinhAnh).PostContractAsync(FormWithFile(customerId, value: "1000"), key);
        var otherFile = await Client(MinhAnh).PostContractAsync(FormWithFile(customerId, fileText: "noi dung khac"), key);

        Assert.Equal(HttpStatusCode.Conflict, otherValue.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, otherFile.StatusCode);
        Assert.Equal(1, await CountContractsAsync(customerId));
    }

    [Fact]
    public async Task Replay_still_returns_the_contract_after_the_customer_is_suspended()
    {
        var customerId = await CreateCustomerAsync();
        var key = Guid.NewGuid();
        var first = await Client(MinhAnh).PostContractAsync(ValidForm(customerId), key);
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Customer>()
                .Where(c => c.Id == customerId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Status, CustomerStatus.Suspended));
        }

        var replay = await Client(MinhAnh).PostContractAsync(ValidForm(customerId), key);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(await ReadIdAsync(first), await ReadIdAsync(replay));
    }

    [Fact]
    public async Task Key_is_scoped_to_the_user_who_saves()
    {
        var customerId = await CreateCustomerAsync();
        var key = Guid.NewGuid();

        var mine = await Client(MinhAnh).PostContractAsync(ValidForm(customerId), key);
        var others = await Client(IdentitySeed.Users.VanBinh.Id).PostContractAsync(ValidForm(customerId), key);

        Assert.Equal(HttpStatusCode.Created, mine.StatusCode);
        Assert.Equal(HttpStatusCode.Created, others.StatusCode);
        Assert.Equal(2, await CountContractsAsync(customerId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Missing_or_invalid_key_is_refused(string? key)
    {
        var customerId = await CreateCustomerAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/contracts") { Content = ValidForm(customerId) };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        var response = await Client(MinhAnh).SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountContractsAsync(customerId));
    }

    // ---- Phân quyền ----

    [Fact]
    public async Task Create_is_forbidden_for_a_legal_department_user()
    {
        using var form = ValidForm();

        var response = await Client(IdentitySeed.Users.QuocMinh.Id).PostContractAsync(form);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Create_requires_login()
    {
        using var form = ValidForm();

        var response = await Factory.CreateClient().PostContractAsync(form);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sales_head_can_create_a_contract()
    {
        using var form = ValidForm();

        var response = await Client(IdentitySeed.Users.ThuHa.Id).PostContractAsync(form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Sales_staff_cannot_see_a_contract_owned_by_someone_else_but_the_sales_head_can()
    {
        using var form = ValidForm();
        var created = await CreateAsync(form);

        var otherStaff = await Client(IdentitySeed.Users.VanBinh.Id).GetAsync($"/api/v1/contracts/{created.Id}");
        var salesHead = await Client(IdentitySeed.Users.ThuHa.Id).GetAsync($"/api/v1/contracts/{created.Id}");

        Assert.Equal(HttpStatusCode.NotFound, otherStaff.StatusCode);
        Assert.Equal(HttpStatusCode.OK, salesHead.StatusCode);
    }

    [Fact]
    public async Task Get_returns_not_found_for_an_unknown_contract()
    {
        var response = await Client(MinhAnh).GetAsync($"/api/v1/contracts/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Create_links_the_contract_to_the_seeded_document_type()
    {
        using var form = ValidForm();

        var created = await CreateAsync(form);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = await db.Set<Contract>().SingleAsync(c => c.Id == created.Id);
        var documentType = await db.Set<DocumentType>().SingleAsync(d => d.Id == contract.DocumentTypeId);
        Assert.Equal("Contract", documentType.Code);
        Assert.False(contract.IsAddendum);
        Assert.Equal(MinhAnh, contract.CreatedBy);
        Assert.Equal("VND", contract.Currency);
    }

    [Fact]
    public async Task List_limits_sales_staff_to_owned_contracts_and_sales_head_sees_both_owners()
    {
        using var firstForm = ValidForm();
        var first = await CreateAsync(firstForm);
        using var secondForm = ValidForm(value: "1234.56", currency: "USD");
        var response = await Client(IdentitySeed.Users.VanBinh.Id).PostContractAsync(secondForm);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var second = await response.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.NotNull(second);

        var owned = await Client(MinhAnh).GetFromJsonAsync<List<ContractListItem>>("/api/v1/contracts");
        Assert.NotNull(owned);
        Assert.Contains(owned, item => item.Id == first.Id);
        Assert.DoesNotContain(owned, item => item.Id == second.Id);
        Assert.All(owned, item => Assert.Equal(MinhAnh, item.Owner.Id));

        var managed = await Client(IdentitySeed.Users.ThuHa.Id).GetFromJsonAsync<List<ContractListItem>>("/api/v1/contracts");
        Assert.NotNull(managed);
        Assert.Contains(managed, item => item.Id == first.Id);
        var listed = Assert.Single(managed, item => item.Id == second.Id);
        Assert.Equal(second.Customer, listed.Customer);
        Assert.Equal(second.Name, listed.Name);
        Assert.Equal(1234.56m, listed.Value);
        Assert.Equal("USD", listed.Currency);
        Assert.Equal("Draft", listed.Status);
        Assert.Equal(second.Owner, listed.Owner);
        Assert.Equal(managed.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id), managed);
    }

    [Fact]
    public async Task List_returns_an_empty_array_for_sales_staff_without_contracts()
    {
        var userId = Guid.NewGuid();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var owner = await db.Set<User>().SingleAsync(user => user.Id == MinhAnh);
            db.Add(new User
            {
                Id = userId,
                FullName = "Sales staff without contracts",
                Email = $"{userId:N}@example.test",
                DepartmentId = owner.DepartmentId,
                RoleId = owner.RoleId,
                Status = "Active",
            });
            await db.SaveChangesAsync();
        }

        try
        {
            var response = await Client(userId).GetAsync("/api/v1/contracts");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty((await response.Content.ReadFromJsonAsync<List<ContractListItem>>())!);
        }
        finally
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<User>().Where(user => user.Id == userId).ExecuteDeleteAsync();
        }
    }

    [Theory]
    [InlineData("9a7e3c51-2d4b-4f6a-8c1e-000000000004")]
    [InlineData("9a7e3c51-2d4b-4f6a-8c1e-000000000006")]
    [InlineData("9a7e3c51-2d4b-4f6a-8c1e-000000000007")]
    public async Task List_is_forbidden_outside_sales(string userId)
    {
        var response = await Client(Guid.Parse(userId)).GetAsync("/api/v1/contracts");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_requires_login()
    {
        var response = await Factory.CreateClient().GetAsync("/api/v1/contracts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---- Hàm hỗ trợ ----

    private HttpClient Client(Guid userId)
    {
        return Factory.CreateClientAs(userId);
    }

    private async Task<Guid> CreateCustomerAsync()
    {
        var response = await Client(MinhAnh).PostAsJsonAsync("/api/v1/customers", new
        {
            name = "Công ty Logistics Hợp đồng",
            taxCode = Interlocked.Increment(ref _taxCode).ToString("D10"),
            address = "25 Nguyễn Thị Minh Khai, TP. Hồ Chí Minh",
            representative = "Trần Minh Hải",
            contactPerson = "Nguyễn Thị Lan",
            phone = "0903456789",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDetails>())!.Id;
    }

    private async Task<ContractDetail> CreateAsync(MultipartFormDataContent form)
    {
        var response = await Client(MinhAnh).PostContractAsync(form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ContractDetail>();
        Assert.NotNull(created);
        return created;
    }

    private async Task<IDictionary<string, string[]>> PostExpectingValidationErrorAsync(MultipartFormDataContent form)
    {
        var response = await Client(MinhAnh).PostContractAsync(form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        return problem.Errors;
    }

    private static MultipartFormDataContent ValidForm(
        Guid? customerId = null,
        string start = "2026-11-01",
        string end = "2027-10-31",
        string value = "2400000000",
        string currency = "VND")
    {
        return new MultipartFormDataContent
        {
            { new StringContent("Hợp đồng vận chuyển container"), "name" },
            { new StringContent((customerId ?? _activeCustomerId).ToString()), "customerId" },
            { new StringContent(start), "startDate" },
            { new StringContent(end), "endDate" },
            { new StringContent(value), "value" },
            { new StringContent(currency), "currency" },
            { new StringContent("Thanh toán trong 30 ngày kể từ ngày nhận hóa đơn."), "paymentTerms" },
            { new StringContent("Cung cấp dịch vụ vận chuyển container nội địa."), "serviceTerms" },
        };
    }

    private static MultipartFormDataContent FormWithFile(
        Guid customerId, string value = "2400000000", string fileText = "noi dung hop dong")
    {
        var form = ValidForm(customerId, value: value);
        AddFile(form, "hop-dong.pdf", "application/pdf", Encoding.UTF8.GetBytes(fileText));
        return form;
    }

    private static async Task<Guid> ReadIdAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ContractDetail>())!.Id;

    private async Task<int> CountContractsAsync(Guid customerId)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().CountAsync(c => c.CustomerId == customerId);
    }

    private static void AddFile(MultipartFormDataContent form, string fileName, string contentType, byte[] content)
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(part, "files", fileName);
    }

    private static int CountStoredFiles() =>
        Directory.Exists(StorageRoot) ? Directory.EnumerateFiles(StorageRoot, "*", SearchOption.AllDirectories).Count() : 0;
}
