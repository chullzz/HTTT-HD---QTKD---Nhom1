using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Qtkd.Api.Identity;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "Qtkd.Api";

    public string Audience { get; set; } = "Qtkd.App";

    /// <summary>Độ dài tối thiểu của khóa ký HMAC-SHA256 (256 bit).</summary>
    public const int MinimumKeyLength = 32;

    /// <summary>Khóa ký JWT, đọc từ cấu hình <c>Jwt__Key</c>. Không có giá trị mặc định trong source.</summary>
    public string Key { get; set; } = string.Empty;

    public int AccessTokenLifetimeMinutes { get; set; } = 60;

    public int RefreshTokenLifetimeDays { get; set; } = 7;

    public int RememberMeRefreshTokenLifetimeDays { get; set; } = 30;

    public SymmetricSecurityKey SecurityKey => new(Encoding.UTF8.GetBytes(Key));
}
