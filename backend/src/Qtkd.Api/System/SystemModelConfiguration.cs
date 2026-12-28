using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;

namespace Qtkd.Api.System;

public class CustomerAccountConfiguration : IEntityTypeConfiguration<CustomerAccount>
{
    public void Configure(EntityTypeBuilder<CustomerAccount> builder)
    {
        builder.ToTable("customer_accounts");
        builder.HasKey(ca => ca.Id);
        builder.Property(ca => ca.Email).HasMaxLength(255).IsRequired();
        builder.HasIndex(ca => ca.Email).IsUnique();
        builder.Property(ca => ca.CompanyName).HasMaxLength(255).IsRequired();
        builder.Property(ca => ca.TaxCode).HasMaxLength(14).IsRequired();
        builder.Property(ca => ca.ContactName).HasMaxLength(150).IsRequired();
        builder.Property(ca => ca.Status).HasMaxLength(30).HasDefaultValue("PendingVerification");

        builder.HasOne<Customer>()
            .WithOne()
            .HasForeignKey<CustomerAccount>(ca => ca.CustomerId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public class CustomerRequestConfiguration : IEntityTypeConfiguration<CustomerRequest>
{
    public void Configure(EntityTypeBuilder<CustomerRequest> builder)
    {
        builder.ToTable("customer_requests");
        builder.HasKey(cr => cr.Id);
        builder.Property(cr => cr.RequestCode).HasMaxLength(50).IsRequired();
        builder.HasIndex(cr => cr.RequestCode).IsUnique();
        builder.Property(cr => cr.RequestType).HasMaxLength(30).IsRequired();
        builder.Property(cr => cr.PaymentRecordReference).HasMaxLength(200);
        builder.Property(cr => cr.Status).HasMaxLength(30).HasDefaultValue("Submitted");
        builder.Property(cr => cr.Attachments).HasColumnType("jsonb").HasDefaultValue("[]");
        builder.Property(cr => cr.Exchanges).HasColumnType("jsonb").HasDefaultValue("[]");
        builder.Property(cr => cr.ResolutionResult).HasMaxLength(2000);
        builder.Property(cr => cr.CreateRequestHash).HasMaxLength(64);
        // Người gửi không đăng nhập nên khóa là duy nhất trên toàn bảng.
        builder.HasIndex(cr => cr.CreateKey).IsUnique();

        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(cr => cr.CustomerAccountId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(cr => cr.CustomerId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(cr => cr.AssignedTo)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(cr => cr.ResolvedBy)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions");
        builder.HasKey(us => us.Id);
        builder.Property(us => us.UserType).HasMaxLength(20).IsRequired();
        builder.Property(us => us.AccessTokenHash).HasMaxLength(255).IsRequired();
        builder.Property(us => us.RefreshTokenHash).HasMaxLength(255).IsRequired();
        builder.Property(us => us.IpAddress).HasMaxLength(45);
        builder.Property(us => us.RememberMe).HasDefaultValue(false);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(us => us.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(us => us.CustomerAccountId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class EsignSessionConfiguration : IEntityTypeConfiguration<EsignSession>
{
    public void Configure(EntityTypeBuilder<EsignSession> builder)
    {
        builder.ToTable("esign_sessions");
        builder.HasKey(es => es.Id);
        builder.Property(es => es.DocumentType).HasMaxLength(50).IsRequired();
        builder.Property(es => es.PdfFilePath).HasMaxLength(500).IsRequired();
        builder.Property(es => es.PdfHash).HasMaxLength(64).IsRequired();
        builder.Property(es => es.IdempotencyKey).HasMaxLength(100).IsRequired();
        builder.Property(es => es.Status).HasMaxLength(30).HasDefaultValue("PendingSend");
        builder.Property(es => es.SignRounds).HasColumnType("jsonb").HasDefaultValue("[]");

        builder.HasOne<EsignSession>()
            .WithMany()
            .HasForeignKey(es => es.PreviousSessionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(es => es.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(es => new { es.DocumentType, es.DocumentId })
            .IsUnique()
            .HasFilter("status IN ('PendingSend', 'Signing')")
            .HasDatabaseName("ux_esign_sessions_active_document");

        builder.HasIndex(es => new { es.DocumentType, es.DocumentId, es.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("ux_esign_sessions_idempotency_key");
    }
}

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Title).HasMaxLength(200).IsRequired();
        builder.Property(n => n.NotificationType).HasMaxLength(50).IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(n => n.RecipientUserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(n => n.RecipientCustomerAccountId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class OutboxEventConfiguration : IEntityTypeConfiguration<OutboxEvent>
{
    public void Configure(EntityTypeBuilder<OutboxEvent> builder)
    {
        builder.ToTable("outbox_events");
        builder.HasKey(oe => oe.Id);
        builder.Property(oe => oe.EventType).HasMaxLength(100).IsRequired();
        builder.Property(oe => oe.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(oe => oe.Status).HasMaxLength(30).HasDefaultValue("Pending");
        builder.Property(oe => oe.LastError).HasMaxLength(1000);

        builder.HasIndex(oe => new { oe.Status, oe.NextAttemptAt, oe.LockedUntil, oe.CreatedAt })
            .HasDatabaseName("ix_outbox_events_due_poll");
    }
}

public class SystemAuditLogConfiguration : IEntityTypeConfiguration<SystemAuditLog>
{
    public void Configure(EntityTypeBuilder<SystemAuditLog> builder)
    {
        builder.ToTable("system_audit_logs");
        builder.HasKey(sal => sal.Id);
        builder.Property(sal => sal.Action).HasMaxLength(50).IsRequired();
        builder.Property(sal => sal.EntityType).HasMaxLength(50).IsRequired();
        builder.Property(sal => sal.ChangesJson).HasColumnType("jsonb");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(sal => sal.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(sal => sal.CustomerAccountId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
