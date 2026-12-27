using System.Text.Json.Nodes;

namespace Qtkd.Api.Operations;

public class ProductionPeriod
{
    public Guid Id { get; set; }
    public Guid ContractId { get; set; }
    public required string PeriodName { get; set; }
    public DateTimeOffset PeriodStart { get; set; }
    public DateTimeOffset PeriodEnd { get; set; }
    public bool IsLocked { get; set; }
    public Guid? LockedBy { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public string ReconciliationStatus { get; set; } = "PendingReconciliation";
    public int StatementVersion { get; set; }
    public DateTimeOffset? ReconciliationSentAt { get; set; }
    public DateTimeOffset? ReconciliationDueAt { get; set; }
    public string StatementAttachments { get; set; } = "[]"; // JSONB array of current statement PDF/Excel files
    public string ReconciliationAttachments { get; set; } = "[]"; // JSONB array of manual customer confirmation/dispute evidence
    public string ReconciliationLog { get; set; } = "[]"; // JSONB array of reconciliation history
    public string Warnings { get; set; } = "[]"; // JSONB array of warnings
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>Kỳ đang chờ khách hàng đối soát hoặc đã đồng ý mà bị thêm/sửa sản lượng thì hủy bản kê cũ (UC-33 A8, UC-34 A8).</summary>
    public bool ApplyReconciliationReset(string action, string reason, Guid actorUserId, DateTimeOffset now)
    {
        if (!ReconciliationStatuses.IsResetBySupplement(ReconciliationStatus))
        {
            return false;
        }

        var log = JsonNode.Parse(string.IsNullOrWhiteSpace(ReconciliationLog) ? "[]" : ReconciliationLog) as JsonArray ?? [];
        log.Add(new JsonObject
        {
            ["action"] = action,
            ["previousStatus"] = ReconciliationStatus,
            ["newStatus"] = ReconciliationStatuses.PendingReReconciliation,
            ["reason"] = reason,
            ["by"] = actorUserId,
            ["at"] = now,
        });

        ReconciliationLog = log.ToJsonString();
        ReconciliationStatus = ReconciliationStatuses.PendingReReconciliation;
        UpdatedAt = now;
        return true;
    }
}
