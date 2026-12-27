using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Operations;

/// <summary>
/// Kiểm thử tích hợp TASK-84 (PB-36, UC-34): Chỉnh sửa số liệu sản lượng khi kỳ chưa khóa,
/// bắt buộc nhập lý do, lưu lại số cũ/số mới, ghi AuditLog bất biến và reset đối soát nếu cần (A8).
/// </summary>
[Collection(ApiCollection.Name)]
public class AdjustProductionVolumeTests(ApiFactory api)
{
    [Fact]
    public async Task Adjust_rejects_missing_reason_invalid_quantity_and_unchanged_values()
    {
        var fixture = await ProductionVolumeFixture.CreateAsync(api);
        using var ops = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        var created = await SeedVolumeAsync(ops, fixture, quantity: 15m, documentNumber: "CT-84-01");

        // Thiếu lý do điều chỉnh -> 400
        var missingReason = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", BuildAdjustForm(
            quantity: "20",
            documentNumber: "CT-84-01",
            documentDate: "2027-03-10",
            reason: "   "));
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);

        // Số lượng âm -> 400
        var negative = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", BuildAdjustForm(
            quantity: "-1",
            documentNumber: "CT-84-01",
            documentDate: "2027-03-10",
            reason: "Kiểm đếm lại"));
        Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);

        // Không có thay đổi nào so với dữ liệu hiện tại -> 400
        var unchanged = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", BuildAdjustForm(
            quantity: "15",
            documentNumber: "CT-84-01",
            documentDate: null,
            reason: "Không sửa gì"));
        Assert.Equal(HttpStatusCode.BadRequest, unchanged.StatusCode);

        // Sửa về 0 để bỏ dòng nhập nhầm -> 200 OK, giữ số cũ và lý do
        var zeroed = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", BuildAdjustForm(
            quantity: "0",
            documentNumber: "CT-84-01",
            documentDate: null,
            reason: "Hủy dòng nhập nhầm"));
        Assert.Equal(HttpStatusCode.OK, zeroed.StatusCode);
        var zeroResult = (await zeroed.Content.ReadFromJsonAsync<AdjustVolumeResult>())!;
        Assert.Equal(0m, zeroResult.Volume.Quantity);
        Assert.Equal(15m, zeroResult.Volume.PreviousQuantity);
        Assert.Equal("Hủy dòng nhập nhầm", zeroResult.Volume.AdjustmentReason);
    }

    [Fact]
    public async Task Adjust_rejects_when_period_is_locked_or_user_lacks_permission()
    {
        var fixture = await ProductionVolumeFixture.CreateAsync(api);
        using var ops = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var created = await SeedVolumeAsync(ops, fixture, quantity: 12m, documentNumber: "CT-84-LOCK");

        // Người dùng không có quyền Volume.Import -> 403
        var forbidden = await sales.PutAsync($"/api/v1/production-volumes/{created.Id}", BuildAdjustForm(
            quantity: "18",
            documentNumber: "CT-84-LOCK",
            documentDate: null,
            reason: "Sai quyền"));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // Khóa kỳ sản lượng -> 409 Conflict (PeriodLocked)
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var period = await db.Set<ProductionPeriod>().SingleAsync(p => p.Id == created.PeriodId);
            period.IsLocked = true;
            period.LockedBy = IdentitySeed.Users.MinhHoang.Id;
            period.LockedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var lockedRes = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", BuildAdjustForm(
            quantity: "18",
            documentNumber: "CT-84-LOCK",
            documentDate: null,
            reason: "Điều chỉnh sau khi kỳ đã khóa"));
        Assert.Equal(HttpStatusCode.Conflict, lockedRes.StatusCode);
        var problem = await lockedRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PeriodLocked", problem.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Adjust_updates_quantity_stores_previous_quantity_reason_and_writes_audit_log()
    {
        var fixture = await ProductionVolumeFixture.CreateAsync(api);
        using var ops = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        var created = await SeedVolumeAsync(ops, fixture, quantity: 25m, documentNumber: "CT-84-OLD");

        var detailBefore = (await ops.GetFromJsonAsync<ProductionVolumeDetailDto>($"/api/v1/production-volumes/{created.Id}"))!;
        Assert.False(detailBefore.IsLocked);
        Assert.Null(detailBefore.PreviousQuantity);

        var response = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", BuildAdjustForm(
            quantity: "31.5",
            documentNumber: "CT-84-NEW",
            documentDate: "2027-03-11",
            reason: "Cập nhật theo biên bản kiểm đếm cảng"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = (await response.Content.ReadFromJsonAsync<AdjustVolumeResult>())!;
        Assert.False(result.ReconciliationReset);
        Assert.Equal(31.5m, result.Volume.Quantity);
        Assert.Equal(25m, result.Volume.PreviousQuantity);
        Assert.Equal("CT-84-NEW", result.Volume.DocumentNumber);
        Assert.Equal("2027-03-11", result.Volume.DocumentDate);
        Assert.Equal("Cập nhật theo biên bản kiểm đếm cảng", result.Volume.AdjustmentReason);
        Assert.Equal(IdentitySeed.Users.MinhHoang.Id, result.Volume.AdjustedBy);
        Assert.NotNull(result.Volume.AdjustedAt);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var persisted = await db.Set<ProductionVolume>().AsNoTracking().SingleAsync(v => v.Id == created.Id);
        Assert.Equal(31.5m, persisted.Quantity);
        Assert.Equal(25m, persisted.PreviousQuantity);
        Assert.Equal("Cập nhật theo biên bản kiểm đếm cảng", persisted.AdjustmentReason);

        var audit = await db.Set<SystemAuditLog>().AsNoTracking()
            .SingleOrDefaultAsync(l => l.EntityId == created.Id && l.Action == "AdjustProductionVolume");
        Assert.NotNull(audit);
        Assert.Equal("Cập nhật theo biên bản kiểm đếm cảng", audit.Note);
        using var changesDoc = JsonDocument.Parse(audit.ChangesJson!);
        Assert.Equal(25m, changesDoc.RootElement.GetProperty("before").GetProperty("quantity").GetDecimal());
        Assert.Equal(31.5m, changesDoc.RootElement.GetProperty("after").GetProperty("quantity").GetDecimal());
        Assert.Equal(25m, changesDoc.RootElement.GetProperty("after").GetProperty("previousQuantity").GetDecimal());
    }

    [Fact]
    public async Task Adjust_resets_reconciliation_status_when_period_is_agreed_or_pending_customer()
    {
        var fixture = await ProductionVolumeFixture.CreateAsync(api);
        using var ops = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        var created = await SeedVolumeAsync(ops, fixture, quantity: 40m, documentNumber: "CT-84-A8");

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var period = await db.Set<ProductionPeriod>().SingleAsync(p => p.Id == created.PeriodId);
            period.ReconciliationStatus = ReconciliationStatuses.Agreed;
            await db.SaveChangesAsync();
        }

        var response = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", BuildAdjustForm(
            quantity: "42",
            documentNumber: "CT-84-A8",
            documentDate: null,
            reason: "Khách hàng bổ sung 2 container"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = (await response.Content.ReadFromJsonAsync<AdjustVolumeResult>())!;
        Assert.True(result.ReconciliationReset);
        Assert.Equal(ReconciliationStatuses.PendingReReconciliation, result.ReconciliationStatus);

        using var verifyScope = api.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var updatedPeriod = await verifyDb.Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == created.PeriodId);
        Assert.Equal(ReconciliationStatuses.PendingReReconciliation, updatedPeriod.ReconciliationStatus);
        Assert.Contains("AdjustProductionVolume", updatedPeriod.ReconciliationLog);
    }

    [Fact]
    public async Task Adjust_rejects_stale_expected_adjusted_at_with_409_volume_conflict()
    {
        var fixture = await ProductionVolumeFixture.CreateAsync(api);
        using var ops = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        var created = await SeedVolumeAsync(ops, fixture, quantity: 10m, documentNumber: "CT-84-CONFLICT");

        var firstForm = BuildAdjustForm("12", "CT-84-CONFLICT", null, "Sửa lần 1");
        firstForm.Add(new StringContent(created.CreatedAt.ToString("O")), "expectedAdjustedAt");
        Assert.Equal(HttpStatusCode.OK, (await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", firstForm)).StatusCode);

        // Gửi lại với mốc CreatedAt cũ (đã bị AdjustedAt mới thay thế) -> 409 VolumeConflict
        var staleForm = BuildAdjustForm("14", "CT-84-CONFLICT", null, "Sửa lần 2 với bản cũ");
        staleForm.Add(new StringContent(created.CreatedAt.ToString("O")), "expectedAdjustedAt");
        var conflictRes = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", staleForm);
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);

        var problem = await conflictRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VolumeConflict", problem.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Adjust_concurrent_requests_let_only_one_succeed_and_return_409_for_the_other()
    {
        var fixture = await ProductionVolumeFixture.CreateAsync(api);
        using var ops1 = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        using var ops2 = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        var created = await SeedVolumeAsync(ops1, fixture, quantity: 10m, documentNumber: "CT-84-RACE");

        MultipartFormDataContent BuildConcurrentForm(string qty, string reason)
        {
            var form = BuildAdjustForm(qty, "CT-84-RACE", null, reason);
            form.Add(new StringContent(created.CreatedAt.ToString("O")), "expectedAdjustedAt");
            return form;
        }

        using var form1 = BuildConcurrentForm("20", "Sửa đồng thời 1");
        using var form2 = BuildConcurrentForm("30", "Sửa đồng thời 2");

        var responses = await Task.WhenAll(
            ops1.PutAsync($"/api/v1/production-volumes/{created.Id}", form1),
            ops2.PutAsync($"/api/v1/production-volumes/{created.Id}", form2));

        var statuses = responses.Select(r => r.StatusCode).OrderBy(s => s).ToArray();
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], statuses);
        foreach (var r in responses) r.Dispose();
    }

    [Fact]
    public async Task Adjust_uploads_new_attachment_and_rejects_invalid_extension()
    {
        var fixture = await ProductionVolumeFixture.CreateAsync(api);
        using var ops = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        var created = await SeedVolumeAsync(ops, fixture, quantity: 20m, documentNumber: "CT-84-FILE");

        // Tệp sai định dạng .exe -> 400 BadRequest
        var badForm = BuildAdjustForm("22", "CT-84-FILE", null, "Đính kèm sai định dạng");
        badForm.Add(new ByteArrayContent([1, 2, 3]), "files", "virus.exe");
        var badRes = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", badForm);
        Assert.Equal(HttpStatusCode.BadRequest, badRes.StatusCode);

        // Tệp PDF hợp lệ -> 200 OK và lưu attachment mới
        var okForm = BuildAdjustForm("22", "CT-84-FILE", null, "Bổ sung biên bản PDF");
        okForm.Add(new ByteArrayContent("%PDF-1.4\n%test\n"u8.ToArray()), "files", "bien-ban-dieu-chinh.pdf");
        var okRes = await ops.PutAsync($"/api/v1/production-volumes/{created.Id}", okForm);
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);

        var result = (await okRes.Content.ReadFromJsonAsync<AdjustVolumeResult>())!;
        Assert.Contains(result.Volume.Attachments, a => a.FileName == "bien-ban-dieu-chinh.pdf");
    }

    private static async Task<ProductionVolumeItem> SeedVolumeAsync(
        HttpClient ops,
        ProductionFixture fixture,
        decimal quantity,
        string documentNumber)
    {
        var confirm = await ProductionVolumeFixture.ConfirmAsync(
            ops,
            fixture,
            [ProductionVolumeFixture.Row(2, fixture.ServiceCode, "2027-03-10", quantity, documentNumber)],
            Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, confirm.StatusCode);

        var list = (await ops.GetFromJsonAsync<List<ProductionVolumeItem>>(
            $"/api/v1/production-volumes?contractId={fixture.ContractId}&periodStart={ProductionVolumeFixture.PeriodStart}&periodEnd={ProductionVolumeFixture.PeriodEnd}"))!;
        return Assert.Single(list, v => v.DocumentNumber == documentNumber);
    }

    private static MultipartFormDataContent BuildAdjustForm(
        string quantity,
        string documentNumber,
        string? documentDate,
        string reason)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(quantity), "quantity" },
            { new StringContent(documentNumber), "documentNumber" },
            { new StringContent(reason), "adjustmentReason" },
        };
        if (documentDate is not null)
        {
            form.Add(new StringContent(documentDate), "documentDate");
        }
        return form;
    }
}
