using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Customers;

public record ServiceRegistrationSummary(Guid Id, string RequestCode, string? CompanyName, string? TaxCode,
    string? ContactName, string? ContactPhone, string Status, DateTimeOffset CreatedAt);
public record ServiceRegistrationDetails(Guid Id, string RequestCode, string? CompanyName, string? TaxCode,
    string? Address, string? Representative, string? ContactName, string? ContactPhone, string? ContactEmail,
    string ServiceNeeds, string Status, DateTimeOffset CreatedAt, ExistingCustomer? ExistingCustomer);

/// <summary>
/// Yêu cầu đăng ký sử dụng dịch vụ (UC-51, PB-52). Khách hàng gửi không cần đăng nhập;
/// nhân viên Kinh doanh xem danh sách và chi tiết để liên hệ, rồi tạo Khách hàng qua UC-01.
/// </summary>
[ApiController]
[Authorize(Roles = RoleCodes.KinhDoanh)]
[Route("api/v1/service-registrations")]
public class ServiceRegistrationsController(
    AppDbContext db, SubmitServiceRegistration submit, ILogger<ServiceRegistrationsController> logger) : ControllerBase
{
    /// <summary>Gửi lại cùng Idempotency-Key và cùng nội dung trả 200 với yêu cầu đã lưu; khác nội dung trả 409 (UC-51 bước 4).</summary>
    [HttpPost]
    [AllowAnonymous]
    public async Task<ActionResult<ServiceRegistrationReceipt>> Submit(
        ServiceRegistrationInput input, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
            return BadRequest(new { status = 400, title = "Idempotency-Key phải là UUID, giữ nguyên khóa khi thử gửi lại.", code = "service_registration.invalid_idempotency_key" });
        try
        {
            var result = await submit.Execute(input, key, cancellationToken);
            if (result.Errors is not null)
                return BadRequest(new { status = 400, title = "Thông tin đăng ký không hợp lệ", code = "service_registration.validation_failed", errors = result.Errors });
            if (result.KeyConflict)
                return Conflict(new { status = 409, title = "Lần gửi trước đã được tiếp nhận với nội dung khác.", code = "service_registration.idempotency_conflict" });
            var receipt = result.Receipt!;
            if (result.Replayed)
                return Ok(receipt);
            return CreatedAtAction(nameof(GetById), new { id = receipt.Id }, receipt);
        }
        catch (Exception exception) when (exception is DbUpdateException or NpgsqlException)
        {
            logger.LogError(exception, "Service registration submission failed");
            return StatusCode(500, new { status = 500, title = "Không thể gửi yêu cầu đăng ký. Vui lòng thử lại.", code = "service_registration.save_failed" });
        }
    }

    /// <summary>Danh sách yêu cầu đăng ký, mới nhất trước; lọc theo trạng thái và từ khóa (mã yêu cầu, tên, mã số thuế).</summary>
    [HttpGet]
    public async Task<ActionResult<List<ServiceRegistrationSummary>>> List(string? status, string? q, CancellationToken cancellationToken)
    {
        var query = Registrations();
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(r => r.Status == status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim().ToLower();
            query = query.Where(r => r.RequestCode.ToLower().Contains(text)
                || (r.CompanyName != null && r.CompanyName.ToLower().Contains(text))
                || (r.TaxCode != null && r.TaxCode.Contains(text)));
        }
        return await query.OrderByDescending(r => r.CreatedAt)
            .Select(r => new ServiceRegistrationSummary(r.Id, r.RequestCode, r.CompanyName, r.TaxCode,
                r.ContactName, r.ContactPhone, r.Status, r.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Chi tiết yêu cầu; kèm Khách hàng đã có cùng Mã số thuế (nếu có) để tránh tạo trùng ở UC-01.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ServiceRegistrationDetails>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var request = await Registrations().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null)
            return NotFound(new { status = 404, title = "Không tìm thấy yêu cầu đăng ký", code = "service_registration.not_found" });
        var existing = await db.Set<Customer>().AsNoTracking().Where(c => c.TaxCode == request.TaxCode)
            .Select(c => new { c.Id, c.Code, c.Name, c.Status })
            .SingleOrDefaultAsync(cancellationToken);
        return new ServiceRegistrationDetails(request.Id, request.RequestCode, request.CompanyName, request.TaxCode,
            request.Address, request.Representative, request.ContactName, request.ContactPhone, request.ContactEmail,
            request.Content, request.Status, request.CreatedAt,
            existing is null ? null : new ExistingCustomer(existing.Id, existing.Code, existing.Name, existing.Status.ToString()));
    }

    private IQueryable<CustomerRequest> Registrations() =>
        db.Set<CustomerRequest>().AsNoTracking().Where(r => r.RequestType == SubmitServiceRegistration.RequestType);
}
