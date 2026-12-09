using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Qtkd.Api.Approvals;

public class DocumentTypeConfiguration : IEntityTypeConfiguration<DocumentType>
{
    public void Configure(EntityTypeBuilder<DocumentType> builder)
    {
        builder.ToTable("document_types");
        builder.HasKey(dt => dt.Id);
        builder.Property(dt => dt.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(dt => dt.Code).IsUnique();
        builder.Property(dt => dt.Name).HasMaxLength(150).IsRequired();
        builder.Property(dt => dt.NumberPrefix).HasMaxLength(10).IsRequired();
        builder.HasIndex(dt => dt.NumberPrefix).IsUnique();
        builder.Property(dt => dt.RejectionBehavior).HasConversion<string>().HasMaxLength(20);
        builder.Property(dt => dt.SignRounds).HasColumnType("jsonb");
        builder.Property(dt => dt.Status).HasMaxLength(20).HasDefaultValue("Active");
        builder.Property(dt => dt.Version).IsConcurrencyToken().HasDefaultValue(1);
        builder.HasData(DocumentTypeSeed.Contract, DocumentTypeSeed.PriceList, DocumentTypeSeed.PaymentSheet, DocumentTypeSeed.Addendum);
    }
}
