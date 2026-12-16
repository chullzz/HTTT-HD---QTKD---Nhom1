using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.System;

/// <summary>
/// Nạp 24 Thông báo (<see cref="Notification"/>) mẫu cho cả nhân viên nội bộ (16) và Tài khoản khách hàng (8)
/// ở môi trường Development (TASK-82).
/// </summary>
public sealed class NotificationDevSeed(
    AppDbContext db,
    TimeProvider clock,
    ILogger<NotificationDevSeed> logger) : IDevBusinessSeeder
{
    public int Order => 90;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (await db.Set<Notification>().AnyAsync(cancellationToken))
        {
            logger.LogInformation("Bỏ qua seed bảng notifications vì đã có dữ liệu.");
            return;
        }

        var now = clock.GetUtcNow();

        var existingAccountIds = await db.Set<CustomerAccount>().AsNoTracking()
            .Where(a => CustomerPortalDevSeed.AllIds.Contains(a.Id))
            .Select(a => a.Id)
            .ToHashSetAsync(cancellationToken);

        var specs = new (
            Guid? UserId,
            Guid? CustomerAccountId,
            string Title,
            string Message,
            string Type,
            string? EntityType,
            Guid? EntityId,
            bool IsRead,
            int HoursAgo)[]
        {
            // 16 Thông báo cho nhân viên nội bộ (Kinh doanh, Pháp chế, Ban Giám đốc, Khai thác, Kế toán)
            (IdentitySeed.Users.MinhAnh.Id, null, "Yêu cầu đăng ký dịch vụ mới YC-2025-0001", "Công ty TNHH Logistics Phương Đông vừa gửi yêu cầu đăng ký dịch vụ công khai.", "ServiceRegistration", "CustomerRequest", CustomerRequestDevSeed.AllIds[0], false, 48),
            (IdentitySeed.Users.VanBinh.Id, null, "Yêu cầu đăng ký dịch vụ mới YC-2025-0002", "Công ty CP XNK Nông sản Tây Nguyên vừa gửi yêu cầu thuê kho ngoại quan và container lạnh.", "ServiceRegistration", "CustomerRequest", CustomerRequestDevSeed.AllIds[1], false, 24),
            (IdentitySeed.Users.MinhAnh.Id, null, "Khách hàng gửi phản hồi Hợp đồng HD-2025-0012", "Viconship vừa gửi phản hồi đề nghị bổ sung điều khoản miễn lưu bãi 5 ngày đầu.", "DocumentFeedback", "Contract", ContractDevSeed.ApprovedContract2Id, false, 20),
            (IdentitySeed.Users.MinhAnh.Id, null, "Đề nghị thay đổi hợp đồng HD-2025-0011", "Sotrans gửi đề nghị điều chỉnh điều khoản thanh toán lên 20 ngày làm việc.", "ContractChange", "Contract", ContractDevSeed.ActiveContract4Id, false, 18),
            (IdentitySeed.Users.QuocMinh.Id, null, "Hồ sơ chờ thẩm định pháp lý: HD-2025-0002", "Hợp đồng vận chuyển tuyến cảng - ICD Long Bình đang chờ Phòng Pháp chế xử lý.", "ApprovalPending", "Contract", ContractDevSeed.PendingApprovalContractId, false, 72),
            (IdentitySeed.Users.ThiTrang.Id, null, "Hồ sơ chờ thẩm định pháp lý: HD-2025-0015", "Hợp đồng xếp dỡ hàng siêu trường siêu trọng Sotrans đang chờ thẩm định bước 1.", "ApprovalPending", "Contract", ContractDevSeed.PendingLegalContract2Id, false, 40),
            (IdentitySeed.Users.QuocMinh.Id, null, "Phụ lục chờ thẩm định: HD-2025-0006-PL02", "Phụ lục 02 gia hạn Hợp đồng Tân Cảng đang chờ Phòng Pháp chế duyệt.", "ApprovalPending", "Addendum", ContractDevSeed.PendingAddendumId, false, 16),
            (IdentitySeed.Users.DucHung.Id, null, "Hợp đồng chờ Ban Giám đốc phê duyệt: HD-2025-0014", "Pháp chế đã hoàn tất thẩm định Hợp đồng thuê xe nâng Gemadept, chuyển Ban Giám đốc.", "ApprovalPending", "Contract", ContractDevSeed.PendingDirectorContractId, false, 30),
            (IdentitySeed.Users.DucHung.Id, null, "Bảng giá gia hạn chờ phê duyệt: BG-2025-0009", "Bảng giá gia hạn v3 của Tân Cảng đang chờ Ban Giám đốc phê duyệt.", "ApprovalPending", "PriceList", PricingDevSeed.PendingPriceList1Id, false, 22),
            (IdentitySeed.Users.DucHung.Id, null, "Bảng giá phụ lục chờ phê duyệt: BG-2025-0010", "Bảng giá bổ sung xe nâng bãi Hải An theo Phụ lục PL01 đang chờ phê duyệt.", "ApprovalPending", "PriceList", PricingDevSeed.PendingPriceList2Id, false, 26),
            (IdentitySeed.Users.VanBinh.Id, null, "Hợp đồng bị yêu cầu sửa: HD-2025-0003", "Phòng Pháp chế đã trả về HD-2025-0003 kèm góp ý bổ sung điều khoản phạt chậm thanh toán.", "ApprovalRevision", "Contract", ContractDevSeed.RevisionRequestedContractId, true, 140),
            (IdentitySeed.Users.MinhAnh.Id, null, "Bảng giá bị yêu cầu sửa: BG-2025-0011", "Ban Giám đốc yêu cầu điều chỉnh đơn giá thuê xe nâng tăng tối thiểu 10%.", "ApprovalRevision", "PriceList", PricingDevSeed.RevisionPriceList1Id, true, 96),
            (IdentitySeed.Users.ThuHa.Id, null, "Phiên ký điện tử HD-2025-0006 đang chờ Khách hàng", "Ban Giám đốc đã ký số thành công, hệ thống đang chờ đại diện Tân Cảng ký lượt 2.", "EsignStatus", "EsignSession", EsignDevSeed.SigningSessionId, true, 180),
            (IdentitySeed.Users.MinhHoang.Id, null, "Chênh lệch đối soát kỳ sản lượng T0 (Hải An)", "Hải An đề nghị kiểm tra lại số lượt vận chuyển trên vận đơn BL-HA-2025-0304.", "ProductionDisputed", "Contract", ContractDevSeed.ActiveContract2Id, false, 36),
            (IdentitySeed.Users.ThuHuong.Id, null, "Tân Cảng thanh toán đợt 1 cho TT-2025-0002", "Đã ghi nhận chuyển khoản 60% giá trị Bảng thanh toán TT-2025-0002.", "PaymentReceived", "PaymentSheet", BillingDevSeed.Sheet2Id, true, 120),
            (IdentitySeed.Users.BaoNgoc.Id, null, "Cảnh báo công nợ quá hạn: TT-2025-0004 (Hải An)", "Bảng thanh toán TT-2025-0004 của Hải An đã quá hạn thanh toán 11 ngày.", "ReceivableOverdue", "PaymentSheet", BillingDevSeed.Sheet4Id, false, 12),

            // 8 Thông báo cho Tài khoản Cổng khách hàng
            (null, CustomerPortalDevSeed.TanCangAccountId, "Mời ký điện tử Hợp đồng HD-2025-0006", "Ban Giám đốc Công ty ABC đã hoàn tất ký số. Vui lòng đăng nhập Cổng khách hàng để ký lượt 2.", "EsignPendingCustomer", "EsignSession", EsignDevSeed.SigningSessionId, false, 180),
            (null, CustomerPortalDevSeed.TanCangAccountId, "Phát hành Bảng thanh toán TT-2025-0002", "Bảng thanh toán kỳ sản lượng T-1 đã được phát hành. Hạn thanh toán còn 5 ngày.", "PaymentSheetPublished", "PaymentSheet", BillingDevSeed.Sheet2Id, true, 240),
            (null, CustomerPortalDevSeed.HaiAnAccountId, "Mời xác nhận Hợp đồng HD-2025-0005 trước khi ký", "Hợp đồng HD-2025-0005 đã được phê duyệt. Vui lòng kiểm tra và xác nhận trong vòng 5 ngày.", "ContractPendingConfirmation", "Contract", ContractDevSeed.ApprovedContractId, false, 3),
            (null, CustomerPortalDevSeed.HaiAnAccountId, "Mời xác nhận Phụ lục HD-2025-0009-PL01", "Phụ lục bổ sung dịch vụ xe nâng bãi đã được phê duyệt, chờ Quý khách xác nhận.", "ContractPendingConfirmation", "Addendum", ContractDevSeed.ApprovedAddendumId, false, 6),
            (null, CustomerPortalDevSeed.HaiAnAccountId, "Nhắc thanh toán công nợ quá hạn TT-2025-0004", "Bảng thanh toán kỳ sản lượng T-1 đã quá hạn thanh toán. Vui lòng đối chiếu và hoàn tất thanh toán.", "ReceivableOverdue", "PaymentSheet", BillingDevSeed.Sheet4Id, false, 12),
            (null, CustomerPortalDevSeed.GemadeptAccountId, "Bảng thanh toán TT-2025-0005 đã ghi nhận thanh toán 50%", "Công ty ABC đã ghi nhận đợt thanh toán 50% cho kỳ sản lượng T-1.", "PaymentReceived", "PaymentSheet", BillingDevSeed.Sheet5Id, true, 160),
            (null, CustomerPortalDevSeed.SotransAccountId, "Phát hành Bảng thanh toán TT-2025-0006", "Bảng thanh toán kho ngoại quan kỳ T-1 đã phát hành, hạn thanh toán còn 10 ngày.", "PaymentSheetPublished", "PaymentSheet", BillingDevSeed.Sheet6Id, false, 72),
            (null, CustomerPortalDevSeed.TransimexAccountId, "Mời ký điện tử Hợp đồng HD-2025-0013", "Ban Giám đốc Công ty ABC đã ký số Hợp đồng kho lạnh. Mời đại diện Transimex ký lượt 2.", "EsignPendingCustomer", "EsignSession", EsignDevSeed.SigningContract3ApprovedSessionId, false, 6),
        };

        var rows = new List<Notification>();
        var skipped = 0;
        var seq = 1;

        foreach (var s in specs)
        {
            if (s.CustomerAccountId is { } accId && !existingAccountIds.Contains(accId))
            {
                skipped++;
                continue;
            }

            var createdAt = now.AddHours(-s.HoursAgo);
            rows.Add(new Notification
            {
                Id = Guid.Parse($"91000000-0000-0000-0000-{seq++:000000000000}"),
                RecipientUserId = s.UserId,
                RecipientCustomerAccountId = s.CustomerAccountId,
                Title = s.Title,
                Message = s.Message,
                NotificationType = s.Type,
                RelatedEntityType = s.EntityType,
                RelatedEntityId = s.EntityId,
                IsRead = s.IsRead,
                ReadAt = s.IsRead ? createdAt.AddHours(2) : null,
                CreatedAt = createdAt,
            });
        }

        if (skipped > 0)
        {
            logger.LogWarning(
                "Bỏ qua {SkippedCount} bản ghi notifications vì thiếu Tài khoản khách hàng mẫu tương ứng.",
                skipped);
        }

        if (rows.Count > 0)
        {
            db.AddRange(rows);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
