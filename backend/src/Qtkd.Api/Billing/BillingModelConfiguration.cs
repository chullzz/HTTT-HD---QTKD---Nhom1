using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;

namespace Qtkd.Api.Billing;

public class PaymentSheetConfiguration : IEntityTypeConfiguration<PaymentSheet>
{
    public void Configure(EntityTypeBuilder<PaymentSheet> builder)
    {
        builder.ToTable("payment_sheets", t =>
        {
            t.HasCheckConstraint("chk_payment_sheets_totals", "subtotal >= 0 AND total_tax >= 0 AND grand_total >= 0");
            t.HasCheckConstraint("chk_payment_sheets_version", "version >= 1");
        });

        builder.HasKey(ps => ps.Id);
        builder.Property(ps => ps.Code).HasMaxLength(50).IsRequired();
        builder.HasIndex(ps => ps.Code).IsUnique();

        builder.Property(ps => ps.Subtotal).HasPrecision(18, 2);
        builder.Property(ps => ps.TotalTax).HasPrecision(18, 2);
        builder.Property(ps => ps.GrandTotal).HasPrecision(18, 2);
        builder.Property(ps => ps.Status).HasMaxLength(30).HasDefaultValue("Draft");
        builder.Property(ps => ps.AdjustmentKind).HasMaxLength(20);
        builder.Property(ps => ps.AdjustmentReason).HasMaxLength(1000);
        builder.Property(ps => ps.Attachments).HasColumnType("jsonb").HasDefaultValue("[]");
        builder.Property(ps => ps.Version).IsConcurrencyToken().HasDefaultValue(1);
        builder.Property(ps => ps.CreateRequestHash).HasMaxLength(64);
        builder.HasIndex(ps => new { ps.CreatedBy, ps.CreateKey }).IsUnique();
        builder.HasIndex(ps => ps.PeriodId).IsUnique().HasFilter("is_adjustment = false");
        builder.HasIndex(ps => ps.OriginalPaymentSheetId);
        builder.HasIndex(ps => ps.OriginalPaymentSheetId, "OpenAdjustmentPerOriginal")
            .HasDatabaseName("ix_payment_sheets_open_adjustment_per_original")
            .IsUnique()
            .HasFilter("is_adjustment = true AND original_payment_sheet_id IS NOT NULL AND status NOT IN ('SigningComplete', 'Published', 'Expired', 'Rejected')");
        builder.HasIndex(ps => new { ps.CustomerId, ps.Status, ps.CreatedAt });
        builder.HasIndex(ps => new { ps.ContractId, ps.Status });
        builder.HasIndex(ps => ps.CreatedAt);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(ps => ps.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Contract>()
            .WithMany()
            .HasForeignKey(ps => ps.ContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductionPeriod>()
            .WithMany()
            .HasForeignKey(ps => ps.PeriodId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<DocumentType>()
            .WithMany()
            .HasForeignKey(ps => ps.DocumentTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PaymentSheet>()
            .WithMany()
            .HasForeignKey(ps => ps.OriginalPaymentSheetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(ps => ps.AssignedTo)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(ps => ps.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentSheetLineConfiguration : IEntityTypeConfiguration<PaymentSheetLine>
{
    public void Configure(EntityTypeBuilder<PaymentSheetLine> builder)
    {
        builder.ToTable("payment_sheet_lines", t =>
        {
            t.HasCheckConstraint("chk_payment_sheet_lines_amounts", "quantity >= 0 AND unit_price >= 0 AND line_total >= 0 AND tax_amount >= 0");
        });

        builder.HasKey(psl => psl.Id);
        builder.Property(psl => psl.Unit).HasMaxLength(30).IsRequired();
        builder.Property(psl => psl.Quantity).HasPrecision(18, 4);
        builder.Property(psl => psl.UnitPrice).HasPrecision(18, 2);
        builder.Property(psl => psl.LineTotal).HasPrecision(18, 2);
        builder.Property(psl => psl.TaxRate).HasPrecision(5, 4);
        builder.Property(psl => psl.TaxAmount).HasPrecision(18, 2);

        builder.HasOne<PaymentSheet>()
            .WithMany()
            .HasForeignKey(psl => psl.PaymentSheetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Service>()
            .WithMany()
            .HasForeignKey(psl => psl.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PriceList>()
            .WithMany()
            .HasForeignKey(psl => psl.PriceListId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(psl => new { psl.PaymentSheetId, psl.ServiceId, psl.PriceListId }).IsUnique();
        builder.HasIndex(psl => new { psl.PriceListId, psl.ServiceId });
    }
}

public class ReceivableConfiguration : IEntityTypeConfiguration<Receivable>
{
    public void Configure(EntityTypeBuilder<Receivable> builder)
    {
        builder.ToTable("receivables", t =>
        {
            t.HasCheckConstraint("chk_receivables_amounts", "total_amount >= 0 AND paid_amount >= 0 AND remaining_amount >= 0");
            t.HasCheckConstraint("chk_receivables_balance", "total_amount = paid_amount + remaining_amount");
        });

        builder.HasKey(r => r.Id);
        builder.Property(r => r.TotalAmount).HasPrecision(18, 2);
        builder.Property(r => r.PaidAmount).HasPrecision(18, 2);
        builder.Property(r => r.RemainingAmount).HasPrecision(18, 2);
        builder.Property(r => r.Status).HasMaxLength(30).HasDefaultValue("Outstanding");
        builder.Property(r => r.PaymentRecords).HasColumnType("jsonb").HasDefaultValue("[]");

        builder.HasOne<PaymentSheet>()
            .WithOne()
            .HasForeignKey<Receivable>(r => r.PaymentSheetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(r => r.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.CustomerId, r.DueDate });
        builder.HasIndex(r => new { r.Status, r.DueDate });
        builder.HasIndex(r => r.DueDate, "UnpaidReceivablesByDueDate")
            .HasDatabaseName("ix_receivables_unpaid_due_date")
            .HasFilter("remaining_amount > 0");
    }
}
