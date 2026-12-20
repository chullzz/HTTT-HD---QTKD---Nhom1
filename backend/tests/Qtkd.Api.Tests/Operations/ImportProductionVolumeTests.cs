using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Operations;

/// <summary>Import Excel sản lượng (UC-33, PB-35, TASK-83): kiểm tra từng dòng, chỉ lưu dòng hợp lệ.</summary>
[Collection(ApiCollection.Name)]
public class ImportProductionVolumeTests(ApiFactory api)
{
    // Ô nghiệm thu: "Nhập được từ file Excel" + "Import Excel kiểm tra từng dòng, báo dòng lỗi".
    [Fact]
    public async Task Preview_reads_valid_rows_and_reports_each_error_row_with_its_excel_row_number()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var file = ProductionVolumeFixture.Workbook(
            [f.ServiceCode, "2027-03-05", "10", "CT-1", "2027-03-05"],
            ["KHONG-TON-TAI", "2027-03-06", "3", "CT-2", null],
            [f.SecondServiceCode, "10/03/2027", "2.5", "CT-3", null],
            [f.ServiceCode, "2027-03-07", "0", "CT-4", null],
            [f.ServiceCode, "2027-04-15", "4", "CT-5", null],
            [f.InactiveServiceCode, "2027-03-08", "4", "CT-6", null],
            [f.ServiceCode, "2027-03-09", "4", null, null]);

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, file);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var preview = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(7, preview.GetProperty("totalRows").GetInt32());
        Assert.Equal(2, preview.GetProperty("validCount").GetInt32());
        Assert.Equal(5, preview.GetProperty("errorCount").GetInt32());

        var valid = preview.GetProperty("validRows").EnumerateArray().ToList();
        Assert.Equal([2, 4], valid.Select(r => r.GetProperty("rowNumber").GetInt32()));
        Assert.Equal("Container", valid[0].GetProperty("unit").GetString());
        Assert.Equal("2027-03-10", valid[1].GetProperty("occurrenceDate").GetString());
        Assert.Equal(2.5m, valid[1].GetProperty("quantity").GetDecimal());

        var errors = preview.GetProperty("errorRows").EnumerateArray()
            .Select(e => (Row: e.GetProperty("rowNumber").GetInt32(), Field: e.GetProperty("field").GetString()))
            .ToList();
        Assert.Equal(
            [(3, "serviceCode"), (5, "quantity"), (6, "occurrenceDate"), (7, "serviceCode"), (8, "documentNumber")],
            errors);
        Assert.All(preview.GetProperty("errorRows").EnumerateArray(), e => Assert.False(string.IsNullOrWhiteSpace(e.GetProperty("message").GetString())));
    }

    [Fact]
    public async Task Preview_reports_a_text_quantity_that_could_mean_a_thousand_but_keeps_numeric_cells()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var file = ProductionVolumeFixture.Workbook(
            [f.ServiceCode, "2027-03-05", "1.000", "CT-1", null],
            [f.ServiceCode, "2027-03-06", null, "CT-2", null]);
        using var book = new XLWorkbook(new MemoryStream(file));
        book.Worksheet(1).Cell(3, 3).Value = 1.125;
        using var output = new MemoryStream();
        book.SaveAs(output);

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, output.ToArray());

        var preview = await response.Content.ReadFromJsonAsync<JsonElement>();
        var error = Assert.Single(preview.GetProperty("errorRows").EnumerateArray());
        Assert.Equal(2, error.GetProperty("rowNumber").GetInt32());
        Assert.Equal("quantity", error.GetProperty("field").GetString());
        var valid = Assert.Single(preview.GetProperty("validRows").EnumerateArray());
        Assert.Equal(1.125m, valid.GetProperty("quantity").GetDecimal());
    }

    [Fact]
    public async Task Confirm_counts_skipped_rows_not_individual_errors()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        object[] rows =
        [
            ProductionVolumeFixture.Row(2, f.ServiceCode, "2027-03-05", 10, "CT-1"),
            ProductionVolumeFixture.Row(3, f.ServiceCode, "2027-05-05", -4, "CT-2"),
        ];

        using var response = await ProductionVolumeFixture.ConfirmAsync(client, f, rows, Guid.NewGuid());

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, result.GetProperty("skippedErrorCount").GetInt32());
        Assert.Equal(2, result.GetProperty("errorRows").GetArrayLength());
    }

    [Fact]
    public async Task Preview_saves_nothing()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, ProductionVolumeFixture.Workbook([f.ServiceCode, "2027-03-05", "10", "CT-1", null]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
        Assert.Null(await ProductionVolumeFixture.PeriodAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Preview_reads_real_excel_date_and_number_cells()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var file = ProductionVolumeFixture.Workbook(sheet =>
        {
            sheet.Cell(2, 1).Value = f.ServiceCode;
            sheet.Cell(2, 2).Value = new DateTime(2027, 3, 12);
            sheet.Cell(2, 2).Style.DateFormat.Format = "dd/mm/yyyy";
            sheet.Cell(2, 3).Value = 7.25;
            sheet.Cell(2, 4).Value = 12345; // số chứng từ gõ dạng số
            sheet.Cell(2, 5).Value = new DateTime(2027, 3, 11);
            sheet.Cell(2, 5).Style.DateFormat.Format = "yyyy-mm-dd";
        });

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, file);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var row = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("validRows")[0];
        Assert.Equal("2027-03-12", row.GetProperty("occurrenceDate").GetString());
        Assert.Equal(7.25m, row.GetProperty("quantity").GetDecimal());
        Assert.Equal("12345", row.GetProperty("documentNumber").GetString());
        Assert.Equal("2027-03-11", row.GetProperty("documentDate").GetString());
    }

    [Fact]
    public async Task Preview_ignores_blank_rows()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var file = ProductionVolumeFixture.Workbook(
            [f.ServiceCode, "2027-03-05", "10", "CT-1", null],
            [null, null, null, null, null],
            [f.ServiceCode, "2027-03-06", "11", "CT-2", null]);

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, file);

        var preview = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, preview.GetProperty("totalRows").GetInt32());
        Assert.Equal(0, preview.GetProperty("errorCount").GetInt32());
    }

    [Fact]
    public async Task Preview_with_no_valid_row_is_unprocessable_and_lists_all_errors()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, ProductionVolumeFixture.Workbook(
            ["KHONG", "2027-03-05", "10", "CT-1", null],
            [f.ServiceCode, "2027-03-05", "-1", "CT-2", null]));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var preview = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, preview.GetProperty("validCount").GetInt32());
        Assert.Equal(2, preview.GetProperty("errorCount").GetInt32());
    }

    [Fact]
    public async Task Preview_of_a_file_without_data_rows_is_unprocessable()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, ProductionVolumeFixture.Workbook());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Preview_rejects_a_file_with_a_missing_required_column()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var file = ProductionVolumeFixture.Workbook(sheet => sheet.Cell(1, 3).Value = "Khối lượng");

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, file);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Số lượng", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Preview_rejects_a_corrupt_file()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, "đây không phải xlsx"u8.ToArray());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Preview_rejects_a_file_that_is_not_xlsx()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.PreviewAsync(client, f, ProductionVolumeFixture.Workbook(), "san-luong.csv");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("file", out _));
    }

    [Fact]
    public async Task Preview_requires_an_active_contract_and_an_unlocked_period()
    {
        var draft = await ProductionVolumeFixture.CreateAsync(api, Qtkd.Api.Contracts.ContractStatus.Draft);
        var locked = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, locked.ContractId, locked: true);
        using var client = ProductionVolumeFixture.Operator(api);

        using var draftResponse = await ProductionVolumeFixture.PreviewAsync(client, draft, ProductionVolumeFixture.Workbook());
        using var lockedResponse = await ProductionVolumeFixture.PreviewAsync(client, locked, ProductionVolumeFixture.Workbook());

        Assert.Equal(HttpStatusCode.BadRequest, draftResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, lockedResponse.StatusCode);
    }

    // Ô nghiệm thu: "dòng hợp lệ mới được lưu".
    [Fact]
    public async Task Confirm_saves_only_the_valid_rows()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        object[] rows =
        [
            ProductionVolumeFixture.Row(2, f.ServiceCode, "2027-03-05", 10, "CT-1", "2027-03-05"),
            ProductionVolumeFixture.Row(4, f.SecondServiceCode, "2027-03-10", 2.5m, "CT-3"),
        ];

        using var response = await ProductionVolumeFixture.ConfirmAsync(client, f, rows, Guid.NewGuid(), skipped: 5);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, result.GetProperty("savedCount").GetInt32());
        Assert.Equal(5, result.GetProperty("skippedErrorCount").GetInt32());
        Assert.False(result.GetProperty("reconciliationReset").GetBoolean());

        var volumes = await ProductionVolumeFixture.VolumesAsync(api, f.ContractId);
        Assert.Equal([10m, 2.5m], volumes.Select(v => v.Quantity).Order().Reverse());
        Assert.All(volumes, v => Assert.Equal("Container", v.Unit));
        Assert.Single(volumes.Select(v => v.PeriodId).Distinct());
    }

    [Fact]
    public async Task Confirm_revalidates_rows_and_skips_the_ones_that_became_invalid()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        object[] rows =
        [
            ProductionVolumeFixture.Row(2, f.ServiceCode, "2027-03-05", 10, "CT-1"),
            ProductionVolumeFixture.Row(3, f.ServiceCode, "2027-05-05", 10, "CT-2"),
            ProductionVolumeFixture.Row(4, f.ServiceCode, "2027-03-06", -4, "CT-3"),
            ProductionVolumeFixture.Row(5, f.InactiveServiceCode, "2027-03-06", 4, "CT-4"),
        ];

        using var response = await ProductionVolumeFixture.ConfirmAsync(client, f, rows, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, result.GetProperty("savedCount").GetInt32());
        Assert.Equal(3, result.GetProperty("skippedErrorCount").GetInt32());
        Assert.Equal([3, 4, 5], result.GetProperty("errorRows").EnumerateArray().Select(e => e.GetProperty("rowNumber").GetInt32()));
        Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Confirm_with_no_valid_row_saves_nothing()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.ConfirmAsync(
            client, f, [ProductionVolumeFixture.Row(2, "KHONG-TON-TAI")], Guid.NewGuid());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
        Assert.Null(await ProductionVolumeFixture.PeriodAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Confirm_rejects_an_empty_row_list()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.ConfirmAsync(client, f, [], Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Confirm_is_rejected_when_the_period_has_been_locked_since_the_preview()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, f.ContractId, locked: true);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.ConfirmAsync(client, f, [ProductionVolumeFixture.Row(2, f.ServiceCode)], Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Confirm_is_rejected_when_the_contract_is_no_longer_active()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using (var scope = api.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Qtkd.Api.Contracts.Contract>()
                .Where(c => c.Id == f.ContractId)
                .ExecuteUpdateAsync(c => c.SetProperty(x => x.Status, Qtkd.Api.Contracts.ContractStatus.Expired));
        }

        using var client = ProductionVolumeFixture.Operator(api);
        using var response = await ProductionVolumeFixture.ConfirmAsync(client, f, [ProductionVolumeFixture.Row(2, f.ServiceCode)], Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Confirm_retry_with_the_same_key_does_not_save_twice()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var key = Guid.NewGuid();
        object[] rows = [ProductionVolumeFixture.Row(2, f.ServiceCode), ProductionVolumeFixture.Row(3, f.ServiceCode, "2027-03-11")];

        using var first = await ProductionVolumeFixture.ConfirmAsync(client, f, rows, key);
        using var retry = await ProductionVolumeFixture.ConfirmAsync(client, f, rows, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(2, (await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("savedCount").GetInt32());
        Assert.Equal(2, (await ProductionVolumeFixture.VolumesAsync(api, f.ContractId)).Count);
    }

    [Fact]
    public async Task Confirm_reusing_a_key_for_other_rows_is_a_conflict()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var key = Guid.NewGuid();
        using var first = await ProductionVolumeFixture.ConfirmAsync(client, f, [ProductionVolumeFixture.Row(2, f.ServiceCode)], key);

        using var other = await ProductionVolumeFixture.ConfirmAsync(client, f, [ProductionVolumeFixture.Row(2, f.ServiceCode, quantity: 99)], key);

        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
        Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Confirm_requires_an_idempotency_key()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.ConfirmAsync(client, f, [ProductionVolumeFixture.Row(2, f.ServiceCode)], key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // UC-33 A8 cho import.
    [Fact]
    public async Task Confirm_resets_a_reconciliation_that_was_already_sent()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, f.ContractId, status: ReconciliationStatuses.Agreed);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.ConfirmAsync(client, f, [ProductionVolumeFixture.Row(2, f.ServiceCode)], Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reconciliationReset").GetBoolean());
        var period = await ProductionVolumeFixture.PeriodAsync(api, f.ContractId);
        Assert.Equal(ReconciliationStatuses.PendingReReconciliation, period!.ReconciliationStatus);
        Assert.Equal(1, JsonDocument.Parse(period.ReconciliationLog).RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Confirm_writes_a_single_audit_log_for_the_whole_batch()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        using var response = await ProductionVolumeFixture.ConfirmAsync(
            client, f, [ProductionVolumeFixture.Row(2, f.ServiceCode), ProductionVolumeFixture.Row(3, f.ServiceCode, "2027-03-11")], Guid.NewGuid(), skipped: 1);
        var periodId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("periodId").GetGuid();

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var volumeIds = await db.Set<ProductionVolume>().Where(v => v.PeriodId == periodId).Select(v => v.Id).ToListAsync();
        var logs = await db.Set<SystemAuditLog>().Where(l => l.EntityId == periodId || volumeIds.Contains(l.EntityId)).ToListAsync();

        var log = Assert.Single(logs);
        Assert.Equal("ImportProductionVolumes", log.Action);
        Assert.Contains("lưu 2 dòng", log.Note);
        Assert.Contains("bỏ qua 1 dòng", log.Note);
    }

    [Fact]
    public async Task Staff_without_the_import_permission_cannot_import()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var sales = api.CreateClientAs(Qtkd.Api.Identity.IdentitySeed.Users.MinhAnh.Id);

        using var preview = await ProductionVolumeFixture.PreviewAsync(sales, f, ProductionVolumeFixture.Workbook());
        using var confirm = await ProductionVolumeFixture.ConfirmAsync(sales, f, [ProductionVolumeFixture.Row(2, f.ServiceCode)], Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, confirm.StatusCode);
    }

    [Fact]
    public async Task Template_is_a_readable_workbook_with_the_required_columns()
    {
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await client.GetAsync("/api/v1/production-volumes/import/template");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        var header = workbook.Worksheet(1).Row(1).Cells(1, 5).Select(c => c.GetString()).ToList();
        Assert.Equal(
            [ProductionExcel.ColumnServiceCode, ProductionExcel.ColumnOccurrenceDate, ProductionExcel.ColumnQuantity, ProductionExcel.ColumnDocumentNumber, ProductionExcel.ColumnDocumentDate],
            header);
    }

    [Fact]
    public async Task Preview_and_confirm_reject_a_range_that_overlaps_another_period()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        using var recorded = await ProductionVolumeFixture.RecordAsync(
            client, ProductionVolumeFixture.ManualForm(f, end: "2027-03-30"), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);

        // Hai helper import dùng kỳ 01/03 - 31/03, chồng lên kỳ 01/03 - 30/03 vừa tạo.
        using var preview = await ProductionVolumeFixture.PreviewAsync(
            client, f, ProductionVolumeFixture.Workbook([f.ServiceCode, "2027-03-05", "10", "CT-1", null]));
        using var confirm = await ProductionVolumeFixture.ConfirmAsync(
            client, f, [ProductionVolumeFixture.Row(2, f.ServiceCode)], Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, preview.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
        Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
        Assert.Single(await ProductionVolumeFixture.PeriodsAsync(api, f.ContractId));
    }
}
