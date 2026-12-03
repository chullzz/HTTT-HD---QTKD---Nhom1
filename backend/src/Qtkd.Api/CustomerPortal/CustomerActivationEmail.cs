namespace Qtkd.Api.CustomerPortal;

/// <summary>Cấu hình Cổng khách hàng (mục <c>CustomerPortal</c> trong appsettings hoặc biến môi trường).</summary>
public class CustomerPortalOptions
{
    public const string SectionName = "CustomerPortal";

    /// <summary>Địa chỉ trang kích hoạt tài khoản ở giao diện Cổng khách hàng.</summary>
    public string ActivationUrl { get; set; } = "http://localhost:3000/cong-khach-hang/kich-hoat";
}

/// <summary>Kết quả gửi email kích hoạt. <see cref="PreviewUrl"/> chỉ có ở môi trường Development.</summary>
public record ActivationEmailResult(bool Sent, string? PreviewUrl);

public interface IActivationEmailSender
{
    Task<ActivationEmailResult> SendAsync(
        string email,
        string contactName,
        string activationUrl,
        CancellationToken cancellationToken);
}

/// <summary>
/// Gửi email kích hoạt (UC-07.1 bước 6). Hạ tầng gửi email thật (Outbox + worker + dịch vụ email) đang
/// hoãn theo <c>docs/deferred.md</c>, nên bản hiện tại chỉ ghi log và — ở môi trường Development —
/// trả đường dẫn kích hoạt về cho giao diện để thành viên nhóm thử được luồng đầy đủ.
/// </summary>
public class LoggingActivationEmailSender(
    IWebHostEnvironment environment,
    ILogger<LoggingActivationEmailSender> logger) : IActivationEmailSender
{
    public Task<ActivationEmailResult> SendAsync(
        string email,
        string contactName,
        string activationUrl,
        CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment())
        {
            logger.LogInformation(
                "Email kích hoạt Tài khoản khách hàng cho {Email} ({ContactName}): {ActivationUrl}",
                email,
                contactName,
                activationUrl);
        }
        else
        {
            logger.LogInformation(
                "Đã tạo yêu cầu gửi email kích hoạt Tài khoản khách hàng cho {Email} ({ContactName}).",
                email,
                contactName);
        }

        return Task.FromResult(new ActivationEmailResult(
            Sent: true,
            PreviewUrl: environment.IsDevelopment() ? activationUrl : null));
    }
}
