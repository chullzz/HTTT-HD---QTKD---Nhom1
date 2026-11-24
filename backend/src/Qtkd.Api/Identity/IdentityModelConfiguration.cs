using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Qtkd.Api.Identity;

public class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("departments");
        builder.Property(d => d.Code).HasMaxLength(50);
        builder.Property(d => d.Name).HasMaxLength(200);
        builder.HasIndex(d => d.Code).IsUnique();
        builder.HasData(IdentitySeed.Departments.All);
    }
}

public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");
        builder.Property(r => r.Code).HasMaxLength(50);
        builder.Property(r => r.Name).HasMaxLength(200);
        builder.Property(r => r.Permissions)
            .HasColumnType("jsonb")
            .HasConversion(
                codes => JsonSerializer.Serialize(codes, (JsonSerializerOptions?)null),
                json => Permissions.ReadStoredCodes(json),
                new ValueComparer<string[]?>(
                    (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
                    codes => codes == null ? 0 : codes.Aggregate(0, (hash, code) => HashCode.Combine(hash, code)),
                    codes => codes == null ? null : codes.ToArray()));
        builder.HasIndex(r => r.Code).IsUnique();
        builder.HasData(IdentitySeed.Roles.All);
    }
}

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.Property(u => u.FullName).HasMaxLength(200);
        builder.Property(u => u.Email).HasMaxLength(256);
        builder.Property(u => u.Username).HasMaxLength(50);
        builder.Property(u => u.Status).HasMaxLength(20).HasDefaultValue("Active");
        builder.Property(u => u.JobTitle).HasMaxLength(50);
        builder.HasIndex(u => u.Email).IsUnique();
        // UC-08: Tên đăng nhập không trùng. Tài khoản chưa có Tên đăng nhập (NULL) không bị chỉ mục duy nhất chặn
        // vì PostgreSQL cho phép nhiều giá trị NULL trên cột unique.
        builder.HasIndex(u => u.Username).IsUnique();
        builder.HasOne(u => u.Department).WithMany().HasForeignKey(u => u.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(u => u.Role).WithMany().HasForeignKey(u => u.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasData(IdentitySeed.Users.All);
    }
}
