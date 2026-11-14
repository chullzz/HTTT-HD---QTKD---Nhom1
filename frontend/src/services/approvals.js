// Gọi API phê duyệt thật của backend (ADR 0005, ADR 0006).
// Dùng chung API đọc của TASK-09 cho màn hình chi tiết và màn hình phê duyệt.

import { apiFetch } from './api.js';

// Mã quyết định khớp enum ApprovalAction của backend.
export const APPROVAL_DECISIONS = {
  approve: 'Approve',
  revision: 'RequestRevision',
  reject: 'Reject'
};

export function getApprovalInstance(instanceId) {
  return apiFetch(`/api/v1/approvals/${instanceId}`);
}

export function decideApprovalInstance(instanceId, decision, reason = null) {
  return apiFetch(`/api/v1/approvals/${instanceId}/decision`, {
    method: 'POST',
    body: JSON.stringify({ decision, reason })
  });
}
