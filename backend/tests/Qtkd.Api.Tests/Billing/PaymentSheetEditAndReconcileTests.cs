using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Billing;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Billing;

/// <summary>TASK-90 (PB-41, PB-42, UC-39, UC-40, PAY-04, PAY-05): chỉnh sửa, xuất PDF/Excel, đối soát và kiểm tra PAY-04.</summary>
[Collection(ApiCollection.Name)]
public sealed class PaymentSheetEditAndReconcileTests(RealContractApiFactory api)
{
    private static readonly Guid Accountant = IdentitySeed.Users.ThuHuong.Id;
    private static readonly Guid OtherAccountant = IdentitySeed.Users.BaoNgoc.Id;

    [Fact]
    public async Task Edit_requires_reason_updates_totals_saves_previous_values_and_writes_audit_log()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "RevisionRequested");
        var detail = await GetDetailAsync(sheet.Id, Accountant);
        var line1 = detail.Lines[0];
        var line2 = detail.Lines[1];

        using var missingReason = await PutEditAsync(sheet.Id, Accountant, new EditPaymentSheetRequest(
            ExpectedVersion: detail.Version,
            EditReason: "   ",
            Lines:
            [
                new EditPaymentSheetLineInput(line1.Id, line1.Quantity + 1m, line1.UnitPrice),
                new EditPaymentSheetLineInput(line2.Id, line2.Quantity, line2.UnitPrice),
            ]));
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);

        using var duplicateLine = await PutEditAsync(sheet.Id, Accountant, new EditPaymentSheetRequest(
            ExpectedVersion: detail.Version,
            EditReason: "Thử gửi trùng LineId",
            Lines:
            [
                new EditPaymentSheetLineInput(line1.Id, line1.Quantity + 1m, line1.UnitPrice),
                new EditPaymentSheetLineInput(line1.Id, line1.Quantity + 2m, line1.UnitPrice),
            ]));
        Assert.Equal(HttpStatusCode.BadRequest, duplicateLine.StatusCode);

        var newQty1 = 20m;
        var newPrice1 = 1_200_000m;
        using var ok = await PutEditAsync(sheet.Id, Accountant, new EditPaymentSheetRequest(
            ExpectedVersion: detail.Version,
            EditReason: "Cập nhật theo biên bản đối chiếu sản lượng",
            Lines:
            [
                new EditPaymentSheetLineInput(line1.Id, newQty1, newPrice1),
                new EditPaymentSheetLineInput(line2.Id, line2.Quantity, line2.UnitPrice),
            ]));

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var updated = (await ok.Content.ReadFromJsonAsync<PaymentSheetDetail>())!;
        Assert.Equal("Draft", updated.Status);
        Assert.Equal(detail.Version + 1, updated.Version);
        Assert.Equal("Cập nhật theo biên bản đối chiếu sản lượng", updated.EditReason);

        var updatedLine1 = updated.Lines.Single(l => l.Id == line1.Id);
        Assert.Equal(newQty1, updatedLine1.Quantity);
        Assert.Equal(newPrice1, updatedLine1.UnitPrice);
        Assert.Equal(line1.Quantity, updatedLine1.PreviousQuantity);
        Assert.Equal(line1.UnitPrice, updatedLine1.PreviousUnitPrice);

        var expectedLine1Total = 24_000_000m;
        var expectedLine1Tax = Math.Round(expectedLine1Total * line1.TaxRate, 2, MidpointRounding.AwayFromZero);
        Assert.Equal(expectedLine1Total, updatedLine1.LineTotal);
        Assert.Equal(expectedLine1Tax, updatedLine1.TaxAmount);
        Assert.Equal(expectedLine1Total + line2.LineTotal, updated.Subtotal);
        Assert.Equal(expectedLine1Tax + line2.TaxAmount, updated.TotalTax);
        Assert.Equal(updated.Subtotal + updated.TotalTax, updated.GrandTotal);

        Assert.True(await api.QueryAsync(db => db.Set<SystemAuditLog>().AnyAsync(l =>
            l.EntityId == sheet.Id
            && l.Action == "EditPaymentSheet"
            && l.StatusBefore == "RevisionRequested"
            && l.StatusAfter == "Draft"
            && l.Note == "Cập nhật theo biên bản đối chiếu sản lượng")));
    }

    [Theory]
    [InlineData("PendingApproval")]
    [InlineData("Approved")]
    [InlineData("Signing")]
    [InlineData("SigningComplete")]
    [InlineData("Published")]
    [InlineData("Rejected")]
    [InlineData("Expired")]
    public async Task Edit_rejects_locked_statuses_with_409(string status)
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, status);
        var detail = await GetDetailAsync(sheet.Id, Accountant);
        var line1 = detail.Lines[0];
        var line2 = detail.Lines[1];

        using var response = await PutEditAsync(sheet.Id, Accountant, new EditPaymentSheetRequest(
            ExpectedVersion: detail.Version,
            EditReason: "Thử sửa bảng đã khóa",
            Lines:
            [
                new EditPaymentSheetLineInput(line1.Id, line1.Quantity + 1m, line1.UnitPrice),
                new EditPaymentSheetLineInput(line2.Id, line2.Quantity, line2.UnitPrice),
            ]));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Edit_rejects_adjustment_sheet_and_other_user()
    {
        var original = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");
        var adjustment = await PaymentSheetScenario.SeedSheetAsync(api, "Draft", adjustmentOf: original);
        var detail = await GetDetailAsync(adjustment.Id, Accountant);
        var line1 = detail.Lines[0];
        var line2 = detail.Lines[1];

        using var adjustmentResponse = await PutEditAsync(adjustment.Id, Accountant, new EditPaymentSheetRequest(
            ExpectedVersion: detail.Version,
            EditReason: "Thử sửa tay bảng điều chỉnh",
            Lines:
            [
                new EditPaymentSheetLineInput(line1.Id, line1.Quantity + 1m, line1.UnitPrice),
                new EditPaymentSheetLineInput(line2.Id, line2.Quantity, line2.UnitPrice),
            ]));
        Assert.Equal(HttpStatusCode.Conflict, adjustmentResponse.StatusCode);

        var draft = await PaymentSheetScenario.SeedSheetAsync(api, "Draft");
        var draftDetail = await GetDetailAsync(draft.Id, Accountant);
        using var forbiddenResponse = await PutEditAsync(draft.Id, OtherAccountant, new EditPaymentSheetRequest(
            ExpectedVersion: draftDetail.Version,
            EditReason: "Người khác sửa",
            Lines: draftDetail.Lines.Select(l => new EditPaymentSheetLineInput(l.Id, l.Quantity + 1m, l.UnitPrice)).ToList()));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);
    }

    [Fact]
    public async Task Export_returns_valid_pdf_and_excel_files()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Draft");
        var detail = await GetDetailAsync(sheet.Id, Accountant);

        using var pdfRes = await ExportAsync(sheet.Id, "pdf", Accountant);
        Assert.Equal(HttpStatusCode.OK, pdfRes.StatusCode);
        Assert.Equal("application/pdf", pdfRes.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdfRes.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdfBytes[..5]));

        using var xlsxRes = await ExportAsync(sheet.Id, "xlsx", Accountant);
        Assert.Equal(HttpStatusCode.OK, xlsxRes.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsxRes.Content.Headers.ContentType?.MediaType);
        var xlsxBytes = await xlsxRes.Content.ReadAsByteArrayAsync();
        using var wb = new XLWorkbook(new MemoryStream(xlsxBytes));
        var ws = wb.Worksheet(1);
        Assert.Equal(detail.Code, ws.Cell(3, 1).GetString());
        Assert.Contains(detail.Lines[0].ServiceCode, ws.CellsUsed().Select(c => c.GetString()));
    }

    [Fact]
    public async Task Send_reconciliation_and_manual_reconcile_agreed_or_disputed_updates_status()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Draft");

        using var sendRes = await SendReconciliationAsync(sheet.Id, Accountant, new SendReconciliationRequest("pdf", "Gửi đối soát T11", sheet.Version));
        Assert.Equal(HttpStatusCode.OK, sendRes.StatusCode);
        var waiting = (await sendRes.Content.ReadFromJsonAsync<PaymentSheetDetail>())!;
        Assert.Equal("WaitingCustomer", waiting.Status);
        Assert.Equal(ReconciliationStatuses.PendingCustomerReconciliation, waiting.ReconciliationStatus);
        Assert.NotEmpty(waiting.Attachments ?? []);

        using var disputedMissingNote = await ReconcileManualAsync(sheet.Id, Accountant, "Disputed", "", waiting.Version);
        Assert.Equal(HttpStatusCode.BadRequest, disputedMissingNote.StatusCode);

        using var disputedRes = await ReconcileManualAsync(sheet.Id, Accountant, "Disputed", "Sai đơn giá container", waiting.Version);
        Assert.Equal(HttpStatusCode.OK, disputedRes.StatusCode);
        var disputed = (await disputedRes.Content.ReadFromJsonAsync<PaymentSheetDetail>())!;
        Assert.Equal("CustomerDisputed", disputed.Status);
        Assert.Equal(ReconciliationStatuses.Disputed, disputed.ReconciliationStatus);

        using var resendRes = await SendReconciliationAsync(sheet.Id, Accountant, new SendReconciliationRequest("xlsx", "Gửi lại sau sửa", disputed.Version));
        Assert.Equal(HttpStatusCode.OK, resendRes.StatusCode);
        var waiting2 = (await resendRes.Content.ReadFromJsonAsync<PaymentSheetDetail>())!;

        using var agreedRes = await ReconcileManualAsync(sheet.Id, Accountant, "Agreed", "Khách hàng xác nhận qua email", waiting2.Version);
        Assert.Equal(HttpStatusCode.OK, agreedRes.StatusCode);
        var agreed = (await agreedRes.Content.ReadFromJsonAsync<PaymentSheetDetail>())!;
        Assert.Equal("CustomerAgreed", agreed.Status);
        Assert.Equal(ReconciliationStatuses.Agreed, agreed.ReconciliationStatus);
    }

    [Fact]
    public async Task Submit_blocks_empty_lines_negative_total_or_missing_required_service_and_allows_cancellation_sheet()
    {
        // 1. Tổng tiền âm (kiểm tra trực tiếp validator PAY-04 vì DB có check constraint chk_payment_sheets_totals)
        var negativeSheet = new PaymentSheet
        {
            Id = Guid.NewGuid(),
            Code = "TT-NEG-0001",
            Subtotal = -100m,
            TotalTax = 0m,
            GrandTotal = -100m,
        };
        var negPay04 = await api.QueryAsync(db => PaymentSheetValidation.ValidatePay04Async(
            db,
            negativeSheet,
            [new PaymentSheetLine { Id = Guid.NewGuid(), PaymentSheetId = negativeSheet.Id, Unit = "Cont", Quantity = 1m, UnitPrice = -100m, LineTotal = -100m }],
            CancellationToken.None));
        Assert.False(negPay04.IsValid);

        // 2. Bảng thường nhưng không có dòng dịch vụ nào -> Submit bị chặn 400
        var emptyLinesSheet = await PaymentSheetScenario.SeedSheetAsync(api, "CustomerAgreed");
        await api.QueryAsync(db => db.Set<PaymentSheetLine>().Where(l => l.PaymentSheetId == emptyLinesSheet.Id).ExecuteDeleteAsync());
        using var emptyRes = await SubmitAsync(emptyLinesSheet.Id, Accountant);
        Assert.Equal(HttpStatusCode.BadRequest, emptyRes.StatusCode);

        // 3. Thiếu dịch vụ phát sinh sản lượng bắt buộc của kỳ -> 400
        var missingServiceSheet = await PaymentSheetScenario.SeedSheetAsync(api, "CustomerAgreed");
        await api.QueryAsync(async db =>
        {
            var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Chuyen-test" };
            var tax = new TaxRate { Id = Guid.NewGuid(), Name = "VAT-test", Rate = 0.08m };
            var extraService = new Service
            {
                Id = Guid.NewGuid(),
                Code = $"EXTRA-{Guid.NewGuid():N}"[..14],
                Name = "Dịch vụ bắt buộc chưa có trên bảng",
                ServiceGroupId = CatalogSeed.Groups[0].Id,
                UnitOfMeasureId = unit.Id,
                TaxRateId = tax.Id,
            };
            db.AddRange(unit, tax, extraService);
            db.Add(new ProductionVolume
            {
                Id = Guid.NewGuid(),
                PeriodId = missingServiceSheet.PeriodId,
                ServiceId = extraService.Id,
                OccurrenceDate = DateTimeOffset.Parse("2026-11-10T00:00:00Z"),
                Quantity = 5m,
                Unit = unit.Name,
                DocumentNumber = "CT-MISSING-01",
                CreatedBy = Accountant,
            });
            await db.SaveChangesAsync();
            return 0;
        });
        using var missingRes = await SubmitAsync(missingServiceSheet.Id, Accountant);
        Assert.Equal(HttpStatusCode.BadRequest, missingRes.StatusCode);

        // 3. Bảng hủy (IsAdjustment = true, AdjustmentKind = Cancellation, 0 dòng, GrandTotal = 0) -> được phép Submit
        var original = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");
        var cancelSheet = await PaymentSheetScenario.SeedSheetAsync(api, "CustomerAgreed", adjustmentOf: original);
        await api.QueryAsync(async db =>
        {
            await db.Set<PaymentSheetLine>().Where(l => l.PaymentSheetId == cancelSheet.Id).ExecuteDeleteAsync();
            await db.Set<PaymentSheet>().Where(s => s.Id == cancelSheet.Id)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.AdjustmentKind, PaymentSheetAdjustmentKinds.Cancellation)
                    .SetProperty(s => s.Subtotal, 0m)
                    .SetProperty(s => s.TotalTax, 0m)
                    .SetProperty(s => s.GrandTotal, 0m));
            return 0;
        });
        using var cancelRes = await SubmitAsync(cancelSheet.Id, Accountant);
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);
        var submittedCancel = (await cancelRes.Content.ReadFromJsonAsync<PaymentSheetDetail>())!;
        Assert.Equal("PendingApproval", submittedCancel.Status);
    }

    private Task<PaymentSheetDetail> GetDetailAsync(Guid id, Guid userId)
    {
        var client = api.CreateClientAs(userId);
        return client.GetFromJsonAsync<PaymentSheetDetail>($"/api/v1/payment-sheets/{id}")!;
    }

    private Task<HttpResponseMessage> PutEditAsync(Guid id, Guid userId, EditPaymentSheetRequest request) =>
        api.CreateClientAs(userId).PutAsJsonAsync($"/api/v1/payment-sheets/{id}", request);

    private Task<HttpResponseMessage> ExportAsync(Guid id, string format, Guid userId) =>
        api.CreateClientAs(userId).GetAsync($"/api/v1/payment-sheets/{id}/export?format={format}");

    private Task<HttpResponseMessage> SendReconciliationAsync(Guid id, Guid userId, SendReconciliationRequest request) =>
        api.CreateClientAs(userId).PostAsJsonAsync($"/api/v1/payment-sheets/{id}/send-reconciliation", request);

    private Task<HttpResponseMessage> ReconcileManualAsync(Guid id, Guid userId, string outcome, string note, int expectedVersion)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(outcome), "outcome" },
            { new StringContent(note), "note" },
            { new StringContent(expectedVersion.ToString()), "expectedVersion" },
        };
        return api.CreateClientAs(userId).PostAsync($"/api/v1/payment-sheets/{id}/reconcile-manual", form);
    }

    private Task<HttpResponseMessage> SubmitAsync(Guid id, Guid userId) =>
        api.CreateClientAs(userId).PostAsync($"/api/v1/payment-sheets/{id}/submit", content: null);
}
