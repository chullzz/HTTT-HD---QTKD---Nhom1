using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Shared;

namespace Qtkd.Api.System;

public static class SystemModule
{
    public static IServiceCollection AddSystemModule(
        this IServiceCollection services,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AuditLogInterceptor>();
        services.AddScoped<IDevBusinessSeeder, EsignDevSeed>();
        services.AddScoped<IDevBusinessSeeder, CustomerRequestDevSeed>();
        services.AddScoped<IDevBusinessSeeder, NotificationDevSeed>();

        var outboxOptions = new OutboxOptions();
        configuration.GetSection(OutboxOptions.SectionName).Bind(outboxOptions);
        outboxOptions.Validate();

        services.Configure<OutboxOptions>(opt =>
        {
            opt.MaxRetries = outboxOptions.MaxRetries;
            opt.InitialRetryDelaySeconds = outboxOptions.InitialRetryDelaySeconds;
            opt.BackoffMultiplier = outboxOptions.BackoffMultiplier;
            opt.MaxRetryDelaySeconds = outboxOptions.MaxRetryDelaySeconds;
            opt.PollingIntervalSeconds = outboxOptions.PollingIntervalSeconds;
            opt.BatchSize = outboxOptions.BatchSize;
            opt.LeaseDurationSeconds = outboxOptions.LeaseDurationSeconds;
            opt.WorkerEnabled = outboxOptions.WorkerEnabled;
        });

        var webhookOptions = new EsignMockWebhookOptions();
        configuration.GetSection(EsignMockWebhookOptions.SectionName).Bind(webhookOptions);
        webhookOptions.Validate();
        webhookOptions.SigningKey = ResolveMockWebhookSigningKey(webhookOptions.SigningKey, webhookOptions.Enabled, environment);

        services.Configure<EsignMockWebhookOptions>(opt =>
        {
            opt.Enabled = webhookOptions.Enabled;
            opt.CallbackPath = webhookOptions.CallbackPath;
            opt.SignatureHeader = webhookOptions.SignatureHeader;
            opt.SigningKey = webhookOptions.SigningKey;
            opt.SimulatedDelayMs = webhookOptions.SimulatedDelayMs;
            opt.TimeoutSeconds = webhookOptions.TimeoutSeconds;
        });

        return services;
    }

    /// <summary>
    /// Khóa ký HMAC-SHA256 cho mock webhook đọc từ cấu hình (<c>Esign__MockWebhook__SigningKey</c>),
    /// không hardcode bí mật trong source. Khi chạy Development và để trống, tự sinh khóa ngẫu nhiên
    /// dùng trong vòng đời tiến trình để tránh lộ bí mật qua gitleaks.
    /// </summary>
    private static string ResolveMockWebhookSigningKey(
        string? configuredKey,
        bool mockWebhookEnabled,
        IHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(configuredKey))
        {
            if (configuredKey.Length < EsignMockWebhookOptions.MinimumSigningKeyLength)
            {
                throw new InvalidOperationException(
                    $"Esign:MockWebhook:SigningKey phải dài ít nhất {EsignMockWebhookOptions.MinimumSigningKeyLength} ký tự.");
            }

            return configuredKey;
        }

        if (environment.IsDevelopment() && mockWebhookEnabled)
        {
            return Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        }

        return string.Empty;
    }
}
