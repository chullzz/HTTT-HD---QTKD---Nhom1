using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public interface ISigningNotificationDispatcher
{
    Task DispatchAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken);
}

public sealed class DatabaseSigningNotificationDispatcher(
    AppDbContext db,
    TimeProvider clock,
    ILogger<DatabaseSigningNotificationDispatcher> logger) : ISigningNotificationDispatcher
{
    private const int MaxTitleLength = 200;
    private const int MaxNotificationTypeLength = 50;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record SigningNotificationPayload(
        Guid SessionId,
        string? DocumentType,
        Guid? DocumentId,
        string? Purpose,
        int? RoundOrder,
        string? Status,
        string? Reason,
        Guid? RecipientUserId);

    public async Task DispatchAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        SigningNotificationPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<SigningNotificationPayload>(outboxEvent.Payload, JsonOptions);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Bỏ qua thông báo ký điện tử vì dữ liệu sự kiện {OutboxEventId} không hợp lệ.", outboxEvent.Id);
            return;
        }

        if (payload is null || payload.SessionId == Guid.Empty || string.IsNullOrWhiteSpace(payload.Purpose))
        {
            logger.LogWarning("Bỏ qua thông báo ký điện tử vì thiếu thông tin bắt buộc trong sự kiện {OutboxEventId}.", outboxEvent.Id);
            return;
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == payload.SessionId, cancellationToken);
        if (session is null)
        {
            logger.LogWarning("Bỏ qua thông báo ký điện tử vì không tìm thấy Phiên ký {SessionId}.", payload.SessionId);
            return;
        }

        Guid? recipientUserId = null;
        Guid? recipientCustomerAccountId = null;
        string recipientKind;
        Guid recipientId;

        if (payload.Purpose == "SigningRequested")
        {
            var rounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];
            var round = payload.RoundOrder.HasValue
                ? rounds.FirstOrDefault(r => r.Order == payload.RoundOrder.Value)
                : rounds.FirstOrDefault(r => r.Status == EsignSignRoundStatuses.InProgress);

            if (round is null)
            {
                logger.LogWarning("Bỏ qua thông báo lượt ký vì không tìm thấy Lượt ký {RoundOrder} trong Phiên ký {SessionId}.",
                    payload.RoundOrder, session.Id);
                return;
            }

            if (string.Equals(round.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase))
            {
                Guid? customerAccountId = null;
                if (round.SignerUserId is { } explicitCustomerId && explicitCustomerId != Guid.Empty)
                {
                    customerAccountId = await db.Set<CustomerAccount>().AsNoTracking()
                        .Where(a => a.Id == explicitCustomerId)
                        .Select(a => (Guid?)a.Id)
                        .FirstOrDefaultAsync(cancellationToken);
                }

                if (customerAccountId is null && !string.IsNullOrWhiteSpace(round.SignerEmail))
                {
                    var normalizedEmail = round.SignerEmail.Trim().ToLowerInvariant();
                    customerAccountId = await db.Set<CustomerAccount>().AsNoTracking()
                        .Where(a => a.Email.ToLower() == normalizedEmail)
                        .Select(a => (Guid?)a.Id)
                        .FirstOrDefaultAsync(cancellationToken);
                }

                if (customerAccountId is null)
                {
                    logger.LogWarning(
                        "Không tìm thấy Tài khoản khách hàng cho email {SignerEmail} của Phiên ký {SessionId}; bỏ qua thông báo.",
                        round.SignerEmail, session.Id);
                    return;
                }

                recipientCustomerAccountId = customerAccountId.Value;
                recipientKind = "customer";
                recipientId = customerAccountId.Value;
            }
            else if (round.SignerUserId is { } internalUserId && internalUserId != Guid.Empty)
            {
                recipientUserId = internalUserId;
                recipientKind = "user";
                recipientId = internalUserId;
            }
            else
            {
                logger.LogWarning(
                    "Lượt ký nội bộ {RoundOrder} của Phiên ký {SessionId} không có SignerUserId; bỏ qua thông báo.",
                    round.Order, session.Id);
                return;
            }
        }
        else
        {
            var targetUserId = payload.RecipientUserId is { } explicitUserId && explicitUserId != Guid.Empty
                ? explicitUserId
                : session.CreatedBy;

            recipientUserId = targetUserId;
            recipientKind = "user";
            recipientId = targetUserId;
        }

        var notificationId = CreateDeterministicId(outboxEvent.Id, recipientKind, recipientId);
        var existsInLocal = db.Set<Notification>().Local.Any(n => n.Id == notificationId);
        if (existsInLocal || await db.Set<Notification>().AnyAsync(n => n.Id == notificationId, cancellationToken))
        {
            return;
        }

        var (title, message) = BuildContent(payload.Purpose, session, payload.RoundOrder, payload.Reason);
        var notificationType = EsignService.Truncate(payload.Purpose.Trim(), MaxNotificationTypeLength);

        db.Set<Notification>().Add(new Notification
        {
            Id = notificationId,
            RecipientUserId = recipientUserId,
            RecipientCustomerAccountId = recipientCustomerAccountId,
            Title = EsignService.Truncate(title, MaxTitleLength),
            Message = message,
            NotificationType = notificationType,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = session.Id,
            IsRead = false,
            CreatedAt = clock.GetUtcNow(),
        });
    }

    internal static Guid CreateDeterministicId(Guid outboxEventId, string recipientKind, Guid recipientId)
    {
        var raw = Encoding.UTF8.GetBytes($"{outboxEventId:N}:{recipientKind}:{recipientId:N}");
        var hash = SHA256.HashData(raw);
        return new Guid(hash[..16]);
    }

    private static (string Title, string Message) BuildContent(
        string purpose,
        EsignSession session,
        int? roundOrder,
        string? reason)
    {
        var docLabel = session.DocumentType switch
        {
            "Contract" => "Hợp đồng",
            "Addendum" => "Phụ lục hợp đồng",
            "PaymentSheet" => "Bảng thanh toán",
            _ => "Hồ sơ",
        };
        var detailReason = string.IsNullOrWhiteSpace(reason)
            ? session.FailureReason
            : reason.Trim();

        return purpose switch
        {
            "SigningRequested" => (
                $"Có {docLabel.ToLowerInvariant()} cần ký điện tử",
                $"Bạn được chỉ định ký điện tử ở lượt {roundOrder ?? 1} cho {docLabel.ToLowerInvariant()}. Vui lòng kiểm tra tài liệu và hoàn tất ký."),
            "SigningCompleted" => (
                $"Ký điện tử {docLabel.ToLowerInvariant()} hoàn tất",
                $"Tất cả các lượt ký của {docLabel.ToLowerInvariant()} đã hoàn tất thành công."),
            "SigningStopped" => (
                $"Phiên ký {docLabel.ToLowerInvariant()} đã dừng",
                string.IsNullOrWhiteSpace(detailReason)
                    ? $"Phiên ký {docLabel.ToLowerInvariant()} đã bị hủy hoặc dừng xử lý."
                    : $"Phiên ký {docLabel.ToLowerInvariant()} đã bị hủy hoặc dừng xử lý. Lý do: {detailReason}"),
            "SigningDeclined" => (
                $"Từ chối ký điện tử {docLabel.ToLowerInvariant()}",
                string.IsNullOrWhiteSpace(detailReason)
                    ? $"Người ký đã từ chối ký điện tử {docLabel.ToLowerInvariant()}."
                    : $"Người ký đã từ chối ký điện tử {docLabel.ToLowerInvariant()}. Lý do: {detailReason}"),
            "SigningSessionCancelled" => (
                $"Đã hủy phiên ký {docLabel.ToLowerInvariant()}",
                string.IsNullOrWhiteSpace(detailReason)
                    ? $"Phiên ký {docLabel.ToLowerInvariant()} đã bị hủy."
                    : $"Phiên ký {docLabel.ToLowerInvariant()} đã bị hủy. Lý do: {detailReason}"),
            "CustomerSigningDeclined" => (
                $"Khách hàng từ chối ký {docLabel.ToLowerInvariant()}",
                string.IsNullOrWhiteSpace(detailReason)
                    ? $"Khách hàng đã từ chối ký điện tử {docLabel.ToLowerInvariant()}."
                    : $"Khách hàng đã từ chối ký điện tử {docLabel.ToLowerInvariant()}. Lý do: {detailReason}"),
            "SigningResendRequested" => (
                $"Khách hàng đề nghị gửi lại phiên ký {docLabel.ToLowerInvariant()}",
                string.IsNullOrWhiteSpace(detailReason)
                    ? $"Khách hàng đã đề nghị gửi lại phiên ký điện tử cho {docLabel.ToLowerInvariant()}."
                    : $"Khách hàng đã đề nghị gửi lại phiên ký điện tử cho {docLabel.ToLowerInvariant()}. Lý do: {detailReason}"),
            "SigningDispatchFailed" => (
                $"Gửi yêu cầu ký {docLabel.ToLowerInvariant()} thất bại",
                string.IsNullOrWhiteSpace(detailReason)
                    ? $"Hệ thống chưa thể gửi yêu cầu ký điện tử cho {docLabel.ToLowerInvariant()}. Vui lòng kiểm tra và gửi lại."
                    : $"Hệ thống chưa thể gửi yêu cầu ký điện tử cho {docLabel.ToLowerInvariant()}. Lý do: {detailReason}"),
            _ => (
                $"Cập nhật phiên ký {docLabel.ToLowerInvariant()}",
                $"Trạng thái phiên ký {docLabel.ToLowerInvariant()} đã được cập nhật."),
        };
    }
}
