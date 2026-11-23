using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Pricing;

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
        builder.Property(dt => dt.RequiredItems).HasColumnType("jsonb");
        builder.Property(dt => dt.SignRounds).HasColumnType("jsonb");
        builder.Property(dt => dt.Status).HasMaxLength(20).HasDefaultValue("Active");
        builder.HasData(DocumentTypeSeed.Contract, DocumentTypeSeed.PriceList);
    }
}

public class ServiceGroupConfiguration : IEntityTypeConfiguration<ServiceGroup>
{
    public void Configure(EntityTypeBuilder<ServiceGroup> builder)
    {
        builder.ToTable("service_groups");
        builder.HasKey(sg => sg.Id);
        builder.Property(sg => sg.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(sg => sg.Code).IsUnique();
        builder.Property(sg => sg.Name).HasMaxLength(150).IsRequired();
        builder.HasData(CatalogSeed.Groups);
    }
}

public class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.ToTable("services");

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(s => s.Code).IsUnique();
        builder.Property(s => s.Name).HasMaxLength(150).IsRequired();
        builder.HasMany<ContractService>().WithOne().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(s => s.UnitOfMeasureId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaxRate>().WithMany().HasForeignKey(s => s.TaxRateId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(s => s.Status).HasMaxLength(20).HasDefaultValue("Active");

        builder.HasOne<ServiceGroup>()
            .WithMany()
            .HasForeignKey(s => s.ServiceGroupId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder)
    {
        builder.ToTable("price_lists", t =>
        {
            t.HasCheckConstraint("chk_price_lists_version_number", "version_number >= 1");
            t.HasCheckConstraint("chk_price_lists_version", "version >= 1");
        });

        builder.HasKey(pl => pl.Id);
        builder.Property(pl => pl.Code).HasMaxLength(50).IsRequired();
        builder.HasIndex(pl => pl.Code).IsUnique();
        builder.Property(pl => pl.Status).HasMaxLength(30).HasDefaultValue("Draft");
        builder.Property(pl => pl.Attachments).HasColumnType("jsonb").HasDefaultValue("[]");
        builder.Property(pl => pl.Version).IsConcurrencyToken().HasDefaultValue(1);
        builder.Property(pl => pl.CreateRequestHash).HasMaxLength(64);
        builder.HasIndex(pl => new { pl.CreatedBy, pl.CreateKey }).IsUnique().HasFilter("create_key IS NOT NULL");

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(pl => pl.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Contract>()
            .WithMany()
            .HasForeignKey(pl => pl.ContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ServiceGroup>()
            .WithMany()
            .HasForeignKey(pl => pl.ServiceGroupId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<DocumentType>()
            .WithMany()
            .HasForeignKey(pl => pl.DocumentTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PriceList>()
            .WithMany()
            .HasForeignKey(pl => pl.PreviousVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Contract>()
            .WithMany()
            .HasForeignKey(pl => pl.AddendumId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(pl => pl.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PriceListLineConfiguration : IEntityTypeConfiguration<PriceListLine>
{
    public void Configure(EntityTypeBuilder<PriceListLine> builder)
    {
        builder.ToTable("price_list_lines", t =>
        {
            t.HasCheckConstraint("chk_price_list_lines_price", "unit_price >= 0");
        });

        builder.HasKey(pll => pll.Id);
        builder.Property(pll => pll.Unit).HasMaxLength(30).IsRequired();
        builder.Property(pll => pll.UnitPrice).HasPrecision(18, 2);

        builder.HasOne<PriceList>()
            .WithMany()
            .HasForeignKey(pll => pll.PriceListId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Service>()
            .WithMany()
            .HasForeignKey(pll => pll.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(pll => new { pll.PriceListId, pll.ServiceId }).IsUnique();
    }
}
