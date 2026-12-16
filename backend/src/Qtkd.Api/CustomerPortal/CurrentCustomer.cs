using System.Security.Claims;
using Qtkd.Api.Shared;

namespace Qtkd.Api.CustomerPortal;

/// <summary>
/// Khách hàng đang đăng nhập Cổng khách hàng. Đây là chỗ DUY NHẤT code nghiệp vụ của cổng hỏi
/// "khách hàng nào đang thao tác": mã khách hàng lấy từ phiên đăng nhập, không lấy từ tham số
/// do giao diện gửi lên (TASK-24.1, ADR 0010).
/// </summary>
public interface ICurrentCustomer
{
    /// <summary>Id của Tài khoản khách hàng (<c>customer_accounts.id</c>).</summary>
    Guid AccountId { get; }

    /// <summary>Email đăng nhập của Tài khoản khách hàng.</summary>
    string Email { get; }

    /// <summary>
    /// Khách hàng đã liên kết 1:1 với Tài khoản; <c>null</c> khi chưa liên kết.
    /// Chưa liên kết thì không được xem Hợp đồng, Bảng giá nào.
    /// </summary>
    Guid? CustomerId { get; }

    bool IsLinked => CustomerId.HasValue;
}

public sealed class HttpCurrentCustomer(IHttpContextAccessor accessor) : ICurrentCustomer
{
    private ClaimsPrincipal Principal =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } customer
            ? customer
            : throw new InvalidOperationException("Không có Tài khoản khách hàng đã xác thực trong request hiện tại.");

    public Guid AccountId => Guid.Parse(Get(AppClaimTypes.CustomerAccountId));

    public string Email =>
        Principal.FindFirstValue(AppClaimTypes.Email)
        ?? Principal.FindFirstValue(ClaimTypes.Email)
        ?? throw new InvalidOperationException($"Thiếu claim '{AppClaimTypes.Email}'.");

    public Guid? CustomerId
    {
        get
        {
            var httpContext = accessor.HttpContext;
            if (httpContext is not null
                && httpContext.Items.TryGetValue(CustomerPortalModule.ResolvedCustomerIdItemKey, out var resolved))
            {
                return resolved as Guid?;
            }

            return Guid.TryParse(Principal.FindFirstValue(AppClaimTypes.CustomerId), out var customerId)
                ? customerId
                : null;
        }
    }

    private string Get(string claimType) =>
        Principal.FindFirstValue(claimType)
        ?? throw new InvalidOperationException($"Thiếu claim '{claimType}'.");
}
