namespace Qtkd.Api.System;

public class CustomerAccount
{
    public Guid Id { get; set; }
    public required string Email { get; set; }
    public required string PasswordHash { get; set; }
    public required string CompanyName { get; set; }
    public required string TaxCode { get; set; }
    public string? Phone { get; set; }
    public required string ContactName { get; set; }
    public Guid? CustomerId { get; set; }
    public string Status { get; set; } = "PendingVerification";
    public string? ActivationTokenHash { get; set; }
    public DateTimeOffset? ActivationExpiresAt { get; set; }
    public bool MustChangePassword { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}
