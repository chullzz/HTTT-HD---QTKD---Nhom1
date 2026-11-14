using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>Danh sách, chi tiết và quyết định của Người duyệt tại Bước hiện tại (PB-04, PB-06).</summary>
[ApiController]
[Route("api/v1/approvals")]
public class ApprovalsController(
    IApprovalQueryService queries,
    IApprovalService approvals,
    ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Danh sách Hồ sơ đang chờ người đăng nhập xử lý; không có Hồ sơ nào thì trả danh sách rỗng.</summary>
    [HttpGet("pending")]
    public async Task<ActionResult<IReadOnlyList<PendingApprovalItem>>> GetPending(CancellationToken cancellationToken) =>
        Ok(await queries.GetPendingAsync(cancellationToken));

    /// <summary>Chi tiết Hồ sơ theo Lượt duyệt: nội dung, tệp đính kèm, tiến độ, ý kiến người duyệt trước.</summary>
    [HttpGet("{instanceId:guid}")]
    [HttpGet("instances/{instanceId:guid}")]
    public async Task<ActionResult<ApprovalInstanceDetail>> GetDetail(Guid instanceId, CancellationToken cancellationToken) =>
        await queries.GetDetailAsync(instanceId, cancellationToken);

    [HttpPost("{instanceId:guid}/decision")]
    [HttpPost("instances/{instanceId:guid}/decision")]
    public async Task<ActionResult<ApprovalInstanceDetail>> Decide(
        Guid instanceId,
        ApprovalDecisionInput input,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.Decision)
            || !Enum.TryParse<ApprovalAction>(input.Decision, ignoreCase: true, out var action)
            || !Enum.IsDefined(action))
        {
            return BadRequest(new { status = 400, title = "Quyết định phê duyệt không hợp lệ.", code = "approval.invalid_decision" });
        }

        _ = action switch
        {
            ApprovalAction.Approve => await approvals.ApproveAsync(instanceId, currentUser.Id, input.Reason, cancellationToken),
            ApprovalAction.RequestRevision => await approvals.RequestRevisionAsync(instanceId, currentUser.Id, input.Reason ?? string.Empty, cancellationToken),
            ApprovalAction.Reject => await approvals.RejectAsync(instanceId, currentUser.Id, input.Reason ?? string.Empty, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

        return await queries.GetDetailAsync(instanceId, cancellationToken);
    }

    /// <summary>Tải Tệp đính kèm của Hồ sơ trong Lượt duyệt, cùng quyền với xem chi tiết.</summary>
    [HttpGet("{instanceId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(Guid instanceId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var file = await queries.OpenAttachmentAsync(instanceId, attachmentId, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
