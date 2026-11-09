using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Customers;

public record CustomerCreator(Guid Id, string FullName, string DepartmentName);
public record CustomerDetails(Guid Id, string Code, string Name, string TaxCode, string Address,
    string Representative, string? Position, string ContactPerson, string Phone, string? Email,
    string Status, DateTimeOffset CreatedAt, CustomerCreator CreatedBy);

[ApiController]
[Authorize(Roles = "NV_KINH_DOANH,TP_KINH_DOANH")]
[Route("api/v1/customers")]
public class CustomersController(AppDbContext db, CreateCustomer createCustomer, ILogger<CustomersController> logger) : ControllerBase
{
    [HttpPost]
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

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CustomerDetails>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var customer = await Read(id, cancellationToken);
        return customer is null
            ? NotFound(new { status = 404, title = "Không tìm thấy khách hàng", code = "customer.not_found" })
            : customer;
    }

    private Task<CustomerDetails?> Read(Guid id, CancellationToken cancellationToken) =>
        db.Set<AuditLog>().AsNoTracking().Where(a => a.CustomerId == id)
            .Select(a => new CustomerDetails(a.Customer.Id, a.Customer.Code, a.Customer.Name, a.Customer.TaxCode,
                a.Customer.Address, a.Customer.Representative, a.Customer.Position, a.Customer.ContactPerson,
                a.Customer.Phone, a.Customer.Email, a.Customer.Status.ToString(), a.OccurredAt,
                new CustomerCreator(a.User.Id, a.User.FullName, a.User.Department.Name)))
            .SingleOrDefaultAsync(cancellationToken);
}
