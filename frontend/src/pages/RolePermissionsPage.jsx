import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Check,
  Grid3x3,
  Lock,
  Plus,
  RefreshCw,
  RotateCcw,
  Save,
  Search,
  Shield,
  Users,
} from 'lucide-react';
import AlertBanner from '../components/ui/AlertBanner';
import Badge from '../components/ui/Badge';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import PermissionModuleChecklist from '../components/roles/PermissionModuleChecklist';
import RoleMatrixTable from '../components/roles/RoleMatrixTable';
import { ApprovalImpactModal, CreateRoleModal } from '../components/roles/RoleModals';
import useAuthUser from '../hooks/useAuthUser';
import { apiFetch, refreshCurrentUser } from '../services/api';
import {
  PERMISSIONS,
  buildPermissionMatrix,
  groupRolesByDepartment,
} from '../services/permissions';

const EMPTY_CREATE_FORM = {
  code: '',
  name: '',
  description: '',
  permissionCodes: [],
};

const ROLE_CODE_PATTERN = /^[A-Z0-9_]+$/;

function toRoleDraft(role) {
  return {
    name: role.name ?? '',
    description: role.description ?? '',
    permissionCodes: [...(role.permissionCodes ?? [])],
  };
}

function validateRoleFields(fields, { requireCode = false } = {}) {
  const errors = {};
  if (requireCode) {
    const code = fields.code.trim().toUpperCase();
    if (!code) errors.code = 'Vui lòng nhập mã vai trò.';
    else if (!ROLE_CODE_PATTERN.test(code)) {
      errors.code = 'Mã vai trò chỉ gồm chữ in hoa, số và dấu gạch dưới.';
    }
  }
  if (!fields.name.trim()) errors.name = 'Vui lòng nhập tên vai trò.';
  if (!fields.permissionCodes.length) {
    errors.permissionCodes = 'Vai trò phải có ít nhất một quyền.';
  }
  return errors;
}

function normalizeServerErrors(payloadErrors) {
  if (!payloadErrors || typeof payloadErrors !== 'object') return {};
  const mapped = {};
  for (const [key, value] of Object.entries(payloadErrors)) {
    const field = key.charAt(0).toLowerCase() + key.slice(1);
    mapped[field] = Array.isArray(value) ? value.join(' ') : String(value);
  }
  return mapped;
}

function toggleCodeInList(codes, code) {
  return codes.includes(code)
    ? codes.filter((item) => item !== code)
    : [...codes, code];
}

function toggleGroupInList(codes, groupCodes) {
  const allSelected = groupCodes.every((code) => codes.includes(code));
  if (allSelected) {
    const removeSet = new Set(groupCodes);
    return codes.filter((code) => !removeSet.has(code));
  }
  return Array.from(new Set([...codes, ...groupCodes]));
}

