namespace Qtkd.Api.System;

public class UserSession
{
    public Guid Id { get; set; }
    public required string UserType { get; set; } // InternalUser | CustomerPortal
    public Guid? UserId { get; set; }
    public Guid? CustomerAccountId { get; set; }
    public required string AccessTokenHash { get; set; }
    public required string RefreshTokenHash { get; set; }
    public string? IpAddress { get; set; }
    public bool IsRevoked { get; set; }
    public bool RememberMe { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
