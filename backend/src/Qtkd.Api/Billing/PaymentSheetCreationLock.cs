using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Billing;

/// <summary>
/// Khóa tuần tự (advisory lock) dùng chung cho mọi thao tác không được chạy song song với lập Bảng thanh toán:
/// lập bảng (UC-38), lập Hồ sơ điều chỉnh / hủy (UC-43) và Điều chỉnh sản lượng sau khóa kỳ (UC-46).
/// </summary>
public static class PaymentSheetCreationLock
{
    private const long Key = 380038;

    /// <summary>Giữ khóa tới khi transaction hiện tại kết thúc; phải gọi bên trong transaction.</summary>
    public static Task AcquireAsync(AppDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({Key})", ct);
}
