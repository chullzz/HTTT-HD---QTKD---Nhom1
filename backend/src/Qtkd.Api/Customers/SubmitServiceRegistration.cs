using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Customers;

public record ServiceRegistrationInput(string? CompanyName, string? TaxCode, string? Address, string? Representative,
    string? ContactName, string? ContactPhone, string? ContactEmail, string? ServiceNeeds);
public record ServiceRegistrationReceipt(Guid Id, string RequestCode, string Status, DateTimeOffset CreatedAt);
public record SubmitServiceRegistrationResult(ServiceRegistrationReceipt? Receipt = null, Dictionary<string, string[]>? Errors = null,
    bool Replayed = false, bool KeyConflict = false);

/// <summary>
/// Khách hàng gửi Yêu cầu đăng ký sử dụng dịch vụ (UC-51, PB-52), không cần đăng nhập.
/// Trong cùng transaction: cấp Mã yêu cầu, lưu yêu cầu, báo cho mọi nhân viên Kinh doanh đang hoạt động
/// và ghi Nhật ký thao tác. Gửi lại cùng khóa và cùng nội dung trả yêu cầu đã lưu, không ghi thêm gì.
/// </summary>
public class SubmitServiceRegistration(AppDbContext db)
{
    public const string RequestType = "ServiceRegistration";
    public const string SubmittedStatus = "Submitted";

    public async Task<SubmitServiceRegistrationResult> Execute(ServiceRegistrationInput input, Guid key, CancellationToken cancellationToken)
    {
        var taxCode = CustomerInputRules.NormalizeTaxCode(input.TaxCode);
        var phone = CustomerInputRules.NormalizePhone(input.ContactPhone);
        var companyName = input.CompanyName?.Trim();
        var address = input.Address?.Trim();
        var representative = input.Representative?.Trim();
        var contactName = input.ContactName?.Trim();
        var email = input.ContactEmail?.Trim();
        var serviceNeeds = input.ServiceNeeds?.Trim();

        var errors = new Dictionary<string, string[]>();
        Require("companyName", companyName, "Vui lòng nhập tên doanh nghiệp.");
        Require("taxCode", taxCode, "Vui lòng nhập mã số thuế.");
        Require("address", address, "Vui lòng nhập địa chỉ.");
        Require("representative", representative, "Vui lòng nhập người đại diện.");
        Require("contactName", contactName, "Vui lòng nhập người liên hệ.");
        Require("contactPhone", phone, "Vui lòng nhập số điện thoại liên hệ.");
        Require("contactEmail", email, "Vui lòng nhập email liên hệ.");
        Require("serviceNeeds", serviceNeeds, "Vui lòng nhập nhu cầu dịch vụ.");
        // Trang công khai: chặn chuỗi quá dài trước khi lưu.
        Limit("companyName", companyName, CustomerInputRules.CompanyNameMaxLength, "Tên doanh nghiệp");
        Limit("address", address, CustomerInputRules.AddressMaxLength, "Địa chỉ");
        Limit("representative", representative, CustomerInputRules.RepresentativeMaxLength, "Người đại diện");
        Limit("contactName", contactName, CustomerInputRules.ContactNameMaxLength, "Người liên hệ");
        Limit("contactPhone", phone, CustomerInputRules.PhoneMaxLength, "Số điện thoại");
        Limit("contactEmail", email, CustomerInputRules.EmailMaxLength, "Email");
        Limit("serviceNeeds", serviceNeeds, CustomerInputRules.ServiceNeedsMaxLength, "Nhu cầu dịch vụ");
        if (!errors.ContainsKey("taxCode") && !CustomerInputRules.IsValidTaxCode(taxCode))
            errors["taxCode"] = [CustomerInputRules.TaxCodeMessage];
        if (!errors.ContainsKey("contactPhone") && !CustomerInputRules.IsValidPhone(phone))
            errors["contactPhone"] = [CustomerInputRules.PhoneMessage];
        if (!errors.ContainsKey("contactEmail") && !CustomerInputRules.IsValidEmail(email!))
            errors["contactEmail"] = [CustomerInputRules.EmailMessage];
        if (errors.Count > 0)
            return new(Errors: errors);

        var content = new { companyName, taxCode, address, representative, contactName, contactPhone = phone, contactEmail = email, serviceNeeds };
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(content))));

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Khóa theo giao dịch để hai yêu cầu gửi cùng lúc không nhận trùng Mã yêu cầu và không cùng lọt qua bước kiểm tra khóa gửi.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(6006051)", cancellationToken);
        var existing = await db.Set<CustomerRequest>().AsNoTracking().SingleOrDefaultAsync(r => r.CreateKey == key, cancellationToken);
        if (existing is not null)
        {
            return existing.CreateRequestHash == hash
                ? new(Receipt: new ServiceRegistrationReceipt(existing.Id, existing.RequestCode, existing.Status, existing.CreatedAt), Replayed: true)
                : new(KeyConflict: true);
        }

        var now = DateTimeOffset.UtcNow;
        var prefix = $"YC-{now.Year}-";
        var sequence = await db.Set<CustomerRequest>().CountAsync(r => r.RequestCode.StartsWith(prefix), cancellationToken) + 1;

        var request = new CustomerRequest
        {
            Id = Guid.NewGuid(),
            RequestCode = $"{prefix}{sequence:D4}",
            RequestType = RequestType,
            CompanyName = companyName,
            TaxCode = taxCode,
            Address = address,
            Representative = representative,
            ContactName = contactName,
            ContactPhone = phone,
            ContactEmail = email,
            Content = serviceNeeds!,
            Status = SubmittedStatus,
            CreateKey = key,
            CreateRequestHash = hash,
            CreatedAt = now
        };
        db.Add(request);

        var salesUserIds = await db.Set<User>()
            .Where(u => RoleCodes.KinhDoanhRoles.Contains(u.Role.Code) && u.Status == UserStatuses.Active)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        foreach (var userId in salesUserIds)
        {
            db.Add(new Notification
            {
                Id = Guid.NewGuid(),
                RecipientUserId = userId,
                Title = $"Yêu cầu đăng ký dịch vụ mới {request.RequestCode}",
                Message = $"{companyName} (MST {taxCode}) gửi yêu cầu đăng ký sử dụng dịch vụ.",
                NotificationType = "ServiceRegistrationSubmitted",
                RelatedEntityType = nameof(CustomerRequest),
                RelatedEntityId = request.Id,
                CreatedAt = now
            });
        }

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            Action = "SubmitServiceRegistration",
            EntityType = nameof(CustomerRequest),
            EntityId = request.Id,
            EntityCode = request.RequestCode,
            StatusAfter = SubmittedStatus,
            ChangesJson = JsonSerializer.Serialize(new { after = content }),
            CreatedAt = now
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(Receipt: new ServiceRegistrationReceipt(request.Id, request.RequestCode, request.Status, request.CreatedAt));

        void Require(string field, string? value, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
                errors[field] = [message];
        }

        void Limit(string field, string? value, int maxLength, string label)
        {
            if (!errors.ContainsKey(field) && value is not null && value.Length > maxLength)
                errors[field] = [CustomerInputRules.TooLongMessage(label, maxLength)];
        }
    }
}
