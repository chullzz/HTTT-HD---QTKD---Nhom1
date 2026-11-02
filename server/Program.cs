using System.Collections.Concurrent;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:4000");

var app = builder.Build();
var contracts = new ConcurrentDictionary<string, ApprovalResult>();
var idempotentRequests = new ConcurrentDictionary<string, ApprovalResult>();

app.MapGet("/", () => Results.Ok(new
{
    service = "approval-api",
    status = "ok",
    endpoint = "POST /api/contracts/:contractId/submit"
}));

app.MapGet("/api/health", () => Results.Ok(new
{
    service = "approval-api",
    status = "ok",
    endpoint = "POST /api/contracts/:contractId/submit"
}));

app.MapPost("/api/contracts/{contractId}/submit", (
    string contractId,
    SubmitApprovalRequest request,
    HttpRequest httpRequest) =>
{
    var idempotencyKey = httpRequest.Headers["Idempotency-Key"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(idempotencyKey) &&
        idempotentRequests.TryGetValue(idempotencyKey, out var previousResult))
    {
        return Results.Ok(previousResult);
    }

    if (contracts.TryGetValue(contractId, out var existing) &&
        existing.Status == "pending_approval")
    {
        return Results.Conflict(new
        {
            message = "Hợp đồng đã có tiến trình phê duyệt đang thực thi."
        });
    }

    var errors = ValidateContract(request.Contract);
    if (string.IsNullOrWhiteSpace(request.Submitter?.Name) ||
        string.IsNullOrWhiteSpace(request.Submitter.Department))
    {
        errors.Add("Thiếu thông tin người gửi hồ sơ.");
    }
    if (errors.Count > 0)
    {
        return Results.UnprocessableEntity(new
        {
            message = "Hồ sơ chưa đủ điều kiện gửi duyệt.",
            errors
        });
    }

    var result = new ApprovalResult(
        ContractId: contractId,
        Status: "pending_approval",
        StatusText: "Chờ duyệt",
        PreviousStatus: request.Contract?.StatusText ?? request.Contract?.Status ?? string.Empty,
        Action: "Gửi hồ sơ trình duyệt",
        Actor: request.Submitter?.Name ?? string.Empty,
        Department: request.Submitter?.Department ?? string.Empty,
        CurrentStep: "Pháp chế",
        RemainingSteps: ["Ban Giám đốc"],
        Note: request.Note?.Trim() ?? string.Empty,
        SubmittedAt: DateTimeOffset.UtcNow);

    contracts[contractId] = result;
    if (!string.IsNullOrWhiteSpace(idempotencyKey))
    {
        idempotentRequests[idempotencyKey] = result;
    }

    return Results.Created($"/api/contracts/{Uri.EscapeDataString(contractId)}/submit", result);
});

app.Run();

static List<string> ValidateContract(ContractData? contract)
{
    var errors = new List<string>();
    if (contract?.Customer is null || contract.Customer.Status != "active")
    {
        errors.Add("Khách hàng phải tồn tại và đang hoạt động.");
    }

    if (string.IsNullOrWhiteSpace(contract?.StartDate) ||
        string.IsNullOrWhiteSpace(contract.EndDate))
    {
        errors.Add("Chưa đủ thời gian hiệu lực.");
    }
    else if (!DateTime.TryParseExact(contract.StartDate, "dd/MM/yyyy", CultureInfo.InvariantCulture,
                 DateTimeStyles.None, out var startDate) ||
             !DateTime.TryParseExact(contract.EndDate, "dd/MM/yyyy", CultureInfo.InvariantCulture,
                 DateTimeStyles.None, out var endDate))
    {
        errors.Add("Ngày hiệu lực phải có định dạng DD/MM/YYYY.");
    }
    else if (startDate > endDate)
    {
        errors.Add("Ngày bắt đầu không được sau ngày kết thúc.");
    }

    if (string.IsNullOrWhiteSpace(contract?.PaymentTerms) ||
        string.IsNullOrWhiteSpace(contract.ServiceTerms))
    {
        errors.Add("Chưa đủ nội dung điều khoản bắt buộc.");
    }

    if (string.IsNullOrWhiteSpace(contract?.Name))
    {
        errors.Add("Tên hợp đồng là bắt buộc.");
    }

    if (string.IsNullOrWhiteSpace(contract?.Id))
    {
        errors.Add("Mã hợp đồng là bắt buộc.");
    }

    if (string.IsNullOrWhiteSpace(contract?.Value) ||
        string.IsNullOrWhiteSpace(contract.Currency))
    {
        errors.Add("Giá trị và đơn vị tiền tệ là bắt buộc.");
    }
    else if (!decimal.TryParse(contract.Value.Replace(".", string.Empty), out var value) || value <= 0)
    {
        errors.Add("Giá trị hợp đồng phải lớn hơn 0.");
    }

    return errors;
}

public sealed record SubmitApprovalRequest(
    ContractData? Contract,
    string? Note,
    SubmitterData? Submitter);

public sealed record ContractData(
    string? Id,
    string? Name,
    CustomerData? Customer,
    string? Status,
    string? StatusText,
    string? StartDate,
    string? EndDate,
    string? PaymentTerms,
    string? ServiceTerms,
    string? Value,
    string? Currency);

public sealed record CustomerData(string? Id, string? Status, string? Name);

public sealed record SubmitterData(string? Id, string? Name, string? Department);

public sealed record ApprovalResult(
    string ContractId,
    string Status,
    string StatusText,
    string PreviousStatus,
    string Action,
    string Actor,
    string Department,
    string CurrentStep,
    string[] RemainingSteps,
    string Note,
    DateTimeOffset SubmittedAt);
