using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Customers;

public record CustomerSummary(Guid Id, string Code, string Name, string TaxCode, string Status);

[ApiController]
[Route("api/customers")]
public class CustomersController(AppDbContext db) : ControllerBase
{
    /// <summary>Danh sách khách hàng, lọc theo trạng thái (<c>?status=Active</c>); dùng cho ô chọn khách hàng khi lập Hợp đồng.</summary>
    [HttpGet]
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
}
