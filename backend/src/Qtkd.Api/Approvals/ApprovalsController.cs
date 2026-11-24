using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>Quyết định của Người duyệt: <c>Approve</c>, <c>RequestRevision</c> hoặc <c>Reject</c>; hai loại sau bắt buộc lý do.</summary>
public record ApprovalDecisionRequest(string Decision, string? Reason);

/// <summary>Danh sách, chi tiết hồ sơ chờ xử lý (PB-04) và quyết định của Người duyệt ở Bước hiện tại (PB-05, PB-06).</summary>
[ApiController]
[Route("api/v1/approvals")]
public class ApprovalsController(IApprovalQueryService queries, IApprovalService approvals, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>
    /// Đồng ý / Yêu cầu sửa / Từ chối ở Bước duyệt hiện tại, dùng chung cho mọi bước (Pháp chế, Ban Giám đốc).
    /// 400: quyết định không hợp lệ hoặc thiếu lý do (APR-03); 403: không phải Người duyệt (APR-01);
    /// 409: bước đã được xử lý hoặc Lượt duyệt đã kết thúc (APR-02).
    /// </summary>
    [HttpPost("{instanceId:guid}/decision")]
    [RequirePermission(Permissions.ApprovalView)]
    [RequirePermission(Permissions.ApprovalReview)]
    public async Task<IActionResult> Decide(Guid instanceId, ApprovalDecisionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            // Không phân biệt hoa thường; chỉ nhận đúng tên hành động (không nhận số như "0").
            switch (Enum.GetNames<ApprovalAction>().FirstOrDefault(name => name.Equals(request.Decision, StringComparison.OrdinalIgnoreCase)))
            {
                case nameof(ApprovalAction.Approve):
                    await approvals.ApproveAsync(instanceId, currentUser.Id, request.Reason, cancellationToken);
                    break;
                case nameof(ApprovalAction.RequestRevision):
                    await approvals.RequestRevisionAsync(instanceId, currentUser.Id, request.Reason ?? string.Empty, cancellationToken);
                    break;
                case nameof(ApprovalAction.Reject):
                    await approvals.RejectAsync(instanceId, currentUser.Id, request.Reason ?? string.Empty, cancellationToken);
                    break;
                default:
                    return Problem(detail: "Quyết định phải là Approve, RequestRevision hoặc Reject.", statusCode: StatusCodes.Status400BadRequest);
            }

            return NoContent();
        }
        catch (ApprovalValidationException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (ApprovalNotFoundException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (ApprovalForbiddenException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status403Forbidden);
        }
        catch (ApprovalConflictException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    /// <summary>Danh sách Hồ sơ đang chờ người đăng nhập xử lý; không có Hồ sơ nào thì trả danh sách rỗng.</summary>
    [HttpGet("pending")]
    [RequirePermission(Permissions.ApprovalView)]
    public async Task<ActionResult<IReadOnlyList<PendingApprovalItem>>> GetPending(CancellationToken cancellationToken) =>
        Ok(await queries.GetPendingAsync(cancellationToken));

    /// <summary>Chi tiết Hồ sơ theo Lượt duyệt: nội dung, tệp đính kèm, tiến độ, ý kiến người duyệt trước.</summary>
    [HttpGet("{instanceId:guid}")]
    public async Task<ActionResult<ApprovalInstanceDetail>> GetDetail(Guid instanceId, CancellationToken cancellationToken)
    {
        try
        {
            return await queries.GetDetailAsync(instanceId, cancellationToken);
        }
        catch (ApprovalNotFoundException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (ApprovalForbiddenException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status403Forbidden);
        }
    }

    /// <summary>Tải Tệp đính kèm của Hồ sơ trong Lượt duyệt, cùng quyền với xem chi tiết.</summary>
    [HttpGet("{instanceId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(Guid instanceId, Guid attachmentId, CancellationToken cancellationToken)
    {
        try
        {
            var file = await queries.OpenAttachmentAsync(instanceId, attachmentId, cancellationToken);
            return File(file.Content, file.ContentType, file.FileName);
        }
        catch (ApprovalNotFoundException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (ApprovalForbiddenException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status403Forbidden);
        }
    }
}
