using AbcLogistics.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AbcLogistics.Persistence.Configurations;

// ============================================================
// 1. CẤU HÌNH QUẢN TRỊ HỆ THỐNG & TÀI KHOẢN
// ============================================================

public class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("departments");

        builder.HasKey(d => d.Id).HasName("pk_departments");
        builder.Property(d => d.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(d => d.Code)
            .HasColumnName("code")
            .HasMaxLength(20)
            .IsRequired();

        builder.HasIndex(d => d.Code)
            .IsUnique()
            .HasDatabaseName("uq_departments_code");

        builder.Property(d => d.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(d => d.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
    }
}

public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");

        builder.HasKey(r => r.Id).HasName("pk_roles");
        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(r => r.Code)
            .HasColumnName("code")
            .HasMaxLength(50)
            .IsRequired();

        builder.HasIndex(r => r.Code)
            .IsUnique()
            .HasDatabaseName("uq_roles_code");

        builder.Property(r => r.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(r => r.Description)
            .HasColumnName("description")
            .HasColumnType("text");

        builder.Property(r => r.Permissions)
            .HasColumnName("permissions")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired();

        builder.Property(r => r.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
    }
}

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", t =>
        {
            t.HasCheckConstraint("chk_users_failed_login", "failed_login_count >= 0");
            t.HasCheckConstraint("chk_users_status", "status IN ('Active', 'Locked')");
        });

        builder.HasKey(u => u.Id).HasName("pk_users");
        builder.Property(u => u.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(u => u.Username)
            .HasColumnName("username")
            .HasMaxLength(50)
            .IsRequired();

        builder.HasIndex(u => u.Username)
            .IsUnique()
            .HasDatabaseName("uq_users_username");

        builder.Property(u => u.Email)
            .HasColumnName("email")
            .HasMaxLength(255)
            .IsRequired();

        builder.HasIndex(u => u.Email)
            .IsUnique()
            .HasDatabaseName("uq_users_email");

        builder.Property(u => u.PasswordHash)
            .HasColumnName("password_hash")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(u => u.FullName)
            .HasColumnName("full_name")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(u => u.Phone)
            .HasColumnName("phone")
            .HasMaxLength(20);

        builder.Property(u => u.DepartmentId)
            .HasColumnName("department_id")
            .IsRequired();

        builder.Property(u => u.JobTitle)
            .HasColumnName("job_title")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(u => u.RoleId)
            .HasColumnName("role_id")
            .IsRequired();

        builder.Property(u => u.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasDefaultValue("Active")
            .IsRequired();

        builder.HasIndex(u => u.Status)
            .HasDatabaseName("idx_users_status");

        builder.Property(u => u.MustChangePassword)
            .HasColumnName("must_change_password")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(u => u.FailedLoginCount)
            .HasColumnName("failed_login_count")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(u => u.LockedUntil)
            .HasColumnName("locked_until")
            .HasColumnType("timestamptz");

        builder.Property(u => u.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(u => u.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // Relationships
        builder.HasOne(u => u.Department)
            .WithMany(d => d.Users)
            .HasForeignKey(u => u.DepartmentId)
            .HasConstraintName("fk_users_departments")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(u => u.Role)
            .WithMany(r => r.Users)
            .HasForeignKey(u => u.RoleId)
            .HasConstraintName("fk_users_roles")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions", t =>
        {
            t.HasCheckConstraint("chk_sessions_user_type", "user_type IN ('InternalUser', 'CustomerPortal')");
        });

        builder.HasKey(s => s.Id).HasName("pk_user_sessions");
        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(s => s.UserType)
            .HasColumnName("user_type")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(s => s.UserId).HasColumnName("user_id");
        builder.Property(s => s.CustomerAccountId).HasColumnName("customer_account_id");

        builder.Property(s => s.AccessTokenHash)
            .HasColumnName("access_token_hash")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(s => s.RefreshTokenHash)
            .HasColumnName("refresh_token_hash")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(s => s.IpAddress)
            .HasColumnName("ip_address")
            .HasMaxLength(45);

        builder.Property(s => s.IsRevoked)
            .HasColumnName("is_revoked")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(s => s.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(s => s.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.HasIndex(s => new { s.UserId, s.IsRevoked })
            .HasDatabaseName("idx_sessions_internal_user");

        builder.HasIndex(s => new { s.CustomerAccountId, s.IsRevoked })
            .HasDatabaseName("idx_sessions_customer_user");

        // Relationships
        builder.HasOne(s => s.User)
            .WithMany(u => u.UserSessions)
            .HasForeignKey(s => s.UserId)
            .HasConstraintName("fk_user_sessions_users")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.CustomerAccount)
            .WithMany(ca => ca.UserSessions)
            .HasForeignKey(s => s.CustomerAccountId)
            .HasConstraintName("fk_user_sessions_customer_accounts")
            .OnDelete(DeleteBehavior.Cascade);
    }
}

// ============================================================
// 2. CẤU HÌNH KHÁCH HÀNG & CỔNG PORTAL
// ============================================================

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers", t =>
        {
            t.HasCheckConstraint("chk_customers_status", "status IN ('Active', 'Suspended')");
            t.HasCheckConstraint("chk_customers_version", "version >= 1");
        });

        builder.HasKey(c => c.Id).HasName("pk_customers");
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(c => c.CustomerCode)
            .HasColumnName("customer_code")
            .HasMaxLength(30)
            .IsRequired();

        builder.HasIndex(c => c.CustomerCode)
            .IsUnique()
            .HasDatabaseName("uq_customers_customer_code");

        builder.Property(c => c.Name)
            .HasColumnName("name")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(c => c.TaxCode)
            .HasColumnName("tax_code")
            .HasMaxLength(13)
            .IsRequired();

        builder.HasIndex(c => c.TaxCode)
            .IsUnique()
            .HasDatabaseName("uq_customers_tax_code");

        builder.Property(c => c.Address)
            .HasColumnName("address")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(c => c.Representative)
            .HasColumnName("representative")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(c => c.ContactInfo)
            .HasColumnName("contact_info")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(c => c.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasDefaultValue("Active")
            .IsRequired();

        builder.HasIndex(c => c.Status)
            .HasDatabaseName("idx_customers_status");

        builder.Property(c => c.SuspensionReason)
            .HasColumnName("suspension_reason")
            .HasColumnType("text");

        builder.Property(c => c.Version)
            .HasColumnName("version")
            .HasDefaultValue(1)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(c => c.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(c => c.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(c => c.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // Relationships
        builder.HasOne(c => c.Creator)
            .WithMany(u => u.CreatedCustomers)
            .HasForeignKey(c => c.CreatedBy)
            .HasConstraintName("fk_customers_creator")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class CustomerAccountConfiguration : IEntityTypeConfiguration<CustomerAccount>
{
    public void Configure(EntityTypeBuilder<CustomerAccount> builder)
    {
        builder.ToTable("customer_accounts", t =>
        {
            t.HasCheckConstraint("chk_customer_accounts_status", "status IN ('PendingVerification', 'Active', 'Locked')");
            t.HasCheckConstraint("chk_customer_accounts_failed_login", "failed_login_count >= 0");
        });

        builder.HasKey(ca => ca.Id).HasName("pk_customer_accounts");
        builder.Property(ca => ca.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(ca => ca.Email)
            .HasColumnName("email")
            .HasMaxLength(255)
            .IsRequired();

        builder.HasIndex(ca => ca.Email)
            .IsUnique()
            .HasDatabaseName("uq_customer_accounts_email");

        builder.Property(ca => ca.PasswordHash)
            .HasColumnName("password_hash")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(ca => ca.CompanyName)
            .HasColumnName("company_name")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(ca => ca.TaxCode)
            .HasColumnName("tax_code")
            .HasMaxLength(13)
            .IsRequired();

        builder.HasIndex(ca => ca.TaxCode)
            .HasDatabaseName("idx_customer_accounts_tax_code");

        builder.Property(ca => ca.Phone)
            .HasColumnName("phone")
            .HasMaxLength(20);

        builder.Property(ca => ca.ContactName)
            .HasColumnName("contact_name")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(ca => ca.CustomerId)
            .HasColumnName("customer_id");

        builder.HasIndex(ca => ca.CustomerId)
            .IsUnique()
            .HasFilter("customer_id IS NOT NULL")
            .HasDatabaseName("uq_customer_accounts_customer_id");

        builder.Property(ca => ca.Status)
            .HasColumnName("status")
            .HasMaxLength(30)
            .HasDefaultValue("PendingVerification")
            .IsRequired();

        builder.Property(ca => ca.ActivationTokenHash)
            .HasColumnName("activation_token_hash")
            .HasMaxLength(255);

        builder.Property(ca => ca.ActivationExpiresAt)
            .HasColumnName("activation_expires_at")
            .HasColumnType("timestamptz");

        builder.Property(ca => ca.MustChangePassword)
            .HasColumnName("must_change_password")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(ca => ca.FailedLoginCount)
            .HasColumnName("failed_login_count")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(ca => ca.LockedUntil)
            .HasColumnName("locked_until")
            .HasColumnType("timestamptz");

        builder.Property(ca => ca.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(ca => ca.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // 1:1 relationship with Customer
        builder.HasOne(ca => ca.Customer)
            .WithOne(c => c.CustomerAccount)
            .HasForeignKey<CustomerAccount>(ca => ca.CustomerId)
            .HasConstraintName("fk_customer_accounts_customers")
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public class CustomerRequestConfiguration : IEntityTypeConfiguration<CustomerRequest>
{
    public void Configure(EntityTypeBuilder<CustomerRequest> builder)
    {
        builder.ToTable("customer_requests", t =>
        {
            t.HasCheckConstraint("chk_customer_requests_type", "request_type IN ('Registration', 'ContractChange', 'Feedback', 'DebtRecon')");
            t.HasCheckConstraint("chk_customer_requests_status", "status IN ('Submitted', 'Processing', 'Resolved', 'Rejected', 'Closed')");
        });

        builder.HasKey(cr => cr.Id).HasName("pk_customer_requests");
        builder.Property(cr => cr.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(cr => cr.RequestCode)
            .HasColumnName("request_code")
            .HasMaxLength(30)
            .IsRequired();

        builder.HasIndex(cr => cr.RequestCode)
            .IsUnique()
            .HasDatabaseName("uq_customer_requests_request_code");

        builder.Property(cr => cr.RequestType)
            .HasColumnName("request_type")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(cr => cr.CustomerAccountId).HasColumnName("customer_account_id");
        builder.Property(cr => cr.CustomerId).HasColumnName("customer_id");

        builder.Property(cr => cr.CompanyName)
            .HasColumnName("company_name")
            .HasMaxLength(255);

        builder.Property(cr => cr.TaxCode)
            .HasColumnName("tax_code")
            .HasMaxLength(13);

        builder.Property(cr => cr.ContactName)
            .HasColumnName("contact_name")
            .HasMaxLength(150);

        builder.Property(cr => cr.ContactEmail)
            .HasColumnName("contact_email")
            .HasMaxLength(255);

        builder.Property(cr => cr.ContactPhone)
            .HasColumnName("contact_phone")
            .HasMaxLength(20);

        builder.Property(cr => cr.RelatedEntityType)
            .HasColumnName("related_entity_type")
            .HasMaxLength(50);

        builder.Property(cr => cr.RelatedEntityId).HasColumnName("related_entity_id");

        builder.Property(cr => cr.Content)
            .HasColumnName("content")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(cr => cr.Reason)
            .HasColumnName("reason")
            .HasColumnType("text");

        builder.Property(cr => cr.Status)
            .HasColumnName("status")
            .HasMaxLength(30)
            .HasDefaultValue("Submitted")
            .IsRequired();

        builder.Property(cr => cr.AssignedTo).HasColumnName("assigned_to");

        builder.Property(cr => cr.Attachments)
            .HasColumnName("attachments")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(cr => cr.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(cr => cr.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        builder.HasIndex(cr => new { cr.RequestType, cr.Status })
            .HasDatabaseName("idx_customer_requests_type_status");

        builder.HasIndex(cr => cr.CustomerAccountId)
            .HasDatabaseName("idx_customer_requests_acc");

        // Relationships
        builder.HasOne(cr => cr.CustomerAccount)
            .WithMany(ca => ca.CustomerRequests)
            .HasForeignKey(cr => cr.CustomerAccountId)
            .HasConstraintName("fk_customer_requests_customer_accounts")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(cr => cr.Customer)
            .WithMany(c => c.CustomerRequests)
            .HasForeignKey(cr => cr.CustomerId)
            .HasConstraintName("fk_customer_requests_customers")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(cr => cr.Assignee)
            .WithMany(u => u.AssignedCustomerRequests)
            .HasForeignKey(cr => cr.AssignedTo)
            .HasConstraintName("fk_customer_requests_assignee")
            .OnDelete(DeleteBehavior.SetNull);
    }
}
