using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Contracts;

public class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.ToTable("contracts", t =>
        {
            t.HasCheckConstraint("chk_contracts_value", "contract_value IS NULL OR contract_value >= 0");
            t.HasCheckConstraint("chk_contracts_content_version", "content_version >= 1");
            t.HasCheckConstraint("chk_contracts_version", "version >= 1");
            t.HasCheckConstraint("chk_contracts_dates", "effective_date IS NULL OR expiry_date IS NULL OR expiry_date >= effective_date");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Code).HasMaxLength(50).IsRequired();
        builder.HasIndex(c => c.Code).IsUnique();

        builder.Property(c => c.Name).HasMaxLength(255).IsRequired();
        builder.Property(c => c.ContractValue).HasPrecision(18, 2);
        builder.Property(c => c.Currency).HasMaxLength(3).HasDefaultValue("VND");
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.CustomerConfirmationStatus)
            .HasConversion<string>()
            .HasMaxLength(30)
            .HasDefaultValue(CustomerConfirmationStatus.None);
        builder.Property(c => c.ChangeTypes).HasColumnType("jsonb");
        builder.Property(c => c.Attachments).HasColumnType("jsonb").HasDefaultValue("[]");
        builder.Property(c => c.Version).IsConcurrencyToken().HasDefaultValue(1);
        builder.Property(c => c.ContentVersion).HasDefaultValue(1);
        builder.Property(c => c.CreateRequestHash).HasMaxLength(64);
        builder.HasIndex(c => new { c.CreatedBy, c.CreateKey }).IsUnique();

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(c => c.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Contract>()
            .WithMany()
            .HasForeignKey(c => c.ParentContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(c => c.AssignedAccountantId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(c => c.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Qtkd.Api.System.CustomerAccount>()
            .WithMany()
            .HasForeignKey(c => c.ConfirmedBy)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public class ContractServiceConfiguration : IEntityTypeConfiguration<ContractService>
{
    public void Configure(EntityTypeBuilder<ContractService> builder)
    {
        builder.ToTable("contract_services");
        builder.HasKey(cs => cs.Id);

        builder.HasOne<Contract>()
            .WithMany()
            .HasForeignKey(cs => cs.ContractId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(cs => new { cs.ContractId, cs.ServiceId }).IsUnique();
    }
}
