using Microsoft.AspNetCore.Mvc;

namespace Qtkd.Api.Approvals;

/// <summary>API chỉ đọc cho danh sách và chi tiết hồ sơ chờ xử lý (PB-04). Các thao tác duyệt thuộc TASK-10, TASK-11.</summary>
[ApiController]
[Route("api/v1/approvals")]
public class ApprovalsController(IApprovalQueryService queries) : ControllerBase
{
    /// <summary>Danh sách Hồ sơ đang chờ người đăng nhập xử lý; không có Hồ sơ nào thì trả danh sách rỗng.</summary>
    [HttpGet("pending")]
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
