using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

public static class UserRowLock
{
    /// <summary>
    /// Khóa dòng Người dùng tới hết transaction hiện tại. Đăng nhập, làm mới phiên, Khóa và Đặt lại mật khẩu cùng
    /// lấy khóa này nên một Phiên mới không thể lọt qua lần thu hồi đang chạy.
    /// </summary>
    internal static Task LockUserRowAsync(this AppDbContext db, Guid userId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM users WHERE id = {userId} FOR UPDATE", ct);
}
