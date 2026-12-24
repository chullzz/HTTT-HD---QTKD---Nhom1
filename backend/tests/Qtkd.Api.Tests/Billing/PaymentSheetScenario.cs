using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Billing;

/// <summary>Dữ liệu dùng chung cho test duyệt và gửi ký Bảng thanh toán (TASK-91).</summary>
internal static class PaymentSheetScenario
{
    public static async Task<T> QueryAsync<T>(this WebApplicationFactory<Program> factory, Func<AppDbContext, Task<T>> query)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>
    /// Bộ seed nghiệp vụ tắt trong test nên tự nạp quy trình. Phải tắt lại sau test
    /// vì các lớp test khác dùng chung database và giả định Bảng thanh toán chưa có quy trình.
    /// </summary>
    public static Task SetWorkflowActiveAsync(WebApplicationFactory<Program> factory, bool active) =>
        factory.QueryAsync(async db =>
        {
            var workflow = await db.Set<WorkflowDefinition>().SingleOrDefaultAsync(d => d.Id == ApprovalSeed.PaymentSheetDefinitionId);
            if (workflow is null)
            {
                workflow = new WorkflowDefinition
                {
                    Id = ApprovalSeed.PaymentSheetDefinitionId,
                    Name = ApprovalSeed.PaymentSheetDefinitionName,
                    DocumentType = ApprovalSeed.PaymentSheetDocumentType,
                    Steps =
                    [
                        new WorkflowStep
                        {
                            Id = ApprovalSeed.PaymentSheetDirectorStepId,
                            OrderNo = 1,
                            Name = "Ban Giám đốc",
                            ApproverRoleCode = RoleCodes.GiamDoc,
                        },
                    ],
                };
                db.Add(workflow);
            }

            workflow.Status = active ? WorkflowDefinitionStatus.Active : WorkflowDefinitionStatus.Inactive;
            return await db.SaveChangesAsync();
        });

    /// <summary>Bảng thanh toán của Thu Hương: 15 × 1.000.000 (8%) + 20 × 250.000 (10%) = 21.700.000.</summary>
    public static Task<PaymentSheet> SeedSheetAsync(
        WebApplicationFactory<Program> factory,
        string status,
        PaymentSheet? adjustmentOf = null) =>
        factory.QueryAsync(async db =>
        {
            var token = Guid.NewGuid().ToString("N")[..8];
            var creator = IdentitySeed.Users.ThuHuong.Id;
            var customerId = adjustmentOf?.CustomerId ?? Guid.NewGuid();
            var contractId = adjustmentOf?.ContractId ?? Guid.NewGuid();
            var periodId = adjustmentOf?.PeriodId ?? Guid.NewGuid();
            var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = $"Cont-{token}" };
            var tax8 = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT8-{token}", Rate = 0.08m };
            var tax10 = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT10-{token}", Rate = 0.10m };
            Service NewService(string code, TaxRate tax) => new()
            {
                Id = Guid.NewGuid(),
                Code = $"{code}-{token}",
                Name = $"Dịch vụ {code}",
                ServiceGroupId = CatalogSeed.Groups[0].Id,
                UnitOfMeasureId = unit.Id,
                TaxRateId = tax.Id,
            };
            var s1 = NewService("DV1", tax8);
            var s2 = NewService("DV2", tax10);

            if (adjustmentOf is null)
            {
                db.Add(new Customer
                {
                    Id = customerId,
                    Code = $"KH-{token}",
                    Name = $"Khách hàng {token}",
                    TaxCode = $"04{token}",
                    Address = "TP.HCM",
                    Representative = "Nguyễn Văn A",
                    ContactPerson = "Trần Thị B",
                    Phone = "0901234567",
                    Email = $"{token}@customer.example.com",
                    Status = CustomerStatus.Active,
                });
                db.Add(new Contract
                {
                    Id = contractId,
                    Code = $"HD-{token}",
                    CustomerId = customerId,
                    Name = $"Hợp đồng {token}",
                    DocumentTypeId = DocumentTypeSeed.Contract.Id,
                    Status = ContractStatus.Active,
                    CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                });
                db.Add(new ProductionPeriod
                {
                    Id = periodId,
                    ContractId = contractId,
                    PeriodName = $"Kỳ 11/2026 {token}",
                    PeriodStart = DateTimeOffset.Parse("2026-11-01T00:00:00Z"),
                    PeriodEnd = DateTimeOffset.Parse("2026-11-30T00:00:00Z"),
                    IsLocked = true,
                    ReconciliationStatus = "Agreed",
                    ReconciliationLog = """[{"action":"ManualCustomerAgreed","newStatus":"Agreed","note":"Khách đồng ý qua email","at":"2026-12-01T02:00:00Z"}]""",
                });
            }

            var priceList = new PriceList
            {
                Id = Guid.NewGuid(),
                Code = $"BG-{token}",
                CustomerId = customerId,
                ContractId = contractId,
                DocumentTypeId = DocumentTypeSeed.PriceList.Id,
                VersionNumber = 1,
                EffectiveFrom = DateTimeOffset.Parse("2026-11-01T00:00:00Z"),
                EffectiveTo = DateTimeOffset.Parse("2026-11-30T00:00:00Z"),
                Status = "Expired",
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            };
            var sheet = new PaymentSheet
            {
                Id = Guid.NewGuid(),
                Code = $"TT-{token}",
                CustomerId = customerId,
                ContractId = contractId,
                PeriodId = periodId,
                DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
                IsAdjustment = adjustmentOf is not null,
                OriginalPaymentSheetId = adjustmentOf?.Id,
                Subtotal = 20_000_000m,
                TotalTax = 1_700_000m,
                GrandTotal = 21_700_000m,
                Status = status,
                ReconciliationStatus = "CustomerAgreed",
                AssignedTo = creator,
                CreatedBy = creator,
            };
            db.AddRange(unit, tax8, tax10, s1, s2, priceList, sheet);
            db.AddRange(
                new PaymentSheetLine
                {
                    Id = Guid.NewGuid(),
                    PaymentSheetId = sheet.Id,
                    ServiceId = s1.Id,
                    PriceListId = priceList.Id,
                    Unit = unit.Name,
                    Quantity = 15m,
                    UnitPrice = 1_000_000m,
                    LineTotal = 15_000_000m,
                    TaxRate = 0.08m,
                    TaxAmount = 1_200_000m,
                },
                new PaymentSheetLine
                {
                    Id = Guid.NewGuid(),
                    PaymentSheetId = sheet.Id,
                    ServiceId = s2.Id,
                    PriceListId = priceList.Id,
                    Unit = unit.Name,
                    Quantity = 20m,
                    UnitPrice = 250_000m,
                    LineTotal = 5_000_000m,
                    TaxRate = 0.10m,
                    TaxAmount = 500_000m,
                });
            await db.SaveChangesAsync();
            return sheet;
        });
}
