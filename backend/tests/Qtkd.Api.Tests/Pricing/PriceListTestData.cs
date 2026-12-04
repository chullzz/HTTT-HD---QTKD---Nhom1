using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Pricing;

internal static class PriceListTestData
{
    public static Contract Contract(Guid customerId) => new()
    {
        Id = Guid.NewGuid(),
        Code = "HD-" + Guid.NewGuid().ToString("N"),
        CustomerId = customerId,
        Name = "Pricing contract",
        DocumentTypeId = DocumentTypeSeed.Contract.Id,
        Status = ContractStatus.Approved,
        EffectiveDate = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
        ExpiryDate = new DateTimeOffset(2040, 12, 31, 0, 0, 0, TimeSpan.Zero),
        CreatedBy = IdentitySeed.Users.MinhAnh.Id,
    };

    public static async Task<Guid?> ContractId(ApiFactory api, Guid customerId)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>()
            .Where(contract => contract.CustomerId == customerId && contract.Name == "Pricing contract")
            .Select(contract => (Guid?)contract.Id).SingleOrDefaultAsync();
    }
}
