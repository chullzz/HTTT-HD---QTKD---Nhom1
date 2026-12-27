using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;

namespace Qtkd.Api.Operations;

public class ProductionPeriodConfiguration : IEntityTypeConfiguration<ProductionPeriod>
{
    public void Configure(EntityTypeBuilder<ProductionPeriod> builder)
    {
        builder.ToTable("production_periods");
        builder.HasKey(pp => pp.Id);
        builder.Property(pp => pp.PeriodName).HasMaxLength(100).IsRequired();
        builder.Property(pp => pp.ReconciliationStatus).HasMaxLength(50).HasDefaultValue("PendingReconciliation");
        builder.Property(pp => pp.StatementVersion).HasDefaultValue(0);
        builder.Property(pp => pp.StatementAttachments).HasColumnType("jsonb").HasDefaultValue("[]");
        builder.Property(pp => pp.ReconciliationAttachments).HasColumnType("jsonb").HasDefaultValue("[]");
        builder.Property(pp => pp.ReconciliationLog).HasColumnType("jsonb").HasDefaultValue("[]");
        builder.Property(pp => pp.Warnings).HasColumnType("jsonb").HasDefaultValue("[]");

        builder.HasOne<Contract>()
            .WithMany()
            .HasForeignKey(pp => pp.ContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(pp => pp.LockedBy)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(pp => new { pp.ContractId, pp.PeriodStart, pp.PeriodEnd }).IsUnique();
        builder.HasIndex(pp => new { pp.ReconciliationStatus, pp.IsLocked });
        builder.HasIndex(pp => new { pp.ContractId, pp.IsLocked, pp.ReconciliationStatus });
    }
}

public class ProductionEntryRequestConfiguration : IEntityTypeConfiguration<ProductionEntryRequest>
{
    public void Configure(EntityTypeBuilder<ProductionEntryRequest> builder)
    {
        builder.ToTable("production_entry_requests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Kind).HasMaxLength(20).IsRequired();
        builder.Property(r => r.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(r => r.ResultJson).HasColumnType("jsonb").IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(r => r.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.CreatedBy, r.IdempotencyKey }).IsUnique();
    }
}

public class ProductionVolumeConfiguration : IEntityTypeConfiguration<ProductionVolume>
{
    public void Configure(EntityTypeBuilder<ProductionVolume> builder)
    {
        builder.ToTable("production_volumes", t =>
        {
            t.HasCheckConstraint("chk_production_volumes_quantity", "quantity >= 0");
        });

        builder.HasKey(pv => pv.Id);
        builder.Property(pv => pv.Quantity).HasPrecision(18, 4);
        builder.Property(pv => pv.PreviousQuantity).HasPrecision(18, 4);
        builder.Property(pv => pv.Unit).HasMaxLength(30).IsRequired();
        builder.Property(pv => pv.DocumentNumber).HasMaxLength(100);
        builder.Property(pv => pv.Attachments).HasColumnType("jsonb").HasDefaultValue("[]");

        builder.HasOne<ProductionPeriod>()
            .WithMany()
            .HasForeignKey(pv => pv.PeriodId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Service>()
            .WithMany()
            .HasForeignKey(pv => pv.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(pv => pv.AdjustedBy)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(pv => pv.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(pv => new { pv.PeriodId, pv.OccurrenceDate, pv.CreatedAt });
        builder.HasIndex(pv => new { pv.PeriodId, pv.ServiceId });
        builder.HasIndex(pv => pv.DocumentNumber).HasFilter("document_number IS NOT NULL");
    }
}
