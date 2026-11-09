namespace Qtkd.Api.System;

public class EsignSession
{
    public Guid Id { get; set; }
    public required string DocumentType { get; set; } // Contract | Addendum | PaymentSheet
    public Guid DocumentId { get; set; }
    public required string PdfFilePath { get; set; }
    public required string PdfHash { get; set; }
    public string? ExternalTransactionId { get; set; }
    public required string IdempotencyKey { get; set; }
    public string Status { get; set; } = "PendingSend";
    public string? FailureReason { get; set; }
    public int RetryCount { get; set; }
    public Guid? PreviousSessionId { get; set; }
    public string SignRounds { get; set; } = "[]"; // JSONB array
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}
