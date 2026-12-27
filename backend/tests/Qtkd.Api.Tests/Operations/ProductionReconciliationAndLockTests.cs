using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Operations;

/// <summary>
/// Kiểm thử tích hợp Xuất bảng kê chi tiết sản lượng, Đối soát ý kiến Khách hàng và Trưởng phòng Khai thác Khóa kỳ sản lượng
/// (TASK-86, PB-38, PB-39, UC-36, UC-37, PAY-02). Mỗi ô nghiệm thu có test tự động riêng trên PostgreSQL thật.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ProductionReconciliationAndLockTests(ApiFactory api)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private const string PortalPassword = "KhachHang@123";
    private static long _taxSeq = (DateTimeOffset.UtcNow.Ticks + 910_000) % 1_000_000_000;

    private sealed record ReconciliationScenario(
        Customer Customer,
        Contract Contract,
        Service Service1,
        Service Service2,
        Guid PriceListId,
        Guid PeriodId);

    private sealed record PortalRegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);

    // ---------------------------------------------------------------- Ô nghiệm thu 1: Xuất được bảng kê theo khách hàng và kỳ

    [Fact]
    public async Task Filters_periods_by_customer_and_exports_pdf_and_excel_statements_with_audit_logs()
    {
        var scenarioA = await SeedScenarioWithVolumesAsync("Kỳ 03/2027 Tân Cảng");
        var scenarioB = await SeedScenarioWithVolumesAsync("Kỳ 03/2027 Hải An");

        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        // 1. Tra cứu danh sách kỳ theo Khách hàng A: chỉ trả kỳ của Khách hàng A, không lẫn Khách hàng B.
        var periodsForA = await opsStaff.GetFromJsonAsync<List<ProductionPeriodListItem>>(
            $"/api/v1/production-periods?customerId={scenarioA.Customer.Id}", WebJson);
        Assert.NotNull(periodsForA);
        var itemA = Assert.Single(periodsForA!);
        Assert.Equal(scenarioA.PeriodId, itemA.Id);
        Assert.Equal(scenarioA.Customer.Id, itemA.CustomerId);
        Assert.DoesNotContain(periodsForA, p => p.Id == scenarioB.PeriodId);
        Assert.Equal(3, itemA.VolumeCount);
        Assert.Equal(2, itemA.ServiceCount);
        Assert.Equal(45.5m, itemA.TotalQuantity);

        // 2. Xem trước bảng kê theo kỳ: tổng hợp theo dịch vụ + chi tiết chứng từ.
        var preview = await opsStaff.GetFromJsonAsync<ProductionStatementDetail>(
            $"/api/v1/production-periods/{scenarioA.PeriodId}/statement-preview", WebJson);
        Assert.NotNull(preview);
        Assert.Equal(scenarioA.Customer.Code, preview!.CustomerCode);
        Assert.Equal(scenarioA.Contract.Code, preview.ContractCode);
        Assert.Equal(2, preview.SummaryLines.Count);
        Assert.Equal(3, preview.VolumeLines.Count);
        var svc1Summary = Assert.Single(preview.SummaryLines, l => l.ServiceId == scenarioA.Service1.Id);
        Assert.Equal((25.5m, 2), (svc1Summary.TotalQuantity, svc1Summary.VoucherCount));

        // 3. Xuất tệp PDF bảng kê và đọc nội dung PDF thật bằng PdfPig.
        using var pdfResponse = await opsStaff.GetAsync($"/api/v1/production-periods/{scenarioA.PeriodId}/export-pdf");
        Assert.Equal(HttpStatusCode.OK, pdfResponse.StatusCode);
        Assert.Equal("application/pdf", pdfResponse.Content.Headers.ContentType?.MediaType);
        var pdfFileName = pdfResponse.Content.Headers.ContentDisposition?.FileName?.Trim('"');
        Assert.Contains(scenarioA.Contract.Code, pdfFileName);
        var pdfBytes = await pdfResponse.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.AsSpan().StartsWith("%PDF"u8));

        using (var pdfDoc = UglyToad.PdfPig.PdfDocument.Open(pdfBytes))
        {
            var pdfText = string.Join(" ", pdfDoc.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
            Assert.Contains(scenarioA.Customer.Code, pdfText);
            Assert.Contains(scenarioA.Customer.TaxCode, pdfText);
            Assert.Contains(scenarioA.Contract.Code, pdfText);
            Assert.Contains(scenarioA.Service1.Code, pdfText);
            Assert.Contains("BL-0301", pdfText);
        }

        // 4. Xuất tệp Excel bảng kê và đọc workbook thật bằng ClosedXML.
        using var excelResponse = await opsStaff.GetAsync($"/api/v1/production-periods/{scenarioA.PeriodId}/export-excel");
        Assert.Equal(HttpStatusCode.OK, excelResponse.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excelResponse.Content.Headers.ContentType?.MediaType);
        var excelBytes = await excelResponse.Content.ReadAsByteArrayAsync();
        await using (var excelStream = new MemoryStream(excelBytes))
        {
            using var workbook = new XLWorkbook(excelStream);
            var summarySheet = workbook.Worksheet("Tổng hợp");
            var detailSheet = workbook.Worksheet("Chi tiết sản lượng");
            Assert.Contains(scenarioA.Customer.Name, summarySheet.Cell(2, 2).GetString());
            Assert.Equal(scenarioA.Customer.TaxCode, summarySheet.Cell(3, 2).GetString());
            Assert.Contains(scenarioA.Contract.Code, summarySheet.Cell(4, 2).GetString());
            Assert.Equal(4, detailSheet.LastRowUsed()!.RowNumber()); // 1 header + 3 dòng dữ liệu
        }

        // 5. Ghi nhận nhật ký thao tác cho cả 2 lần xuất bảng kê.
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Set<SystemAuditLog>().AnyAsync(a =>
            a.EntityId == scenarioA.PeriodId && a.Action == "ExportProductionStatementPdf" && a.UserId == IdentitySeed.Users.MinhHoang.Id));
        Assert.True(await db.Set<SystemAuditLog>().AnyAsync(a =>
            a.EntityId == scenarioA.PeriodId && a.Action == "ExportProductionStatementExcel" && a.UserId == IdentitySeed.Users.MinhHoang.Id));
    }

    [Fact]
    public async Task Rejects_exporting_empty_period_and_forbids_users_without_reconcile_permission()
    {
        var emptyScenario = await SeedScenarioWithVolumesAsync("Kỳ rỗng", seedVolumes: false);
        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        using var salesStaff = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        using var emptyPdf = await opsStaff.GetAsync($"/api/v1/production-periods/{emptyScenario.PeriodId}/export-pdf");
        using var emptyExcel = await opsStaff.GetAsync($"/api/v1/production-periods/{emptyScenario.PeriodId}/export-excel");
        Assert.Equal(HttpStatusCode.BadRequest, emptyPdf.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, emptyExcel.StatusCode);

        using var forbiddenExport = await salesStaff.GetAsync($"/api/v1/production-periods/{emptyScenario.PeriodId}/export-pdf");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenExport.StatusCode);
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 2: Ghi được khách hàng đồng ý hoặc báo sai

    [Fact]
    public async Task Manual_reconciliation_records_customer_disputed_and_agreed_with_evidence_and_notifies_manager()
    {
        var scenario = await SeedScenarioWithVolumesAsync("Kỳ đối soát thủ công");
        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        // 1. Báo sai nhưng thiếu ghi chú/lý do -> 400 Bad Request
        using (var missingReasonForm = new MultipartFormDataContent
        {
            { new StringContent("Disputed"), "Decision" },
        })
        {
            using var badRes = await opsStaff.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/reconcile-manual", missingReasonForm);
            Assert.Equal(HttpStatusCode.BadRequest, badRes.StatusCode);
        }

        // 2. Ghi nhận Khách hàng báo sai kèm tệp biên bản đối chiếu
        ProductionPeriodActionResult? disputedResult;
        using (var disputeForm = new MultipartFormDataContent
        {
            { new StringContent("Disputed"), "Decision" },
            { new StringContent("Khách hàng phản hồi lệch 2 container trên vận đơn BL-0301."), "Note" },
        })
        {
            var fileBytes = Encoding.UTF8.GetBytes("%PDF-1.4 bien-ban-phan-hoi");
            var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            disputeForm.Add(fileContent, "Files", "email-khach-hang-bao-sai.pdf");

            using var disputeRes = await opsStaff.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/reconcile-manual", disputeForm);
            Assert.Equal(HttpStatusCode.OK, disputeRes.StatusCode);
            disputedResult = await disputeRes.Content.ReadFromJsonAsync<ProductionPeriodActionResult>(WebJson);
        }

        Assert.NotNull(disputedResult);
        Assert.Equal(ReconciliationStatuses.Disputed, disputedResult!.Statement.ReconciliationStatus);
        var savedEvidence = Assert.Single(disputedResult.Statement.ReconciliationAttachments);
        Assert.Equal("email-khach-hang-bao-sai.pdf", savedEvidence.FileName);

        // Tải lại tệp xác nhận đã lưu
        using var downloadEvidence = await opsStaff.GetAsync(
            $"/api/v1/production-periods/{scenario.PeriodId}/attachments/{savedEvidence.Id}");
        Assert.Equal(HttpStatusCode.OK, downloadEvidence.StatusCode);
        Assert.Equal("%PDF-1.4 bien-ban-phan-hoi", await downloadEvidence.Content.ReadAsStringAsync());

        // 3. Sau khi thống nhất, ghi nhận Khách hàng đồng ý kèm Idempotency-Key
        var agreeKey = Guid.NewGuid().ToString();
        using var agreeMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/production-periods/{scenario.PeriodId}/reconcile-manual")
        {
            Content = new MultipartFormDataContent
            {
                { new StringContent("Agreed"), "Decision" },
                { new StringContent("Khách hàng xác nhận đồng ý toàn bộ bảng kê qua biên bản đối soát."), "Note" },
            },
        };
        agreeMsg.Headers.Add("Idempotency-Key", agreeKey);

        using var agreeRes = await opsStaff.SendAsync(agreeMsg);
        Assert.Equal(HttpStatusCode.OK, agreeRes.StatusCode);
        var agreedResult = (await agreeRes.Content.ReadFromJsonAsync<ProductionPeriodActionResult>(WebJson))!;
        Assert.Equal(ReconciliationStatuses.Agreed, agreedResult.Statement.ReconciliationStatus);

        // Trưởng phòng Khai thác (QuangHuy) nhận được thông báo kỳ sẵn sàng khóa kỳ
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Set<Notification>().AnyAsync(n =>
            n.RelatedEntityId == scenario.PeriodId
            && n.RecipientUserId == IdentitySeed.Users.QuangHuy.Id
            && n.NotificationType == "ProductionReadyToLock"));
    }

    [Fact]
    public async Task Customer_portal_reconciliation_handles_dispute_version_invalidation_and_confirmation()
    {
        var scenario = await SeedScenarioWithVolumesAsync("Kỳ đối soát qua Cổng khách hàng");
        var (portalEmail, portalAccountId) = await CreateActivePortalAccountAsync(scenario.Customer.TaxCode);
        var portalClient = await LoginPortalClientAsync(portalEmail);
        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        // 1. Nhân viên Khai thác gửi yêu cầu đối soát lần 1 -> StatementVersion = 1, sinh PDF & Excel
        var dueAt = DateTimeOffset.UtcNow.AddDays(4);
        using var send1Res = await opsStaff.PostAsJsonAsync(
            $"/api/v1/production-periods/{scenario.PeriodId}/reconcile",
            new SendProductionReconciliationRequest(dueAt, "Mời quý khách đối soát sản lượng tháng 03/2027."));
        Assert.Equal(HttpStatusCode.OK, send1Res.StatusCode);
        var send1 = (await send1Res.Content.ReadFromJsonAsync<ProductionPeriodActionResult>(WebJson))!;
        Assert.Equal(1, send1.Statement.StatementVersion);
        Assert.Equal(ReconciliationStatuses.PendingCustomerReconciliation, send1.Statement.ReconciliationStatus);
        Assert.Equal(2, send1.Statement.StatementAttachments.Count);

        // 2. Khách hàng xem danh sách và chi tiết trên Cổng khách hàng, tải tệp bản kê PDF
        var pendingList = await portalClient.GetFromJsonAsync<PortalPendingDocumentListDto>(
            "/api/v1/customer-portal/pending-documents?documentType=ProductionPeriod", WebJson);
        Assert.NotNull(pendingList);
        var pendingItem = Assert.Single(pendingList!.Items);
        Assert.Equal(scenario.PeriodId, pendingItem.DocumentId);
        Assert.Equal(1, pendingItem.Version);

        var portalDetail = await portalClient.GetFromJsonAsync<PortalPendingDocumentDetailDto>(
            $"/api/v1/customer-portal/pending-documents/ProductionPeriod/{scenario.PeriodId}", WebJson);
        Assert.NotNull(portalDetail);
        Assert.Equal(2, portalDetail!.Attachments.Count);
        Assert.Equal(2, portalDetail.ProductionSummaryLines!.Count);
        Assert.Equal(3, portalDetail.ProductionVolumeLines!.Count);

        using var dlStatement = await portalClient.GetAsync(
            $"/api/v1/customer-portal/pending-documents/ProductionPeriod/{scenario.PeriodId}/attachments/{portalDetail.Attachments[0].Id}");
        Assert.Equal(HttpStatusCode.OK, dlStatement.StatusCode);

        // 3. Khách hàng phản hồi "Báo sai" trên Cổng khách hàng -> tạo YC-..., kỳ chuyển Disputed
        using (var feedbackForm = new MultipartFormDataContent
        {
            { new StringContent(PortalFeedbackTypes.InfoCorrection), "feedbackType" },
            { new StringContent("Thiếu 5 container phát sinh ngày 25/03/2027."), "content" },
            { new StringContent("1"), "expectedVersion" },
        })
        {
            var proof = new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-1.4 phieu-giao-nhan"));
            proof.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            feedbackForm.Add(proof, "files", "phieu-giao-nhan.pdf");

            using var fbReq = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/v1/customer-portal/pending-documents/ProductionPeriod/{scenario.PeriodId}/feedback")
            {
                Content = feedbackForm,
            };
            fbReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var fbRes = await portalClient.SendAsync(fbReq);
            Assert.Equal(HttpStatusCode.Created, fbRes.StatusCode);
        }

        // Nhân viên Khai thác mở xem trước bảng kê thấy phản hồi của Khách hàng và trạng thái Disputed
        var afterDispute = await opsStaff.GetFromJsonAsync<ProductionStatementDetail>(
            $"/api/v1/production-periods/{scenario.PeriodId}/statement-preview", WebJson);
        Assert.Equal(ReconciliationStatuses.Disputed, afterDispute!.ReconciliationStatus);
        Assert.Single(afterDispute.CustomerFeedbacks);

        // 4. Gửi lại đối soát lần 2 (StatementVersion = 2), rồi bổ sung sản lượng làm hủy bản kê v2 (UC-33 A8 & UC-36 A5d)
        using var send2Res = await opsStaff.PostAsJsonAsync(
            $"/api/v1/production-periods/{scenario.PeriodId}/reconcile",
            new SendProductionReconciliationRequest(null, "Gửi lại bản kê v2."));
        Assert.Equal(HttpStatusCode.OK, send2Res.StatusCode);

        using (var addVolumeForm = new MultipartFormDataContent
        {
            { new StringContent(scenario.Contract.Id.ToString()), "ContractId" },
            { new StringContent("2027-03-01"), "PeriodStart" },
            { new StringContent("2027-03-31"), "PeriodEnd" },
            { new StringContent(scenario.Service1.Id.ToString()), "ServiceId" },
            { new StringContent("2027-03-25"), "OccurrenceDate" },
            { new StringContent("5"), "Quantity" },
            { new StringContent("BL-0325"), "DocumentNumber" },
        })
        {
            using var addReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/production-volumes") { Content = addVolumeForm };
            addReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var addRes = await opsStaff.SendAsync(addReq);
            Assert.Equal(HttpStatusCode.Created, addRes.StatusCode);
        }

        // Khách hàng bấm xác nhận trên bản kê v2 đã bị hủy -> 409 Conflict
        using (var staleCancelledReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/pending-documents/ProductionPeriod/{scenario.PeriodId}/confirm")
        {
            Content = JsonContent.Create(new { expectedVersion = 2 }),
        })
        {
            staleCancelledReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var staleCancelledRes = await portalClient.SendAsync(staleCancelledReq);
            Assert.Equal(HttpStatusCode.Conflict, staleCancelledRes.StatusCode);
        }

        // 5. Gửi lại đối soát lần 3 (StatementVersion = 3): gửi expectedVersion = 2 bị 409, gửi expectedVersion = 3 thành công -> Agreed
        using var send3Res = await opsStaff.PostAsJsonAsync(
            $"/api/v1/production-periods/{scenario.PeriodId}/reconcile",
            new SendProductionReconciliationRequest(null, "Gửi lại bản kê v3 sau khi bổ sung 5 container."));
        Assert.Equal(HttpStatusCode.OK, send3Res.StatusCode);

        using (var wrongVerReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/pending-documents/ProductionPeriod/{scenario.PeriodId}/confirm")
        {
            Content = JsonContent.Create(new { expectedVersion = 2 }),
        })
        {
            wrongVerReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var wrongVerRes = await portalClient.SendAsync(wrongVerReq);
            Assert.Equal(HttpStatusCode.Conflict, wrongVerRes.StatusCode);
        }

        using (var confirmV3Req = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/customer-portal/pending-documents/ProductionPeriod/{scenario.PeriodId}/confirm")
        {
            Content = JsonContent.Create(new { expectedVersion = 3, note = "Đã đủ số liệu, xác nhận đồng ý." }),
        })
        {
            confirmV3Req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var confirmV3Res = await portalClient.SendAsync(confirmV3Req);
            Assert.Equal(HttpStatusCode.OK, confirmV3Res.StatusCode);
            var confirmed = await confirmV3Res.Content.ReadFromJsonAsync<ConfirmDocumentResponse>(WebJson);
            Assert.Equal(portalAccountId, confirmed!.ConfirmedBy);
            Assert.Equal(3, confirmed.ConfirmedVersion);
        }

        var finalPreview = await opsStaff.GetFromJsonAsync<ProductionStatementDetail>(
            $"/api/v1/production-periods/{scenario.PeriodId}/statement-preview", WebJson);
        Assert.Equal(ReconciliationStatuses.Agreed, finalPreview!.ReconciliationStatus);
    }

    [Fact]
    public async Task Sending_and_resending_reconciliation_accepts_a_due_date_in_vietnam_time()
    {
        var scenario = await SeedScenarioWithVolumesAsync("Kỳ đối soát có hạn giờ Việt Nam");
        var (portalEmail, _) = await CreateActivePortalAccountAsync(scenario.Customer.TaxCode);
        var portalClient = await LoginPortalClientAsync(portalEmail);
        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        // Gửi lần đầu: giao diện gửi cuối ngày đã chọn theo giờ Việt Nam.
        var firstDue = EndOfDayInVietnam(daysFromNow: 4);
        using var firstRes = await SendReconciliationAsync(opsStaff, scenario.PeriodId, firstDue);
        Assert.Equal(HttpStatusCode.OK, firstRes.StatusCode);
        await AssertDueDateAsync(firstDue, expectedVersion: 1);

        using (var disputeForm = new MultipartFormDataContent
        {
            { new StringContent("Disputed"), "decision" },
            { new StringContent("Khách hàng báo thiếu 5 container."), "note" },
        })
        {
            using var disputeRes = await opsStaff.PostAsync(
                $"/api/v1/production-periods/{scenario.PeriodId}/reconcile-manual", disputeForm);
            Assert.Equal(HttpStatusCode.OK, disputeRes.StatusCode);
        }

        // Gửi lại sau khi Khách hàng báo sai.
        var secondDue = EndOfDayInVietnam(daysFromNow: 6);
        using var secondRes = await SendReconciliationAsync(opsStaff, scenario.PeriodId, secondDue);
        Assert.Equal(HttpStatusCode.OK, secondRes.StatusCode);
        await AssertDueDateAsync(secondDue, expectedVersion: 2);

        async Task AssertDueDateAsync(DateTimeOffset expectedDue, int expectedVersion)
        {
            var statement = (await opsStaff.GetFromJsonAsync<ProductionStatementDetail>(
                $"/api/v1/production-periods/{scenario.PeriodId}/statement-preview", WebJson))!;
            Assert.Equal(ReconciliationStatuses.PendingCustomerReconciliation, statement.ReconciliationStatus);
            Assert.Equal(expectedVersion, statement.StatementVersion);
            Assert.Equal(expectedDue, statement.ReconciliationDueAt);

            var pending = (await portalClient.GetFromJsonAsync<PortalPendingDocumentListDto>(
                "/api/v1/customer-portal/pending-documents?documentType=ProductionPeriod", WebJson))!;
            Assert.Equal(expectedDue, Assert.Single(pending.Items).DueDate);
        }
    }

    [Fact]
    public async Task Sending_reconciliation_rejects_a_past_due_date_in_vietnam_time()
    {
        var scenario = await SeedScenarioWithVolumesAsync("Kỳ đối soát có hạn đã qua");
        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        using var response = await SendReconciliationAsync(opsStaff, scenario.PeriodId, EndOfDayInVietnam(daysFromNow: -2));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            "Thời hạn phản hồi đối soát phải sau thời điểm hiện tại.",
            problem.GetProperty("errors").GetProperty("dueAt")[0].GetString());
    }

    private static Task<HttpResponseMessage> SendReconciliationAsync(HttpClient client, Guid periodId, DateTimeOffset dueAt) =>
        client.PostAsJsonAsync(
            $"/api/v1/production-periods/{periodId}/reconcile",
            new SendProductionReconciliationRequest(dueAt, "Mời quý khách đối soát."));

    private static DateTimeOffset EndOfDayInVietnam(int daysFromNow)
    {
        var vietnamOffset = TimeSpan.FromHours(7);
        var day = DateTimeOffset.UtcNow.ToOffset(vietnamOffset).Date.AddDays(daysFromNow);
        return new DateTimeOffset(day.Year, day.Month, day.Day, 23, 59, 59, vietnamOffset);
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 3: Kỳ chỉ khóa được khi khách hàng đã đồng ý

    [Theory]
    [InlineData(ReconciliationStatuses.PendingReconciliation)]
    [InlineData(ReconciliationStatuses.PendingCustomerReconciliation)]
    [InlineData(ReconciliationStatuses.Disputed)]
    [InlineData(ReconciliationStatuses.PendingReReconciliation)]
    public async Task Rejects_locking_a_period_when_customer_has_not_agreed(string reconciliationStatus)
    {
        var scenario = await SeedScenarioWithVolumesAsync($"Kỳ chưa đồng ý {reconciliationStatus}", initialStatus: reconciliationStatus);
        using var opsManager = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);

        using var response = await opsManager.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/lock", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ReconciliationNotAgreed", problem.GetProperty("reason").GetString());

        using var scope = api.Services.CreateScope();
        var period = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == scenario.PeriodId);
        Assert.False(period.IsLocked);
        Assert.Null(period.LockedBy);
    }

    [Fact]
    public async Task Only_operations_manager_with_lock_permission_can_lock_an_agreed_period_and_duplicate_lock_returns_conflict()
    {
        var scenario = await SeedScenarioWithVolumesAsync("Kỳ kiểm tra quyền khóa", initialStatus: ReconciliationStatuses.Agreed);
        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        using var opsManager = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);

        // Nhân viên Khai thác không có quyền Volume.Lock -> 403 Forbidden
        using var staffLock = await opsStaff.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/lock", null);
        Assert.Equal(HttpStatusCode.Forbidden, staffLock.StatusCode);

        // Trưởng phòng Khai thác khóa kỳ thành công -> 200 OK
        using var managerLock = await opsManager.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/lock", null);
        Assert.Equal(HttpStatusCode.OK, managerLock.StatusCode);
        var locked = (await managerLock.Content.ReadFromJsonAsync<ProductionPeriodActionResult>(WebJson))!;
        Assert.True(locked.Statement.IsLocked);
        Assert.Equal(IdentitySeed.Users.QuangHuy.Id, locked.Statement.LockedBy);
        Assert.NotNull(locked.Statement.LockedAt);

        // Gọi khóa lại trên kỳ đã khóa (UC-37 A1) -> 409 Conflict
        using var lockAgain = await opsManager.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/lock", null);
        Assert.Equal(HttpStatusCode.Conflict, lockAgain.StatusCode);
        Assert.Equal("PeriodAlreadyLocked", (await lockAgain.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 4: Khóa xong thì không sửa được sản lượng của kỳ

    [Fact]
    public async Task Locking_a_period_blocks_adding_importing_or_changing_reconciliation_for_that_period()
    {
        var scenario = await SeedScenarioWithVolumesAsync("Kỳ khóa chặn sửa", initialStatus: ReconciliationStatuses.Agreed);
        using var opsManager = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);
        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

        using var lockRes = await opsManager.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/lock", null);
        Assert.Equal(HttpStatusCode.OK, lockRes.StatusCode);

        // 1. Nhập tay thêm sản lượng vào kỳ đã khóa -> 409 Conflict (PeriodLocked)
        using (var manualForm = new MultipartFormDataContent
        {
            { new StringContent(scenario.Contract.Id.ToString()), "ContractId" },
            { new StringContent("2027-03-01"), "PeriodStart" },
            { new StringContent("2027-03-31"), "PeriodEnd" },
            { new StringContent(scenario.Service1.Id.ToString()), "ServiceId" },
            { new StringContent("2027-03-20"), "OccurrenceDate" },
            { new StringContent("10"), "Quantity" },
            { new StringContent("BL-AFTER-LOCK"), "DocumentNumber" },
        })
        {
            using var manualReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/production-volumes") { Content = manualForm };
            manualReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var manualRes = await opsStaff.SendAsync(manualReq);
            Assert.Equal(HttpStatusCode.Conflict, manualRes.StatusCode);
            Assert.Equal("PeriodLocked", (await manualRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
        }

        // 2. Import Excel sản lượng vào kỳ đã khóa -> 409 Conflict (PeriodLocked)
        using (var importReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/production-volumes/import")
        {
            Content = JsonContent.Create(new
            {
                contractId = scenario.Contract.Id,
                periodStart = "2027-03-01",
                periodEnd = "2027-03-31",
                fileName = "sau-khoa-ky.xlsx",
                rows = new[]
                {
                    new
                    {
                        rowNumber = 2,
                        serviceCode = scenario.Service1.Code,
                        occurrenceDate = "2027-03-22",
                        quantity = 8m,
                        documentNumber = "IMP-LOCKED",
                    },
                },
            }),
        })
        {
            importReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var importRes = await opsStaff.SendAsync(importReq);
            Assert.Equal(HttpStatusCode.Conflict, importRes.StatusCode);
            Assert.Equal("PeriodLocked", (await importRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
        }

        // 3. Thử sửa lại ý kiến đối soát trên kỳ đã khóa -> 409 Conflict (PeriodLocked)
        using (var manualReconForm = new MultipartFormDataContent
        {
            { new StringContent("Disputed"), "Decision" },
            { new StringContent("Thử báo sai sau khi kỳ đã khóa"), "Note" },
        })
        {
            using var reconRes = await opsStaff.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/reconcile-manual", manualReconForm);
            Assert.Equal(HttpStatusCode.Conflict, reconRes.StatusCode);
        }

        // Số dòng và tổng số lượng sản lượng trong DB hoàn toàn bất biến
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var volumes = await db.Set<ProductionVolume>().AsNoTracking()
            .Where(v => v.PeriodId == scenario.PeriodId)
            .ToListAsync();
        Assert.Equal(3, volumes.Count);
        Assert.Equal(45.5m, volumes.Sum(v => v.Quantity));
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 5: Kế toán nhận được thông báo

    [Fact]
    public async Task Locking_a_period_notifies_accountants_and_records_audit_and_outbox_events()
    {
        var scenario = await SeedScenarioWithVolumesAsync("Kỳ thông báo Kế toán", initialStatus: ReconciliationStatuses.Agreed);
        using var opsManager = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);

        using var lockRes = await opsManager.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/lock", null);
        Assert.Equal(HttpStatusCode.OK, lockRes.StatusCode);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var notifications = await db.Set<Notification>().AsNoTracking()
            .Where(n => n.RelatedEntityId == scenario.PeriodId && n.NotificationType == "ProductionPeriodLocked")
            .ToListAsync();

        var recipients = notifications.Select(n => n.RecipientUserId).ToHashSet();
        Assert.Contains(IdentitySeed.Users.ThuHuong.Id, recipients);
        Assert.Contains(IdentitySeed.Users.BaoNgoc.Id, recipients);

        var outbox = await db.Set<OutboxEvent>().AsNoTracking()
            .SingleOrDefaultAsync(e => e.RelatedEntityId == scenario.PeriodId && e.EventType == "ProductionPeriodLocked");
        Assert.NotNull(outbox);
        Assert.Equal("Pending", outbox!.Status);

        var audit = await db.Set<SystemAuditLog>().AsNoTracking()
            .SingleOrDefaultAsync(a => a.EntityId == scenario.PeriodId && a.Action == "LockProductionPeriod");
        Assert.NotNull(audit);
        Assert.Equal(IdentitySeed.Users.QuangHuy.Id, audit!.UserId);
        Assert.Equal(("Unlocked", "Locked"), (audit.StatusBefore, audit.StatusAfter));
    }

    // ---------------------------------------------------------------- Ô nghiệm thu 6: Chỉ kỳ đã khóa mới dùng để lập bảng thanh toán

    [Fact]
    public async Task Only_locked_and_agreed_period_can_be_used_to_create_payment_sheet()
    {
        var scenario = await SeedScenarioWithVolumesAsync("Kỳ lập Bảng thanh toán");
        using var opsStaff = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        using var opsManager = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        var calcRequest = new PaymentSheetCalculationRequest(scenario.Customer.Id, scenario.Contract.Id, scenario.PeriodId);

        // 1. Kỳ chưa đối soát và chưa khóa -> Kế toán lập Bảng thanh toán bị từ chối 400
        using var beforeReconcile = await accountant.PostAsJsonAsync("/api/v1/payment-sheets/preview", calcRequest);
        Assert.Equal(HttpStatusCode.BadRequest, beforeReconcile.StatusCode);

        // 2. Khách hàng đã đồng ý (Agreed) nhưng Trưởng phòng Khai thác chưa khóa kỳ -> vẫn bị từ chối 400 (PAY-02)
        using (var agreeForm = new MultipartFormDataContent
        {
            { new StringContent("Agreed"), "Decision" },
            { new StringContent("Khách hàng đã đồng ý bảng kê."), "Note" },
        })
        {
            using var agreeRes = await opsStaff.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/reconcile-manual", agreeForm);
            Assert.Equal(HttpStatusCode.OK, agreeRes.StatusCode);
        }

        using var agreedButUnlocked = await accountant.PostAsJsonAsync("/api/v1/payment-sheets/preview", calcRequest);
        Assert.Equal(HttpStatusCode.BadRequest, agreedButUnlocked.StatusCode);
        Assert.Contains("chưa được khóa kỳ", await agreedButUnlocked.Content.ReadAsStringAsync());

        // 3. Trưởng phòng Khai thác khóa kỳ -> Kế toán lập Bảng thanh toán thành công 201 Created
        using var lockRes = await opsManager.PostAsync($"/api/v1/production-periods/{scenario.PeriodId}/lock", null);
        Assert.Equal(HttpStatusCode.OK, lockRes.StatusCode);

        using var createSheetMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(calcRequest),
        };
        createSheetMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        using var createSheetRes = await accountant.SendAsync(createSheetMsg);
        Assert.Equal(HttpStatusCode.Created, createSheetRes.StatusCode);
        var createdSheet = (await createSheetRes.Content.ReadFromJsonAsync<PaymentSheetDetail>(WebJson))!;

        // Service1: (15.5 + 10) = 25.5 * 1_000_000 = 25_500_000; Service2: 20 * 500_000 = 10_000_000 -> Subtotal = 35_500_000
        Assert.Equal(35_500_000m, createdSheet.Subtotal);
        Assert.Equal(2, createdSheet.Lines.Count);
    }

    // ---------------------------------------------------------------- Helpers dựng dữ liệu

    private async Task<ReconciliationScenario> SeedScenarioWithVolumesAsync(
        string periodName,
        string initialStatus = ReconciliationStatuses.PendingReconciliation,
        bool seedVolumes = true)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var taxCode = NextTaxCode();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = "KH-" + Guid.NewGuid().ToString("N")[..9].ToUpperInvariant(),
            Name = "Công ty Tiếp vận " + taxCode,
            TaxCode = taxCode,
            Address = "Cảng Cát Lái, TP. Thủ Đức, TP. Hồ Chí Minh",
            Representative = "Nguyễn Văn Đại Diện",
            ContactPerson = "Trần Thị Đối Soát",
            Phone = "0901234567",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var unit = await db.Set<UnitOfMeasure>().FirstOrDefaultAsync(u => u.Name == "Container");
        if (unit is null)
        {
            unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Container" };
            db.Add(unit);
        }

        var tax = new TaxRate
        {
            Id = Guid.NewGuid(),
            Name = "VAT-10-" + Guid.NewGuid().ToString("N")[..6],
            Rate = 0.10m,
        };

        var service1 = new Service
        {
            Id = Guid.NewGuid(),
            // Chỉ dùng chữ số: mã hex nhiều chữ rộng (A, D) bị xuống dòng trong cột "Mã DV" của PDF, test đọc PDF sẽ trượt ngẫu nhiên.
            Code = "DV1-" + taxCode[^8..],
            Name = "Bốc xếp container 20ft",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
            Status = "Active",
        };

        var service2 = new Service
        {
            Id = Guid.NewGuid(),
            Code = "DV2-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            Name = "Lưu bãi container khô",
            ServiceGroupId = CatalogSeed.Groups[1].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
            Status = "Active",
        };

        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = "HD-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            CustomerId = customer.Id,
            Name = "Hợp đồng khai thác cảng " + taxCode,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Status = ContractStatus.Active,
            EffectiveDate = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ExpiryDate = new DateTimeOffset(2027, 12, 31, 0, 0, 0, TimeSpan.Zero),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var priceList = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = "BG-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            CustomerId = customer.Id,
            ContractId = contract.Id,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = 1,
            EffectiveFrom = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            EffectiveTo = new DateTimeOffset(2027, 12, 31, 0, 0, 0, TimeSpan.Zero),
            Status = "Active",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var plLine1 = new PriceListLine
        {
            Id = Guid.NewGuid(),
            PriceListId = priceList.Id,
            ServiceId = service1.Id,
            Unit = "Container",
            UnitPrice = 1_000_000m,
        };

        var plLine2 = new PriceListLine
        {
            Id = Guid.NewGuid(),
            PriceListId = priceList.Id,
            ServiceId = service2.Id,
            Unit = "Container",
            UnitPrice = 500_000m,
        };

        var period = new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = contract.Id,
            PeriodName = periodName,
            PeriodStart = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero),
            PeriodEnd = new DateTimeOffset(2027, 3, 31, 0, 0, 0, TimeSpan.Zero),
            IsLocked = false,
            ReconciliationStatus = initialStatus,
            StatementVersion = initialStatus == ReconciliationStatuses.PendingReconciliation ? 0 : 1,
        };

        db.AddRange(customer, tax, service1, service2, contract, priceList, plLine1, plLine2, period);

        if (seedVolumes)
        {
            db.AddRange(
                new ProductionVolume
                {
                    Id = Guid.NewGuid(),
                    PeriodId = period.Id,
                    ServiceId = service1.Id,
                    OccurrenceDate = new DateTimeOffset(2027, 3, 5, 0, 0, 0, TimeSpan.Zero),
                    Quantity = 15.5m,
                    Unit = "Container",
                    DocumentNumber = "BL-0301",
                    DocumentDate = new DateTimeOffset(2027, 3, 5, 0, 0, 0, TimeSpan.Zero),
                    CreatedBy = IdentitySeed.Users.MinhHoang.Id,
                },
                new ProductionVolume
                {
                    Id = Guid.NewGuid(),
                    PeriodId = period.Id,
                    ServiceId = service1.Id,
                    OccurrenceDate = new DateTimeOffset(2027, 3, 15, 0, 0, 0, TimeSpan.Zero),
                    Quantity = 10m,
                    Unit = "Container",
                    DocumentNumber = "BL-0315",
                    DocumentDate = new DateTimeOffset(2027, 3, 15, 0, 0, 0, TimeSpan.Zero),
                    CreatedBy = IdentitySeed.Users.MinhHoang.Id,
                },
                new ProductionVolume
                {
                    Id = Guid.NewGuid(),
                    PeriodId = period.Id,
                    ServiceId = service2.Id,
                    OccurrenceDate = new DateTimeOffset(2027, 3, 18, 0, 0, 0, TimeSpan.Zero),
                    Quantity = 20m,
                    Unit = "Container",
                    DocumentNumber = "DO-0318",
                    DocumentDate = new DateTimeOffset(2027, 3, 18, 0, 0, 0, TimeSpan.Zero),
                    CreatedBy = IdentitySeed.Users.MinhHoang.Id,
                });
        }

        await db.SaveChangesAsync();
        return new ReconciliationScenario(customer, contract, service1, service2, priceList.Id, period.Id);
    }

    private static string NextTaxCode()
    {
        var next = Interlocked.Increment(ref _taxSeq);
        return $"0{(next % 900_000_000L) + 100_000_000L:D9}";
    }

    private async Task<(string Email, Guid AccountId)> CreateActivePortalAccountAsync(string taxCode)
    {
        var client = api.CreateClient();
        var email = $"portal-recon-{Guid.NewGuid():N}@customer.example.com";
        var registerRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: email,
                Password: PortalPassword,
                ConfirmPassword: PortalPassword,
                CompanyName: "Công ty Khách hàng Đối Soát",
                TaxCode: taxCode,
                Phone: "0909123456",
                ContactName: "Đại diện Đối Soát"));
        Assert.Equal(HttpStatusCode.Created, registerRes.StatusCode);
        var registered = (await registerRes.Content.ReadFromJsonAsync<PortalRegisterResponse>(WebJson))!;
        var token = ExtractToken(registered.ActivationUrl!);
        var activateRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(token));
        Assert.Equal(HttpStatusCode.OK, activateRes.StatusCode);
        return (email, registered.Id);
    }

    private async Task<HttpClient> LoginPortalClientAsync(string email)
    {
        var client = api.CreateClient();
        var loginRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(email, PortalPassword));
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var login = (await loginRes.Content.ReadFromJsonAsync<CustomerLoginResponse>(WebJson))!;
        var authed = api.CreateClient();
        authed.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return authed;
    }

    private static string ExtractToken(string activationUrl)
    {
        const string marker = "token=";
        var idx = activationUrl.IndexOf(marker, StringComparison.Ordinal);
        return Uri.UnescapeDataString(activationUrl[(idx + marker.Length)..]);
    }
}
