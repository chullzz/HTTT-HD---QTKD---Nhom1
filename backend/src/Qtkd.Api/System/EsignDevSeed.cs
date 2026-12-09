using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.System;

/// <summary>
/// Mở rộng bộ seed TASK-102 cho môi trường Development (TASK-62, ADR 0015):
/// nạp 5 Phiên ký điện tử (<see cref="EsignSession"/>) phủ đủ 5 trạng thái theo ADR 0015
/// (<c>PendingSend</c>, <c>Signing</c>, <c>Signed</c>, <c>Failed</c>, <c>Cancelled</c>) theo luồng hai bên
/// Ban Giám đốc → Khách hàng, kèm các sự kiện <see cref="OutboxEvent"/> mẫu phục vụ kiểm thử tích hợp retry.
/// </summary>
public sealed class EsignDevSeed(AppDbContext db, TimeProvider clock) : IDevBusinessSeeder
{
    public static readonly Guid PendingSendSessionId = Guid.Parse("51000000-0000-0000-0000-000000000001");
    public static readonly Guid FailedSessionId = Guid.Parse("51000000-0000-0000-0000-000000000002");
    public static readonly Guid SigningSessionId = Guid.Parse("51000000-0000-0000-0000-000000000003");
    public static readonly Guid CancelledSessionId = Guid.Parse("51000000-0000-0000-0000-000000000004");
    public static readonly Guid SignedSessionId = Guid.Parse("51000000-0000-0000-0000-000000000005");

    public static readonly Guid[] AllSessionIds =
    [
        PendingSendSessionId,
        FailedSessionId,
        SigningSessionId,
        CancelledSessionId,
        SignedSessionId,
    ];

    public static readonly Guid PendingCreateOutboxEventId = Guid.Parse("52000000-0000-0000-0000-000000000001");
    public static readonly Guid FailedCreateOutboxEventId = Guid.Parse("52000000-0000-0000-0000-000000000002");
    public static readonly Guid ProcessedCreateOutboxEventId = Guid.Parse("52000000-0000-0000-0000-000000000003");

