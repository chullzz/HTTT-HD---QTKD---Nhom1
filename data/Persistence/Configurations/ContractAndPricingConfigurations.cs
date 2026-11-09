using AbcLogistics.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AbcLogistics.Persistence.Configurations;

// ============================================================
// 3. CẤU HÌNH LOẠI HỒ SƠ & DỊCH VỤ LOGISTICS
// ============================================================

public class DocumentTypeConfiguration : IEntityTypeConfiguration<DocumentType>
{
    public void Configure(EntityTypeBuilder<DocumentType> builder)
    {
        builder.ToTable("document_types");

        builder.HasKey(dt => dt.Id).HasName("pk_document_types");
        builder.Property(dt => dt.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(dt => dt.Code)
            .HasColumnName("code")
            .HasMaxLength(20)
            .IsRequired();

        builder.HasIndex(dt => dt.Code)
            .IsUnique()
            .HasDatabaseName("uq_document_types_code");

        builder.Property(dt => dt.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(dt => dt.NumberPrefix)
            .HasColumnName("number_prefix")
            .HasMaxLength(10)
            .IsRequired();

        builder.HasIndex(dt => dt.NumberPrefix)
            .IsUnique()
            .HasDatabaseName("uq_document_types_number_prefix");

        builder.Property(dt => dt.RequiredItems)
            .HasColumnName("required_items")
            .HasColumnType("jsonb");

        builder.Property(dt => dt.RequiresEsign)
            .HasColumnName("requires_esign")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(dt => dt.SignRounds)
            .HasColumnName("sign_rounds")
            .HasColumnType("jsonb");

        builder.Property(dt => dt.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasDefaultValue("Active")
            .IsRequired();

        builder.Property(dt => dt.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
    }
}

public class ServiceGroupConfiguration : IEntityTypeConfiguration<ServiceGroup>
{
    public void Configure(EntityTypeBuilder<ServiceGroup> builder)
    {
        builder.ToTable("service_groups");

        builder.HasKey(sg => sg.Id).HasName("pk_service_groups");
        builder.Property(sg => sg.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(sg => sg.Code)
            .HasColumnName("code")
            .HasMaxLength(20)
            .IsRequired();

        builder.HasIndex(sg => sg.Code)
            .IsUnique()
            .HasDatabaseName("uq_service_groups_code");

        builder.Property(sg => sg.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(sg => sg.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
    }
}

public class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.ToTable("services", t =>
        {
            t.HasCheckConstraint("chk_services_tax_rate", "default_tax_rate >= 0 AND default_tax_rate <= 100");
            t.HasCheckConstraint("chk_services_status", "status IN ('Active', 'Inactive')");
        });

        builder.HasKey(s => s.Id).HasName("pk_services");
        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(s => s.Code)
            .HasColumnName("code")
            .HasMaxLength(20)
            .IsRequired();

        builder.HasIndex(s => s.Code)
            .IsUnique()
            .HasDatabaseName("uq_services_code");

        builder.Property(s => s.Name)
            .HasColumnName("name")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(s => s.ServiceGroupId)
            .HasColumnName("service_group_id")
            .IsRequired();

        builder.Property(s => s.Unit)
            .HasColumnName("unit")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(s => s.DefaultTaxRate)
            .HasColumnName("default_tax_rate")
            .HasPrecision(5, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(s => s.IsMandatoryOnPayment)
            .HasColumnName("is_mandatory_on_payment")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(s => s.Description)
            .HasColumnName("description")
            .HasColumnType("text");

        builder.Property(s => s.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasDefaultValue("Active")
            .IsRequired();

        builder.HasIndex(s => s.Status)
            .HasDatabaseName("idx_services_status");

        builder.Property(s => s.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        // Relationships
        builder.HasOne(s => s.ServiceGroup)
            .WithMany(sg => sg.Services)
            .HasForeignKey(s => s.ServiceGroupId)
            .HasConstraintName("fk_services_service_groups")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// ============================================================
// 4. CẤU HÌNH HỢP ĐỒNG & PHỤ LỤC (HỢP NHẤT)
// ============================================================

public class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.ToTable("contracts", t =>
        {
            t.HasCheckConstraint("chk_contracts_value", "contract_value IS NULL OR contract_value >= 0");
            t.HasCheckConstraint("chk_contracts_content_version", "content_version >= 1");
            t.HasCheckConstraint("chk_contracts_version", "version >= 1");
            t.HasCheckConstraint("chk_contracts_status", "status IN ('Draft', 'UnderReview', 'RequestEdit', 'Approved', 'Active', 'Rejected', 'Cancelled', 'Expired')");
        });

        builder.HasKey(c => c.Id).HasName("pk_contracts");
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(c => c.ContractNumber)
            .HasColumnName("contract_number")
            .HasMaxLength(50)
            .IsRequired();

        builder.HasIndex(c => c.ContractNumber)
            .IsUnique()
            .HasDatabaseName("uq_contracts_contract_number");

        builder.Property(c => c.CustomerId).HasColumnName("customer_id").IsRequired();
        builder.Property(c => c.DocumentTypeId).HasColumnName("document_type_id").IsRequired();

        builder.Property(c => c.IsAddendum)
            .HasColumnName("is_addendum")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(c => c.ParentContractId).HasColumnName("parent_contract_id");

        builder.Property(c => c.Name)
            .HasColumnName("name")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(c => c.EffectiveDate)
            .HasColumnName("effective_date")
            .HasColumnType("timestamptz");

        builder.Property(c => c.ExpiryDate)
            .HasColumnName("expiry_date")
            .HasColumnType("timestamptz");

        builder.Property(c => c.ContractValue)
            .HasColumnName("contract_value")
            .HasPrecision(18, 2);

        builder.Property(c => c.PaymentTerms)
            .HasColumnName("payment_terms")
            .HasColumnType("text");

        builder.Property(c => c.ServiceTerms)
            .HasColumnName("service_terms")
            .HasColumnType("text");

        builder.Property(c => c.ChangeTypes)
            .HasColumnName("change_types")
            .HasColumnType("jsonb");

        builder.Property(c => c.Status)
            .HasColumnName("status")
            .HasMaxLength(30)
            .HasDefaultValue("Draft")
            .IsRequired();

        builder.Property(c => c.ContentVersion)
            .HasColumnName("content_version")
            .HasDefaultValue(1)
            .IsRequired();

        builder.Property(c => c.Attachments)
            .HasColumnName("attachments")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(c => c.Version)
            .HasColumnName("version")
            .HasDefaultValue(1)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(c => c.AssignedAccountantId).HasColumnName("assigned_accountant_id");
        builder.Property(c => c.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(c => c.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(c => c.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // Indexes
        builder.HasIndex(c => c.CustomerId).HasDatabaseName("idx_contracts_customer");
        builder.HasIndex(c => c.Status).HasDatabaseName("idx_contracts_status");
        builder.HasIndex(c => c.ParentContractId).HasDatabaseName("idx_contracts_parent");

        // Partial index cho hợp đồng đang hoạt động
        builder.HasIndex(c => c.Status)
            .HasFilter("status NOT IN ('Cancelled', 'Expired', 'Rejected')")
            .HasDatabaseName("idx_contracts_active_status");

        // Relationships
        builder.HasOne(c => c.Customer)
            .WithMany(cust => cust.Contracts)
            .HasForeignKey(c => c.CustomerId)
            .HasConstraintName("fk_contracts_customers")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.DocumentType)
            .WithMany(dt => dt.Contracts)
            .HasForeignKey(c => c.DocumentTypeId)
            .HasConstraintName("fk_contracts_document_types")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.ParentContract)
            .WithMany(pc => pc.ChildAddendumsOrRevisions)
            .HasForeignKey(c => c.ParentContractId)
            .HasConstraintName("fk_contracts_parent_contracts")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.AssignedAccountant)
            .WithMany(u => u.AssignedAccountantContracts)
            .HasForeignKey(c => c.AssignedAccountantId)
            .HasConstraintName("fk_contracts_assigned_accountant")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(c => c.Creator)
            .WithMany(u => u.CreatedContracts)
            .HasForeignKey(c => c.CreatedBy)
            .HasConstraintName("fk_contracts_creator")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ContractServiceConfiguration : IEntityTypeConfiguration<ContractService>
{
    public void Configure(EntityTypeBuilder<ContractService> builder)
    {
        builder.ToTable("contract_services");

        builder.HasKey(cs => cs.Id).HasName("pk_contract_services");
        builder.Property(cs => cs.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(cs => cs.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(cs => cs.ServiceId).HasColumnName("service_id").IsRequired();

        builder.HasIndex(cs => new { cs.ContractId, cs.ServiceId })
            .IsUnique()
            .HasDatabaseName("uq_contract_services");

        // Relationships
        builder.HasOne(cs => cs.Contract)
            .WithMany(c => c.ContractServices)
            .HasForeignKey(cs => cs.ContractId)
            .HasConstraintName("fk_contract_services_contracts")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(cs => cs.Service)
            .WithMany(s => s.ContractServices)
            .HasForeignKey(cs => cs.ServiceId)
            .HasConstraintName("fk_contract_services_services")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// ============================================================
// 5. CẤU HÌNH BẢNG GIÁ DỊCH VỤ
// ============================================================

public class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder)
    {
        builder.ToTable("price_lists", t =>
        {
            t.HasCheckConstraint("chk_price_lists_version_num", "version_number >= 1");
            t.HasCheckConstraint("chk_price_lists_version", "version >= 1");
            t.HasCheckConstraint("chk_price_lists_status", "status IN ('Draft', 'UnderReview', 'Approved', 'Active', 'Rejected', 'Superseded', 'Expired')");
            t.HasCheckConstraint("chk_price_lists_dates", "effective_to IS NULL OR effective_from <= effective_to");
        });

        builder.HasKey(pl => pl.Id).HasName("pk_price_lists");
        builder.Property(pl => pl.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(pl => pl.PriceListCode)
            .HasColumnName("price_list_code")
            .HasMaxLength(50)
            .IsRequired();

        builder.HasIndex(pl => pl.PriceListCode)
            .IsUnique()
            .HasDatabaseName("uq_price_lists_price_list_code");

        builder.Property(pl => pl.CustomerId).HasColumnName("customer_id");
        builder.Property(pl => pl.ContractId).HasColumnName("contract_id");
        builder.Property(pl => pl.ServiceGroupId).HasColumnName("service_group_id");
        builder.Property(pl => pl.DocumentTypeId).HasColumnName("document_type_id").IsRequired();

        builder.Property(pl => pl.VersionNumber)
            .HasColumnName("version_number")
            .HasDefaultValue(1)
            .IsRequired();

        builder.Property(pl => pl.PreviousVersionId).HasColumnName("previous_version_id");
        builder.Property(pl => pl.AddendumId).HasColumnName("addendum_id");

        builder.Property(pl => pl.EffectiveFrom)
            .HasColumnName("effective_from")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(pl => pl.EffectiveTo)
            .HasColumnName("effective_to")
            .HasColumnType("timestamptz");

        builder.Property(pl => pl.Status)
            .HasColumnName("status")
            .HasMaxLength(30)
            .HasDefaultValue("Draft")
            .IsRequired();

        builder.Property(pl => pl.Note)
            .HasColumnName("note")
            .HasColumnType("text");

        builder.Property(pl => pl.Attachments)
            .HasColumnName("attachments")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(pl => pl.Version)
            .HasColumnName("version")
            .HasDefaultValue(1)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(pl => pl.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(pl => pl.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(pl => pl.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // Indexes
        builder.HasIndex(pl => pl.CustomerId).HasDatabaseName("idx_price_lists_customer");
        builder.HasIndex(pl => pl.ContractId).HasDatabaseName("idx_price_lists_contract");
        builder.HasIndex(pl => pl.Status).HasDatabaseName("idx_price_lists_status");
        builder.HasIndex(pl => new { pl.CustomerId, pl.ServiceGroupId, pl.EffectiveFrom, pl.EffectiveTo })
            .HasDatabaseName("idx_price_lists_overlap_check");

        // Relationships
        builder.HasOne(pl => pl.Customer)
            .WithMany(c => c.PriceLists)
            .HasForeignKey(pl => pl.CustomerId)
            .HasConstraintName("fk_price_lists_customers")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pl => pl.Contract)
            .WithMany(c => c.PriceLists)
            .HasForeignKey(pl => pl.ContractId)
            .HasConstraintName("fk_price_lists_contracts")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pl => pl.ServiceGroup)
            .WithMany(sg => sg.PriceLists)
            .HasForeignKey(pl => pl.ServiceGroupId)
            .HasConstraintName("fk_price_lists_service_groups")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pl => pl.DocumentType)
            .WithMany(dt => dt.PriceLists)
            .HasForeignKey(pl => pl.DocumentTypeId)
            .HasConstraintName("fk_price_lists_document_types")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pl => pl.PreviousVersion)
            .WithMany(pv => pv.SubsequentVersions)
            .HasForeignKey(pl => pl.PreviousVersionId)
            .HasConstraintName("fk_price_lists_previous_versions")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pl => pl.Addendum)
            .WithMany(a => a.AddendumPriceLists)
            .HasForeignKey(pl => pl.AddendumId)
            .HasConstraintName("fk_price_lists_addendums")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pl => pl.Creator)
            .WithMany(u => u.CreatedPriceLists)
            .HasForeignKey(pl => pl.CreatedBy)
            .HasConstraintName("fk_price_lists_creator")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PriceListLineConfiguration : IEntityTypeConfiguration<PriceListLine>
{
    public void Configure(EntityTypeBuilder<PriceListLine> builder)
    {
        builder.ToTable("price_list_lines", t =>
        {
            t.HasCheckConstraint("chk_price_list_lines_unit_price", "unit_price > 0");
        });

        builder.HasKey(pll => pll.Id).HasName("pk_price_list_lines");
        builder.Property(pll => pll.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(pll => pll.PriceListId).HasColumnName("price_list_id").IsRequired();
        builder.Property(pll => pll.ServiceId).HasColumnName("service_id").IsRequired();

        builder.Property(pll => pll.Unit)
            .HasColumnName("unit")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(pll => pll.UnitPrice)
            .HasColumnName("unit_price")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(pll => pll.Note)
            .HasColumnName("note")
            .HasColumnType("text");

        builder.HasIndex(pll => new { pll.PriceListId, pll.ServiceId })
            .IsUnique()
            .HasDatabaseName("uq_price_list_lines_service");

        // Relationships
        builder.HasOne(pll => pll.PriceList)
            .WithMany(pl => pl.PriceListLines)
            .HasForeignKey(pll => pll.PriceListId)
            .HasConstraintName("fk_price_list_lines_price_lists")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(pll => pll.Service)
            .WithMany(s => s.PriceListLines)
            .HasForeignKey(pll => pll.ServiceId)
            .HasConstraintName("fk_price_list_lines_services")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
