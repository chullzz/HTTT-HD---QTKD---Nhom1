using Microsoft.EntityFrameworkCore;

namespace Qtkd.Api.Shared;

/// <summary>
/// DbContext duy nhất của ứng dụng (ADR 0001).
///
/// Thêm bảng cho một module KHÔNG cần sửa file này:
/// 1. Viết lớp <c>IEntityTypeConfiguration&lt;T&gt;</c> trong thư mục module; dòng ApplyConfigurationsFromAssembly
///    bên dưới tự tìm thấy nó.
///    Trong đó đặt tên bảng số nhiều bằng <c>builder.ToTable("customers")</c>; tên cột tự thành snake_case.
/// 2. Truy vấn bằng <c>db.Set&lt;T&gt;()</c> thay vì khai báo thuộc tính DbSet ở đây.
/// Nhờ vậy các PR thêm module khác nhau không cùng sửa một file (TASK-01.4).
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
