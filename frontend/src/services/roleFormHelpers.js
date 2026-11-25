export const ROLE_CODE_PATTERN = /^[A-Z0-9_]+$/;

export function toRoleDraft(role) {
  return {
    name: role?.name ?? '',
    description: role?.description ?? '',
    permissionCodes: [...(role?.permissionCodes ?? [])],
  };
}

export function validateRoleFields(fields, { requireCode = false } = {}) {
  const errors = {};
  if (requireCode) {
    const code = (fields.code ?? '').trim().toUpperCase();
    if (!code) errors.code = 'Vui lòng nhập mã vai trò.';
    else if (!ROLE_CODE_PATTERN.test(code)) {
      errors.code = 'Mã vai trò chỉ gồm chữ in hoa, số và dấu gạch dưới.';
    }
  }
  if (!(fields.name ?? '').trim()) errors.name = 'Vui lòng nhập tên vai trò.';
  if (!Array.isArray(fields.permissionCodes) || fields.permissionCodes.length === 0) {
    errors.permissionCodes = 'Vai trò phải có ít nhất một quyền.';
  }
  return errors;
}

export function normalizeServerErrors(payloadErrors) {
  if (!payloadErrors || typeof payloadErrors !== 'object') return {};
  const mapped = {};
  for (const [key, value] of Object.entries(payloadErrors)) {
    const field = key.charAt(0).toLowerCase() + key.slice(1);
    mapped[field] = Array.isArray(value) ? value.join(' ') : String(value);
  }
  return mapped;
}

export function toggleCodeInList(codes, code) {
  return codes.includes(code)
    ? codes.filter((item) => item !== code)
    : [...codes, code];
}

export function toggleGroupInList(codes, groupCodes) {
  const allSelected = groupCodes.every((code) => codes.includes(code));
  if (allSelected) {
    const removeSet = new Set(groupCodes);
    return codes.filter((code) => !removeSet.has(code));
  }
  return Array.from(new Set([...codes, ...groupCodes]));
}

export function hasBlockingApprovalImpact(affectedDocuments) {
  if (!Array.isArray(affectedDocuments) || affectedDocuments.length === 0) return false;
  return affectedDocuments.some((doc) => !doc.hasOtherApprover);
}
