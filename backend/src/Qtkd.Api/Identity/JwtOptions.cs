using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Qtkd.Api.Identity;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "Qtkd.Api";

    public string Audience { get; set; } = "Qtkd.App";

    // Khóa ký mặc định an toàn cho môi trường test/dev (256-bit).
    public string Key { get; set; } = "ABCLogistics_Qtkd_Super_Secret_Jwt_Signing_Key_2026_Secure_Key!"; // gitleaks:allow

    public int AccessTokenLifetimeMinutes { get; set; } = 60;

    public int RefreshTokenLifetimeDays { get; set; } = 7;

    public SymmetricSecurityKey SecurityKey => new(Encoding.UTF8.GetBytes(Key));
}
