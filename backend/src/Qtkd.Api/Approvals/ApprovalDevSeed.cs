using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>
/// Nạp Lượt duyệt mẫu khớp trạng thái của các Hợp đồng và Bảng giá seed ở môi trường Development (TASK-102, ADR 0005, ADR 0006),
/// để màn hình Chờ duyệt, Chi tiết phê duyệt và góp ý Yêu cầu sửa hiển thị đầy đủ lịch sử.
/// </summary>
public sealed class ApprovalDevSeed(AppDbContext db, TimeProvider clock) : IDevBusinessSeeder
{
    public static readonly Guid PendingContractInstanceId = Guid.Parse("41000000-0000-0000-0000-000000000001");
    public static readonly Guid RevisionContractInstanceId = Guid.Parse("41000000-0000-0000-0000-000000000002");
    public static readonly Guid RejectedContractInstanceId = Guid.Parse("41000000-0000-0000-0000-000000000003");
    public static readonly Guid ApprovedContractInstanceId = Guid.Parse("41000000-0000-0000-0000-000000000004");
    public static readonly Guid ActiveContractInstanceId = Guid.Parse("41000000-0000-0000-0000-000000000005");
    public static readonly Guid ExpiredContractInstanceId = Guid.Parse("41000000-0000-0000-0000-000000000006");
    public static readonly Guid ActivePriceListInstanceId = Guid.Parse("41000000-0000-0000-0000-000000000007");
    public static readonly Guid ApprovedPriceListInstanceId = Guid.Parse("41000000-0000-0000-0000-000000000008");

    public int Order => 50;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var added = false;

        // 1. Hợp đồng Chờ duyệt: đang ở bước 1 (Pháp chế), chốt Người duyệt Quốc Minh & Thị Trang
        added |= await AddContractInstanceIfMissingAsync(
            PendingContractInstanceId,
            ContractDevSeed.PendingApprovalContractId,
            IdentitySeed.Users.MinhAnh.Id,
            ApprovalInstanceStatus.Running,
            now.AddDays(-3),
            completedAt: null,
            steps:
            [
                Step(
                    "42000000-0000-0000-0000-000000000001",
                    PendingContractInstanceId,
                    ApprovalSeed.PhapCheStepId,
                    1,
                    ApprovalStepStatus.InProgress,
                    approverIds: [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id]),
                Step(
                    "42000000-0000-0000-0000-000000000002",
                    PendingContractInstanceId,
                    ApprovalSeed.BanGiamDocStepId,
                    2,
                    ApprovalStepStatus.Pending,
                    approverIds: []),
            ],
            cancellationToken);

        // 2. Hợp đồng Yêu cầu sửa: Pháp chế trả về kèm góp ý
        added |= await AddContractInstanceIfMissingAsync(
            RevisionContractInstanceId,
            ContractDevSeed.RevisionRequestedContractId,
            IdentitySeed.Users.VanBinh.Id,
            ApprovalInstanceStatus.RevisionRequested,
            now.AddDays(-7),
            completedAt: now.AddDays(-6),
            steps:
            [
                Step(
                    "42000000-0000-0000-0000-000000000003",
                    RevisionContractInstanceId,
                    ApprovalSeed.PhapCheStepId,
                    1,
                    ApprovalStepStatus.Completed,
                    approverIds: [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id],
                    completedBy: IdentitySeed.Users.QuocMinh.Id,
                    completedAt: now.AddDays(-6),
                    action: ApprovalAction.RequestRevision,
                    reason: "Đề nghị bổ sung điều khoản phạt chậm thanh toán và làm rõ phụ phí lưu bãi quá hạn."),
                Step(
                    "42000000-0000-0000-0000-000000000004",
                    RevisionContractInstanceId,
                    ApprovalSeed.BanGiamDocStepId,
                    2,
                    ApprovalStepStatus.Pending,
                    approverIds: []),
            ],
            cancellationToken);

