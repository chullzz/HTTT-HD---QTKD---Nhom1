using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Billing;

/// <summary>
/// Nạp 11 Bảng thanh toán (<see cref="PaymentSheet"/>), 33 dòng chi tiết (<see cref="PaymentSheetLine"/>)
/// và 7 bản ghi Công nợ (<see cref="Receivable"/>) gắn với 7 Bảng thanh toán đã <c>Published</c>,
/// phủ đủ 4 trạng thái (Settled, PartiallyPaid, Outstanding, Overdue) cho môi trường Development (TASK-82).
/// Tổng tiền và thuế tự tính nhất quán từ đơn giá Bảng giá và thuế suất.
/// </summary>
public sealed class BillingDevSeed(
    AppDbContext db,
    TimeProvider clock,
    ILogger<BillingDevSeed> logger) : IDevBusinessSeeder
{
    public static readonly Guid Sheet1Id = Guid.Parse("71000000-0000-0000-0000-000000000001");
    public static readonly Guid Sheet2Id = Guid.Parse("71000000-0000-0000-0000-000000000002");
    public static readonly Guid Sheet3Id = Guid.Parse("71000000-0000-0000-0000-000000000003");
    public static readonly Guid Sheet4Id = Guid.Parse("71000000-0000-0000-0000-000000000004");
    public static readonly Guid Sheet5Id = Guid.Parse("71000000-0000-0000-0000-000000000005");
    public static readonly Guid Sheet6Id = Guid.Parse("71000000-0000-0000-0000-000000000006");
    public static readonly Guid Sheet7Id = Guid.Parse("71000000-0000-0000-0000-000000000007");
    public static readonly Guid Sheet8Id = Guid.Parse("71000000-0000-0000-0000-000000000008");
    public static readonly Guid Sheet9Id = Guid.Parse("71000000-0000-0000-0000-000000000009");
    public static readonly Guid Sheet10Id = Guid.Parse("71000000-0000-0000-0000-000000000010");
    public static readonly Guid Sheet11Id = Guid.Parse("71000000-0000-0000-0000-000000000011");

    public static readonly Guid PendingApprovalInstanceId = Guid.Parse("41000000-0000-0000-0001-000000000001");

    public static readonly Guid[] AllSheetIds =
    [
        Sheet1Id, Sheet2Id, Sheet3Id, Sheet4Id, Sheet5Id,
        Sheet6Id, Sheet7Id, Sheet8Id, Sheet9Id, Sheet10Id,
        Sheet11Id,
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public int Order => 80;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        DateTimeOffset Day(int offsetDays) => new(today.AddDays(offsetDays).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var contractsById = await db.Set<Contract>().AsNoTracking()
            .Where(c => ContractDevSeed.AllIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var existingPeriodIds = await db.Set<ProductionPeriod>().AsNoTracking()
            .Where(p => OperationsDevSeed.AllPeriodIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToHashSetAsync(cancellationToken);

        var existingPriceListIds = await db.Set<PriceList>().AsNoTracking()
            .Where(p => PricingDevSeed.AllPriceListIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToHashSetAsync(cancellationToken);

        var priceLines = await db.Set<PriceListLine>().AsNoTracking()
            .Where(l => PricingDevSeed.AllPriceListIds.Contains(l.PriceListId))
            .ToListAsync(cancellationToken);

        var serviceTaxRates = await (
            from s in db.Set<Service>().AsNoTracking()
            join t in db.Set<TaxRate>().AsNoTracking() on s.TaxRateId equals t.Id
            join u in db.Set<UnitOfMeasure>().AsNoTracking() on s.UnitOfMeasureId equals u.Id
            select new { s.Id, t.Rate, Unit = u.Name })
            .ToDictionaryAsync(x => x.Id, x => (x.Rate, x.Unit), cancellationToken);

        var specs = new SheetSpec[]
        {
            // 1. Published + Settled (Tân Cảng T-2)
            new(Sheet1Id, "TT-2025-0001", ContractDevSeed.ActiveContractId, OperationsDevSeed.TanCangPeriod1Id, PricingDevSeed.ActivePriceListId,
                "Published", "Agreed", IdentitySeed.Users.ThuHuong.Id, Day(-57),
                [
                    (PricingDevSeed.ContainerHandlingServiceId, 48m, 1_350_000m),
                    (PricingDevSeed.YardStorageServiceId, 220m, 180_000m),
                    (PricingDevSeed.RoadTransportServiceId, 35m, 950_000m),
                    (PricingDevSeed.Container40HandlingServiceId, 24m, 2_050_000m),
                ]),
            // 2. Published + PartiallyPaid (Tân Cảng T-1)
            new(Sheet2Id, "TT-2025-0002", ContractDevSeed.ActiveContractId, OperationsDevSeed.TanCangPeriod2Id, PricingDevSeed.ActivePriceListId,
                "Published", "Agreed", IdentitySeed.Users.ThuHuong.Id, Day(-27),
                [
                    (PricingDevSeed.ContainerHandlingServiceId, 62m, 1_350_000m),
                    (PricingDevSeed.YardStorageServiceId, 310m, 180_000m),
                    (PricingDevSeed.RoadTransportServiceId, 44m, 950_000m),
                    (PricingDevSeed.Container40HandlingServiceId, 30m, 2_050_000m),
                ]),
            // 3. Published + Settled (Hải An T-2)
            new(Sheet3Id, "TT-2025-0003", ContractDevSeed.ActiveContract2Id, OperationsDevSeed.HaiAnPeriod1Id, PricingDevSeed.ActivePriceList2Id,
                "Published", "Agreed", IdentitySeed.Users.BaoNgoc.Id, Day(-56),
                [
                    (PricingDevSeed.ContainerHandlingServiceId, 42m, 1_280_000m),
                    (PricingDevSeed.Container40HandlingServiceId, 26m, 1_950_000m),
                    (PricingDevSeed.YardStorageServiceId, 190m, 170_000m),
                    (PricingDevSeed.RoadTransportServiceId, 30m, 880_000m),
                ]),
            // 4. Published + Overdue (Hải An T-1 — quá hạn thanh toán)
            new(Sheet4Id, "TT-2025-0004", ContractDevSeed.ActiveContract2Id, OperationsDevSeed.HaiAnPeriod2Id, PricingDevSeed.ActivePriceList2Id,
                "Published", "Agreed", IdentitySeed.Users.BaoNgoc.Id, Day(-26),
                [
                    (PricingDevSeed.ContainerHandlingServiceId, 50m, 1_280_000m),
                    (PricingDevSeed.Container40HandlingServiceId, 32m, 1_950_000m),
                    (PricingDevSeed.YardStorageServiceId, 240m, 170_000m),
                    (PricingDevSeed.RoadTransportServiceId, 36m, 880_000m),
                ]),
            // 5. Published + PartiallyPaid (Gemadept T-1)
            new(Sheet5Id, "TT-2025-0005", ContractDevSeed.ActiveContract3Id, OperationsDevSeed.GemadeptPeriod1Id, PricingDevSeed.ActivePriceList3Id,
                "Published", "Agreed", IdentitySeed.Users.ThuHuong.Id, Day(-25),
                [
                    (PricingDevSeed.Container40HandlingServiceId, 40m, 2_100_000m),
                    (PricingDevSeed.ReeferStorageServiceId, 180m, 420_000m),
                    (PricingDevSeed.StsCraneRentalServiceId, 22m, 3_600_000m),
                ]),
            // 6. Published + Outstanding (Sotrans T-1 — chưa đến hạn thanh toán)
            new(Sheet6Id, "TT-2025-0006", ContractDevSeed.ActiveContract4Id, OperationsDevSeed.SotransPeriod1Id, PricingDevSeed.ActivePriceList4Id,
                "Published", "Agreed", IdentitySeed.Users.BaoNgoc.Id, Day(-10),
                [
                    (PricingDevSeed.BondedWarehouseServiceId, 1450m, 65_000m),
                    (PricingDevSeed.YardLiftServiceId, 95m, 320_000m),
                ]),
            // 7. Published + Overdue (Tân Cảng T0 đã phát hành sớm, quá hạn 3 ngày sau đợt tạm thanh toán 25%)
            new(Sheet7Id, "TT-2025-0007", ContractDevSeed.ActiveContractId, OperationsDevSeed.TanCangPeriod3Id, PricingDevSeed.ActivePriceListId,
                "Published", "Agreed", IdentitySeed.Users.ThuHuong.Id, Day(-18),
                [
                    (PricingDevSeed.ContainerHandlingServiceId, 55m, 1_350_000m),
                    (PricingDevSeed.YardStorageServiceId, 260m, 180_000m),
                    (PricingDevSeed.RoadTransportServiceId, 38m, 950_000m),
                ]),
            // 8. PendingApproval (Gemadept T0 chờ duyệt)
            new(Sheet8Id, "TT-2025-0008", ContractDevSeed.ActiveContract3Id, OperationsDevSeed.GemadeptPeriod2Id, PricingDevSeed.ActivePriceList3Id,
                "PendingApproval", ReconciliationStatuses.Agreed, IdentitySeed.Users.ThuHuong.Id, Day(-3),
                [
                    (PricingDevSeed.Container40HandlingServiceId, 45m, 2_100_000m),
                    (PricingDevSeed.ReeferStorageServiceId, 210m, 420_000m),
                    (PricingDevSeed.StsCraneRentalServiceId, 26m, 3_600_000m),
                ]),
            // 9. CustomerDisputed (Hải An T0 đang có phản hồi chênh lệch)
            new(Sheet9Id, "TT-2025-0009", ContractDevSeed.ActiveContract2Id, OperationsDevSeed.HaiAnPeriod3Id, PricingDevSeed.ActivePriceList2Id,
                "CustomerDisputed", "Disputed", IdentitySeed.Users.BaoNgoc.Id, Day(-2),
                [
                    (PricingDevSeed.ContainerHandlingServiceId, 46m, 1_280_000m),
                    (PricingDevSeed.RoadTransportServiceId, 33m, 880_000m),
                ]),
            // 10. Draft (Sotrans T0 bản nháp)
            new(Sheet10Id, "TT-2025-0010", ContractDevSeed.ActiveContract4Id, OperationsDevSeed.SotransPeriod2Id, PricingDevSeed.ActivePriceList4Id,
                "Draft", null, IdentitySeed.Users.BaoNgoc.Id, Day(-1),
                [
                    (PricingDevSeed.BondedWarehouseServiceId, 1620m, 65_000m),
                    (PricingDevSeed.RoadTransportServiceId, 42m, 920_000m),
                ]),
            // 11. CustomerAgreed (Sotrans T-2, sẵn sàng Gửi duyệt để demo trọn luồng duyệt và gửi ký)
            new(Sheet11Id, "TT-2025-0011", ContractDevSeed.ActiveContract4Id, OperationsDevSeed.SotransPeriod3Id, PricingDevSeed.ActivePriceList4Id,
                "CustomerAgreed", ReconciliationStatuses.Agreed, IdentitySeed.Users.BaoNgoc.Id, Day(-1),
                [
                    (PricingDevSeed.BondedWarehouseServiceId, 480m, 65_000m),
                    (PricingDevSeed.YardLiftServiceId, 30m, 320_000m),
                ]),
        };

        var builtSheets = new Dictionary<Guid, (PaymentSheet Sheet, List<PaymentSheetLine> Lines)>();
        var lineSeq = 1;
        var skippedSheets = 0;

        foreach (var spec in specs)
        {
            if (!contractsById.TryGetValue(spec.ContractId, out var contract)
                || !existingPeriodIds.Contains(spec.PeriodId)
                || !existingPriceListIds.Contains(spec.PriceListId))
            {
                skippedSheets++;
                continue;
            }

            var lines = new List<PaymentSheetLine>();
            decimal subtotal = 0m;
            decimal totalTax = 0m;
            var missingService = false;

            foreach (var (serviceId, qty, fallbackUnitPrice) in spec.Lines)
            {
                if (!serviceTaxRates.TryGetValue(serviceId, out var meta))
                {
                    missingService = true;
                    break;
                }

                var matchedPriceLine = priceLines.FirstOrDefault(l => l.PriceListId == spec.PriceListId && l.ServiceId == serviceId);
                var unitPrice = matchedPriceLine?.UnitPrice ?? fallbackUnitPrice;
                var lineTotal = Math.Round(qty * unitPrice, 2, MidpointRounding.AwayFromZero);
                var taxAmount = Math.Round(lineTotal * meta.Rate, 2, MidpointRounding.AwayFromZero);

                subtotal += lineTotal;
                totalTax += taxAmount;

                lines.Add(new PaymentSheetLine
                {
                    Id = Guid.Parse($"72000000-0000-0000-0000-{lineSeq++:000000000000}"),
                    PaymentSheetId = spec.Id,
                    ServiceId = serviceId,
                    PriceListId = spec.PriceListId,
                    Unit = matchedPriceLine?.Unit ?? meta.Unit,
                    Quantity = qty,
                    UnitPrice = unitPrice,
                    LineTotal = lineTotal,
                    TaxRate = meta.Rate,
                    TaxAmount = taxAmount,
                });
            }

            if (missingService || lines.Count == 0)
            {
                skippedSheets++;
                continue;
            }

            var sheet = new PaymentSheet
            {
                Id = spec.Id,
                Code = spec.Code,
                CustomerId = contract.CustomerId,
                ContractId = contract.Id,
                PeriodId = spec.PeriodId,
                DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
                IsAdjustment = false,
                Subtotal = subtotal,
                TotalTax = totalTax,
                GrandTotal = subtotal + totalTax,
                Status = spec.Status,
                ReconciliationStatus = spec.ReconciliationStatus,
                AssignedTo = spec.CreatedBy,
                CreatedBy = spec.CreatedBy,
                CreatedAt = spec.CreatedAt,
                UpdatedAt = spec.Status == "Draft" ? null : spec.CreatedAt.AddHours(6),
            };

            builtSheets[spec.Id] = (sheet, lines);
        }

        if (!await db.Set<PaymentSheet>().AnyAsync(cancellationToken))
        {
            if (skippedSheets > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi payment_sheets vì thiếu Hợp đồng, Kỳ sản lượng, Bảng giá hoặc Dịch vụ mẫu tương ứng.",
                    skippedSheets);
            }

            if (builtSheets.Count > 0)
            {
                db.AddRange(builtSheets.Values.Select(x => x.Sheet));
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng payment_sheets vì đã có dữ liệu.");
        }

        var existingSheets = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(s => AllSheetIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);

        await SeedPendingApprovalAsync(existingSheets.GetValueOrDefault(Sheet8Id), cancellationToken);

        if (!await db.Set<PaymentSheetLine>().AnyAsync(cancellationToken))
        {
            var linesToInsert = new List<PaymentSheetLine>();
            var skippedLines = 0;

            foreach (var (sheetId, (_, lines)) in builtSheets)
            {
                if (!existingSheets.ContainsKey(sheetId))
                {
                    skippedLines += lines.Count;
                    continue;
                }

                linesToInsert.AddRange(lines);
            }

            if (skippedLines > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi payment_sheet_lines vì thiếu Bảng thanh toán mẫu tương ứng.",
                    skippedLines);
            }

            if (linesToInsert.Count > 0)
            {
                db.AddRange(linesToInsert);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng payment_sheet_lines vì đã có dữ liệu.");
        }

        if (!await db.Set<Receivable>().AnyAsync(cancellationToken))
        {
            var receivableSpecs = new (Guid Id, Guid SheetId, string Status, decimal PaidRatio, int DueOffsetDays, string? PaymentNote)[]
            {
                (Guid.Parse("73000000-0000-0000-0000-000000000001"), Sheet1Id, "Settled", 1.00m, -42, "UNC-TC-2025-001 — Chuyển khoản đủ 100% đúng hạn."),
                (Guid.Parse("73000000-0000-0000-0000-000000000002"), Sheet2Id, "PartiallyPaid", 0.60m, 5, "UNC-TC-2025-002 — Thanh toán đợt 1 (60% giá trị bảng thanh toán)."),
                (Guid.Parse("73000000-0000-0000-0000-000000000003"), Sheet3Id, "Settled", 1.00m, -41, "UNC-HA-2025-001 — Thanh toán đủ kỳ sản lượng T-2."),
                (Guid.Parse("73000000-0000-0000-0000-000000000004"), Sheet4Id, "Overdue", 0.00m, -11, null),
                (Guid.Parse("73000000-0000-0000-0000-000000000005"), Sheet5Id, "PartiallyPaid", 0.50m, 7, "UNC-GMD-2025-001 — Đã thanh toán 50%, phần còn lại hẹn chuyển trong tuần."),
                (Guid.Parse("73000000-0000-0000-0000-000000000006"), Sheet6Id, "Outstanding", 0.00m, 10, null),
                (Guid.Parse("73000000-0000-0000-0000-000000000007"), Sheet7Id, "Overdue", 0.25m, -3, "UNC-TC-2025-003 — Tạm thanh toán 25%, phần còn lại đã quá hạn."),
            };

            var receivables = new List<Receivable>();
            var skippedReceivables = 0;

            foreach (var r in receivableSpecs)
            {
                if (!existingSheets.TryGetValue(r.SheetId, out var sheet))
                {
                    skippedReceivables++;
                    continue;
                }

                var paid = Math.Round(sheet.GrandTotal * r.PaidRatio, 2, MidpointRounding.AwayFromZero);
                var remaining = Math.Max(0m, sheet.GrandTotal - paid);
                var paymentRecords = paid > 0
                    ? JsonSerializer.Serialize(new[]
                    {
                        new { paidAt = sheet.CreatedAt.AddDays(5), amount = paid, method = "BankTransfer", note = r.PaymentNote }
                    }, JsonOptions)
                    : "[]";

                receivables.Add(new Receivable
                {
                    Id = r.Id,
                    PaymentSheetId = sheet.Id,
                    CustomerId = sheet.CustomerId,
                    TotalAmount = sheet.GrandTotal,
                    PaidAmount = paid,
                    RemainingAmount = remaining,
                    DueDate = Day(r.DueOffsetDays),
                    Status = r.Status,
                    PaymentRecords = paymentRecords,
                    CreatedAt = sheet.CreatedAt,
                    UpdatedAt = paid > 0 ? sheet.CreatedAt.AddDays(5) : null,
                });
            }

            if (skippedReceivables > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi receivables vì thiếu Bảng thanh toán mẫu tương ứng.",
                    skippedReceivables);
            }

            if (receivables.Count > 0)
            {
                db.AddRange(receivables);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng receivables vì đã có dữ liệu.");
        }
    }

    /// <summary>Lượt duyệt đang chờ Ban Giám đốc của TT-2025-0008; nằm ở đây vì cần Bảng thanh toán đã tồn tại.</summary>
    private async Task SeedPendingApprovalAsync(PaymentSheet? sheet, CancellationToken cancellationToken)
    {
        if (sheet is not { Status: PaymentSheetApprovalHandler.PendingApprovalStatus }
            || !await db.Set<WorkflowStep>().AnyAsync(s => s.Id == ApprovalSeed.PaymentSheetDirectorStepId, cancellationToken)
            || await db.Set<ApprovalInstance>().AnyAsync(
                i => i.DocumentType == ApprovalSeed.PaymentSheetDocumentType && i.DocumentId == sheet.Id, cancellationToken))
        {
            return;
        }

        var stepId = Guid.Parse("42000000-0000-0000-0001-000000000001");
        db.Add(new ApprovalInstance
        {
            Id = PendingApprovalInstanceId,
            DocumentType = ApprovalSeed.PaymentSheetDocumentType,
            DocumentId = sheet.Id,
            WorkflowDefinitionId = ApprovalSeed.PaymentSheetDefinitionId,
            Status = ApprovalInstanceStatus.Running,
            SubmittedByUserId = sheet.CreatedBy,
            SubmittedAtUtc = sheet.UpdatedAt ?? sheet.CreatedAt,
            Steps =
            [
                new ApprovalInstanceStep
                {
                    Id = stepId,
                    WorkflowStepId = ApprovalSeed.PaymentSheetDirectorStepId,
                    OrderNo = 1,
                    Status = ApprovalStepStatus.InProgress,
                    Approvers = [new ApprovalStepApprover { ApprovalInstanceStepId = stepId, UserId = IdentitySeed.Users.DucHung.Id }],
                },
            ],
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private sealed record SheetSpec(
        Guid Id,
        string Code,
        Guid ContractId,
        Guid PeriodId,
        Guid PriceListId,
        string Status,
        string? ReconciliationStatus,
        Guid CreatedBy,
        DateTimeOffset CreatedAt,
        (Guid ServiceId, decimal Quantity, decimal FallbackUnitPrice)[] Lines);
}
