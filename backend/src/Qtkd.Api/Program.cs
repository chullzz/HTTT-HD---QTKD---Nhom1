using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;
using Scalar.AspNetCore;

// Nạp backend/.env (nếu có) thành biến môi trường. Biến môi trường thật đã đặt sẵn (CI) được giữ nguyên.
DotNetEnv.Env.NoClobber().TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Đọc connection string lúc tạo DbContext (không đọc sớm) để test có thể thay database.
// Bảng và cột đặt tên snake_case (users, department_id) để viết SQL không cần dấu nháy kép.
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString("Default"))
        .UseSnakeCaseNamingConvention()
        .AddInterceptors(services.GetRequiredService<AuditLogInterceptor>()));

// Mặc định mọi endpoint đều yêu cầu đăng nhập; endpoint công khai phải ghi rõ [AllowAnonymous].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Module nghiệp vụ: mỗi module một dòng, thêm module mới thì thêm dòng ở cuối danh sách.
builder.Services.AddIdentityModule(builder.Environment, builder.Configuration);
builder.Services.AddApprovalsModule();
builder.Services.AddCustomersModule();
builder.Services.AddAttachmentsModule();
builder.Services.AddContractsModule();
builder.Services.AddPricingModule();
builder.Services.AddSystemModule(builder.Environment, builder.Configuration);
builder.Services.AddCustomerPortalModule();
builder.Services.AddSigningModule();
builder.Services.AddOperationsModule();
builder.Services.AddBillingModule();
builder.Services.AddScoped<DevBusinessSeedRunner>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();

    // Development: tự áp migration và nạp dữ liệu nghiệp vụ mẫu lúc khởi động (ADR 0002, TASK-102).
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
    await scope.ServiceProvider.GetRequiredService<DevBusinessSeedRunner>().RunAsync();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
