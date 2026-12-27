using Qtkd.Api.Attachments;

namespace Qtkd.Api.Operations;

/// <summary>Hằng số và DTO cho Đối soát sản lượng với Khách hàng và Khóa kỳ sản lượng (UC-36, UC-37, PB-38, PB-39, TASK-86).</summary>
public static class ProductionReconciliationRules
{
    public const string DueDaysConfigKey = "Operations:ReconciliationDueDays";
    public const int DefaultDueDays = 5;
    public const int MaxNoteLength = 2000;
}

public static class ReconciliationDecisions
{
    public const string Agreed = ReconciliationStatuses.Agreed;
    public const string Disputed = ReconciliationStatuses.Disputed;

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToLowerInvariant() switch
        {
            "agreed" => Agreed,
            "disputed" => Disputed,
            _ => null,
        };
    }
}

public record ReconciliationCustomerOption(
    Guid Id,
    string Code,
    string Name,
    string TaxCode);

public record ReconciliationContractOption(
    Guid Id,
    string Code,
    string Name,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    string Status);

public record ProductionReconciliationLookups(
    List<ReconciliationCustomerOption> Customers,
    List<ReconciliationContractOption> Contracts);

public record ProductionPeriodListItem(
    Guid Id,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    string PeriodName,
    string PeriodStart,
    string PeriodEnd,
    bool IsLocked,
    Guid? LockedBy,
    string? LockedByName,
    DateTimeOffset? LockedAt,
    string ReconciliationStatus,
    int StatementVersion,
    DateTimeOffset? ReconciliationSentAt,
    DateTimeOffset? ReconciliationDueAt,
    int VolumeCount,
    int ServiceCount,
    decimal TotalQuantity,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    int OpenWarningCount = 0,
    int TotalWarningCount = 0);

public record ProductionStatementSummaryLine(
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string Unit,
    decimal TotalQuantity,
    int VoucherCount);

public record ProductionStatementVolumeLine(
    Guid Id,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string OccurrenceDate,
    decimal Quantity,
    string Unit,
    string? DocumentNumber,
    string? DocumentDate,
    decimal? PreviousQuantity,
    string? AdjustmentReason,
    List<ProductionReconciliationAttachmentDto> Attachments);

public record ProductionReconciliationAttachmentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);

public record ProductionReconciliationLogEntry(
    string Action,
    string? ActorName,
    string? PreviousStatus,
    string? NewStatus,
    int? StatementVersion,
    string? Note,
    string? RequestCode,
    DateTimeOffset? At,
    List<ProductionReconciliationAttachmentDto> Attachments);

public record ProductionCustomerFeedbackSummary(
    Guid Id,
    string RequestCode,
    string FeedbackType,
    string? Reason,
    string Content,
    string Status,
    DateTimeOffset CreatedAt,
    List<ProductionReconciliationAttachmentDto> Attachments);

public record ProductionStatementDetail(
    Guid PeriodId,
    string PeriodName,
    string PeriodStart,
    string PeriodEnd,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    string ContractStatus,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    string CustomerTaxCode,
    string? CustomerAddress,
    bool IsLocked,
    Guid? LockedBy,
    string? LockedByName,
    DateTimeOffset? LockedAt,
    string ReconciliationStatus,
    int StatementVersion,
    DateTimeOffset? ReconciliationSentAt,
    DateTimeOffset? ReconciliationDueAt,
    int TotalVolumeRows,
    decimal TotalQuantity,
    List<ProductionStatementSummaryLine> SummaryLines,
    List<ProductionStatementVolumeLine> VolumeLines,
    List<ProductionReconciliationAttachmentDto> StatementAttachments,
    List<ProductionReconciliationAttachmentDto> ReconciliationAttachments,
    List<ProductionReconciliationLogEntry> ReconciliationHistory,
    List<ProductionCustomerFeedbackSummary> CustomerFeedbacks);

public record SendProductionReconciliationRequest(
    DateTimeOffset? DueAt = null,
    string? Note = null);

public class ManualProductionReconciliationFormRequest
{
    public string? Decision { get; set; }
    public string? Note { get; set; }
    public List<IFormFile> Files { get; set; } = [];
}

public record ProductionPeriodActionResult(
    ProductionStatementDetail Statement,
    int NotifiedCount);

public record ProductionPeriodAttachmentStream(
    Stream Stream,
    string ContentType,
    string FileName);
