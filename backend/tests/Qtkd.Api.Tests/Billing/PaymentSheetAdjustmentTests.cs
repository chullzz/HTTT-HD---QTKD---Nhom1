using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Billing;

/// <summary>TASK-93 (PB-45, UC-43, PAY-05): lập Hồ sơ điều chỉnh / hủy từ Bảng thanh toán đã duyệt hoặc đã ký.</summary>
[Collection(ApiCollection.Name)]
public sealed class PaymentSheetAdjustmentTests(RealContractApiFactory api)
{
    private const string Adjustment = PaymentSheetAdjustmentKinds.Adjustment;
    private const string Cancellation = PaymentSheetAdjustmentKinds.Cancellation;
    private static readonly Guid Accountant = IdentitySeed.Users.ThuHuong.Id;
    private static readonly Guid Director = IdentitySeed.Users.DucHung.Id;

    [Theory]
    [InlineData("Approved", Adjustment)]
    [InlineData("SigningComplete", Cancellation)]
    public async Task Creates_from_approved_or_signed_and_leaves_the_original_unchanged(string status, string kind)
    {
        var original = await SeedAsync(status);
        var before = await SnapshotAsync(original.Id);

        var created = await CreateOkAsync(original.Id, kind, "  Sai số lượng đối soát  ");

        Assert.Equal(("Draft", true, kind, "Sai số lượng đối soát"),
            (created.Status, created.IsAdjustment, created.AdjustmentKind, created.AdjustmentReason));
        Assert.Equal((original.Id, original.Code), (created.OriginalPaymentSheetId, created.OriginalPaymentSheetCode));
        Assert.StartsWith("TT-", created.Code);
        Assert.Equal(before, await SnapshotAsync(original.Id));

        using var client = api.CreateClientAs(Accountant);
        var related = Assert.Single((await client.GetFromJsonAsync<PaymentSheetDetail>($"/api/v1/payment-sheets/{original.Id}"))!.Adjustments);
        Assert.Equal((created.Id, kind, "Draft"), (related.Id, related.AdjustmentKind, related.Status));
        Assert.True(await api.QueryAsync(db => db.Set<SystemAuditLog>().AnyAsync(l =>
            l.EntityId == created.Id && l.Action == "CreatePaymentSheetAdjustment" && l.UserId == Accountant)));
    }

    [Fact]
    public async Task Adjustment_recomputes_quantity_and_keeps_original_prices()
    {
        var original = await SeedAsync("Approved"); // Sản lượng đối soát lại: DV1 = 12, DV2 không còn sản lượng.
        // Bảng giá đổi sau khi lập bảng gốc không được ảnh hưởng.
        await api.QueryAsync(async db =>
        {
            var priceListId = await db.Set<PaymentSheetLine>().Where(l => l.PaymentSheetId == original.Id).Select(l => l.PriceListId).FirstAsync();
            return await db.Set<PriceList>().Where(p => p.Id == priceListId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, "Superseded"));
        });

        using var client = api.CreateClientAs(Accountant);
        using var response = await client.PostAsJsonAsync(
            $"/api/v1/payment-sheets/{original.Id}/adjustments/preview", new PaymentSheetAdjustmentPreviewRequest(Adjustment));
        var preview = (await response.Content.ReadFromJsonAsync<PaymentSheetAdjustmentPreview>())!;
        Assert.Equal((21_700_000m, 12_960_000m), (preview.PreviousGrandTotal, preview.GrandTotal));

