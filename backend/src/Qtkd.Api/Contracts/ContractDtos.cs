using Qtkd.Api.Customers;

namespace Qtkd.Api.Contracts;

/// <summary>Quy định nhập liệu của Hợp đồng.</summary>
public static class ContractRules
{
    public const int MaxNameLength = 255;

    public const int MaxTermsLength = 4000;

    public static readonly string[] Currencies = ["VND", "USD"];

    /// <summary>Định dạng ngày client gửi lên (ISO).</summary>
    public const string DateFormat = "yyyy-MM-dd";
}

/// <summary>
/// Nội dung Hợp đồng gửi lên từ form tạo/sửa (multipart/form-data). Mọi trường đều là chuỗi/nullable để controller tự kiểm tra
/// và trả thông báo tiếng Việt theo từng ô, thay vì lỗi binding chung; số và ngày parse theo InvariantCulture
/// để không phụ thuộc ngôn ngữ của máy chủ.
/// </summary>
public class ContractContentRequest
{
    public string? Name { get; set; }

    /// <summary>Ngày bắt đầu, dạng <c>yyyy-MM-dd</c>.</summary>
    public string? StartDate { get; set; }

    /// <summary>Ngày kết thúc, dạng <c>yyyy-MM-dd</c>.</summary>
    public string? EndDate { get; set; }

    /// <summary>Giá trị hợp đồng, chữ số và dấu chấm thập phân (ví dụ <c>2400000000</c>).</summary>
    public string? Value { get; set; }

    public string? Currency { get; set; }

    public string? PaymentTerms { get; set; }

    public string? ServiceTerms { get; set; }

    /// <summary>Tệp đính kèm mới (không bắt buộc khi lưu nháp; CTR-02 chỉ bắt buộc khi gửi duyệt).</summary>
    public List<IFormFile>? Files { get; set; }
}

/// <summary>Form tạo Hợp đồng (PB-02).</summary>
public class CreateContractRequest : ContractContentRequest
{
    public string? CustomerId { get; set; }
}

/// <summary>Form sửa Hợp đồng chưa duyệt (PB-17). Không đổi được Khách hàng.</summary>
public class UpdateContractRequest : ContractContentRequest
{
    /// <summary>Giá trị <c>version</c> đọc được lúc mở form; lệch với bản ghi hiện tại thì không lưu (chống sửa đè).</summary>
    public int? Version { get; set; }

    /// <summary>Tệp đính kèm cũ cần bỏ.</summary>
    public List<Guid>? RemovedAttachmentIds { get; set; }
}

public record AttachmentInfo(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt);

public record ContractOwnerInfo(Guid Id, string FullName, string DepartmentName);

public record ContractListItem(
    Guid Id,
    string Code,
    string Name,
    CustomerSummary Customer,
    decimal? Value,
    string Currency,
    string Status,
    ContractOwnerInfo Owner,
    DateTimeOffset CreatedAt);

public record ContractDetail(
    Guid Id,
    string Code,
    string Name,
    CustomerSummary Customer,
    DateOnly? StartDate,
    DateOnly? EndDate,
    decimal? Value,
    string Currency,
    string? PaymentTerms,
    string? ServiceTerms,
    string Status,
    ContractOwnerInfo Owner,
    DateTimeOffset CreatedAt,
    List<AttachmentInfo> Attachments,
    int Version,
    int ContentVersion,
    string? RevisionReason);
