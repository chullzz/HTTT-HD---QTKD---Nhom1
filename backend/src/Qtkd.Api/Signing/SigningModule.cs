namespace Qtkd.Api.Signing;

public static class SigningModule
{
    public static IServiceCollection AddSigningModule(this IServiceCollection services)
    {
        services.AddScoped<IEsignProvider, MockEsignProvider>();
        services.AddScoped<EsignService>();
        services.AddScoped<InternalSigningService>();
        services.AddScoped<ContractSigningService>();
        return services;
    }
}
