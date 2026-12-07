using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Qtkd.Api.Attachments;

/// <summary>
/// Đăng ký service của module Tệp đính kèm. Thư mục lưu tệp lấy từ cấu hình <c>Storage:RootPath</c>;
/// mặc định là thư mục <c>storage</c> cạnh project (đã nằm trong .gitignore).
/// </summary>
public static class AttachmentsModule
{
    public static IServiceCollection AddAttachmentsModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services.AddSingleton<IAttachmentStorage>(provider =>
        {
            var configured = provider.GetRequiredService<IConfiguration>()["Storage:RootPath"];
            var root = string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(provider.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "storage")
                : configured;
            return new DiskAttachmentStorage(root, provider.GetRequiredService<TimeProvider>());
        });
    }
}
