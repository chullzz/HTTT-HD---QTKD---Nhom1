using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

[ApiController]
[Route("api/v1/contracts")]
public class ContractsController(
    AppDbContext db,
    ICurrentUser currentUser,
    IAttachmentStorage storage,
    IApprovalService approvalService) : ControllerBase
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
        var now = DateTimeOffset.UtcNow;
        var attachments = new List<StoredAttachment>();

        try
        {
            foreach (var file in files)
            {
                var attachmentId = Guid.NewGuid();
                var stored = await storage.SaveAsync(attachmentId, file, cancellationToken);
                attachments.Add(new StoredAttachment(
                    attachmentId,
                    Truncate(AttachmentRules.SafeFileName(file.FileName), 255),
                    Truncate(string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType, 100),
                    stored.SizeBytes,
                    stored.ChecksumSha256,
                    stored.StoragePath,
                    currentUser.Id,
                    now));
            }

            await SaveWithGeneratedCodeAsync(
                code => new Contract
                {
                    Id = contractId,
                    Code = code,
                    Name = name!,
                    CustomerId = customer!.Id,
                    DocumentTypeId = DocumentTypeSeed.Contract.Id,
                    IsAddendum = false,
                    EffectiveDate = ToUtcMidnight(startDate!.Value),
                    ExpiryDate = ToUtcMidnight(endDate!.Value),
                    ContractValue = value!.Value,
                    Currency = currency!,
                    PaymentTerms = paymentTerms!,
                    ServiceTerms = serviceTerms!,
                    Status = ContractStatus.Draft,
                    Attachments = StoredAttachments.ToJson(attachments),
                    CreatedBy = currentUser.Id,
                    CreatedAt = now,
                },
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

    /// <summary>
    /// Gửi hợp đồng đến bộ phận Pháp chế để phê duyệt (TASK-08 / PB-03).
    /// Kiểm tra tính đầy đủ và hợp lệ theo CTR-02, ngăn chặn gửi trùng (idempotent theo PB-03)
    /// và tích hợp với khung phê duyệt dùng chung (ADR 0005, ADR 0006).
    /// </summary>
    [HttpPost("{id:guid}/submit")]
    public async Task<ActionResult<ContractDetail>> Submit(Guid id, [FromBody] SubmitContractRequest? request, CancellationToken cancellationToken)
    {
        if (currentUser.RoleCode != NhanVienKinhDoanh && currentUser.RoleCode != TruongPhongKinhDoanh)
        {
            return Forbid();
        }

        var contract = await db.Set<Contract>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contract is null)
        {
            return NotFound();
        }

        // CONTEXT.md: Duy nhất Người phụ trách được sửa và Gửi duyệt hồ sơ
        if (contract.CreatedBy != currentUser.Id)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền gửi duyệt",
                Detail = "Chỉ Người phụ trách hợp đồng mới được gửi duyệt (CONTEXT.md)."
            });
        }

        if (contract.Status == ContractStatus.Rejected)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Hồ sơ đã bị từ chối",
                Detail = "Hợp đồng đã bị Từ chối, không thể gửi duyệt lại (ADR 0004)."
            });
        }

        if (contract.Status != ContractStatus.Draft && contract.Status != ContractStatus.RevisionRequested && contract.Status != ContractStatus.PendingApproval)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Trạng thái không hợp lệ",
                Detail = $"Hợp đồng đang ở trạng thái '{contract.Status}', không thể gửi duyệt."
            });
        }

        // Kiểm tra điều kiện CTR-02 chi tiết để phản hồi danh sách lỗi cho từng ô
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(contract.Name))
        {
            errors["name"] = ["Vui lòng nhập tên hợp đồng."];
        }
        else if (contract.Name.Length > ContractRules.MaxNameLength)
        {
            errors["name"] = [$"Tên hợp đồng tối đa {ContractRules.MaxNameLength} ký tự."];
        }

        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == contract.CustomerId, cancellationToken);
        if (customer is null)
        {
            errors["customerId"] = ["Khách hàng không tồn tại."];
        }
        else if (customer.Status != CustomerStatus.Active)
        {
            errors["customerId"] = ["Khách hàng đang tạm ngưng, không đủ điều kiện gửi duyệt hợp đồng (CTR-02)."];
        }

        if (contract.EffectiveDate is null)
        {
            errors["startDate"] = ["Vui lòng nhập ngày bắt đầu hiệu lực."];
        }
        if (contract.ExpiryDate is null)
        {
            errors["endDate"] = ["Vui lòng nhập ngày kết thúc hiệu lực."];
        }
        if (contract.EffectiveDate is not null && contract.ExpiryDate is not null && contract.EffectiveDate > contract.ExpiryDate)
        {
            errors["startDate"] = ["Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."];
        }

        if (contract.ContractValue is null || contract.ContractValue <= 0)
        {
            errors["value"] = ["Giá trị hợp đồng phải lớn hơn 0."];
        }

        if (string.IsNullOrWhiteSpace(contract.PaymentTerms))
        {
            errors["paymentTerms"] = ["Vui lòng nhập điều khoản thanh toán."];
        }
        if (string.IsNullOrWhiteSpace(contract.ServiceTerms))
        {
            errors["serviceTerms"] = ["Vui lòng nhập điều khoản dịch vụ."];
        }

        var attachments = StoredAttachments.FromJson(contract.Attachments);
        if (attachments.Count == 0)
        {
            errors["files"] = ["Hợp đồng phải có ít nhất một tệp đính kèm để gửi duyệt (CTR-02)."];
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors)
            {
                Title = "Hồ sơ không đủ điều kiện gửi duyệt (CTR-02)"
            });
        }

        try
        {
            await approvalService.SubmitAsync(ApprovalSeed.ContractDocumentType, id, currentUser.Id, cancellationToken);
        }
        catch (ApprovalForbiddenException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền gửi duyệt",
                Detail = ex.Message
            });
        }
        catch (ApprovalConflictException ex)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Xung đột quy trình duyệt",
                Detail = ex.Message
            });
        }
        catch (ApprovalValidationException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Không thể gửi duyệt",
                Detail = ex.Message
            });
        }

        var detail = await LoadDetailAsync(id, cancellationToken);
        return Ok(detail);
    }

    private async Task SaveWithGeneratedCodeAsync(
        Func<string, Contract> build,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            db.Add(build(await NextCodeAsync(cancellationToken)));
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

    /// <summary>Ngày hiệu lực lưu ở cột <c>timestamptz</c>: dùng nửa đêm UTC để đọc lại vẫn đúng ngày đã nhập.</summary>
    private static DateTimeOffset ToUtcMidnight(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static DateOnly? ToDate(DateTimeOffset? value) => value is { } date ? DateOnly.FromDateTime(date.UtcDateTime) : null;

    private async Task<ContractDetail?> LoadDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await (
            from contract in db.Set<Contract>().AsNoTracking()
            join customer in db.Set<Customer>() on contract.CustomerId equals customer.Id
            join owner in db.Set<User>() on contract.CreatedBy equals owner.Id
            where contract.Id == id
            select new { Contract = contract, Customer = customer, OwnerName = owner.FullName, DepartmentName = owner.Department.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var attachments = StoredAttachments.FromJson(row.Contract.Attachments)
            .OrderBy(a => a.UploadedAt)
            .ThenBy(a => a.FileName)
            .Select(a => new AttachmentInfo(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt))
            .ToList();

        var c = row.Contract;
        return new ContractDetail(
            c.Id,
            c.Code,
            c.Name,
            new CustomerSummary(row.Customer.Id, row.Customer.Code, row.Customer.Name, row.Customer.TaxCode, row.Customer.Status.ToString()),
            ToDate(c.EffectiveDate),
            ToDate(c.ExpiryDate),
            c.ContractValue,
            c.Currency,
            c.PaymentTerms,
            c.ServiceTerms,
            c.Status.ToString(),
            new ContractOwnerInfo(c.CreatedBy, row.OwnerName, row.DepartmentName),
            c.CreatedAt,
            attachments);
    }
}
