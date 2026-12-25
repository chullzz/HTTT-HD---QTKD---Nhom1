using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Attachments;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Operations;

/// <summary>
/// API Kiểm tra tính hợp lệ dữ liệu sản lượng, Xuất bảng kê chi tiết sản lượng, Đối soát ý kiến Khách hàng
/// và Trưởng phòng Khai thác Khóa kỳ sản lượng (UC-35, UC-36, UC-37, PB-37, PB-38, PB-39, PAY-02, TASK-85, TASK-86).
/// </summary>
[ApiController]
[Route("api/v1/production-periods")]
public class ProductionPeriodsController(
    ProductionReconciliationOperations operations,
    ProductionValidationOperations validationOperations) : ControllerBase
{
    private const long MaxEvidenceRequestBytes =
        (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);

    /// <summary>Danh sách Khách hàng và Hợp đồng để lọc Kỳ sản lượng và xuất bảng kê.</summary>
    [HttpGet("lookups")]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<ActionResult<ProductionReconciliationLookups>> Lookups(CancellationToken cancellationToken) =>
        Ok(await operations.LookupsAsync(cancellationToken));

    /// <summary>Danh sách Kỳ sản lượng theo Khách hàng, Hợp đồng, trạng thái đối soát và trạng thái khóa.</summary>
    [HttpGet]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<ActionResult<List<ProductionPeriodListItem>>> List(
        [FromQuery] Guid? customerId = null,
        [FromQuery] Guid? contractId = null,
        [FromQuery] string? reconciliationStatus = null,
        [FromQuery] bool? isLocked = null,
        [FromQuery] string? q = null,
        CancellationToken cancellationToken = default) =>
        Ok(await operations.ListPeriodsAsync(customerId, contractId, reconciliationStatus, isLocked, q, cancellationToken));

    /// <summary>Chi tiết Kỳ sản lượng và tổng hợp bảng kê đối soát (UC-37 bước 1–2).</summary>
    [HttpGet("{periodId:guid}")]
    [RequirePermission(Permissions.VolumeView)]
    public Task<IActionResult> Detail(Guid periodId, CancellationToken cancellationToken) =>
        StatementPreview(periodId, cancellationToken);

    /// <summary>Bảng tổng hợp và chi tiết sản lượng thực tế trong kỳ của Hợp đồng (UC-36 bước 1–2).</summary>
    [HttpGet("{periodId:guid}/statement-preview")]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<IActionResult> StatementPreview(Guid periodId, CancellationToken cancellationToken)
    {
        var detail = await operations.GetStatementDetailAsync(periodId, cancellationToken);
        return detail is null
            ? NotFound(new ProblemDetails
            {
                Title = "Kỳ sản lượng không tồn tại",
                Detail = "Không tìm thấy kỳ sản lượng đã chọn.",
                Status = StatusCodes.Status404NotFound,
            })
            : Ok(detail);
    }

    /// <summary>Xuất bảng kê chi tiết sản lượng theo Khách hàng và Kỳ ra tệp PDF (PB-38, UC-36).</summary>
    [HttpGet("{periodId:guid}/export-pdf")]
    [RequirePermission(Permissions.VolumeReconcile)]
    public async Task<IActionResult> ExportPdf(Guid periodId, CancellationToken cancellationToken)
    {
        var outcome = await operations.ExportStatementAsync(
            periodId,
            asExcel: false,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return outcome.Failure ?? File(outcome.Data.Bytes, outcome.Data.ContentType, outcome.Data.FileName);
    }

    /// <summary>Xuất bảng kê chi tiết sản lượng theo Khách hàng và Kỳ ra tệp Excel (PB-38, UC-36).</summary>
    [HttpGet("{periodId:guid}/export-excel")]
    [RequirePermission(Permissions.VolumeReconcile)]
    public async Task<IActionResult> ExportExcel(Guid periodId, CancellationToken cancellationToken)
    {
        var outcome = await operations.ExportStatementAsync(
            periodId,
            asExcel: true,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return outcome.Failure ?? File(outcome.Data.Bytes, outcome.Data.ContentType, outcome.Data.FileName);
    }

    /// <summary>Tải tệp bản kê, tệp xác nhận đối soát hoặc tệp chứng từ thuộc Kỳ sản lượng.</summary>
    [HttpGet("{periodId:guid}/attachments/{attachmentId:guid}")]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<IActionResult> DownloadAttachment(
        Guid periodId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var outcome = await operations.OpenAttachmentAsync(periodId, attachmentId, cancellationToken);
        if (outcome.Failure is not null)
        {
            return outcome.Failure;
        }

        return File(outcome.Data!.Stream, outcome.Data.ContentType, outcome.Data.FileName, enableRangeProcessing: true);
    }

    /// <summary>Khởi tạo bản kê sản lượng và gửi yêu cầu đối soát tới Cổng khách hàng (UC-36 bước 3–4).</summary>
    [HttpPost("{periodId:guid}/reconcile")]
    [RequirePermission(Permissions.VolumeReconcile)]
    public async Task<IActionResult> SendReconciliation(
        Guid periodId,
        [FromBody] SendProductionReconciliationRequest? request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var outcome = await operations.SendReconciliationAsync(
            periodId,
            request ?? new SendProductionReconciliationRequest(),
            idempotencyKey,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return outcome.Failure ?? Ok(outcome.Data);
    }

    /// <summary>Ghi nhận ý kiến Khách hàng Đồng ý hoặc Báo sai (kèm ghi chú và tệp xác nhận/minh chứng, PB-38, UC-36 A5b).</summary>
    [HttpPost("{periodId:guid}/reconcile-manual")]
    [RequirePermission(Permissions.VolumeReconcile)]
    [RequestSizeLimit(MaxEvidenceRequestBytes)]
    public async Task<IActionResult> RecordManualReconciliation(
        Guid periodId,
        [FromForm] ManualProductionReconciliationFormRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var outcome = await operations.RecordManualReconciliationAsync(
            periodId,
            request,
            idempotencyKey,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return outcome.Failure ?? Ok(outcome.Data);
    }

    /// <summary>Trưởng phòng Khai thác chốt số liệu và Khóa kỳ sản lượng, thông báo cho Kế toán (PB-39, UC-37, PAY-02).</summary>
    [HttpPost("{periodId:guid}/lock")]
    [RequirePermission(Permissions.VolumeLock)]
    public async Task<IActionResult> LockPeriod(
        Guid periodId,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var outcome = await operations.LockPeriodAsync(
            periodId,
            idempotencyKey,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return outcome.Failure ?? Ok(outcome.Data);
    }

    /// <summary>Xem danh sách cảnh báo tính hợp lệ số liệu sản lượng hiện có của Kỳ sản lượng (UC-35, PB-37, TASK-85).</summary>
    [HttpGet("{periodId:guid}/warnings")]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<IActionResult> GetWarnings(Guid periodId, CancellationToken cancellationToken)
    {
        var outcome = await validationOperations.GetWarningsAsync(periodId, cancellationToken);
        return outcome.Failure ?? Ok(outcome.Data);
    }

    /// <summary>
    /// Chạy thuật toán kiểm tra tính hợp lệ dữ liệu sản lượng trong Kỳ sản lượng:
    /// trùng chứng từ, ngoài thời hạn Hợp đồng (gồm Phụ lục Hiệu lực), Dịch vụ ngoài phạm vi Hợp đồng / Bảng giá,
    /// và khối lượng biến động bất thường so với kỳ trước (UC-35, PB-37, TASK-85).
    /// </summary>
    [HttpPost("{periodId:guid}/validate")]
    [Authorize]
    public async Task<IActionResult> ValidatePeriod(Guid periodId, CancellationToken cancellationToken)
    {
        var outcome = await validationOperations.ValidatePeriodAsync(
            periodId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return outcome.Failure ?? Ok(outcome.Data);
    }

    /// <summary>Xác nhận đã xem xét một cảnh báo sản lượng kèm ghi chú bắt buộc (UC-35 bước 6–7, A6b, A6c).</summary>
    [HttpPost("{periodId:guid}/warnings/{warningId:guid}/acknowledge")]
    [Authorize]
    public async Task<IActionResult> AcknowledgeWarning(
        Guid periodId,
        Guid warningId,
        [FromBody] AcknowledgeProductionWarningRequest? request,
        CancellationToken cancellationToken)
    {
        var outcome = await validationOperations.AcknowledgeWarningAsync(
            periodId,
            warningId,
            request,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return outcome.Failure ?? Ok(outcome.Data);
    }
}
