// UC-14, PB-16 (TASK-55): hàm thuần cho màn hình khai báo Bước duyệt.

export const REJECTION_BEHAVIOR_LABELS = { Terminate: 'Kết thúc', AllowResubmit: 'Cho sửa và gửi lại' };

/** Danh sách id sau khi dời bước ở vị trí `index` lên (-1) hoặc xuống (+1); null nếu không dời được. */
export function moveStepIds(ids, index, delta) {
  const target = index + delta;
  if (index < 0 || index >= ids.length || target < 0 || target >= ids.length) return null;
  const next = [...ids];
  [next[index], next[target]] = [next[target], next[index]];
  return next;
}

/** Nhãn người xử lý của bước: tên Vai trò hoặc họ tên Người dùng, lấy từ approver-options. */
export function approverLabel(step, options) {
  if (step.approverRoleCode) {
    const role = options?.roles?.find(r => r.code === step.approverRoleCode);
    return `Vai trò: ${role?.name ?? step.approverRoleCode}`;
  }
  const user = options?.users?.find(u => u.id === step.approverUserId);
  return `Người dùng: ${user?.fullName ?? 'không còn trong hệ thống'}`;
}

/** Bản nháp form từ một bước có sẵn, hoặc form trống khi thêm bước. */
export function toStepDraft(step) {
  if (!step) return { name: '', kind: 'role', roleCode: '', userId: '' };
  return {
    id: step.id,
    name: step.name,
    kind: step.approverUserId ? 'user' : 'role',
    roleCode: step.approverRoleCode ?? '',
    userId: step.approverUserId ?? '',
  };
}

/** Kiểm tra phía giao diện; API vẫn kiểm tra lại người xử lý còn hoạt động và có quyền duyệt. */
export function validateStepDraft(draft) {
  const errors = {};
  const name = draft.name?.trim() ?? '';
  if (!name) errors.name = 'Tên bước bắt buộc.';
  else if (name.length > 200) errors.name = 'Tên bước tối đa 200 ký tự.';
  if (draft.kind === 'role' ? !draft.roleCode : !draft.userId) {
    errors.approver = draft.kind === 'role' ? 'Chọn Vai trò xử lý bước.' : 'Chọn Người dùng xử lý bước.';
  }
  return errors;
}

/** Body gửi API: đúng một trong Vai trò hoặc Người dùng. */
export function toStepPayload(draft, version) {
  return {
    name: draft.name.trim(),
    approverRoleCode: draft.kind === 'role' ? draft.roleCode : null,
    approverUserId: draft.kind === 'user' ? draft.userId : null,
    version,
  };
}