        var created = await CreateOkAsync(original.Id, Adjustment);
        Assert.Equal((12_000_000m, 960_000m, 12_960_000m), (created.Subtotal, created.TotalTax, created.GrandTotal));
        Assert.Equal(
            [(12m, 15m, 1_000_000m, 0.08m), (0m, 20m, 250_000m, 0.10m)],
            created.Lines.Select(l => (l.Quantity, l.PreviousQuantity!.Value, l.UnitPrice, l.TaxRate)));
    }

    [Fact]
    public async Task Adjustment_splits_volume_by_the_price_lists_of_the_original()
    {
        var original = await SeedAsync("Approved");
        var serviceId = await AddSecondPriceListLineAsync(original, DateTimeOffset.Parse("2026-11-15T00:00:00Z"));
        await AddVolumeAsync(original.PeriodId, serviceId, 7m, DateTimeOffset.Parse("2026-11-20T00:00:00Z"));

        var created = await CreateOkAsync(original.Id, Adjustment);

        Assert.Equal(
            [(12m, 1_000_000m), (7m, 1_200_000m)],
            created.Lines.Where(l => l.ServiceId == serviceId).Select(l => (l.Quantity, l.UnitPrice)));
    }

    [Fact]
    public async Task Cancellation_has_no_lines_and_zero_total()
    {
        var original = await SeedAsync("Approved");
        // Hủy không tính lại sản lượng nên không cần kỳ đã đối soát lại.
        await SetReconciliationAsync(original.PeriodId, ReconciliationStatuses.PendingReReconciliation);

        var created = await CreateOkAsync(original.Id, Cancellation);

        Assert.Empty(created.Lines);
        Assert.Equal(0m, created.GrandTotal);
    }

    [Theory]
    [InlineData("Draft", HttpStatusCode.BadRequest)]
    [InlineData("CustomerAgreed", HttpStatusCode.BadRequest)]
    [InlineData("RevisionRequested", HttpStatusCode.BadRequest)]
    [InlineData("PendingApproval", HttpStatusCode.Conflict)]
    [InlineData("Rejected", HttpStatusCode.Conflict)]
    [InlineData("Signing", HttpStatusCode.Conflict)]
    [InlineData("Published", HttpStatusCode.Conflict)]
    [InlineData("Expired", HttpStatusCode.Conflict)]
    public async Task Rejects_other_original_statuses(string status, HttpStatusCode expected)
    {
        var original = await SeedAsync(status);
        await AssertRejectedAsync(original.Id, expected, Cancellation);
    }

    [Fact]
    public async Task Rejects_adjusting_an_adjustment_and_unknown_sheet()
    {
        var original = await SeedAsync("Expired");
        var adjustment = await PaymentSheetScenario.SeedSheetAsync(api, "SigningComplete", adjustmentOf: original);
        await AssertRejectedAsync(adjustment.Id, HttpStatusCode.Conflict, Cancellation);
        await AssertRejectedAsync(Guid.NewGuid(), HttpStatusCode.NotFound, Cancellation);
    }

    [Fact]
    public async Task Rejects_invalid_reason_kind_key_and_missing_permission()
    {
        var original = await SeedAsync("Approved");
        foreach (var reason in new[] { null, "   ", new string('a', 1001) })
        {
            using var invalid = await CreateAsync(original.Id, Adjustment, reason);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        await AssertRejectedAsync(original.Id, HttpStatusCode.BadRequest, "Other");
        using var badKey = await CreateAsync(original.Id, Adjustment, key: "abc");
        Assert.Equal(HttpStatusCode.BadRequest, badKey.StatusCode);
        using var forbidden = await CreateAsync(original.Id, Adjustment, userId: IdentitySeed.Users.MinhAnh.Id);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(0, await CountAdjustmentsAsync(original.Id));
    }

    [Fact]
    public async Task Rejects_inactive_contract()
    {
        var original = await SeedAsync("Approved");
        await api.QueryAsync(db => db.Set<Contract>().Where(c => c.Id == original.ContractId)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.Status, ContractStatus.Expired)));
        await AssertRejectedAsync(original.Id, HttpStatusCode.BadRequest, Cancellation);
    }

    [Fact]
    public async Task Rejects_adjustment_without_agreed_volume_change_or_original_price()
    {
        var notAgreed = await SeedAsync("Approved");
        await SetReconciliationAsync(notAgreed.PeriodId, ReconciliationStatuses.PendingReReconciliation);
        await AssertRejectedAsync(notAgreed.Id, HttpStatusCode.BadRequest, Adjustment);

        var unchanged = await SeedAsync("Approved", volume: 15m);
        var services = await api.QueryAsync(db => db.Set<PaymentSheetLine>().Where(l => l.PaymentSheetId == unchanged.Id)
            .ToDictionaryAsync(l => l.Quantity, l => l.ServiceId));
        await AddVolumeAsync(unchanged.PeriodId, services[20m], 20m);
        await AssertRejectedAsync(unchanged.Id, HttpStatusCode.BadRequest, Adjustment);

        var newService = await SeedAsync("Approved");
        await AddVolumeAsync(newService.PeriodId, services[20m], 1m);
        await AssertRejectedAsync(newService.Id, HttpStatusCode.BadRequest, Adjustment);
    }

    [Fact]
    public async Task Replay_returns_the_same_sheet_and_a_different_payload_conflicts()
    {
        var original = await SeedAsync("Approved");
        var key = Guid.NewGuid().ToString();

        using var first = await CreateAsync(original.Id, Cancellation, key: key);
        using var replay = await CreateAsync(original.Id, Cancellation, key: key);
        using var different = await CreateAsync(original.Id, Adjustment, key: key);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Conflict),
            (first.StatusCode, replay.StatusCode, different.StatusCode));
        Assert.Equal((await ReadAsync(first)).Id, (await ReadAsync(replay)).Id);
        Assert.Equal(1, await CountAdjustmentsAsync(original.Id));
    }

    [Fact]
    public async Task Concurrent_creates_leave_one_open_adjustment_and_the_loser_gets_its_id()
    {
        var original = await SeedAsync("SigningComplete");

        var responses = await Task.WhenAll(CreateAsync(original.Id, Adjustment), CreateAsync(original.Id, Cancellation));

        var winner = await ReadAsync(Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created));
        var loser = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        using var body = JsonDocument.Parse(await loser.Content.ReadAsStringAsync());
        Assert.Equal(winner.Id, body.RootElement.GetProperty("existingAdjustmentId").GetGuid());
        Assert.Equal(1, await CountAdjustmentsAsync(original.Id));
    }

    [Fact]
    public async Task Full_approval_and_signing_expires_the_original_without_receivable()
    {
        var original = await SeedAsync("SigningComplete");
        var adjustment = await CreateOkAsync(original.Id, Cancellation, "Hủy vì tính nhầm kỳ");
        var instanceId = await SubmitForApprovalAsync(adjustment.Id);

        using (var director = api.CreateClientAs(Director))
        {
            var detail = (await director.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{instanceId}"))!;
            Assert.Contains(detail.Fields, f => f is { Label: "Lý do hủy", Value: "Hủy vì tính nhầm kỳ" });
            Assert.Contains(original.Code, detail.Comparison!.OriginalTitle);
        }

        await DecideAsync(instanceId, "Approve");
        Assert.Equal("SigningComplete", await StatusAsync(original.Id));

        using var factory = WithProvider();
        using var sent = await SendForSigningAsync(factory, adjustment.Id);
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        await RunHandlerAsync((handler, now) => handler.OnSigningCompletedAsync(adjustment.Id, now, CancellationToken.None));

        Assert.Equal(("SigningComplete", "Expired"), (await StatusAsync(adjustment.Id), await StatusAsync(original.Id)));
        Assert.False(await api.QueryAsync(db => db.Set<Receivable>().AnyAsync(r =>
            r.PaymentSheetId == original.Id || r.PaymentSheetId == adjustment.Id)));
        Assert.True(await api.QueryAsync(db => db.Set<SystemAuditLog>().AnyAsync(l =>
            l.EntityId == original.Id && l.StatusBefore == "SigningComplete" && l.StatusAfter == "Expired")));
    }

    [Fact]
    public async Task Original_cannot_be_sent_for_signing_until_the_adjustment_is_rejected()
    {
        var original = await SeedAsync("Approved");
        var adjustment = await CreateOkAsync(original.Id, Adjustment);
        using var factory = WithProvider();

        using (var client = factory.CreateClientAs(Accountant))
        {
            var preview = (await client.GetFromJsonAsync<PaymentSheetSigningPreviewDto>($"/api/v1/signing/payment-sheets/{original.Id}/preview"))!;
            Assert.False(preview.CanSend);
            Assert.Contains(adjustment.Code, preview.CannotSendReason);
        }

        using var blocked = await SendForSigningAsync(factory, original.Id);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("signing.payment_sheet_has_open_adjustment", await blocked.Content.ReadAsStringAsync());

        await DecideAsync(await SubmitForApprovalAsync(adjustment.Id), "Reject", "Không đồng ý điều chỉnh");
        Assert.Equal("Approved", await StatusAsync(original.Id));
        using var sent = await SendForSigningAsync(factory, original.Id);
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
    }

    [Fact]
    public async Task Failed_signing_keeps_the_adjustment_reason_and_the_original()
    {
        var original = await SeedAsync("Approved");
        var adjustment = await CreateOkAsync(original.Id, Adjustment, "Sai số lượng");
        await SetStatusAsync(adjustment.Id, "Signing");

        await RunHandlerAsync((handler, now) => handler.OnSigningStoppedAsync(adjustment.Id, null, "Khách từ chối ký", now, CancellationToken.None));

        var after = await api.QueryAsync(db => db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == adjustment.Id));
        Assert.Equal(("RevisionRequested", "Sai số lượng", "Khách từ chối ký"), (after.Status, after.AdjustmentReason, after.EditReason));
        Assert.Equal("Approved", await StatusAsync(original.Id));
    }

    /// <summary>Bảng gốc 15 × DV1 + 20 × DV2; kỳ đã đối soát lại chỉ còn <paramref name="volume"/> DV1.</summary>
    private async Task<PaymentSheet> SeedAsync(string status, decimal volume = 12m)
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, status);
        var service1 = await api.QueryAsync(db => db.Set<PaymentSheetLine>()
            .Where(l => l.PaymentSheetId == sheet.Id && l.Quantity == 15m).Select(l => l.ServiceId).SingleAsync());
        await AddVolumeAsync(sheet.PeriodId, service1, volume);
        return sheet;
    }

    private Task<int> AddVolumeAsync(Guid periodId, Guid serviceId, decimal quantity, DateTimeOffset? occurredAt = null) =>
        api.QueryAsync(db =>
        {
            db.Add(new ProductionVolume
            {
                Id = Guid.NewGuid(),
                PeriodId = periodId,
                ServiceId = serviceId,
                OccurrenceDate = occurredAt ?? DateTimeOffset.Parse("2026-11-05T00:00:00Z"),
                Quantity = quantity,
                Unit = "Cont",
                CreatedBy = IdentitySeed.Users.MinhHoang.Id,
            });
            return db.SaveChangesAsync();
        });

    /// <summary>Thêm dòng DV1 theo Bảng giá thứ hai (1.200.000) có hiệu lực giữa kỳ; trả về Id của DV1.</summary>
    private Task<Guid> AddSecondPriceListLineAsync(PaymentSheet sheet, DateTimeOffset effectiveFrom) =>
        api.QueryAsync(async db =>
        {
            var line = await db.Set<PaymentSheetLine>().SingleAsync(l => l.PaymentSheetId == sheet.Id && l.Quantity == 15m);
            var priceList = new PriceList
            {
                Id = Guid.NewGuid(),
                Code = $"BG2-{Guid.NewGuid().ToString("N")[..8]}",
                CustomerId = sheet.CustomerId,
                ContractId = sheet.ContractId,
                DocumentTypeId = DocumentTypeSeed.PriceList.Id,
                VersionNumber = 2,
                EffectiveFrom = effectiveFrom,
                Status = "Active",
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            };
            db.AddRange(priceList, new PaymentSheetLine
            {
                Id = Guid.NewGuid(),
                PaymentSheetId = sheet.Id,
                ServiceId = line.ServiceId,
                PriceListId = priceList.Id,
                Unit = line.Unit,
                Quantity = 5m,
                UnitPrice = 1_200_000m,
                LineTotal = 6_000_000m,
                TaxRate = line.TaxRate,
                TaxAmount = 480_000m,
            });
            await db.SaveChangesAsync();
            return line.ServiceId;
        });

    private Task<int> SetReconciliationAsync(Guid periodId, string status) =>
        api.QueryAsync(db => db.Set<ProductionPeriod>().Where(p => p.Id == periodId)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.ReconciliationStatus, status)));

    private Task<int> SetStatusAsync(Guid sheetId, string status) =>
        api.QueryAsync(db => db.Set<PaymentSheet>().Where(s => s.Id == sheetId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, status)));

    private Task<string> StatusAsync(Guid sheetId) =>
        api.QueryAsync(db => db.Set<PaymentSheet>().Where(s => s.Id == sheetId).Select(s => s.Status).SingleAsync());

    private Task<int> CountAdjustmentsAsync(Guid originalId) =>
        api.QueryAsync(db => db.Set<PaymentSheet>().CountAsync(s => s.OriginalPaymentSheetId == originalId));

    private Task<string> SnapshotAsync(Guid sheetId) =>
        api.QueryAsync(async db => JsonSerializer.Serialize(new
        {
            Sheet = await db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == sheetId),
            Lines = await db.Set<PaymentSheetLine>().AsNoTracking().Where(l => l.PaymentSheetId == sheetId).OrderBy(l => l.Id).ToListAsync(),
        }));

    private async Task<HttpResponseMessage> CreateAsync(
        Guid originalId, string kind, string? reason = "Sai số lượng", string? key = null, Guid? userId = null)
    {
        using var client = api.CreateClientAs(userId ?? Accountant);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/payment-sheets/{originalId}/adjustments")
        {
            Content = JsonContent.Create(new PaymentSheetAdjustmentRequest(kind, reason)),
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await client.SendAsync(request);
    }

    private async Task<PaymentSheetDetail> CreateOkAsync(Guid originalId, string kind, string reason = "Sai số lượng")
    {
        using var response = await CreateAsync(originalId, kind, reason);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    private static async Task<PaymentSheetDetail> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<PaymentSheetDetail>())!;

    /// <summary>Xem trước và lưu phải cùng từ chối, không để lại hồ sơ nào.</summary>
    private async Task AssertRejectedAsync(Guid originalId, HttpStatusCode expected, string kind)
    {
        using var client = api.CreateClientAs(Accountant);
        using var preview = await client.PostAsJsonAsync(
            $"/api/v1/payment-sheets/{originalId}/adjustments/preview", new PaymentSheetAdjustmentPreviewRequest(kind));
        using var create = await CreateAsync(originalId, kind);
        Assert.Equal((expected, expected), (preview.StatusCode, create.StatusCode));
        Assert.Equal(0, await CountAdjustmentsAsync(originalId));
    }

    /// <summary>UC-40 (TASK-90) chưa có nên đặt sẵn kết quả Khách hàng đồng ý.</summary>
    private async Task<Guid> SubmitForApprovalAsync(Guid sheetId)
    {
        await SetStatusAsync(sheetId, "CustomerAgreed");
        using var client = api.CreateClientAs(Accountant);
        using var response = await client.PostAsync($"/api/v1/payment-sheets/{sheetId}/submit", null);
        return (await ReadAsync(response.EnsureSuccessStatusCode())).ApprovalInstanceId!.Value;
    }

    private async Task DecideAsync(Guid instanceId, string decision, string? reason = null)
    {
        using var client = api.CreateClientAs(Director);
        using var response = await client.PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new ApprovalDecisionRequest(decision, reason));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendForSigningAsync(WebApplicationFactory<Program> factory, Guid sheetId)
    {
        var version = await api.QueryAsync(db => db.Set<PaymentSheet>().Where(s => s.Id == sheetId).Select(s => s.Version).SingleAsync());
        using var client = factory.CreateClientAs(Accountant);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/signing/payment-sheets/{sheetId}/send")
        {
            Content = JsonContent.Create(new SendContractForSigningRequest(
                version, Director, "Nguyễn Văn Ký", "nguoi.ky@customer.example.com")),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await client.SendAsync(request);
    }

    private async Task RunHandlerAsync(Func<PaymentSheetSigningDocumentHandler, DateTimeOffset, Task> run)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await run(scope.ServiceProvider.GetRequiredService<PaymentSheetSigningDocumentHandler>(), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private WebApplicationFactory<Program> WithProvider() =>
        api.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider, StubEsignProvider>();
        }));

    private sealed class StubEsignProvider : IEsignProvider
    {
        public bool Enabled => true;

        public Task<string> CreateTransactionAsync(EsignTransactionRequest request, CancellationToken cancellationToken) =>
            Task.FromResult($"STUB-TX-{request.SessionId:N}");

        public Task CancelTransactionAsync(EsignCancelTransactionRequest request, CancellationToken cancellationToken) => Task.CompletedTask;

        public EsignCallback ReadCallback(byte[] body, IHeaderDictionary headers) => throw new NotSupportedException();
    }
}