    public static readonly Guid[] AllOutboxEventIds =
    [
        PendingCreateOutboxEventId,
        FailedCreateOutboxEventId,
        ProcessedCreateOutboxEventId,
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public int Order => 60;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();

        var contracts = await db.Set<Contract>().AsNoTracking()
            .Where(c => c.Id == ContractDevSeed.ApprovedContractId
                || c.Id == ContractDevSeed.ActiveContractId
                || c.Id == ContractDevSeed.ExpiredContractId)
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        if (!contracts.TryGetValue(ContractDevSeed.ApprovedContractId, out var approvedContract)
            || !contracts.TryGetValue(ContractDevSeed.ActiveContractId, out var activeContract)
            || !contracts.TryGetValue(ContractDevSeed.ExpiredContractId, out var expiredContract))
        {
            return;
        }

        var customerIds = new[] { approvedContract.CustomerId, activeContract.CustomerId, expiredContract.CustomerId }.Distinct().ToArray();
        var customers = await db.Set<Customer>().AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var approvedPdf = ResolveContractPdf(approvedContract);
        var activePdf = ResolveContractPdf(activeContract);
        var expiredPdf = ResolveContractPdf(expiredContract);
        if (approvedPdf is null || activePdf is null || expiredPdf is null)
        {
            return;
        }

        var haiAnCustomer = customers.GetValueOrDefault(approvedContract.CustomerId);
        var tanCangCustomer = customers.GetValueOrDefault(activeContract.CustomerId);

        var directorName = IdentitySeed.Users.DucHung.FullName;
        var directorEmail = IdentitySeed.Users.DucHung.Email;
        var directorUserId = IdentitySeed.Users.DucHung.Id;

        var haiAnSignerName = haiAnCustomer?.Representative ?? "Trần Quốc Bảo";
        var haiAnSignerEmail = haiAnCustomer?.Email ?? "thuy.pham@haian-demo.vn";

        var tanCangSignerName = tanCangCustomer?.Representative ?? "Nguyễn Văn Hải";
        var tanCangSignerEmail = tanCangCustomer?.Email ?? "nam.le@tancang-demo.vn";

        var sessionsToSeed = new[]
        {
            // 1. Chờ gửi ký (PendingSend): Hợp đồng Đã duyệt HD-2025-0005, có OutboxEvent Pending chờ worker tạo giao dịch
            new EsignSession
            {
                Id = PendingSendSessionId,
                DocumentType = ApprovalSeed.ContractDocumentType,
                DocumentId = approvedContract.Id,
                PdfFilePath = approvedPdf.StoragePath,
                PdfHash = approvedPdf.ChecksumSha256,
                ExternalTransactionId = null,
                IdempotencyKey = "dev-seed-esign-hd-2025-0005-v1",
                Status = EsignSessionStatuses.PendingSend,
                FailureReason = null,
                RetryCount = 0,
                PreviousSessionId = null,
                SignRounds = SerializeRounds(
                [
                    new EsignSignRoundItem(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Pending, null),
                    new EsignSignRoundItem(2, EsignSignerParties.Customer, haiAnSignerName, haiAnSignerEmail, null, EsignSignRoundStatuses.Pending, null),
                ]),
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = now.AddHours(-2),
                UpdatedAt = null,
            },

            // 2. Ký thất bại (Failed): phiên đầu của HD-2025-0006 hết lượt retry gửi sang dịch vụ ký
            new EsignSession
            {
                Id = FailedSessionId,
                DocumentType = ApprovalSeed.ContractDocumentType,
                DocumentId = activeContract.Id,
                PdfFilePath = activePdf.StoragePath,
                PdfHash = activePdf.ChecksumSha256,
                ExternalTransactionId = null,
                IdempotencyKey = "dev-seed-esign-hd-2025-0006-v1",
                Status = EsignSessionStatuses.Failed,
                FailureReason = "Dịch vụ ký điện tử không phản hồi sau 3 lần thử lại.",
                RetryCount = 3,
                PreviousSessionId = null,
                SignRounds = SerializeRounds(
                [
                    new EsignSignRoundItem(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Failed, null, "Không thể khởi tạo giao dịch ký."),
                    new EsignSignRoundItem(2, EsignSignerParties.Customer, tanCangSignerName, tanCangSignerEmail, null, EsignSignRoundStatuses.Pending, null),
                ]),
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = now.AddDays(-10),
                UpdatedAt = now.AddDays(-10).AddMinutes(15),
            },

            // 3. Đang ký (Signing): phiên gửi lại của HD-2025-0006 (liên kết phiên Failed cũ);
            // Ban Giám đốc đã ký xong lượt 1, đang chờ Khách hàng ký lượt 2
            new EsignSession
            {
                Id = SigningSessionId,
                DocumentType = ApprovalSeed.ContractDocumentType,
                DocumentId = activeContract.Id,
                PdfFilePath = activePdf.StoragePath,
                PdfHash = activePdf.ChecksumSha256,
                ExternalTransactionId = "MOCK-ESIGN-TX-2025-0002",
                IdempotencyKey = "dev-seed-esign-hd-2025-0006-v2",
                Status = EsignSessionStatuses.Signing,
                FailureReason = null,
                RetryCount = 0,
                PreviousSessionId = FailedSessionId,
                SignRounds = SerializeRounds(
                [
                    new EsignSignRoundItem(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddDays(-8), "Ban Giám đốc đã ký số hợp lệ."),
                    new EsignSignRoundItem(2, EsignSignerParties.Customer, tanCangSignerName, tanCangSignerEmail, null, EsignSignRoundStatuses.InProgress, null, "Đang chờ người đại diện Khách hàng ký."),
                ]),
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = now.AddDays(-9),
                UpdatedAt = now.AddDays(-8),
            },

            // 4. Hủy ký (Cancelled): phiên đầu của HD-2025-0007 bị hủy thủ công để đổi thông tin người ký
            new EsignSession
            {
                Id = CancelledSessionId,
                DocumentType = ApprovalSeed.ContractDocumentType,
                DocumentId = expiredContract.Id,
                PdfFilePath = expiredPdf.StoragePath,
                PdfHash = expiredPdf.ChecksumSha256,
                ExternalTransactionId = "MOCK-ESIGN-TX-2025-0003",
                IdempotencyKey = "dev-seed-esign-hd-2025-0007-v1",
                Status = EsignSessionStatuses.Cancelled,
                FailureReason = "Cập nhật thông tin người đại diện ký phía Khách hàng.",
                RetryCount = 0,
                PreviousSessionId = null,
                SignRounds = SerializeRounds(
                [
                    new EsignSignRoundItem(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Cancelled, null),
                    new EsignSignRoundItem(2, EsignSignerParties.Customer, tanCangSignerName, tanCangSignerEmail, null, EsignSignRoundStatuses.Cancelled, null),
                ]),
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = now.AddDays(-395),
                UpdatedAt = now.AddDays(-394),
            },

            // 5. Ký thành công (Signed): phiên gửi lại của HD-2025-0007 (liên kết phiên Cancelled cũ), đủ cả 2 lượt ký
            new EsignSession
            {
                Id = SignedSessionId,
                DocumentType = ApprovalSeed.ContractDocumentType,
                DocumentId = expiredContract.Id,
                PdfFilePath = expiredPdf.StoragePath,
                PdfHash = expiredPdf.ChecksumSha256,
                ExternalTransactionId = "MOCK-ESIGN-TX-2025-0004",
                IdempotencyKey = "dev-seed-esign-hd-2025-0007-v2",
                Status = EsignSessionStatuses.Signed,
                FailureReason = null,
                RetryCount = 0,
                PreviousSessionId = CancelledSessionId,
                SignRounds = SerializeRounds(
                [
                    new EsignSignRoundItem(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddDays(-393), "Ban Giám đốc đã ký số."),
                    new EsignSignRoundItem(2, EsignSignerParties.Customer, tanCangSignerName, tanCangSignerEmail, null, EsignSignRoundStatuses.Signed, now.AddDays(-392), "Khách hàng đã ký số hoàn tất."),
                ]),
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = now.AddDays(-394),
                UpdatedAt = now.AddDays(-392),
            },
        };

        var addedSessions = false;
        foreach (var session in sessionsToSeed)
        {
            var exists = await db.Set<EsignSession>().AnyAsync(
                s => s.Id == session.Id
                    || s.IdempotencyKey == session.IdempotencyKey
                    || (EsignSessionStatuses.ActiveStatuses.Contains(session.Status)
                        && s.DocumentType == session.DocumentType
                        && s.DocumentId == session.DocumentId
                        && EsignSessionStatuses.ActiveStatuses.Contains(s.Status)),
                cancellationToken);
            if (exists)
            {
                continue;
            }

            db.Add(session);
            addedSessions = true;
        }

        if (addedSessions)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await SeedOutboxEventsAsync(now, cancellationToken);
    }

