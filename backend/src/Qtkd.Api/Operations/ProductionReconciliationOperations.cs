using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Operations;

public sealed record OperationsOutcome<T>(
    T? Data = default,
    IActionResult? Failure = null,
    int StatusCode = StatusCodes.Status200OK);

/// <summary>
/// Nghiệp vụ Xuất bảng kê chi tiết sản lượng, Đối soát với Khách hàng và Trưởng phòng Khai thác Khóa kỳ sản lượng
/// (UC-36, UC-37, PB-38, PB-39, PAY-02, TASK-86).
/// </summary>
public sealed class ProductionReconciliationOperations(
    AppDbContext db,
    ICurrentUser currentUser,
    IAttachmentStorage storage,
    TimeProvider clock,
    IConfiguration configuration)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task<ProductionReconciliationLookups> LookupsAsync(CancellationToken ct)
    {
        var contractsWithPeriodsIds = db.Set<ProductionPeriod>().AsNoTracking()
            .Select(p => p.ContractId)
            .Distinct();

        var contracts = await (
            from contract in db.Set<Contract>().AsNoTracking()
            join customer in db.Set<Customer>().AsNoTracking() on contract.CustomerId equals customer.Id
            where !contract.IsAddendum
                && (contract.Status == ContractStatus.Active || contractsWithPeriodsIds.Contains(contract.Id))
            orderby customer.Name, contract.Code
            select new
            {
                contract.Id,
                contract.Code,
                contract.Name,
                CustomerId = customer.Id,
                CustomerCode = customer.Code,
                CustomerName = customer.Name,
                CustomerTaxCode = customer.TaxCode,
                Status = contract.Status.ToString(),
            }).ToListAsync(ct);

        var customers = contracts
            .GroupBy(c => c.CustomerId)
            .Select(g =>
            {
                var first = g.First();
                return new ReconciliationCustomerOption(first.CustomerId, first.CustomerCode, first.CustomerName, first.CustomerTaxCode);
            })
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var contractOptions = contracts
            .Select(c => new ReconciliationContractOption(
                c.Id,
                c.Code,
                c.Name,
                c.CustomerId,
                c.CustomerCode,
                c.CustomerName,
                c.Status))
            .OrderBy(c => c.Code, StringComparer.Ordinal)
            .ToList();

        return new ProductionReconciliationLookups(customers, contractOptions);
    }

    public async Task<List<ProductionPeriodListItem>> ListPeriodsAsync(
        Guid? customerId,
        Guid? contractId,
        string? reconciliationStatus,
        bool? isLocked,
        string? query,
        CancellationToken ct)
    {
        var periodsQuery =
            from p in db.Set<ProductionPeriod>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on p.ContractId equals c.Id
            join cust in db.Set<Customer>().AsNoTracking() on c.CustomerId equals cust.Id
            join u in db.Set<User>().AsNoTracking() on p.LockedBy equals u.Id into lockedUsers
            from locker in lockedUsers.DefaultIfEmpty()
            where !c.IsAddendum
            select new
            {
                p.Id,
                p.ContractId,
                p.PeriodName,
                p.PeriodStart,
                p.PeriodEnd,
                p.IsLocked,
                p.LockedBy,
                p.LockedAt,
                p.ReconciliationStatus,
                p.StatementVersion,
                p.ReconciliationSentAt,
                p.ReconciliationDueAt,
                p.Warnings,
                p.CreatedAt,
                p.UpdatedAt,
                ContractCode = c.Code,
                ContractName = c.Name,
                CustomerId = cust.Id,
                CustomerCode = cust.Code,
                CustomerName = cust.Name,
                LockedByName = locker != null ? locker.FullName : null,
            };

        if (customerId.HasValue && customerId.Value != Guid.Empty)
        {
            periodsQuery = periodsQuery.Where(x => x.CustomerId == customerId.Value);
        }

        if (contractId.HasValue && contractId.Value != Guid.Empty)
        {
            periodsQuery = periodsQuery.Where(x => x.ContractId == contractId.Value);
        }

        if (!string.IsNullOrWhiteSpace(reconciliationStatus))
        {
            var status = reconciliationStatus.Trim();
            periodsQuery = periodsQuery.Where(x => x.ReconciliationStatus == status);
        }

        if (isLocked.HasValue)
        {
            periodsQuery = periodsQuery.Where(x => x.IsLocked == isLocked.Value);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var keyword = $"%{query.Trim()}%";
            periodsQuery = periodsQuery.Where(x =>
                EF.Functions.ILike(x.PeriodName, keyword)
                || EF.Functions.ILike(x.ContractCode, keyword)
                || EF.Functions.ILike(x.ContractName, keyword)
                || EF.Functions.ILike(x.CustomerName, keyword)
                || EF.Functions.ILike(x.CustomerCode, keyword));
        }

        var rows = await periodsQuery
            .OrderByDescending(x => x.PeriodStart)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.ContractCode)
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return [];
        }

        var periodIds = rows.Select(r => r.Id).ToList();
        var aggregates = await db.Set<ProductionVolume>().AsNoTracking()
            .Where(v => periodIds.Contains(v.PeriodId))
            .GroupBy(v => v.PeriodId)
            .Select(g => new
            {
                PeriodId = g.Key,
                VolumeCount = g.Count(),
                ServiceCount = g.Select(x => x.ServiceId).Distinct().Count(),
                TotalQuantity = g.Sum(x => x.Quantity),
            })
            .ToDictionaryAsync(x => x.PeriodId, ct);

        return rows.Select(r =>
        {
            var agg = aggregates.GetValueOrDefault(r.Id);
            var parsedWarnings = ProductionValidationOperations.ParseStoredWarnings(r.Warnings);
            var openWarnings = parsedWarnings.Count(w => w.Status == ProductionWarningStatuses.Open);
            return new ProductionPeriodListItem(
                r.Id,
                r.ContractId,
                r.ContractCode,
                r.ContractName,
                r.CustomerId,
                r.CustomerCode,
                r.CustomerName,
                r.PeriodName,
                FormatDate(r.PeriodStart),
                FormatDate(r.PeriodEnd),
                r.IsLocked,
                r.LockedBy,
                r.LockedByName,
                r.LockedAt,
                r.ReconciliationStatus,
                r.StatementVersion,
                r.ReconciliationSentAt,
                r.ReconciliationDueAt,
                agg?.VolumeCount ?? 0,
                agg?.ServiceCount ?? 0,
                agg?.TotalQuantity ?? 0m,
                r.CreatedAt,
                r.UpdatedAt,
                openWarnings,
                parsedWarnings.Count);
        }).ToList();
    }

    public async Task<ProductionStatementDetail?> GetStatementDetailAsync(Guid periodId, CancellationToken ct)
    {
        var header = await (
            from p in db.Set<ProductionPeriod>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on p.ContractId equals c.Id
            join cust in db.Set<Customer>().AsNoTracking() on c.CustomerId equals cust.Id
            join u in db.Set<User>().AsNoTracking() on p.LockedBy equals u.Id into lockedUsers
            from locker in lockedUsers.DefaultIfEmpty()
            where p.Id == periodId
            select new
            {
                Period = p,
                Contract = c,
                Customer = cust,
                LockedByName = locker != null ? locker.FullName : null,
            }).SingleOrDefaultAsync(ct);

        if (header is null)
        {
            return null;
        }

        return await BuildStatementDetailAsync(header.Period, header.Contract, header.Customer, header.LockedByName, ct);
    }

    public async Task<OperationsOutcome<(byte[] Bytes, string ContentType, string FileName)>> ExportStatementAsync(
        Guid periodId,
        bool asExcel,
        string? ipAddress,
        CancellationToken ct)
    {
        var detail = await GetStatementDetailAsync(periodId, ct);
        if (detail is null)
        {
            return new(Failure: NotFoundProblem("Kỳ sản lượng không tồn tại", "Không tìm thấy kỳ sản lượng đã chọn."));
        }

        if (detail.TotalVolumeRows == 0)
        {
            return new(Failure: BadRequestProblem(
                "Kỳ sản lượng chưa có dữ liệu",
                "Kỳ sản lượng chưa có dòng sản lượng nào để xuất bảng kê.",
                "PeriodEmpty"));
        }

        var now = clock.GetUtcNow();
        byte[] bytes;
        string contentType;
        string fileName;
        string auditAction;

        if (asExcel)
        {
            bytes = ProductionStatementExporter.RenderExcel(detail, now);
            contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            fileName = ProductionStatementExporter.ExcelFileName(detail);
            auditAction = "ExportProductionStatementExcel";
        }
        else
        {
            bytes = ProductionStatementExporter.RenderPdf(detail, now);
            contentType = "application/pdf";
            fileName = ProductionStatementExporter.PdfFileName(detail);
            auditAction = "ExportProductionStatementPdf";
        }

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = auditAction,
            EntityType = nameof(ProductionPeriod),
            EntityId = detail.PeriodId,
            EntityCode = detail.ContractCode,
            Note = $"Xuất bảng kê sản lượng {(asExcel ? "Excel" : "PDF")} kỳ \"{detail.PeriodName}\" ({fileName}).",
            IpAddress = ipAddress,
            CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);

        return new(Data: (bytes, contentType, fileName));
    }

    public async Task<OperationsOutcome<ProductionPeriodAttachmentStream>> OpenAttachmentAsync(
        Guid periodId,
        Guid attachmentId,
        CancellationToken ct)
    {
        var period = await db.Set<ProductionPeriod>().AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == periodId, ct);
        if (period is null)
        {
            return new(Failure: NotFoundProblem("Tệp đính kèm không tồn tại", "Không tìm thấy kỳ sản lượng."));
        }

        var candidates = new List<StoredAttachment>();
        candidates.AddRange(StoredAttachments.FromJson(period.StatementAttachments));
        candidates.AddRange(StoredAttachments.FromJson(period.ReconciliationAttachments));

        var volumeJsons = await db.Set<ProductionVolume>().AsNoTracking()
            .Where(v => v.PeriodId == periodId)
            .Select(v => v.Attachments)
            .ToListAsync(ct);
        foreach (var json in volumeJsons)
        {
            candidates.AddRange(StoredAttachments.FromJson(json));
        }

        var feedbackJsons = await db.Set<CustomerRequest>().AsNoTracking()
            .Where(r => r.RequestType == "DocumentFeedback"
                && r.RelatedEntityType == "ProductionPeriod"
                && r.RelatedEntityId == periodId)
            .Select(r => r.Attachments)
            .ToListAsync(ct);
        foreach (var json in feedbackJsons)
        {
            candidates.AddRange(StoredAttachments.FromJson(json));
        }

        var match = candidates.FirstOrDefault(a => a.Id == attachmentId);
        if (match is null)
        {
            return new(Failure: NotFoundProblem("Tệp đính kèm không tồn tại", "Không tìm thấy tệp đính kèm thuộc kỳ sản lượng này."));
        }

        var stream = storage.OpenRead(match.StoragePath);
        if (stream is null)
        {
            return new(Failure: NotFoundProblem("Tệp đính kèm không khả dụng", "Tệp vật lý không còn tồn tại trên hệ thống."));
        }

        var contentType = string.IsNullOrWhiteSpace(match.ContentType) ? "application/octet-stream" : match.ContentType;
        return new(Data: new ProductionPeriodAttachmentStream(stream, contentType, match.FileName));
    }

    public async Task<OperationsOutcome<ProductionPeriodActionResult>> SendReconciliationAsync(
        Guid periodId,
        SendProductionReconciliationRequest request,
        string? idempotencyHeader,
        string? ipAddress,
        CancellationToken ct)
    {
        if (!TryParseOptionalIdempotencyKey(idempotencyHeader, out var idempotencyKey, out var keyFailure))
        {
            return new(Failure: keyFailure);
        }

        var note = request.Note?.Trim();
        var errors = new Dictionary<string, string[]>();
        if (note is not null && note.Length > ProductionReconciliationRules.MaxNoteLength)
        {
            errors["note"] = [$"Ghi chú tối đa {ProductionReconciliationRules.MaxNoteLength} ký tự."];
        }

        var now = clock.GetUtcNow();
        if (request.DueAt.HasValue && request.DueAt.Value <= now)
        {
            errors["dueAt"] = ["Thời hạn phản hồi đối soát phải sau thời điểm hiện tại."];
        }

        if (errors.Count > 0)
        {
            return new(Failure: ValidationFailure(errors));
        }

        var dueDays = ResolveConfiguredDueDays();
        // Cột timestamptz chỉ nhận UTC, trong khi giao diện gửi hạn theo giờ Việt Nam (+07:00).
        var dueAt = (request.DueAt ?? now.AddDays(dueDays)).ToUniversalTime();
        var hash = ComputeHash(new { Action = "SendReconciliation", periodId, request.DueAt, note });

        var newStatementAttachments = new List<StoredAttachment>();
        List<StoredAttachment> oldStatementAttachments = [];
        var committed = false;

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (idempotencyKey.HasValue)
            {
                await LockIdempotencyAsync(idempotencyKey.Value, ct);
                var replay = await TryReplayAsync<ProductionPeriodActionResult>(idempotencyKey.Value, hash, ct);
                if (replay is not null)
                {
                    return replay;
                }
            }

            var period = await LockPeriodRowAsync(periodId, ct);
            if (period is null)
            {
                return new(Failure: NotFoundProblem("Kỳ sản lượng không tồn tại", "Không tìm thấy kỳ sản lượng đã chọn."));
            }

            if (period.IsLocked && period.ReconciliationStatus != ReconciliationStatuses.PendingReReconciliation)
            {
                return new(Failure: ConflictProblem(
                    "Kỳ sản lượng đã khóa",
                    "Kỳ sản lượng đã được khóa kỳ. Chỉ gửi lại đối soát khi kỳ đang ở trạng thái Chờ đối soát lại sau điều chỉnh.",
                    "PeriodLocked"));
            }

            var contractInfo = await LoadContractAndCustomerAsync(period.ContractId, ct);
            if (contractInfo is null)
            {
                return new(Failure: NotFoundProblem("Hợp đồng không tồn tại", "Không tìm thấy hợp đồng gắn với kỳ sản lượng."));
            }

            var hasVolumes = await db.Set<ProductionVolume>().AsNoTracking().AnyAsync(v => v.PeriodId == period.Id, ct);
            if (!hasVolumes)
            {
                return new(Failure: BadRequestProblem(
                    "Kỳ sản lượng chưa có dữ liệu",
                    "Kỳ sản lượng chưa có dòng sản lượng nào để gửi đối soát cho khách hàng.",
                    "PeriodEmpty"));
            }

            oldStatementAttachments = StoredAttachments.FromJson(period.StatementAttachments);
            var statusBefore = period.ReconciliationStatus;

            period.StatementVersion += 1;
            period.ReconciliationStatus = ReconciliationStatuses.PendingCustomerReconciliation;
            period.ReconciliationSentAt = now;
            period.ReconciliationDueAt = dueAt;
            period.UpdatedAt = now;

            var lockerName = await LoadUserFullNameAsync(period.LockedBy, ct);
            var draftStatement = await BuildStatementDetailAsync(period, contractInfo.Value.Contract, contractInfo.Value.Customer, lockerName, ct);

            var pdfBytes = ProductionStatementExporter.RenderPdf(draftStatement, now);
            var pdfName = ProductionStatementExporter.PdfFileName(draftStatement);
            var savedPdf = await SaveGeneratedBytesAsync(pdfBytes, pdfName, "application/pdf", now, ct);
            newStatementAttachments.Add(savedPdf);

            var excelBytes = ProductionStatementExporter.RenderExcel(draftStatement, now);
            var excelName = ProductionStatementExporter.ExcelFileName(draftStatement);
            var savedExcel = await SaveGeneratedBytesAsync(
                excelBytes,
                excelName,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                now,
                ct);
            newStatementAttachments.Add(savedExcel);

            period.StatementAttachments = StoredAttachments.ToJson(newStatementAttachments);
            AppendReconciliationLog(
                period,
                action: "SentReconciliation",
                previousStatus: statusBefore,
                newStatus: period.ReconciliationStatus,
                statementVersion: period.StatementVersion,
                note: note ?? $"Gửi bảng kê sản lượng phiên bản {period.StatementVersion} tới khách hàng.",
                at: now,
                attachments: newStatementAttachments);

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUser.Id,
                Action = "SendProductionReconciliation",
                EntityType = nameof(ProductionPeriod),
                EntityId = period.Id,
                EntityCode = contractInfo.Value.Contract.Code,
                StatusBefore = statusBefore,
                StatusAfter = period.ReconciliationStatus,
                Note = note ?? $"Gửi yêu cầu đối soát sản lượng kỳ \"{period.PeriodName}\" (phiên bản {period.StatementVersion}).",
                IpAddress = ipAddress,
                CreatedAt = now,
            });

            var customerAccounts = await db.Set<CustomerAccount>().AsNoTracking()
                .Where(a => a.CustomerId == contractInfo.Value.Customer.Id && a.Status == "Active")
                .Select(a => a.Id)
                .ToListAsync(ct);

            foreach (var accountId in customerAccounts)
            {
                db.Add(new Notification
                {
                    Id = Guid.NewGuid(),
                    RecipientCustomerAccountId = accountId,
                    Title = $"Yêu cầu đối soát sản lượng {contractInfo.Value.Contract.Code} — {period.PeriodName}",
                    Message = $"Công ty ABC đã gửi bảng kê sản lượng kỳ \"{period.PeriodName}\" (phiên bản v{period.StatementVersion}) của hợp đồng {contractInfo.Value.Contract.Code}. Vui lòng kiểm tra và phản hồi trước {dueAt.ToOffset(TimeSpan.FromHours(7)):dd/MM/yyyy HH:mm}.",
                    NotificationType = "ProductionReconciliationRequested",
                    RelatedEntityType = "ProductionPeriod",
                    RelatedEntityId = period.Id,
                    CreatedAt = now,
                });
            }

            db.Add(new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = "ProductionReconciliationRequested",
                Payload = JsonSerializer.Serialize(new
                {
                    periodId = period.Id,
                    periodName = period.PeriodName,
                    contractId = contractInfo.Value.Contract.Id,
                    contractCode = contractInfo.Value.Contract.Code,
                    customerId = contractInfo.Value.Customer.Id,
                    customerCode = contractInfo.Value.Customer.Code,
                    statementVersion = period.StatementVersion,
                    sentAt = now,
                    dueAt,
                    recipientCustomerAccountIds = customerAccounts,
                }, WebJson),
                RelatedEntityType = nameof(ProductionPeriod),
                RelatedEntityId = period.Id,
                Status = "Pending",
                CreatedAt = now,
            });

            var finalDetail = await BuildStatementDetailAsync(period, contractInfo.Value.Contract, contractInfo.Value.Customer, lockerName, ct);
            var actionResult = new ProductionPeriodActionResult(finalDetail, customerAccounts.Count);

            if (idempotencyKey.HasValue)
            {
                SaveIdempotencyRecord(idempotencyKey.Value, "Reconcile", hash, actionResult, now);
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            committed = true;

            DeletePhysicalFiles(oldStatementAttachments);
            return new(Data: actionResult);
        }
        finally
        {
            if (!committed)
            {
                DeletePhysicalFiles(newStatementAttachments);
            }
        }
    }

    public async Task<OperationsOutcome<ProductionPeriodActionResult>> RecordManualReconciliationAsync(
        Guid periodId,
        ManualProductionReconciliationFormRequest request,
        string? idempotencyHeader,
        string? ipAddress,
        CancellationToken ct)
    {
        if (!TryParseOptionalIdempotencyKey(idempotencyHeader, out var idempotencyKey, out var keyFailure))
        {
            return new(Failure: keyFailure);
        }

        var errors = new Dictionary<string, string[]>();
        var decision = ReconciliationDecisions.Normalize(request.Decision);
        if (decision is null)
        {
            errors["decision"] = ["Vui lòng chọn kết quả ý kiến khách hàng (Đồng ý hoặc Báo sai)."];
        }

        var note = request.Note?.Trim();
        if (decision == ReconciliationDecisions.Disputed && string.IsNullOrWhiteSpace(note))
        {
            errors["note"] = ["Vui lòng nhập nội dung phản hồi hoặc lý do khách hàng báo sai."];
        }
        else if (note is not null && note.Length > ProductionReconciliationRules.MaxNoteLength)
        {
            errors["note"] = [$"Ghi chú tối đa {ProductionReconciliationRules.MaxNoteLength} ký tự."];
        }

        var files = ValidateUploadedFiles(request.Files, errors);
        if (errors.Count > 0 || decision is null)
        {
            return new(Failure: ValidationFailure(errors));
        }

        var fileFingerprints = await ComputeFileFingerprintsAsync(files, ct);
        var hash = ComputeHash(new { Action = "ReconcileManual", periodId, decision, note, fileFingerprints });

        var now = clock.GetUtcNow();
        var savedFiles = new List<StoredAttachment>();
        var committed = false;

        try
        {
            foreach (var file in files)
            {
                var attachmentId = Guid.NewGuid();
                var stored = await storage.SaveAsync(attachmentId, file, ct);
                savedFiles.Add(new StoredAttachment(
                    attachmentId,
                    Truncate(AttachmentRules.SafeFileName(file.FileName), 255),
                    Truncate(string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType, 100),
                    stored.SizeBytes,
                    stored.ChecksumSha256,
                    stored.StoragePath,
                    currentUser.Id,
                    now,
                    AttachmentVisibilities.Internal));
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (idempotencyKey.HasValue)
            {
                await LockIdempotencyAsync(idempotencyKey.Value, ct);
                var replay = await TryReplayAsync<ProductionPeriodActionResult>(idempotencyKey.Value, hash, ct);
                if (replay is not null)
                {
                    return replay;
                }
            }

            var period = await LockPeriodRowAsync(periodId, ct);
            if (period is null)
            {
                return new(Failure: NotFoundProblem("Kỳ sản lượng không tồn tại", "Không tìm thấy kỳ sản lượng đã chọn."));
            }

            if (period.IsLocked
                && period.ReconciliationStatus != ReconciliationStatuses.PendingReReconciliation
                && period.ReconciliationStatus != ReconciliationStatuses.PendingCustomerReconciliation)
            {
                return new(Failure: ConflictProblem(
                    "Kỳ sản lượng đã khóa",
                    "Kỳ sản lượng đã được khóa kỳ và chốt đối soát, không thể thay đổi ý kiến khách hàng.",
                    "PeriodLocked"));
            }

            var contractInfo = await LoadContractAndCustomerAsync(period.ContractId, ct);
            if (contractInfo is null)
            {
                return new(Failure: NotFoundProblem("Hợp đồng không tồn tại", "Không tìm thấy hợp đồng gắn với kỳ sản lượng."));
            }

            var hasVolumes = await db.Set<ProductionVolume>().AsNoTracking().AnyAsync(v => v.PeriodId == period.Id, ct);
            if (!hasVolumes)
            {
                return new(Failure: BadRequestProblem(
                    "Kỳ sản lượng chưa có dữ liệu",
                    "Kỳ sản lượng chưa có dòng sản lượng nào để ghi nhận ý kiến đối soát.",
                    "PeriodEmpty"));
            }

            var statusBefore = period.ReconciliationStatus;
            if (period.StatementVersion == 0)
            {
                period.StatementVersion = 1;
            }

            if (savedFiles.Count > 0)
            {
                var allEvidence = StoredAttachments.FromJson(period.ReconciliationAttachments);
                allEvidence.AddRange(savedFiles);
                period.ReconciliationAttachments = StoredAttachments.ToJson(allEvidence);
            }

            period.ReconciliationStatus = decision;
            period.UpdatedAt = now;

            var logAction = decision == ReconciliationDecisions.Agreed ? "ManualCustomerAgreed" : "ManualCustomerDisputed";
            var defaultNote = decision == ReconciliationDecisions.Agreed
                ? "Ghi nhận khách hàng đồng ý bảng kê sản lượng."
                : "Ghi nhận khách hàng báo sai số liệu sản lượng.";

            AppendReconciliationLog(
                period,
                action: logAction,
                previousStatus: statusBefore,
                newStatus: decision,
                statementVersion: period.StatementVersion,
                note: string.IsNullOrWhiteSpace(note) ? defaultNote : note,
                at: now,
                attachments: savedFiles);

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUser.Id,
                Action = "RecordProductionReconciliation",
                EntityType = nameof(ProductionPeriod),
                EntityId = period.Id,
                EntityCode = contractInfo.Value.Contract.Code,
                StatusBefore = statusBefore,
                StatusAfter = decision,
                Note = string.IsNullOrWhiteSpace(note) ? defaultNote : note,
                IpAddress = ipAddress,
                CreatedAt = now,
            });

            var notifiedCount = 0;
            if (decision == ReconciliationDecisions.Agreed)
            {
                if (period.IsLocked)
                {
                    var accountantIds = await LoadActiveAccountantUserIdsAsync(ct);
                    foreach (var userId in accountantIds)
                    {
                        db.Add(new Notification
                        {
                            Id = Guid.NewGuid(),
                            RecipientUserId = userId,
                            Title = $"Kỳ sản lượng {period.PeriodName} ({contractInfo.Value.Contract.Code}) đã đối soát lại",
                            Message = $"Khách hàng {contractInfo.Value.Customer.Name} đã đồng ý lại bảng kê sản lượng kỳ \"{period.PeriodName}\". Kỳ đã sẵn sàng để lập Bảng thanh toán.",
                            NotificationType = "ProductionPeriodReadyForBilling",
                            RelatedEntityType = nameof(ProductionPeriod),
                            RelatedEntityId = period.Id,
                            CreatedAt = now,
                        });
                    }
                    notifiedCount = accountantIds.Count;

                    db.Add(new OutboxEvent
                    {
                        Id = Guid.NewGuid(),
                        EventType = "ProductionPeriodReadyForBilling",
                        Payload = JsonSerializer.Serialize(new
                        {
                            periodId = period.Id,
                            periodName = period.PeriodName,
                            contractId = contractInfo.Value.Contract.Id,
                            contractCode = contractInfo.Value.Contract.Code,
                            customerId = contractInfo.Value.Customer.Id,
                            recipientUserIds = accountantIds,
                            at = now,
                        }, WebJson),
                        RelatedEntityType = nameof(ProductionPeriod),
                        RelatedEntityId = period.Id,
                        Status = "Pending",
                        CreatedAt = now,
                    });
                }
                else
                {
                    var managerIds = await LoadActiveOperationsManagerIdsAsync(ct);
                    foreach (var userId in managerIds)
                    {
                        db.Add(new Notification
                        {
                            Id = Guid.NewGuid(),
                            RecipientUserId = userId,
                            Title = $"Kỳ sản lượng {period.PeriodName} ({contractInfo.Value.Contract.Code}) sẵn sàng khóa kỳ",
                            Message = $"Khách hàng {contractInfo.Value.Customer.Name} đã đồng ý bảng kê sản lượng kỳ \"{period.PeriodName}\". Trưởng phòng Khai thác có thể thực hiện khóa kỳ.",
                            NotificationType = "ProductionReadyToLock",
                            RelatedEntityType = nameof(ProductionPeriod),
                            RelatedEntityId = period.Id,
                            CreatedAt = now,
                        });
                    }
                    notifiedCount = managerIds.Count;

                    db.Add(new OutboxEvent
                    {
                        Id = Guid.NewGuid(),
                        EventType = "ProductionReadyToLock",
                        Payload = JsonSerializer.Serialize(new
                        {
                            periodId = period.Id,
                            periodName = period.PeriodName,
                            contractId = contractInfo.Value.Contract.Id,
                            contractCode = contractInfo.Value.Contract.Code,
                            customerId = contractInfo.Value.Customer.Id,
                            recipientUserIds = managerIds,
                            at = now,
                        }, WebJson),
                        RelatedEntityType = nameof(ProductionPeriod),
                        RelatedEntityId = period.Id,
                        Status = "Pending",
                        CreatedAt = now,
                    });
                }
            }

            var lockerName = await LoadUserFullNameAsync(period.LockedBy, ct);
            var finalDetail = await BuildStatementDetailAsync(period, contractInfo.Value.Contract, contractInfo.Value.Customer, lockerName, ct);
            var actionResult = new ProductionPeriodActionResult(finalDetail, notifiedCount);

            if (idempotencyKey.HasValue)
            {
                SaveIdempotencyRecord(idempotencyKey.Value, "ReconcileManual", hash, actionResult, now);
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            committed = true;

            return new(Data: actionResult);
        }
        finally
        {
            if (!committed)
            {
                DeletePhysicalFiles(savedFiles);
            }
        }
    }

    public async Task<OperationsOutcome<ProductionPeriodActionResult>> LockPeriodAsync(
        Guid periodId,
        string? idempotencyHeader,
        string? ipAddress,
        CancellationToken ct)
    {
        if (!TryParseOptionalIdempotencyKey(idempotencyHeader, out var idempotencyKey, out var keyFailure))
        {
            return new(Failure: keyFailure);
        }

        var hash = ComputeHash(new { Action = "LockPeriod", periodId });
        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (idempotencyKey.HasValue)
        {
            await LockIdempotencyAsync(idempotencyKey.Value, ct);
            var replay = await TryReplayAsync<ProductionPeriodActionResult>(idempotencyKey.Value, hash, ct);
            if (replay is not null)
            {
                return replay;
            }
        }

        var period = await LockPeriodRowAsync(periodId, ct);
        if (period is null)
        {
            return new(Failure: NotFoundProblem("Kỳ sản lượng không tồn tại", "Không tìm thấy kỳ sản lượng cần khóa."));
        }

        if (period.IsLocked)
        {
            return new(Failure: ConflictProblem(
                "Kỳ sản lượng đã khóa",
                $"Kỳ \"{period.PeriodName}\" đã được khóa trước đó.",
                "PeriodAlreadyLocked"));
        }

        if (!string.Equals(period.ReconciliationStatus, ReconciliationStatuses.Agreed, StringComparison.Ordinal))
        {
            var reasonDetail = period.ReconciliationStatus switch
            {
                ReconciliationStatuses.Disputed =>
                    "Khách hàng đang báo sai số liệu bảng kê sản lượng. Vui lòng điều chỉnh và đối soát lại trước khi khóa kỳ.",
                ReconciliationStatuses.PendingCustomerReconciliation =>
                    "Bảng kê đang chờ khách hàng phản hồi đối soát, chưa thể khóa kỳ.",
                ReconciliationStatuses.PendingReReconciliation =>
                    "Số liệu sản lượng vừa thay đổi và đang chờ đối soát lại với khách hàng, chưa thể khóa kỳ.",
                _ =>
                    "Kỳ sản lượng chưa được khách hàng đồng ý bảng kê đối soát nên chưa thể khóa kỳ.",
            };

            return new(Failure: ConflictProblem(
                "Chưa đủ điều kiện khóa kỳ",
                reasonDetail,
                "ReconciliationNotAgreed"));
        }

        var hasVolumes = await db.Set<ProductionVolume>().AsNoTracking().AnyAsync(v => v.PeriodId == period.Id, ct);
        if (!hasVolumes)
        {
            return new(Failure: BadRequestProblem(
                "Kỳ sản lượng chưa có dữ liệu",
                "Kỳ sản lượng chưa có dòng sản lượng nào nên không thể khóa kỳ.",
                "PeriodEmpty"));
        }

        var contractInfo = await LoadContractAndCustomerAsync(period.ContractId, ct);
        if (contractInfo is null)
        {
            return new(Failure: NotFoundProblem("Hợp đồng không tồn tại", "Không tìm thấy hợp đồng gắn với kỳ sản lượng."));
        }

        period.IsLocked = true;
        period.LockedBy = currentUser.Id;
        period.LockedAt = now;
        period.UpdatedAt = now;

        AppendReconciliationLog(
            period,
            action: "PeriodLocked",
            previousStatus: period.ReconciliationStatus,
            newStatus: period.ReconciliationStatus,
            statementVersion: period.StatementVersion,
            note: "Trưởng phòng Khai thác chốt số liệu và khóa kỳ sản lượng.",
            at: now,
            attachments: []);

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "LockProductionPeriod",
            EntityType = nameof(ProductionPeriod),
            EntityId = period.Id,
            EntityCode = contractInfo.Value.Contract.Code,
            StatusBefore = "Unlocked",
            StatusAfter = "Locked",
            Note = $"Khóa kỳ sản lượng \"{period.PeriodName}\" của hợp đồng {contractInfo.Value.Contract.Code}.",
            IpAddress = ipAddress,
            CreatedAt = now,
        });

        var accountantIds = await LoadActiveAccountantUserIdsAsync(ct);
        foreach (var userId in accountantIds)
        {
            db.Add(new Notification
            {
                Id = Guid.NewGuid(),
                RecipientUserId = userId,
                Title = $"Đã khóa kỳ sản lượng {period.PeriodName} ({contractInfo.Value.Contract.Code})",
                Message = $"Phòng Khai thác đã khóa kỳ sản lượng \"{period.PeriodName}\" của khách hàng {contractInfo.Value.Customer.Name} (hợp đồng {contractInfo.Value.Contract.Code}). Kỳ đã sẵn sàng để lập Bảng thanh toán.",
                NotificationType = "ProductionPeriodLocked",
                RelatedEntityType = nameof(ProductionPeriod),
                RelatedEntityId = period.Id,
                CreatedAt = now,
            });
        }

        db.Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = "ProductionPeriodLocked",
            Payload = JsonSerializer.Serialize(new
            {
                periodId = period.Id,
                periodName = period.PeriodName,
                contractId = contractInfo.Value.Contract.Id,
                contractCode = contractInfo.Value.Contract.Code,
                customerId = contractInfo.Value.Customer.Id,
                customerName = contractInfo.Value.Customer.Name,
                lockedBy = currentUser.Id,
                lockedAt = now,
                recipientUserIds = accountantIds,
            }, WebJson),
            RelatedEntityType = nameof(ProductionPeriod),
            RelatedEntityId = period.Id,
            Status = "Pending",
            CreatedAt = now,
        });

        var lockerName = await LoadUserFullNameAsync(currentUser.Id, ct);
        var finalDetail = await BuildStatementDetailAsync(period, contractInfo.Value.Contract, contractInfo.Value.Customer, lockerName, ct);
        var actionResult = new ProductionPeriodActionResult(finalDetail, accountantIds.Count);

        if (idempotencyKey.HasValue)
        {
            SaveIdempotencyRecord(idempotencyKey.Value, "LockPeriod", hash, actionResult, now);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new(Data: actionResult);
    }

    // ---------------------------------------------------------------- Helpers

    private async Task<ProductionStatementDetail> BuildStatementDetailAsync(
        ProductionPeriod period,
        Contract contract,
        Customer customer,
        string? lockedByName,
        CancellationToken ct)
    {
        var volumeRows = await (
            from v in db.Set<ProductionVolume>().AsNoTracking()
            join s in db.Set<Service>().AsNoTracking() on v.ServiceId equals s.Id
            where v.PeriodId == period.Id
            orderby v.OccurrenceDate, v.CreatedAt, v.Id
            select new { Volume = v, ServiceCode = s.Code, ServiceName = s.Name })
            .ToListAsync(ct);

        var volumeLines = volumeRows.Select(r =>
        {
            var attachments = StoredAttachments.FromJson(r.Volume.Attachments)
                .Select(ToAttachmentDto)
                .ToList();
            return new ProductionStatementVolumeLine(
                r.Volume.Id,
                r.Volume.ServiceId,
                r.ServiceCode,
                r.ServiceName,
                FormatDate(r.Volume.OccurrenceDate),
                r.Volume.Quantity,
                r.Volume.Unit,
                r.Volume.DocumentNumber,
                r.Volume.DocumentDate is { } docDate ? FormatDate(docDate) : null,
                r.Volume.PreviousQuantity,
                r.Volume.AdjustmentReason,
                attachments);
        }).ToList();

        var summaryLines = volumeRows
            .GroupBy(r => new { r.Volume.ServiceId, r.ServiceCode, r.ServiceName, r.Volume.Unit })
            .OrderBy(g => g.Key.ServiceCode, StringComparer.Ordinal)
            .Select(g => new ProductionStatementSummaryLine(
                g.Key.ServiceId,
                g.Key.ServiceCode,
                g.Key.ServiceName,
                g.Key.Unit,
                g.Sum(x => x.Volume.Quantity),
                g.Count()))
            .ToList();

        var statementAttachments = StoredAttachments.FromJson(period.StatementAttachments)
            .Select(ToAttachmentDto)
            .ToList();

        var reconciliationAttachments = StoredAttachments.FromJson(period.ReconciliationAttachments)
            .Select(ToAttachmentDto)
            .ToList();

        var history = await ParseReconciliationHistoryAsync(period.ReconciliationLog, ct);

        var customerFeedbackRows = await db.Set<CustomerRequest>().AsNoTracking()
            .Where(r => r.RequestType == "DocumentFeedback"
                && r.RelatedEntityType == "ProductionPeriod"
                && r.RelatedEntityId == period.Id)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        var customerFeedbacks = customerFeedbackRows.Select(r =>
        {
            var rawReason = r.Reason ?? string.Empty;
            var feedbackType = rawReason.Split(" — ", 2, StringSplitOptions.None)[0];
            var files = StoredAttachments.FromJson(r.Attachments).Select(ToAttachmentDto).ToList();
            return new ProductionCustomerFeedbackSummary(
                r.Id,
                r.RequestCode,
                feedbackType,
                r.Reason,
                r.Content,
                r.Status,
                r.CreatedAt,
                files);
        }).ToList();

        return new ProductionStatementDetail(
            period.Id,
            period.PeriodName,
            FormatDate(period.PeriodStart),
            FormatDate(period.PeriodEnd),
            contract.Id,
            contract.Code,
            contract.Name,
            contract.Status.ToString(),
            customer.Id,
            customer.Code,
            customer.Name,
            customer.TaxCode,
            customer.Address,
            period.IsLocked,
            period.LockedBy,
            lockedByName,
            period.LockedAt,
            period.ReconciliationStatus,
            period.StatementVersion,
            period.ReconciliationSentAt,
            period.ReconciliationDueAt,
            volumeLines.Count,
            volumeLines.Sum(x => x.Quantity),
            summaryLines,
            volumeLines,
            statementAttachments,
            reconciliationAttachments,
            history,
            customerFeedbacks);
    }

    private async Task<List<ProductionReconciliationLogEntry>> ParseReconciliationHistoryAsync(string? rawJson, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return [];
        }

        JsonArray? array;
        try
        {
            array = JsonNode.Parse(rawJson) as JsonArray;
        }
        catch (JsonException)
        {
            return [];
        }

        if (array is null || array.Count == 0)
        {
            return [];
        }

        var actorGuids = new HashSet<Guid>();
        foreach (var node in array)
        {
            if (node is JsonObject obj && obj["by"]?.GetValue<string?>() is { } byStr && Guid.TryParse(byStr, out var g))
            {
                actorGuids.Add(g);
            }
        }

        var userNames = actorGuids.Count > 0
            ? await db.Set<User>().AsNoTracking()
                .Where(u => actorGuids.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct)
            : [];

        var customerAccountNames = actorGuids.Count > 0
            ? await db.Set<CustomerAccount>().AsNoTracking()
                .Where(a => actorGuids.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => $"{a.ContactName ?? a.CompanyName} ({a.Email})", ct)
            : [];

        var entries = new List<ProductionReconciliationLogEntry>(array.Count);
        foreach (var node in array)
        {
            if (node is not JsonObject obj)
            {
                continue;
            }

            var action = ReadString(obj, "action") ?? "Updated";
            var byRaw = ReadString(obj, "by");
            string? actorName = byRaw;
            if (Guid.TryParse(byRaw, out var actorId))
            {
                if (userNames.TryGetValue(actorId, out var uName))
                {
                    actorName = uName;
                }
                else if (customerAccountNames.TryGetValue(actorId, out var cName))
                {
                    actorName = $"Khách hàng: {cName}";
                }
            }

            var previousStatus = ReadString(obj, "previousStatus");
            var newStatus = ReadString(obj, "newStatus");
            var statementVersion = ReadInt(obj, "statementVersion");
            var note = ReadString(obj, "note") ?? ReadString(obj, "reason");
            var requestCode = ReadString(obj, "requestCode");
            DateTimeOffset? at = null;
            if (ReadString(obj, "at") is { } atText && DateTimeOffset.TryParse(atText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedAt))
            {
                at = parsedAt;
            }

            // Hỗ trợ cả định dạng seed cũ khi trường "action" chứa câu mô tả tiếng Việt.
            if (note is null && action.Contains(' ', StringComparison.Ordinal))
            {
                note = action;
                action = "SeedNote";
            }

            var attachments = new List<ProductionReconciliationAttachmentDto>();
            if (obj["attachments"] is JsonArray attArray)
            {
                foreach (var attNode in attArray)
                {
                    if (attNode is JsonObject attObj
                        && Guid.TryParse(ReadString(attObj, "id"), out var attId))
                    {
                        var uploadedAt = DateTimeOffset.TryParse(ReadString(attObj, "uploadedAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var up)
                            ? up
                            : (at ?? DateTimeOffset.UtcNow);
                        attachments.Add(new ProductionReconciliationAttachmentDto(
                            attId,
                            ReadString(attObj, "fileName") ?? "tai-lieu",
                            ReadString(attObj, "contentType") ?? "application/octet-stream",
                            ReadLong(attObj, "sizeBytes") ?? 0L,
                            uploadedAt));
                    }
                }
            }

            entries.Add(new ProductionReconciliationLogEntry(
                action,
                actorName,
                previousStatus,
                newStatus,
                statementVersion,
                note,
                requestCode,
                at,
                attachments));
        }

        entries.Reverse();
        return entries;
    }

    private void AppendReconciliationLog(
        ProductionPeriod period,
        string action,
        string? previousStatus,
        string newStatus,
        int statementVersion,
        string? note,
        DateTimeOffset at,
        IReadOnlyList<StoredAttachment> attachments)
    {
        JsonArray log;
        try
        {
            log = JsonNode.Parse(string.IsNullOrWhiteSpace(period.ReconciliationLog) ? "[]" : period.ReconciliationLog) as JsonArray ?? [];
        }
        catch (JsonException)
        {
            log = [];
        }

        var attNodes = new JsonArray();
        foreach (var file in attachments)
        {
            attNodes.Add(new JsonObject
            {
                ["id"] = file.Id,
                ["fileName"] = file.FileName,
                ["contentType"] = file.ContentType,
                ["sizeBytes"] = file.SizeBytes,
                ["uploadedAt"] = file.UploadedAt,
            });
        }

        var entry = new JsonObject
        {
            ["action"] = action,
            ["previousStatus"] = previousStatus,
            ["newStatus"] = newStatus,
            ["statementVersion"] = statementVersion,
            ["note"] = note,
            ["by"] = currentUser.Id,
            ["at"] = at,
            ["attachments"] = attNodes,
        };

        log.Add(entry);
        period.ReconciliationLog = log.ToJsonString();
    }

    private async Task<StoredAttachment> SaveGeneratedBytesAsync(
        byte[] content,
        string fileName,
        string contentType,
        DateTimeOffset now,
        CancellationToken ct)
    {
        await using var stream = new MemoryStream(content);
        IFormFile formFile = new FormFile(stream, 0, content.Length, "statement", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };
        var attachmentId = Guid.NewGuid();
        var stored = await storage.SaveAsync(attachmentId, formFile, ct);
        return new StoredAttachment(
            attachmentId,
            Truncate(fileName, 255),
            contentType,
            stored.SizeBytes,
            stored.ChecksumSha256,
            stored.StoragePath,
            currentUser.Id,
            now,
            AttachmentVisibilities.Customer);
    }

    private Task<ProductionPeriod?> LockPeriodRowAsync(Guid periodId, CancellationToken ct) =>
        ProductionPeriodConcurrency.LockPeriodForUpdateAsync(db, periodId, ct);

    private async Task<(Contract Contract, Customer Customer)?> LoadContractAndCustomerAsync(Guid contractId, CancellationToken ct)
    {
        var row = await (
            from c in db.Set<Contract>().AsNoTracking()
            join cust in db.Set<Customer>().AsNoTracking() on c.CustomerId equals cust.Id
            where c.Id == contractId
            select new { Contract = c, Customer = cust })
            .SingleOrDefaultAsync(ct);

        return row is null ? null : (row.Contract, row.Customer);
    }

    private async Task<string?> LoadUserFullNameAsync(Guid? userId, CancellationToken ct)
    {
        if (!userId.HasValue) return null;
        return await db.Set<User>().AsNoTracking()
            .Where(u => u.Id == userId.Value)
            .Select(u => u.FullName)
            .SingleOrDefaultAsync(ct);
    }

    private Task<List<Guid>> LoadActiveAccountantUserIdsAsync(CancellationToken ct) =>
        db.Set<User>().AsNoTracking()
            .Where(u => u.Status == UserStatuses.Active
                && (RoleCodes.KeToanRoles.Contains(u.Role.Code) || u.DepartmentId == IdentitySeed.Departments.KeToan.Id))
            .Select(u => u.Id)
            .Distinct()
            .ToListAsync(ct);

    private async Task<List<Guid>> LoadActiveOperationsManagerIdsAsync(CancellationToken ct)
    {
        var opsUsers = await db.Set<User>().AsNoTracking()
            .Where(u => u.Status == UserStatuses.Active
                && (u.Role.Code == RoleCodes.TruongPhongKhaiThac || u.DepartmentId == IdentitySeed.Departments.KhaiThac.Id))
            .Select(u => new
            {
                u.Id,
                RoleCode = u.Role.Code,
                u.Role.Permissions,
            })
            .ToListAsync(ct);

        return opsUsers
            .Where(u => u.RoleCode == RoleCodes.TruongPhongKhaiThac
                || (u.Permissions?.Contains(Permissions.VolumeLock, StringComparer.Ordinal) ?? false))
            .Select(u => u.Id)
            .Distinct()
            .ToList();
    }

    private int ResolveConfiguredDueDays()
    {
        var raw = configuration[ProductionReconciliationRules.DueDaysConfigKey];
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : ProductionReconciliationRules.DefaultDueDays;
    }

    private static bool TryParseOptionalIdempotencyKey(string? header, out Guid? key, out IActionResult? failure)
    {
        key = null;
        failure = null;
        if (string.IsNullOrWhiteSpace(header))
        {
            return true;
        }

        if (!Guid.TryParse(header.Trim(), out var parsed) || parsed == Guid.Empty)
        {
            failure = new BadRequestObjectResult(new ProblemDetails
            {
                Title = "Idempotency-Key không hợp lệ",
                Detail = "Idempotency-Key phải có định dạng UUID hợp lệ.",
                Status = StatusCodes.Status400BadRequest,
            });
            return false;
        }

        key = parsed;
        return true;
    }

    private Task<int> LockIdempotencyAsync(Guid key, CancellationToken ct)
    {
        var lockKey = $"production-entry:{currentUser.Id}:{key}";
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
    }

    private async Task<OperationsOutcome<T>?> TryReplayAsync<T>(Guid key, string hash, CancellationToken ct)
    {
        var existing = await db.Set<ProductionEntryRequest>().AsNoTracking()
            .SingleOrDefaultAsync(r => r.CreatedBy == currentUser.Id && r.IdempotencyKey == key, ct);
        if (existing is null)
        {
            return null;
        }

        if (!string.Equals(existing.RequestHash, hash, StringComparison.Ordinal))
        {
            return new(Failure: ConflictProblem(
                "Trùng Idempotency-Key với nội dung khác",
                "Khóa chống gửi trùng này đã được dùng cho một yêu cầu khác.",
                "IdempotencyConflict"));
        }

        var data = JsonSerializer.Deserialize<T>(existing.ResultJson, WebJson);
        return new(Data: data);
    }

    private void SaveIdempotencyRecord<T>(Guid key, string kind, string hash, T payload, DateTimeOffset now)
    {
        db.Add(new ProductionEntryRequest
        {
            Id = Guid.NewGuid(),
            CreatedBy = currentUser.Id,
            IdempotencyKey = key,
            Kind = kind,
            RequestHash = hash,
            ResultJson = JsonSerializer.Serialize(payload, WebJson),
            CreatedAt = now,
        });
    }

    private static List<IFormFile> ValidateUploadedFiles(List<IFormFile>? files, Dictionary<string, string[]> errors)
    {
        var list = files ?? [];
        if (list.Count == 0)
        {
            return [];
        }

        var messages = new List<string>();
        if (list.Count > AttachmentRules.MaxFilesPerUpload)
        {
            messages.Add($"Tối đa {AttachmentRules.MaxFilesPerUpload} tệp mỗi lần tải lên.");
        }

        foreach (var file in list)
        {
            var safeName = AttachmentRules.SafeFileName(file.FileName);
            var ext = Path.GetExtension(safeName).ToLowerInvariant();
            if (string.IsNullOrEmpty(ext) || !AttachmentRules.AllowedExtensions.Contains(ext))
            {
                messages.Add($"Tệp \"{safeName}\" không thuộc định dạng cho phép ({AttachmentRules.AllowedExtensionsText}).");
            }
            else if (file.Length <= 0)
            {
                messages.Add($"Tệp \"{safeName}\" rỗng.");
            }
            else if (file.Length > AttachmentRules.MaxFileSizeBytes)
            {
                messages.Add($"Tệp \"{safeName}\" vượt quá {AttachmentRules.MaxFileSizeBytes / (1024 * 1024)} MB.");
            }
        }

        if (messages.Count > 0)
        {
            errors["files"] = [.. messages];
        }

        return list;
    }

    private static async Task<List<string>> ComputeFileFingerprintsAsync(IReadOnlyList<IFormFile> files, CancellationToken ct)
    {
        var hashes = new List<string>(files.Count);
        foreach (var file in files)
        {
            await using var stream = file.OpenReadStream();
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
            hashes.Add($"{AttachmentRules.SafeFileName(file.FileName)}:{file.Length}:{hash}");
        }
        return hashes;
    }

    private static string ComputeHash(object value)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, WebJson));
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private void DeletePhysicalFiles(IEnumerable<StoredAttachment> files)
    {
        foreach (var file in files)
        {
            try
            {
                storage.Delete(file.StoragePath);
            }
            catch
            {
                // Không che mất lỗi gốc khi dọn tệp.
            }
        }
    }

    private static ProductionReconciliationAttachmentDto ToAttachmentDto(StoredAttachment a) =>
        new(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt);

    private static string FormatDate(DateTimeOffset value) =>
        DateOnly.FromDateTime(value.UtcDateTime).ToString(ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture);

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static string? ReadString(JsonObject obj, string key)
    {
        if (!obj.TryGetPropertyValue(key, out var node) || node is null) return null;
        return node is JsonValue val && val.TryGetValue<string>(out var s) ? s : node.ToString();
    }

    private static int? ReadInt(JsonObject obj, string key)
    {
        if (!obj.TryGetPropertyValue(key, out var node) || node is not JsonValue val) return null;
        if (val.TryGetValue<int>(out var i)) return i;
        return int.TryParse(val.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    private static long? ReadLong(JsonObject obj, string key)
    {
        if (!obj.TryGetPropertyValue(key, out var node) || node is not JsonValue val) return null;
        if (val.TryGetValue<long>(out var l)) return l;
        return long.TryParse(val.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    private static NotFoundObjectResult NotFoundProblem(string title, string detail) =>
        new(new ProblemDetails
        {
            Title = title,
            Detail = detail,
            Status = StatusCodes.Status404NotFound,
        });

    private static BadRequestObjectResult BadRequestProblem(string title, string detail, string reason)
    {
        var problem = new ProblemDetails
        {
            Title = title,
            Detail = detail,
            Status = StatusCodes.Status400BadRequest,
        };
        problem.Extensions["reason"] = reason;
        return new BadRequestObjectResult(problem);
    }

    private static ConflictObjectResult ConflictProblem(string title, string detail, string reason)
    {
        var problem = new ProblemDetails
        {
            Title = title,
            Detail = detail,
            Status = StatusCodes.Status409Conflict,
        };
        problem.Extensions["reason"] = reason;
        return new ConflictObjectResult(problem);
    }

    private static BadRequestObjectResult ValidationFailure(Dictionary<string, string[]> errors) =>
        new(new ValidationProblemDetails(errors)
        {
            Title = "Thông tin gửi lên chưa hợp lệ.",
            Status = StatusCodes.Status400BadRequest,
        });
}
