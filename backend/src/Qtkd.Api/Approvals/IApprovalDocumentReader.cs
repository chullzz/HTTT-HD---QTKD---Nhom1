using Qtkd.Api.Attachments;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>Thông tin rút gọn của một Hồ sơ cho danh sách hồ sơ chờ xử lý.</summary>
public record ApprovalDocumentSummary(Guid DocumentId, string Code, string Name, string? CustomerName, string? CustomerTaxCode);

/// <summary>Một dòng nội dung của Hồ sơ; Loại hồ sơ tự quyết định nhãn và cách trình bày.</summary>
public record ApprovalDocumentField(string Label, string Value);

/// <summary>Một dòng so sánh song song: giá trị ở hồ sơ gốc và ở Hồ sơ đang duyệt.</summary>
public record ApprovalComparisonRow(string Label, string OriginalValue, string ProposedValue, bool IsChanged);

/// <summary>
/// So sánh song song Hồ sơ đang duyệt với hồ sơ gốc (ví dụ Phụ lục với Hợp đồng gốc, UC-27).
/// <see cref="RelatedItems"/> là thông tin tham chiếu kèm hồ sơ gốc, ví dụ các Phụ lục đã Hiệu lực.
/// </summary>
public record ApprovalDocumentComparison(
    string OriginalTitle,
    string ProposedTitle,
    IReadOnlyList<ApprovalComparisonRow> Rows,
    IReadOnlyList<ApprovalDocumentField> RelatedItems);

/// <summary>Một bảng nội dung của Hồ sơ (ví dụ các dòng dịch vụ); <see cref="NumericColumns"/> là chỉ số các cột số, hiển thị căn phải.</summary>
public record ApprovalDocumentTable(
    string Title,
    IReadOnlyList<string> Columns,
    IReadOnlyList<int> NumericColumns,
    IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>
/// Nội dung Hồ sơ để người duyệt xem; module Phê duyệt không cần biết các trường riêng của từng Loại hồ sơ.
/// Tệp đính kèm lưu trong chính Hồ sơ (cột JSONB <c>attachments</c>), nên Loại hồ sơ trả kèm danh sách tệp.
/// </summary>
public record ApprovalDocumentContent(
    Guid DocumentId,
    string Code,
    string Name,
    Guid OwnerId,
    IReadOnlyList<ApprovalDocumentField> Fields,
    IReadOnlyList<StoredAttachment> Attachments,
    ApprovalDocumentComparison? Comparison = null,
    IReadOnlyList<ApprovalDocumentTable>? Tables = null);

/// <summary>
/// Mỗi Loại hồ sơ cài interface này để module Phê duyệt đọc được Hồ sơ mà không truy cập bảng của module khác
/// (ADR 0005). Tách khỏi <see cref="IDocumentApprovalHandler"/> vì ở đây chỉ đọc, không tham gia transaction duyệt.
/// </summary>
public interface IApprovalDocumentReader
{
    /// <summary>Mã Loại hồ sơ, khớp <see cref="WorkflowDefinition.DocumentType"/>.</summary>
    string DocumentType { get; }

    /// <summary>Tên Loại hồ sơ hiển thị cho người dùng.</summary>
    string DocumentTypeName { get; }

    /// <summary>Loại hồ sơ đã hỗ trợ quyết định duyệt; các loại đang tích hợp chỉ đọc tiến độ.</summary>
    bool SupportsDecisions => true;

    Task<IReadOnlyDictionary<Guid, ApprovalDocumentSummary>> GetSummariesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken);

    Task<ApprovalDocumentContent?> GetContentAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Quyền xem theo Loại hồ sơ, dành cho người không tham gia Lượt duyệt (UC-04 A6, đề bài mục 5.5).</summary>
    bool CanView(ApprovalDocumentContent document, ICurrentUser user);
}
