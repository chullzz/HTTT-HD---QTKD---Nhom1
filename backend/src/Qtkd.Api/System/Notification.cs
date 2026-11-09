namespace Qtkd.Api.System;

public class Notification
{
    public Guid Id { get; set; }
    public Guid? RecipientUserId { get; set; }
    public Guid? RecipientCustomerAccountId { get; set; }
    public required string Title { get; set; }
    public required string Message { get; set; }
    public required string NotificationType { get; set; }
    public string? RelatedEntityType { get; set; }
    public Guid? RelatedEntityId { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
