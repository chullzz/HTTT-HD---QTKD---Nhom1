using Qtkd.Api.Customers;

namespace Qtkd.Api.Contracts;

/// <summary>Quy định nhập liệu của Hợp đồng.</summary>
public static class ContractRules
{
    public const int MaxNameLength = 255;

    public const int MaxTermsLength = 4000;

    public static readonly string[] Currencies = ["VND", "USD"];

    /// <summary>Loại thay đổi của Phụ lục (UC-25): Đơn giá, Thời hạn, Điều khoản thanh toán, Bổ sung dịch vụ.</summary>
    public static readonly string[] AddendumChangeTypes = ["UnitPrice", "Term", "PaymentTerms", "AddService"];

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

/// <summary>
/// Form tạo Phụ lục (PB-27, UC-25). Đơn giá và dịch vụ bổ sung chỉ mô tả trong <see cref="Content"/>;
/// giá áp dụng qua phiên bản Bảng giá mới gắn Phụ lục (ADR 0014).
/// </summary>
public class CreateAddendumRequest
{
    public List<string>? ChangeTypes { get; set; }

    public string? Content { get; set; }

    /// <summary>Ngày hiệu lực của Phụ lục, dạng <c>yyyy-MM-dd</c>.</summary>
    public string? EffectiveDate { get; set; }

    /// <summary>Ngày kết thúc mới, bắt buộc khi có thay đổi Thời hạn.</summary>
    public string? NewEndDate { get; set; }

    /// <summary>Điều khoản thanh toán mới, bắt buộc khi có thay đổi Điều khoản thanh toán.</summary>
    public string? NewPaymentTerms { get; set; }

    public List<IFormFile>? Files { get; set; }
}

/// <summary>Form sửa Phụ lục chưa duyệt (PB-28, UC-26).</summary>
public class UpdateAddendumRequest : CreateAddendumRequest
{
    /// <summary>Giá trị <c>version</c> đọc được lúc mở form; lệch với bản ghi hiện tại thì không lưu (chống sửa đè).</summary>
    public int? Version { get; set; }

    /// <summary>Tệp đính kèm cũ cần bỏ.</summary>
    public List<Guid>? RemovedAttachmentIds { get; set; }
}

/// <summary>Yêu cầu hủy Hợp đồng hoặc Phụ lục (PB-21, PB-28, UC-19, UC-26 A1, CTR-06).</summary>
public class CancelContractRequest
{
    /// <summary>Lý do hủy (bắt buộc).</summary>
    public string? Reason { get; set; }

    /// <summary>Giá trị <c>version</c> đọc được lúc mở chi tiết (chống xung đột đồng thời).</summary>
    public int? Version { get; set; }
}

public record ContractRef(Guid Id, string Code);

public record AddendumSummary(Guid Id, string Code, string Status, DateOnly? EffectiveDate);

public record ContractRelatedWarnings(int PendingAddendaCount, int ActivePriceListsCount);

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
    string? RevisionReason,
    bool IsAddendum = false,
    ContractRef? ParentContract = null,
    IReadOnlyList<string>? ChangeTypes = null,
    IReadOnlyList<AddendumSummary>? Addenda = null,
    ContractRelatedWarnings? RelatedWarnings = null);
