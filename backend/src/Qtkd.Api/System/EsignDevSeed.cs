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
/// Mở rộng bộ seed Phiên ký điện tử (10 phiên phủ đủ 5 trạng thái, cả Hợp đồng và Phụ lục)
/// và 10 sự kiện <see cref="OutboxEvent"/> cho môi trường Development (TASK-62, TASK-82, ADR 0015).
/// </summary>
public sealed class EsignDevSeed(
    AppDbContext db,
    TimeProvider clock,
    ILogger<EsignDevSeed> logger) : IDevBusinessSeeder
{
    // 5 Id phiên ký gốc từ TASK-62
    public static readonly Guid PendingSendSessionId = Guid.Parse("51000000-0000-0000-0000-000000000001");
    public static readonly Guid FailedSessionId = Guid.Parse("51000000-0000-0000-0000-000000000002");
    public static readonly Guid SigningSessionId = Guid.Parse("51000000-0000-0000-0000-000000000003");
    public static readonly Guid CancelledSessionId = Guid.Parse("51000000-0000-0000-0000-000000000004");
    public static readonly Guid SignedSessionId = Guid.Parse("51000000-0000-0000-0000-000000000005");

    // 5 Id phiên ký mở rộng (TASK-82)
    public static readonly Guid SignedContract2SessionId = Guid.Parse("51000000-0000-0000-0000-000000000006");
    public static readonly Guid SignedContract3SessionId = Guid.Parse("51000000-0000-0000-0000-000000000007");
    public static readonly Guid SignedContract4SessionId = Guid.Parse("51000000-0000-0000-0000-000000000008");
    public static readonly Guid SigningContract3ApprovedSessionId = Guid.Parse("51000000-0000-0000-0000-000000000009");
    public static readonly Guid SignedAddendum1SessionId = Guid.Parse("51000000-0000-0000-0000-000000000010");

    public static readonly Guid[] AllSessionIds =
    [
        PendingSendSessionId,
        FailedSessionId,
        SigningSessionId,
        CancelledSessionId,
        SignedSessionId,
        SignedContract2SessionId,
        SignedContract3SessionId,
        SignedContract4SessionId,
        SigningContract3ApprovedSessionId,
        SignedAddendum1SessionId,
    ];

    // 3 Id Outbox gốc từ TASK-62 + 7 Id mở rộng
    public static readonly Guid PendingCreateOutboxEventId = Guid.Parse("52000000-0000-0000-0000-000000000001");
    public static readonly Guid FailedCreateOutboxEventId = Guid.Parse("52000000-0000-0000-0000-000000000002");
    public static readonly Guid ProcessedCreateOutboxEventId = Guid.Parse("52000000-0000-0000-0000-000000000003");
    public static readonly Guid OutboxEvent4Id = Guid.Parse("52000000-0000-0000-0000-000000000004");
    public static readonly Guid OutboxEvent5Id = Guid.Parse("52000000-0000-0000-0000-000000000005");
    public static readonly Guid OutboxEvent6Id = Guid.Parse("52000000-0000-0000-0000-000000000006");
    public static readonly Guid OutboxEvent7Id = Guid.Parse("52000000-0000-0000-0000-000000000007");
    public static readonly Guid OutboxEvent8Id = Guid.Parse("52000000-0000-0000-0000-000000000008");
    public static readonly Guid OutboxEvent9Id = Guid.Parse("52000000-0000-0000-0000-000000000009");
    public static readonly Guid OutboxEvent10Id = Guid.Parse("52000000-0000-0000-0000-000000000010");

    public static readonly Guid[] AllOutboxEventIds =
    [
        PendingCreateOutboxEventId,
        FailedCreateOutboxEventId,
        ProcessedCreateOutboxEventId,
        OutboxEvent4Id,
        OutboxEvent5Id,
        OutboxEvent6Id,
        OutboxEvent7Id,
        OutboxEvent8Id,
        OutboxEvent9Id,
        OutboxEvent10Id,
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public int Order => 60;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        await SeedEsignSessionsAsync(now, cancellationToken);
        await SeedOutboxEventsAsync(now, cancellationToken);
    }

    private async Task SeedEsignSessionsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.Set<EsignSession>().AnyAsync(cancellationToken))
        {
            logger.LogInformation("Bỏ qua seed bảng esign_sessions vì đã có dữ liệu.");
            return;
        }

        var requiredContractIds = new[]
        {
            ContractDevSeed.ApprovedContractId,
            ContractDevSeed.ActiveContractId,
            ContractDevSeed.ExpiredContractId,
            ContractDevSeed.ActiveContract2Id,
            ContractDevSeed.ActiveContract3Id,
            ContractDevSeed.ActiveContract4Id,
            ContractDevSeed.ApprovedContract3Id,
            ContractDevSeed.ActiveAddendumId,
        };

        var contracts = await db.Set<Contract>().AsNoTracking()
            .Where(c => requiredContractIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var customerIds = contracts.Values.Select(c => c.CustomerId).Distinct().ToArray();
        var customers = await db.Set<Customer>().AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var customerAccountEmails = await db.Set<CustomerAccount>().AsNoTracking()
            .Where(a => a.CustomerId != null && customerIds.Contains(a.CustomerId.Value))
            .ToDictionaryAsync(a => a.CustomerId!.Value, a => a.Email, cancellationToken);

        var directorName = IdentitySeed.Users.DucHung.FullName;
        var directorEmail = IdentitySeed.Users.DucHung.Email;
        var directorUserId = IdentitySeed.Users.DucHung.Id;

        var sessions = new List<EsignSession>();
        var skipped = 0;

        void TryAddSession(
            Guid id,
            Guid contractId,
            string docType,
            string? externalTxId,
            string idempotencyKey,
            string status,
            string? failureReason,
            int retryCount,
            Guid? previousSessionId,
            Guid createdBy,
            DateTimeOffset createdAt,
            DateTimeOffset? updatedAt,
            Func<string, string, List<EsignSignRoundItem>> buildRounds)
        {
            if (!contracts.TryGetValue(contractId, out var contract))
            {
                skipped++;
                return;
            }

            var pdf = ResolveContractPdf(contract);
            if (pdf is null)
            {
                skipped++;
                return;
            }

            if (previousSessionId is { } prevId && sessions.All(s => s.Id != prevId))
            {
                skipped++;
                return;
            }

            var customer = customers.GetValueOrDefault(contract.CustomerId);
            var signerName = customer?.Representative ?? "Người đại diện Khách hàng";
            var signerEmail = customerAccountEmails.GetValueOrDefault(contract.CustomerId)
                ?? customer?.Email
                ?? "khachhang@demo.vn";

            sessions.Add(new EsignSession
            {
                Id = id,
                DocumentType = docType,
                DocumentId = contract.Id,
                PdfFilePath = pdf.StoragePath,
                PdfHash = pdf.ChecksumSha256,
                ExternalTransactionId = externalTxId,
                IdempotencyKey = idempotencyKey,
                Status = status,
                FailureReason = failureReason,
                RetryCount = retryCount,
                PreviousSessionId = previousSessionId,
                SignRounds = JsonSerializer.Serialize(buildRounds(signerName, signerEmail), JsonOptions),
                CreatedBy = createdBy,
                CreatedAt = createdAt,
                UpdatedAt = updatedAt,
            });
        }

        // 1-5: 5 phiên ký gốc từ TASK-62 (giữ nguyên Id, liên kết retry)
        TryAddSession(PendingSendSessionId, ContractDevSeed.ApprovedContractId, ApprovalSeed.ContractDocumentType,
            null, "dev-seed-esign-hd-2025-0005-v1", EsignSessionStatuses.PendingSend, null, 0, null,
            IdentitySeed.Users.MinhAnh.Id, now.AddHours(-2), null,
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Pending, null),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.Pending, null),
            ]);

        TryAddSession(FailedSessionId, ContractDevSeed.ActiveContractId, ApprovalSeed.ContractDocumentType,
            null, "dev-seed-esign-hd-2025-0006-v1", EsignSessionStatuses.Failed,
            "Dịch vụ ký điện tử không phản hồi sau 3 lần thử lại.", 3, null,
            IdentitySeed.Users.MinhAnh.Id, now.AddDays(-10), now.AddDays(-10).AddMinutes(15),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Failed, null, "Không thể khởi tạo giao dịch ký."),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.Pending, null),
            ]);

        TryAddSession(SigningSessionId, ContractDevSeed.ActiveContractId, ApprovalSeed.ContractDocumentType,
            "MOCK-ESIGN-TX-2025-0002", "dev-seed-esign-hd-2025-0006-v2", EsignSessionStatuses.Signing, null, 0, FailedSessionId,
            IdentitySeed.Users.MinhAnh.Id, now.AddDays(-9), now.AddDays(-8),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddDays(-8), "Ban Giám đốc đã ký số hợp lệ."),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.InProgress, null, "Đang chờ người đại diện Khách hàng ký."),
            ]);

        TryAddSession(CancelledSessionId, ContractDevSeed.ExpiredContractId, ApprovalSeed.ContractDocumentType,
            "MOCK-ESIGN-TX-2025-0003", "dev-seed-esign-hd-2025-0007-v1", EsignSessionStatuses.Cancelled,
            "Cập nhật thông tin người đại diện ký phía Khách hàng.", 0, null,
            IdentitySeed.Users.MinhAnh.Id, now.AddDays(-395), now.AddDays(-394),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Cancelled, null),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.Cancelled, null),
            ]);

        TryAddSession(SignedSessionId, ContractDevSeed.ExpiredContractId, ApprovalSeed.ContractDocumentType,
            "MOCK-ESIGN-TX-2025-0004", "dev-seed-esign-hd-2025-0007-v2", EsignSessionStatuses.Signed, null, 0, CancelledSessionId,
            IdentitySeed.Users.MinhAnh.Id, now.AddDays(-394), now.AddDays(-392),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddDays(-393), "Ban Giám đốc đã ký số."),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.Signed, now.AddDays(-392), "Khách hàng đã ký số hoàn tất."),
            ]);

        // 6-10: 5 phiên ký mở rộng (TASK-82)
        TryAddSession(SignedContract2SessionId, ContractDevSeed.ActiveContract2Id, ApprovalSeed.ContractDocumentType,
            "MOCK-ESIGN-TX-2025-0005", "dev-seed-esign-hd-2025-0009-v1", EsignSessionStatuses.Signed, null, 0, null,
            IdentitySeed.Users.VanBinh.Id, now.AddDays(-96), now.AddDays(-95),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddDays(-96).AddHours(2), "Ban Giám đốc đã ký số."),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.Signed, now.AddDays(-95), "Khách hàng Hải An đã ký số."),
            ]);

        TryAddSession(SignedContract3SessionId, ContractDevSeed.ActiveContract3Id, ApprovalSeed.ContractDocumentType,
            "MOCK-ESIGN-TX-2025-0006", "dev-seed-esign-hd-2025-0010-v1", EsignSessionStatuses.Signed, null, 0, null,
            IdentitySeed.Users.MinhAnh.Id, now.AddDays(-81), now.AddDays(-80),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddDays(-81).AddHours(3), "Ban Giám đốc đã ký số."),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.Signed, now.AddDays(-80), "Khách hàng Gemadept đã ký số."),
            ]);

        TryAddSession(SignedContract4SessionId, ContractDevSeed.ActiveContract4Id, ApprovalSeed.ContractDocumentType,
            "MOCK-ESIGN-TX-2025-0007", "dev-seed-esign-hd-2025-0011-v1", EsignSessionStatuses.Signed, null, 0, null,
            IdentitySeed.Users.MinhAnh.Id, now.AddDays(-71), now.AddDays(-70),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddDays(-71).AddHours(2), "Ban Giám đốc đã ký số."),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.Signed, now.AddDays(-70), "Khách hàng Sotrans đã ký số."),
            ]);

        TryAddSession(SigningContract3ApprovedSessionId, ContractDevSeed.ApprovedContract3Id, ApprovalSeed.ContractDocumentType,
            "MOCK-ESIGN-TX-2025-0008", "dev-seed-esign-hd-2025-0013-v1", EsignSessionStatuses.Signing, null, 0, null,
            IdentitySeed.Users.VanBinh.Id, now.AddHours(-12), now.AddHours(-6),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddHours(-6), "Ban Giám đốc đã ký số."),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.InProgress, null, "Đang chờ Transimex ký số trên Cổng khách hàng."),
            ]);

        TryAddSession(SignedAddendum1SessionId, ContractDevSeed.ActiveAddendumId, ApprovalSeed.AddendumDocumentType,
            "MOCK-ESIGN-TX-2025-0009", "dev-seed-esign-hd-2025-0006-pl01-v1", EsignSessionStatuses.Signed, null, 0, null,
            IdentitySeed.Users.MinhAnh.Id, now.AddDays(-46), now.AddDays(-45),
            (name, email) =>
            [
                new(1, EsignSignerParties.Director, directorName, directorEmail, directorUserId, EsignSignRoundStatuses.Signed, now.AddDays(-46).AddHours(4), "Ban Giám đốc đã ký Phụ lục 01."),
                new(2, EsignSignerParties.Customer, name, email, null, EsignSignRoundStatuses.Signed, now.AddDays(-45), "Khách hàng Tân Cảng đã ký Phụ lục 01."),
            ]);

        if (skipped > 0)
        {
            logger.LogWarning(
                "Bỏ qua {SkippedCount} bản ghi esign_sessions vì thiếu Hợp đồng/Phụ lục mẫu hoặc tệp PDF tương ứng.",
                skipped);
        }

        if (sessions.Count > 0)
        {
            db.AddRange(sessions);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task SeedOutboxEventsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.Set<OutboxEvent>().AnyAsync(cancellationToken))
        {
            logger.LogInformation("Bỏ qua seed bảng outbox_events vì đã có dữ liệu.");
            return;
        }

        var existingSessionIds = await db.Set<EsignSession>().AsNoTracking()
            .Where(s => AllSessionIds.Contains(s.Id))
            .Select(s => s.Id)
            .ToHashSetAsync(cancellationToken);

        var candidates = new (OutboxEvent Event, Guid? RequiredSessionId)[]
        {
            (new OutboxEvent
            {
                Id = PendingCreateOutboxEventId,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new { sessionId = PendingSendSessionId, documentType = ApprovalSeed.ContractDocumentType, documentId = ContractDevSeed.ApprovedContractId, idempotencyKey = PendingSendSessionId.ToString() }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = PendingSendSessionId,
                Status = OutboxEventStatuses.Pending,
                RetryCount = 0,
                CreatedAt = now.AddHours(-2),
            }, PendingSendSessionId),
            (new OutboxEvent
            {
                Id = FailedCreateOutboxEventId,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new { sessionId = FailedSessionId, documentType = ApprovalSeed.ContractDocumentType, documentId = ContractDevSeed.ActiveContractId, idempotencyKey = FailedSessionId.ToString(), lastError = "Timeout khi kết nối Dịch vụ ký điện tử sau 3 lần thử lại." }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = FailedSessionId,
                Status = OutboxEventStatuses.Failed,
                RetryCount = 3,
                LastAttemptAt = now.AddDays(-10).AddMinutes(15),
                CreatedAt = now.AddDays(-10),
            }, FailedSessionId),
            (new OutboxEvent
            {
                Id = ProcessedCreateOutboxEventId,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new { sessionId = SigningSessionId, documentType = ApprovalSeed.ContractDocumentType, documentId = ContractDevSeed.ActiveContractId, externalTransactionId = "MOCK-ESIGN-TX-2025-0002" }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = SigningSessionId,
                Status = OutboxEventStatuses.Processed,
                RetryCount = 1,
                LastAttemptAt = now.AddDays(-9).AddMinutes(1),
                CreatedAt = now.AddDays(-9),
            }, SigningSessionId),
            (new OutboxEvent
            {
                Id = OutboxEvent4Id,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new { sessionId = SignedContract2SessionId, documentType = ApprovalSeed.ContractDocumentType, documentId = ContractDevSeed.ActiveContract2Id, externalTransactionId = "MOCK-ESIGN-TX-2025-0005" }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = SignedContract2SessionId,
                Status = OutboxEventStatuses.Processed,
                RetryCount = 0,
                LastAttemptAt = now.AddDays(-96).AddMinutes(1),
                CreatedAt = now.AddDays(-96),
            }, SignedContract2SessionId),
            (new OutboxEvent
            {
                Id = OutboxEvent5Id,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new { sessionId = SignedContract3SessionId, documentType = ApprovalSeed.ContractDocumentType, documentId = ContractDevSeed.ActiveContract3Id, externalTransactionId = "MOCK-ESIGN-TX-2025-0006" }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = SignedContract3SessionId,
                Status = OutboxEventStatuses.Processed,
                RetryCount = 0,
                LastAttemptAt = now.AddDays(-81).AddMinutes(1),
                CreatedAt = now.AddDays(-81),
            }, SignedContract3SessionId),
            (new OutboxEvent
            {
                Id = OutboxEvent6Id,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new { sessionId = SignedContract4SessionId, documentType = ApprovalSeed.ContractDocumentType, documentId = ContractDevSeed.ActiveContract4Id, externalTransactionId = "MOCK-ESIGN-TX-2025-0007" }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = SignedContract4SessionId,
                Status = OutboxEventStatuses.Processed,
                RetryCount = 0,
                LastAttemptAt = now.AddDays(-71).AddMinutes(1),
                CreatedAt = now.AddDays(-71),
            }, SignedContract4SessionId),
            (new OutboxEvent
            {
                Id = OutboxEvent7Id,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new { sessionId = SigningContract3ApprovedSessionId, documentType = ApprovalSeed.ContractDocumentType, documentId = ContractDevSeed.ApprovedContract3Id, externalTransactionId = "MOCK-ESIGN-TX-2025-0008" }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = SigningContract3ApprovedSessionId,
                Status = OutboxEventStatuses.Processed,
                RetryCount = 0,
                LastAttemptAt = now.AddHours(-12).AddMinutes(1),
                CreatedAt = now.AddHours(-12),
            }, SigningContract3ApprovedSessionId),
            (new OutboxEvent
            {
                Id = OutboxEvent8Id,
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new { sessionId = SignedAddendum1SessionId, documentType = ApprovalSeed.AddendumDocumentType, documentId = ContractDevSeed.ActiveAddendumId, externalTransactionId = "MOCK-ESIGN-TX-2025-0009" }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = SignedAddendum1SessionId,
                Status = OutboxEventStatuses.Processed,
                RetryCount = 0,
                LastAttemptAt = now.AddDays(-46).AddMinutes(1),
                CreatedAt = now.AddDays(-46),
            }, SignedAddendum1SessionId),
            (new OutboxEvent
            {
                Id = OutboxEvent9Id,
                EventType = "Notification.SendEmail",
                Payload = JsonSerializer.Serialize(new { recipientEmail = "portal@haian-demo.vn", template = "ContractPendingConfirmation", contractCode = "HD-2025-0005" }, JsonOptions),
                RelatedEntityType = nameof(Contract),
                RelatedEntityId = ContractDevSeed.ApprovedContractId,
                Status = OutboxEventStatuses.Pending,
                RetryCount = 0,
                CreatedAt = now.AddHours(-3),
            }, null),
            (new OutboxEvent
            {
                Id = OutboxEvent10Id,
                EventType = "Notification.SendEmail",
                Payload = JsonSerializer.Serialize(new { recipientEmail = "portal@tancang-demo.vn", template = "PaymentSheetPublished", paymentSheetCode = "TT-2025-0002" }, JsonOptions),
                RelatedEntityType = nameof(Contract),
                RelatedEntityId = ContractDevSeed.ActiveContractId,
                Status = OutboxEventStatuses.Failed,
                RetryCount = 2,
                LastAttemptAt = now.AddHours(-1),
                CreatedAt = now.AddHours(-5),
            }, null),
        };

        var rows = new List<OutboxEvent>();
        var skipped = 0;
        foreach (var (evt, reqSessionId) in candidates)
        {
            if (reqSessionId is { } sid && !existingSessionIds.Contains(sid))
            {
                skipped++;
                continue;
            }

            rows.Add(evt);
        }

        if (skipped > 0)
        {
            logger.LogWarning(
                "Bỏ qua {SkippedCount} bản ghi outbox_events vì thiếu EsignSession mẫu tương ứng.",
                skipped);
        }

        if (rows.Count > 0)
        {
            db.AddRange(rows);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static StoredAttachment? ResolveContractPdf(Contract contract)
    {
        var files = StoredAttachments.FromJson(contract.Attachments);
        return files.FirstOrDefault(f =>
            string.Equals(f.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase)
            || f.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
    }
}
