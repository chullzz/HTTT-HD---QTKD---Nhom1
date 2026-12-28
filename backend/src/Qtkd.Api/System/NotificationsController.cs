using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.System;

public record NotificationItem(
    Guid Id,
    string Title,
    string Message,
    string NotificationType,
    string? RelatedEntityType,
    Guid? RelatedEntityId,
    bool IsRead,
    DateTimeOffset? ReadAt,
    DateTimeOffset CreatedAt);

public record UnreadNotificationCount(int Count);

/// <summary>
/// Thông báo của Người dùng nội bộ đang đăng nhập (đề bài mục 4.9): xem danh sách, đếm và đánh dấu đã đọc.
/// Mọi truy vấn lọc theo người nhận nên không ai đọc hay đổi được Thông báo của người khác.
/// </summary>
[ApiController]
[Route("api/v1/notifications")]
public sealed class NotificationsController(AppDbContext db, ICurrentUser currentUser, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<NotificationItem>>> List(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = pageSize is < 1 or > 100 ? 20 : pageSize;

        var query = Mine().AsNoTracking();
        if (unreadOnly) query = query.Where(n => !n.IsRead);

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationItem(n.Id, n.Title, n.Message, n.NotificationType,
                n.RelatedEntityType, n.RelatedEntityId, n.IsRead, n.ReadAt, n.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<NotificationItem>(items, totalCount, page, pageSize,
            (int)Math.Ceiling((double)totalCount / pageSize));
    }

    [HttpGet("unread-count")]
    public async Task<UnreadNotificationCount> CountUnread(CancellationToken ct) =>
        new(await Mine().CountAsync(n => !n.IsRead, ct));

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct)
    {
        if (!await Mine().AnyAsync(n => n.Id == id, ct))
            return NotFound(new { status = 404, title = "Không tìm thấy thông báo", code = "notification.not_found" });

        await MarkRead(Mine().Where(n => n.Id == id), ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await MarkRead(Mine(), ct);
        return NoContent();
    }

    private IQueryable<Notification> Mine() =>
        db.Set<Notification>().Where(n => n.RecipientUserId == currentUser.Id);

    /// <summary>Chỉ đổi Thông báo chưa đọc để đọc lại không ghi đè thời điểm đọc lần đầu.</summary>
    private Task<int> MarkRead(IQueryable<Notification> notifications, CancellationToken ct)
    {
        DateTimeOffset? now = clock.GetUtcNow();
        return notifications.Where(n => !n.IsRead).ExecuteUpdateAsync(
            update => update.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAt, now), ct);
    }
}
