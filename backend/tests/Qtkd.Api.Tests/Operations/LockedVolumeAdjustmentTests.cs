using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Billing;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.System;
using Qtkd.Api.Tests.Billing;

namespace Qtkd.Api.Tests.Operations;

/// <summary>Điều chỉnh sản lượng sau khóa kỳ (UC-46, PB-48, TASK-87).</summary>
[Collection(ApiCollection.Name)]
public class LockedVolumeAdjustmentTests(ApiFactory factory)
{
    private const string Reason = "Đối chiếu lại phiếu cân, ghi thừa 3 container";

    private HttpClient Manager() => factory.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);

    [Fact]
    public async Task Only_the_operations_manager_can_read_or_adjust_a_locked_volume()
    {
        var (volume, _) = await SeedLockedVolumeAsync();
        foreach (var user in new[] { IdentitySeed.Users.MinhHoang, IdentitySeed.Users.ThuHuong, IdentitySeed.Users.Admin })
        {
            var client = factory.CreateClientAs(user.Id);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(ContextUrl(volume.Id))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await AdjustAsync(client, volume.Id, 12m)).StatusCode);
        }

        Assert.Equal(15m, (await VolumeAsync(volume.Id)).Quantity);
        Assert.Equal(HttpStatusCode.OK, (await Manager().GetAsync(ContextUrl(volume.Id))).StatusCode);
    }

    [Fact]
    public async Task The_permission_is_seeded_only_for_the_operations_manager_role()
    {
        var roles = await factory.QueryAsync(db => db.Set<Role>().AsNoTracking().ToListAsync());
        Assert.Equal(
            [RoleCodes.TruongPhongKhaiThac],
            roles.Where(r => r.Permissions.Contains(Permissions.VolumeAdjustLocked)).Select(r => r.Code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_missing_reason_is_rejected_and_nothing_changes(string? reason)
    {
        var (volume, period) = await SeedLockedVolumeAsync();
        var response = await AdjustAsync(Manager(), volume.Id, 12m, reason: reason);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("reason", out _));
        await AssertUntouchedAsync(volume, period);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("-1")]
    [InlineData("1.23456")]
    [InlineData("100000000000000")]
    [InlineData("15")]
    public async Task An_invalid_or_unchanged_quantity_is_rejected(string? quantity)
    {
        var (volume, period) = await SeedLockedVolumeAsync();
        var response = await AdjustAsync(
            Manager(), volume.Id, quantity is null ? null : decimal.Parse(quantity, global::System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("newQuantity", out _));
        await AssertUntouchedAsync(volume, period);
    }

    [Fact]
    public async Task Adjusting_keeps_old_and_new_values_and_requires_reconciliation_again()
    {
        var (volume, period) = await SeedLockedVolumeAsync();
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        var response = await AdjustAsync(Manager(), volume.Id, 12.5m, reason: $"  {Reason}  ");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var saved = await VolumeAsync(volume.Id);
        Assert.Equal(12.5m, saved.Quantity);
        Assert.Equal(15m, saved.PreviousQuantity);
        Assert.Equal(Reason, saved.AdjustmentReason);
        Assert.Equal(IdentitySeed.Users.QuangHuy.Id, saved.AdjustedBy);
        Assert.InRange(saved.AdjustedAt!.Value, before, DateTimeOffset.UtcNow.AddSeconds(1));

        var savedPeriod = await PeriodAsync(period.Id);
        Assert.True(savedPeriod.IsLocked);
        Assert.Equal(ReconciliationStatuses.PendingReReconciliation, savedPeriod.ReconciliationStatus);
        var entry = JsonDocument.Parse(savedPeriod.ReconciliationLog!).RootElement.EnumerateArray().Last();
        Assert.Equal("LockedVolumeAdjusted", entry.GetProperty("action").GetString());
        Assert.Equal("Agreed", entry.GetProperty("previousStatus").GetString());
        Assert.Equal(Reason, entry.GetProperty("reason").GetString());

        var log = await factory.QueryAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == volume.Id && l.Action == "AdjustLockedProductionVolume"));
        Assert.Equal(IdentitySeed.Users.QuangHuy.Id, log.UserId);
        Assert.Equal(Reason, log.Note);
        Assert.Equal("Agreed", log.StatusBefore);
        Assert.Equal("PendingReReconciliation", log.StatusAfter);
        var changes = JsonDocument.Parse(log.ChangesJson!).RootElement;
        Assert.Equal(15m, changes.GetProperty("quantity").GetProperty("old").GetDecimal());
        Assert.Equal(12.5m, changes.GetProperty("quantity").GetProperty("new").GetDecimal());

        // Lần sửa thứ hai: số cũ là số ngay trước đó, nhật ký giữ đủ cả hai lần.
        Assert.Equal(HttpStatusCode.OK, (await AdjustAsync(Manager(), volume.Id, 0m, expected: 12.5m)).StatusCode);
        Assert.Equal(12.5m, (await VolumeAsync(volume.Id)).PreviousQuantity);
        Assert.Equal(2, await factory.QueryAsync(db => db.Set<SystemAuditLog>()
            .CountAsync(l => l.EntityId == volume.Id && l.Action == "AdjustLockedProductionVolume")));
    }

    [Fact]
    public async Task Accountants_and_operations_staff_are_notified()
    {
        var (volume, period) = await SeedLockedVolumeAsync();
        Assert.Equal(HttpStatusCode.OK, (await AdjustAsync(Manager(), volume.Id, 12m)).StatusCode);

        var notifications = await factory.QueryAsync(db => db.Set<Notification>().AsNoTracking()
            .Where(n => n.RelatedEntityId == period.Id && n.NotificationType == "LockedProductionVolumeAdjusted").ToListAsync());
        var recipients = notifications.Select(n => n.RecipientUserId).ToList();
        Assert.Contains(IdentitySeed.Users.ThuHuong.Id, recipients);
        Assert.Contains(IdentitySeed.Users.MinhHoang.Id, recipients);
        Assert.DoesNotContain(IdentitySeed.Users.QuangHuy.Id, recipients);
        Assert.DoesNotContain(IdentitySeed.Users.MinhAnh.Id, recipients);
        Assert.Equal(recipients.Count, recipients.Distinct().Count());
        Assert.All(notifications, n => Assert.Contains(Reason, n.Message));
    }

    [Fact]
    public async Task Accounting_and_operations_department_members_are_notified_even_with_another_role()
    {
        User NewUser(Guid departmentId) => new()
        {
            Id = Guid.NewGuid(),
            FullName = "Nhân viên khác vai trò",
            Email = $"locked-volume-{Guid.NewGuid():N}@abc.local",
            DepartmentId = departmentId,
            RoleId = IdentitySeed.Roles.NhanVienPhapChe.Id,
        };
        var accounting = NewUser(IdentitySeed.Departments.KeToan.Id);
        var operations = NewUser(IdentitySeed.Departments.KhaiThac.Id);
        Guid[] userIds = [accounting.Id, operations.Id];
        await factory.QueryAsync(async db =>
        {
            db.AddRange(accounting, operations);
            return await db.SaveChangesAsync();
        });

        try
        {
            var (volume, period) = await SeedLockedVolumeAsync();
            Assert.Equal(HttpStatusCode.OK, (await AdjustAsync(Manager(), volume.Id, 12m)).StatusCode);

            var messages = await factory.QueryAsync(db => db.Set<Notification>().AsNoTracking()
                .Where(n => n.RelatedEntityId == period.Id && userIds.Contains(n.RecipientUserId!.Value))
                .ToDictionaryAsync(n => n.RecipientUserId!.Value, n => n.Message));
            Assert.Contains("lập Bảng thanh toán", messages[accounting.Id]);
            Assert.Contains("gửi lại bảng kê", messages[operations.Id]);
        }
        finally
        {
            await factory.QueryAsync(async db =>
            {
                await db.Set<Notification>().Where(n => userIds.Contains(n.RecipientUserId!.Value)).ExecuteDeleteAsync();
                return await db.Set<User>().Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
            });
        }
    }

    [Theory]
    [InlineData("Draft", AffectedPaymentSheetActions.Recalculate)]
    [InlineData("PendingApproval", AffectedPaymentSheetActions.Recalculate)]
    [InlineData("Approved", AffectedPaymentSheetActions.CreateAdjustment)]
    [InlineData("Signing", AffectedPaymentSheetActions.CancelSigning)]
    [InlineData("SigningComplete", AffectedPaymentSheetActions.CreateAdjustment)]
    [InlineData("Published", AffectedPaymentSheetActions.ContactAccounting)]
    public async Task A_period_used_by_a_payment_sheet_warns_first_and_never_changes_the_sheet(string status, string expectedAction)
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(factory, status);
        var volume = await SeedVolumeAsync(sheet.PeriodId);
        var period = await PeriodAsync(sheet.PeriodId);
        var snapshot = await SheetSnapshotAsync(sheet.Id);

        var context = await JsonAsync(await Manager().GetAsync(ContextUrl(volume.Id)));
        AssertAffected(context.GetProperty("paymentSheets"), sheet, status, expectedAction);

        var warned = await AdjustAsync(Manager(), volume.Id, 12m);
        Assert.Equal(HttpStatusCode.Conflict, warned.StatusCode);
        var problem = await JsonAsync(warned);
        Assert.Equal("PaymentSheetsAffected", problem.GetProperty("reason").GetString());
        AssertAffected(problem.GetProperty("paymentSheets"), sheet, status, expectedAction);
        await AssertUntouchedAsync(volume, period);

        var accepted = await AdjustAsync(Manager(), volume.Id, 12m, acknowledge: true);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        AssertAffected((await JsonAsync(accepted)).GetProperty("paymentSheets"), sheet, status, expectedAction);
        Assert.Equal(12m, (await VolumeAsync(volume.Id)).Quantity);
        Assert.Equal(snapshot, await SheetSnapshotAsync(sheet.Id));

        var message = await factory.QueryAsync(db => db.Set<Notification>().AsNoTracking()
            .Where(n => n.RelatedEntityId == period.Id && n.RecipientUserId == IdentitySeed.Users.ThuHuong.Id)
            .Select(n => n.Message).SingleAsync());
        Assert.Contains(sheet.Code, message);
    }

    [Theory]
    [InlineData("PendingApproval", AffectedPaymentSheetActions.ResolveOpenAdjustment, AffectedPaymentSheetActions.Recalculate)]
    [InlineData("Approved", AffectedPaymentSheetActions.ResolveOpenAdjustment, AffectedPaymentSheetActions.ReviewAdjustmentSheet)]
    [InlineData("SigningComplete", AffectedPaymentSheetActions.CreateAdjustment, AffectedPaymentSheetActions.ReviewAdjustmentSheet)]
    public async Task Guidance_follows_what_accounting_can_do_when_an_adjustment_sheet_exists(
        string adjustmentStatus, string originalAction, string adjustmentAction)
    {
        var original = await PaymentSheetScenario.SeedSheetAsync(factory, "Approved");
        var adjustment = await PaymentSheetScenario.SeedSheetAsync(factory, adjustmentStatus, adjustmentOf: original);
        var volume = await SeedVolumeAsync(original.PeriodId);

        var context = await JsonAsync(await Manager().GetAsync(ContextUrl(volume.Id)));
        var actions = context.GetProperty("paymentSheets").EnumerateArray()
            .ToDictionary(s => s.GetProperty("id").GetGuid(), s => s.GetProperty("requiredAction").GetString());

        Assert.Equal(2, actions.Count);
        Assert.Equal(originalAction, actions[original.Id]);
        Assert.Equal(adjustmentAction, actions[adjustment.Id]);
    }

    [Theory]
    [InlineData("Expired")]
    [InlineData("Rejected")]
    public async Task Closed_payment_sheets_do_not_trigger_the_warning(string status)
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(factory, status);
        var volume = await SeedVolumeAsync(sheet.PeriodId);
        Assert.Equal(HttpStatusCode.OK, (await AdjustAsync(Manager(), volume.Id, 12m)).StatusCode);
    }

    [Fact]
    public async Task An_open_period_must_use_the_normal_adjustment()
    {
        var (volume, period) = await SeedLockedVolumeAsync(locked: false);
        Assert.Equal(HttpStatusCode.Conflict, (await Manager().GetAsync(ContextUrl(volume.Id))).StatusCode);
        var response = await AdjustAsync(Manager(), volume.Id, 12m);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("PeriodNotLocked", (await JsonAsync(response)).GetProperty("reason").GetString());
        await AssertUntouchedAsync(volume, period);
    }

    [Fact]
    public async Task An_unknown_volume_returns_not_found()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Manager().GetAsync(ContextUrl(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AdjustAsync(Manager(), Guid.NewGuid(), 12m)).StatusCode);
    }

    [Fact]
    public async Task Concurrent_adjustments_from_the_same_value_let_only_one_through()
    {
        var (volume, _) = await SeedLockedVolumeAsync();
        var responses = await Task.WhenAll(AdjustAsync(Manager(), volume.Id, 12m), AdjustAsync(Manager(), volume.Id, 11m));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        var rejected = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("VolumeChanged", (await JsonAsync(rejected)).GetProperty("reason").GetString());
        Assert.Equal(15m, (await VolumeAsync(volume.Id)).PreviousQuantity);
    }

    private static string ContextUrl(Guid volumeId) => $"/api/v1/production-volumes/{volumeId}/adjustment-context";

    private static Task<HttpResponseMessage> AdjustAsync(
        HttpClient client, Guid volumeId, decimal? quantity, string? reason = Reason, decimal expected = 15m, bool acknowledge = false) =>
        client.PutAsJsonAsync($"/api/v1/production-volumes/{volumeId}/adjust-locked", new
        {
            newQuantity = quantity,
            reason,
            expectedQuantity = expected,
            acknowledgePaymentSheets = acknowledge,
        });

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static void AssertAffected(JsonElement sheets, PaymentSheet sheet, string status, string action)
    {
        var item = Assert.Single(sheets.EnumerateArray());
        Assert.Equal(sheet.Id, item.GetProperty("id").GetGuid());
        Assert.Equal(sheet.Code, item.GetProperty("code").GetString());
        Assert.Equal(status, item.GetProperty("status").GetString());
        Assert.Equal(action, item.GetProperty("requiredAction").GetString());
    }

    private async Task AssertUntouchedAsync(ProductionVolume volume, ProductionPeriod period)
    {
        var saved = await VolumeAsync(volume.Id);
        Assert.Equal(15m, saved.Quantity);
        Assert.Null(saved.PreviousQuantity);
        Assert.Null(saved.AdjustedAt);
        Assert.Equal(period.ReconciliationStatus, (await PeriodAsync(period.Id)).ReconciliationStatus);
        Assert.False(await factory.QueryAsync(db => db.Set<SystemAuditLog>()
            .AnyAsync(l => l.EntityId == volume.Id && l.Action == "AdjustLockedProductionVolume")));
        Assert.False(await factory.QueryAsync(db => db.Set<Notification>()
            .AnyAsync(n => n.RelatedEntityId == period.Id && n.NotificationType == "LockedProductionVolumeAdjusted")));
    }

    private async Task<(ProductionVolume Volume, ProductionPeriod Period)> SeedLockedVolumeAsync(bool locked = true)
    {
        var fixture = await ProductionVolumeFixture.CreateAsync(factory);
        await ProductionVolumeFixture.SeedPeriodAsync(factory, fixture.ContractId, locked, ReconciliationStatuses.Agreed);
        var period = (await ProductionVolumeFixture.PeriodAsync(factory, fixture.ContractId))!;
        return (await SeedVolumeAsync(period.Id, fixture.ServiceId), period);
    }

    private Task<ProductionVolume> SeedVolumeAsync(Guid periodId, Guid? serviceId = null) => factory.QueryAsync(async db =>
    {
        var period = await db.Set<ProductionPeriod>().SingleAsync(p => p.Id == periodId);
        var volume = new ProductionVolume
        {
            Id = Guid.NewGuid(),
            PeriodId = periodId,
            ServiceId = serviceId ?? await db.Set<PaymentSheetLine>()
                .Where(l => db.Set<PaymentSheet>().Any(s => s.Id == l.PaymentSheetId && s.PeriodId == periodId))
                .Select(l => l.ServiceId).FirstAsync(),
            OccurrenceDate = period.PeriodStart.AddDays(5),
            Quantity = 15m,
            Unit = "Container",
            DocumentNumber = "CT-LOCKED",
            CreatedBy = IdentitySeed.Users.MinhHoang.Id,
        };
        db.Add(volume);
        await db.SaveChangesAsync();
        return volume;
    });

    private Task<ProductionVolume> VolumeAsync(Guid id) =>
        factory.QueryAsync(db => db.Set<ProductionVolume>().AsNoTracking().SingleAsync(v => v.Id == id));

    private Task<ProductionPeriod> PeriodAsync(Guid id) =>
        factory.QueryAsync(db => db.Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == id));

    private Task<string> SheetSnapshotAsync(Guid id) => factory.QueryAsync(async db => JsonSerializer.Serialize(new
    {
        Sheet = await db.Set<PaymentSheet>().AsNoTracking().Where(s => s.Id == id)
            .Select(s => new { s.Status, s.Subtotal, s.TotalTax, s.GrandTotal, s.UpdatedAt }).SingleAsync(),
        Lines = await db.Set<PaymentSheetLine>().AsNoTracking().Where(l => l.PaymentSheetId == id).OrderBy(l => l.Id)
            .Select(l => new { l.Id, l.Quantity, l.UnitPrice, l.LineTotal, l.TaxAmount }).ToListAsync(),
    }));
}
