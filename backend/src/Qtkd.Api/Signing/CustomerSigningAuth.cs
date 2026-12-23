using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Qtkd.Api.Identity;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public sealed record CustomerSigningLinkPayload(
    Guid SessionId,
    int RoundOrder,
    string SignerEmail,
    DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Tạo và xác thực token liên kết ký an toàn cho Khách hàng (UC-60, UC-61, TASK-68, ADR 0015).
/// Token gắn phạm vi theo (SessionId, RoundOrder, SignerEmail) và có thời hạn hết hiệu lực.
/// </summary>
public sealed class CustomerSigningLinkTokenService(
    IOptions<EsignMockWebhookOptions> webhookOptions,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(7);

    public string CreateToken(Guid sessionId, int roundOrder, string signerEmail, TimeSpan? lifetime = null)
    {
        if (sessionId == Guid.Empty || roundOrder <= 0 || string.IsNullOrWhiteSpace(signerEmail))
        {
            throw new EsignException(EsignError.Invalid, "esign.link_token.invalid_parameters",
                "Thông tin tạo liên kết ký không hợp lệ.");
        }

        var normalizedEmail = signerEmail.Trim().ToLowerInvariant();
        var expiresAt = clock.GetUtcNow().Add(lifetime ?? DefaultLifetime);
        var payload = new CustomerSigningLinkPayload(sessionId, roundOrder, normalizedEmail, expiresAt);
        var payloadJson = JsonSerializer.Serialize(payload, JsonOptions);
        var payloadPart = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
        var signaturePart = ComputeSignature(payloadPart, ResolveSigningKey());
        return $"{payloadPart}.{signaturePart}";
    }

    public CustomerSigningLinkPayload ValidateToken(string? rawToken, Guid expectedSessionId)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw InvalidLinkToken();
        }

        var trimmed = rawToken.Trim();
        var dotIndex = trimmed.IndexOf('.');
        if (dotIndex <= 0 || dotIndex >= trimmed.Length - 1 || trimmed.IndexOf('.', dotIndex + 1) >= 0)
        {
            throw InvalidLinkToken();
        }

        var payloadPart = trimmed[..dotIndex];
        var signaturePart = trimmed[(dotIndex + 1)..];
        var expectedSignature = ComputeSignature(payloadPart, ResolveSigningKey());

        var expectedBytes = Encoding.UTF8.GetBytes(expectedSignature);
        var actualBytes = Encoding.UTF8.GetBytes(signaturePart);
        if (expectedBytes.Length != actualBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
        {
            throw InvalidLinkToken();
        }

        CustomerSigningLinkPayload? payload;
        try
        {
            var payloadBytes = WebEncoders.Base64UrlDecode(payloadPart);
            payload = JsonSerializer.Deserialize<CustomerSigningLinkPayload>(payloadBytes, JsonOptions);
        }
        catch
        {
            throw InvalidLinkToken();
        }

        if (payload is null || payload.SessionId == Guid.Empty || payload.RoundOrder <= 0 ||
            string.IsNullOrWhiteSpace(payload.SignerEmail))
        {
            throw InvalidLinkToken();
        }

        if (payload.SessionId != expectedSessionId)
        {
            throw InvalidLinkToken();
        }

        if (payload.ExpiresAtUtc <= clock.GetUtcNow())
        {
            throw new EsignException(EsignError.Unauthorized, "esign.customer.expired_link_token",
                "Liên kết ký đã hết hiệu lực. Vui lòng đăng nhập Cổng khách hàng để kiểm tra hoặc đề nghị gửi lại phiên ký.");
        }

        return payload with { SignerEmail = payload.SignerEmail.Trim().ToLowerInvariant() };
    }

    private string ResolveSigningKey()
    {
        if (!string.IsNullOrWhiteSpace(webhookOptions.Value.SigningKey))
        {
            return webhookOptions.Value.SigningKey;
        }

        if (!string.IsNullOrWhiteSpace(jwtOptions.Value.Key))
        {
            return jwtOptions.Value.Key;
        }

        throw new InvalidOperationException("Chưa cấu hình khóa ký cho liên kết ký điện tử.");
    }

    private static string ComputeSignature(string payloadPart, string key)
    {
        var data = Encoding.UTF8.GetBytes($"customer-signing-link:{payloadPart}");
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), data);
        return WebEncoders.Base64UrlEncode(hash);
    }

    private static EsignException InvalidLinkToken() =>
        new(EsignError.Unauthorized, "esign.customer.invalid_link_token",
            "Liên kết ký không hợp lệ hoặc không thuộc Phiên ký này. Vui lòng đăng nhập Cổng khách hàng để tiếp tục.");
}

public sealed record IssuedSigningOtp(
    string Code,
    DateTimeOffset ExpiresAtUtc,
    int ExpiresInSeconds,
    int CooldownSeconds);

/// <summary>
/// Quản lý thử thách xác thực OTP 6 chữ số gắn theo (SessionId, RoundOrder, SignerEmail) (UC-60, TASK-68, ADR 0015).
/// Chỉ lưu mã băm SHA-256 của OTP trong bộ nhớ, có thời hạn, giới hạn số lần nhập sai và tiêu thụ một lần.
/// </summary>
public sealed class CustomerSigningOtpStore(TimeProvider clock)
{
    public static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    public const int MaxFailedAttempts = 5;
    private const int CleanupThreshold = 500;

