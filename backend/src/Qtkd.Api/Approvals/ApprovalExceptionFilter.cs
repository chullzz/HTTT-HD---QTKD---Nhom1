using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Qtkd.Api.Approvals;

/// <summary>
/// Ánh xạ lỗi của module Phê duyệt sang HTTP ở một chỗ duy nhất, để controller Hợp đồng và controller
/// Phê duyệt không lặp bốn khối catch giống nhau (góp ý P3 của review TASK-11).
/// </summary>
public sealed class ApprovalExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var (status, code) = context.Exception switch
        {
            ApprovalNotFoundException => (StatusCodes.Status404NotFound, "approval.not_found"),
            ApprovalValidationException => (StatusCodes.Status400BadRequest, "approval.validation_failed"),
            ApprovalForbiddenException => (StatusCodes.Status403Forbidden, "approval.forbidden"),
            ApprovalConflictException => (StatusCodes.Status409Conflict, "approval.conflict"),
            _ => (0, string.Empty),
        };

        if (status == 0)
        {
            return;
        }

        context.Result = new ObjectResult(new { status, title = context.Exception.Message, code })
        {
            StatusCode = status,
        };
        context.ExceptionHandled = true;
    }
}
