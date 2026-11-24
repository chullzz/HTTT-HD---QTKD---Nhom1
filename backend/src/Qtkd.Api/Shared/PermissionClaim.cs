using System.Security.Claims;
using System.Text.Json;

namespace Qtkd.Api.Shared;

internal static class PermissionClaim
{
    public static Claim Create(string[] codes) =>
        new(AppClaimTypes.Permissions, JsonSerializer.Serialize(codes));

    public static string[] Read(ClaimsPrincipal principal) =>
        ReadCodes(principal.FindFirstValue(AppClaimTypes.Permissions));

    internal static string[] ReadCodes(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