    private sealed class OtpEntry
    {
        public object SyncRoot { get; } = new();
        public byte[] CodeHash { get; set; } = [];
        public DateTimeOffset IssuedAtUtc { get; set; }
        public DateTimeOffset ExpiresAtUtc { get; set; }
        public int FailedAttempts { get; set; }
        public bool Consumed { get; set; }
    }

    private readonly ConcurrentDictionary<string, OtpEntry> _entries = new(StringComparer.Ordinal);

    public IssuedSigningOtp IssueOtp(Guid sessionId, int roundOrder, string signerEmail)
    {
        var key = BuildKey(sessionId, roundOrder, signerEmail);
        var now = clock.GetUtcNow();
        CleanupExpiredEntriesIfNeeded(now);

        var entry = _entries.GetOrAdd(key, _ => new OtpEntry());

        lock (entry.SyncRoot)
        {
            if (!entry.Consumed && entry.IssuedAtUtc != default)
            {
                var elapsed = now - entry.IssuedAtUtc;
                if (elapsed < ResendCooldown)
                {
                    var remaining = Math.Max(1, (int)Math.Ceiling((ResendCooldown - elapsed).TotalSeconds));
                    throw new EsignException(EsignError.Conflict, "esign.otp.cooldown",
                        $"Vui lòng đợi {remaining} giây trước khi yêu cầu gửi lại mã OTP.");
                }
            }

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            entry.CodeHash = HashOtp(key, code);
            entry.IssuedAtUtc = now;
            entry.ExpiresAtUtc = now.Add(OtpLifetime);
            entry.FailedAttempts = 0;
            entry.Consumed = false;

            return new IssuedSigningOtp(
                Code: code,
                ExpiresAtUtc: entry.ExpiresAtUtc,
                ExpiresInSeconds: (int)OtpLifetime.TotalSeconds,
                CooldownSeconds: (int)ResendCooldown.TotalSeconds);
        }
    }

    public void VerifyAndConsume(Guid sessionId, int roundOrder, string signerEmail, string? rawOtpCode)
    {
        var cleaned = rawOtpCode?.Trim() ?? string.Empty;
        if (cleaned.Length != 6 || !cleaned.All(char.IsAsciiDigit))
        {
            throw new EsignException(EsignError.Invalid, "esign.otp.invalid_format",
                "Vui lòng nhập đủ 6 chữ số mã xác thực OTP.");
        }

        var key = BuildKey(sessionId, roundOrder, signerEmail);
        if (!_entries.TryGetValue(key, out var entry))
        {
            throw new EsignException(EsignError.Invalid, "esign.otp.not_requested",
                "Chưa có mã OTP hợp lệ cho Lượt ký này. Vui lòng bấm \"Gửi mã OTP\" trước khi ký.");
        }

        var now = clock.GetUtcNow();
        lock (entry.SyncRoot)
        {
            if (entry.Consumed || entry.CodeHash.Length == 0)
            {
                throw new EsignException(EsignError.Invalid, "esign.otp.not_requested",
                    entry.Consumed
                        ? "Mã OTP đã được sử dụng. Vui lòng yêu cầu mã OTP mới."
                        : "Mã OTP không còn hiệu lực. Vui lòng yêu cầu mã OTP mới sau khi hết thời gian chờ.");
            }

            if (entry.ExpiresAtUtc <= now)
            {
                entry.CodeHash = [];
                throw new EsignException(EsignError.Invalid, "esign.otp.expired",
                    "Mã xác thực OTP đã hết hạn. Vui lòng yêu cầu gửi lại mã OTP mới.");
            }

            var candidateHash = HashOtp(key, cleaned);
            if (!CryptographicOperations.FixedTimeEquals(entry.CodeHash, candidateHash))
            {
                entry.FailedAttempts++;
                if (entry.FailedAttempts >= MaxFailedAttempts)
                {
                    entry.CodeHash = [];
                    throw new EsignException(EsignError.Invalid, "esign.otp.max_attempts",
                        "Bạn đã nhập sai mã OTP quá số lần cho phép. Vui lòng yêu cầu mã OTP mới.");
                }

                var remaining = MaxFailedAttempts - entry.FailedAttempts;
                throw new EsignException(EsignError.Invalid, "esign.otp.invalid",
                    $"Mã xác thực OTP không chính xác. Bạn còn {remaining} lần thử.");
            }

            entry.CodeHash = [];
            entry.Consumed = true;
        }
    }

    private void CleanupExpiredEntriesIfNeeded(DateTimeOffset now)
    {
        if (_entries.Count <= CleanupThreshold)
        {
            return;
        }

        foreach (var (existingKey, existingEntry) in _entries)
        {
            bool shouldRemove;
            lock (existingEntry.SyncRoot)
            {
                var pastCooldown = existingEntry.IssuedAtUtc == default
                    || now - existingEntry.IssuedAtUtc >= ResendCooldown;
                shouldRemove = (existingEntry.Consumed || existingEntry.ExpiresAtUtc <= now) && pastCooldown;
            }

            if (shouldRemove)
            {
                _entries.TryRemove(existingKey, out _);
            }
        }
    }

    private static string BuildKey(Guid sessionId, int roundOrder, string signerEmail) =>
        $"{sessionId:D}:{roundOrder}:{signerEmail.Trim().ToLowerInvariant()}";

    private static byte[] HashOtp(string key, string code) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{key}:{code}"));
}
