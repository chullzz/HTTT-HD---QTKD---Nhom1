namespace Qtkd.Api.Operations;

/// <summary>
/// Hằng số cấu hình và quy tắc kiểm tra tính hợp lệ dữ liệu Sản lượng (UC-35, PB-37, TASK-85).
/// Thiết kế: docs/sequence-diagram/uc-35-validate-production-volume.md.
/// </summary>
public static class ProductionValidationRules
{
    public const string AbnormalThresholdConfigKey = "Operations:AbnormalVolumeThresholdPercent";
    public const decimal DefaultAbnormalThresholdPercent = 50m;
    public const int MaxAcknowledgeNoteLength = 1000;
}

public static class ProductionWarningTypes
{
    public const string DuplicateDocumentNumber = "DuplicateDocumentNumber";
    public const string OutOfContractTerm = "OutOfContractTerm";
    public const string ServiceOutOfScope = "ServiceOutOfScope";
    public const string AbnormalQuantity = "AbnormalQuantity";

    public static readonly IReadOnlyList<string> All =
    [
        DuplicateDocumentNumber,
        OutOfContractTerm,
        ServiceOutOfScope,
        AbnormalQuantity,
    ];
}

public static class ProductionWarningStatuses
{
    public const string Open = "Open";
    public const string Acknowledged = "Acknowledged";
}

public record ProductionWarningItem(
    Guid Id,
    string WarningType,
    string Severity,
    string Status,
    string Fingerprint,
    Guid VolumeId,
    List<Guid> RelatedVolumeIds,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string OccurrenceDate,
    decimal Quantity,
    string Unit,
    string? DocumentNumber,
    string Title,
    string Detail,
    decimal? PreviousServiceTotal,
    decimal? CurrentServiceTotal,
    decimal? DeviationPercent,
    decimal? ThresholdPercent,
    string? PreviousPeriodName,
    DateTimeOffset DetectedAt,
    string? AcknowledgedNote,
    Guid? AcknowledgedBy,
    string? AcknowledgedByName,
    DateTimeOffset? AcknowledgedAt);

public record ProductionValidationResult(
    Guid PeriodId,
    string PeriodName,
    string PeriodStart,
    string PeriodEnd,
    Guid ContractId,
    string ContractCode,
    string EffectiveContractStart,
    string EffectiveContractEnd,
    List<string> ActiveAddendumCodes,
    bool IsLocked,
    bool IsEmpty,
    bool HasValidated,
    bool IsStale,
    DateTimeOffset? LastValidatedAt,
    int TotalVolumeRows,
    decimal AbnormalThresholdPercent,
    Guid? PreviousPeriodId,
    string? PreviousPeriodName,
    int TotalWarnings,
    int OpenWarnings,
    int AcknowledgedWarnings,
    string SummaryMessage,
    List<ProductionWarningItem> Warnings);

public record AcknowledgeProductionWarningRequest(string? Note);
