using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

/// <summary>Thông tin Tài khoản khách hàng trả cho Cổng khách hàng.</summary>
public record CustomerAccountSummary(
    Guid Id,
    string Email,
    string CompanyName,
    string TaxCode,
    string? Phone,
    string ContactName,
    string Status,
    Guid? CustomerId,
    string? CustomerCode,
    string? CustomerName);

public record CustomerAccountError(string Code, string Message);

public record RegisterCustomerAccountResult(
    Guid? Id = null,
    string? Status = null,
    Dictionary<string, string[]>? Errors = null,
    CustomerAccountError? Error = null,
    string? ActivationPreviewUrl = null,
    bool EmailSent = false);

public record ResendActivationResult(
    bool Succeeded = false,
    CustomerAccountError? Error = null,
    string? ActivationPreviewUrl = null,
    bool EmailSent = false);

public record ActivateCustomerAccountResult(
    bool Succeeded = false,
    CustomerAccountError? Error = null,
    CustomerAccountSummary? Account = null);

/// <summary>
/// Đăng ký, kích hoạt qua email và gửi lại email kích hoạt cho Tài khoản khách hàng (UC-07.1, TASK-24.1).
/// Tài khoản lưu ở <c>customer_accounts</c>, tách khỏi <c>users</c> (ADR 0010).
/// </summary>
public class CustomerAccountRegistration(
    AppDbContext db,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    IActivationEmailSender emailSender,
    IOptions<CustomerPortalOptions> options,
    ILogger<CustomerAccountRegistration> logger)
{
    public async Task<RegisterCustomerAccountResult> RegisterAsync(
        RegisterCustomerAccountInput rawInput,
        CancellationToken cancellationToken)
    {
        var input = CustomerAccountRules.Normalize(rawInput);
        var errors = CustomerAccountRules.Validate(input);
        if (errors.Count > 0)
            return new(Errors: errors);

        var email = input.Email!;
        var taxCode = input.TaxCode!;

        if (await db.Set<CustomerAccount>().AsNoTracking().AnyAsync(a => a.Email == email, cancellationToken))
        {
            return new(
                Error: new("customer_account.email_exists",
                    "Email này đã được sử dụng. Vui lòng đăng nhập hoặc chọn Quên mật khẩu."));
        }

        if (await db.Set<CustomerAccount>().AsNoTracking().AnyAsync(a => a.TaxCode == taxCode, cancellationToken))
        {
            return new(
                Error: new("customer_account.tax_code_exists",
                    "Doanh nghiệp có Mã số thuế này đã có tài khoản đại diện trên hệ thống. " +
                    "Vui lòng đăng nhập hoặc liên hệ Bộ phận Kinh doanh."));
        }

        var now = DateTimeOffset.UtcNow;
        var activationToken = CreateActivationToken();
        var account = new CustomerAccount
        {
            Id = Guid.NewGuid(),
            Email = email,
            PasswordHash = passwordHasher.HashPassword(input.Password!),
            CompanyName = input.CompanyName!,
            TaxCode = taxCode,
            Phone = input.Phone,
            ContactName = input.ContactName!,
            Status = CustomerAccountStatuses.PendingVerification,
            ActivationTokenHash = tokenService.HashToken(activationToken),
            ActivationExpiresAt = now.AddHours(CustomerActivationPolicy.LifetimeHours),
            CreatedAt = now
        };
        db.Add(account);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            // Hiện CSDL chỉ đặt chỉ mục duy nhất cho Email (ix_customer_accounts_email);
            // TaxCode chưa có unique index theo ADR 0010 và được kiểm tra ở tầng ứng dụng bên trên.
            db.ChangeTracker.Clear();
            return new(
                Error: new("customer_account.email_exists",
                    "Email này đã được sử dụng. Vui lòng đăng nhập hoặc chọn Quên mật khẩu."));
        }

        var delivery = await TrySendActivationAsync(account, activationToken, cancellationToken);

        return new(
            Id: account.Id,
            Status: account.Status,
            ActivationPreviewUrl: delivery.PreviewUrl,
            EmailSent: delivery.Sent);
    }

    /// <summary>
    /// Gửi lại email kích hoạt khi tài khoản còn Chờ xác thực (UC-07.2 A4.2).
    /// Token cũ bị thay nên đường dẫn trong email trước đó không dùng được nữa.
    /// Trả về thành công đồng nhất sau khi kiểm tra định dạng email để tránh dò tài khoản/trạng thái khóa.
    /// </summary>
    public async Task<ResendActivationResult> ResendActivationAsync(
        string? rawEmail,
        CancellationToken cancellationToken)
    {
        var email = rawEmail?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || !new EmailAddressAttribute().IsValid(email))
        {
            return new(Error: new("customer_account.email_invalid", "Vui lòng nhập email hợp lệ."));
        }

        var now = DateTimeOffset.UtcNow;
        var account = await db.Set<CustomerAccount>().SingleOrDefaultAsync(a => a.Email == email, cancellationToken);
        if (account is null
            || CustomerAccountStatuses.IsLocked(account.Status)
            || (account.LockedUntil.HasValue && account.LockedUntil.Value > now)
            || !string.Equals(account.Status, CustomerAccountStatuses.PendingVerification, StringComparison.OrdinalIgnoreCase))
        {
            return new(Succeeded: true, EmailSent: false);
        }

        var activationToken = CreateActivationToken();
        account.ActivationTokenHash = tokenService.HashToken(activationToken);
        account.ActivationExpiresAt = now.AddHours(CustomerActivationPolicy.LifetimeHours);
        account.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        var delivery = await TrySendActivationAsync(account, activationToken, cancellationToken);
        return new(true, ActivationPreviewUrl: delivery.PreviewUrl, EmailSent: delivery.Sent);
    }

    /// <summary>
    /// Kích hoạt tài khoản bằng đường dẫn trong email. Thành công thì tài khoản sang Hoạt động và
    /// được liên kết 1:1 với Khách hàng có cùng Mã số thuế nếu chưa có tài khoản nào khác.
    /// </summary>
    public async Task<ActivateCustomerAccountResult> ActivateAsync(
        string? token,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return new(Error: new(
                "customer_account.activation_invalid",
                "Đường dẫn kích hoạt không hợp lệ hoặc đã hết hạn."));
        }

        var tokenHash = tokenService.HashToken(token);
        var account = await db.Set<CustomerAccount>()
            .SingleOrDefaultAsync(a => a.ActivationTokenHash == tokenHash, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        if (account is null
            || account.ActivationExpiresAt is null
            || account.ActivationExpiresAt.Value <= now
            || !string.Equals(account.Status, CustomerAccountStatuses.PendingVerification, StringComparison.OrdinalIgnoreCase))
        {
            return new(Error: new(
                "customer_account.activation_invalid",
                "Đường dẫn kích hoạt không hợp lệ hoặc đã hết hạn. Vui lòng yêu cầu gửi lại email kích hoạt."));
        }

        var accountId = account.Id;
        var customerId = await ResolveCustomerLinkAsync(account, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        ApplyActivation(account, customerId, now);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_customer_accounts_customer_id"
        })
        {
            // Trường hợp hiếm: hai tài khoản kích hoạt song song cho cùng Khách hàng.
            // Rollback giao dịch và làm sạch ChangeTracker để kích hoạt lại với CustomerId = null
            // trong một lần lưu duy nhất, giúp AuditLogInterceptor ghi nhận chính xác.
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();

            account = await db.Set<CustomerAccount>()
                .SingleAsync(a => a.Id == accountId, cancellationToken);
            ApplyActivation(account, customerId: null, now);
            await db.SaveChangesAsync(cancellationToken);
        }

        return new(true, Account: await CustomerAccountView.ToSummaryAsync(db, account, cancellationToken));
    }

    private static void ApplyActivation(CustomerAccount account, Guid? customerId, DateTimeOffset now)
    {
        account.Status = CustomerAccountStatuses.Active;
        account.ActivationTokenHash = null;
        account.ActivationExpiresAt = null;
        account.UpdatedAt = now;
        account.CustomerId = customerId;
    }

    /// <summary>
    /// Liên kết 1:1 theo Mã số thuế: chỉ liên kết khi đã có Hồ sơ Khách hàng cùng mã số thuế và
    /// Hồ sơ đó chưa được tài khoản nào khác liên kết.
    /// </summary>
    private async Task<Guid?> ResolveCustomerLinkAsync(CustomerAccount account, CancellationToken cancellationToken)
    {
        var customerId = await db.Set<Customer>().AsNoTracking()
            .Where(customer => customer.TaxCode == account.TaxCode)
            .Select(customer => (Guid?)customer.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (customerId is null)
            return null;

        var linked = await db.Set<CustomerAccount>().AsNoTracking()
            .AnyAsync(a => a.CustomerId == customerId && a.Id != account.Id, cancellationToken);

        return linked ? null : customerId;
    }


    private async Task<ActivationEmailResult> TrySendActivationAsync(
        CustomerAccount account,
        string activationToken,
        CancellationToken cancellationToken)
    {
        var activationUrl = BuildActivationUrl(activationToken);
        try
        {
            return await emailSender.SendAsync(account.Email, account.ContactName, activationUrl, cancellationToken);
        }
        catch (Exception exception)
        {
            // UC-07.1 A6: lỗi gửi email không làm mất tài khoản; khách hàng dùng "Gửi lại email kích hoạt".
            logger.LogError(exception, "Không gửi được email kích hoạt cho {Email}", account.Email);
            return new ActivationEmailResult(false, null);
        }
    }

    private string BuildActivationUrl(string activationToken)
    {
        var baseUrl = options.Value.ActivationUrl;
        var separator = baseUrl.Contains('?') ? '&' : '?';
        return $"{baseUrl}{separator}token={Uri.EscapeDataString(activationToken)}";
    }

    private static string CreateActivationToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
}
