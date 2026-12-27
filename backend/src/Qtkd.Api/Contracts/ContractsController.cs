using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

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

    /// <summary>Danh sách Hợp đồng: nhân viên chỉ thấy Hồ sơ mình phụ trách, Trưởng phòng thấy tất cả.</summary>
    [HttpGet]
    [RequirePermission(Permissions.ContractList)]
    [RequirePermission(Permissions.ContractView)]
    public async Task<ActionResult<List<ContractListItem>>> List(CancellationToken cancellationToken)
    {
        var contracts = db.Set<Contract>().AsNoTracking().Where(contract => !contract.IsAddendum);
        if (!currentUser.HasPermission(Permissions.ContractViewAll))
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
    /// Tạo Hợp đồng ở trạng thái Nháp (PB-02). Yêu cầu Quyền tạo Hợp đồng.
    /// Lỗi nhập liệu trả 400 kèm thông báo theo từng ô (khóa là tên trường dạng camelCase).
    /// Gửi lại cùng Idempotency-Key và cùng nội dung trả Hợp đồng đã tạo; cùng khóa khác nội dung thì 409 (UC-02 A4.3).
    /// </summary>
    [HttpPost]
    [RequirePermission(Permissions.ContractCreate)]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<ActionResult<ContractDetail>> Create(
        [FromForm] CreateContractRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
        {
            return InvalidCreateKey();
        }

        // Trả kết quả cũ trước khi kiểm tra dữ liệu: Khách hàng có thể đã Tạm ngưng sau lần lưu đầu.
        var hash = await ContractRequestHashAsync(request, cancellationToken);
        if (await ReplayCreateAsync(key, hash, cancellationToken) is { } replay)
        {
            return replay;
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
                NextCodeAsync,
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
                    CreateKey = key,
                    CreateRequestHash = hash,
                    CreatedBy = currentUser.Id,
                    CreatedAt = now,
                },
                cancellationToken);
        }
        catch (DbUpdateException ex) when (IsCreateKeyCollision(ex))
        {
            // Hai lần lưu cùng khóa chạy song song: lần sau trả kết quả của lần trước.
            DeleteFiles(attachments);
            db.ChangeTracker.Clear();
            return (await ReplayCreateAsync(key, hash, cancellationToken))!;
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
    [RequirePermission(Permissions.ContractView)]
    public async Task<ActionResult<ContractDetail>> Get(Guid id, CancellationToken cancellationToken)
    {
        var detail = await LoadDetailAsync(id, cancellationToken);
        if (detail is null || (!currentUser.HasPermission(Permissions.ContractViewAll) && detail.Owner.Id != currentUser.Id))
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
    [RequirePermission(Permissions.ContractUpdate)]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<ActionResult<ContractDetail>> Update(Guid id, [FromForm] UpdateContractRequest request, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contract is null)
        {
            return NotFound();
        }

        if (contract.IsAddendum)
        {
            return AddendumNotHandledHere();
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
    /// Gửi Hợp đồng hoặc Phụ lục vào Quy trình phê duyệt của Loại hồ sơ tương ứng (PB-03, UC-03; Phụ lục: TASK-58.1).
    /// Kiểm tra tính đầy đủ và hợp lệ theo CTR-02 (Phụ lục thêm UC-25 bước 5), ngăn chặn gửi trùng (idempotent theo PB-03)
    /// và tích hợp với khung phê duyệt dùng chung (ADR 0005, ADR 0006). Quyền kiểm theo loại hồ sơ:
    /// Hợp đồng cần <c>Contract.Submit</c>, Phụ lục cần <c>Amendment.Submit</c>.
    /// </summary>
    [HttpPost("{id:guid}/submit")]
    public async Task<ActionResult<ContractDetail>> Submit(Guid id, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contract is null)
        {
            return NotFound();
        }

        var subject = contract.IsAddendum ? "Phụ lục" : "Hợp đồng";
        var permission = contract.IsAddendum ? Permissions.AmendmentSubmit : Permissions.ContractSubmit;
        if (!currentUser.HasPermission(permission))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền gửi duyệt",
                Detail = $"Bạn không có quyền gửi duyệt {subject.ToLowerInvariant()}."
            });
        }

        // CONTEXT.md: Duy nhất Người phụ trách được sửa và Gửi duyệt hồ sơ
        if (contract.CreatedBy != currentUser.Id)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền gửi duyệt",
                Detail = $"Chỉ Người phụ trách {subject.ToLowerInvariant()} mới được gửi duyệt (CONTEXT.md)."
            });
        }

        if (contract.Status == ContractStatus.Rejected)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Hồ sơ đã bị từ chối",
                Detail = $"{subject} đã bị Từ chối, không thể gửi duyệt lại (ADR 0004)."
            });
        }

        if (contract.Status != ContractStatus.Draft && contract.Status != ContractStatus.RevisionRequested && contract.Status != ContractStatus.PendingApproval)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Trạng thái không hợp lệ",
                Detail = $"{subject} đang ở trạng thái '{contract.Status}', không thể gửi duyệt."
            });
        }

        if (contract.Status != ContractStatus.PendingApproval)
        {
            Dictionary<string, string[]> errors;
            if (contract.IsAddendum)
            {
                // CTR-07, ADR 0014: Phụ lục chỉ đi tiếp khi Hợp đồng gốc còn Đã duyệt hoặc Hiệu lực.
                var parent = await db.Set<Contract>().AsNoTracking()
                    .SingleOrDefaultAsync(c => c.Id == contract.ParentContractId && !c.IsAddendum, cancellationToken);
                if (parent is null || parent.Status is not (ContractStatus.Approved or ContractStatus.Active))
                {
                    return ParentNotSubmittable(parent);
                }

                errors = await AddendumSubmissionValidator.ValidateAsync(db, contract, parent, cancellationToken);
            }
            else
            {
                errors = await ContractSubmissionValidator.ValidateAsync(db, contract, cancellationToken);
            }

            if (errors.Count > 0)
            {
                return ValidationProblem(new ValidationProblemDetails(errors)
                {
                    Title = "Hồ sơ không đủ điều kiện gửi duyệt" // CTR-02
                });
            }
        }

        var documentType = contract.IsAddendum ? ApprovalSeed.AddendumDocumentType : ApprovalSeed.ContractDocumentType;
        try
        {
            await approvalService.SubmitAsync(documentType, id, currentUser.Id, cancellationToken);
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

    /// <summary>
    /// Tạo Phụ lục Nháp cho Hợp đồng Đã duyệt hoặc Hiệu lực (PB-27, UC-25, ADR 0014). Hợp đồng gốc không đổi.
    /// Gửi lại cùng Idempotency-Key và cùng nội dung trả Phụ lục đã tạo; cùng khóa khác nội dung thì 409 (UC-25 A4.2).
    /// </summary>
    [HttpPost("{id:guid}/addenda")]
    [RequirePermission(Permissions.AmendmentCreate)]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<ActionResult<ContractDetail>> CreateAddendum(
        Guid id, [FromForm] CreateAddendumRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var parent = await db.Set<Contract>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id && !c.IsAddendum, cancellationToken);
        if (parent is null || (!currentUser.HasPermission(Permissions.ContractViewAll) && parent.CreatedBy != currentUser.Id))
        {
            return NotFound();
        }

        if (!Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
        {
            return InvalidCreateKey();
        }

        var hash = await AddendumRequestHashAsync(id, request, cancellationToken);
        if (await ReplayCreateAsync(key, hash, cancellationToken) is { } replay)
        {
            return replay;
        }

        // UC-25 A2.1, A2.2: chỉ tạo Phụ lục cho Hợp đồng Đã duyệt hoặc Hiệu lực (CTR-07).
        if (parent.Status is not (ContractStatus.Approved or ContractStatus.Active))
        {
            var problem = new ProblemDetails
            {
                Title = "Chưa tạo được phụ lục",
                Detail = parent.Status is ContractStatus.Draft or ContractStatus.RevisionRequested
                    ? "Hợp đồng chưa duyệt, hãy sửa trực tiếp hợp đồng."
                    : "Chỉ tạo phụ lục cho hợp đồng Đã duyệt hoặc Hiệu lực.",
                Status = StatusCodes.Status409Conflict,
            };
            problem.Extensions["currentStatus"] = parent.Status.ToString();
            return Conflict(problem);
        }

        var errors = new Dictionary<string, string[]>();
        var addendumContent = ValidateAddendumContent(parent, request, errors);
        var files = ValidateFiles(request.Files, errors);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        var addendumId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var attachments = new List<StoredAttachment>();
        try
        {
            await SaveFilesAsync(files, now, attachments, cancellationToken);
            await SaveWithGeneratedCodeAsync(
                ct => NextAddendumCodeAsync(parent, ct),
                code =>
                {
                    db.Add(new SystemAuditLog
                    {
                        Id = Guid.NewGuid(),
                        UserId = currentUser.Id,
                        EntityType = nameof(Contract),
                        EntityId = addendumId,
                        EntityCode = code,
                        Action = "CreateAddendum",
                        StatusAfter = ContractStatus.Draft.ToString(),
                        Note = $"Phụ lục của hợp đồng {parent.Code}",
                    });
                    return new Contract
                    {
                        Id = addendumId,
                        Code = code,
                        Name = $"Phụ lục {code}",
                        CustomerId = parent.CustomerId,
                        DocumentTypeId = DocumentTypeSeed.Addendum.Id,
                        IsAddendum = true,
                        ParentContractId = parent.Id,
                        ChangeTypes = JsonSerializer.Serialize(addendumContent!.ChangeTypes),
                        EffectiveDate = ToUtcMidnight(addendumContent.EffectiveDate),
                        ExpiryDate = addendumContent.NewEndDate is { } end ? ToUtcMidnight(end) : null,
                        Currency = parent.Currency,
                        PaymentTerms = addendumContent.NewPaymentTerms,
                        ServiceTerms = addendumContent.Content,
                        Status = ContractStatus.Draft,
                        Attachments = StoredAttachments.ToJson(attachments),
                        CreateKey = key,
                        CreateRequestHash = hash,
                        CreatedBy = currentUser.Id,
                        CreatedAt = now,
                    };
                },
                cancellationToken);
        }
        catch (DbUpdateException ex) when (IsCreateKeyCollision(ex))
        {
            // Hai lần lưu cùng khóa chạy song song: lần sau trả kết quả của lần trước.
            DeleteFiles(attachments);
            db.ChangeTracker.Clear();
            return (await ReplayCreateAsync(key, hash, cancellationToken))!;
        }
        catch
        {
            DeleteFiles(attachments);
            throw;
        }

        var detail = await LoadDetailAsync(addendumId, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = addendumId }, detail);
    }

    /// <summary>
    /// Sửa Phụ lục chưa duyệt (PB-28, UC-26, ADR 0014). Chỉ Người phụ trách, chỉ khi Nháp hoặc Yêu cầu sửa.
    /// Lưu xong trạng thái giữ nguyên, phiên bản nội dung tăng 1; Hợp đồng gốc giữ nguyên.
    /// Chống sửa đè bằng <c>version</c> (409 nếu xung đột).
    /// </summary>
    [HttpPut("{id:guid}/addendum")]
    [RequirePermission(Permissions.AmendmentUpdate)]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<ActionResult<ContractDetail>> UpdateAddendum(
        Guid id, [FromForm] UpdateAddendumRequest request, CancellationToken cancellationToken)
    {
        var addendum = await db.Set<Contract>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (addendum is null)
        {
            return NotFound();
        }

        if (!addendum.IsAddendum)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Đây là hợp đồng gốc",
                Detail = "Hãy chỉnh sửa hợp đồng tại chức năng sửa hợp đồng.",
                Status = StatusCodes.Status409Conflict,
            });
        }

        if (addendum.CreatedBy != currentUser.Id)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền sửa",
                Detail = "Chỉ Người phụ trách phụ lục mới được sửa.",
            });
        }

        if (addendum.Status is not (ContractStatus.Draft or ContractStatus.RevisionRequested))
        {
            return AddendumNotEditable(addendum.Status);
        }

        var parent = addendum.ParentContractId is { } parentId
            ? await db.Set<Contract>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == parentId && !c.IsAddendum, cancellationToken)
            : null;
        if (parent is null || parent.Status is not (ContractStatus.Approved or ContractStatus.Active))
        {
            var problem = new ProblemDetails
            {
                Title = "Không thể sửa phụ lục",
                Detail = "Hợp đồng gốc không còn ở trạng thái Đã duyệt hoặc Hiệu lực.",
                Status = StatusCodes.Status409Conflict,
            };
            if (parent is not null)
            {
                problem.Extensions["parentStatus"] = parent.Status.ToString();
            }

            return Conflict(problem);
        }

        var errors = new Dictionary<string, string[]>();
        var content = ValidateAddendumContent(parent, request, errors);
        if (request.Version is null)
        {
            errors["version"] = ["Thiếu phiên bản bản ghi, vui lòng tải lại phụ lục."];
        }

        var files = ValidateFiles(request.Files, errors);
        var removedIds = request.RemovedAttachmentIds ?? [];
        var existing = StoredAttachments.FromJson(addendum.Attachments);
        var kept = existing.Where(a => !removedIds.Contains(a.Id)).ToList();
        if (!errors.ContainsKey("files") && kept.Count + files.Count > AttachmentRules.MaxFilesPerUpload)
        {
            errors["files"] = [$"Tối đa {AttachmentRules.MaxFilesPerUpload} tệp đính kèm."];
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        if (request.Version != addendum.Version)
        {
            return VersionConflict(isAddendum: true);
        }

        var now = DateTimeOffset.UtcNow;
        var added = new List<StoredAttachment>();
        var before = new
        {
            changeTypes = addendum.ChangeTypes is null ? null : JsonSerializer.Deserialize<List<string>>(addendum.ChangeTypes),
            effectiveDate = ToDate(addendum.EffectiveDate),
            newEndDate = ToDate(addendum.ExpiryDate),
            newPaymentTerms = addendum.PaymentTerms,
            content = addendum.ServiceTerms,
            attachmentCount = existing.Count,
        };

        try
        {
            await SaveFilesAsync(files, now, added, cancellationToken);

            addendum.ChangeTypes = JsonSerializer.Serialize(content!.ChangeTypes);
            addendum.EffectiveDate = ToUtcMidnight(content.EffectiveDate);
            addendum.ExpiryDate = content.NewEndDate is { } end ? ToUtcMidnight(end) : null;
            addendum.PaymentTerms = content.NewPaymentTerms;
            addendum.ServiceTerms = content.Content;
            addendum.Attachments = StoredAttachments.ToJson([.. kept, .. added]);
            addendum.ContentVersion++;
            addendum.Version++;
            addendum.UpdatedAt = now;

            var after = new
            {
                changeTypes = content.ChangeTypes,
                effectiveDate = content.EffectiveDate,
                newEndDate = content.NewEndDate,
                newPaymentTerms = content.NewPaymentTerms,
                content = content.Content,
                attachmentCount = kept.Count + added.Count,
            };

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUser.Id,
                EntityType = nameof(Contract),
                EntityId = addendum.Id,
                EntityCode = addendum.Code,
                Action = "UpdateAddendum",
                StatusBefore = addendum.Status.ToString(),
                StatusAfter = addendum.Status.ToString(),
                ChangesJson = JsonSerializer.Serialize(new { before, after }),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            DeleteFiles(added);
            return VersionConflict(isAddendum: true);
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
    /// Hủy Hợp đồng hoặc Phụ lục (PB-21, PB-28, UC-19, UC-26 A1, CTR-06): chuyển trạng thái sang Đã hủy,
    /// tuyệt đối không xóa cứng, bắt buộc lý do, đóng Lượt duyệt nếu đang Chờ duyệt (ADR 0005),
    /// ghi nhật ký kèm lý do. Hủy Phụ lục giữ nguyên Hợp đồng gốc.
    /// </summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<ContractDetail>> Cancel(
        Guid id, [FromBody] CancelContractRequest request, CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contract is null)
        {
            return NotFound();
        }

        var requiredPermission = contract.IsAddendum
            ? currentUser.HasPermission(Permissions.AmendmentUpdate) || currentUser.HasPermission(Permissions.ContractCancel)
            : currentUser.HasPermission(Permissions.ContractCancel);
        if (!requiredPermission)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền hủy",
                Detail = contract.IsAddendum
                    ? "Bạn không có quyền hủy phụ lục hợp đồng."
                    : "Bạn không có quyền hủy hợp đồng.",
            });
        }

        if (contract.CreatedBy != currentUser.Id)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Không có quyền hủy",
                Detail = contract.IsAddendum
                    ? "Chỉ Người phụ trách phụ lục mới được hủy."
                    : "Chỉ Người phụ trách hợp đồng mới được hủy.",
            });
        }

        var errors = new Dictionary<string, string[]>();
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            errors["reason"] = ["Vui lòng nhập lý do hủy."];
        }
        else if (reason.Length > 1000)
        {
            errors["reason"] = ["Lý do hủy tối đa 1000 ký tự."];
        }

        if (request.Version is null)
        {
            errors["version"] = ["Thiếu phiên bản bản ghi, vui lòng tải lại hồ sơ."];
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors));
        }

        if (contract.Status is not (ContractStatus.Draft or ContractStatus.PendingApproval or ContractStatus.RevisionRequested or ContractStatus.Approved or ContractStatus.Active))
        {
            return NotCancellable(contract.Status, contract.IsAddendum);
        }

        if (request.Version != contract.Version)
        {
            return VersionConflict(contract.IsAddendum);
        }

        var documentType = contract.IsAddendum ? ApprovalSeed.AddendumDocumentType : ApprovalSeed.ContractDocumentType;
        var hasActiveSigningSession = await db.Set<EsignSession>()
            .AsNoTracking()
            .AnyAsync(
                s => s.DocumentType == documentType
                    && s.DocumentId == contract.Id
                    && EsignSessionStatuses.ActiveStatuses.Contains(s.Status),
                cancellationToken);
        if (hasActiveSigningSession)
        {
            var subject = contract.IsAddendum ? "Phụ lục" : "Hợp đồng";
            var problem = new ProblemDetails
            {
                Title = $"{subject} đang có phiên ký hoạt động",
                Detail = $"{subject} đang có phiên ký điện tử hoạt động. Vui lòng hủy phiên ký trước khi hủy {subject.ToLowerInvariant()}.",
                Status = StatusCodes.Status409Conflict,
            };
            problem.Extensions["reason"] = "ActiveSigningSession";
            return Conflict(problem);
        }

        var now = DateTimeOffset.UtcNow;
        var previousStatus = contract.Status;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            contract.Status = ContractStatus.Cancelled;
            contract.Version++;
            contract.UpdatedAt = now;

            if (previousStatus == ContractStatus.PendingApproval)
            {
                var approverIds = await approvalService.CancelRunningInstanceAsync(
                    documentType, contract.Id, currentUser.Id, reason!, cancellationToken);

                if (approverIds.Count > 0)
                {
                    db.Add(new OutboxEvent
                    {
                        Id = Guid.NewGuid(),
                        EventType = contract.IsAddendum ? "AddendumCancelledWhilePending" : "ContractCancelledWhilePending",
                        RelatedEntityType = nameof(Contract),
                        RelatedEntityId = contract.Id,
                        Payload = JsonSerializer.Serialize(new
                        {
                            contractId = contract.Id,
                            code = contract.Code,
                            isAddendum = contract.IsAddendum,
                            reason,
                            recipientUserIds = approverIds,
                        }),
                        CreatedAt = now,
                    });
                }
            }
            else if (!contract.IsAddendum && previousStatus == ContractStatus.Active)
            {
                db.Add(new OutboxEvent
                {
                    Id = Guid.NewGuid(),
                    EventType = "ActiveContractCancelled",
                    RelatedEntityType = nameof(Contract),
                    RelatedEntityId = contract.Id,
                    Payload = JsonSerializer.Serialize(new
                    {
                        contractId = contract.Id,
                        code = contract.Code,
                        reason,
                        notifyDepartments = new[] { IdentitySeed.Departments.KhaiThac.Code, IdentitySeed.Departments.KeToan.Code },
                    }),
                    CreatedAt = now,
                });
            }

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUser.Id,
                EntityType = nameof(Contract),
                EntityId = contract.Id,
                EntityCode = contract.Code,
                Action = contract.IsAddendum ? "CancelAddendum" : "CancelContract",
                StatusBefore = previousStatus.ToString(),
                StatusAfter = ContractStatus.Cancelled.ToString(),
                Note = reason,
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return VersionConflict(contract.IsAddendum);
        }

        return Ok(await LoadDetailAsync(id, cancellationToken));
    }

    /// <summary>Phụ lục được sửa ở chức năng sửa Phụ lục (<c>PUT /{id}/addendum</c>), không qua sửa Hợp đồng.</summary>
    private ConflictObjectResult AddendumNotHandledHere() => Conflict(new ProblemDetails
    {
        Title = "Đây là phụ lục hợp đồng",
        Detail = "Phụ lục được sửa tại chức năng sửa phụ lục, không sửa tại chức năng hợp đồng.",
        Status = StatusCodes.Status409Conflict,
    });

    /// <summary>409 khi Gửi duyệt Phụ lục mà Hợp đồng gốc không còn Đã duyệt hoặc Hiệu lực (CTR-07, ADR 0014).</summary>
    private ConflictObjectResult ParentNotSubmittable(Contract? parent)
    {
        var problem = new ProblemDetails
        {
            Title = "Không thể gửi duyệt phụ lục",
            Detail = "Hợp đồng gốc không còn ở trạng thái Đã duyệt hoặc Hiệu lực.",
            Status = StatusCodes.Status409Conflict,
        };
        if (parent is not null)
        {
            problem.Extensions["parentStatus"] = parent.Status.ToString();
        }

        return Conflict(problem);
    }

    private BadRequestObjectResult InvalidCreateKey() => BadRequest(new ProblemDetails
    {
        Title = "Thiếu khóa lưu",
        Detail = "Idempotency-Key phải là UUID; giữ nguyên khóa khi thử lưu lại.",
    });

    /// <summary>Kết quả của lần tạo trước cùng khóa (Hợp đồng hoặc Phụ lục); <c>null</c> khi khóa chưa dùng.</summary>
    private async Task<ActionResult<ContractDetail>?> ReplayCreateAsync(Guid key, string hash, CancellationToken cancellationToken)
    {
        var existing = await db.Set<Contract>().AsNoTracking()
            .Where(c => c.CreatedBy == currentUser.Id && c.CreateKey == key)
            .Select(c => new { c.Id, c.CreateRequestHash })
            .SingleOrDefaultAsync(cancellationToken);
        if (existing is null)
        {
            return null;
        }

        return existing.CreateRequestHash == hash
            ? Ok(await LoadDetailAsync(existing.Id, cancellationToken))
            : Conflict(new ProblemDetails
            {
                Title = "Khóa lưu đã được dùng",
                Detail = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới.",
                Status = StatusCodes.Status409Conflict,
            });
    }

    private static async Task<string> ContractRequestHashAsync(CreateContractRequest request, CancellationToken cancellationToken)
    {
        var fileHashes = await FileHashesAsync(request.Files, cancellationToken);
        return HashContent(new
        {
            request.CustomerId,
            request.Name,
            request.StartDate,
            request.EndDate,
            request.Value,
            request.Currency,
            request.PaymentTerms,
            request.ServiceTerms,
            fileHashes,
        });
    }

    private static async Task<string> AddendumRequestHashAsync(Guid parentId, CreateAddendumRequest request, CancellationToken cancellationToken)
    {
        var fileHashes = await FileHashesAsync(request.Files, cancellationToken);
        return HashContent(new
        {
            parentId,
            request.ChangeTypes,
            request.Content,
            request.EffectiveDate,
            request.NewEndDate,
            request.NewPaymentTerms,
            fileHashes,
        });
    }

    private static async Task<List<string>> FileHashesAsync(List<IFormFile>? files, CancellationToken cancellationToken)
    {
        var hashes = new List<string>();
        foreach (var file in files ?? [])
        {
            await using var input = file.OpenReadStream();
            hashes.Add(file.FileName + ":" + Convert.ToHexString(await SHA256.HashDataAsync(input, cancellationToken)));
        }

        return hashes;
    }

    private static string HashContent<T>(T content) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(content))));

    /// <summary>Mã Phụ lục là mã Hợp đồng gốc kèm số thứ tự: <c>HD-2026-0001-PL01</c> (ADR 0014).</summary>
    private async Task<string> NextAddendumCodeAsync(Contract parent, CancellationToken cancellationToken)
    {
        var count = await db.Set<Contract>().CountAsync(c => c.ParentContractId == parent.Id, cancellationToken);
        return $"{parent.Code}-PL{count + 1:D2}";
    }

    /// <summary>409 khi Hợp đồng không ở Nháp/Yêu cầu sửa, kèm hướng dẫn theo trạng thái (UC-15 A2.1–A2.4).</summary>
    private ConflictObjectResult NotEditable(ContractStatus status)
    {
        var (title, detail) = status switch
        {
            ContractStatus.PendingApproval => ("Hợp đồng đang chờ duyệt", "Hợp đồng đang trong quy trình duyệt, không sửa được."),
            ContractStatus.Approved or ContractStatus.Active => (
                "Hợp đồng đã duyệt",
                "Hợp đồng đã duyệt không sửa trực tiếp được. Muốn thay đổi nội dung, hãy tạo phụ lục hợp đồng."), // CTR-07
            ContractStatus.Rejected => ("Hợp đồng đã bị từ chối", "Hợp đồng bị Từ chối là trạng thái kết thúc, không sửa được."), // CTR-04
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

    private ConflictObjectResult AddendumNotEditable(ContractStatus status)
    {
        var (title, detail) = status switch
        {
            ContractStatus.PendingApproval => ("Phụ lục đang chờ duyệt", "Phụ lục đang trong quy trình duyệt, không sửa được."),
            ContractStatus.Approved => (
                "Phụ lục đã duyệt",
                "Phụ lục đã duyệt không sửa trực tiếp được. Muốn điều chỉnh trước khi ký, hãy hủy phụ lục này và tạo phụ lục mới."),
            ContractStatus.Rejected => ("Phụ lục đã bị từ chối", "Phụ lục đã bị từ chối không sửa trực tiếp được."),
            _ => ("Phụ lục chỉ được xem", "Phụ lục ở trạng thái hiện tại chỉ được xem."),
        };

        var problem = new ProblemDetails { Title = title, Detail = detail, Status = StatusCodes.Status409Conflict };
        problem.Extensions["reason"] = "StatusNotEditable";
        problem.Extensions["currentStatus"] = status.ToString();
        return Conflict(problem);
    }

    private ConflictObjectResult NotCancellable(ContractStatus status, bool isAddendum)
    {
        var subject = isAddendum ? "Phụ lục" : "Hợp đồng";
        var (title, detail) = status switch
        {
            ContractStatus.Expired => ($"{subject} đã hết hạn", $"{subject} đã hết hạn, không thể hủy."),
            ContractStatus.Cancelled => ($"{subject} đã được hủy", $"{subject} đã ở trạng thái Đã hủy."),
            ContractStatus.Rejected => ($"{subject} đã bị từ chối", $"{subject} đã bị từ chối và kết thúc quy trình, không cần hủy."),
            _ => ($"Không thể hủy {subject.ToLowerInvariant()}", $"{subject} ở trạng thái hiện tại không thể hủy."),
        };

        var problem = new ProblemDetails { Title = title, Detail = detail, Status = StatusCodes.Status409Conflict };
        problem.Extensions["reason"] = "StatusNotCancellable";
        problem.Extensions["currentStatus"] = status.ToString();
        return Conflict(problem);
    }

    private ConflictObjectResult VersionConflict(bool isAddendum = false)
    {
        var subject = isAddendum ? "Phụ lục" : "Hợp đồng";
        var problem = new ProblemDetails
        {
            Title = $"{subject} đã được cập nhật",
            Detail = $"{subject} đã được cập nhật từ lúc bạn mở. Vui lòng tải lại để xem dữ liệu mới nhất.",
            Status = StatusCodes.Status409Conflict,
        };
        problem.Extensions["reason"] = "VersionConflict";
        return Conflict(problem);
    }

    private sealed record AddendumContent(
        List<string> ChangeTypes,
        string Content,
        DateOnly EffectiveDate,
        DateOnly? NewEndDate,
        string? NewPaymentTerms);

    private static AddendumContent? ValidateAddendumContent(
        Contract parent, CreateAddendumRequest request, Dictionary<string, string[]> errors)
    {
        var changeTypes = (request.ChangeTypes ?? []).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().ToList();
        var content = RequireText(request.Content, "content", "Nội dung thay đổi", errors);
        var effectiveDate = ParseDate(request.EffectiveDate, "effectiveDate", "Ngày hiệu lực", errors);
        var newEndDate = changeTypes.Contains(AddendumRules.TermChange)
            ? ParseDate(request.NewEndDate, "newEndDate", "Ngày kết thúc mới", errors)
            : null;

        // Cùng quy tắc với Gửi duyệt Phụ lục (AddendumSubmissionValidator).
        AddendumRules.ValidateTerms(parent, changeTypes, effectiveDate, newEndDate, errors);

        var newPaymentTerms = changeTypes.Contains(AddendumRules.PaymentTermsChange)
            ? RequireText(request.NewPaymentTerms, "newPaymentTerms", "Điều khoản thanh toán mới", errors)
            : null;

        return errors.Count > 0
            ? null
            : new AddendumContent(changeTypes, content!, effectiveDate!.Value, newEndDate, newPaymentTerms);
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
        Func<CancellationToken, Task<string>> nextCode,
        Func<string, Contract> build,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            db.Add(build(await nextCode(cancellationToken)));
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
            .Where(c => !c.IsAddendum && c.Code.StartsWith(prefix))
            .OrderByDescending(c => c.Code.Length)
            .ThenByDescending(c => c.Code)
            .Select(c => c.Code)
            .FirstOrDefaultAsync(cancellationToken);

        var next = last is not null && int.TryParse(last.AsSpan(prefix.Length), out var number) ? number + 1 : 1;
        return $"{prefix}{next:D4}";
    }

    private static bool IsCreateKeyCollision(DbUpdateException ex) =>
        ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_contracts_created_by_create_key"
        };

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

        // UC-15 bước 3 / UC-26 bước 3: Hợp đồng hoặc Phụ lục bị Yêu cầu sửa thì kèm góp ý của người duyệt ở Lượt duyệt gần nhất.
        string? revisionReason = null;
        if (c.Status == ContractStatus.RevisionRequested)
        {
            var documentType = c.IsAddendum ? ApprovalSeed.AddendumDocumentType : ApprovalSeed.ContractDocumentType;
            revisionReason = await db.Set<ApprovalInstanceStep>()
                .AsNoTracking()
                .Where(s => s.ApprovalInstance.DocumentType == documentType
                    && s.ApprovalInstance.DocumentId == id
                    && s.Action == ApprovalAction.RequestRevision)
                .OrderByDescending(s => s.CompletedAtUtc)
                .Select(s => s.Reason)
                .FirstOrDefaultAsync(cancellationToken);
        }

        // Phụ lục: kèm Hợp đồng gốc và loại thay đổi; Hợp đồng: kèm danh sách Phụ lục (ADR 0014).
        var parent = c.ParentContractId is { } parentId
            ? await db.Set<Contract>().AsNoTracking().Where(p => p.Id == parentId)
                .Select(p => new ContractRef(p.Id, p.Code)).SingleOrDefaultAsync(cancellationToken)
            : null;
        var addenda = c.IsAddendum
            ? null
            : (await db.Set<Contract>().AsNoTracking().Where(a => a.ParentContractId == c.Id).OrderBy(a => a.Code)
                .Select(a => new { a.Id, a.Code, a.Status, a.EffectiveDate }).ToListAsync(cancellationToken))
                .Select(a => new AddendumSummary(a.Id, a.Code, a.Status.ToString(), ToDate(a.EffectiveDate))).ToList();
        var changeTypes = c.ChangeTypes is null ? null : JsonSerializer.Deserialize<List<string>>(c.ChangeTypes);

        // UC-19 bước 3: cảnh báo các hồ sơ đang gắn với Hợp đồng trước khi xác nhận hủy.
        ContractRelatedWarnings? relatedWarnings = null;
        if (!c.IsAddendum && c.Status is ContractStatus.Draft or ContractStatus.PendingApproval or ContractStatus.RevisionRequested or ContractStatus.Approved or ContractStatus.Active)
        {
            var pendingAddendaCount = addenda?.Count(a => a.Status is not ("Expired" or "Cancelled" or "Rejected")) ?? 0;
            var activePriceListsCount = await db.Set<PriceList>()
                .AsNoTracking()
                .CountAsync(p => p.ContractId == c.Id && (p.Status == "Active" || p.Status == "Approved"), cancellationToken);
            if (pendingAddendaCount > 0 || activePriceListsCount > 0)
            {
                relatedWarnings = new ContractRelatedWarnings(pendingAddendaCount, activePriceListsCount);
            }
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
            revisionReason,
            c.IsAddendum,
            parent,
            changeTypes,
            addenda,
            relatedWarnings);
    }
}
