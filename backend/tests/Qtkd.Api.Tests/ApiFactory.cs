using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Tests.Approvals;

namespace Qtkd.Api.Tests;

/// <summary>
/// Chạy toàn bộ API trong bộ nhớ, trên một database PostgreSQL THẬT dành riêng cho test
/// (constitution, nguyên tắc VII). Database được xóa và tạo lại từ migration mỗi lần chạy bộ test.
/// Connection string lấy từ biến môi trường <c>ConnectionStrings__Test</c> (backend/.env hoặc CI).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _connectionString;

    public ApiFactory()
    {
        DotNetEnv.Env.NoClobber().TraversePath().Load();
        _connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Test")
            ?? throw new InvalidOperationException(
                "Thiếu biến môi trường ConnectionStrings__Test. Thêm vào backend/.env (xem backend/.env.example).");
    }

    /// <summary>Loại hồ sơ giả đã cắm vào module Phê duyệt cho test tích hợp (TASK-14).</summary>
    public FakeApprovalHandler ContractHandler { get; } = new(ApprovalSeed.ContractDocumentType);

    /// <summary>Loại hồ sơ giả thứ hai, dùng cho trường hợp Quy trình không còn Người duyệt nào.</summary>
    public FakeApprovalHandler NoApproverHandler { get; } = new("ContractWithoutApprovers");

    public HttpClient CreateClientAs(Guid userId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(DevUserAuthenticationHandler.HeaderName, userId.ToString());
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IDocumentApprovalHandler>(ContractHandler);
            services.AddSingleton<IDocumentApprovalHandler>(NoApproverHandler);
        });
    }

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureDeletedAsync();
        // Migration và seed được áp khi API khởi động (Program.cs, môi trường Development).
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api";
}
