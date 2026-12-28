using Microsoft.EntityFrameworkCore;

namespace Qtkd.Api.Shared;

/// <summary>
/// Tiện ích tách thực thể khỏi <see cref="Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker"/>
/// trước khi giữ khóa dòng <c>SELECT ... FOR UPDATE</c>, đảm bảo EF Core luôn nạp lại trạng thái mới nhất sau khi chờ khóa.
/// </summary>
public static class DbContextRowLockExtensions
{
    public static void DetachTracked<TEntity>(this AppDbContext db, Func<TEntity, bool> predicate)
        where TEntity : class
    {
        foreach (var entry in db.ChangeTracker.Entries<TEntity>().Where(e => predicate(e.Entity)).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }
}
