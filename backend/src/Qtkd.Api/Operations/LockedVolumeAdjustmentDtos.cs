namespace Qtkd.Api.Operations;

/// <summary>Bảng thanh toán đã lập từ kỳ và cách Kế toán xử lý sau khi sản lượng đổi (UC-46 A3a, PAY-05).</summary>
public sealed record AffectedPaymentSheet(Guid Id, string Code, string Status, string RequiredAction);

/// <summary>Giá trị của <see cref="AffectedPaymentSheet.RequiredAction"/>.</summary>
public static class AffectedPaymentSheetActions
{
    /// <summary>Bảng chưa duyệt: Kế toán tính lại sau khi Khách hàng đồng ý lại.</summary>
    public const string Recalculate = "Recalculate";

    /// <summary>Bảng đã duyệt hoặc đã ký: không sửa trực tiếp, lập Hồ sơ điều chỉnh / hủy (UC-43).</summary>
    public const string CreateAdjustment = "CreateAdjustment";

    /// <summary>Bảng đang ký: hủy phiên ký thì bảng về Yêu cầu sửa (PAY-07), sau đó Kế toán tính lại.</summary>
    public const string CancelSigning = "CancelSigning";

    /// <summary>Bảng gốc đang có Hồ sơ điều chỉnh / hủy chưa kết thúc: xử lý xong hồ sơ đó trước (UC-43).</summary>
    public const string ResolveOpenAdjustment = "ResolveOpenAdjustment";

    /// <summary>Bảng điều chỉnh đã duyệt hoặc đã ký: hệ thống chưa hỗ trợ điều chỉnh tiếp.</summary>
    public const string ReviewAdjustmentSheet = "ReviewAdjustmentSheet";

    /// <summary>Bảng đã phát hành: hệ thống chưa hỗ trợ lập Hồ sơ điều chỉnh / hủy.</summary>
    public const string ContactAccounting = "ContactAccounting";
}

public sealed record LockedVolumeAdjustmentContext(
    Guid VolumeId,
    Guid PeriodId,
    string PeriodName,
    string ContractCode,
    string ReconciliationStatus,
    string ServiceCode,
    string ServiceName,
    string OccurrenceDate,
    string? DocumentNumber,
    string Unit,
    decimal Quantity,
    decimal? PreviousQuantity,
    string? AdjustmentReason,
    string? AdjustedByName,
    DateTimeOffset? AdjustedAt,
    IReadOnlyList<AffectedPaymentSheet> PaymentSheets);

/// <param name="ExpectedQuantity">Số lượng người dùng đang thấy; khác số hiện tại thì trả 409 để tải lại.</param>
/// <param name="AcknowledgePaymentSheets">Đã xem cảnh báo kỳ dùng để lập Bảng thanh toán và chọn tiếp tục (UC-46 A3a).</param>
public sealed record AdjustLockedVolumeRequest(
    decimal? NewQuantity,
    string? Reason,
    decimal? ExpectedQuantity,
    bool AcknowledgePaymentSheets = false);

public sealed record AdjustLockedVolumeResult(
    Guid VolumeId,
    decimal PreviousQuantity,
    decimal Quantity,
    string AdjustmentReason,
    Guid AdjustedBy,
    DateTimeOffset AdjustedAt,
    bool PeriodIsLocked,
    string ReconciliationStatus,
    int NotifiedUsers,
    IReadOnlyList<AffectedPaymentSheet> PaymentSheets);