    private async Task SeedOutboxEventsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var outboxItems = new[]
        {
            new OutboxEvent
            {
                Id = PendingCreateOutboxEventId,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new
                {
                    sessionId = PendingSendSessionId,
                    documentType = ApprovalSeed.ContractDocumentType,
                    documentId = ContractDevSeed.ApprovedContractId,
                    idempotencyKey = PendingSendSessionId.ToString(),
                }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = PendingSendSessionId,
                Status = OutboxEventStatuses.Pending,
                RetryCount = 0,
                LastAttemptAt = null,
                CreatedAt = now.AddHours(-2),
            },
            new OutboxEvent
            {
                Id = FailedCreateOutboxEventId,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new
                {
                    sessionId = FailedSessionId,
                    documentType = ApprovalSeed.ContractDocumentType,
                    documentId = ContractDevSeed.ActiveContractId,
                    idempotencyKey = FailedSessionId.ToString(),
                    lastError = "Timeout khi kết nối Dịch vụ ký điện tử sau 3 lần thử lại.",
                }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = FailedSessionId,
                Status = OutboxEventStatuses.Failed,
                RetryCount = 3,
                LastAttemptAt = now.AddDays(-10).AddMinutes(15),
                CreatedAt = now.AddDays(-10),
            },
            new OutboxEvent
            {
                Id = ProcessedCreateOutboxEventId,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new
                {
                    sessionId = SigningSessionId,
                    documentType = ApprovalSeed.ContractDocumentType,
                    documentId = ContractDevSeed.ActiveContractId,
                    idempotencyKey = SigningSessionId.ToString(),
                    externalTransactionId = "MOCK-ESIGN-TX-2025-0002",
                }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = SigningSessionId,
                Status = OutboxEventStatuses.Processed,
                RetryCount = 1,
                LastAttemptAt = now.AddDays(-9).AddMinutes(1),
                CreatedAt = now.AddDays(-9),
            },
        };

        var added = false;
        foreach (var item in outboxItems)
        {
            var exists = await db.Set<OutboxEvent>().AnyAsync(e => e.Id == item.Id, cancellationToken);
            if (exists)
            {
                continue;
            }

            db.Add(item);
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static StoredAttachment? ResolveContractPdf(Contract contract) =>
        StoredAttachments.FromJson(contract.Attachments).FirstOrDefault();

    private static string SerializeRounds(EsignSignRoundItem[] rounds) =>
        JsonSerializer.Serialize(rounds, JsonOptions);
}
