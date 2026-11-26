using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Pricing;

// TASK-35 (PB-50): xuất PDF Bảng giá đang áp dụng, ghi rõ phiên bản và thời gian áp dụng.
public partial class PriceListVersionTests
{
    private static string Day(int offset) => DateTime.UtcNow.Date.AddDays(offset).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Active_price_list_exports_pdf_named_with_code_and_version_and_writes_audit_log()
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var (id, code) = await PriceListWithStatus(sales, "Active");

        using var response = await sales.GetAsync($"/api/v1/pricelists/{id}/export-pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"BangGia_{code}_v1.pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var pdfBytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.AsSpan().StartsWith("%PDF"u8));
        using var scope = api.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
            .AnyAsync(a => a.EntityId == id && a.Action == "ExportPriceListPdf" && a.UserId == IdentitySeed.Users.MinhAnh.Id));
    }

    [Fact]
    public async Task Pdf_texts_state_version_and_effective_period()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var v1 = await CreatedId(await Create(sales, customer, services, start: "2027-01-01", end: "2027-12-31"));
        await SetStatus(v1, "Active");
        using var version = await CreateVersion(sales, v1, services, start: "2027-06-01", end: "2027-12-31");
        var v2 = (await version.Content.ReadFromJsonAsync<PriceListDetail>())!;

        // Render PDF thật rồi trích text để chắc thông tin nằm trong file xuất ra
        var pdf = PriceListPdf.Render(v2, DateTimeOffset.UtcNow);
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var pdfText = string.Join(" ", doc.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
        Assert.Contains("Phiên bản 2", pdfText);
        Assert.Contains("01/06/2027", pdfText);
        Assert.Contains("31/12/2027", pdfText);
        Assert.Contains(v2.Code, pdfText);
        Assert.Equal($"BangGia_{v2.Code}_v2.pdf", PriceListPdf.FileName(v2));
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Approved")]
    [InlineData("Superseded")]
    public async Task Price_list_not_in_effect_cannot_be_exported(string status)
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var (id, _) = await PriceListWithStatus(sales, status);

        using var response = await sales.GetAsync($"/api/v1/pricelists/{id}/export-pdf");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Active_price_list_past_end_date_cannot_be_exported()
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var (id, _) = await PriceListWithStatus(sales, "Active");
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.EffectiveTo, PriceListOperations.UtcDate(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1))));

        using var response = await sales.GetAsync($"/api/v1/pricelists/{id}/export-pdf");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Only_owner_or_sales_head_can_export()
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var (id, _) = await PriceListWithStatus(sales, "Active");
        using var otherSales = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        using var head = api.CreateClientAs(IdentitySeed.Users.ThuHa.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);

        Assert.Equal(HttpStatusCode.NotFound, (await otherSales.GetAsync($"/api/v1/pricelists/{id}/export-pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/api/v1/pricelists/{id}/export-pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.GetAsync($"/api/v1/pricelists/{id}/export-pdf")).StatusCode);
    }

    private async Task<(Guid Id, string Code)> PriceListWithStatus(HttpClient sales, string status)
    {
        var (customer, services) = await Fixture();
        using var response = await Create(sales, customer, services, start: Day(-1), end: Day(30));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var detail = (await response.Content.ReadFromJsonAsync<PriceListDetail>())!;
        await SetStatus(detail.Id, status);
        return (detail.Id, detail.Code);
    }

    private async Task SetStatus(Guid id, string status)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, status));
    }
}
