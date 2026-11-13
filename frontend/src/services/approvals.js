// Gọi API phê duyệt thật của backend (ADR 0005, ADR 0006).
// Màn hình mô phỏng vẫn dùng approvalStore; khi có Lượt duyệt thật (id GUID) thì dùng các hàm ở đây.

import { apiFetch } from './api.js';

// Mã quyết định khớp enum ApprovalAction của backend.
export const APPROVAL_DECISIONS = {
  approve: 'Approve',
  revision: 'RequestRevision',
  reject: 'Reject'
};

export function getApprovalInstance(instanceId) {
  return apiFetch(`/api/v1/approvals/instances/${instanceId}`);
}

export function decideApprovalInstance(instanceId, decision, reason = null) {
  return apiFetch(`/api/v1/approvals/instances/${instanceId}/decision`, {
    method: 'POST',
    body: JSON.stringify({ decision, reason })
  });
}
