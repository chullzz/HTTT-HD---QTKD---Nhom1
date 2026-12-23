namespace Qtkd.Api.Signing;

public static class SigningModule
{
    public static IServiceCollection AddSigningModule(this IServiceCollection services)
    {
        services.AddScoped<IEsignProvider, MockEsignProvider>();
        services.AddScoped<EsignService>();
        services.AddScoped<InternalSigningService>();
        services.AddScoped<ContractSigningService>();
        services.AddSingleton<CustomerSigningOtpStore>();
        services.AddScoped<CustomerSigningLinkTokenService>();
        services.AddScoped<CustomerSigningService>();
        services.AddScoped<ISigningNotificationDispatcher, DatabaseSigningNotificationDispatcher>();
        services.AddScoped<SigningOutboxProcessor>();
        services.AddHostedService<SigningOutboxWorker>();
        return services;
    }
}
