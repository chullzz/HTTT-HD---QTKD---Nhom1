using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

/// <summary>
/// Khóa chống gửi trùng (Idempotency-Key) cho các thao tác ghi trên Cổng khách hàng (UC-53, UC-54, mục 5.5).
/// Ràng buộc duy nhất theo cặp (CustomerAccountId, IdempotencyKey) kèm RequestHash (SHA-256)
/// để replay an toàn khi retry cùng payload và từ chối 409 khi tái sử dụng khóa cho payload khác.
/// </summary>
public class CustomerPortalIdempotencyKey
{
    public Guid Id { get; set; }
    public Guid CustomerAccountId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string ActionType { get; set; }
    public required string RequestHash { get; set; }
    public int StatusCode { get; set; }
    public required string ResponseJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class CustomerPortalIdempotencyKeyConfiguration : IEntityTypeConfiguration<CustomerPortalIdempotencyKey>
{
    public void Configure(EntityTypeBuilder<CustomerPortalIdempotencyKey> builder)
    {
        builder.ToTable("customer_portal_idempotency_keys");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ActionType).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ResponseJson).HasColumnType("jsonb").IsRequired();

        builder.HasIndex(x => new { x.CustomerAccountId, x.IdempotencyKey }).IsUnique();

        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(x => x.CustomerAccountId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
