using AbcLogistics.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AbcLogistics.Persistence.Configurations;

// ============================================================
// 9. CẤU HÌNH QUY TRÌNH PHÊ DUYỆT ĐỘNG (APPROVAL WORKFLOW)
// ============================================================

public class ApprovalWorkflowVersionConfiguration : IEntityTypeConfiguration<ApprovalWorkflowVersion>
{
    public void Configure(EntityTypeBuilder<ApprovalWorkflowVersion> builder)
    {
        builder.ToTable("approval_workflow_versions", t =>
        {
            t.HasCheckConstraint("chk_wf_versions_status", "status IN ('Draft', 'Active', 'Inactive')");
            t.HasCheckConstraint("chk_wf_versions_num", "version_number >= 1");
        });

        builder.HasKey(wv => wv.Id).HasName("pk_approval_workflow_versions");
        builder.Property(wv => wv.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(wv => wv.DocumentTypeId).HasColumnName("document_type_id").IsRequired();
        builder.Property(wv => wv.VersionNumber).HasColumnName("version_number").IsRequired();

        builder.HasIndex(wv => new { wv.DocumentTypeId, wv.VersionNumber })
            .IsUnique()
            .HasDatabaseName("uq_wf_versions_doc_type_ver");

        builder.HasIndex(wv => new { wv.DocumentTypeId, wv.Status })
            .HasDatabaseName("idx_wf_versions_active");

        builder.Property(wv => wv.Name)
            .HasColumnName("name")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(wv => wv.Description)
            .HasColumnName("description")
            .HasColumnType("text");

        builder.Property(wv => wv.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasDefaultValue("Draft")
            .IsRequired();

        builder.Property(wv => wv.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(wv => wv.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        // Relationships
        builder.HasOne(wv => wv.DocumentType)
            .WithMany(dt => dt.ApprovalWorkflowVersions)
            .HasForeignKey(wv => wv.DocumentTypeId)
            .HasConstraintName("fk_wf_versions_document_types")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(wv => wv.Creator)
            .WithMany()
            .HasForeignKey(wv => wv.CreatedBy)
            .HasConstraintName("fk_wf_versions_creator")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ApprovalWorkflowStepConfiguration : IEntityTypeConfiguration<ApprovalWorkflowStep>
{
    public void Configure(EntityTypeBuilder<ApprovalWorkflowStep> builder)
    {
        builder.ToTable("approval_workflow_steps", t =>
        {
            t.HasCheckConstraint("chk_wf_steps_order", "step_order >= 1");
            t.HasCheckConstraint("chk_wf_steps_assignee_type", "assignee_type IN ('SpecificUser', 'DepartmentHead')");
        });

        builder.HasKey(ws => ws.Id).HasName("pk_approval_workflow_steps");
        builder.Property(ws => ws.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(ws => ws.WorkflowVersionId).HasColumnName("workflow_version_id").IsRequired();
        builder.Property(ws => ws.StepOrder).HasColumnName("step_order").IsRequired();

        builder.HasIndex(ws => new { ws.WorkflowVersionId, ws.StepOrder })
            .IsUnique()
            .HasDatabaseName("uq_wf_steps_order");

        builder.Property(ws => ws.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(ws => ws.AssigneeType)
            .HasColumnName("assignee_type")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(ws => ws.AssigneeUserId).HasColumnName("assignee_user_id");
        builder.Property(ws => ws.AssigneeDepartmentId).HasColumnName("assignee_department_id");

        builder.Property(ws => ws.AllowApprove)
            .HasColumnName("allow_approve")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(ws => ws.AllowReject)
            .HasColumnName("allow_reject")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(ws => ws.AllowRequestEdit)
            .HasColumnName("allow_request_edit")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(ws => ws.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        // Relationships
        builder.HasOne(ws => ws.WorkflowVersion)
            .WithMany(wv => wv.Steps)
            .HasForeignKey(ws => ws.WorkflowVersionId)
            .HasConstraintName("fk_wf_steps_workflow_versions")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(ws => ws.AssigneeUser)
            .WithMany()
            .HasForeignKey(ws => ws.AssigneeUserId)
            .HasConstraintName("fk_wf_steps_assignee_user")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(ws => ws.AssigneeDepartment)
            .WithMany(d => d.ApprovalWorkflowSteps)
            .HasForeignKey(ws => ws.AssigneeDepartmentId)
            .HasConstraintName("fk_wf_steps_assignee_department")
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public class ApprovalProcessConfiguration : IEntityTypeConfiguration<ApprovalProcess>
{
    public void Configure(EntityTypeBuilder<ApprovalProcess> builder)
    {
        builder.ToTable("approval_processes", t =>
        {
            t.HasCheckConstraint("chk_approval_processes_status", "status IN ('InProgress', 'Completed', 'Cancelled', 'Rejected')");
            t.HasCheckConstraint("chk_approval_processes_version", "version >= 1");
        });

        builder.HasKey(ap => ap.Id).HasName("pk_approval_processes");
        builder.Property(ap => ap.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(ap => ap.WorkflowVersionId).HasColumnName("workflow_version_id").IsRequired();

        builder.Property(ap => ap.DocumentType)
            .HasColumnName("document_type")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(ap => ap.DocumentId).HasColumnName("document_id").IsRequired();
        builder.Property(ap => ap.CurrentStepId).HasColumnName("current_step_id");
        builder.Property(ap => ap.CurrentAssigneeId).HasColumnName("current_assignee_id");

        builder.Property(ap => ap.Status)
            .HasColumnName("status")
            .HasMaxLength(30)
            .HasDefaultValue("InProgress")
            .IsRequired();

        builder.Property(ap => ap.SubmittedBy).HasColumnName("submitted_by").IsRequired();

        builder.Property(ap => ap.SubmittedNote)
            .HasColumnName("submitted_note")
            .HasColumnType("text");

        builder.Property(ap => ap.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasMaxLength(100)
            .IsRequired();

        builder.HasIndex(ap => ap.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("uq_approval_processes_idempotency_key");

        builder.Property(ap => ap.StepsHistory)
            .HasColumnName("steps_history")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(ap => ap.Version)
            .HasColumnName("version")
            .HasDefaultValue(1)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(ap => ap.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(ap => ap.CompletedAt)
            .HasColumnName("completed_at")
            .HasColumnType("timestamptz");

        builder.HasIndex(ap => new { ap.DocumentType, ap.DocumentId, ap.Status })
            .HasDatabaseName("idx_approval_proc_doc");

        builder.HasIndex(ap => new { ap.CurrentAssigneeId, ap.Status })
            .HasDatabaseName("idx_approval_processes_current_assignee");

        // Relationships
        builder.HasOne(ap => ap.WorkflowVersion)
            .WithMany(wv => wv.ApprovalProcesses)
            .HasForeignKey(ap => ap.WorkflowVersionId)
            .HasConstraintName("fk_approval_processes_workflow_versions")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ap => ap.CurrentStep)
            .WithMany(ws => ws.ActiveApprovalProcesses)
            .HasForeignKey(ap => ap.CurrentStepId)
            .HasConstraintName("fk_approval_processes_current_step")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(ap => ap.CurrentAssignee)
            .WithMany(u => u.AssignedApprovalProcesses)
            .HasForeignKey(ap => ap.CurrentAssigneeId)
            .HasConstraintName("fk_approval_processes_current_assignee")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(ap => ap.Submitter)
            .WithMany(u => u.SubmittedApprovalProcesses)
            .HasForeignKey(ap => ap.SubmittedBy)
            .HasConstraintName("fk_approval_processes_submitter")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// ============================================================
// 10. CẤU HÌNH KÝ ĐIỆN TỬ
// ============================================================

public class EsignSessionConfiguration : IEntityTypeConfiguration<EsignSession>
{
    public void Configure(EntityTypeBuilder<EsignSession> builder)
    {
        builder.ToTable("esign_sessions", t =>
        {
            t.HasCheckConstraint("chk_esign_sessions_status", "status IN ('PendingSend', 'InProgress', 'Completed', 'Failed', 'Cancelled')");
            t.HasCheckConstraint("chk_esign_sessions_retry", "retry_count >= 0");
        });

        builder.HasKey(es => es.Id).HasName("pk_esign_sessions");
        builder.Property(es => es.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(es => es.DocumentType)
            .HasColumnName("document_type")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(es => es.DocumentId).HasColumnName("document_id").IsRequired();

        builder.Property(es => es.PdfFilePath)
            .HasColumnName("pdf_file_path")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(es => es.PdfHash)
            .HasColumnName("pdf_hash")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(es => es.ExternalTransactionId)
            .HasColumnName("external_transaction_id")
            .HasMaxLength(255);

        builder.Property(es => es.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasMaxLength(100)
            .IsRequired();

        builder.HasIndex(es => es.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("uq_esign_sessions_idempotency_key");

        builder.Property(es => es.Status)
            .HasColumnName("status")
            .HasMaxLength(30)
            .HasDefaultValue("PendingSend")
            .IsRequired();

        builder.Property(es => es.FailureReason)
            .HasColumnName("failure_reason")
            .HasColumnType("text");

        builder.Property(es => es.RetryCount)
            .HasColumnName("retry_count")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(es => es.PreviousSessionId).HasColumnName("previous_session_id");

        builder.Property(es => es.SignRounds)
            .HasColumnName("sign_rounds")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(es => es.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(es => es.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(es => es.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        // Indexes
        builder.HasIndex(es => new { es.DocumentType, es.DocumentId }).HasDatabaseName("idx_esign_sessions_doc");
        builder.HasIndex(es => es.Status).HasDatabaseName("idx_esign_sessions_status");

        // Relationships
        builder.HasOne(es => es.PreviousSession)
            .WithMany(ps => ps.RetrySessions)
            .HasForeignKey(es => es.PreviousSessionId)
            .HasConstraintName("fk_esign_sessions_previous_sessions")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(es => es.Creator)
            .WithMany()
            .HasForeignKey(es => es.CreatedBy)
            .HasConstraintName("fk_esign_sessions_creator")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// ============================================================
// 11. CẤU HÌNH HẠ TẦNG HỆ THỐNG (NOTIFICATIONS, OUTBOX, AUDIT)
// ============================================================

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications");

        builder.HasKey(n => n.Id).HasName("pk_notifications");
        builder.Property(n => n.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(n => n.RecipientUserId).HasColumnName("recipient_user_id");
        builder.Property(n => n.RecipientCustomerAccountId).HasColumnName("recipient_customer_account_id");

        builder.Property(n => n.Title)
            .HasColumnName("title")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(n => n.Message)
            .HasColumnName("message")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(n => n.NotificationType)
            .HasColumnName("notification_type")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(n => n.RelatedEntityType)
            .HasColumnName("related_entity_type")
            .HasMaxLength(50);

        builder.Property(n => n.RelatedEntityId).HasColumnName("related_entity_id");

        builder.Property(n => n.IsRead)
            .HasColumnName("is_read")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(n => n.ReadAt)
            .HasColumnName("read_at")
            .HasColumnType("timestamptz");

        builder.Property(n => n.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        // Indexes
        builder.HasIndex(n => new { n.RecipientUserId, n.IsRead })
            .HasDatabaseName("idx_notifications_user_unread");

        builder.HasIndex(n => new { n.RecipientCustomerAccountId, n.IsRead })
            .HasDatabaseName("idx_notifications_customer_unread");

        // Relationships
        builder.HasOne(n => n.RecipientUser)
            .WithMany(u => u.Notifications)
            .HasForeignKey(n => n.RecipientUserId)
            .HasConstraintName("fk_notifications_users")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(n => n.RecipientCustomerAccount)
            .WithMany(ca => ca.Notifications)
            .HasForeignKey(n => n.RecipientCustomerAccountId)
            .HasConstraintName("fk_notifications_customer_accounts")
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class OutboxEventConfiguration : IEntityTypeConfiguration<OutboxEvent>
{
    public void Configure(EntityTypeBuilder<OutboxEvent> builder)
    {
        builder.ToTable("outbox_events", t =>
        {
            t.HasCheckConstraint("chk_outbox_events_status", "status IN ('Pending', 'Sent', 'Failed')");
            t.HasCheckConstraint("chk_outbox_events_retry", "retry_count >= 0");
        });

        builder.HasKey(oe => oe.Id).HasName("pk_outbox_events");
        builder.Property(oe => oe.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(oe => oe.EventType)
            .HasColumnName("event_type")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(oe => oe.Payload)
            .HasColumnName("payload")
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(oe => oe.RelatedEntityType)
            .HasColumnName("related_entity_type")
            .HasMaxLength(50);

        builder.Property(oe => oe.RelatedEntityId).HasColumnName("related_entity_id");

        builder.Property(oe => oe.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasDefaultValue("Pending")
            .IsRequired();

        builder.Property(oe => oe.RetryCount)
            .HasColumnName("retry_count")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(oe => oe.LastAttemptAt)
            .HasColumnName("last_attempt_at")
            .HasColumnType("timestamptz");

        builder.Property(oe => oe.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.HasIndex(oe => new { oe.Status, oe.CreatedAt })
            .HasDatabaseName("idx_outbox_pending");
    }
}

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");

        builder.HasKey(al => al.Id).HasName("pk_audit_logs");
        builder.Property(al => al.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(al => al.UserId).HasColumnName("user_id");
        builder.Property(al => al.CustomerAccountId).HasColumnName("customer_account_id");

        builder.Property(al => al.Action)
            .HasColumnName("action")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(al => al.EntityType)
            .HasColumnName("entity_type")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(al => al.EntityId).HasColumnName("entity_id").IsRequired();
        builder.Property(al => al.EntityCode).HasColumnName("entity_code").HasMaxLength(50);

        builder.Property(al => al.StatusBefore)
            .HasColumnName("status_before")
            .HasMaxLength(30);

        builder.Property(al => al.StatusAfter)
            .HasColumnName("status_after")
            .HasMaxLength(30);

        builder.Property(al => al.ChangesJson)
            .HasColumnName("changes_json")
            .HasColumnType("jsonb");

        builder.Property(al => al.Note)
            .HasColumnName("note")
            .HasColumnType("text");

        builder.Property(al => al.IpAddress)
            .HasColumnName("ip_address")
            .HasMaxLength(45);

        builder.Property(al => al.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        // Indexes (Append-only audit trail)
        builder.HasIndex(al => al.UserId).HasDatabaseName("idx_audit_logs_user");
        builder.HasIndex(al => new { al.EntityType, al.EntityId }).HasDatabaseName("idx_audit_logs_entity");
        builder.HasIndex(al => al.CreatedAt).HasDatabaseName("idx_audit_logs_created_at");

        // Relationships
        builder.HasOne(al => al.User)
            .WithMany(u => u.AuditLogs)
            .HasForeignKey(al => al.UserId)
            .HasConstraintName("fk_audit_logs_users")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(al => al.CustomerAccount)
            .WithMany(ca => ca.AuditLogs)
            .HasForeignKey(al => al.CustomerAccountId)
            .HasConstraintName("fk_audit_logs_customer_accounts")
            .OnDelete(DeleteBehavior.SetNull);
    }
}
