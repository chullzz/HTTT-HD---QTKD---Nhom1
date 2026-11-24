using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Customers;

public record CustomerSummary(Guid Id, string Code, string Name, string TaxCode, string Status);
public record CustomerCreator(Guid Id, string FullName, string DepartmentName);
public record CustomerContractSummary(Guid Id, string Code, string Name, string Status);
public record CustomerDetails(Guid Id, string Code, string Name, string TaxCode, string Address,
    string Representative, string? Position, string ContactPerson, string Phone, string? Email,
    string Status, DateTimeOffset CreatedAt, CustomerCreator CreatedBy, int Version, string? SuspensionReason, List<CustomerContractSummary> Contracts);

[ApiController]
[Route("api/v1/customers")]
public class CustomersController(AppDbContext db, CreateCustomer createCustomer, CustomerOperations operations, ILogger<CustomersController> logger) : ControllerBase
{
    [HttpPost]
    [RequirePermission(Permissions.CustomerCreate)]
    public async Task<ActionResult<CustomerDetails>> Create(CreateCustomerInput input, CancellationToken cancellationToken)
    {
        try
        {
            var result = await createCustomer.Execute(input, cancellationToken);
            if (result.Errors is not null)
                return BadRequest(new { status = 400, title = "Thông tin khách hàng không hợp lệ", code = "customer.validation_failed", errors = result.Errors });
            if (result.ExistingCustomer is not null)
                return Conflict(new { status = 409, title = "Khách hàng đã tồn tại", code = "customer.tax_code_exists", existingCustomer = result.ExistingCustomer });
            var id = result.Id!.Value;
            return CreatedAtAction(nameof(GetById), new { id }, await Read(id, cancellationToken));
        }
        catch (Exception exception) when (exception is DbUpdateException or NpgsqlException)
        {
            logger.LogError(exception, "Customer creation failed");
            return StatusCode(500, new { status = 500, title = "Không thể lưu khách hàng. Vui lòng thử lại.", code = "customer.save_failed" });
        }
    }

    /// <summary>Danh sách Khách hàng, lọc theo trạng thái (<c>?status=Active</c>); dùng cho ô chọn khi lập Hợp đồng.</summary>
    [HttpGet]
    [RequirePermission(Permissions.CustomerView)]
    public async Task<ActionResult<List<CustomerSummary>>> List(
        [FromQuery] CustomerStatus? status,
        CancellationToken cancellationToken)
    {
        var query = db.Set<Customer>().AsNoTracking();
        if (status is not null)
        {
            query = query.Where(c => c.Status == status);
        }

        // Chuyển enum sang chuỗi sau khi đã lấy dữ liệu (ToString không dịch được sang SQL).
        var rows = await query.OrderBy(c => c.Name).ToListAsync(cancellationToken);
        return rows.Select(c => new CustomerSummary(c.Id, c.Code, c.Name, c.TaxCode, c.Status.ToString())).ToList();
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.CustomerView)]
    public async Task<ActionResult<CustomerDetails>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var customer = await Read(id, cancellationToken);
        return customer is null
            ? NotFound(new { status = 404, title = "Không tìm thấy khách hàng", code = "customer.not_found" })
            : customer;
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.CustomerUpdate)]
    public async Task<ActionResult<CustomerDetails>> Update(Guid id, UpdateCustomerInput input, CancellationToken ct) =>
        await MutationResponse(id, await operations.Update(id, input, ct), ct);

    [HttpPost("{id:guid}/suspend")]
    [RequirePermission(Permissions.CustomerSuspend)]
    public async Task<ActionResult<CustomerDetails>> Suspend(Guid id, ChangeCustomerStatusInput input, CancellationToken ct) =>
        await MutationResponse(id, await operations.ChangeStatus(id, input, CustomerStatus.Suspended, ct), ct);

    [HttpPost("{id:guid}/reactivate")]
    [RequirePermission(Permissions.CustomerSuspend)]
    public async Task<ActionResult<CustomerDetails>> Reactivate(Guid id, ChangeCustomerStatusInput input, CancellationToken ct) =>
        await MutationResponse(id, await operations.ChangeStatus(id, input, CustomerStatus.Active, ct), ct);

    private async Task<ActionResult<CustomerDetails>> MutationResponse(Guid id, CustomerMutationResult result, CancellationToken ct)
    {
        if (result.Status != 200)
            return StatusCode(result.Status, new
            {
                status = result.Status,
                code = result.Code,
                title = result.Title,
                errors = result.Errors,
                existingCustomer = result.ExistingCustomer
            });
        return Ok(await Read(id, ct));
    }

    private async Task<CustomerDetails?> Read(Guid id, CancellationToken cancellationToken)
    {
        var details = await db.Set<AuditLog>().AsNoTracking().Where(a => a.CustomerId == id)
            .Select(a => new CustomerDetails(a.Customer.Id, a.Customer.Code, a.Customer.Name, a.Customer.TaxCode,
                a.Customer.Address, a.Customer.Representative, a.Customer.Position, a.Customer.ContactPerson,
                a.Customer.Phone, a.Customer.Email, a.Customer.Status.ToString(), a.OccurredAt,
                new CustomerCreator(a.User.Id, a.User.FullName, a.User.Department.Name),
                a.Customer.Version, a.Customer.SuspensionReason, new List<CustomerContractSummary>()))
            .SingleOrDefaultAsync(cancellationToken);
        if (details is null) return null;
        // Chỉ đọc metadata của mọi Hợp đồng để cảnh báo không bỏ sót Người phụ trách khác.
        var contracts = await db.Set<Contract>().AsNoTracking().Where(c => c.CustomerId == id)
            .OrderBy(c => c.Code)
            .Select(c => new CustomerContractSummary(c.Id, c.Code, c.Name, c.Status.ToString()))
            .ToListAsync(cancellationToken);
        return details with { Contracts = contracts };
    }
}
