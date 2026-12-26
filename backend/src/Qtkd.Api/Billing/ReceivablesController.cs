using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Billing;

/// <summary>Theo dõi công nợ khách hàng (UC-44, PB-46). Chỉ đọc.</summary>
[ApiController]
[Route("api/v1/receivables")]
[RequirePermission(Permissions.SettlementView)]
public sealed class ReceivablesController(ReceivableQueries queries) : ControllerBase
{
    // Nhận chuỗi rồi tự kiểm tra để lỗi trả về bằng tiếng Việt và nằm đúng ô lọc.
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? customerId,
        [FromQuery] string? status,
        [FromQuery] string? dueFrom,
        [FromQuery] string? dueTo,
        CancellationToken ct)
    {
        Guid? customer = null;
        if (!string.IsNullOrWhiteSpace(customerId))
        {
            if (Guid.TryParse(customerId, out var parsed)) customer = parsed;
            else ModelState.AddModelError(nameof(customerId), "Khách hàng không hợp lệ.");
        }

        status = string.IsNullOrWhiteSpace(status) ? null : status;
        if (status is not null && !ReceivableStatuses.All.Contains(status))
        {
            ModelState.AddModelError(nameof(status), "Trạng thái Công nợ không hợp lệ.");
        }

        var from = ParseDay(dueFrom, nameof(dueFrom), "Từ ngày");
        var to = ParseDay(dueTo, nameof(dueTo), "Đến ngày");
        if (from > to)
        {
            ModelState.AddModelError(nameof(dueFrom), "Từ ngày phải trước hoặc bằng Đến ngày.");
        }

        return ModelState.IsValid
            ? Ok(await queries.ListAsync(new ReceivableFilter(customer, status, from, to), ct))
            : ValidationProblem(title: "Bộ lọc Công nợ chưa hợp lệ.", modelStateDictionary: ModelState);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        await queries.DetailAsync(id, ct) is { } detail
            ? Ok(detail)
            : NotFound(new { title = "Không tìm thấy khoản Công nợ." });

    private DateOnly? ParseDay(string? text, string field, string label)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return day;

        ModelState.AddModelError(field, $"{label} không đúng định dạng ngày.");
        return null;
    }
}
