namespace Qtkd.Api.Approvals;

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
}

/// <summary>Hành động kết thúc một Bước duyệt.</summary>
public enum ApprovalAction
{
    Approve,
    RequestRevision,
    Reject,
}
