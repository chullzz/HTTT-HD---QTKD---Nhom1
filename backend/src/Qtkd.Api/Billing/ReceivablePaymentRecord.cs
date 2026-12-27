using System.Text.Json;
using Qtkd.Api.Attachments;

namespace Qtkd.Api.Billing;

/// <summary>
/// Một Khoản thanh toán của khách hàng trong <see cref="Receivable.PaymentRecords"/> (UC-45). Dữ liệu mẫu cũ chỉ có
/// <c>paidAt</c>, <c>amount</c>, <c>method</c>, <c>note</c> nên các trường còn lại được phép vắng.
/// </summary>
public sealed record ReceivablePaymentRecord(
    DateTimeOffset PaidAt,
    decimal Amount,
    string? Method = null,
    string? Note = null,
    Guid? Id = null,
    string? DocumentNumber = null,
    IReadOnlyList<StoredAttachment>? Attachments = null,
    Guid? RecordedBy = null,
    DateTimeOffset? RecordedAt = null,
    Guid? IdempotencyKey = null,
    string? RequestHash = null)
{
    public static List<ReceivablePaymentRecord> ListFromJson(string json) =>
        JsonSerializer.Deserialize<List<ReceivablePaymentRecord>>(json, JsonSerializerOptions.Web) ?? [];
}
