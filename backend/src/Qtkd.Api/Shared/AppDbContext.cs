using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Shared;

/// <summary>
/// DbContext duy nhất của ứng dụng (ADR 0001). Mỗi module tự khai báo cấu hình bảng của mình
/// bằng các lớp IEntityTypeConfiguration đặt trong thư mục module.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Department> Departments => Set<Department>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