        // 3. Hợp đồng Từ chối: Pháp chế đồng ý, Ban Giám đốc từ chối
        added |= await AddContractInstanceIfMissingAsync(
            RejectedContractInstanceId,
            ContractDevSeed.RejectedContractId,
            IdentitySeed.Users.VanBinh.Id,
            ApprovalInstanceStatus.Rejected,
            now.AddDays(-11),
            completedAt: now.AddDays(-10),
            steps:
            [
                Step(
                    "42000000-0000-0000-0000-000000000005",
                    RejectedContractInstanceId,
                    ApprovalSeed.PhapCheStepId,
                    1,
                    ApprovalStepStatus.Completed,
                    approverIds: [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id],
                    completedBy: IdentitySeed.Users.ThiTrang.Id,
                    completedAt: now.AddDays(-10).AddHours(-4),
                    action: ApprovalAction.Approve,
                    reason: "Hồ sơ pháp lý hợp lệ."),
                Step(
                    "42000000-0000-0000-0000-000000000006",
                    RejectedContractInstanceId,
                    ApprovalSeed.BanGiamDocStepId,
                    2,
                    ApprovalStepStatus.Completed,
                    approverIds: [IdentitySeed.Users.DucHung.Id],
                    completedBy: IdentitySeed.Users.DucHung.Id,
                    completedAt: now.AddDays(-10),
                    action: ApprovalAction.Reject,
                    reason: "Năng lực kho lạnh khu vực yêu cầu đã kín công suất trong quý tới."),
            ],
            cancellationToken);

        // 4. Hợp đồng Đã duyệt, Hiệu lực, Hết hạn: đều đã hoàn tất 2 bước phê duyệt
        added |= await AddApprovedContractHistoryAsync(
            ApprovedContractInstanceId,
            ContractDevSeed.ApprovedContractId,
            IdentitySeed.Users.MinhAnh.Id,
            now.AddDays(-6),
            "42000000-0000-0000-0000-000000000007",
            "42000000-0000-0000-0000-000000000008",
            cancellationToken);

        added |= await AddApprovedContractHistoryAsync(
            ActiveContractInstanceId,
            ContractDevSeed.ActiveContractId,
            IdentitySeed.Users.MinhAnh.Id,
            now.AddDays(-93),
            "42000000-0000-0000-0000-000000000009",
            "42000000-0000-0000-0000-000000000010",
            cancellationToken);

        added |= await AddApprovedContractHistoryAsync(
            ExpiredContractInstanceId,
            ContractDevSeed.ExpiredContractId,
            IdentitySeed.Users.MinhAnh.Id,
            now.AddDays(-403),
            "42000000-0000-0000-0000-000000000011",
            "42000000-0000-0000-0000-000000000012",
            cancellationToken);

        // 5. Lượt duyệt hoàn tất cho 2 Bảng giá đã duyệt (Active & Approved)
        added |= await AddApprovedPriceListHistoryAsync(
            ActivePriceListInstanceId,
            PricingDevSeed.ActivePriceListId,
            IdentitySeed.Users.MinhAnh.Id,
            now.AddDays(-91),
            "42000000-0000-0000-0000-000000000013",
            cancellationToken);

        added |= await AddApprovedPriceListHistoryAsync(
            ApprovedPriceListInstanceId,
            PricingDevSeed.ApprovedPriceListId,
            IdentitySeed.Users.MinhAnh.Id,
            now.AddDays(-3),
            "42000000-0000-0000-0000-000000000014",
            cancellationToken);

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private Task<bool> AddApprovedContractHistoryAsync(
        Guid instanceId,
        Guid contractId,
        Guid submittedById,
        DateTimeOffset submittedAt,
        string step1Id,
        string step2Id,
        CancellationToken cancellationToken) =>
        AddContractInstanceIfMissingAsync(
            instanceId,
            contractId,
            submittedById,
            ApprovalInstanceStatus.Approved,
            submittedAt,
            completedAt: submittedAt.AddDays(1),
            steps:
            [
                Step(
                    step1Id,
                    instanceId,
                    ApprovalSeed.PhapCheStepId,
                    1,
                    ApprovalStepStatus.Completed,
                    approverIds: [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id],
                    completedBy: IdentitySeed.Users.QuocMinh.Id,
                    completedAt: submittedAt.AddHours(6),
                    action: ApprovalAction.Approve,
                    reason: "Điều khoản pháp lý đầy đủ, phù hợp quy định."),
                Step(
                    step2Id,
                    instanceId,
                    ApprovalSeed.BanGiamDocStepId,
                    2,
                    ApprovalStepStatus.Completed,
                    approverIds: [IdentitySeed.Users.DucHung.Id],
                    completedBy: IdentitySeed.Users.DucHung.Id,
                    completedAt: submittedAt.AddDays(1),
                    action: ApprovalAction.Approve,
                    reason: "Đồng ý phê duyệt thực hiện."),
            ],
            cancellationToken);