export default function RolePermissionsPage() {
  const { user, can } = useAuthUser();
  const canManage = can(PERMISSIONS.RoleManage);
  const loadAbortRef = useRef(null);

  const [roles, setRoles] = useState([]);
  const [availablePermissions, setAvailablePermissions] = useState([]);
  const [selectedRoleId, setSelectedRoleId] = useState(null);
  const [viewMode, setViewMode] = useState('editor'); // 'editor' | 'matrix'
  const [searchQuery, setSearchQuery] = useState('');

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState(null);
  const [notice, setNotice] = useState(null);

  const [draft, setDraft] = useState({ name: '', description: '', permissionCodes: [] });
  const [editErrors, setEditErrors] = useState({});
  const [saveError, setSaveError] = useState(null);
  const [saving, setSaving] = useState(false);

  const [createOpen, setCreateOpen] = useState(false);
  const [createForm, setCreateForm] = useState(EMPTY_CREATE_FORM);
  const [createErrors, setCreateErrors] = useState({});
  const [createErrorMessage, setCreateErrorMessage] = useState(null);

  const [impactConflict, setImpactConflict] = useState(null);

  const loadData = useCallback(async () => {
    loadAbortRef.current?.abort();
    const controller = new AbortController();
    loadAbortRef.current = controller;

    setLoading(true);
    setLoadError(null);
    try {
      const [rolesData, permissionsData] = await Promise.all([
        apiFetch('/api/v1/roles', { signal: controller.signal }),
        apiFetch('/api/v1/permissions', { signal: controller.signal }),
      ]);
      if (controller.signal.aborted) return;
      setRoles(rolesData ?? []);
      setAvailablePermissions(permissionsData ?? []);
      setSelectedRoleId((prev) => {
        if (prev && rolesData.some((r) => r.id === prev)) return prev;
        return rolesData[0]?.id ?? null;
      });
    } catch (err) {
      if (err.name === 'AbortError') return;
      setLoadError(
        err.status === 403
          ? 'Bạn không có quyền xem danh sách Vai trò và phân quyền.'
          : err.message || 'Không thể tải dữ liệu phân quyền.',
      );
    } finally {
      if (!controller.signal.aborted) setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadData();
    return () => loadAbortRef.current?.abort();
  }, [loadData]);

  const selectedRole = useMemo(
    () => roles.find((role) => role.id === selectedRoleId) ?? null,
    [roles, selectedRoleId],
  );

  useEffect(() => {
    if (!selectedRole) return;
    setDraft(toRoleDraft(selectedRole));
    setEditErrors({});
    setSaveError(null);
  }, [selectedRole]);

  const permissionMatrix = useMemo(
    () => buildPermissionMatrix(availablePermissions),
    [availablePermissions],
  );

  const departmentGroups = useMemo(() => groupRolesByDepartment(roles), [roles]);

  const filteredDepartmentGroups = useMemo(() => {
    const keyword = searchQuery.trim().toLocaleLowerCase('vi-VN');
    if (!keyword) return departmentGroups;
    return departmentGroups
      .map((dept) => ({
        ...dept,
        roles: dept.roles.filter((role) =>
          role.name.toLocaleLowerCase('vi-VN').includes(keyword)
          || role.code.toLowerCase().includes(keyword)
          || dept.name.toLocaleLowerCase('vi-VN').includes(keyword)),
      }))
      .filter((dept) => dept.roles.length > 0);
  }, [departmentGroups, searchQuery]);

  const orderedRoles = useMemo(
    () => departmentGroups.flatMap((dept) => dept.roles),
    [departmentGroups],
  );

  const isDirty = useMemo(() => {
    if (!selectedRole) return false;
    if (draft.name.trim() !== (selectedRole.name ?? '').trim()) return true;
    if ((draft.description ?? '').trim() !== (selectedRole.description ?? '').trim()) return true;
    const orig = [...(selectedRole.permissionCodes ?? [])].sort();
    const curr = [...draft.permissionCodes].sort();
    return orig.length !== curr.length || orig.some((code, i) => code !== curr[i]);
  }, [draft, selectedRole]);

  async function saveRole(confirmedApprovalInstanceIds = null) {
    if (!selectedRole || !canManage) return;
    const localErrors = validateRoleFields(draft);
    if (Object.keys(localErrors).length > 0) {
      setEditErrors(localErrors);
      return;
    }

    setSaving(true);
    setSaveError(null);
    setEditErrors({});
    setNotice(null);

    try {
      const updated = await apiFetch(`/api/v1/roles/${selectedRole.id}`, {
        method: 'PUT',
        body: JSON.stringify({
          name: draft.name.trim(),
          description: draft.description.trim() || null,
          permissionCodes: draft.permissionCodes,
          confirmedApprovalInstanceIds,
        }),
      });
      setRoles((prev) => prev.map((r) => (r.id === updated.id ? updated : r)));
      setImpactConflict(null);
      setNotice(`Đã lưu cấu hình phân quyền cho vai trò "${updated.name}".`);
      if (user?.roleCode === updated.code) {
        await refreshCurrentUser().catch(() => {});
      }
    } catch (err) {
      if (err.status === 409 && Array.isArray(err.payload?.affectedDocuments)) {
        setImpactConflict({
          message: err.payload?.detail || err.message,
          affectedDocuments: err.payload.affectedDocuments,
        });
      } else {
        setSaveError(err.payload?.detail || err.message || 'Không thể lưu thay đổi.');
        setEditErrors(normalizeServerErrors(err.payload?.errors));
      }
    } finally {
      setSaving(false);
    }
  }

  function openCreateModal() {
    setCreateForm(EMPTY_CREATE_FORM);
    setCreateErrors({});
    setCreateErrorMessage(null);
    setCreateOpen(true);
  }

  async function submitCreate(event) {
    event.preventDefault();
    const localErrors = validateRoleFields(createForm, { requireCode: true });
    if (Object.keys(localErrors).length > 0) {
      setCreateErrors(localErrors);
      return;
    }

    setSaving(true);
    setCreateErrors({});
    setCreateErrorMessage(null);
    setNotice(null);

    try {
      const created = await apiFetch('/api/v1/roles', {
        method: 'POST',
        body: JSON.stringify({
          code: createForm.code.trim().toUpperCase(),
          name: createForm.name.trim(),
          description: createForm.description.trim() || null,
          permissionCodes: createForm.permissionCodes,
        }),
      });
      setRoles((prev) => [...prev, created]);
      setSelectedRoleId(created.id);
      setCreateOpen(false);
      setViewMode('editor');
      setNotice(`Đã tạo vai trò mới "${created.name}" (${created.code}).`);
    } catch (err) {
      setCreateErrorMessage(err.payload?.detail || err.message || 'Không thể tạo vai trò mới.');
      setCreateErrors(normalizeServerErrors(err.payload?.errors));
    } finally {
      setSaving(false);
    }
  }

  function handleSelectRoleFromMatrix(roleId) {
    setSelectedRoleId(roleId);
    setViewMode('editor');
  }

  return (
    <div className="space-y-6 text-[#0F172A]">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-heading font-bold tracking-tight">Vai trò và phân quyền</h1>
          <p className="mt-1 text-sm text-[#475569]">
            Quản lý vai trò theo 6 phòng ban và ma trận phân quyền chức năng của hệ thống.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2.5">
          <div
            className="inline-flex rounded-md border border-[#CBD5E1] bg-white p-0.5"
            role="tablist"
            aria-label="Chế độ xem phân quyền"
          >
            <button
              id="tab-role-editor"
              type="button"
              role="tab"
              aria-selected={viewMode === 'editor'}
              aria-controls="panel-role-editor"
              onClick={() => setViewMode('editor')}
              className={`inline-flex items-center gap-1.5 px-3 py-1.5 text-sm font-medium rounded transition-colors ${
                viewMode === 'editor'
                  ? 'bg-[#0F766E] text-white'
                  : 'text-[#475569] hover:text-[#0F172A]'
              }`}
            >
              <Shield size={15} />
              Cấu hình Vai trò
            </button>
            <button
              id="tab-role-matrix"
              type="button"
              role="tab"
              aria-selected={viewMode === 'matrix'}
              aria-controls="panel-role-matrix"
              onClick={() => setViewMode('matrix')}
              className={`inline-flex items-center gap-1.5 px-3 py-1.5 text-sm font-medium rounded transition-colors ${
                viewMode === 'matrix'
                  ? 'bg-[#0F766E] text-white'
                  : 'text-[#475569] hover:text-[#0F172A]'
              }`}
            >
              <Grid3x3 size={15} />
              Ma trận 6 Phòng ban
            </button>
          </div>
          <Button variant="secondary" icon={RefreshCw} disabled={loading || saving} onClick={loadData}>
            Làm mới
          </Button>
          {canManage && (
            <Button icon={Plus} disabled={loading || saving} onClick={openCreateModal}>
              Tạo vai trò
            </Button>
          )}
        </div>
      </div>

      {!canManage && !loadError && (
        <AlertBanner
          type="info"
          title="Chế độ chỉ đọc"
          message="Tài khoản của bạn có quyền xem danh sách Vai trò nhưng không có quyền chỉnh sửa cấu hình phân quyền (Role.Manage)."
        />
      )}

      {loadError && <AlertBanner type="error" title="Không thể tải dữ liệu" message={loadError} />}
      {notice && (
        <div role="status">
          <AlertBanner type="success" title="Cập nhật thành công" message={notice} />
        </div>
      )}

      {loading ? (
        <Card>
          <p role="status" className="text-sm text-[#475569] py-8 text-center">
            Đang tải danh sách Vai trò và danh mục Quyền…
          </p>
        </Card>
      ) : viewMode === 'matrix' ? (
        <div id="panel-role-matrix" role="tabpanel" aria-labelledby="tab-role-matrix">
          <RoleMatrixTable
            departmentGroups={departmentGroups}
            orderedRoles={orderedRoles}
            permissionMatrix={permissionMatrix}
            onSelectRole={handleSelectRoleFromMatrix}
          />
        </div>
      ) : (
        <div
          id="panel-role-editor"
          role="tabpanel"
          aria-labelledby="tab-role-editor"
          className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start"
        >
          <Card
            className="lg:col-span-4"
            title="Vai trò theo 6 Phòng ban"
            description={`${roles.length} vai trò trong hệ thống`}
            bodyClassName="p-0"
          >
            <div className="p-3 border-b border-[#E2E8F0]">
              <div className="relative">
                <Search size={15} className="absolute left-3 top-1/2 -translate-y-1/2 text-[#64748B]" />
                <input
                  type="text"
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  placeholder="Tìm phòng ban, mã hoặc tên vai trò…"
                  className="w-full h-9 pl-9 pr-3 text-sm bg-white border border-[#CBD5E1] rounded focus:outline-none focus:ring-2 focus:ring-[#0284C7]"
                />
              </div>
            </div>

            <div className="divide-y divide-[#E2E8F0] max-h-[680px] overflow-y-auto">
              {filteredDepartmentGroups.length === 0 ? (
                <p className="p-5 text-sm text-[#64748B] text-center">
                  Không tìm thấy vai trò phù hợp.
                </p>
              ) : (
                filteredDepartmentGroups.map((dept) => (
                  <div key={dept.code} className="py-2">
                    <div className="px-4 py-1.5 text-xs font-semibold uppercase tracking-wider text-[#64748B] bg-[#F8FAFC]">
                      {dept.name}
                    </div>
                    {dept.roles.length === 0 ? (
                      <p className="px-4 py-2 text-xs text-[#64748B]">Chưa có vai trò.</p>
                    ) : (
                      <ul className="mt-1 space-y-0.5 px-2">
                        {dept.roles.map((role) => {
                          const isSelected = role.id === selectedRoleId;
                          return (
                            <li key={role.id}>
                              <button
                                type="button"
                                onClick={() => {
                                  setSelectedRoleId(role.id);
                                  setNotice(null);
                                }}
                                className={`w-full text-left px-3 py-2.5 rounded-md transition-colors border ${
                                  isSelected
                                    ? 'bg-[#F0FDFA] border-[#0F766E] text-[#0F172A]'
                                    : 'border-transparent hover:bg-[#F8FAFC] text-[#0F172A]'
                                }`}
                              >
                                <div className="flex items-center justify-between gap-2">
                                  <span className="font-semibold text-sm truncate">{role.name}</span>
                                  <span className="text-xs font-mono text-[#64748B] tabular-nums shrink-0">
                                    {role.permissionCodes.length} quyền
                                  </span>
                                </div>
                                <div className="mt-1 flex items-center justify-between text-xs text-[#64748B]">
                                  <span className="font-mono">{role.code}</span>
                                  <span className="inline-flex items-center gap-1 tabular-nums">
                                    <Users size={12} /> {role.userCount}
                                  </span>
                                </div>
                              </button>
                            </li>
                          );
                        })}
                      </ul>
                    )}
                  </div>
                ))
              )}
            </div>
          </Card>

          <div className="lg:col-span-8 space-y-6">
            {!selectedRole ? (
              <Card>
                <p className="text-sm text-[#475569] py-8 text-center">
                  Chọn một Vai trò bên trái để xem hoặc cấu hình quyền.
                </p>
              </Card>
            ) : (
              <Card
                title={selectedRole.name}
                description={`Mã vai trò: ${selectedRole.code} · Đang gắn với ${selectedRole.userCount} người dùng`}
                actions={
                  <Badge
                    status={isDirty ? 'warning' : 'active'}
                    text={isDirty ? 'Có thay đổi chưa lưu' : `${draft.permissionCodes.length} quyền`}
                  />
                }
              >
                <div className="space-y-6">
                  {saveError && (
                    <AlertBanner type="error" title="Không thể lưu cấu hình" message={saveError} />
                  )}

                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    <InputField
                      label="Tên vai trò"
                      required
                      value={draft.name}
                      onChange={(e) => setDraft((prev) => ({ ...prev, name: e.target.value }))}
                      disabled={!canManage || saving}
                      error={editErrors.name}
                    />
                    <InputField
                      label="Mô tả"
                      value={draft.description}
                      onChange={(e) => setDraft((prev) => ({ ...prev, description: e.target.value }))}
                      disabled={!canManage || saving}
                      error={editErrors.description}
                      placeholder="Mô tả trách nhiệm của vai trò"
                    />
                  </div>

                  <div className="space-y-3">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div>
                        <h3 className="text-sm font-semibold text-[#0F172A]">Ma trận chức năng được phép</h3>
                        <p className="text-xs text-[#64748B]">
                          Đánh dấu các quyền được cấp cho vai trò này. Menu và nút thao tác trên giao diện sẽ tự động ẩn/hiện tương ứng.
                        </p>
                      </div>
                      {!canManage && (
                        <span className="inline-flex items-center gap-1 text-xs text-[#64748B]">
                          <Lock size={13} /> Chỉ đọc
                        </span>
                      )}
                    </div>

                    {editErrors.permissionCodes && (
                      <p role="alert" className="text-xs text-[#BE123C]">{editErrors.permissionCodes}</p>
                    )}

                    <PermissionModuleChecklist
                      permissionMatrix={permissionMatrix}
                      selectedCodes={draft.permissionCodes}
                      onToggleCode={(code) =>
                        setDraft((prev) => ({
                          ...prev,
                          permissionCodes: toggleCodeInList(prev.permissionCodes, code),
                        }))
                      }
                      onToggleGroup={(groupCodes) =>
                        setDraft((prev) => ({
                          ...prev,
                          permissionCodes: toggleGroupInList(prev.permissionCodes, groupCodes),
                        }))
                      }
                      readOnly={!canManage}
                      disabled={saving}
                    />
                  </div>

                  {canManage && (
                    <div className="flex flex-wrap items-center justify-between gap-3 pt-4 border-t border-[#E2E8F0]">
                      <div className="text-xs text-[#64748B]">
                        {isDirty ? (
                          'Nhấn Lưu thay đổi để áp dụng cấu hình phân quyền mới.'
                        ) : (
                          <span className="inline-flex items-center gap-1 text-[#15803D]">
                            <Check size={14} /> Dữ liệu đã đồng bộ với hệ thống.
                          </span>
                        )}
                      </div>
                      <div className="flex items-center gap-2.5">
                        <Button
                          variant="secondary"
                          icon={RotateCcw}
                          disabled={!isDirty || saving}
                          onClick={() => {
                            setDraft(toRoleDraft(selectedRole));
                            setEditErrors({});
                            setSaveError(null);
                          }}
                        >
                          Khôi phục
                        </Button>
                        <Button
                          icon={Save}
                          disabled={!isDirty || saving}
                          onClick={() => saveRole(null)}
                        >
                          {saving ? 'Đang lưu…' : 'Lưu thay đổi'}
                        </Button>
                      </div>
                    </div>
                  )}
                </div>
              </Card>
            )}
          </div>
        </div>
      )}

      <CreateRoleModal
        isOpen={createOpen}
        onClose={() => { if (!saving) setCreateOpen(false); }}
        form={createForm}
        onChangeForm={(field, value) => setCreateForm((prev) => ({ ...prev, [field]: value }))}
        errors={createErrors}
        errorMessage={createErrorMessage}
        saving={saving}
        permissionMatrix={permissionMatrix}
        onToggleCode={(code) =>
          setCreateForm((prev) => ({
            ...prev,
            permissionCodes: toggleCodeInList(prev.permissionCodes, code),
          }))
        }
        onToggleGroup={(groupCodes) =>
          setCreateForm((prev) => ({
            ...prev,
            permissionCodes: toggleGroupInList(prev.permissionCodes, groupCodes),
          }))
        }
        onSubmit={submitCreate}
      />

      <ApprovalImpactModal
        impactConflict={impactConflict}
        onClose={() => { if (!saving) setImpactConflict(null); }}
        onConfirm={() => saveRole(impactConflict.affectedDocuments.map((d) => d.approvalInstanceId))}
        saving={saving}
      />
    </div>
  );
}
