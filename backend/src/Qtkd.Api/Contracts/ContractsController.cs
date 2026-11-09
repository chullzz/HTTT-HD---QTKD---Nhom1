using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

[ApiController]
[Route("api/v1/contracts")]
public class ContractsController(AppDbContext db, ICurrentUser currentUser, IAttachmentStorage storage) : ControllerBase
{
    private const int MaxCodeAttempts = 5;

    private const long MaxRequestBytes = (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);

    private static readonly string NhanVienKinhDoanh = IdentitySeed.Roles.NhanVienKinhDoanh.Code;

    private static readonly string TruongPhongKinhDoanh = IdentitySeed.Roles.TruongPhongKinhDoanh.Code;

    /// <summary>
    /// Tạo Hợp đồng ở trạng thái Nháp (PB-02). Chỉ nhân viên và trưởng phòng Kinh doanh được tạo.
    /// Lỗi nhập liệu trả 400 kèm thông báo theo từng ô (khóa là tên trường dạng camelCase).
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<ActionResult<ContractDetail>> Create([FromForm] CreateContractRequest request, CancellationToken cancellationToken)
    {
        if (currentUser.RoleCode != NhanVienKinhDoanh && currentUser.RoleCode != TruongPhongKinhDoanh)
        {
            return Forbid();
        }

        var errors = new Dictionary<string, string[]>();

        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            errors["name"] = ["Vui lòng nhập tên hợp đồng."];
        }
        else if (name.Length > ContractRules.MaxNameLength)
        {
            errors["name"] = [$"Tên hợp đồng tối đa {ContractRules.MaxNameLength} ký tự."];
        }

        var startDate = ParseDate(request.StartDate, "startDate", "Ngày bắt đầu", errors);
        var endDate = ParseDate(request.EndDate, "endDate", "Ngày kết thúc", errors);
        if (startDate is not null && endDate is not null && startDate > endDate)
        {
            // Nghiệm thu PB-02: ngày bắt đầu sau ngày kết thúc thì báo lỗi.
            errors["startDate"] = ["Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."];
        }

        var value = ParseValue(request.Value, errors);

        var currency = request.Currency?.Trim().ToUpperInvariant();
        if (currency is null or "" || !ContractRules.Currencies.Contains(currency))
        {
            errors["currency"] = [$"Đơn vị tiền tệ phải là một trong: {string.Join(", ", ContractRules.Currencies)}."];
        }

        var paymentTerms = RequireText(request.PaymentTerms, "paymentTerms", "Điều khoản thanh toán", errors);
        var serviceTerms = RequireText(request.ServiceTerms, "serviceTerms", "Điều khoản dịch vụ", errors);

        var customer = await FindCustomerAsync(request.CustomerId, errors, cancellationToken);
        var files = ValidateFiles(request.Files, errors);

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        var contractId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var attachments = new List<Attachment>();

        try
        {
            foreach (var file in files)
            {
                var attachmentId = Guid.NewGuid();
                var stored = await storage.SaveAsync(attachmentId, file, cancellationToken);
                attachments.Add(new Attachment
                {
                    Id = attachmentId,
                    DocumentType = AttachmentDocumentTypes.Contract,
                    DocumentId = contractId,
                    FileName = Truncate(AttachmentRules.SafeFileName(file.FileName), 255),
                    ContentType = Truncate(string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType, 100),
                    SizeBytes = stored.SizeBytes,
                    ChecksumSha256 = stored.ChecksumSha256,
                    StoragePath = stored.StoragePath,
                    UploadedById = currentUser.Id,
                    UploadedAt = now,
                });
            }

            await SaveWithGeneratedCodeAsync(
                code => new Contract
                {
                    Id = contractId,
                    Code = code,
                    Name = name!,
                    CustomerId = customer!.Id,
                    StartDate = startDate!.Value,
                    EndDate = endDate!.Value,
                    Value = value!.Value,
                    Currency = currency!,
                    PaymentTerms = paymentTerms!,
                    ServiceTerms = serviceTerms!,
                    Status = ContractStatus.Draft,
                    OwnerId = currentUser.Id,
                    CreatedAt = now,
                },
                attachments,
                cancellationToken);
        }
        catch
        {
            // Không để lại tệp mồ côi trên đĩa khi không lưu được hợp đồng.
            foreach (var attachment in attachments)
            {
                storage.Delete(attachment.StoragePath);
            }

            throw;
        }

