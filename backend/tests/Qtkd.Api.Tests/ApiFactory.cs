using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Tests.Approvals;

namespace Qtkd.Api.Tests;

/// <summary>
/// Chạy toàn bộ API trong bộ nhớ, trên một database PostgreSQL THẬT dành riêng cho test
/// (constitution, nguyên tắc VII). Database được xóa và tạo lại từ migration mỗi lần chạy bộ test.
/// Connection string lấy từ biến môi trường <c>ConnectionStrings__Test</c> (backend/.env hoặc CI).
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _connectionString;

    public ApiFactory()
    {
        DotNetEnv.Env.NoClobber().TraversePath().Load();
        _connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Test")
            ?? throw new InvalidOperationException(
                "Thiếu biến môi trường ConnectionStrings__Test. Thêm vào backend/.env (xem backend/.env.example).");
    }

    protected virtual bool UseRealContractApprovalHandler => false;

    /// <summary>Loại hồ sơ giả đã cắm vào module Phê duyệt cho test tích hợp (TASK-14).</summary>
    public FakeApprovalHandler ContractHandler { get; } = new(ApprovalSeed.ContractDocumentType);

    /// <summary>Loại hồ sơ giả thứ hai, dùng cho trường hợp Quy trình không còn Người duyệt nào.</summary>
    public FakeApprovalHandler NoApproverHandler { get; } = new("ContractWithoutApprovers");

    public HttpClient CreateClientAs(Guid userId)
    {
        var client = CreateClient();
        var user = IdentitySeed.Users.All.FirstOrDefault(u => u.Id == userId);
        string token;
        if (user != null)
        {
            var deptCode = IdentitySeed.Departments.All.FirstOrDefault(d => d.Id == user.DepartmentId)?.Code ?? "KINH_DOANH";
            var roleCode = IdentitySeed.Roles.All.FirstOrDefault(r => r.Id == user.RoleId)?.Code ?? "NV_KINH_DOANH";
            token = TokenService.CreateTestToken(user.Id, user.FullName, deptCode, roleCode);
        }
        else
        {
            token = TokenService.CreateTestToken(userId, "Test User", "KINH_DOANH", "NV_KINH_DOANH");
        }
        client.DefaultRequestHeaders.Authorization = new global::System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.ConfigureServices(services =>
        {
            var contractRegistration = services.FirstOrDefault(
                descriptor => descriptor.ServiceType == typeof(IDocumentApprovalHandler)
                    && descriptor.ImplementationType == typeof(ContractApprovalHandler));
            if (contractRegistration is not null)
            {
                services.Remove(contractRegistration);
            }

            services.RemoveAll<ContractApprovalHandler>();
            services.AddScoped<ContractApprovalHandler>();
            services.AddScoped<IDocumentApprovalHandler>(sp =>
                UseRealContractApprovalHandler
                    ? sp.GetRequiredService<ContractApprovalHandler>()
                    : ContractHandler);
            services.AddSingleton<IDocumentApprovalHandler>(NoApproverHandler);
        });
    }

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connectionString).Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.EnsureDeletedAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            // ApiFactory và RealContractApiFactory cùng khởi tạo song song: cả hai thấy database còn tồn tại,
            // bên đến sau DROP thì database đã bị bên kia xóa. Mục đích là database không còn, nên bỏ qua.
        }
        // Migration và seed được áp khi API khởi động (Program.cs, môi trường Development).
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>, ICollectionFixture<RealContractApiFactory>
{
    public const string Name = "Api";
}

public sealed class RealContractApiFactory : ApiFactory
{
    protected override bool UseRealContractApprovalHandler => true;
}
