using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Scalar.AspNetCore;

// Nạp backend/.env (nếu có) thành biến môi trường. Biến môi trường thật đã đặt sẵn (CI) được giữ nguyên.
DotNetEnv.Env.NoClobber().TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Đọc connection string lúc tạo DbContext (không đọc sớm) để test có thể thay database.
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString("Default")));

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

if (builder.Environment.IsDevelopment())
{
    // Đăng nhập giả Sprint 1. Môi trường khác chưa có cách đăng nhập nào cho tới PB-07 (Sprint 2).
    builder.Services.AddAuthentication(DevUserAuthenticationHandler.SchemeName)
        .AddScheme<AuthenticationSchemeOptions, DevUserAuthenticationHandler>(
            DevUserAuthenticationHandler.SchemeName, configureOptions: null);
}
else
{
    builder.Services.AddAuthentication();
}

// Mặc định mọi endpoint đều yêu cầu đăng nhập; endpoint công khai phải ghi rõ [AllowAnonymous].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();

    // Development: tự áp migration và seed lúc khởi động (ADR 0002).
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
