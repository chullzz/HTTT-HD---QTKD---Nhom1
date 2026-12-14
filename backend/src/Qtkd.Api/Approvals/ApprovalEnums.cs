using System.Text.Json.Serialization;

namespace Qtkd.Api.Approvals;

/// <summary>Trạng thái phiên bản Quy trình phê duyệt (UC-20).</summary>
public enum WorkflowDefinitionStatus
{
    /// <summary>Đang soạn thảo; được phép chỉnh sửa bước duyệt (UC-14).</summary>
    Draft = 1,

    /// <summary>Đang kích hoạt; hồ sơ gửi duyệt mới sẽ dùng phiên bản này (UC-03, UC-20).</summary>
    Active = 2,

    /// <summary>Đã ngừng sử dụng; lượt duyệt cũ vẫn chạy hết theo phiên bản này (PB-22).</summary>
    Inactive = 3,
}

/// <summary>Trạng thái của Lượt duyệt (CONTEXT.md).</summary>
public enum ApprovalInstanceStatus
{
    /// <summary>Đang chạy và còn bước phải xử lý.</summary>
    Running,

    /// <summary>Đồng ý ở bước cuối; Hồ sơ đã được duyệt.</summary>
    Approved,

    /// <summary>Bị Yêu cầu sửa; Hồ sơ trả về Người phụ trách (ADR 0004).</summary>
    RevisionRequested,

    /// <summary>Bị Từ chối; Hồ sơ kết thúc (ADR 0004).</summary>
    Rejected,

    /// <summary>Hồ sơ bị hủy khi đang Chờ duyệt; đóng Lượt duyệt trong cùng transaction (ADR 0005, UC-19).</summary>
    Cancelled,
}

/// <summary>Trạng thái của một Bước duyệt trong Lượt duyệt.</summary>
public enum ApprovalStepStatus
{
    /// <summary>Chưa tới bước này.</summary>
    Pending,

    /// <summary>Đang là bước hiện tại; danh sách Người duyệt đã được chốt.</summary>
    InProgress,

    /// <summary>Đã có người xử lý.</summary>
    Completed,

    /// <summary>Bước bị đóng do Lượt duyệt bị hủy (ADR 0005, UC-19).</summary>
    Cancelled,
}

/// <summary>Hành vi khi Hồ sơ bị Từ chối, cấu hình trên Loại hồ sơ (ADR 0016).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RejectionBehavior>))]
public enum RejectionBehavior
{
    /// <summary>Kết thúc vĩnh viễn, không sửa hay Gửi duyệt lại (ADR 0004).</summary>
    Terminate,

    /// <summary>Người phụ trách sửa về Nháp rồi Gửi duyệt lại; Lượt duyệt mới chạy từ bước đầu (ADR 0009).</summary>
    AllowResubmit,
}

/// <summary>Hành động kết thúc một Bước duyệt.</summary>
public enum ApprovalAction
{
    Approve,
    RequestRevision,
    Reject,
}
