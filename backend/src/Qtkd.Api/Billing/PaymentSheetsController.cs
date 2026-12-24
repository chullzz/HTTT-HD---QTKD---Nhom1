using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

[ApiController]
[Route("api/v1/payment-sheets")]
public sealed class PaymentSheetsController(
    AppDbContext db,
    ICurrentUser user,
    TimeProvider clock,
    PaymentSheetOperations operations,
    IApprovalService approvals) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await operations.ListAsync(ct));

    [HttpGet("lookups")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Lookups(CancellationToken ct) =>
        Ok(await operations.LookupsAsync(ct));

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var detail = await operations.DetailAsync(id, ct);
        return detail is null ? NotFound() : Ok(detail);
    }

    [HttpPost("preview")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Preview([FromBody] PaymentSheetCalculationRequest request, CancellationToken ct)
    {
        var result = await operations.ComputePreviewAsync(request, ct);
        if (!result.Succeeded) return ToErrorResponse(result);
        return Ok(result.Preview);
    }

    // UC-38, PB-40, PAY-01, PAY-02, PAY-03, ADR 0018:
    // Tái kiểm tra và tái tính từ nguồn trong transaction, chống double submit qua Idempotency-Key.
    [HttpPost]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Create(
        [FromBody] PaymentSheetCalculationRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        if (!Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
        {
            return BadRequest(new { title = "Idempotency-Key phải là UUID, giữ nguyên khóa khi thử lưu lại." });
        }

        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { request.CustomerId, request.ContractId, request.PeriodId }))));

        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize creation, idempotency check, and code allocation across concurrent requests.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(380038)", ct);

        var existingByKey = await db.Set<PaymentSheet>().AsNoTracking()
            .SingleOrDefaultAsync(ps => ps.CreatedBy == user.Id && ps.CreateKey == key, ct);
        if (existingByKey is not null)
        {
            if (string.Equals(existingByKey.CreateRequestHash, requestHash, StringComparison.Ordinal))
            {
                return Ok(await operations.DetailAsync(existingByKey.Id, ct));
            }

            return Conflict(new { title = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới." });
        }

        var calculation = await operations.ComputePreviewAsync(request, ct);
        if (!calculation.Succeeded) return ToErrorResponse(calculation);

        var preview = calculation.Preview!;
        var docTypePrefix = await db.Set<DocumentType>().AsNoTracking()
            .Where(d => d.Id == DocumentTypeSeed.PaymentSheet.Id)
            .Select(d => d.NumberPrefix)
            .SingleOrDefaultAsync(ct) ?? DocumentTypeSeed.PaymentSheet.NumberPrefix;

        var prefix = $"{docTypePrefix}-{now.Year}-";
        var existingCodes = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(ps => ps.Code.StartsWith(prefix))
            .Select(ps => ps.Code)
            .ToListAsync(ct);
        var nextNumber = existingCodes
            .Select(c => int.TryParse(c[prefix.Length..], out var number) ? number : 0)
            .DefaultIfEmpty()
            .Max() + 1;

        var sheet = new PaymentSheet
        {
            Id = Guid.NewGuid(),
            Code = prefix + nextNumber.ToString("D4"),
            CustomerId = preview.CustomerId,
            ContractId = preview.ContractId,
            PeriodId = preview.PeriodId,
            DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
            IsAdjustment = false,
            Subtotal = preview.Subtotal,
            TotalTax = preview.TotalTax,
            GrandTotal = preview.GrandTotal,
            Status = "Draft",
            AssignedTo = user.Id,
            CreateKey = key,
            CreateRequestHash = requestHash,
            CreatedBy = user.Id,
            CreatedAt = now,
        };

        db.Add(sheet);

        foreach (var line in preview.Lines)
        {
            db.Add(new PaymentSheetLine
            {
                Id = Guid.NewGuid(),
                PaymentSheetId = sheet.Id,
                ServiceId = line.ServiceId,
                PriceListId = line.PriceListId,
                Unit = line.Unit,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                LineTotal = line.LineTotal,
                TaxRate = line.TaxRate,
                TaxAmount = line.TaxAmount,
            });
        }

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            EntityType = "PaymentSheet",
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            Action = "CreatePaymentSheet",
            StatusAfter = "Draft",
            Note = $"Tự lập bảng thanh toán {sheet.Code} cho kỳ {preview.PeriodName}",
            CreatedAt = now,
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var detail = await operations.DetailAsync(sheet.Id, ct);
        return CreatedAtAction(nameof(Get), new { id = sheet.Id }, detail);
    }

    /// <summary>Gửi duyệt Bảng thanh toán (UC-03, UC-41): chỉ người lập và chỉ khi Khách hàng đồng ý.</summary>
    [HttpPost("{id:guid}/submit")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Submit(Guid id, CancellationToken ct)
    {
        var sheet = await db.Set<PaymentSheet>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sheet is null) return NotFound();
        if (sheet.CreatedBy != user.Id) return Forbid();

        if (!await HasOwnRunningApprovalAsync(id, ct) && sheet.Status != PaymentSheetApprovalHandler.CustomerAgreedStatus)
        {
            return Conflict(new { title = "Chỉ gửi duyệt được Bảng thanh toán đã được khách hàng đồng ý." });
        }

        try
        {
            await approvals.SubmitAsync(ApprovalSeed.PaymentSheetDocumentType, id, user.Id, ct);
        }
        catch (ApprovalForbiddenException)
        {
            return Forbid();
        }
        catch (Exception ex) when (ex is ApprovalValidationException or ApprovalConflictException or DbUpdateConcurrencyException)
        {
            // Lần gửi đồng thời có thể đã commit sau lần đọc đầu tiên của request này.
            db.ChangeTracker.Clear();
            if (!await HasOwnRunningApprovalAsync(id, ct))
            {
                return ex switch
                {
                    ApprovalValidationException => BadRequest(new { title = ex.Message }),
                    ApprovalConflictException => Conflict(new { title = ex.Message }),
                    _ => Conflict(new { title = "Bảng thanh toán vừa được cập nhật. Vui lòng tải lại." }),
                };
            }
        }

        return Ok(await operations.DetailAsync(id, ct));
    }

    private Task<bool> HasOwnRunningApprovalAsync(Guid id, CancellationToken ct) =>
        db.Set<ApprovalInstance>().AnyAsync(
            i => i.DocumentType == ApprovalSeed.PaymentSheetDocumentType
                && i.DocumentId == id
                && i.Status == ApprovalInstanceStatus.Running
                && i.SubmittedByUserId == user.Id,
            ct);

    private IActionResult ToErrorResponse(PaymentSheetCalculationResult result)
    {
        if (result.StatusCode == StatusCodes.Status409Conflict)
        {
            return Conflict(new
            {
                title = result.ErrorTitle,
                existingPaymentSheetId = result.ExistingPaymentSheetId,
                existingPaymentSheetCode = result.ExistingPaymentSheetCode,
            });
        }

        return BadRequest(new
        {
            title = result.ErrorTitle,
            missingPrices = result.MissingPrices,
        });
    }
}
