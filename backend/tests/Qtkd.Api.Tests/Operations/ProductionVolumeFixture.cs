using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Operations;

/// <summary>Dữ liệu dựng sẵn cho test Ghi nhận sản lượng: một Hợp đồng Hiệu lực năm 2027 và vài Dịch vụ.</summary>
internal sealed record ProductionFixture(
    Guid ContractId,
    string ContractCode,
    string ServiceCode,
    Guid ServiceId,
    string SecondServiceCode,
    string InactiveServiceCode);

internal static class ProductionVolumeFixture
{
    public const string PeriodStart = "2027-03-01";
    public const string PeriodEnd = "2027-03-31";

    public static async Task<ProductionFixture> CreateAsync(ApiFactory api, ContractStatus status = ContractStatus.Active)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = "KH-" + Guid.NewGuid().ToString("N")[..9],
            Name = "Volume customer",
            TaxCode = Random.Shared.NextInt64(1000000000, 9999999999).ToString(),
            Address = "Test",
            Representative = "Test",
            ContactPerson = "Test",
            Phone = "0901234567",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var unit = await db.Set<UnitOfMeasure>().SingleOrDefaultAsync(u => u.Name == "Container");
        if (unit is null)
        {
            unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Container" };
            db.Add(unit);
        }

        var tax = new TaxRate { Id = Guid.NewGuid(), Name = "VAT-" + Guid.NewGuid().ToString("N"), Rate = 0.1m };
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = "HD-" + Guid.NewGuid().ToString("N"),
            CustomerId = customer.Id,
            Name = "Volume contract",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Status = status,
            EffectiveDate = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ExpiryDate = new DateTimeOffset(2027, 12, 31, 0, 0, 0, TimeSpan.Zero),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var services = new[] { "Active", "Active", "Inactive" }.Select(serviceStatus => new Service
        {
            Id = Guid.NewGuid(),
            Code = "S" + Guid.NewGuid().ToString("N")[..20],
            Name = "Logistics service",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
            Status = serviceStatus,
        }).ToArray();

        db.AddRange(customer, tax, contract);
        db.AddRange(services);
        await db.SaveChangesAsync();
        return new ProductionFixture(contract.Id, contract.Code, services[0].Code, services[0].Id, services[1].Code, services[2].Code);
    }

    public static HttpClient Operator(ApiFactory api) => api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

    public static MultipartFormDataContent ManualForm(
        ProductionFixture f,
        string? occurrence = "2027-03-10",
        string? quantity = "12.5",
        string? documentNumber = "CT-001",
        string? documentDate = "2027-03-10",
        string? serviceId = null,
        string start = PeriodStart,
        string end = PeriodEnd)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(f.ContractId.ToString()), "ContractId" },
            { new StringContent(start), "PeriodStart" },
            { new StringContent(end), "PeriodEnd" },
            { new StringContent(serviceId ?? f.ServiceId.ToString()), "ServiceId" },
        };
        Add(form, "OccurrenceDate", occurrence);
        Add(form, "Quantity", quantity);
        Add(form, "DocumentNumber", documentNumber);
        Add(form, "DocumentDate", documentDate);
        return form;
    }

    public static async Task<HttpResponseMessage> RecordAsync(HttpClient client, MultipartFormDataContent form, Guid? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/production-volumes") { Content = form };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key.Value.ToString());
        }

        return await client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> PreviewAsync(HttpClient client, ProductionFixture f, byte[] file, string fileName = "san-luong.xlsx")
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(f.ContractId.ToString()), "ContractId" },
            { new StringContent(PeriodStart), "PeriodStart" },
            { new StringContent(PeriodEnd), "PeriodEnd" },
        };
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(content, "File", fileName);
        return client.PostAsync("/api/v1/production-volumes/import/preview", form);
    }

    public static async Task<HttpResponseMessage> ConfirmAsync(HttpClient client, ProductionFixture f, object[] rows, Guid? key, int? skipped = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/production-volumes/import")
        {
            Content = JsonContent.Create(new
            {
                contractId = f.ContractId,
                periodStart = PeriodStart,
                periodEnd = PeriodEnd,
                fileName = "san-luong.xlsx",
                skippedRowCount = skipped,
                rows,
            }),
        };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key.Value.ToString());
        }

        return await client.SendAsync(request);
    }

    public static object Row(int number, string serviceCode, string occurrence = "2027-03-10", decimal quantity = 5, string documentNumber = "CT-1", string? documentDate = null) =>
        new { rowNumber = number, serviceCode, occurrenceDate = occurrence, quantity, documentNumber, documentDate };

    /// <summary>Tệp Excel đúng mẫu: dòng 1 là tiêu đề, dữ liệu từ dòng 2 (giá trị là chữ).</summary>
    public static byte[] Workbook(params string?[][] rows) => Workbook(null, rows);

    public static byte[] Workbook(Action<IXLWorksheet>? customize, params string?[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Sản lượng");
        string[] headers = [ProductionExcel.ColumnServiceCode, ProductionExcel.ColumnOccurrenceDate, ProductionExcel.ColumnQuantity, ProductionExcel.ColumnDocumentNumber, ProductionExcel.ColumnDocumentDate];
        for (var c = 0; c < headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }

        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                if (rows[r][c] is { } text)
                {
                    sheet.Cell(r + 2, c + 1).Value = text;
                }
            }
        }

        customize?.Invoke(sheet);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static async Task<List<ProductionVolume>> VolumesAsync(ApiFactory api, Guid contractId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await (
            from volume in db.Set<ProductionVolume>().AsNoTracking()
            join period in db.Set<ProductionPeriod>() on volume.PeriodId equals period.Id
            where period.ContractId == contractId
            orderby volume.CreatedAt, volume.Id
            select volume).ToListAsync();
    }

    public static async Task<ProductionPeriod?> PeriodAsync(ApiFactory api, Guid contractId)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ProductionPeriod>().AsNoTracking()
            .SingleOrDefaultAsync(p => p.ContractId == contractId);
    }

    public static async Task<List<ProductionPeriod>> PeriodsAsync(ApiFactory api, Guid contractId)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ProductionPeriod>().AsNoTracking()
            .Where(p => p.ContractId == contractId)
            .ToListAsync();
    }

    public static async Task SeedPeriodAsync(ApiFactory api, Guid contractId, bool locked = false, string status = "PendingReconciliation")
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Add(new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = contractId,
            PeriodName = "Kỳ 03/2027",
            PeriodStart = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero),
            PeriodEnd = new DateTimeOffset(2027, 3, 31, 0, 0, 0, TimeSpan.Zero),
            IsLocked = locked,
            ReconciliationStatus = status,
        });
        await db.SaveChangesAsync();
    }

    private static void Add(MultipartFormDataContent form, string name, string? value)
    {
        if (value is not null)
        {
            form.Add(new StringContent(value), name);
        }
    }
}