    private async Task<bool> AddContractInstanceIfMissingAsync(
        Guid instanceId,
        Guid contractId,
        Guid submittedById,
        ApprovalInstanceStatus status,
        DateTimeOffset submittedAt,
        DateTimeOffset? completedAt,
        List<ApprovalInstanceStep> steps,
        CancellationToken cancellationToken)
    {
        if (!await db.Set<Contract>().AnyAsync(c => c.Id == contractId, cancellationToken))
        {
            return false;
        }

        if (await db.Set<ApprovalInstance>().AnyAsync(
            i => i.Id == instanceId
                || (status == ApprovalInstanceStatus.Running
                    && i.DocumentType == ApprovalSeed.ContractDocumentType
                    && i.DocumentId == contractId
                    && i.Status == ApprovalInstanceStatus.Running),
            cancellationToken))
        {
            return false;
        }

        db.Add(new ApprovalInstance
        {
            Id = instanceId,
            DocumentType = ApprovalSeed.ContractDocumentType,
            DocumentId = contractId,
            WorkflowDefinitionId = ApprovalSeed.ContractDefinitionId,
            Status = status,
            SubmittedByUserId = submittedById,
            SubmittedAtUtc = submittedAt,
            CompletedAtUtc = completedAt,
            Steps = steps,
        });
        return true;
    }

    private async Task<bool> AddApprovedPriceListHistoryAsync(
        Guid instanceId,
        Guid priceListId,
        Guid submittedById,
        DateTimeOffset submittedAt,
        string stepId,
        CancellationToken cancellationToken)
    {
        if (!await db.Set<PriceList>().AnyAsync(p => p.Id == priceListId, cancellationToken))
        {
            return false;
        }

        if (await db.Set<ApprovalInstance>().AnyAsync(i => i.Id == instanceId, cancellationToken))
        {
            return false;
        }

        db.Add(new ApprovalInstance
        {
            Id = instanceId,
            DocumentType = ApprovalSeed.PriceListDocumentType,
            DocumentId = priceListId,
            WorkflowDefinitionId = ApprovalSeed.PriceListDefinitionId,
            Status = ApprovalInstanceStatus.Approved,
            SubmittedByUserId = submittedById,
            SubmittedAtUtc = submittedAt,
            CompletedAtUtc = submittedAt.AddHours(4),
            Steps =
            [
                Step(
                    stepId,
                    instanceId,
                    ApprovalSeed.PriceListDirectorStepId,
                    1,
                    ApprovalStepStatus.Completed,
                    approverIds: [IdentitySeed.Users.DucHung.Id],
                    completedBy: IdentitySeed.Users.DucHung.Id,
                    completedAt: submittedAt.AddHours(4),
                    action: ApprovalAction.Approve,
                    reason: "Đồng ý biểu giá áp dụng."),
            ],
        });
        return true;
    }

    private static ApprovalInstanceStep Step(
        string stepId,
        Guid instanceId,
        Guid workflowStepId,
        int orderNo,
        ApprovalStepStatus status,
        Guid[] approverIds,
        Guid? completedBy = null,
        DateTimeOffset? completedAt = null,
        ApprovalAction? action = null,
        string? reason = null)
    {
        var parsedStepId = Guid.Parse(stepId);
        return new ApprovalInstanceStep
        {
            Id = parsedStepId,
            ApprovalInstanceId = instanceId,
            WorkflowStepId = workflowStepId,
            OrderNo = orderNo,
            Status = status,
            CompletedByUserId = completedBy,
            CompletedAtUtc = completedAt,
            Action = action,
            Reason = reason,
            Approvers = approverIds
                .Select((userId, index) => new ApprovalStepApprover
                {
                    Id = DeterministicApproverId(parsedStepId, index + 1),
                    ApprovalInstanceStepId = parsedStepId,
                    UserId = userId,
                })
                .ToList(),
        };
    }

    private static Guid DeterministicApproverId(Guid stepId, int ordinal)
    {
        var bytes = stepId.ToByteArray();
        bytes[0] = 0x43;
        bytes[13] = (byte)ordinal;
        return new Guid(bytes);
    }
}
