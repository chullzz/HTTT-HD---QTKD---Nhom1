using System.Security.Cryptography;
using System.Text;

namespace Qtkd.Api.System;

/// <summary>
/// Hằng số 5 trạng thái Phiên ký điện tử theo ADR 0015 (TASK-49, TASK-62).
/// </summary>
public static class EsignSessionStatuses
{
    /// <summary>Chờ gửi ký: Phiên và OutboxEvent đã lưu, đang chờ tạo giao dịch ký.</summary>
    public const string PendingSend = "PendingSend";

    /// <summary>Đang ký: Dịch vụ đã tạo giao dịch, đang chờ Lượt ký hiện tại.</summary>
    public const string Signing = "Signing";

    /// <summary>Ký thành công: Dịch vụ xác nhận chữ ký của lượt cuối.</summary>
    public const string Signed = "Signed";

    /// <summary>Ký thất bại: Gửi thất bại, ký thất bại hoặc hết hạn.</summary>
    public const string Failed = "Failed";

    /// <summary>Hủy ký: Người phụ trách hủy hoặc người ký từ chối hợp lệ.</summary>
    public const string Cancelled = "Cancelled";

    public static readonly string[] All =
    [
        PendingSend,
        Signing,
        Signed,
        Failed,
        Cancelled,
    ];

    public static readonly string[] ActiveStatuses =
    [
        PendingSend,
        Signing,
    ];
}

/// <summary>
/// Hằng số trạng thái cho từng Lượt ký trong <see cref="EsignSession.SignRounds"/>.
/// </summary>
public static class EsignSignRoundStatuses
{
    public const string Pending = "Pending";
    public const string InProgress = "InProgress";
    public const string Signed = "Signed";
    public const string Declined = "Declined";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";
}

/// <summary>
/// Hằng số bên ký trong luồng ký điện tử hai bên (ADR 0015: Ban Giám đốc → Khách hàng).
/// </summary>
public static class EsignSignerParties
{
    public const string Director = "Director";
    public const string Customer = "Customer";
}

/// <summary>
/// Phần tử cấu trúc JSONB của một Lượt ký trong <see cref="EsignSession.SignRounds"/>.
/// </summary>
public sealed record EsignSignRoundItem(
    int Order,
    string Party,
    string SignerName,
    string SignerEmail,
    Guid? SignerUserId,
    string Status,
    DateTimeOffset? SignedAt,
    string? Note = null,
    string? CallbackEventId = null);

/// <summary>
/// Cấu hình Mock Webhook cho kiểm thử tích hợp ký điện tử ở môi trường phát triển (TASK-62, ADR 0015).
/// Đọc từ mục <c>Esign:MockWebhook</c> trong <c>appsettings.json</c> / biến môi trường <c>Esign__MockWebhook__*</c>.
/// </summary>
public sealed class EsignMockWebhookOptions
{
    public const string SectionName = "Esign:MockWebhook";
    public const int MinimumSigningKeyLength = 16;

    /// <summary>Bật/tắt chế độ mock webhook (mặc định tắt ở Production, bật ở Development).</summary>
    public bool Enabled { get; set; }

    /// <summary>Đường dẫn callback webhook nhận kết quả ký điện tử.</summary>
    public string CallbackPath { get; set; } = "/api/v1/esign/webhook/callback";

    /// <summary>Tên HTTP header chứa chữ ký HMAC-SHA256 của payload webhook.</summary>
    public string SignatureHeader { get; set; } = "X-Esign-Signature";

    /// <summary>
    /// Khóa dùng để ký và xác thực payload mock webhook.
    /// Không đặt bí mật thật trong source; ở Development nếu để trống sẽ tự sinh khóa ngẫu nhiên lúc khởi động.
    /// </summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Độ trễ mô phỏng (ms) khi giả lập gửi webhook trong kiểm thử tích hợp.</summary>
    public int SimulatedDelayMs { get; set; }

    /// <summary>Thời gian chờ tối đa (giây) khi gọi webhook.</summary>
    public int TimeoutSeconds { get; set; } = 15;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(CallbackPath) || !CallbackPath.StartsWith('/'))
        {
            throw new InvalidOperationException("Esign:MockWebhook:CallbackPath phải là đường dẫn bắt đầu bằng '/'.");
        }

        if (string.IsNullOrWhiteSpace(SignatureHeader))
        {
            throw new InvalidOperationException("Esign:MockWebhook:SignatureHeader không được để trống.");
        }

        if (SimulatedDelayMs < 0)
        {
            throw new InvalidOperationException("Esign:MockWebhook:SimulatedDelayMs phải lớn hơn hoặc bằng 0.");
        }

        if (TimeoutSeconds <= 0)
        {
            throw new InvalidOperationException("Esign:MockWebhook:TimeoutSeconds phải lớn hơn 0.");
        }
    }
}

/// <summary>
/// Payload chuẩn mô phỏng callback từ Dịch vụ ký điện tử (ADR 0015, UC-17, UC-60).
/// </summary>
public sealed record MockEsignWebhookPayload(
    string EventId,
    string ExternalTransactionId,
    Guid SessionId,
    string PdfHash,
    int RoundOrder,
    string SignerEmail,
    string Outcome,
    string? FailureReason,
    DateTimeOffset OccurredAtUtc);

/// <summary>
/// Tiện ích tạo và xác thực chữ ký HMAC-SHA256 cho webhook ký điện tử (ADR 0015).
/// </summary>
public static class EsignWebhookSignature
{
    public const string Prefix = "sha256=";

    public static string ComputeSignature(string rawPayload, string signingKey)
        => ComputeSignature(Encoding.UTF8.GetBytes(rawPayload), signingKey);

    private static string ComputeSignature(ReadOnlySpan<byte> rawPayload, string signingKey)
    {
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            throw new ArgumentException("Khóa ký webhook không được để trống.", nameof(signingKey));
        }

        var keyBytes = Encoding.UTF8.GetBytes(signingKey);
        var hashBytes = HMACSHA256.HashData(keyBytes, rawPayload);
        return Prefix + Convert.ToHexStringLower(hashBytes);
    }

    public static bool VerifySignature(string rawPayload, string? signatureHeaderValue, string signingKey)
        => VerifySignature(Encoding.UTF8.GetBytes(rawPayload), signatureHeaderValue, signingKey);

    public static bool VerifySignature(ReadOnlySpan<byte> rawPayload, string? signatureHeaderValue, string signingKey)
    {
        if (string.IsNullOrWhiteSpace(signatureHeaderValue) || string.IsNullOrWhiteSpace(signingKey))
        {
            return false;
        }

        var expected = ComputeSignature(rawPayload, signingKey);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(signatureHeaderValue.Trim());
        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
