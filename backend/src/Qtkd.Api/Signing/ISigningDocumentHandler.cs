using Qtkd.Api.Shared;

namespace Qtkd.Api.Signing;

/// <summary>
/// Thông tin Hồ sơ gốc mà module sở hữu cung cấp cho module Ký điện tử (ADR 0001, ADR 0015).
/// </summary>
public sealed record SigningDocumentInfo(
    string DocumentType,
    string DocumentTypeName,
    Guid DocumentId,
    string Code,
    string Name,
    string Status,
    int ContentVersion,
    Guid OwnerId,
    Guid? AssignedUserId,
    Guid CustomerId,
    string CustomerName,
    bool IsApprovedForSigning,
    bool IsRevoked);

public sealed record SigningBlockReason(string Code, string Message);

/// <summary>
/// Mỗi Loại hồ sơ (Hợp đồng, Phụ lục hợp đồng, Bảng thanh toán) cài interface công khai này
/// để module <c>Signing/</c> đọc thông tin, kiểm quyền và cập nhật trạng thái nghiệp vụ
/// trong cùng giao dịch CSDL mà không truy cập trực tiếp bảng của module khác (ADR 0001, ADR 0005, ADR 0015).
/// </summary>
public interface ISigningDocumentHandler
{
    /// <summary>Mã Loại hồ sơ trong <c>esign_sessions.document_type</c>: <c>Contract</c>, <c>Addendum</c>, <c>PaymentSheet</c>.</summary>
    string DocumentType { get; }

    /// <summary>Tên hiển thị tiếng Việt của Loại hồ sơ theo CONTEXT.md.</summary>
    string DocumentTypeName { get; }

    /// <summary>Hướng dẫn nghiệp vụ khi Phiên ký đã Ký thành công nên không thể hủy hoặc gửi lại.</summary>
    string AlreadySignedGuidance => "Muốn thay đổi nội dung Hồ sơ đã ký, vui lòng thực hiện theo quy trình điều chỉnh tương ứng.";

    /// <summary>Trả về lý do chặn gửi lại Phiên ký (nếu Hồ sơ đang ở trạng thái đặc biệt như Yêu cầu sửa).</summary>
    SigningBlockReason? GetResendBlockReason(SigningDocumentInfo document) => null;

    /// <summary>Đọc thông tin hiện tại của Hồ sơ (không theo dõi thay đổi EF).</summary>
    Task<SigningDocumentInfo?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Kiểm tra Người dùng nội bộ có quyền xem Hồ sơ và Phiên ký của Hồ sơ hay không.</summary>
    bool CanView(SigningDocumentInfo document, ICurrentUser user);

    /// <summary>Kiểm tra Người dùng nội bộ có phải Người phụ trách được phép Hủy / Gửi lại Phiên ký (UC-18) hay không.</summary>
    bool CanManageSigning(SigningDocumentInfo document, ICurrentUser user);

    /// <summary>Khóa dòng Hồ sơ (<c>SELECT ... FOR UPDATE</c>) trong transaction hiện tại để chống gửi lại đồng thời.</summary>
    Task LockDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>
    /// Xử lý khi Phiên ký kết thúc ở Ký thất bại hoặc Hủy ký (gửi lỗi hết lượt, hết hạn, hủy, một bên từ chối; PAY-07):
    /// Hợp đồng và Phụ lục giữ nguyên kết quả phê duyệt; riêng Bảng thanh toán chuyển về <c>RevisionRequested</c> (Yêu cầu sửa).
    /// <paramref name="actorUserId"/> là <c>null</c> khi do hệ thống hoặc Khách hàng.
    /// </summary>
    Task OnSigningStoppedAsync(
        Guid documentId,
        Guid? actorUserId,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Xử lý khi Lượt ký cuối hoàn tất qua callback của Dịch vụ ký điện tử (UC-17 bước 8, ADR 0015):
    /// Hợp đồng và Phụ lục giữ nguyên trạng thái phê duyệt/hiệu lực; riêng Bảng thanh toán chuyển sang <c>SigningComplete</c> (Ký hoàn tất).
    /// </summary>
    Task OnSigningCompletedAsync(Guid documentId, DateTimeOffset now, CancellationToken cancellationToken);
}
