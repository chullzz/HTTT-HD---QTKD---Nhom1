namespace Qtkd.Api.System;

public class SystemAuditLog
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public Guid? CustomerAccountId { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public string? EntityCode { get; set; }
    public string? StatusBefore { get; set; }
    public string? StatusAfter { get; set; }
    public string? ChangesJson { get; set; } // JSONB
    public string? Note { get; set; }
    public string? IpAddress { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
