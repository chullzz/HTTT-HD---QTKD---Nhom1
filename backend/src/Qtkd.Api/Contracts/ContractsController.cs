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

    /// <summary>Danh sách Hợp đồng: nhân viên chỉ thấy Hồ sơ mình phụ trách, Trưởng phòng thấy tất cả.</summary>
    [HttpGet]
    public async Task<ActionResult<List<ContractListItem>>> List(CancellationToken cancellationToken)
    {
        if (currentUser.RoleCode != NhanVienKinhDoanh && currentUser.RoleCode != TruongPhongKinhDoanh)
        {
            return Forbid();
        }

        var contracts = db.Set<Contract>().AsNoTracking().Where(contract => !contract.IsAddendum);
        if (currentUser.RoleCode == NhanVienKinhDoanh)
        {
            contracts = contracts.Where(contract => contract.CreatedBy == currentUser.Id);
        }

        return await (
            from contract in contracts
            join customer in db.Set<Customer>() on contract.CustomerId equals customer.Id
            join owner in db.Set<User>() on contract.CreatedBy equals owner.Id
            orderby contract.CreatedAt descending, contract.Id
            select new ContractListItem(
                contract.Id,
                contract.Code,
                contract.Name,
                new CustomerSummary(customer.Id, customer.Code, customer.Name, customer.TaxCode, customer.Status.ToString()),
                contract.ContractValue,
                contract.Currency,
                contract.Status.ToString(),
                new ContractOwnerInfo(owner.Id, owner.FullName, owner.Department.Name),
                contract.CreatedAt))
            .ToListAsync(cancellationToken);
    }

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
        var content = ValidateContent(request, errors);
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
            await SaveFilesAsync(files, now, attachments, cancellationToken);

            await SaveWithGeneratedCodeAsync(
                code => new Contract
                {
                    Id = contractId,
                    Code = code,
                    Name = content!.Name,
                    CustomerId = customer!.Id,
                    DocumentTypeId = DocumentTypeSeed.Contract.Id,
                    IsAddendum = false,
                    EffectiveDate = ToUtcMidnight(content.StartDate),
                    ExpiryDate = ToUtcMidnight(content.EndDate),
                    ContractValue = content.Value,
                    Currency = content.Currency,
                    PaymentTerms = content.PaymentTerms,
                    ServiceTerms = content.ServiceTerms,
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
            DeleteFiles(attachments);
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
    /// Sửa Hợp đồng chưa duyệt (PB-17, UC-15). Chỉ Người phụ trách, chỉ khi Nháp hoặc Yêu cầu sửa (CTR-01).
    /// Trạng thái giữ nguyên, phiên bản nội dung tăng 1; lưu không tự gửi duyệt lại.
    /// Chống sửa đè: <c>version</c> client gửi phải bằng <c>Version</c> hiện tại, lệch thì 409.
    /// </summary>
    [HttpPut("{id:guid}")]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<ActionResult<ContractDetail>> Update(Guid id, [FromForm] UpdateContractRequest request, CancellationToken cancellationToken)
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

        if (contract.CreatedBy != currentUser.Id)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền sửa",
                Detail = "Chỉ Người phụ trách hợp đồng mới được sửa (CONTEXT.md)."
            });
        }

        if (contract.Status is not (ContractStatus.Draft or ContractStatus.RevisionRequested))
        {
            return NotEditable(contract.Status);
        }

        var errors = new Dictionary<string, string[]>();
        var content = ValidateContent(request, errors);
        if (request.Version is null)
        {
            errors["version"] = ["Thiếu phiên bản bản ghi, vui lòng tải lại hợp đồng."];
        }

        var files = ValidateFiles(request.Files, errors);
        var removedIds = request.RemovedAttachmentIds ?? [];
        var existing = StoredAttachments.FromJson(contract.Attachments);
        var kept = existing.Where(a => !removedIds.Contains(a.Id)).ToList();
        if (!errors.ContainsKey("files") && kept.Count + files.Count > AttachmentRules.MaxFilesPerUpload)
        {
            errors["files"] = [$"Tối đa {AttachmentRules.MaxFilesPerUpload} tệp đính kèm."];
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        if (request.Version != contract.Version)
        {
            return VersionConflict();
        }

        var now = DateTimeOffset.UtcNow;
        var added = new List<StoredAttachment>();
        try
        {
            await SaveFilesAsync(files, now, added, cancellationToken);

            contract.Name = content!.Name;
            contract.EffectiveDate = ToUtcMidnight(content.StartDate);
            contract.ExpiryDate = ToUtcMidnight(content.EndDate);
            contract.ContractValue = content.Value;
            contract.Currency = content.Currency;
            contract.PaymentTerms = content.PaymentTerms;
            contract.ServiceTerms = content.ServiceTerms;
            contract.Attachments = StoredAttachments.ToJson([.. kept, .. added]);
            contract.ContentVersion++;
            contract.Version++;
            contract.UpdatedAt = now;

            // Version là concurrency token: người khác lưu xen giữa lúc đọc và lúc ghi thì UPDATE không khớp dòng nào.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            DeleteFiles(added);
            return VersionConflict();
        }
        catch
        {
            DeleteFiles(added);
            throw;
        }

        DeleteFiles(existing.Where(a => removedIds.Contains(a.Id)));
        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    /// <summary>
    /// Gửi hợp đồng đến bộ phận Pháp chế để phê duyệt (TASK-08 / PB-03).
    /// Kiểm tra tính đầy đủ và hợp lệ theo CTR-02, ngăn chặn gửi trùng (idempotent theo PB-03)
    /// và tích hợp với khung phê duyệt dùng chung (ADR 0005, ADR 0006).
    /// </summary>
    [HttpPost("{id:guid}/submit")]
    public async Task<ActionResult<ContractDetail>> Submit(Guid id, CancellationToken cancellationToken)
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

        if (contract.Status != ContractStatus.PendingApproval)
        {
            var errors = await ContractSubmissionValidator.ValidateAsync(db, contract, cancellationToken);

            if (errors.Count > 0)
            {
                return ValidationProblem(new ValidationProblemDetails(errors)
                {
                    Title = "Hồ sơ không đủ điều kiện gửi duyệt (CTR-02)"
                });
            }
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

    /// <summary>409 khi Hợp đồng không ở Nháp/Yêu cầu sửa, kèm hướng dẫn theo trạng thái (UC-15 A2.1–A2.4).</summary>
    private ConflictObjectResult NotEditable(ContractStatus status)
    {
        var (title, detail) = status switch
        {
            ContractStatus.PendingApproval => ("Hợp đồng đang chờ duyệt", "Hợp đồng đang trong quy trình duyệt, không sửa được."),
            ContractStatus.Approved or ContractStatus.Active => (
                "Hợp đồng đã duyệt",
                "Hợp đồng đã duyệt không sửa trực tiếp được (CTR-07). Muốn thay đổi nội dung, hãy tạo phụ lục hợp đồng."),
            ContractStatus.Rejected => ("Hợp đồng đã bị từ chối", "Hợp đồng bị Từ chối là trạng thái kết thúc, không sửa được (CTR-04)."),
            _ => ("Hợp đồng chỉ được xem", "Hợp đồng đã hủy hoặc hết hạn chỉ được xem."),
        };

        var problem = new ProblemDetails { Title = title, Detail = detail, Status = StatusCodes.Status409Conflict };
        problem.Extensions["reason"] = "StatusNotEditable";
        problem.Extensions["currentStatus"] = status.ToString();
        if (status is ContractStatus.Approved or ContractStatus.Active)
        {
            problem.Extensions["suggestion"] = "CreateAddendum";
        }

        return Conflict(problem);
    }

    private ConflictObjectResult VersionConflict()
    {
        var problem = new ProblemDetails
        {
            Title = "Hợp đồng đã được cập nhật",
            Detail = "Hợp đồng đã được cập nhật từ lúc bạn mở. Vui lòng tải lại để xem dữ liệu mới nhất.",
            Status = StatusCodes.Status409Conflict,
        };
        problem.Extensions["reason"] = "VersionConflict";
        return Conflict(problem);
    }

    /// <summary>Nội dung Hợp đồng đã kiểm tra (dùng chung cho tạo và sửa).</summary>
    private sealed record ContractContent(
        string Name, DateOnly StartDate, DateOnly EndDate, decimal Value, string Currency, string PaymentTerms, string ServiceTerms);

    /// <summary>Kiểm tra nội dung như UC-02; trả null khi có lỗi (lỗi ghi vào <paramref name="errors"/>).</summary>
    private static ContractContent? ValidateContent(ContractContentRequest request, Dictionary<string, string[]> errors)
    {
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

        return errors.Count > 0
            ? null
            : new ContractContent(name!, startDate!.Value, endDate!.Value, value!.Value, currency!, paymentTerms!, serviceTerms!);
    }

    /// <summary>Lưu tệp lên đĩa; tệp đã lưu được thêm dần vào <paramref name="saved"/> để bên gọi dọn khi lỗi.</summary>
    private async Task SaveFilesAsync(List<IFormFile> files, DateTimeOffset now, List<StoredAttachment> saved, CancellationToken cancellationToken)
    {
        foreach (var file in files)
        {
            var attachmentId = Guid.NewGuid();
            var stored = await storage.SaveAsync(attachmentId, file, cancellationToken);
            saved.Add(new StoredAttachment(
                attachmentId,
                Truncate(AttachmentRules.SafeFileName(file.FileName), 255),
                Truncate(string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType, 100),
                stored.SizeBytes,
                stored.ChecksumSha256,
                stored.StoragePath,
                currentUser.Id,
                now));
        }
    }

    private void DeleteFiles(IEnumerable<StoredAttachment> attachments)
    {
        foreach (var attachment in attachments)
        {
            storage.Delete(attachment.StoragePath);
        }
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

        // UC-15 bước 3: Hợp đồng bị Yêu cầu sửa thì kèm góp ý của người duyệt ở Lượt duyệt gần nhất.
        string? revisionReason = null;
        if (c.Status == ContractStatus.RevisionRequested)
        {
            revisionReason = await db.Set<ApprovalInstanceStep>()
                .AsNoTracking()
                .Where(s => s.ApprovalInstance.DocumentType == ApprovalSeed.ContractDocumentType
                    && s.ApprovalInstance.DocumentId == id
                    && s.Action == ApprovalAction.RequestRevision)
                .OrderByDescending(s => s.CompletedAtUtc)
                .Select(s => s.Reason)
                .FirstOrDefaultAsync(cancellationToken);
        }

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
            attachments,
            c.Version,
            c.ContentVersion,
            revisionReason);
    }
}
