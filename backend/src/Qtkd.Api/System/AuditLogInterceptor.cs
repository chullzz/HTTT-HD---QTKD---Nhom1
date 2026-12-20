using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Qtkd.Api.Shared;

namespace Qtkd.Api.System;

/// <summary>
/// Interceptor tự động ghi nhật ký hệ thống (PB-13, TASK-40) và bảo vệ tính bất biến của nhật ký:
/// 1. Bất biến (Immutable): Chặn sửa (UPDATE) hoặc xóa (DELETE) trên SystemAuditLog ở tầng EF Core.
/// 2. Tự động bắt vết (Auto-auditing): Tự động bắt các thực thể nghiệp vụ thay đổi (Added, Modified, Deleted),
///    trích xuất thông tin người dùng, IP, diff thay đổi dạng JSONB và ghi vào system_audit_logs trong cùng transaction.
/// 3. Bỏ qua nếu thao tác đã có bản ghi SystemAuditLog thủ công được thêm trong cùng transaction.
/// </summary>
public class AuditLogInterceptor(IHttpContextAccessor? httpContextAccessor = null) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            ProcessAudit(eventData.Context);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            ProcessAudit(eventData.Context);
        }

        return base.SavingChanges(eventData, result);
    }

    private void ProcessAudit(DbContext context)
    {
        // 1. Kiểm tra bất biến: Cấm sửa hoặc xóa trên mọi bảng nhật ký (SystemAuditLog & customer_audit_logs)
        foreach (var entry in context.ChangeTracker.Entries<SystemAuditLog>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("Nhật ký hệ thống là bất biến, không thể sửa hoặc xóa.");
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<Customers.AuditLog>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("Nhật ký hệ thống là bất biến, không thể sửa hoặc xóa.");
            }
        }

        // Lấy danh sách các thay đổi cần bắt vết
        var changedEntries = context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        if (changedEntries.Count == 0) return;

        // Các bản ghi nhật ký thủ công đã được thêm trong transaction hiện tại
        var manualLogs = context.ChangeTracker.Entries<SystemAuditLog>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)
            .ToList();

        // Lấy ngữ cảnh người dùng hiện tại
        var httpContext = httpContextAccessor?.HttpContext;
        Guid? userId = null;
        Guid? customerAccountId = null;
        string? ipAddress = httpContext?.Connection?.RemoteIpAddress?.ToString();

        if (httpContext?.User is { Identity.IsAuthenticated: true } principal)
        {
            // Tài khoản khách hàng dùng claim riêng, không có claim Người dùng nội bộ (TASK-24.1).
            var accountIdValue = principal.FindFirstValue(AppClaimTypes.CustomerAccountId);
            if (Guid.TryParse(accountIdValue, out var parsedAccountId))
            {
                customerAccountId = parsedAccountId;
            }
            else
            {
                var idStr = principal.FindFirstValue(AppClaimTypes.UserId)
                            ?? principal.FindFirstValue("sub")
                            ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);

                if (Guid.TryParse(idStr, out var id))
                {
                    userId = id;
                }
            }
        }

        var auditLogsToAdd = new List<SystemAuditLog>();

        foreach (var entry in changedEntries)
        {
            // Bỏ qua các thực thể hạ tầng và chính nhật ký
            if (entry.Entity is SystemAuditLog
                || entry.Entity is OutboxEvent
                || entry.Entity is UserSession
                || entry.Entity is Notification
                || entry.Entity is Approvals.ApprovalStepApprover
                || entry.Entity is CustomerPortal.CustomerPortalIdempotencyKey)
            {
                continue;
            }

            // Bỏ qua AuditLog cũ của Customer
            if (entry.Entity is Customers.AuditLog)
            {
                continue;
            }

            // Ghi nhận sản lượng có nhật ký thủ công trong controller (một bản ghi cho cả đợt import, không sinh mỗi dòng một nhật ký);
            // ProductionEntryRequest chỉ là bản ghi chống gửi trùng.
            if ((entry.Entity is Operations.ProductionVolume && entry.State == EntityState.Added) || entry.Entity is Operations.ProductionEntryRequest)
            {
                continue;
            }

            // Bảng giá Nháp có nhật ký thủ công trong controller.
            if (entry.Entity is Pricing.PriceList priceList && entry.State == EntityState.Added && priceList.Status == "Draft")
            {
                continue;
            }

            var entityType = entry.Metadata.ClrType.Name;

            // Xác định primary key (EntityId)
            var pkProp = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey());
            Guid entityId = Guid.Empty;
            if (pkProp?.CurrentValue is Guid g)
            {
                entityId = g;
            }
            else if (Guid.TryParse(pkProp?.CurrentValue?.ToString(), out var parsedId))
            {
                entityId = parsedId;
            }

            if (entityId == Guid.Empty)
            {
                continue;
            }

            // Nếu đã có nhật ký thủ công cho đối tượng này trong cùng SaveChanges thì không tự sinh trùng
            if (manualLogs.Any(m => m.EntityId == entityId))
            {
                continue;
            }

            // Xác định mã định danh nghiệp vụ (EntityCode) nếu có
            string? entityCode = null;
            var codeProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "Code");
            if (codeProp?.CurrentValue is not null)
            {
                entityCode = codeProp.CurrentValue.ToString();
            }
            else
            {
                var taxCodeProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "TaxCode");
                if (taxCodeProp?.CurrentValue is not null)
                {
                    entityCode = taxCodeProp.CurrentValue.ToString();
                }
                else
                {
                    var usernameProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "Username");
                    if (usernameProp?.CurrentValue is not null)
                    {
                        entityCode = usernameProp.CurrentValue.ToString();
                    }
                }
            }

            // Xác định trạng thái trước/sau nếu có trường Status
            string? statusBefore = null;
            string? statusAfter = null;
            var statusProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "Status");
            if (statusProp is not null)
            {
                if (entry.State == EntityState.Added)
                {
                    statusAfter = statusProp.CurrentValue?.ToString();
                }
                else if (entry.State == EntityState.Modified)
                {
                    statusBefore = statusProp.OriginalValue?.ToString();
                    statusAfter = statusProp.CurrentValue?.ToString();
                }
                else if (entry.State == EntityState.Deleted)
                {
                    statusBefore = statusProp.OriginalValue?.ToString();
                }
            }

            // Xác định Action và ChangesJson
            string action;
            string? changesJson = null;

            if (entry.State == EntityState.Added)
            {
                action = $"Create{entityType}";
            }
            else if (entry.State == EntityState.Deleted)
            {
                action = $"Delete{entityType}";
            }
            else // Modified
            {
                var beforeDict = new Dictionary<string, object?>();
                var afterDict = new Dictionary<string, object?>();

                foreach (var prop in entry.Properties)
                {
                    if (prop.Metadata.IsPrimaryKey()) continue;
                    if (prop.Metadata.Name is "Version" or "UpdatedAt") continue;
                    if (prop.Metadata.Name is "PasswordHash"
                        or "ActivationTokenHash"
                        or "ActivationExpiresAt"
                        or "FailedLoginCount"
                        or "LockedUntil")
                    {
                        continue;
                    }

                    var orig = prop.OriginalValue;
                    var curr = prop.CurrentValue;

                    if (!Equals(orig, curr))
                    {
                        var propName = JsonNamingPolicy.CamelCase.ConvertName(prop.Metadata.Name);
                        beforeDict[propName] = orig;
                        afterDict[propName] = curr;
                    }
                }

                if (beforeDict.Count > 0)
                {
                    // Bỏ qua việc chỉnh sửa bản nháp bình thường khi chưa chuyển trạng thái
                    if (entry.Entity is Pricing.PriceList
                        && string.Equals(statusBefore, "Draft", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(statusAfter, "Draft", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    changesJson = JsonSerializer.Serialize(new
                    {
                        before = beforeDict,
                        after = afterDict
                    });
                }
                else if (statusBefore == statusAfter)
                {
                    // Không có thuộc tính nghiệp vụ nào thay đổi
                    continue;
                }

                action = (statusProp is not null && statusBefore != statusAfter)
                    ? $"Change{entityType}Status"
                    : $"Update{entityType}";
            }

            auditLogsToAdd.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                CustomerAccountId = customerAccountId,
                Action = action,
                EntityType = entityType,
                EntityId = entityId,
                EntityCode = entityCode,
                StatusBefore = statusBefore,
                StatusAfter = statusAfter,
                ChangesJson = changesJson,
                IpAddress = ipAddress,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }

        if (auditLogsToAdd.Count > 0)
        {
            context.Set<SystemAuditLog>().AddRange(auditLogsToAdd);
        }
    }
}
