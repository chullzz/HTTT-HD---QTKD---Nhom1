using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>
/// Nạp 32 Lượt duyệt mẫu (kèm các Bước duyệt và danh sách Người duyệt đã chốt) khớp 100% trạng thái
/// của toàn bộ Hợp đồng, Phụ lục và Bảng giá đã gửi duyệt ở môi trường Development (TASK-102, TASK-82, ADR 0005, ADR 0006).
/// </summary>
public sealed class ApprovalDevSeed(
    AppDbContext db,
    TimeProvider clock,
    ILogger<ApprovalDevSeed> logger) : IDevBusinessSeeder
{
    // 8 Id gốc từ TASK-102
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
        await SeedPaymentSheetWorkflowAsync(cancellationToken);

        if (await db.Set<ApprovalInstance>().AnyAsync(cancellationToken))
        {
            logger.LogInformation("Bỏ qua seed bảng approval_instances vì đã có dữ liệu.");
            return;
        }

        var now = clock.GetUtcNow();
        var existingContractIds = await db.Set<Contract>().AsNoTracking()
            .Where(c => ContractDevSeed.AllIds.Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSetAsync(cancellationToken);

        var existingPriceListIds = await db.Set<PriceList>().AsNoTracking()
            .Where(p => PricingDevSeed.AllPriceListIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToHashSetAsync(cancellationToken);

        var instances = new List<ApprovalInstance>();
        var skipped = 0;
        var stepSeq = 1;

        Guid NextStepId() => Guid.Parse($"42000000-0000-0000-0000-{stepSeq++:000000000000}");

        void AddContractInstance(
            Guid instanceId,
            Guid contractId,
            string docType,
            Guid workflowId,
            Guid submittedBy,
            ApprovalInstanceStatus status,
            DateTimeOffset submittedAt,
            DateTimeOffset? completedAt,
            List<ApprovalInstanceStep> steps)
        {
            if (!existingContractIds.Contains(contractId))
            {
                skipped++;
                return;
            }

            instances.Add(new ApprovalInstance
            {
                Id = instanceId,
                DocumentType = docType,
                DocumentId = contractId,
                WorkflowDefinitionId = workflowId,
                Status = status,
                SubmittedByUserId = submittedBy,
                SubmittedAtUtc = submittedAt,
                CompletedAtUtc = completedAt,
                Steps = steps,
            });
        }

        void AddApprovedContract(Guid instanceId, Guid contractId, bool isAddendum, Guid submittedBy, DateTimeOffset submittedAt)
        {
            var docType = isAddendum ? ApprovalSeed.AddendumDocumentType : ApprovalSeed.ContractDocumentType;
            var wfId = isAddendum ? ApprovalSeed.AddendumDefinitionId : ApprovalSeed.ContractDefinitionId;
            var s1Def = isAddendum ? ApprovalSeed.AddendumPhapCheStepId : ApprovalSeed.PhapCheStepId;
            var s2Def = isAddendum ? ApprovalSeed.AddendumBanGiamDocStepId : ApprovalSeed.BanGiamDocStepId;

            AddContractInstance(
                instanceId, contractId, docType, wfId, submittedBy, ApprovalInstanceStatus.Approved,
                submittedAt, submittedAt.AddDays(1),
                [
                    Step(NextStepId(), instanceId, s1Def, 1, ApprovalStepStatus.Completed,
                        [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id],
                        IdentitySeed.Users.QuocMinh.Id, submittedAt.AddHours(6), ApprovalAction.Approve,
                        "Điều khoản pháp lý đầy đủ, phù hợp quy định."),
                    Step(NextStepId(), instanceId, s2Def, 2, ApprovalStepStatus.Completed,
                        [IdentitySeed.Users.DucHung.Id],
                        IdentitySeed.Users.DucHung.Id, submittedAt.AddDays(1), ApprovalAction.Approve,
                        "Đồng ý phê duyệt thực hiện."),
                ]);
        }

        void AddPriceListInstance(
            Guid instanceId,
            Guid priceListId,
            Guid submittedBy,
            ApprovalInstanceStatus status,
            DateTimeOffset submittedAt,
            DateTimeOffset? completedAt,
            ApprovalStepStatus stepStatus,
            ApprovalAction? action,
            string? reason)
        {
            if (!existingPriceListIds.Contains(priceListId))
            {
                skipped++;
                return;
            }

            instances.Add(new ApprovalInstance
            {
                Id = instanceId,
                DocumentType = ApprovalSeed.PriceListDocumentType,
                DocumentId = priceListId,
                WorkflowDefinitionId = ApprovalSeed.PriceListDefinitionId,
                Status = status,
                SubmittedByUserId = submittedBy,
                SubmittedAtUtc = submittedAt,
                CompletedAtUtc = completedAt,
                Steps =
                [
                    Step(NextStepId(), instanceId, ApprovalSeed.PriceListDirectorStepId, 1, stepStatus,
                        [IdentitySeed.Users.DucHung.Id],
                        completedAt is not null ? IdentitySeed.Users.DucHung.Id : null,
                        completedAt, action, reason),
                ],
            });
        }

        // === A. HỢP ĐỒNG GỐC ===
        // 1. Đang chờ Pháp chế duyệt (2 hồ sơ)
        AddContractInstance(
            PendingContractInstanceId, ContractDevSeed.PendingApprovalContractId,
            ApprovalSeed.ContractDocumentType, ApprovalSeed.ContractDefinitionId,
            IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Running, now.AddDays(-3), null,
            [
                Step(NextStepId(), PendingContractInstanceId, ApprovalSeed.PhapCheStepId, 1, ApprovalStepStatus.InProgress,
                    [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id]),
                Step(NextStepId(), PendingContractInstanceId, ApprovalSeed.BanGiamDocStepId, 2, ApprovalStepStatus.Pending, []),
            ]);

        var pendingLegal2Id = Guid.Parse("41000000-0000-0000-0000-000000000009");
        AddContractInstance(
            pendingLegal2Id, ContractDevSeed.PendingLegalContract2Id,
            ApprovalSeed.ContractDocumentType, ApprovalSeed.ContractDefinitionId,
            IdentitySeed.Users.VanBinh.Id, ApprovalInstanceStatus.Running, now.AddDays(-2), null,
            [
                Step(NextStepId(), pendingLegal2Id, ApprovalSeed.PhapCheStepId, 1, ApprovalStepStatus.InProgress,
                    [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id]),
                Step(NextStepId(), pendingLegal2Id, ApprovalSeed.BanGiamDocStepId, 2, ApprovalStepStatus.Pending, []),
            ]);

        // 2. Đã qua Pháp chế, đang chờ Ban Giám đốc duyệt (1 hồ sơ)
        var pendingDirectorId = Guid.Parse("41000000-0000-0000-0000-000000000010");
        AddContractInstance(
            pendingDirectorId, ContractDevSeed.PendingDirectorContractId,
            ApprovalSeed.ContractDocumentType, ApprovalSeed.ContractDefinitionId,
            IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Running, now.AddDays(-4), null,
            [
                Step(NextStepId(), pendingDirectorId, ApprovalSeed.PhapCheStepId, 1, ApprovalStepStatus.Completed,
                    [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id],
                    IdentitySeed.Users.ThiTrang.Id, now.AddDays(-3), ApprovalAction.Approve,
                    "Hồ sơ pháp lý và điều khoản thuê thiết bị hợp lệ, chuyển Ban Giám đốc phê duyệt."),
                Step(NextStepId(), pendingDirectorId, ApprovalSeed.BanGiamDocStepId, 2, ApprovalStepStatus.InProgress,
                    [IdentitySeed.Users.DucHung.Id]),
            ]);

        // 3. Yêu cầu sửa (2 hồ sơ)
        AddContractInstance(
            RevisionContractInstanceId, ContractDevSeed.RevisionRequestedContractId,
            ApprovalSeed.ContractDocumentType, ApprovalSeed.ContractDefinitionId,
            IdentitySeed.Users.VanBinh.Id, ApprovalInstanceStatus.RevisionRequested, now.AddDays(-7), now.AddDays(-6),
            [
                Step(NextStepId(), RevisionContractInstanceId, ApprovalSeed.PhapCheStepId, 1, ApprovalStepStatus.Completed,
                    [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id],
                    IdentitySeed.Users.QuocMinh.Id, now.AddDays(-6), ApprovalAction.RequestRevision,
                    "Đề nghị bổ sung điều khoản phạt chậm thanh toán và làm rõ phụ phí lưu bãi quá hạn."),
                Step(NextStepId(), RevisionContractInstanceId, ApprovalSeed.BanGiamDocStepId, 2, ApprovalStepStatus.Pending, []),
            ]);

        var revision2Id = Guid.Parse("41000000-0000-0000-0000-000000000011");
        AddContractInstance(
            revision2Id, ContractDevSeed.RevisionRequestedContract2Id,
            ApprovalSeed.ContractDocumentType, ApprovalSeed.ContractDefinitionId,
            IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.RevisionRequested, now.AddDays(-5), now.AddDays(-4),
            [
                Step(NextStepId(), revision2Id, ApprovalSeed.PhapCheStepId, 1, ApprovalStepStatus.Completed,
                    [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id],
                    IdentitySeed.Users.ThiTrang.Id, now.AddDays(-4), ApprovalAction.RequestRevision,
                    "Cần bổ sung giấy ủy quyền của Tổng công ty cho Chi nhánh Cát Lái ký kết hợp đồng."),
                Step(NextStepId(), revision2Id, ApprovalSeed.BanGiamDocStepId, 2, ApprovalStepStatus.Pending, []),
            ]);

        // 4. Từ chối (1 hồ sơ)
        AddContractInstance(
            RejectedContractInstanceId, ContractDevSeed.RejectedContractId,
            ApprovalSeed.ContractDocumentType, ApprovalSeed.ContractDefinitionId,
            IdentitySeed.Users.VanBinh.Id, ApprovalInstanceStatus.Rejected, now.AddDays(-11), now.AddDays(-10),
            [
                Step(NextStepId(), RejectedContractInstanceId, ApprovalSeed.PhapCheStepId, 1, ApprovalStepStatus.Completed,
                    [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id],
                    IdentitySeed.Users.ThiTrang.Id, now.AddDays(-10).AddHours(-4), ApprovalAction.Approve,
                    "Hồ sơ pháp lý hợp lệ."),
                Step(NextStepId(), RejectedContractInstanceId, ApprovalSeed.BanGiamDocStepId, 2, ApprovalStepStatus.Completed,
                    [IdentitySeed.Users.DucHung.Id],
                    IdentitySeed.Users.DucHung.Id, now.AddDays(-10), ApprovalAction.Reject,
                    "Năng lực kho lạnh khu vực yêu cầu đã kín công suất trong quý tới."),
            ]);

        // 5. Đã duyệt / Hiệu lực / Hết hạn (9 Hợp đồng gốc)
        AddApprovedContract(ApprovedContractInstanceId, ContractDevSeed.ApprovedContractId, false, IdentitySeed.Users.MinhAnh.Id, now.AddDays(-6));
        AddApprovedContract(ActiveContractInstanceId, ContractDevSeed.ActiveContractId, false, IdentitySeed.Users.MinhAnh.Id, now.AddDays(-123));
        AddApprovedContract(ExpiredContractInstanceId, ContractDevSeed.ExpiredContractId, false, IdentitySeed.Users.MinhAnh.Id, now.AddDays(-403));
        AddApprovedContract(Guid.Parse("41000000-0000-0000-0000-000000000012"), ContractDevSeed.ActiveContract2Id, false, IdentitySeed.Users.VanBinh.Id, now.AddDays(-98));
        AddApprovedContract(Guid.Parse("41000000-0000-0000-0000-000000000013"), ContractDevSeed.ActiveContract3Id, false, IdentitySeed.Users.MinhAnh.Id, now.AddDays(-83));
        AddApprovedContract(Guid.Parse("41000000-0000-0000-0000-000000000014"), ContractDevSeed.ActiveContract4Id, false, IdentitySeed.Users.MinhAnh.Id, now.AddDays(-73));
        AddApprovedContract(Guid.Parse("41000000-0000-0000-0000-000000000015"), ContractDevSeed.ApprovedContract2Id, false, IdentitySeed.Users.MinhAnh.Id, now.AddDays(-8));
        AddApprovedContract(Guid.Parse("41000000-0000-0000-0000-000000000016"), ContractDevSeed.ApprovedContract3Id, false, IdentitySeed.Users.VanBinh.Id, now.AddDays(-9));
        AddApprovedContract(Guid.Parse("41000000-0000-0000-0000-000000000017"), ContractDevSeed.ExpiredContract2Id, false, IdentitySeed.Users.VanBinh.Id, now.AddDays(-393));

        // === B. PHỤ LỤC HỢP ĐỒNG ===
        AddApprovedContract(Guid.Parse("41000000-0000-0000-0000-000000000018"), ContractDevSeed.ActiveAddendumId, true, IdentitySeed.Users.MinhAnh.Id, now.AddDays(-49));
        AddApprovedContract(Guid.Parse("41000000-0000-0000-0000-000000000019"), ContractDevSeed.ApprovedAddendumId, true, IdentitySeed.Users.VanBinh.Id, now.AddDays(-4));

        var pendingAddendumInstId = Guid.Parse("41000000-0000-0000-0000-000000000020");
        AddContractInstance(
            pendingAddendumInstId, ContractDevSeed.PendingAddendumId,
            ApprovalSeed.AddendumDocumentType, ApprovalSeed.AddendumDefinitionId,
            IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Running, now.AddDays(-1), null,
            [
                Step(NextStepId(), pendingAddendumInstId, ApprovalSeed.AddendumPhapCheStepId, 1, ApprovalStepStatus.InProgress,
                    [IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id]),
                Step(NextStepId(), pendingAddendumInstId, ApprovalSeed.AddendumBanGiamDocStepId, 2, ApprovalStepStatus.Pending, []),
            ]);

        // === C. BẢNG GIÁ (14 bảng giá đã gửi duyệt) ===
        AddPriceListInstance(ActivePriceListInstanceId, PricingDevSeed.ActivePriceListId, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Approved, now.AddDays(-91), now.AddDays(-91).AddHours(4), ApprovalStepStatus.Completed, ApprovalAction.Approve, "Đồng ý biểu giá áp dụng.");
        AddPriceListInstance(ApprovedPriceListInstanceId, PricingDevSeed.ApprovedPriceListId, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Approved, now.AddDays(-3), now.AddDays(-3).AddHours(4), ApprovalStepStatus.Completed, ApprovalAction.Approve, "Đồng ý biểu giá áp dụng.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000021"), PricingDevSeed.ActivePriceList2Id, IdentitySeed.Users.VanBinh.Id, ApprovalInstanceStatus.Approved, now.AddDays(-96), now.AddDays(-96).AddHours(3), ApprovalStepStatus.Completed, ApprovalAction.Approve, "Phê duyệt biểu giá tuyến Hải Phòng.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000022"), PricingDevSeed.ActivePriceList3Id, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Approved, now.AddDays(-81), now.AddDays(-81).AddHours(5), ApprovalStepStatus.Completed, ApprovalAction.Approve, "Phê duyệt biểu giá container lạnh Gemadept.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000023"), PricingDevSeed.ActivePriceList4Id, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Approved, now.AddDays(-71), now.AddDays(-71).AddHours(2), ApprovalStepStatus.Completed, ApprovalAction.Approve, "Phê duyệt biểu giá kho ngoại quan Sotrans.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000024"), PricingDevSeed.ApprovedPriceList2Id, IdentitySeed.Users.VanBinh.Id, ApprovalInstanceStatus.Approved, now.AddDays(-5), now.AddDays(-4), ApprovalStepStatus.Completed, ApprovalAction.Approve, "Phê duyệt biểu giá Transimex.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000025"), PricingDevSeed.PendingPriceList1Id, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Running, now.AddDays(-1), null, ApprovalStepStatus.InProgress, null, null);
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000026"), PricingDevSeed.PendingPriceList2Id, IdentitySeed.Users.VanBinh.Id, ApprovalInstanceStatus.Running, now.AddDays(-2), null, ApprovalStepStatus.InProgress, null, null);
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000027"), PricingDevSeed.RevisionPriceList1Id, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.RevisionRequested, now.AddDays(-5), now.AddDays(-4), ApprovalStepStatus.Completed, ApprovalAction.RequestRevision, "Đơn giá thuê xe nâng thấp hơn định mức giờ máy, đề nghị điều chỉnh tăng tối thiểu 10%.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000028"), PricingDevSeed.RevisionPriceList2Id, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.RevisionRequested, now.AddDays(-4), now.AddDays(-3), ApprovalStepStatus.Completed, ApprovalAction.RequestRevision, "Bổ sung quy định phụ phí nhiên liệu khi giá dầu biến động trên 10%.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000029"), PricingDevSeed.RejectedPriceList1Id, IdentitySeed.Users.VanBinh.Id, ApprovalInstanceStatus.Rejected, now.AddDays(-10), now.AddDays(-9), ApprovalStepStatus.Completed, ApprovalAction.Reject, "Mức chiết khấu vượt khung quy định của Ban Giám đốc.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000030"), PricingDevSeed.RejectedPriceList2Id, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Rejected, now.AddDays(-9), now.AddDays(-8), ApprovalStepStatus.Completed, ApprovalAction.Reject, "Cần tách riêng đơn giá vận chuyển đường bộ và phí nâng hạ bãi.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000031"), PricingDevSeed.SupersededPriceListId, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Approved, now.AddDays(-121), now.AddDays(-121).AddHours(3), ApprovalStepStatus.Completed, ApprovalAction.Approve, "Phê duyệt biểu giá phiên bản 1.");
        AddPriceListInstance(Guid.Parse("41000000-0000-0000-0000-000000000032"), PricingDevSeed.ExpiredPriceListId, IdentitySeed.Users.MinhAnh.Id, ApprovalInstanceStatus.Approved, now.AddDays(-401), now.AddDays(-401).AddHours(3), ApprovalStepStatus.Completed, ApprovalAction.Approve, "Phê duyệt biểu giá năm trước.");

        if (skipped > 0)
        {
            logger.LogWarning(
                "Bỏ qua {SkippedCount} bản ghi approval_instances vì thiếu Hợp đồng hoặc Bảng giá mẫu tương ứng.",
                skipped);
        }

        if (instances.Count > 0)
        {
            db.AddRange(instances);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Quy trình một bước cho Bảng thanh toán, chỉ nạp ở Development (môi trường khác do Quản trị hệ thống cấu hình).
    /// Đặt trước khi kiểm tra Lượt duyệt để cơ sở dữ liệu dev đã có dữ liệu vẫn nhận được quy trình.
    /// </summary>
    private async Task SeedPaymentSheetWorkflowAsync(CancellationToken cancellationToken)
    {
        if (await db.Set<WorkflowDefinition>().AnyAsync(d => d.DocumentType == ApprovalSeed.PaymentSheetDocumentType, cancellationToken))
        {
            return;
        }

        db.Add(new WorkflowDefinition
        {
            Id = ApprovalSeed.PaymentSheetDefinitionId,
            Name = ApprovalSeed.PaymentSheetDefinitionName,
            DocumentType = ApprovalSeed.PaymentSheetDocumentType,
            Steps =
            [
                new WorkflowStep
                {
                    Id = ApprovalSeed.PaymentSheetDirectorStepId,
                    OrderNo = 1,
                    Name = "Ban Giám đốc",
                    ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code,
                },
            ],
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static ApprovalInstanceStep Step(
        Guid id,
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
        return new ApprovalInstanceStep
        {
            Id = id,
            ApprovalInstanceId = instanceId,
            WorkflowStepId = workflowStepId,
            OrderNo = orderNo,
            Status = status,
            CompletedByUserId = completedBy,
            CompletedAtUtc = completedAt,
            Action = action,
            Reason = reason,
            Approvers = approverIds.Select(userId => new ApprovalStepApprover
            {
                ApprovalInstanceStepId = id,
                UserId = userId,
            }).ToList(),
        };
    }
}
