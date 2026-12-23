using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Operations;

/// <summary>
/// Ghi nhận sản lượng thực tế theo Hợp đồng và Kỳ sản lượng (UC-33, PB-35, TASK-83): nhập tay hoặc import Excel.
/// Thiết kế: docs/sequence-diagram/uc-33-record-production-volume.md.
/// </summary>
[ApiController]
[Route("api/v1")]
public class ProductionVolumesController(
    AppDbContext db,
    ICurrentUser currentUser,
    IAttachmentStorage storage,
    ILogger<ProductionVolumesController> logger) : ControllerBase
{
    private const long MaxManualRequestBytes = (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);

    private const long MaxPreviewRequestBytes = ProductionVolumeRules.MaxImportFileBytes + (1024 * 1024);

    private static readonly JsonSerializerOptions ResultJson = new(JsonSerializerDefaults.Web);

    // ---------------------------------------------------------------- Tra cứu

    /// <summary>Hợp đồng gốc đang Hiệu lực để chọn trên biểu mẫu (UC-33 bước 1–2, tính cả Phụ lục Hiệu lực theo ADR 0014).</summary>
    [HttpGet("production-volumes/lookups")]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<ActionResult<ProductionLookups>> Lookups(CancellationToken cancellationToken)
    {
        var rows = await (
            from contract in db.Set<Contract>().AsNoTracking()
            join customer in db.Set<Customer>().AsNoTracking() on contract.CustomerId equals customer.Id
            where !contract.IsAddendum && contract.Status == ContractStatus.Active
                && contract.EffectiveDate != null && contract.ExpiryDate != null
            orderby contract.Code
            select new { Contract = contract, CustomerName = customer.Name })
            .ToListAsync(cancellationToken);

        var contractIds = rows.Select(r => r.Contract.Id).ToList();
        var activeAddenda = contractIds.Count > 0
            ? await db.Set<Contract>().AsNoTracking()
                .Where(a => a.IsAddendum
                    && a.ParentContractId != null
                    && contractIds.Contains(a.ParentContractId.Value)
                    && a.Status == ContractStatus.Active)
                .ToListAsync(cancellationToken)
            : [];

        var addendaByParent = activeAddenda
            .GroupBy(a => a.ParentContractId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        return new ProductionLookups(rows
            .Select(r =>
            {
                var term = ProductionVolumeDataValidator.ResolveEffectiveContractTerm(
                    r.Contract,
                    addendaByParent.GetValueOrDefault(r.Contract.Id) ?? []);
                return new ProductionContractOption(
                    r.Contract.Id,
                    r.Contract.Code,
                    r.Contract.Name,
                    r.CustomerName,
                    FormatDate(term.Start),
                    FormatDate(term.End));
            })
            .ToList());
    }

    /// <summary>
    /// Ngữ cảnh một Kỳ sản lượng của Hợp đồng: kiểm tra Hợp đồng còn Hiệu lực trong kỳ (400, UC-33 A4a),
    /// kỳ chưa khóa (409, A4b), rồi trả danh sách Dịch vụ cho biểu mẫu.
    /// </summary>
    [HttpGet("production-periods/context")]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<IActionResult> PeriodContext(
        [FromQuery] string? contractId, [FromQuery] string? periodStart, [FromQuery] string? periodEnd, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var input = ParsePeriod(contractId, periodStart, periodEnd, errors);
        if (input is null)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        var (term, failure) = await CheckContractAsync(input, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var (existing, periodFailure) = await CheckPeriodAsync(input, cancellationToken);
        if (periodFailure is not null)
        {
            return periodFailure;
        }

        var services = await LoadServicesAsync(cancellationToken);
        var inPriceList = await ServiceIdsInPriceListAsync(input, cancellationToken);
        var options = services
            .Where(s => s.Status == "Active")
            .Select(s => new ProductionServiceOption(s.Id, s.Code, s.Name, s.Unit, inPriceList.Contains(s.Id)))
            .OrderByDescending(s => s.InPriceList)
            .ThenBy(s => s.Code, StringComparer.Ordinal)
            .ToList();

        return Ok(new ProductionPeriodContext(
            input.ContractId,
            term!.Contract.Code,
            existing?.PeriodName ?? DefaultPeriodName(input),
            FormatDate(input.Start),
            FormatDate(input.End),
            FormatDate(term.Start),
            FormatDate(term.End),
            existing?.Id,
            existing?.IsLocked ?? false,
            existing?.ReconciliationStatus ?? ReconciliationStatuses.PendingReconciliation,
            options));
    }

    /// <summary>Sản lượng đã ghi nhận trong một Kỳ sản lượng (rỗng nếu kỳ chưa tồn tại).</summary>
    [HttpGet("production-volumes")]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<IActionResult> List(
        [FromQuery] string? contractId, [FromQuery] string? periodStart, [FromQuery] string? periodEnd, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var input = ParsePeriod(contractId, periodStart, periodEnd, errors);
        if (input is null)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        var period = await FindPeriodAsync(input, cancellationToken);
        if (period is null)
        {
            return Ok(new List<ProductionVolumeItem>());
        }

        var rows = await (
            from volume in db.Set<ProductionVolume>().AsNoTracking()
            join service in db.Set<Service>() on volume.ServiceId equals service.Id
            where volume.PeriodId == period.Id
            orderby volume.OccurrenceDate, volume.CreatedAt, volume.Id
            select new { Volume = volume, service.Code, service.Name })
            .ToListAsync(cancellationToken);

        return Ok(rows.Select(r => ToItem(r.Volume, r.Code, r.Name)).ToList());
    }

    /// <summary>Tệp Excel mẫu cho import sản lượng.</summary>
    [HttpGet("production-volumes/import/template")]
    [RequirePermission(Permissions.VolumeImport)]
    public IActionResult Template() =>
        File(
            ProductionExcel.BuildTemplate(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "mau-nhap-san-luong.xlsx");

    // ---------------------------------------------------------------- Nhập tay

    /// <summary>
    /// Ghi nhận một dòng sản lượng bằng biểu mẫu (UC-33 bước 5–8). Yêu cầu header <c>Idempotency-Key</c> (UUID).
    /// Lỗi nhập liệu: 400 theo từng ô; Hợp đồng/Kỳ không hợp lệ: 400 (A4a) hoặc 409 (A4b).
    /// </summary>
    [HttpPost("production-volumes")]
    [RequirePermission(Permissions.VolumeImport)]
    [RequestSizeLimit(MaxManualRequestBytes)]
    public async Task<IActionResult> Record(
        [FromForm] RecordVolumeRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (!TryGetKey(idempotencyKey, out var key))
        {
            return MissingKey();
        }

        var errors = new Dictionary<string, string[]>();
        var input = ParsePeriod(request.ContractId, request.PeriodStart, request.PeriodEnd, errors);
        var periodName = ParsePeriodName(request.PeriodName, errors);
        if (!Guid.TryParse(request.ServiceId, out var serviceId))
        {
            errors["serviceId"] = ["Vui lòng chọn dịch vụ."];
        }

        var files = ValidateFiles(request.Files, errors);
        if (errors.Count > 0 || input is null)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        var hash = await HashAsync(new
        {
            request.ContractId,
            request.PeriodStart,
            request.PeriodEnd,
            request.PeriodName,
            request.ServiceId,
            request.OccurrenceDate,
            request.Quantity,
            request.DocumentNumber,
            request.DocumentDate,
            Files = await FileHashesAsync(files, cancellationToken),
        });

        var now = DateTimeOffset.UtcNow;
        var saved = new List<StoredAttachment>();
        var committed = false;
        try
        {
            foreach (var file in files)
            {
                var attachmentId = Guid.NewGuid();
                var stored = await storage.SaveAsync(attachmentId, file, cancellationToken);
                saved.Add(new StoredAttachment(
                    attachmentId,
                    Truncate(AttachmentRules.SafeFileName(file.FileName), 255),
                    Truncate(string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType, 100),
                    stored.SizeBytes,
                    stored.ChecksumSha256,
                    stored.StoragePath,
                    currentUser.Id,
                    now));
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await LockEntryAsync(key, cancellationToken);

            var replay = await ReplayAsync<RecordVolumeResult>(key, hash, cancellationToken);
            if (replay is not null)
            {
                return replay;
            }

            var (term, failure) = await CheckContractAsync(input, cancellationToken);
            if (failure is not null)
            {
                return failure;
            }

            var services = await LoadServicesAsync(cancellationToken);
            var service = services.SingleOrDefault(s => s.Id == serviceId);
            if (service is null)
            {
                return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["serviceId"] = ["Dịch vụ không tồn tại."] }));
            }

            var validator = new VolumeRowValidator(input.Start, input.End, term!.Start, term.End, services);
            var validation = validator.Validate(new RawVolumeRow(
                1, service.Code, request.OccurrenceDate, request.Quantity, request.DocumentNumber, request.DocumentDate));
            if (validation.Row is null)
            {
                return ValidationProblem(new ValidationProblemDetails(ToFieldErrors(validation.Errors)));
            }

            var (period, periodFailure) = await LockPeriodAsync(input, periodName, now, cancellationToken);
            if (period is null)
            {
                return periodFailure!;
            }

            var row = validation.Row;
            var volume = new ProductionVolume
            {
                Id = Guid.NewGuid(),
                PeriodId = period.Id,
                ServiceId = row.Service.Id,
                OccurrenceDate = ToUtcMidnight(row.OccurrenceDate),
                Quantity = row.Quantity,
                Unit = Truncate(row.Service.Unit, 30),
                DocumentNumber = row.DocumentNumber,
                DocumentDate = row.DocumentDate is { } documentDate ? ToUtcMidnight(documentDate) : null,
                Attachments = StoredAttachments.ToJson(saved),
                CreatedBy = currentUser.Id,
                CreatedAt = now,
            };
            db.Add(volume);

            var statusBefore = period.ReconciliationStatus;
            var reset = ApplyReconciliationReset(period, "VolumeAdded", "Bổ sung sản lượng sau khi đã gửi đối soát.", now);

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUser.Id,
                Action = "CreateProductionVolume",
                EntityType = nameof(ProductionVolume),
                EntityId = volume.Id,
                EntityCode = term.Contract.Code,
                StatusBefore = reset ? statusBefore : null,
                StatusAfter = reset ? period.ReconciliationStatus : null,
                Note = $"Ghi nhận {volume.Quantity.ToString("0.####", CultureInfo.InvariantCulture)} {volume.Unit} dịch vụ {row.Service.Code}, kỳ {period.PeriodName}.",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            });

            var result = new RecordVolumeResult(ToItem(volume, row.Service.Code, row.Service.Name), reset, period.ReconciliationStatus);
            db.Add(new ProductionEntryRequest
            {
                Id = Guid.NewGuid(),
                CreatedBy = currentUser.Id,
                IdempotencyKey = key,
                Kind = "Manual",
                RequestHash = hash,
                ResultJson = JsonSerializer.Serialize(result, ResultJson),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            committed = true;
            return StatusCode(StatusCodes.Status201Created, result);
        }
        finally
        {
            if (!committed)
            {
                DeleteFiles(saved);
            }
        }
    }

    // ---------------------------------------------------------------- Import Excel

    /// <summary>
    /// Bước 1 của import: đọc tệp Excel, kiểm tra từng dòng, trả dòng hợp lệ và dòng lỗi, chưa lưu gì.
    /// 400: tệp không đúng mẫu; 422: không có dòng hợp lệ nào; 200: có ít nhất một dòng hợp lệ.
    /// </summary>
    [HttpPost("production-volumes/import/preview")]
    [RequirePermission(Permissions.VolumeImport)]
    [RequestSizeLimit(MaxPreviewRequestBytes)]
    public async Task<IActionResult> ImportPreview([FromForm] ImportPreviewRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var input = ParsePeriod(request.ContractId, request.PeriodStart, request.PeriodEnd, errors);
        ValidateImportFile(request.File, errors);
        if (errors.Count > 0 || input is null)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        var (term, failure) = await CheckContractAsync(input, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var (_, periodFailure) = await CheckPeriodAsync(input, cancellationToken);
        if (periodFailure is not null)
        {
            return periodFailure;
        }

        await using var stream = request.File!.OpenReadStream();
        var read = ProductionExcel.Read(stream);
        if (!read.IsValid)
        {
            return BadRequest(new ProblemDetails { Title = "Tệp Excel không đúng mẫu", Detail = read.Error, Status = StatusCodes.Status400BadRequest });
        }

        var services = await LoadServicesAsync(cancellationToken);
        var (valid, errorRows) = ValidateRows(read.Rows, input, term!, services);
        var preview = new ImportPreviewResult(
            read.Rows.Count,
            valid.Count,
            errorRows.Count,
            valid.Select(ToRowItem).ToList(),
            errorRows);

        // Không có dòng hợp lệ nào (kể cả tệp rỗng): 422, vẫn trả danh sách dòng lỗi để người dùng sửa tệp.
        return valid.Count == 0 ? UnprocessableEntity(preview) : Ok(preview);
    }

    /// <summary>
    /// Bước 2 của import: lưu CHỈ các dòng hợp lệ (kiểm tra lại từng dòng) trong một giao dịch nguyên tử (UC-33 bước 7–8).
    /// Yêu cầu header <c>Idempotency-Key</c> (UUID).
    /// </summary>
    [HttpPost("production-volumes/import")]
    [RequirePermission(Permissions.VolumeImport)]
    public async Task<IActionResult> ImportConfirm(
        [FromBody] ImportConfirmRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (!TryGetKey(idempotencyKey, out var key))
        {
            return MissingKey();
        }

        var errors = new Dictionary<string, string[]>();
        var input = ParsePeriod(request.ContractId, request.PeriodStart, request.PeriodEnd, errors);
        var periodName = ParsePeriodName(request.PeriodName, errors);
        if (request.Rows is not { Count: > 0 })
        {
            errors["rows"] = ["Không có dòng nào để lưu."];
        }
        else if (request.Rows.Count > ProductionVolumeRules.MaxImportRows)
        {
            errors["rows"] = [$"Tối đa {ProductionVolumeRules.MaxImportRows} dòng mỗi lần lưu."];
        }

        if (errors.Count > 0 || input is null)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        var fileName = Truncate(AttachmentRules.SafeFileName(request.FileName), 255);
        var skippedByUser = Math.Max(request.SkippedRowCount ?? 0, 0);
        var hash = await HashAsync(new { request.ContractId, request.PeriodStart, request.PeriodEnd, request.PeriodName, fileName, skippedByUser, request.Rows });
        var now = DateTimeOffset.UtcNow;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockEntryAsync(key, cancellationToken);

        var replay = await ReplayAsync<ImportResult>(key, hash, cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        var (term, failure) = await CheckContractAsync(input, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var services = await LoadServicesAsync(cancellationToken);
        var raws = request.Rows!.Select(r => new RawVolumeRow(
            r.RowNumber,
            r.ServiceCode,
            r.OccurrenceDate,
            r.Quantity?.ToString(CultureInfo.InvariantCulture),
            r.DocumentNumber,
            r.DocumentDate)).ToList();
        var (valid, errorRows) = ValidateRows(raws, input, term!, services);
        if (valid.Count == 0)
        {
            return UnprocessableEntity(new ImportPreviewResult(raws.Count, 0, errorRows.Count, [], errorRows));
        }

        var (period, periodFailure) = await LockPeriodAsync(input, periodName, now, cancellationToken);
        if (period is null)
        {
            return periodFailure!;
        }

        foreach (var row in valid)
        {
            db.Add(new ProductionVolume
            {
                Id = Guid.NewGuid(),
                PeriodId = period.Id,
                ServiceId = row.Service.Id,
                OccurrenceDate = ToUtcMidnight(row.OccurrenceDate),
                Quantity = row.Quantity,
                Unit = Truncate(row.Service.Unit, 30),
                DocumentNumber = row.DocumentNumber,
                DocumentDate = row.DocumentDate is { } documentDate ? ToUtcMidnight(documentDate) : null,
                CreatedBy = currentUser.Id,
                CreatedAt = now,
            });
        }

        var skipped = skippedByUser + errorRows.Select(e => e.RowNumber).Distinct().Count();
        var statusBefore = period.ReconciliationStatus;
        var reset = ApplyReconciliationReset(period, "VolumeImported", "Import bổ sung sản lượng sau khi đã gửi đối soát.", now);

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "ImportProductionVolumes",
            EntityType = nameof(ProductionPeriod),
            EntityId = period.Id,
            EntityCode = term!.Contract.Code,
            StatusBefore = reset ? statusBefore : null,
            StatusAfter = reset ? period.ReconciliationStatus : null,
            Note = $"Tệp {(string.IsNullOrEmpty(fileName) ? "(không tên)" : fileName)}: lưu {valid.Count} dòng, bỏ qua {skipped} dòng lỗi.",
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
        });

        var result = new ImportResult(period.Id, valid.Count, skipped, errorRows, reset, period.ReconciliationStatus);
        db.Add(new ProductionEntryRequest
        {
            Id = Guid.NewGuid(),
            CreatedBy = currentUser.Id,
            IdempotencyKey = key,
            Kind = "Import",
            RequestHash = hash,
            ResultJson = JsonSerializer.Serialize(result, ResultJson),
            CreatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    // ---------------------------------------------------------------- Kiểm tra dùng chung

    private sealed record PeriodInput(Guid ContractId, DateOnly Start, DateOnly End);

    private sealed record ContractTerm(Contract Contract, DateOnly Start, DateOnly End);

    private static PeriodInput? ParsePeriod(string? contractId, string? periodStart, string? periodEnd, Dictionary<string, string[]> errors)
    {
        var hasContract = Guid.TryParse(contractId, out var id);
        if (!hasContract)
        {
            errors["contractId"] = ["Vui lòng chọn hợp đồng."];
        }

        var start = ParseDate(periodStart, "periodStart", "Ngày bắt đầu kỳ", errors);
        var end = ParseDate(periodEnd, "periodEnd", "Ngày kết thúc kỳ", errors);
        if (start is not null && end is not null && start > end)
        {
            errors["periodStart"] = ["Ngày bắt đầu kỳ phải trước hoặc trùng ngày kết thúc kỳ."];
        }

        return hasContract && start is not null && end is not null && start <= end
            ? new PeriodInput(id, start.Value, end.Value)
            : null;
    }

    private static DateOnly? ParseDate(string? text, string key, string label, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            errors[key] = [$"Vui lòng nhập {label.ToLowerInvariant()}."];
            return null;
        }

        if (!DateOnly.TryParseExact(text.Trim(), ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            errors[key] = [$"{label} không hợp lệ (định dạng {ProductionVolumeRules.DateFormat})."];
            return null;
        }

        return date;
    }

    private static string? ParsePeriodName(string? name, Dictionary<string, string[]> errors)
    {
        var trimmed = name?.Trim();
        if (trimmed?.Length > ProductionVolumeRules.MaxPeriodNameLength)
        {
            errors["periodName"] = [$"Tên kỳ tối đa {ProductionVolumeRules.MaxPeriodNameLength} ký tự."];
            return null;
        }

        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>Hợp đồng phải là Hợp đồng gốc đang Hiệu lực và thời hạn (gồm Phụ lục Hiệu lực theo ADR 0014) giao với kỳ (PB-35, UC-33 A4a).</summary>
    private async Task<(ContractTerm? Term, IActionResult? Failure)> CheckContractAsync(PeriodInput input, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == input.ContractId, cancellationToken);
        if (contract is null)
        {
            return (null, NotFound(new ProblemDetails { Title = "Hợp đồng không tồn tại", Status = StatusCodes.Status404NotFound }));
        }

        if (contract.IsAddendum || contract.Status != ContractStatus.Active
            || contract.EffectiveDate is null || contract.ExpiryDate is null)
        {
            return (null, ContractNotActive("Chỉ ghi nhận sản lượng cho Hợp đồng đang ở trạng thái Hiệu lực."));
        }

        var addenda = await db.Set<Contract>().AsNoTracking()
            .Where(a => a.IsAddendum && a.ParentContractId == contract.Id)
            .ToListAsync(cancellationToken);
        var effectiveTerm = ProductionVolumeDataValidator.ResolveEffectiveContractTerm(contract, addenda);
        var start = effectiveTerm.Start;
        var end = effectiveTerm.End;
        if (start > input.End || end < input.Start)
        {
            return (null, ContractNotActive(
                $"Hợp đồng chỉ có hiệu lực từ {start:dd/MM/yyyy} đến {end:dd/MM/yyyy}, không giao với kỳ {input.Start:dd/MM/yyyy} - {input.End:dd/MM/yyyy}."));
        }

        return (new ContractTerm(contract, start, end), null);
    }

    private BadRequestObjectResult ContractNotActive(string detail)
    {
        var problem = new ProblemDetails
        {
            Title = "Hợp đồng không còn hiệu lực trong kỳ",
            Detail = detail,
            Status = StatusCodes.Status400BadRequest,
        };
        problem.Extensions["reason"] = "ContractNotActiveInPeriod";
        return BadRequest(problem);
    }

    private ConflictObjectResult PeriodLocked(ProductionPeriod period)
    {
        var problem = new ProblemDetails
        {
            Title = "Kỳ sản lượng đã khóa",
            Detail = $"{DescribePeriod(period)} đã khóa, không ghi nhận thêm được. Hãy dùng chức năng điều chỉnh sản lượng sau khóa kỳ.",
            Status = StatusCodes.Status409Conflict,
        };
        problem.Extensions["reason"] = "PeriodLocked";
        problem.Extensions["suggestion"] = "AdjustLockedVolume";
        return Conflict(problem);
    }

    private ConflictObjectResult PeriodOverlap(ProductionPeriod period)
    {
        var problem = new ProblemDetails
        {
            Title = "Kỳ sản lượng chồng lấn",
            Detail = $"Khoảng ngày đã chọn chồng lấn với {DescribePeriod(period)} của Hợp đồng. Hãy chọn đúng ngày bắt đầu và kết thúc của kỳ đó, hoặc một khoảng ngày không giao với kỳ nào.",
            Status = StatusCodes.Status409Conflict,
        };
        problem.Extensions["reason"] = "PeriodOverlap";
        return Conflict(problem);
    }

    private static string DescribePeriod(ProductionPeriod period) => string.Create(
        CultureInfo.InvariantCulture,
        $"Kỳ \"{period.PeriodName}\" ({period.PeriodStart:dd'/'MM'/'yyyy} - {period.PeriodEnd:dd'/'MM'/'yyyy})");

    private Task<ProductionPeriod?> FindPeriodAsync(PeriodInput input, CancellationToken cancellationToken)
    {
        var start = ToUtcMidnight(input.Start);
        var end = ToUtcMidnight(input.End);
        return db.Set<ProductionPeriod>().AsNoTracking().SingleOrDefaultAsync(
            p => p.ContractId == input.ContractId && p.PeriodStart == start && p.PeriodEnd == end,
            cancellationToken);
    }

    /// <summary>Kiểm tra Kỳ sản lượng khi chưa ghi gì: kỳ chưa khóa và không chồng lấn kỳ khác của Hợp đồng.</summary>
    private async Task<(ProductionPeriod? Existing, IActionResult? Failure)> CheckPeriodAsync(PeriodInput input, CancellationToken cancellationToken)
    {
        var start = ToUtcMidnight(input.Start);
        var end = ToUtcMidnight(input.End);
        var intersecting = await db.Set<ProductionPeriod>().AsNoTracking()
            .Where(p => p.ContractId == input.ContractId && p.PeriodStart <= end && p.PeriodEnd >= start)
            .ToListAsync(cancellationToken);
        return ResolvePeriod(intersecting, start, end);
    }

    /// <summary>
    /// Các Kỳ sản lượng của một Hợp đồng không được chồng lấn ngày: chỉ nhận kỳ trùng đúng hai đầu ngày và chưa khóa,
    /// hoặc một khoảng ngày chưa giao với kỳ nào. Nếu không, người dùng ghi tiếp được vào tháng đã khóa bằng cách đổi một đầu ngày.
    /// </summary>
    private (ProductionPeriod? Existing, IActionResult? Failure) ResolvePeriod(
        IReadOnlyList<ProductionPeriod> intersecting, DateTimeOffset start, DateTimeOffset end)
    {
        var exact = intersecting.SingleOrDefault(p => p.PeriodStart == start && p.PeriodEnd == end);
        if (exact is not null)
        {
            return (exact, exact.IsLocked ? PeriodLocked(exact) : null);
        }

        var other = intersecting.OrderByDescending(p => p.IsLocked).ThenBy(p => p.PeriodStart).FirstOrDefault();
        if (other is null)
        {
            return (null, null);
        }

        return (null, other.IsLocked ? PeriodLocked(other) : PeriodOverlap(other));
    }

    /// <summary>
    /// Khóa hàng Kỳ sản lượng trong giao dịch (<c>SELECT ... FOR UPDATE</c>) để Khóa kỳ (UC-37) chạy đồng thời phải chờ;
    /// chưa có kỳ thì tạo mới. Khóa advisory theo Hợp đồng để hai request đồng thời không tạo ra hai kỳ trùng hoặc chồng lấn.
    /// Trả về <c>Period = null</c> kèm lỗi 409 khi không được ghi.
    /// </summary>
    private async Task<(ProductionPeriod? Period, IActionResult? Failure)> LockPeriodAsync(
        PeriodInput input, string? periodName, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var start = ToUtcMidnight(input.Start);
        var end = ToUtcMidnight(input.End);
        var lockKey = $"production-period:{input.ContractId}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);

        var intersecting = await db.Set<ProductionPeriod>()
            .FromSqlInterpolated($"SELECT * FROM production_periods WHERE contract_id = {input.ContractId} AND period_start <= {end} AND period_end >= {start} FOR UPDATE")
            .ToListAsync(cancellationToken);
        var (existing, failure) = ResolvePeriod(intersecting, start, end);
        if (failure is not null)
        {
            return (null, failure);
        }

        if (existing is not null)
        {
            return (existing, null);
        }

        var period = new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = input.ContractId,
            PeriodName = periodName ?? DefaultPeriodName(input),
            PeriodStart = start,
            PeriodEnd = end,
            CreatedAt = now,
        };
        db.Add(period);
        return (period, null);
    }

    /// <summary>Kỳ đang chờ khách hàng đối soát hoặc đã đồng ý mà bị thêm sản lượng thì hủy bản kê cũ (UC-33 A8).</summary>
    private bool ApplyReconciliationReset(ProductionPeriod period, string action, string reason, DateTimeOffset now)
    {
        if (!ReconciliationStatuses.IsResetBySupplement(period.ReconciliationStatus))
        {
            return false;
        }

        var log = JsonNode.Parse(string.IsNullOrWhiteSpace(period.ReconciliationLog) ? "[]" : period.ReconciliationLog) as JsonArray ?? [];
        log.Add(new JsonObject
        {
            ["action"] = action,
            ["previousStatus"] = period.ReconciliationStatus,
            ["newStatus"] = ReconciliationStatuses.PendingReReconciliation,
            ["reason"] = reason,
            ["by"] = currentUser.Id,
            ["at"] = now,
        });

        period.ReconciliationLog = log.ToJsonString();
        period.ReconciliationStatus = ReconciliationStatuses.PendingReReconciliation;
        period.UpdatedAt = now;
        return true;
    }

    private (List<ValidVolumeRow> Valid, List<ImportRowError> Errors) ValidateRows(
        IReadOnlyList<RawVolumeRow> rows, PeriodInput input, ContractTerm term, IReadOnlyList<VolumeServiceRef> services)
    {
        var validator = new VolumeRowValidator(input.Start, input.End, term.Start, term.End, services);
        var valid = new List<ValidVolumeRow>();
        var errors = new List<ImportRowError>();
        foreach (var raw in rows)
        {
            var result = validator.Validate(raw);
            if (result.Row is not null)
            {
                valid.Add(result.Row);
            }
            else
            {
                errors.AddRange(result.Errors);
            }
        }

        return (valid, errors);
    }

    private async Task<List<VolumeServiceRef>> LoadServicesAsync(CancellationToken cancellationToken)
    {
        var rows = await (
            from service in db.Set<Service>().AsNoTracking()
            join unit in db.Set<UnitOfMeasure>() on service.UnitOfMeasureId equals unit.Id
            select new { service.Id, service.Code, service.Name, service.Status, Unit = unit.Name })
            .ToListAsync(cancellationToken);
        return rows.Select(r => new VolumeServiceRef(r.Id, r.Code, r.Name, r.Status, r.Unit)).ToList();
    }

    /// <summary>Dịch vụ nằm trong Bảng giá đang hiệu lực của Hợp đồng (và Phụ lục Hiệu lực của nó) trong kỳ (ADR 0012, ADR 0014).</summary>
    private async Task<HashSet<Guid>> ServiceIdsInPriceListAsync(PeriodInput input, CancellationToken cancellationToken)
    {
        var start = ToUtcMidnight(input.Start);
        var end = ToUtcMidnight(input.End);
        var activeAddendumIds = db.Set<Contract>()
            .Where(c => c.IsAddendum && c.ParentContractId == input.ContractId && c.Status == ContractStatus.Active)
            .Select(c => c.Id);
        var ids = await (
            from line in db.Set<PriceListLine>()
            join priceList in db.Set<PriceList>() on line.PriceListId equals priceList.Id
            where priceList.Status == "Active"
                && priceList.ContractId != null
                && (priceList.ContractId == input.ContractId || activeAddendumIds.Contains(priceList.ContractId.Value))
                && (priceList.AddendumId == null || activeAddendumIds.Contains(priceList.AddendumId.Value))
                && priceList.EffectiveFrom <= end
                && (priceList.EffectiveTo == null || priceList.EffectiveTo >= start)
            select line.ServiceId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. ids];
    }

    // ---------------------------------------------------------------- Idempotency

    private static bool TryGetKey(string? header, out Guid key) =>
        Guid.TryParse(header, out key) && key != Guid.Empty;

    private BadRequestObjectResult MissingKey() =>
        BadRequest(new ProblemDetails
        {
            Title = "Thiếu Idempotency-Key",
            Detail = "Idempotency-Key phải là UUID; giữ nguyên khóa khi thử lưu lại.",
            Status = StatusCodes.Status400BadRequest,
        });

    /// <summary>Khóa theo (người dùng, khóa) để hai request trùng khóa gửi đồng thời được xử lý lần lượt.</summary>
    private Task<int> LockEntryAsync(Guid key, CancellationToken cancellationToken)
    {
        var lockKey = $"production-entry:{currentUser.Id}:{key}";
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);
    }

    /// <summary>Đã xử lý khóa này: cùng nội dung thì trả lại kết quả cũ (200), khác nội dung thì 409.</summary>
    private async Task<IActionResult?> ReplayAsync<T>(Guid key, string hash, CancellationToken cancellationToken)
    {
        var existing = await db.Set<ProductionEntryRequest>().AsNoTracking()
            .SingleOrDefaultAsync(r => r.CreatedBy == currentUser.Id && r.IdempotencyKey == key, cancellationToken);
        if (existing is null)
        {
            return null;
        }

        if (existing.RequestHash != hash)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Khóa lưu đã dùng cho nội dung khác",
                Detail = "Idempotency-Key này đã được dùng cho một yêu cầu khác. Hãy bắt đầu lần lưu mới.",
                Status = StatusCodes.Status409Conflict,
            });
        }

        return Ok(JsonSerializer.Deserialize<T>(existing.ResultJson, ResultJson));
    }

    private static async Task<string> HashAsync(object payload)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        return Convert.ToHexString(await SHA256.HashDataAsync(new MemoryStream(bytes)));
    }

    private static async Task<List<object>> FileHashesAsync(List<IFormFile> files, CancellationToken cancellationToken)
    {
        var hashes = new List<object>();
        foreach (var file in files)
        {
            await using var input = file.OpenReadStream();
            hashes.Add(new { Name = AttachmentRules.SafeFileName(file.FileName), Hash = Convert.ToHexString(await SHA256.HashDataAsync(input, cancellationToken)) });
        }

        return hashes;
    }

    // ---------------------------------------------------------------- Tệp

    private static List<IFormFile> ValidateFiles(List<IFormFile>? files, Dictionary<string, string[]> errors)
    {
        files ??= [];
        var problems = new List<string>();
        if (files.Count > AttachmentRules.MaxFilesPerUpload)
        {
            problems.Add($"Tối đa {AttachmentRules.MaxFilesPerUpload} tệp chứng từ.");
        }

        foreach (var file in files)
        {
            var name = AttachmentRules.SafeFileName(file.FileName);
            if (file.Length == 0)
            {
                problems.Add($"Tệp \"{name}\" rỗng.");
            }
            else if (file.Length > AttachmentRules.MaxFileSizeBytes)
            {
                problems.Add($"Tệp \"{name}\" vượt quá {AttachmentRules.MaxFileSizeBytes / (1024 * 1024)} MB.");
            }
            else if (!AttachmentRules.AllowedExtensions.Contains(Path.GetExtension(name).ToLowerInvariant()))
            {
                problems.Add($"Tệp \"{name}\" không đúng định dạng (chấp nhận: {AttachmentRules.AllowedExtensionsText}).");
            }
        }

        if (problems.Count > 0)
        {
            errors["files"] = [.. problems];
        }

        return files;
    }

    private static void ValidateImportFile(IFormFile? file, Dictionary<string, string[]> errors)
    {
        if (file is null || file.Length == 0)
        {
            errors["file"] = ["Vui lòng chọn tệp Excel (.xlsx)."];
        }
        else if (!string.Equals(Path.GetExtension(AttachmentRules.SafeFileName(file.FileName)), ProductionVolumeRules.ExcelExtension, StringComparison.OrdinalIgnoreCase))
        {
            errors["file"] = ["Tệp phải có định dạng .xlsx."];
        }
        else if (file.Length > ProductionVolumeRules.MaxImportFileBytes)
        {
            errors["file"] = [$"Tệp vượt quá {ProductionVolumeRules.MaxImportFileBytes / (1024 * 1024)} MB."];
        }
    }

    private void DeleteFiles(IEnumerable<StoredAttachment> attachments)
    {
        foreach (var attachment in attachments)
        {
            try
            {
                storage.Delete(attachment.StoragePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Không dọn được tệp {StoragePath} sau khi hủy giao dịch.", attachment.StoragePath);
            }
        }
    }

    // ---------------------------------------------------------------- Chuyển đổi

    private static Dictionary<string, string[]> ToFieldErrors(List<ImportRowError> errors) =>
        errors
            .GroupBy(e => e.Field == VolumeRowValidator.FieldServiceCode ? "serviceId" : e.Field)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray());

    private static ImportRowItem ToRowItem(ValidVolumeRow row) => new(
        row.RowNumber,
        row.Service.Code,
        row.Service.Name,
        row.Service.Unit,
        FormatDate(row.OccurrenceDate),
        row.Quantity,
        row.DocumentNumber,
        row.DocumentDate is { } date ? FormatDate(date) : null);

    private static ProductionVolumeItem ToItem(ProductionVolume volume, string serviceCode, string serviceName) => new(
        volume.Id,
        volume.PeriodId,
        volume.ServiceId,
        serviceCode,
        serviceName,
        FormatDate(volume.OccurrenceDate),
        volume.Quantity,
        volume.Unit,
        volume.DocumentNumber,
        volume.DocumentDate is { } date ? FormatDate(date) : null,
        [.. StoredAttachments.FromJson(volume.Attachments).Select(a => new ProductionAttachmentInfo(a.Id, a.FileName, a.SizeBytes))],
        volume.CreatedAt,
        volume.PreviousQuantity,
        volume.AdjustmentReason,
        volume.AdjustedBy,
        volume.AdjustedAt);

    private static string DefaultPeriodName(PeriodInput input) =>
        $"Kỳ {input.Start:dd/MM/yyyy} - {input.End:dd/MM/yyyy}";

    private static DateTimeOffset ToUtcMidnight(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static string FormatDate(DateOnly date) => date.ToString(ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture);

    private static string FormatDate(DateTimeOffset date) => FormatDate(DateOnly.FromDateTime(date.UtcDateTime));

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
