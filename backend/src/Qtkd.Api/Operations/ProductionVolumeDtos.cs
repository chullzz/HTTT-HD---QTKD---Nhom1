namespace Qtkd.Api.Operations;

/// <summary>Hằng số dùng chung cho Ghi nhận sản lượng (UC-33, PB-35).</summary>
public static class ProductionVolumeRules
{
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>Định dạng ngày chấp nhận trong tệp Excel khi ô ngày được gõ dưới dạng chữ.</summary>
    public static readonly string[] AcceptedDateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy"];

    public const int MaxDocumentNumberLength = 100;

    public const int MaxPeriodNameLength = 100;

    /// <summary>Số dòng dữ liệu tối đa của một tệp Excel (không tính dòng tiêu đề).</summary>
    public const int MaxImportRows = 2000;

    public const long MaxImportFileBytes = 10 * 1024 * 1024;

    public const string ExcelExtension = ".xlsx";

    /// <summary>Quantity lưu decimal(18,4): tối đa 4 chữ số thập phân và nhỏ hơn 10^14.</summary>
    public const int QuantityScale = 4;

    public const decimal QuantityLimit = 100_000_000_000_000m;
}

/// <summary>Trạng thái đối soát Kỳ sản lượng (CONTEXT.md, mục Sản lượng).</summary>
public static class ReconciliationStatuses
{
    public const string PendingReconciliation = "PendingReconciliation";
    public const string PendingCustomerReconciliation = "PendingCustomerReconciliation";
    public const string Agreed = "Agreed";
    public const string Disputed = "Disputed";
    public const string PendingReReconciliation = "PendingReReconciliation";

    /// <summary>Bổ sung sản lượng ở hai trạng thái này thì bản kê đối soát cũ bị hủy (UC-33 A8).</summary>
    public static bool IsResetBySupplement(string status) => status is PendingCustomerReconciliation or Agreed;
}

public record ProductionContractOption(
    Guid Id, string Code, string Name, string CustomerName, string EffectiveDate, string ExpiryDate);

public record ProductionLookups(List<ProductionContractOption> Contracts);

public record ProductionServiceOption(Guid Id, string Code, string Name, string Unit, bool InPriceList);

public record ProductionPeriodContext(
    Guid ContractId,
    string ContractCode,
    string PeriodName,
    string PeriodStart,
    string PeriodEnd,
    string ContractEffectiveDate,
    string ContractExpiryDate,
    Guid? PeriodId,
    bool IsLocked,
    string ReconciliationStatus,
    List<ProductionServiceOption> Services);

public record ProductionAttachmentInfo(Guid Id, string FileName, long SizeBytes);

public record ProductionVolumeItem(
    Guid Id,
    Guid PeriodId,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string OccurrenceDate,
    decimal Quantity,
    string Unit,
    string? DocumentNumber,
    string? DocumentDate,
    List<ProductionAttachmentInfo> Attachments,
    DateTimeOffset CreatedAt,
    decimal? PreviousQuantity = null,
    string? AdjustmentReason = null,
    Guid? AdjustedBy = null,
    DateTimeOffset? AdjustedAt = null);

public record ProductionVolumeDetailDto(
    Guid Id,
    Guid PeriodId,
    Guid ContractId,
    string ContractCode,
    string PeriodName,
    string PeriodStart,
    string PeriodEnd,
    bool IsLocked,
    string ReconciliationStatus,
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
    Guid? AdjustedBy,
    DateTimeOffset? AdjustedAt,
    List<ProductionAttachmentInfo> Attachments,
    DateTimeOffset CreatedAt);

public record AdjustVolumeResult(
    ProductionVolumeItem Volume,
    bool ReconciliationReset,
    string ReconciliationStatus,
    string Message);

/// <summary>Kết quả ghi nhận một dòng sản lượng nhập tay.</summary>
public record RecordVolumeResult(
    ProductionVolumeItem Volume,
    bool ReconciliationReset,
    string ReconciliationStatus);

/// <summary>Một dòng hợp lệ (xem trước) hoặc gửi lại khi xác nhận lưu.</summary>
public record ImportRowItem(
    int RowNumber,
    string? ServiceCode,
    string? ServiceName,
    string? Unit,
    string? OccurrenceDate,
    decimal? Quantity,
    string? DocumentNumber,
    string? DocumentDate);

public record ImportRowError(int RowNumber, string Field, string Message);

public record ImportPreviewResult(
    int TotalRows,
    int ValidCount,
    int ErrorCount,
    List<ImportRowItem> ValidRows,
    List<ImportRowError> ErrorRows);

public record ImportResult(
    Guid PeriodId,
    int SavedCount,
    int SkippedErrorCount,
    List<ImportRowError> ErrorRows,
    bool ReconciliationReset,
    string ReconciliationStatus);

public class RecordVolumeRequest
{
    public string? ContractId { get; set; }
    public string? PeriodName { get; set; }
    public string? PeriodStart { get; set; }
    public string? PeriodEnd { get; set; }
    public string? ServiceId { get; set; }
    public string? OccurrenceDate { get; set; }
    public string? Quantity { get; set; }
    public string? DocumentNumber { get; set; }
    public string? DocumentDate { get; set; }
    public List<IFormFile> Files { get; set; } = [];
}

public class ImportPreviewRequest
{
    public string? ContractId { get; set; }
    public string? PeriodStart { get; set; }
    public string? PeriodEnd { get; set; }
    public IFormFile? File { get; set; }
}

public class ImportConfirmRequest
{
    public string? ContractId { get; set; }
    public string? PeriodName { get; set; }
    public string? PeriodStart { get; set; }
    public string? PeriodEnd { get; set; }
    public string? FileName { get; set; }

    /// <summary>Số dòng lỗi người dùng đã thấy ở bước xem trước và chọn bỏ qua (chỉ để ghi nhật ký và báo kết quả).</summary>
    public int? SkippedRowCount { get; set; }

    public List<ImportRowItem>? Rows { get; set; }
}