        var detail = await LoadDetailAsync(contractId, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = contractId }, detail);
    }

    /// <summary>Chi tiết Hợp đồng. Nhân viên Kinh doanh chỉ xem được hợp đồng mình phụ trách (docs/deferred.md).</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ContractDetail>> Get(Guid id, CancellationToken cancellationToken)
    {
        var detail = await LoadDetailAsync(id, cancellationToken);
        if (detail is null || (currentUser.RoleCode == NhanVienKinhDoanh && detail.Owner.Id != currentUser.Id))
        {
            return NotFound();
        }

        return detail;
    }

    private async Task SaveWithGeneratedCodeAsync(
        Func<string, Contract> build,
        List<Attachment> attachments,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            db.Add(build(await NextCodeAsync(cancellationToken)));
            db.AddRange(attachments);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException ex) when (attempt < MaxCodeAttempts && IsContractCodeCollision(ex))
            {
                // Hai người tạo cùng lúc nhận cùng số thứ tự: ràng buộc duy nhất trong DB chặn bên sau, sinh mã lại.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<string> NextCodeAsync(CancellationToken cancellationToken)
    {
        var prefix = $"HD-{DateTime.UtcNow.Year}-";
        var last = await db.Set<Contract>()
            .Where(c => c.Code.StartsWith(prefix))
            .OrderByDescending(c => c.Code.Length)
            .ThenByDescending(c => c.Code)
            .Select(c => c.Code)
            .FirstOrDefaultAsync(cancellationToken);

        var next = last is not null && int.TryParse(last.AsSpan(prefix.Length), out var number) ? number + 1 : 1;
        return $"{prefix}{next:D4}";
    }

    private static bool IsContractCodeCollision(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_contracts_code" };

    /// <summary>Nghiệm thu PB-02: chỉ chọn được khách hàng đang hoạt động.</summary>
    private async Task<Customer?> FindCustomerAsync(string? customerId, Dictionary<string, string[]> errors, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(customerId, out var id))
        {
            errors["customerId"] = ["Vui lòng chọn khách hàng."];
            return null;
        }

        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (customer is null)
        {
            errors["customerId"] = ["Khách hàng không tồn tại."];
        }
        else if (customer.Status != CustomerStatus.Active)
        {
            errors["customerId"] = ["Khách hàng đang tạm ngưng, không thể lập hợp đồng mới."];
            return null;
        }

        return customer;
    }

    private static DateOnly? ParseDate(string? text, string key, string label, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            errors[key] = [$"Vui lòng nhập {label.ToLowerInvariant()}."];
            return null;
        }

        if (!DateOnly.TryParseExact(text.Trim(), ContractRules.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            errors[key] = [$"{label} không hợp lệ (định dạng {ContractRules.DateFormat})."];
            return null;
        }

        return date;
    }

    private static decimal? ParseValue(string? text, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            errors["value"] = ["Vui lòng nhập giá trị hợp đồng."];
            return null;
        }

        if (!decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value != decimal.Round(value, 2))
        {
            errors["value"] = ["Giá trị hợp đồng không hợp lệ (số, tối đa 2 chữ số thập phân)."];
            return null;
        }

        if (value <= 0)
        {
            errors["value"] = ["Giá trị hợp đồng phải lớn hơn 0."];
            return null;
        }

        if (value >= 10_000_000_000_000_000m)
        {
            errors["value"] = ["Giá trị hợp đồng quá lớn."];
            return null;
        }

        return value;
    }

    private static string? RequireText(string? text, string key, string label, Dictionary<string, string[]> errors)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            errors[key] = [$"Vui lòng nhập {label.ToLowerInvariant()}."];
            return null;
        }

        if (trimmed.Length > ContractRules.MaxTermsLength)
        {
            errors[key] = [$"{label} tối đa {ContractRules.MaxTermsLength} ký tự."];
            return null;
        }

        return trimmed;
    }

    private static List<IFormFile> ValidateFiles(List<IFormFile>? files, Dictionary<string, string[]> errors)
    {
        files ??= [];
        var problems = new List<string>();

        if (files.Count > AttachmentRules.MaxFilesPerUpload)
        {
            problems.Add($"Tối đa {AttachmentRules.MaxFilesPerUpload} tệp đính kèm.");
        }

        foreach (var file in files)
        {
            var fileName = AttachmentRules.SafeFileName(file.FileName);
            if (file.Length == 0)
            {
                problems.Add($"Tệp \"{fileName}\" rỗng.");
            }
            else if (file.Length > AttachmentRules.MaxFileSizeBytes)
            {
                problems.Add($"Tệp \"{fileName}\" vượt quá {AttachmentRules.MaxFileSizeBytes / (1024 * 1024)} MB.");
            }

            if (!AttachmentRules.AllowedExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant()))
            {
                problems.Add($"Tệp \"{fileName}\" không đúng định dạng (chấp nhận: {AttachmentRules.AllowedExtensionsText}).");
            }
        }

        if (problems.Count > 0)
        {
            errors["files"] = [.. problems];
        }

        return files;
    }

    private static string Truncate(string text, int maxLength) => text.Length <= maxLength ? text : text[..maxLength];

    private async Task<ContractDetail?> LoadDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Set<Contract>()
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new
            {
                Contract = c,
                c.Customer,
                OwnerName = c.Owner.FullName,
                DepartmentName = c.Owner.Department.Name,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var attachments = await db.Set<Attachment>()
            .AsNoTracking()
            .Where(a => a.DocumentType == AttachmentDocumentTypes.Contract && a.DocumentId == id)
            .OrderBy(a => a.UploadedAt)
            .ThenBy(a => a.FileName)
            .Select(a => new AttachmentInfo(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt))
            .ToListAsync(cancellationToken);

        var c = row.Contract;
        return new ContractDetail(
            c.Id,
            c.Code,
            c.Name,
            new CustomerSummary(row.Customer.Id, row.Customer.Code, row.Customer.Name, row.Customer.TaxCode, row.Customer.Status.ToString()),
            c.StartDate,
            c.EndDate,
            c.Value,
            c.Currency,
            c.PaymentTerms,
            c.ServiceTerms,
            c.Status.ToString(),
            new ContractOwnerInfo(c.OwnerId, row.OwnerName, row.DepartmentName),
            c.CreatedAt,
            attachments);
    }
}
