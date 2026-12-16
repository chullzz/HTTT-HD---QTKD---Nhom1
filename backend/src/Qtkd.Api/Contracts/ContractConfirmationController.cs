using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Contracts;

public record SendContractConfirmationRequest(DateTimeOffset? DueDate);

public record SendContractConfirmationResponse(
    Guid Id,
    string Code,
    string Status,
    string CustomerConfirmationStatus,
    DateTimeOffset ConfirmationSentAt,
    DateTimeOffset? ConfirmationDueAt,
    int Version,
    int ContentVersion);

/// <summary>
/// Endpoint nội bộ để Nhân viên Kinh doanh phụ trách gửi Hợp đồng/Phụ lục đã duyệt sang Cổng khách hàng
/// chờ Khách hàng xác nhận trước khi ký điện tử (CONTEXT.md, UC-52, UC-53).
/// Tách khỏi <see cref="ContractsController"/> để tránh conflict với các task sửa Hợp đồng.
/// </summary>
[ApiController]
[Route("api/v1/contracts")]
public class ContractConfirmationController(
    AppDbContext db,
    ICurrentUser currentUser) : ControllerBase
{
    private static readonly JsonSerializerOptions CamelCaseJson = new(JsonSerializerDefaults.Web);

    [HttpPost("{id:guid}/send-confirmation")]
    [RequirePermission(Permissions.ContractView)]
    public async Task<IActionResult> SendForConfirmation(
        Guid id,
        [FromBody] SendContractConfirmationRequest? request,
        CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>()
            .SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (contract is null)
        {
            return NotFound();
        }

        if (contract.CreatedBy != currentUser.Id)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền gửi xác nhận",
                Detail = "Chỉ Người phụ trách hồ sơ mới được gửi xác nhận tới Khách hàng."
            });
        }

        if (contract.Status is not (ContractStatus.Approved or ContractStatus.Active))
        {
            return Conflict(new ProblemDetails
            {
                Title = "Trạng thái hồ sơ không hợp lệ",
                Detail = "Chỉ có thể gửi xác nhận đối với Hợp đồng hoặc Phụ lục đã được phê duyệt hoặc đang hiệu lực."
            });
        }

        if (contract.CustomerConfirmationStatus == CustomerConfirmationStatus.Confirmed)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Hồ sơ đã được khách hàng xác nhận",
                Detail = "Khách hàng đã xác nhận phiên bản hiện tại của hồ sơ này."
            });
        }

        var now = DateTimeOffset.UtcNow;
        if (request?.DueDate is { } dueDate && dueDate <= now)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["dueDate"] = ["Thời hạn phản hồi phải sau thời điểm hiện tại."]
            }));
        }

        var statusBefore = contract.CustomerConfirmationStatus.ToString();
        contract.CustomerConfirmationStatus = CustomerConfirmationStatus.PendingConfirmation;
        contract.ConfirmationSentAt = now;
        contract.ConfirmationDueAt = request?.DueDate;
        contract.Version += 1;
        contract.UpdatedAt = now;

        var entityType = contract.IsAddendum ? "Addendum" : "Contract";
        var docLabel = contract.IsAddendum ? "Phụ lục" : "Hợp đồng";

        var customerAccountId = await db.Set<CustomerAccount>()
            .AsNoTracking()
            .Where(a => a.CustomerId == contract.CustomerId && a.Status == "Active")
            .Select(a => (Guid?)a.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (customerAccountId.HasValue)
        {
            db.Add(new Notification
            {
                Id = Guid.NewGuid(),
                RecipientCustomerAccountId = customerAccountId.Value,
                Title = $"{docLabel} {contract.Code} đang chờ xác nhận",
                Message = $"Công ty ABC đã gửi {docLabel} {contract.Code} lên Cổng khách hàng để quý khách rà soát và xác nhận.",
                NotificationType = "DocumentSentForConfirmation",
                RelatedEntityType = entityType,
                RelatedEntityId = contract.Id,
                CreatedAt = now
            });
        }

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "SendContractForConfirmation",
            EntityType = entityType,
            EntityId = contract.Id,
            EntityCode = contract.Code,
            StatusBefore = statusBefore,
            StatusAfter = CustomerConfirmationStatus.PendingConfirmation.ToString(),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            ChangesJson = JsonSerializer.Serialize(new
            {
                before = new { customerConfirmationStatus = statusBefore },
                after = new
                {
                    customerConfirmationStatus = CustomerConfirmationStatus.PendingConfirmation.ToString(),
                    confirmationSentAt = now,
                    confirmationDueAt = request?.DueDate
                }
            }, CamelCaseJson),
            CreatedAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Hồ sơ vừa được cập nhật đồng thời",
                Detail = "Hồ sơ vừa thay đổi bởi một thao tác khác. Vui lòng tải lại và thử lại."
            });
        }

        return Ok(new SendContractConfirmationResponse(
            contract.Id,
            contract.Code,
            contract.Status.ToString(),
            contract.CustomerConfirmationStatus.ToString(),
            now,
            contract.ConfirmationDueAt,
            contract.Version,
            contract.ContentVersion));
    }
}
