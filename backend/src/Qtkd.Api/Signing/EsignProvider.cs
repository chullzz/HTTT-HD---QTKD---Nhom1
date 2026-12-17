using System.Text.Json;
using Microsoft.Extensions.Options;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public sealed record EsignTransactionRequest(
    Guid SessionId,
    string PdfHash,
    Stream Pdf,
    IReadOnlyList<EsignSignRoundItem> Rounds);

public interface IEsignProvider
{
    bool Enabled { get; }

    /// <summary>Use SessionId as the provider's idempotency key on every attempt.</summary>
    Task<string> CreateTransactionAsync(EsignTransactionRequest request, CancellationToken cancellationToken);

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
