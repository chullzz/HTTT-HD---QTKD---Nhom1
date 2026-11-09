using AbcLogistics.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AbcLogistics.Persistence.Configurations;

// ============================================================
// 6. CẤU HÌNH SẢN LƯỢNG THỰC TẾ
// ============================================================

public class ProductionPeriodConfiguration : IEntityTypeConfiguration<ProductionPeriod>
{
    public void Configure(EntityTypeBuilder<ProductionPeriod> builder)
    {
        builder.ToTable("production_periods", t =>
        {
            t.HasCheckConstraint("chk_prod_periods_dates", "period_start <= period_end");
            t.HasCheckConstraint("chk_prod_periods_recon_status", "reconciliation_status IN ('PendingReconciliation', 'WaitingCustomer', 'CustomerAgreed', 'CustomerDisputed', 'PendingReReconciliation')");
        });

        builder.HasKey(pp => pp.Id).HasName("pk_production_periods");
        builder.Property(pp => pp.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(pp => pp.ContractId).HasColumnName("contract_id").IsRequired();

        builder.Property(pp => pp.PeriodName)
            .HasColumnName("period_name")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(pp => pp.PeriodStart)
            .HasColumnName("period_start")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(pp => pp.PeriodEnd)
            .HasColumnName("period_end")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(pp => pp.IsLocked)
            .HasColumnName("is_locked")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(pp => pp.LockedBy).HasColumnName("locked_by");

        builder.Property(pp => pp.LockedAt)
            .HasColumnName("locked_at")
            .HasColumnType("timestamptz");

        builder.Property(pp => pp.ReconciliationStatus)
            .HasColumnName("reconciliation_status")
            .HasMaxLength(30)
            .HasDefaultValue("PendingReconciliation")
            .IsRequired();

        builder.Property(pp => pp.ReconciliationLog)
            .HasColumnName("reconciliation_log")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(pp => pp.Warnings)
            .HasColumnName("warnings")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(pp => pp.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(pp => pp.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // Indexes
        builder.HasIndex(pp => new { pp.ContractId, pp.PeriodName })
            .IsUnique()
            .HasDatabaseName("uq_prod_periods_contract_period");

        builder.HasIndex(pp => new { pp.ContractId, pp.IsLocked })
            .HasDatabaseName("idx_prod_periods_unlocked");

        // Relationships
        builder.HasOne(pp => pp.Contract)
            .WithMany(c => c.ProductionPeriods)
            .HasForeignKey(pp => pp.ContractId)
            .HasConstraintName("fk_prod_periods_contracts")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pp => pp.LockedByUser)
            .WithMany()
            .HasForeignKey(pp => pp.LockedBy)
            .HasConstraintName("fk_prod_periods_locked_by")
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public class ProductionVolumeConfiguration : IEntityTypeConfiguration<ProductionVolume>
{
    public void Configure(EntityTypeBuilder<ProductionVolume> builder)
    {
        builder.ToTable("production_volumes", t =>
        {
            t.HasCheckConstraint("chk_prod_volumes_quantity", "quantity > 0");
        });

        builder.HasKey(pv => pv.Id).HasName("pk_production_volumes");
        builder.Property(pv => pv.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(pv => pv.PeriodId).HasColumnName("period_id").IsRequired();
        builder.Property(pv => pv.ServiceId).HasColumnName("service_id").IsRequired();

        builder.Property(pv => pv.OccurrenceDate)
            .HasColumnName("occurrence_date")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(pv => pv.Quantity)
            .HasColumnName("quantity")
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(pv => pv.Unit)
            .HasColumnName("unit")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(pv => pv.DocumentNumber)
            .HasColumnName("document_number")
            .HasMaxLength(50);

        builder.Property(pv => pv.DocumentDate)
            .HasColumnName("document_date")
            .HasColumnType("timestamptz");

        builder.Property(pv => pv.AdjustmentReason)
            .HasColumnName("adjustment_reason")
            .HasColumnType("text");

        builder.Property(pv => pv.PreviousQuantity)
            .HasColumnName("previous_quantity")
            .HasPrecision(18, 3);

        builder.Property(pv => pv.AdjustedBy).HasColumnName("adjusted_by");

        builder.Property(pv => pv.AdjustedAt)
            .HasColumnName("adjusted_at")
            .HasColumnType("timestamptz");

        builder.Property(pv => pv.Attachments)
            .HasColumnName("attachments")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(pv => pv.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(pv => pv.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        // Indexes
        builder.HasIndex(pv => pv.PeriodId).HasDatabaseName("idx_prod_volumes_period");
        builder.HasIndex(pv => new { pv.PeriodId, pv.ServiceId, pv.OccurrenceDate }).HasDatabaseName("idx_prod_volumes_lookup");

        // Relationships
        builder.HasOne(pv => pv.Period)
            .WithMany(p => p.ProductionVolumes)
            .HasForeignKey(pv => pv.PeriodId)
            .HasConstraintName("fk_prod_volumes_production_periods")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(pv => pv.Service)
            .WithMany(s => s.ProductionVolumes)
            .HasForeignKey(pv => pv.ServiceId)
            .HasConstraintName("fk_prod_volumes_services")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pv => pv.Adjuster)
            .WithMany()
            .HasForeignKey(pv => pv.AdjustedBy)
            .HasConstraintName("fk_prod_volumes_adjusted_by")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(pv => pv.Creator)
            .WithMany(u => u.CreatedProductionVolumes)
            .HasForeignKey(pv => pv.CreatedBy)
            .HasConstraintName("fk_prod_volumes_creator")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// ============================================================
// 7. CẤU HÌNH BẢNG THANH TOÁN (HỢP NHẤT ĐIỀU CHỈNH)
// ============================================================

public class PaymentSheetConfiguration : IEntityTypeConfiguration<PaymentSheet>
{
    public void Configure(EntityTypeBuilder<PaymentSheet> builder)
    {
        builder.ToTable("payment_sheets", t =>
        {
            t.HasCheckConstraint("chk_payment_sheets_amounts", "subtotal >= 0 AND total_tax >= 0 AND grand_total >= 0");
            t.HasCheckConstraint("chk_payment_sheets_version", "version >= 1");
            t.HasCheckConstraint("chk_payment_sheets_status", "status IN ('Draft', 'WaitingCustomer', 'CustomerAgreed', 'CustomerDisputed', 'Reconciled', 'UnderReview', 'RequestEdit', 'Approved', 'SigningComplete', 'Published', 'Expired')");
        });

        builder.HasKey(ps => ps.Id).HasName("pk_payment_sheets");
        builder.Property(ps => ps.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(ps => ps.PaymentSheetNumber)
            .HasColumnName("payment_sheet_number")
            .HasMaxLength(50)
            .IsRequired();

        builder.HasIndex(ps => ps.PaymentSheetNumber)
            .IsUnique()
            .HasDatabaseName("uq_payment_sheets_payment_sheet_number");

        builder.Property(ps => ps.CustomerId).HasColumnName("customer_id").IsRequired();
        builder.Property(ps => ps.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(ps => ps.PeriodId).HasColumnName("period_id").IsRequired();
        builder.Property(ps => ps.PriceListId).HasColumnName("price_list_id").IsRequired();
        builder.Property(ps => ps.DocumentTypeId).HasColumnName("document_type_id").IsRequired();

        builder.Property(ps => ps.IsAdjustment)
            .HasColumnName("is_adjustment")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(ps => ps.OriginalPaymentSheetId).HasColumnName("original_payment_sheet_id");

        builder.Property(ps => ps.Subtotal)
            .HasColumnName("subtotal")
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(ps => ps.TotalTax)
            .HasColumnName("total_tax")
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(ps => ps.GrandTotal)
            .HasColumnName("grand_total")
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(ps => ps.Status)
            .HasColumnName("status")
            .HasMaxLength(30)
            .HasDefaultValue("Draft")
            .IsRequired();

        builder.Property(ps => ps.ReconciliationStatus)
            .HasColumnName("reconciliation_status")
            .HasMaxLength(30);

        builder.Property(ps => ps.EditReason)
            .HasColumnName("edit_reason")
            .HasColumnType("text");

        builder.Property(ps => ps.AssignedTo).HasColumnName("assigned_to");

        builder.Property(ps => ps.Attachments)
            .HasColumnName("attachments")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(ps => ps.Version)
            .HasColumnName("version")
            .HasDefaultValue(1)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(ps => ps.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(ps => ps.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(ps => ps.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // Indexes
        builder.HasIndex(ps => ps.CustomerId).HasDatabaseName("idx_payment_sheets_customer");
        builder.HasIndex(ps => ps.Status).HasDatabaseName("idx_payment_sheets_status");
        builder.HasIndex(ps => new { ps.ContractId, ps.PeriodId }).HasDatabaseName("idx_payment_sheets_contract_period");

        // Partial unique index cho bảng thanh toán gốc (PAY-01)
        builder.HasIndex(ps => new { ps.ContractId, ps.PeriodId })
            .IsUnique()
            .HasFilter("is_adjustment = false")
            .HasDatabaseName("uq_payment_sheets_original_period");

        // Relationships
        builder.HasOne(ps => ps.Customer)
            .WithMany(c => c.PaymentSheets)
            .HasForeignKey(ps => ps.CustomerId)
            .HasConstraintName("fk_payment_sheets_customers")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ps => ps.Contract)
            .WithMany(c => c.PaymentSheets)
            .HasForeignKey(ps => ps.ContractId)
            .HasConstraintName("fk_payment_sheets_contracts")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ps => ps.Period)
            .WithMany(p => p.PaymentSheets)
            .HasForeignKey(ps => ps.PeriodId)
            .HasConstraintName("fk_payment_sheets_production_periods")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ps => ps.PriceList)
            .WithMany(pl => pl.PaymentSheets)
            .HasForeignKey(ps => ps.PriceListId)
            .HasConstraintName("fk_payment_sheets_price_lists")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ps => ps.DocumentType)
            .WithMany(dt => dt.PaymentSheets)
            .HasForeignKey(ps => ps.DocumentTypeId)
            .HasConstraintName("fk_payment_sheets_document_types")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ps => ps.OriginalPaymentSheet)
            .WithMany(ops => ops.AdjustmentSheets)
            .HasForeignKey(ps => ps.OriginalPaymentSheetId)
            .HasConstraintName("fk_payment_sheets_original_payment_sheets")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ps => ps.Assignee)
            .WithMany(u => u.AssignedPaymentSheets)
            .HasForeignKey(ps => ps.AssignedTo)
            .HasConstraintName("fk_payment_sheets_assignee")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(ps => ps.Creator)
            .WithMany(u => u.CreatedPaymentSheets)
            .HasForeignKey(ps => ps.CreatedBy)
            .HasConstraintName("fk_payment_sheets_creator")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentSheetLineConfiguration : IEntityTypeConfiguration<PaymentSheetLine>
{
    public void Configure(EntityTypeBuilder<PaymentSheetLine> builder)
    {
        builder.ToTable("payment_sheet_lines", t =>
        {
            t.HasCheckConstraint("chk_payment_sheet_lines_amounts", "unit_price >= 0 AND line_total >= 0 AND tax_rate >= 0 AND tax_amount >= 0");
        });

        builder.HasKey(psl => psl.Id).HasName("pk_payment_sheet_lines");
        builder.Property(psl => psl.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(psl => psl.PaymentSheetId).HasColumnName("payment_sheet_id").IsRequired();
        builder.Property(psl => psl.ServiceId).HasColumnName("service_id").IsRequired();

        builder.Property(psl => psl.Unit)
            .HasColumnName("unit")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(psl => psl.Quantity)
            .HasColumnName("quantity")
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(psl => psl.UnitPrice)
            .HasColumnName("unit_price")
            .HasPrecision(18, 2)
            .IsRequired(); // Snapshot tại thời điểm tính (PAY-03)

        builder.Property(psl => psl.LineTotal)
            .HasColumnName("line_total")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(psl => psl.TaxRate)
            .HasColumnName("tax_rate")
            .HasPrecision(5, 2)
            .IsRequired();

        builder.Property(psl => psl.TaxAmount)
            .HasColumnName("tax_amount")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(psl => psl.PreviousQuantity)
            .HasColumnName("previous_quantity")
            .HasPrecision(18, 3);

        builder.Property(psl => psl.PreviousUnitPrice)
            .HasColumnName("previous_unit_price")
            .HasPrecision(18, 2);

        builder.HasIndex(psl => new { psl.PaymentSheetId, psl.ServiceId })
            .IsUnique()
            .HasDatabaseName("uq_payment_sheet_lines_service");

        // Relationships
        builder.HasOne(psl => psl.PaymentSheet)
            .WithMany(ps => ps.Lines)
            .HasForeignKey(psl => psl.PaymentSheetId)
            .HasConstraintName("fk_payment_sheet_lines_payment_sheets")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(psl => psl.Service)
            .WithMany(s => s.PaymentSheetLines)
            .HasForeignKey(psl => psl.ServiceId)
            .HasConstraintName("fk_payment_sheet_lines_services")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// ============================================================
// 8. CẤU HÌNH CÔNG NỢ KHÁCH HÀNG
// ============================================================

public class ReceivableConfiguration : IEntityTypeConfiguration<Receivable>
{
    public void Configure(EntityTypeBuilder<Receivable> builder)
    {
        builder.ToTable("receivables", t =>
        {
            t.HasCheckConstraint("chk_receivables_amounts", "total_amount >= 0 AND paid_amount >= 0 AND remaining_amount >= 0");
            t.HasCheckConstraint("chk_receivables_status", "status IN ('Outstanding', 'PartiallyPaid', 'Settled', 'Overdue')");
        });

        builder.HasKey(r => r.Id).HasName("pk_receivables");
        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(r => r.PaymentSheetId).HasColumnName("payment_sheet_id").IsRequired();

        // 1:1 với PaymentSheet
        builder.HasIndex(r => r.PaymentSheetId)
            .IsUnique()
            .HasDatabaseName("uq_receivables_payment_sheet_id");

        builder.Property(r => r.CustomerId).HasColumnName("customer_id").IsRequired();

        builder.Property(r => r.TotalAmount)
            .HasColumnName("total_amount")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(r => r.PaidAmount)
            .HasColumnName("paid_amount")
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(r => r.RemainingAmount)
            .HasColumnName("remaining_amount")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(r => r.DueDate)
            .HasColumnName("due_date")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(r => r.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasDefaultValue("Outstanding")
            .IsRequired();

        builder.Property(r => r.PaymentRecords)
            .HasColumnName("payment_records")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(r => r.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(r => r.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // Indexes
        builder.HasIndex(r => r.CustomerId).HasDatabaseName("idx_receivables_customer");
        builder.HasIndex(r => r.Status).HasDatabaseName("idx_receivables_status");
        builder.HasIndex(r => r.DueDate).HasDatabaseName("idx_receivables_due_date");
        builder.HasIndex(r => new { r.CustomerId, r.Status }).HasDatabaseName("idx_receivables_customer_status");

        // Relationships
        builder.HasOne(r => r.PaymentSheet)
            .WithOne(ps => ps.Receivable)
            .HasForeignKey<Receivable>(r => r.PaymentSheetId)
            .HasConstraintName("fk_receivables_payment_sheets")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(r => r.Customer)
            .WithMany(c => c.Receivables)
            .HasForeignKey(r => r.CustomerId)
            .HasConstraintName("fk_receivables_customers")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
