namespace Qtkd.Api.Approvals;

/// <summary>Một dòng trong danh sách hồ sơ chờ xử lý (UC-04).</summary>
public record PendingApprovalItem(
    Guid InstanceId,
    string DocumentType,
    string DocumentTypeName,
    Guid DocumentId,
    string DocumentCode,
    string DocumentName,
    string? CustomerName,
    string? CustomerTaxCode,
    string SubmittedByName,
    DateTimeOffset SubmittedAtUtc,
    DateTimeOffset WaitingSinceUtc,
    int StepOrderNo,
    string StepName);

public record ApprovalAttachmentInfo(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt);

/// <summary>Tiến độ một Bước của lượt duyệt, kèm người xử lý và ý kiến/lý do.</summary>
public record ApprovalStepProgress(
    int OrderNo,
    string Name,
    string Status,
    IReadOnlyList<string> ApproverNames,
    string? CompletedByName,
    DateTimeOffset? CompletedAtUtc,
    string? Action,
    string? Reason);

/// <summary>Một Lượt duyệt của Hồ sơ; gửi lại sau Yêu cầu sửa tạo một lượt mới (ADR 0004).</summary>
public record ApprovalRound(
    Guid InstanceId,
    string Status,
    string SubmittedByName,
    DateTimeOffset SubmittedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    IReadOnlyList<ApprovalStepProgress> Steps,
    int WorkflowVersionNumber = 1);

/// <summary>Chi tiết Hồ sơ theo một Lượt duyệt: nội dung, tệp đính kèm, tiến độ và lịch sử (UC-04 bước 6).</summary>
public record ApprovalInstanceDetail(
    Guid InstanceId,
    string DocumentType,
    string DocumentTypeName,
    string DocumentCode,
    string DocumentName,
    IReadOnlyList<ApprovalDocumentField> Fields,
    IReadOnlyList<ApprovalAttachmentInfo> Attachments,
    ApprovalRound CurrentRound,
    IReadOnlyList<ApprovalRound> PreviousRounds,
    bool IsActionable,
    string? StatusMessage,
    ApprovalDocumentComparison? Comparison = null,
    IReadOnlyList<ApprovalDocumentTable>? Tables = null);

/// <summary>Tệp đính kèm đã mở để tải về; nơi nhận chịu trách nhiệm đóng <see cref="Content"/>.</summary>
public record ApprovalAttachmentFile(Stream Content, string FileName, string ContentType);
