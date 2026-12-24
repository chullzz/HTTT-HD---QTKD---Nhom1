using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Approvals;

public class WorkflowDefinitionConfiguration : IEntityTypeConfiguration<WorkflowDefinition>
{
    public void Configure(EntityTypeBuilder<WorkflowDefinition> builder)
    {
        builder.ToTable("workflow_definitions");
        builder.Property(d => d.Name).HasMaxLength(200);
        builder.Property(d => d.Description).HasMaxLength(1000);
        builder.Property(d => d.DocumentType).HasMaxLength(50);
        builder.Property(d => d.VersionNumber).HasDefaultValue(1);
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(20).HasDefaultValue(WorkflowDefinitionStatus.Active).HasSentinel((WorkflowDefinitionStatus)0);
        builder.Property(d => d.Version).IsConcurrencyToken().HasDefaultValue(1);

        // Mỗi Loại hồ sơ có thể có nhiều phiên bản theo VersionNumber; tối đa một phiên bản đang kích hoạt tại một thời điểm (UC-20, PB-22).
        builder.HasIndex(d => new { d.DocumentType, d.VersionNumber })
            .IsUnique()
            .HasDatabaseName("ux_workflow_definitions_document_type_version");

        builder.HasIndex(d => d.DocumentType)
            .IsUnique()
            .HasFilter("status = 'Active'")
            .HasDatabaseName("ux_workflow_definitions_active_document_type");

        builder.HasData(new
        {
            Id = ApprovalSeed.PriceListDefinitionId,
            Name = "Quy trình phê duyệt Bảng giá",
            DocumentType = ApprovalSeed.PriceListDocumentType,
            VersionNumber = 1,
            Status = WorkflowDefinitionStatus.Active,
            Version = 1,
        });

        builder.HasData(new
        {
            Id = ApprovalSeed.ContractDefinitionId,
            Name = ApprovalSeed.ContractDefinitionName,
            DocumentType = ApprovalSeed.ContractDocumentType,
            VersionNumber = 1,
            Status = WorkflowDefinitionStatus.Active,
            Version = 1,
        });

        builder.HasData(new
        {
            Id = ApprovalSeed.AddendumDefinitionId,
            Name = ApprovalSeed.AddendumDefinitionName,
            DocumentType = ApprovalSeed.AddendumDocumentType,
            VersionNumber = 1,
            Status = WorkflowDefinitionStatus.Active,
            Version = 1,
        });

        builder.HasData(new
        {
            Id = ApprovalSeed.PaymentSheetDefinitionId,
            Name = ApprovalSeed.PaymentSheetDefinitionName,
            DocumentType = ApprovalSeed.PaymentSheetDocumentType,
            VersionNumber = 1,
            Status = WorkflowDefinitionStatus.Active,
            Version = 1,
        });
    }
}

public class WorkflowStepConfiguration : IEntityTypeConfiguration<WorkflowStep>
{
    public void Configure(EntityTypeBuilder<WorkflowStep> builder)
    {
        builder.ToTable("workflow_steps", table => table.HasCheckConstraint(
            "ck_workflow_steps_approver",
            "(approver_role_code IS NULL) <> (approver_user_id IS NULL)"));

        builder.Property(s => s.Name).HasMaxLength(200);
        builder.Property(s => s.ApproverRoleCode).HasMaxLength(50);
        builder.HasIndex(s => new { s.WorkflowDefinitionId, s.OrderNo }).IsUnique();
        builder.HasOne(s => s.WorkflowDefinition)
            .WithMany(d => d.Steps)
            .HasForeignKey(s => s.WorkflowDefinitionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasData(
            new
            {
                Id = ApprovalSeed.PriceListDirectorStepId,
                WorkflowDefinitionId = ApprovalSeed.PriceListDefinitionId,
                OrderNo = 1,
                Name = "Ban Giám đốc",
                ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code,
            },
            new
            {
                Id = ApprovalSeed.PhapCheStepId,
                WorkflowDefinitionId = ApprovalSeed.ContractDefinitionId,
                OrderNo = 1,
                Name = "Pháp chế",
                ApproverRoleCode = IdentitySeed.Roles.NhanVienPhapChe.Code,
            },
            new
            {
                Id = ApprovalSeed.BanGiamDocStepId,
                WorkflowDefinitionId = ApprovalSeed.ContractDefinitionId,
                OrderNo = 2,
                Name = "Ban Giám đốc",
                ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code,
            },
            new
            {
                Id = ApprovalSeed.AddendumPhapCheStepId,
                WorkflowDefinitionId = ApprovalSeed.AddendumDefinitionId,
                OrderNo = 1,
                Name = "Pháp chế",
                ApproverRoleCode = IdentitySeed.Roles.NhanVienPhapChe.Code,
            },
            new
            {
                Id = ApprovalSeed.AddendumBanGiamDocStepId,
                WorkflowDefinitionId = ApprovalSeed.AddendumDefinitionId,
                OrderNo = 2,
                Name = "Ban Giám đốc",
                ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code,
            },
            new
            {
                Id = ApprovalSeed.PaymentSheetDirectorStepId,
                WorkflowDefinitionId = ApprovalSeed.PaymentSheetDefinitionId,
                OrderNo = 1,
                Name = "Ban Giám đốc",
                ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code,
            });
    }
}

public class ApprovalInstanceConfiguration : IEntityTypeConfiguration<ApprovalInstance>
{
    public void Configure(EntityTypeBuilder<ApprovalInstance> builder)
    {
        builder.ToTable("approval_instances");
        builder.Property(i => i.DocumentType).HasMaxLength(50);
        builder.Property(i => i.WorkflowVersionNumber).HasDefaultValue(1);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(30);

        // Mỗi Hồ sơ chỉ có tối đa một Lượt duyệt đang chạy (ADR 0005), chặn ngay ở DB bằng
        // ràng buộc duy nhất có điều kiện.
        builder.HasIndex(i => new { i.DocumentType, i.DocumentId })
            .IsUnique()
            .HasFilter("status = 'Running'")
            .HasDatabaseName("ux_approval_instances_running_document");

        builder.HasIndex(i => i.SubmittedByUserId);

        builder.HasOne(i => i.WorkflowDefinition)
            .WithMany()
            .HasForeignKey(i => i.WorkflowDefinitionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ApprovalInstanceStepConfiguration : IEntityTypeConfiguration<ApprovalInstanceStep>
{
    public void Configure(EntityTypeBuilder<ApprovalInstanceStep> builder)
    {
        builder.ToTable("approval_instance_steps");
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(s => s.Action).HasConversion<string>().HasMaxLength(30);
        builder.Property(s => s.Reason).HasMaxLength(1000);

        builder.HasIndex(s => new { s.ApprovalInstanceId, s.OrderNo }).IsUnique();

        builder.HasOne(s => s.ApprovalInstance)
            .WithMany(i => i.Steps)
            .HasForeignKey(s => s.ApprovalInstanceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.WorkflowStep)
            .WithMany()
            .HasForeignKey(s => s.WorkflowStepId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ApprovalStepApproverConfiguration : IEntityTypeConfiguration<ApprovalStepApprover>
{
    public void Configure(EntityTypeBuilder<ApprovalStepApprover> builder)
    {
        builder.ToTable("approval_step_approvers");
        builder.HasIndex(a => new { a.ApprovalInstanceStepId, a.UserId }).IsUnique();

        builder.HasOne(a => a.ApprovalInstanceStep)
            .WithMany(s => s.Approvers)
            .HasForeignKey(a => a.ApprovalInstanceStepId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
