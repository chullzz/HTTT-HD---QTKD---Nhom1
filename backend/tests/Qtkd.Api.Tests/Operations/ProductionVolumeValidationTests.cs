using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Operations;

/// <summary>
/// Kiểm thử tích hợp trên PostgreSQL thật cho thuật toán &amp; API Kiểm tra tính hợp lệ số liệu sản lượng
/// (TASK-85, PB-37, UC-35, ADR 0013, ADR 0014, ADR 0018).
/// Mỗi ô nghiệm thu backend có ít nhất một bài test tự động riêng.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ProductionVolumeValidationTests(ApiFactory api)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static long _taxSeq = (DateTimeOffset.UtcNow.Ticks + 730_000) % 1_000_000_000;

    private sealed record ValidationTestEnv(
        Customer Customer,
        Contract Contract,
        Service Service1,
        Service Service2,
        Service Service3,
        Service Service4,
        Guid ActivePriceListId);

    // ---------------------------------------------------------------- Ô nghiệm thu 1: Trùng số chứng từ trong cùng hợp đồng / kỳ

    [Fact]
    public async Task Detects_duplicate_document_numbers_within_same_period_and_across_periods_of_same_contract_only()
    {
        var env = await CreateEnvironmentAsync(
            contractStart: new DateOnly(2027, 1, 1),
            contractEnd: new DateOnly(2027, 12, 31),
            pricedServices: [0, 1, 2]);
        var otherContractEnv = await CreateEnvironmentAsync(
            contractStart: new DateOnly(2027, 1, 1),
            contractEnd: new DateOnly(2027, 12, 31),
            pricedServices: [0]);

        // Kỳ khác thuộc Hợp đồng KHÁC có chứng từ "BL-OTHER-999" -> không được tính là trùng với Hợp đồng đang xét.
        var otherContractPeriod = await AddPeriodAsync(
            otherContractEnv.Contract.Id,
            "Kỳ 03/2027 HĐ khác",
            new DateOnly(2027, 3, 1),
            new DateOnly(2027, 3, 31));
        await AddVolumeAsync(otherContractPeriod.Id, otherContractEnv.Service1, new DateOnly(2027, 3, 10), 20m, "BL-OTHER-999");

        // Kỳ trước (02/2027) của CÙNG Hợp đồng có chứng từ "BL-CROSS-001".
        var febPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 02/2027",
            new DateOnly(2027, 2, 1),
            new DateOnly(2027, 2, 28));
        await AddVolumeAsync(febPeriod.Id, env.Service1, new DateOnly(2027, 2, 12), 50m, "BL-CROSS-001");
        await AddVolumeAsync(febPeriod.Id, env.Service2, new DateOnly(2027, 2, 15), 40m, "BL-FEB-OK");
        await AddVolumeAsync(febPeriod.Id, env.Service3, new DateOnly(2027, 2, 18), 30m, "BL-FEB-S3");

        // Kỳ hiện tại (03/2027):
        // - v1 & v2 trùng số chứng từ trong cùng kỳ ("CT-DUP-100" và " ct-dup-100 ")
        // - v3 trùng số chứng từ với kỳ 02/2027 ("BL-CROSS-001")
        // - v4 trùng số chứng từ với Hợp đồng khác ("BL-OTHER-999") -> hợp lệ, KHÔNG cảnh báo!
        var marPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 03/2027",
            new DateOnly(2027, 3, 1),
            new DateOnly(2027, 3, 31));
        var v1 = await AddVolumeAsync(marPeriod.Id, env.Service1, new DateOnly(2027, 3, 5), 25m, "CT-DUP-100");
        var v2 = await AddVolumeAsync(marPeriod.Id, env.Service1, new DateOnly(2027, 3, 8), 25m, " ct-dup-100 ");
        var v3 = await AddVolumeAsync(marPeriod.Id, env.Service2, new DateOnly(2027, 3, 12), 40m, "BL-CROSS-001");
        var v4 = await AddVolumeAsync(marPeriod.Id, env.Service3, new DateOnly(2027, 3, 20), 30m, "BL-OTHER-999");

        using var opsClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        using var response = await opsClient.PostAsync($"/api/v1/production-periods/{marPeriod.Id}/validate", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(result);
        Assert.Equal(3, result!.TotalWarnings);
        Assert.All(result.Warnings, w => Assert.Equal(ProductionWarningTypes.DuplicateDocumentNumber, w.WarningType));

        var w1 = Assert.Single(result.Warnings, w => w.VolumeId == v1.Id);
        var w2 = Assert.Single(result.Warnings, w => w.VolumeId == v2.Id);
        Assert.Contains(v1.Id, w1.RelatedVolumeIds);
        Assert.Contains(v2.Id, w1.RelatedVolumeIds);
        Assert.Contains("Kỳ 03/2027", w1.Detail);
        Assert.NotNull(w2);

        var w3 = Assert.Single(result.Warnings, w => w.VolumeId == v3.Id);
        Assert.Contains("Kỳ 02/2027", w3.Detail);

        // v4 chỉ trùng chứng từ với Hợp đồng khác -> không bị cảnh báo nhầm.
        Assert.DoesNotContain(result.Warnings, w => w.VolumeId == v4.Id);
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 2: Ngày phát sinh ngoài thời hạn HĐ (tính cả Phụ lục Hiệu lực theo ADR 0014)

    [Fact]
    public async Task Detects_occurrence_date_outside_contract_term_and_applies_active_addenda_per_adr_0014()
    {
        // Hợp đồng gốc hiệu lực 01/01/2027 - 30/06/2027.
        var env = await CreateEnvironmentAsync(
            contractStart: new DateOnly(2027, 1, 1),
            contractEnd: new DateOnly(2027, 6, 30),
            pricedServices: [0],
            priceListEnd: new DateOnly(2027, 12, 31));

        // Phụ lục gia hạn thời hạn đến 31/12/2027 nhưng mới ở trạng thái Approved (chưa chuyển Active).
        var addendum = await AddAddendumAsync(
            env.Contract,
            codeSuffix: "PL01",
            status: ContractStatus.Approved,
            effectiveDate: new DateOnly(2027, 7, 1),
            newExpiryDate: new DateOnly(2027, 12, 31),
            changeTypesJson: "[\"Term\"]");

        var julPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 07/2027",
            new DateOnly(2027, 7, 1),
            new DateOnly(2027, 7, 31));
        var volInJul = await AddVolumeAsync(julPeriod.Id, env.Service1, new DateOnly(2027, 7, 15), 20m, "CT-JUL-01");
        var volBeyondAddendum = await AddVolumeAsync(julPeriod.Id, env.Service1, new DateOnly(2028, 1, 5), 10m, "CT-2028-01");

        using var opsClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        // 1. Khi Phụ lục chưa chuyển Active: cả dòng 15/07/2027 và 05/01/2028 đều ngoài hạn HĐ gốc (30/06/2027).
        var beforeActive = await (await opsClient.PostAsync($"/api/v1/production-periods/{julPeriod.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(beforeActive);
        Assert.Equal("2027-06-30", beforeActive!.EffectiveContractEnd);
        Assert.Empty(beforeActive.ActiveAddendumCodes);
        Assert.Contains(beforeActive.Warnings, w => w.VolumeId == volInJul.Id && w.WarningType == ProductionWarningTypes.OutOfContractTerm);
        Assert.Contains(beforeActive.Warnings, w => w.VolumeId == volBeyondAddendum.Id && w.WarningType == ProductionWarningTypes.OutOfContractTerm);

        // 2. Khi Phụ lục chuyển sang Active (ADR 0014): hạn Hợp đồng mở rộng tới 31/12/2027.
        await SetContractStatusAsync(addendum.Id, ContractStatus.Active);

        var afterActive = await (await opsClient.PostAsync($"/api/v1/production-periods/{julPeriod.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(afterActive);
        Assert.Equal("2027-12-31", afterActive!.EffectiveContractEnd);
        Assert.Contains(addendum.Code, afterActive.ActiveAddendumCodes);

        // Dòng 15/07/2027 nay hợp lệ, không còn cảnh báo ngoài hạn; dòng 05/01/2028 vẫn bị cảnh báo ngoài hạn.
        Assert.DoesNotContain(afterActive.Warnings, w => w.VolumeId == volInJul.Id && w.WarningType == ProductionWarningTypes.OutOfContractTerm);
        var stillOutside = Assert.Single(afterActive.Warnings, w => w.VolumeId == volBeyondAddendum.Id && w.WarningType == ProductionWarningTypes.OutOfContractTerm);
        Assert.Contains(addendum.Code, stillOutside.Detail);

        // 3. Đồng thời API ghi nhận sản lượng (UC-33) cho phép nhập kỳ 08/2027 trong vùng gia hạn của Phụ lục Hiệu lực (không chặn nhầm).
        using var recordForm = new MultipartFormDataContent
        {
            { new StringContent(env.Contract.Id.ToString()), "ContractId" },
            { new StringContent("2027-08-01"), "PeriodStart" },
            { new StringContent("2027-08-31"), "PeriodEnd" },
            { new StringContent(env.Service1.Id.ToString()), "ServiceId" },
            { new StringContent("2027-08-10"), "OccurrenceDate" },
            { new StringContent("15"), "Quantity" },
            { new StringContent("CT-AUG-01"), "DocumentNumber" },
        };
        using var recordReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/production-volumes") { Content = recordForm };
        recordReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var recordRes = await opsClient.SendAsync(recordReq);
        Assert.Equal(HttpStatusCode.Created, recordRes.StatusCode);
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 3: Dịch vụ không thuộc phạm vi Hợp đồng / Bảng giá áp dụng

    [Fact]
    public async Task Detects_services_outside_contract_or_applicable_price_lists_and_honors_active_addendum_price_lists()
    {
        // Hợp đồng chỉ có Service1 trong Bảng giá Active (01/01/2027 - 30/06/2027).
        var env = await CreateEnvironmentAsync(
            contractStart: new DateOnly(2027, 1, 1),
            contractEnd: new DateOnly(2027, 12, 31),
            pricedServices: [0],
            priceListEnd: new DateOnly(2027, 6, 30));

        // Phụ lục PL01 bổ sung Service2, kèm Bảng giá mới từ 01/03/2027, nhưng PL01 mới ở PendingApproval.
        var addendum = await AddAddendumAsync(
            env.Contract,
            codeSuffix: "PL01",
            status: ContractStatus.PendingApproval,
            effectiveDate: new DateOnly(2027, 3, 1),
            newExpiryDate: null,
            changeTypesJson: "[\"AddService\"]");
        await AddPriceListAsync(
            env.Customer.Id,
            env.Contract.Id,
            addendum.Id,
            status: "Active",
            from: new DateOnly(2027, 3, 1),
            to: new DateOnly(2027, 12, 31),
            services: [env.Service2]);

        // Kỳ 03/2027:
        // - vValid: Service1 (có trong Bảng giá Active phủ tháng 3) -> hợp lệ
        // - vPendingAddendumSvc: Service2 (Bảng giá gắn Phụ lục chưa Active) -> cảnh báo ServiceOutOfScope
        // - vUnpricedSvc: Service3 (không thuộc bất kỳ Bảng giá nào của Hợp đồng) -> cảnh báo ServiceOutOfScope
        var marPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 03/2027",
            new DateOnly(2027, 3, 1),
            new DateOnly(2027, 3, 31));
        var vValid = await AddVolumeAsync(marPeriod.Id, env.Service1, new DateOnly(2027, 3, 10), 25m, "CT-S1-OK");
        var vPendingAddendumSvc = await AddVolumeAsync(marPeriod.Id, env.Service2, new DateOnly(2027, 3, 12), 18m, "CT-S2-ADD");
        var vUnpricedSvc = await AddVolumeAsync(marPeriod.Id, env.Service3, new DateOnly(2027, 3, 15), 12m, "CT-S3-OUT");

        using var opsClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        var firstRun = await (await opsClient.PostAsync($"/api/v1/production-periods/{marPeriod.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(firstRun);
        Assert.DoesNotContain(firstRun!.Warnings, w => w.VolumeId == vValid.Id);
        Assert.Contains(firstRun.Warnings, w => w.VolumeId == vPendingAddendumSvc.Id && w.WarningType == ProductionWarningTypes.ServiceOutOfScope);
        Assert.Contains(firstRun.Warnings, w => w.VolumeId == vUnpricedSvc.Id && w.WarningType == ProductionWarningTypes.ServiceOutOfScope);

        // Khi Phụ lục PL01 chuyển sang Active -> Service2 trở thành thuộc phạm vi Hợp đồng / Bảng giá hiệu lực.
        await SetContractStatusAsync(addendum.Id, ContractStatus.Active);

        var secondRun = await (await opsClient.PostAsync($"/api/v1/production-periods/{marPeriod.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(secondRun);
        Assert.DoesNotContain(secondRun!.Warnings, w => w.VolumeId == vValid.Id);
        Assert.DoesNotContain(secondRun.Warnings, w => w.VolumeId == vPendingAddendumSvc.Id);
        var remaining = Assert.Single(secondRun.Warnings);
        Assert.Equal(vUnpricedSvc.Id, remaining.VolumeId);
        Assert.Equal(ProductionWarningTypes.ServiceOutOfScope, remaining.WarningType);

        // Kỳ 08/2027: Service1 chỉ có Bảng giá đến 30/06/2027 -> phát sinh ngày 10/08/2027 bị cảnh báo thiếu Bảng giá bao phủ ngày phát sinh.
        var augPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 08/2027",
            new DateOnly(2027, 8, 1),
            new DateOnly(2027, 8, 31));
        var vExpiredPrice = await AddVolumeAsync(augPeriod.Id, env.Service1, new DateOnly(2027, 8, 10), 25m, "CT-AUG-S1");

        var augRun = await (await opsClient.PostAsync($"/api/v1/production-periods/{augPeriod.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(augRun);
        var expiredWarning = Assert.Single(augRun!.Warnings, w => w.VolumeId == vExpiredPrice.Id);
        Assert.Equal(ProductionWarningTypes.ServiceOutOfScope, expiredWarning.WarningType);
        Assert.Contains("10/08/2027", expiredWarning.Detail);
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 4: Khối lượng dị thường so với ngưỡng % kỳ trước

    [Fact]
    public async Task Detects_abnormal_quantity_spikes_and_drops_without_false_positives_on_first_period_or_new_service()
    {
        var env = await CreateEnvironmentAsync(
            contractStart: new DateOnly(2027, 1, 1),
            contractEnd: new DateOnly(2027, 12, 31),
            pricedServices: [0, 1, 2, 3]);

        // Kỳ đầu tiên (02/2027): không có kỳ trước -> không phát sinh cảnh báo dị thường.
        var febPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 02/2027",
            new DateOnly(2027, 2, 1),
            new DateOnly(2027, 2, 28));
        await AddVolumeAsync(febPeriod.Id, env.Service1, new DateOnly(2027, 2, 5), 100m, "CT-F1");
        await AddVolumeAsync(febPeriod.Id, env.Service2, new DateOnly(2027, 2, 10), 100m, "CT-F2");
        await AddVolumeAsync(febPeriod.Id, env.Service3, new DateOnly(2027, 2, 15), 100m, "CT-F3");

        using var opsClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        var firstPeriodResult = await (await opsClient.PostAsync($"/api/v1/production-periods/{febPeriod.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(firstPeriodResult);
        Assert.Empty(firstPeriodResult!.Warnings);
        Assert.Null(firstPeriodResult.PreviousPeriodId);

        // Kỳ tiếp theo (03/2027), ngưỡng mặc định = 50%:
        // - Service1: 130 (+30% <= 50%) -> bình thường
        // - Service2: 60 + 115 = 175 (+75% > 50%) -> cảnh báo tăng dị thường
        // - Service3: 35 (-65%, |-65%| > 50%) -> cảnh báo giảm dị thường
        // - Service4: mới phát sinh 80 (kỳ trước = 0) -> bình thường, không chia cho 0
        var marPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 03/2027",
            new DateOnly(2027, 3, 1),
            new DateOnly(2027, 3, 31));
        await AddVolumeAsync(marPeriod.Id, env.Service1, new DateOnly(2027, 3, 5), 130m, "CT-M1");
        var vSpikeMinor = await AddVolumeAsync(marPeriod.Id, env.Service2, new DateOnly(2027, 3, 8), 60m, "CT-M2A");
        var vSpikeMajor = await AddVolumeAsync(marPeriod.Id, env.Service2, new DateOnly(2027, 3, 12), 115m, "CT-M2B");
        var vDrop = await AddVolumeAsync(marPeriod.Id, env.Service3, new DateOnly(2027, 3, 18), 35m, "CT-M3");
        await AddVolumeAsync(marPeriod.Id, env.Service4, new DateOnly(2027, 3, 22), 80m, "CT-M4");

        var marResult = await (await opsClient.PostAsync($"/api/v1/production-periods/{marPeriod.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(marResult);
        Assert.Equal(50m, marResult!.AbnormalThresholdPercent);
        Assert.Equal(febPeriod.Id, marResult.PreviousPeriodId);
        Assert.Equal(2, marResult.TotalWarnings);

        var spikeWarning = Assert.Single(marResult.Warnings, w => w.ServiceId == env.Service2.Id);
        Assert.Equal(ProductionWarningTypes.AbnormalQuantity, spikeWarning.WarningType);
        Assert.Equal(vSpikeMajor.Id, spikeWarning.VolumeId);
        Assert.Contains(vSpikeMinor.Id, spikeWarning.RelatedVolumeIds);
        Assert.Contains(vSpikeMajor.Id, spikeWarning.RelatedVolumeIds);
        Assert.Equal(100m, spikeWarning.PreviousServiceTotal);
        Assert.Equal(175m, spikeWarning.CurrentServiceTotal);
        Assert.Equal(75m, spikeWarning.DeviationPercent);

        var dropWarning = Assert.Single(marResult.Warnings, w => w.ServiceId == env.Service3.Id);
        Assert.Equal(ProductionWarningTypes.AbnormalQuantity, dropWarning.WarningType);
        Assert.Equal(vDrop.Id, dropWarning.VolumeId);
        Assert.Equal(-65m, dropWarning.DeviationPercent);

        // Nếu cấu hình hệ thống đặt ngưỡng chặt hơn (20%), Service1 (+30%) cũng được phát hiện.
        await using var customThresholdFactory = api.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [ProductionValidationRules.AbnormalThresholdConfigKey] = "20",
                });
            });
        });

        using var customOpsClient = customThresholdFactory.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        var strictResult = await (await customOpsClient.PostAsync($"/api/v1/production-periods/{marPeriod.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(strictResult);
        Assert.Equal(20m, strictResult!.AbnormalThresholdPercent);
        Assert.Equal(3, strictResult.TotalWarnings);
        Assert.Contains(strictResult.Warnings, w => w.ServiceId == env.Service1.Id && w.DeviationPercent == 30m);
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 6 & UC-35 A2, A4, A6b, A6c: Không chặn nhầm, xử lý xác nhận, khóa kỳ, phân quyền

    [Fact]
    public async Task Valid_data_produces_no_warnings_and_empty_period_returns_empty_state()
    {
        var env = await CreateEnvironmentAsync(
            contractStart: new DateOnly(2027, 1, 1),
            contractEnd: new DateOnly(2027, 12, 31),
            pricedServices: [0, 1]);

        using var opsClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        // 1. Kỳ rỗng (UC-35 A2) -> 200 OK, IsEmpty = true, không báo lỗi giả.
        var emptyPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 01/2027 Rỗng",
            new DateOnly(2027, 1, 1),
            new DateOnly(2027, 1, 31));
        var emptyRes = await opsClient.PostAsync($"/api/v1/production-periods/{emptyPeriod.Id}/validate", null);
        Assert.Equal(HttpStatusCode.OK, emptyRes.StatusCode);
        var emptyBody = await emptyRes.Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(emptyBody);
        Assert.True(emptyBody!.IsEmpty);
        Assert.Empty(emptyBody.Warnings);

        // 2. Kỳ có số liệu hợp lệ (UC-35 A4) -> 0 cảnh báo, ghi SystemAuditLog, đối soát & khóa kỳ hoạt động bình thường.
        var validPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 02/2027 Hợp lệ",
            new DateOnly(2027, 2, 1),
            new DateOnly(2027, 2, 28));
        await AddVolumeAsync(validPeriod.Id, env.Service1, new DateOnly(2027, 2, 10), 45m, "BL-VALID-01");
        await AddVolumeAsync(validPeriod.Id, env.Service2, new DateOnly(2027, 2, 18), 60m, "BL-VALID-02");

        var validRes = await opsClient.PostAsync($"/api/v1/production-periods/{validPeriod.Id}/validate", null);
        Assert.Equal(HttpStatusCode.OK, validRes.StatusCode);
        var validBody = await validRes.Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(validBody);
        Assert.False(validBody!.IsEmpty);
        Assert.True(validBody.HasValidated);
        Assert.Equal(0, validBody.TotalWarnings);
        Assert.Empty(validBody.Warnings);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Set<SystemAuditLog>().AnyAsync(a =>
            a.EntityId == validPeriod.Id
            && a.Action == "ValidateProductionPeriod"
            && a.UserId == IdentitySeed.Users.MinhHoang.Id));
    }

    [Fact]
    public async Task Acknowledge_warning_requires_note_persists_across_revalidation_blocks_locked_period_and_enforces_permissions()
    {
        var env = await CreateEnvironmentAsync(
            contractStart: new DateOnly(2027, 1, 1),
            contractEnd: new DateOnly(2027, 12, 31),
            pricedServices: [0]);

        var period = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 04/2027 Xử lý cảnh báo",
            new DateOnly(2027, 4, 1),
            new DateOnly(2027, 4, 30));
        await AddVolumeAsync(period.Id, env.Service1, new DateOnly(2027, 4, 10), 20m, "BL-DUP-777");
        await AddVolumeAsync(period.Id, env.Service1, new DateOnly(2027, 4, 11), 30m, "BL-DUP-777");

        using var opsClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        using var opsManagerClient = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);
        using var accountantClient = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id); // chỉ có Volume.View

        // 1. Kế toán (chỉ có Volume.View): xem được GET /warnings nhưng không được POST /validate.
        Assert.Equal(HttpStatusCode.OK, (await accountantClient.GetAsync($"/api/v1/production-periods/{period.Id}/warnings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountantClient.PostAsync($"/api/v1/production-periods/{period.Id}/validate", null)).StatusCode);

        // 2. Nhân viên Khai thác chạy kiểm tra -> phát hiện 2 cảnh báo trùng chứng từ.
        var validated = await (await opsClient.PostAsync($"/api/v1/production-periods/{period.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(validated);
        Assert.Equal(2, validated!.OpenWarnings);
        var firstWarning = validated.Warnings[0];

        // 3. Xác nhận bỏ qua cảnh báo nhưng thiếu ghi chú -> 400 Bad Request (UC-35 A6b).
        using var missingNoteRes = await opsClient.PostAsJsonAsync(
            $"/api/v1/production-periods/{period.Id}/warnings/{firstWarning.Id}/acknowledge",
            new AcknowledgeProductionWarningRequest("   "));
        Assert.Equal(HttpStatusCode.BadRequest, missingNoteRes.StatusCode);

        // 4. Kế toán gọi acknowledge -> 403 Forbidden.
        using var forbiddenAckRes = await accountantClient.PostAsJsonAsync(
            $"/api/v1/production-periods/{period.Id}/warnings/{firstWarning.Id}/acknowledge",
            new AcknowledgeProductionWarningRequest("Kế toán thử xác nhận"));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenAckRes.StatusCode);

        // 5. Nhân viên Khai thác xác nhận kèm ghi chú hợp lệ -> 200 OK, lưu trạng thái Acknowledged & ghi SystemAuditLog.
        const string validNote = "Hai container thuộc cùng một vận đơn chủ BL-DUP-777 theo xác nhận hãng tàu.";
        using var ackRes = await opsClient.PostAsJsonAsync(
            $"/api/v1/production-periods/{period.Id}/warnings/{firstWarning.Id}/acknowledge",
            new AcknowledgeProductionWarningRequest(validNote));
        Assert.Equal(HttpStatusCode.OK, ackRes.StatusCode);
        var afterAck = await ackRes.Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(afterAck);
        Assert.Equal(1, afterAck!.OpenWarnings);
        Assert.Equal(1, afterAck.AcknowledgedWarnings);
        var ackedItem = Assert.Single(afterAck.Warnings, w => w.Id == firstWarning.Id);
        Assert.Equal(ProductionWarningStatuses.Acknowledged, ackedItem.Status);
        Assert.Equal(validNote, ackedItem.AcknowledgedNote);
        Assert.Equal(IdentitySeed.Users.MinhHoang.FullName, ackedItem.AcknowledgedByName);

        // 6. Chạy lại kiểm tra khi số liệu chưa đổi -> trạng thái Acknowledged vẫn được giữ nguyên.
        var revalidated = await (await opsClient.PostAsync($"/api/v1/production-periods/{period.Id}/validate", null))
            .Content.ReadFromJsonAsync<ProductionValidationResult>(WebJson);
        Assert.NotNull(revalidated);
        Assert.Equal(1, revalidated!.AcknowledgedWarnings);
        Assert.Contains(revalidated.Warnings, w => w.Id == firstWarning.Id && w.Status == ProductionWarningStatuses.Acknowledged);

        // 7. Khi kỳ đã khóa (UC-35 A6c): chỉ được xem cảnh báo qua GET /warnings; gọi validate hoặc acknowledge đều trả 409 Conflict (PeriodLocked).
        using (var manualAgreeForm = new MultipartFormDataContent
        {
            { new StringContent("Agreed"), "Decision" },
            { new StringContent("Khách hàng đã xác nhận bảng kê."), "Note" },
        })
        {
            Assert.Equal(
                HttpStatusCode.OK,
                (await opsClient.PostAsync($"/api/v1/production-periods/{period.Id}/reconcile-manual", manualAgreeForm)).StatusCode);
        }

        Assert.Equal(
            HttpStatusCode.OK,
            (await opsManagerClient.PostAsync($"/api/v1/production-periods/{period.Id}/lock", null)).StatusCode);

        using var lockedValidateRes = await opsClient.PostAsync($"/api/v1/production-periods/{period.Id}/validate", null);
        Assert.Equal(HttpStatusCode.Conflict, lockedValidateRes.StatusCode);
        var validateProblem = await lockedValidateRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PeriodLocked", validateProblem.GetProperty("reason").GetString());

        var secondWarning = revalidated.Warnings.First(w => w.Status == ProductionWarningStatuses.Open);
        using var lockedAckRes = await opsClient.PostAsJsonAsync(
            $"/api/v1/production-periods/{period.Id}/warnings/{secondWarning.Id}/acknowledge",
            new AcknowledgeProductionWarningRequest("Thử xác nhận sau khóa kỳ"));
        Assert.Equal(HttpStatusCode.Conflict, lockedAckRes.StatusCode);
        var problem = await lockedAckRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PeriodLocked", problem.GetProperty("reason").GetString());

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Set<SystemAuditLog>().AnyAsync(a =>
            a.EntityId == period.Id
            && a.Action == "AcknowledgeProductionWarning"
            && a.UserId == IdentitySeed.Users.MinhHoang.Id));
    }

    [Fact]
    public async Task Validate_rejects_locked_unvalidated_period_without_writing_audit_log_or_corrupting_get_warnings_state()
    {
        var env = await CreateEnvironmentAsync(
            contractStart: new DateOnly(2027, 1, 1),
            contractEnd: new DateOnly(2027, 12, 31),
            pricedServices: [0]);

        // Kỳ đã khóa nhưng chưa từng chạy kiểm tra trước khi khóa (có dòng trùng chứng từ).
        var lockedUnvalidatedPeriod = await AddPeriodAsync(
            env.Contract.Id,
            "Kỳ 05/2027 Đã khóa chưa kiểm tra",
            new DateOnly(2027, 5, 1),
            new DateOnly(2027, 5, 31),
            isLocked: true);
        await AddVolumeAsync(lockedUnvalidatedPeriod.Id, env.Service1, new DateOnly(2027, 5, 10), 25m, "BL-LOCKED-DUP");
        await AddVolumeAsync(lockedUnvalidatedPeriod.Id, env.Service1, new DateOnly(2027, 5, 12), 30m, "BL-LOCKED-DUP");

        using var opsClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        // 1. Gọi POST /validate trên kỳ đã khóa -> 409 Conflict (PeriodLocked), không ghi SystemAuditLog.
        using var validateRes = await opsClient.PostAsync($"/api/v1/production-periods/{lockedUnvalidatedPeriod.Id}/validate", null);
        Assert.Equal(HttpStatusCode.Conflict, validateRes.StatusCode);
        var problem = await validateRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PeriodLocked", problem.GetProperty("reason").GetString());

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Set<SystemAuditLog>().AnyAsync(a =>
                a.EntityId == lockedUnvalidatedPeriod.Id && a.Action == "ValidateProductionPeriod"));
        }

        // 2. Gọi GET /warnings sau đó vẫn giữ HasValidated = false (không báo sai "Dữ liệu sản lượng hợp lệ").
        var storedState = await opsClient.GetFromJsonAsync<ProductionValidationResult>(
            $"/api/v1/production-periods/{lockedUnvalidatedPeriod.Id}/warnings", WebJson);
        Assert.NotNull(storedState);
        Assert.True(storedState!.IsLocked);
        Assert.False(storedState.HasValidated);
        Assert.Null(storedState.LastValidatedAt);
    }

    // ---------------------------------------------------------------- Helpers dựng dữ liệu test trên PostgreSQL

    private async Task<ValidationTestEnv> CreateEnvironmentAsync(
        DateOnly contractStart,
        DateOnly contractEnd,
        int[] pricedServices,
        DateOnly? priceListStart = null,
        DateOnly? priceListEnd = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var seq = Interlocked.Increment(ref _taxSeq);
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-V-{Guid.NewGuid().ToString("N")[..7].ToUpperInvariant()}",
            Name = $"Khách hàng Kiểm tra SL {seq}",
            TaxCode = (2_000_000_000L + seq).ToString(),
            Address = "Cảng Cát Lái, TP.HCM",
            Representative = "Nguyễn Văn Đại Diện",
            ContactPerson = "Trần Thị Liên Hệ",
            Phone = "0909123456",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var unit = await db.Set<UnitOfMeasure>().FirstOrDefaultAsync()
            ?? new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Container-" + Guid.NewGuid().ToString("N")[..4] };
        if (db.Entry(unit).State == EntityState.Detached && !await db.Set<UnitOfMeasure>().AnyAsync(u => u.Id == unit.Id))
        {
            db.Add(unit);
        }

        var tax = new TaxRate
        {
            Id = Guid.NewGuid(),
            Name = "VAT-" + Guid.NewGuid().ToString("N")[..8],
            Rate = 0.08m,
        };

        var services = Enumerable.Range(1, 4).Select(i => new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DV{i}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            Name = $"Dịch vụ khai thác {i}",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
            Status = "Active",
        }).ToArray();

        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-V-{Guid.NewGuid().ToString("N")[..7].ToUpperInvariant()}",
            CustomerId = customer.Id,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Name = "Hợp đồng dịch vụ khai thác cảng",
            Status = ContractStatus.Active,
            EffectiveDate = UtcMidnight(contractStart),
            ExpiryDate = UtcMidnight(contractEnd),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var priceList = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BG-V-{Guid.NewGuid().ToString("N")[..7].ToUpperInvariant()}",
            CustomerId = customer.Id,
            ContractId = contract.Id,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = 1,
            EffectiveFrom = UtcMidnight(priceListStart ?? contractStart),
            EffectiveTo = UtcMidnight(priceListEnd ?? contractEnd),
            Status = "Active",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        db.AddRange(customer, tax, contract, priceList);
        db.AddRange(services);

        foreach (var idx in pricedServices)
        {
            db.Add(new PriceListLine
            {
                Id = Guid.NewGuid(),
                PriceListId = priceList.Id,
                ServiceId = services[idx].Id,
                Unit = "Container",
                UnitPrice = 1_200_000m,
            });
        }

        await db.SaveChangesAsync();

        return new ValidationTestEnv(
            customer,
            contract,
            services[0],
            services[1],
            services[2],
            services[3],
            priceList.Id);
    }

    private async Task<Contract> AddAddendumAsync(
        Contract parent,
        string codeSuffix,
        ContractStatus status,
        DateOnly effectiveDate,
        DateOnly? newExpiryDate,
        string changeTypesJson)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var addendum = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"{parent.Code}-{codeSuffix}",
            CustomerId = parent.CustomerId,
            DocumentTypeId = DocumentTypeSeed.Addendum.Id,
            IsAddendum = true,
            ParentContractId = parent.Id,
            Name = $"Phụ lục {codeSuffix}",
            Status = status,
            EffectiveDate = UtcMidnight(effectiveDate),
            ExpiryDate = newExpiryDate.HasValue ? UtcMidnight(newExpiryDate.Value) : null,
            ChangeTypes = changeTypesJson,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        db.Add(addendum);
        await db.SaveChangesAsync();
        return addendum;
    }

    private async Task<PriceList> AddPriceListAsync(
        Guid customerId,
        Guid contractId,
        Guid? addendumId,
        string status,
        DateOnly from,
        DateOnly to,
        Service[] services)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var priceList = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BG-V-{Guid.NewGuid().ToString("N")[..7].ToUpperInvariant()}",
            CustomerId = customerId,
            ContractId = contractId,
            AddendumId = addendumId,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = 1,
            EffectiveFrom = UtcMidnight(from),
            EffectiveTo = UtcMidnight(to),
            Status = status,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        db.Add(priceList);
        foreach (var svc in services)
        {
            db.Add(new PriceListLine
            {
                Id = Guid.NewGuid(),
                PriceListId = priceList.Id,
                ServiceId = svc.Id,
                Unit = "Container",
                UnitPrice = 1_500_000m,
            });
        }

        await db.SaveChangesAsync();
        return priceList;
    }

    private async Task SetContractStatusAsync(Guid contractId, ContractStatus status)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = await db.Set<Contract>().SingleAsync(c => c.Id == contractId);
        contract.Status = status;
        contract.Version++;
        await db.SaveChangesAsync();
    }

    private async Task<ProductionPeriod> AddPeriodAsync(
        Guid contractId,
        string name,
        DateOnly start,
        DateOnly end,
        bool isLocked = false)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var period = new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = contractId,
            PeriodName = name,
            PeriodStart = UtcMidnight(start),
            PeriodEnd = UtcMidnight(end),
            IsLocked = isLocked,
            ReconciliationStatus = ReconciliationStatuses.PendingReconciliation,
        };

        db.Add(period);
        await db.SaveChangesAsync();
        return period;
    }

    private async Task<ProductionVolume> AddVolumeAsync(
        Guid periodId,
        Service service,
        DateOnly occurrenceDate,
        decimal quantity,
        string documentNumber)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var volume = new ProductionVolume
        {
            Id = Guid.NewGuid(),
            PeriodId = periodId,
            ServiceId = service.Id,
            OccurrenceDate = UtcMidnight(occurrenceDate),
            Quantity = quantity,
            Unit = "Container",
            DocumentNumber = documentNumber,
            DocumentDate = UtcMidnight(occurrenceDate),
            CreatedBy = IdentitySeed.Users.MinhHoang.Id,
        };

        db.Add(volume);
        await db.SaveChangesAsync();
        return volume;
    }

    private static DateTimeOffset UtcMidnight(DateOnly day) =>
        new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
