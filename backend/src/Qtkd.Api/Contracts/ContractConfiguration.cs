using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Qtkd.Api.Contracts;

public class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.ToTable("contracts", table =>
        {
            // Chốt chặn cuối ở DB: kể cả code khác ghi thẳng vào bảng cũng không lưu được dữ liệu sai.
            table.HasCheckConstraint("ck_contracts_dates", "end_date >= start_date");
            table.HasCheckConstraint("ck_contracts_value", "value > 0");
        });
        builder.Property(c => c.Code).HasMaxLength(20);
        builder.Property(c => c.Name).HasMaxLength(300);
        builder.Property(c => c.Currency).HasMaxLength(3);
        builder.Property(c => c.PaymentTerms).HasMaxLength(ContractRules.MaxTermsLength);
        builder.Property(c => c.ServiceTerms).HasMaxLength(ContractRules.MaxTermsLength);
        builder.Property(c => c.Value).HasPrecision(18, 2);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(c => c.Code).IsUnique();
        builder.HasIndex(c => c.CustomerId);
        builder.HasIndex(c => c.OwnerId);
        builder.HasOne(c => c.Customer).WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(c => c.Owner).WithMany().HasForeignKey(c => c.OwnerId).OnDelete(DeleteBehavior.Restrict);
    }
}
