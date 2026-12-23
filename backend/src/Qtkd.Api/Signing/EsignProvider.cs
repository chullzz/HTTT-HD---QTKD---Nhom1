using System.Text.Json;
using Microsoft.Extensions.Options;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public sealed record EsignTransactionRequest(
    Guid SessionId,
    string PdfHash,
    Stream Pdf,
    IReadOnlyList<EsignSignRoundItem> Rounds);

public sealed record EsignRoundSignRequest(
    Guid SessionId,
    string ExternalTransactionId,
    string PdfHash,
    int RoundOrder,
    string SignerName,
    string SignerEmail,
    string? SignatureMethod,
    Uri? RequestBaseUri = null);
public sealed record EsignCancelTransactionRequest(
    Guid SessionId,
    string ExternalTransactionId,
    string IdempotencyKey,
    string Reason);

public interface IEsignProvider
{
    bool Enabled { get; }

    /// <summary>Use SessionId as the provider's idempotency key on every attempt.</summary>
    Task<string> CreateTransactionAsync(EsignTransactionRequest request, CancellationToken cancellationToken);

    /// <summary>Return the provider signing page URL for the active round (UC-17 step 5).</summary>
    Task<string?> CreateSigningUrlAsync(EsignRoundSignRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<string?>(null);
    }

    /// <summary>Idempotently cancel an external signing transaction using a stable event-scoped key (UC-18 step 4).</summary>
    Task CancelTransactionAsync(EsignCancelTransactionRequest request, CancellationToken cancellationToken);

    /// <summary>Authenticate the original request before returning a normalized signing result.</summary>
    EsignCallback ReadCallback(byte[] body, IHeaderDictionary headers);
}

public sealed record EsignCallback(
    string EventId,
    string ExternalTransactionId,
    Guid SessionId,
    string PdfHash,
    int RoundOrder,
    string SignerEmail,
    string Outcome,
    string? FailureReason,
    DateTimeOffset OccurredAtUtc)
{
    public const string Expired = "Expired";

    public static bool Supports(string? outcome) =>
        outcome is EsignSignRoundStatuses.Signed or EsignSignRoundStatuses.Declined
            or EsignSignRoundStatuses.Failed or Expired;
}

public sealed class MockEsignProvider(
    IHostEnvironment environment,
    IOptions<EsignMockWebhookOptions> options) : IEsignProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public bool Enabled => environment.IsDevelopment() && options.Value.Enabled;

    public Task<string> CreateTransactionAsync(EsignTransactionRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult($"MOCK-ESIGN-TX-{request.SessionId:N}");
    }

    public Task<string?> CreateSigningUrlAsync(EsignRoundSignRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enabled || string.IsNullOrWhiteSpace(options.Value.SigningKey))
        {
            return Task.FromResult<string?>(null);
        }

        var token = ComputePortalToken(request.SessionId, request.RoundOrder, request.PdfHash, options.Value.SigningKey);
        var relativePath = $"/api/v1/dev/esign/mock-webhook/sessions/{request.SessionId:D}/rounds/{request.RoundOrder}/portal?token={Uri.EscapeDataString(token)}";
        if (request.RequestBaseUri is { IsAbsoluteUri: true } baseUri)
        {
            return Task.FromResult<string?>(new Uri(baseUri, relativePath).ToString());
        }

        return Task.FromResult<string?>(relativePath);
    }

    public Task CancelTransactionAsync(EsignCancelTransactionRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            throw new EsignException(EsignError.Conflict, "esign.webhook.provider_disabled",
                "Dịch vụ ký điện tử chưa được bật.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!Enabled)
        {
            throw new EsignException(EsignError.Conflict, "esign.provider.disabled",
                "Dịch vụ ký điện tử chưa được bật.");
        }

        if (string.IsNullOrWhiteSpace(request.ExternalTransactionId))
        {
            throw new EsignException(EsignError.Invalid, "esign.provider.invalid_transaction",
                "Thiếu mã giao dịch cần hủy trên Dịch vụ ký điện tử.");
        }

        return Task.CompletedTask;
    }

    internal static string ComputePortalToken(Guid sessionId, int roundOrder, string pdfHash, string signingKey) =>
        EsignWebhookSignature.ComputeSignature(
            $"mock-portal:{sessionId:D}:{roundOrder}:{pdfHash.ToLowerInvariant()}",
            signingKey);

    internal static bool VerifyPortalToken(Guid sessionId, int roundOrder, string pdfHash, string? token, string signingKey) =>
        EsignWebhookSignature.VerifySignature(
            $"mock-portal:{sessionId:D}:{roundOrder}:{pdfHash.ToLowerInvariant()}",
            token,
            signingKey);
    public EsignCallback ReadCallback(byte[] body, IHeaderDictionary headers)
    {
        var settings = options.Value;
        var signatures = headers[settings.SignatureHeader];
        if (signatures.Count != 1 || !EsignWebhookSignature.VerifySignature(body, signatures[0], settings.SigningKey))
        {
            throw new EsignException(EsignError.Unauthorized, "esign.webhook.invalid_signature",
                "Chữ ký webhook không hợp lệ.");
        }

        try
        {
            return JsonSerializer.Deserialize<EsignCallback>(body, JsonOptions)
                ?? throw InvalidPayload();
        }
        catch (JsonException)
        {
            throw InvalidPayload();
        }
    }

    private static EsignException InvalidPayload() => new(EsignError.Invalid, "esign.webhook.invalid_payload",
        "Nội dung JSON webhook không hợp lệ.");
}
