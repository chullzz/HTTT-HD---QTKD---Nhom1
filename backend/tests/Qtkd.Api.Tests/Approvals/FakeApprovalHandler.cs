using Qtkd.Api.Approvals;

namespace Qtkd.Api.Tests.Approvals;

/// <summary>
/// Đóng vai một Loại hồ sơ đã cắm vào module Phê duyệt (ADR 0005) để test tích hợp engine phê duyệt.
/// Ghi lại các lời gọi để kiểm chứng việc gọi trong cùng transaction, và có công tắc giả lập lỗi
/// khi ghi trạng thái Hồ sơ.
/// </summary>
public sealed class FakeApprovalHandler(string documentType) : IDocumentApprovalHandler
{
    public string DocumentType { get; } = documentType;

    public bool CanSubmit { get; set; } = true;

    public bool ThrowOnSubmitted { get; set; }

    public bool ThrowOnApproved { get; set; }

    public bool ThrowOnRevisionRequested { get; set; }

    public bool ThrowOnRejected { get; set; }

    public List<string> Calls { get; } = [];

    public void Reset()
    {
        CanSubmit = true;
        ThrowOnSubmitted = false;
        ThrowOnApproved = false;
        ThrowOnRevisionRequested = false;
        ThrowOnRejected = false;
        Calls.Clear();
    }

    public Task<bool> CanSubmitAsync(Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken) =>
        Task.FromResult(CanSubmit);

    public Task OnSubmittedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        Calls.Add($"submitted:{documentId}");
        if (ThrowOnSubmitted)
        {
            throw new InvalidOperationException("Không ghi được trạng thái Hồ sơ (test).");
        }

        return Task.CompletedTask;
    }

    public Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        Calls.Add($"approved:{documentId}");
        if (ThrowOnApproved)
        {
            throw new InvalidOperationException("Không ghi được trạng thái Hồ sơ (test).");
        }

        return Task.CompletedTask;
    }

    public Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        Calls.Add($"revision:{documentId}");
        if (ThrowOnRevisionRequested)
        {
            throw new InvalidOperationException("Không ghi được trạng thái Hồ sơ (test).");
        }

        return Task.CompletedTask;
    }

    public Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        Calls.Add($"rejected:{documentId}");
        if (ThrowOnRejected)
        {
            throw new InvalidOperationException("Không ghi được trạng thái Hồ sơ (test).");
        }

        return Task.CompletedTask;
    }
}
