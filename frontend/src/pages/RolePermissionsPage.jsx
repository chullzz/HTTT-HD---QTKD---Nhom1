import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { Check, Grid3X3, Plus, RefreshCw, Save, Shield, SlidersHorizontal, Users } from 'lucide-react';
import AlertBanner from '../components/ui/AlertBanner';
import Badge from '../components/ui/Badge';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import Modal from '../components/ui/Modal';
import TextareaField from '../components/ui/TextareaField';
import useAuthUser from '../hooks/useAuthUser';
import { apiFetch } from '../services/api';
import {
  PERMISSIONS,
  buildPermissionMatrix,
  groupRolesByDepartment,
} from '../services/permissions';

const ROLE_CODE_PATTERN = /^[A-Z][A-Z0-9_]{0,49}$/;
const DOCUMENT_TYPE_LABELS = {
  Contract: 'Hợp đồng',
  PriceList: 'Bảng giá',
  PaymentSheet: 'Bảng thanh toán',
};

function toggleCode(codes, code) {
  return codes.includes(code) ? codes.filter((item) => item !== code) : [...codes, code];
}

function toggleModuleCodes(codes, moduleActions) {
  const moduleCodes = moduleActions.map((item) => item.code);
  const allSelected = moduleCodes.every((code) => codes.includes(code));
  if (allSelected) {
    return codes.filter((code) => !moduleCodes.includes(code));
  }
  return [...new Set([...codes, ...moduleCodes])];
}

export default function RolePermissionsPage() {
  const { can } = useAuthUser();
  const canManage = can(PERMISSIONS.RoleManage);

  const [roles, setRoles] = useState([]);
  const [availablePermissions, setAvailablePermissions] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [query, setQuery] = useState('');
  const [viewMode, setViewMode] = useState('editor'); // 'editor' | 'matrix'

  const [selectedRoleId, setSelectedRoleId] = useState(null);
  const [draft, setDraft] = useState({ name: '', description: '', permissionCodes: [] });
  const [fieldErrors, setFieldErrors] = useState({});
  const [saving, setSaving] = useState(false);

  const [createOpen, setCreateOpen] = useState(false);
  const [createForm, setCreateForm] = useState({ code: '', name: '', description: '', permissionCodes: [] });
  const [createErrors, setCreateErrors] = useState({});
  const [createErrorBanner, setCreateErrorBanner] = useState('');

  const [impactModal, setImpactModal] = useState(null);

  const loadData = useCallback(async (signal) => {
    setLoading(true);
    setError('');
    try {
      const [roleRows, permissionCodes] = await Promise.all([
        apiFetch('/api/v1/roles', { signal }),
        apiFetch('/api/v1/permissions', { signal }),
      ]);
      if (signal?.aborted) return;
      setRoles(roleRows);
      setAvailablePermissions(permissionCodes);
      setSelectedRoleId((current) => {
        if (current && roleRows.some((role) => role.id === current)) return current;
        return roleRows[0]?.id ?? null;
      });
    } catch (err) {
      if (err.name === 'AbortError') return;
      setRoles([]);
      setError(err.status === 403
        ? 'Bạn không có quyền xem danh sách Vai trò và phân quyền.'
        : err.message || 'Không thể tải danh sách Vai trò và Quyền.');
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    loadData(controller.signal);
    return () => controller.abort();
  }, [loadData]);

  const selectedRole = useMemo(
    () => roles.find((role) => role.id === selectedRoleId) ?? null,
    [roles, selectedRoleId],
  );

  useEffect(() => {
    if (!selectedRole) return;
    setDraft({
      name: selectedRole.name ?? '',
      description: selectedRole.description ?? '',
      permissionCodes: [...(selectedRole.permissionCodes ?? [])],
    });
    setFieldErrors({});
  }, [selectedRole]);

  const permissionMatrix = useMemo(
    () => buildPermissionMatrix(availablePermissions),
    [availablePermissions],
  );

  const filteredRoles = useMemo(() => {
    const keyword = query.trim().toLocaleLowerCase('vi-VN');
    if (!keyword) return roles;
    return roles.filter((role) =>
      role.code.toLowerCase().includes(keyword)
      || role.name.toLocaleLowerCase('vi-VN').includes(keyword)
      || (role.description ?? '').toLocaleLowerCase('vi-VN').includes(keyword),
    );
  }, [roles, query]);

  const departmentGroups = useMemo(
    () => groupRolesByDepartment(filteredRoles),
    [filteredRoles],
  );

  const isDirty = useMemo(() => {
    if (!selectedRole) return false;
    const savedCodes = [...(selectedRole.permissionCodes ?? [])].sort();
    const draftCodes = [...draft.permissionCodes].sort();
    return draft.name.trim() !== (selectedRole.name ?? '')
      || (draft.description.trim() || null) !== (selectedRole.description ?? null)
      || savedCodes.length !== draftCodes.length
      || savedCodes.some((code, index) => code !== draftCodes[index]);
  }, [selectedRole, draft]);

  async function saveRole(confirmedApprovalInstanceIds = null) {
    if (!selectedRole || !canManage) return;
    const validation = {};
    if (!draft.name.trim() || draft.name.trim().length > 200) {
      validation.name = 'Tên Vai trò phải có từ 1 đến 200 ký tự.';
    }
    if (draft.permissionCodes.length === 0) {
      validation.permissionCodes = 'Chọn ít nhất một Quyền hợp lệ từ danh sách.';
    }
    if (Object.keys(validation).length > 0) {
      setFieldErrors(validation);
      return;
    }

    setSaving(true);
    setError('');
    setNotice('');
    setFieldErrors({});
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
      setRoles((previous) => previous.map((role) => (role.id === updated.id ? updated : role)));
      setImpactModal(null);
      setNotice(`Đã cập nhật Vai trò "${updated.name}". Quyền mới có hiệu lực từ lần đăng nhập hoặc làm mới phiên tiếp theo.`);
    } catch (err) {
      if (err.status === 409 && Array.isArray(err.payload?.affectedDocuments)) {
        const affectedDocuments = err.payload.affectedDocuments;
        setImpactModal({
          title: err.payload.title || 'Cảnh báo Hồ sơ chờ duyệt bị ảnh hưởng',
          affectedDocuments,
          blocked: affectedDocuments.some((doc) => !doc.hasOtherApprover),
        });
      } else if (err.status === 400 && Object.keys(err.errors ?? {}).length > 0) {
        setFieldErrors(err.errors);
      } else {
        setError(err.message || 'Không thể lưu thay đổi Vai trò.');
      }
    } finally {
      setSaving(false);
    }
  }

  function openCreateModal() {
    setCreateForm({ code: '', name: '', description: '', permissionCodes: [] });
    setCreateErrors({});
    setCreateErrorBanner('');
    setCreateOpen(true);
  }

  async function submitCreate(event) {
    event.preventDefault();
    if (!canManage) return;
    const normalizedCode = createForm.code.trim().toUpperCase();
    const validation = {};
    if (!ROLE_CODE_PATTERN.test(normalizedCode)) {
      validation.code = 'Mã Vai trò phải bắt đầu bằng chữ cái và chỉ gồm chữ cái, chữ số hoặc dấu gạch dưới, tối đa 50 ký tự.';
    }
    if (!createForm.name.trim() || createForm.name.trim().length > 200) {
      validation.name = 'Tên Vai trò phải có từ 1 đến 200 ký tự.';
    }
    if (createForm.permissionCodes.length === 0) {
      validation.permissionCodes = 'Chọn ít nhất một Quyền hợp lệ từ danh sách.';
    }
    if (Object.keys(validation).length > 0) {
      setCreateErrors(validation);
      return;
    }

    setSaving(true);
    setCreateErrors({});
    setCreateErrorBanner('');
    try {
      const created = await apiFetch('/api/v1/roles', {
        method: 'POST',
        body: JSON.stringify({
          code: normalizedCode,
          name: createForm.name.trim(),
          description: createForm.description.trim() || null,
          permissionCodes: createForm.permissionCodes,
        }),
      });
      setRoles((previous) => [...previous, created].sort((a, b) => a.code.localeCompare(b.code)));
      setSelectedRoleId(created.id);
      setCreateOpen(false);
      setViewMode('editor');
      setNotice(`Đã tạo Vai trò "${created.name}" (${created.code}).`);
    } catch (err) {
      if (err.status === 400 && Object.keys(err.errors ?? {}).length > 0) {
        setCreateErrors(err.errors);
      } else {
        setCreateErrorBanner(err.message || 'Không thể tạo Vai trò mới.');
      }
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="space-y-6 text-[#0F172A]">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-2xl font-heading font-bold tracking-tight">Vai trò và phân quyền</h1>
          <p className="mt-1 text-sm text-[#475569]">
            Cấu hình gói Quyền cho từng Vai trò theo 6 Phòng ban. Vai trò cấp trên chứa đầy đủ Quyền cần thiết, không kế thừa.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2.5">
          <div className="inline-flex rounded border border-[#CBD5E1] bg-white p-0.5" role="tablist" aria-label="Chế độ xem phân quyền">
            <button
              type="button"
              role="tab"
              aria-selected={viewMode === 'editor'}
              onClick={() => setViewMode('editor')}
              className={`inline-flex items-center gap-1.5 px-3 py-1.5 text-sm font-medium rounded-sm transition-colors ${
                viewMode === 'editor' ? 'bg-[#0F766E] text-white' : 'text-[#475569] hover:text-[#0F172A]'
              }`}
            >
              <SlidersHorizontal size={15} />
              Cấu hình Vai trò
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={viewMode === 'matrix'}
              onClick={() => setViewMode('matrix')}
              className={`inline-flex items-center gap-1.5 px-3 py-1.5 text-sm font-medium rounded-sm transition-colors ${
                viewMode === 'matrix' ? 'bg-[#0F766E] text-white' : 'text-[#475569] hover:text-[#0F172A]'
              }`}
            >
              <Grid3X3 size={15} />
              Ma trận 6 Phòng ban
            </button>
          </div>
          <Button variant="secondary" icon={RefreshCw} disabled={loading || saving} onClick={() => loadData()}>
            Làm mới
          </Button>
          {canManage && (
            <Button icon={Plus} disabled={loading || saving} onClick={openCreateModal}>
              Thêm vai trò
            </Button>
          )}
        </div>
      </div>

      {error && <AlertBanner type="error" title="Không thể thực hiện thao tác" message={error} />}
      {notice && (
        <div role="status" className="rounded border border-[#BBF7D0] bg-[#F0FDF4] px-4 py-3 text-sm text-[#15803D]">
          {notice}
        </div>
      )}

      {!canManage && !loading && !error && (
        <AlertBanner
          type="info"
          title="Chế độ chỉ đọc"
          message="Tài khoản của bạn chỉ có quyền xem danh sách Vai trò (Role.View). Các ô chọn Quyền và thao tác tạo/sửa đã được khóa."
        />
      )}

      {loading ? (
        <Card>
          <p role="status" className="py-8 text-center text-sm text-[#475569]">
            Đang tải danh sách Vai trò và danh mục Quyền…
          </p>
        </Card>
      ) : viewMode === 'matrix' ? (
        <Card
          title="Ma trận Vai trò × Quyền cho 6 Phòng ban"
          subtitle="Tổng quan quyền truy cập theo từng Phân hệ của toàn bộ Vai trò. Nhấn vào tên Vai trò để mở cấu hình chi tiết."
          bodyClassName="p-0"
        >
          <div className="overflow-x-auto">
            <table className="w-full text-sm text-left border-collapse">
              <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]">
                <tr>
                  <th className="px-4 py-3 font-semibold sticky left-0 bg-[#F8FAFC] z-10 min-w-[220px] border-r border-[#E2E8F0]">
                    Phân hệ / Quyền
                  </th>
                  {roles.map((role) => (
                    <th key={role.id} className="px-3 py-3 font-semibold text-center min-w-[120px]">
                      <button
                        type="button"
                        onClick={() => {
                          setSelectedRoleId(role.id);
                          setViewMode('editor');
                        }}
                        className="text-left hover:text-[#0F766E] transition-colors"
                      >
                        <span className="block text-xs font-bold text-[#0F172A]">{role.name}</span>
                        <span className="block text-[11px] font-normal text-[#64748B] tabular-nums">
                          {role.code} · {role.userCount} NV
                        </span>
                      </button>
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E2E8F0]">
                {permissionMatrix.map((group) => (
                  <React.Fragment key={group.key}>
                    <tr className="bg-[#F1F5F9]">
                      <td
                        colSpan={roles.length + 1}
                        className="px-4 py-2 text-xs font-semibold uppercase tracking-wider text-[#334155]"
                      >
                        {group.label}
                      </td>
                    </tr>
                    {group.actions.map((action) => (
                      <tr key={action.code} className="hover:bg-[#F8FAFC]">
                        <td className="px-4 py-2.5 sticky left-0 bg-white border-r border-[#E2E8F0]">
                          <span className="font-medium text-[#0F172A]">{action.label}</span>
                          <span className="ml-2 text-xs text-[#64748B] font-mono">{action.code}</span>
                        </td>
                        {roles.map((role) => {
                          const granted = (role.permissionCodes ?? []).includes(action.code);
                          return (
                            <td key={role.id} className="px-3 py-2.5 text-center">
                              {granted ? (
                                <span
                                  className="inline-flex items-center justify-center w-6 h-6 rounded bg-[#F0FDF4] text-[#15803D] border border-[#BBF7D0]"
                                  aria-label="Có quyền"
                                >
                                  <Check size={14} strokeWidth={2.5} />
                                </span>
                              ) : (
                                <span className="text-[#CBD5E1]" aria-label="Không có quyền">—</span>
                              )}
                            </td>
                          );
                        })}
                      </tr>
                    ))}
                  </React.Fragment>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      ) : (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
          <div className="lg:col-span-4 space-y-4">
            <Card title="Danh sách Vai trò (6 Phòng ban)" bodyClassName="p-4 space-y-4">
              <InputField
                label="Tìm Vai trò"
                placeholder="Nhập mã hoặc tên Vai trò"
                value={query}
                onChange={(e) => setQuery(e.target.value)}
              />
              <div className="space-y-4 max-h-[600px] overflow-y-auto pr-1">
                {departmentGroups.map((dept) => (
                  <div key={dept.code} className="space-y-1.5">
                    <p className="text-xs font-semibold uppercase tracking-wider text-[#64748B] px-1">
                      {dept.name}
                    </p>
                    {dept.roles.length === 0 ? (
                      <p className="text-xs text-[#94A3B8] px-2 py-1">Không có vai trò khớp bộ lọc.</p>
                    ) : (
                      dept.roles.map((role) => {
                        const active = role.id === selectedRoleId;
                        return (
                          <button
                            key={role.id}
                            type="button"
                            onClick={() => {
                              setSelectedRoleId(role.id);
                              setNotice('');
                              setError('');
                            }}
                            className={`w-full text-left px-3 py-2.5 rounded border transition-colors ${
                              active
                                ? 'border-[#0F766E] bg-[#F0FDFA]'
                                : 'border-[#E2E8F0] bg-white hover:bg-[#F8FAFC]'
                            }`}
                          >
                            <div className="flex items-center justify-between gap-2">
                              <span className={`text-sm font-semibold ${active ? 'text-[#0F766E]' : 'text-[#0F172A]'}`}>
                                {role.name}
                              </span>
                              <span className="inline-flex items-center gap-1 text-xs text-[#475569] tabular-nums shrink-0">
                                <Users size={12} />
                                {role.userCount}
                              </span>
                            </div>
                            <div className="mt-1 flex items-center justify-between gap-2 text-xs text-[#64748B]">
                              <span className="font-mono">{role.code}</span>
                              <span className="tabular-nums">{role.permissionCodes.length} quyền</span>
                            </div>
                          </button>
                        );
                      })
                    )}
                  </div>
                ))}
              </div>
            </Card>
          </div>

          <div className="lg:col-span-8 space-y-6">
            {!selectedRole ? (
              <Card>
                <p className="py-10 text-center text-sm text-[#475569]">Chọn một Vai trò bên trái để xem hoặc cấu hình Quyền.</p>
              </Card>
            ) : (
              <>
                <Card
                  title={selectedRole.name}
                  subtitle={`Mã Vai trò: ${selectedRole.code} · Đang gán cho ${selectedRole.userCount} Người dùng`}
                  action={
                    <Badge
                      status="info"
                      text={`${draft.permissionCodes.length}/${availablePermissions.length} quyền`}
                    />
                  }
                >
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    <InputField
                      label="Mã Vai trò"
                      value={selectedRole.code}
                      readOnly
                      disabled
                    />
                    <InputField
                      label="Tên Vai trò"
                      required
                      value={draft.name}
                      error={fieldErrors.name}
                      disabled={!canManage || saving}
                      onChange={(e) => setDraft((prev) => ({ ...prev, name: e.target.value }))}
                    />
                    <div className="md:col-span-2">
                      <TextareaField
                        label="Mô tả"
                        rows={2}
                        value={draft.description}
                        disabled={!canManage || saving}
                        onChange={(e) => setDraft((prev) => ({ ...prev, description: e.target.value }))}
                      />
                    </div>
                  </div>
                </Card>

                <Card
                  title="Ma trận Phân hệ × Thao tác"
                  subtitle="Chọn các chức năng Vai trò này được phép sử dụng. Quyền mới có hiệu lực từ lần đăng nhập hoặc làm mới phiên tiếp theo."
                  bodyClassName="p-0"
                >
                  {fieldErrors.permissionCodes && (
                    <div className="px-5 pt-4">
                      <p role="alert" className="text-xs font-medium text-[#BE123C]">{fieldErrors.permissionCodes}</p>
                    </div>
                  )}
                  <div className="divide-y divide-[#E2E8F0]">
                    {permissionMatrix.map((group) => {
                      const groupSelectedCount = group.actions.filter((a) => draft.permissionCodes.includes(a.code)).length;
                      const allSelected = groupSelectedCount === group.actions.length;
                      return (
                        <div key={group.key} className="p-4 md:px-5 flex flex-col md:flex-row md:items-start gap-3">
                          <div className="md:w-52 shrink-0 flex items-center justify-between md:block">
                            <div className="flex items-center gap-2">
                              <Shield size={15} className="text-[#0F766E] shrink-0" />
                              <span className="text-sm font-semibold text-[#0F172A]">{group.label}</span>
                            </div>
                            <div className="mt-1 flex items-center gap-2">
                              <span className="text-xs text-[#64748B] tabular-nums">
                                {groupSelectedCount}/{group.actions.length}
                              </span>
                              {canManage && (
                                <button
                                  type="button"
                                  disabled={saving}
                                  onClick={() => setDraft((prev) => ({
                                    ...prev,
                                    permissionCodes: toggleModuleCodes(prev.permissionCodes, group.actions),
                                  }))}
                                  className="text-xs font-medium text-[#0284C7] hover:underline disabled:opacity-50"
                                >
                                  {allSelected ? 'Bỏ chọn hết' : 'Chọn hết'}
                                </button>
                              )}
                            </div>
                          </div>
                          <div className="flex-1 flex flex-wrap gap-2.5">
                            {group.actions.map((action) => {
                              const checked = draft.permissionCodes.includes(action.code);
                              return (
                                <label
                                  key={action.code}
                                  className={`inline-flex items-center gap-2 px-3 py-1.5 rounded border text-sm transition-colors ${
                                    checked
                                      ? 'border-[#0F766E] bg-[#F0FDFA] text-[#0F172A]'
                                      : 'border-[#CBD5E1] bg-white text-[#475569]'
                                  } ${canManage ? 'cursor-pointer hover:border-[#0F766E]' : 'opacity-80 cursor-not-allowed'}`}
                                >
                                  <input
                                    type="checkbox"
                                    checked={checked}
                                    disabled={!canManage || saving}
                                    onChange={() => setDraft((prev) => ({
                                      ...prev,
                                      permissionCodes: toggleCode(prev.permissionCodes, action.code),
                                    }))}
                                    className="w-4 h-4 rounded-[3px] accent-[#0F766E]"
                                  />
                                  <span>{action.label}</span>
                                </label>
                              );
                            })}
                          </div>
                        </div>
                      );
                    })}
                  </div>
                  {canManage && (
                    <div className="px-5 py-4 bg-[#F8FAFC] border-t border-[#E2E8F0] flex flex-wrap items-center justify-between gap-3">
                      <p className="text-xs text-[#475569]">
                        Mọi thay đổi Vai trò được ghi vào Nhật ký thao tác kèm danh sách Quyền trước và sau.
                      </p>
                      <div className="flex gap-2.5">
                        <Button
                          variant="secondary"
                          disabled={saving || !isDirty}
                          onClick={() => {
                            setDraft({
                              name: selectedRole.name ?? '',
                              description: selectedRole.description ?? '',
                              permissionCodes: [...(selectedRole.permissionCodes ?? [])],
                            });
                            setFieldErrors({});
                          }}
                        >
                          Khôi phục
                        </Button>
                        <Button
                          icon={Save}
                          disabled={saving || !isDirty}
                          onClick={() => saveRole(null)}
                        >
                          {saving ? 'Đang lưu…' : 'Lưu thay đổi'}
                        </Button>
                      </div>
                    </div>
                  )}
                </Card>
              </>
            )}
          </div>
        </div>
      )}

      {/* Modal tạo Vai trò mới */}
      <Modal
        isOpen={createOpen}
        onClose={() => { if (!saving) setCreateOpen(false); }}
        title="Thêm Vai trò mới"
        size="lg"
        footer={
          <>
            <Button variant="secondary" disabled={saving} onClick={() => setCreateOpen(false)}>
              Hủy
            </Button>
            <Button type="submit" form="create-role-form" disabled={saving}>
              {saving ? 'Đang tạo…' : 'Tạo Vai trò'}
            </Button>
          </>
        }
      >
        <form id="create-role-form" onSubmit={submitCreate} className="space-y-4">
          {createErrorBanner && <AlertBanner type="error" title="Không thể tạo Vai trò" message={createErrorBanner} />}
          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            <InputField
              label="Mã Vai trò"
              required
              placeholder="VD: KIEM_SOAT_VIEN"
              value={createForm.code}
              error={createErrors.code}
              disabled={saving}
              onChange={(e) => setCreateForm((prev) => ({ ...prev, code: e.target.value.toUpperCase() }))}
            />
            <InputField
              label="Tên Vai trò"
              required
              placeholder="VD: Kiểm soát viên nội bộ"
              value={createForm.name}
              error={createErrors.name}
              disabled={saving}
              onChange={(e) => setCreateForm((prev) => ({ ...prev, name: e.target.value }))}
            />
          </div>
          <TextareaField
            label="Mô tả"
            rows={2}
            value={createForm.description}
            disabled={saving}
            onChange={(e) => setCreateForm((prev) => ({ ...prev, description: e.target.value }))}
          />
          <div className="space-y-2">
            <p className="text-sm font-medium text-[#334155]">
              Chọn Quyền cho Vai trò * ({createForm.permissionCodes.length} đã chọn)
            </p>
            {createErrors.permissionCodes && (
              <p role="alert" className="text-xs text-[#BE123C]">{createErrors.permissionCodes}</p>
            )}
            <div className="max-h-64 overflow-y-auto border border-[#E2E8F0] rounded divide-y divide-[#E2E8F0]">
              {permissionMatrix.map((group) => (
                <div key={group.key} className="p-3 space-y-2">
                  <div className="flex items-center justify-between">
                    <span className="text-xs font-semibold uppercase text-[#475569]">{group.label}</span>
                    <button
                      type="button"
                      onClick={() => setCreateForm((prev) => ({
                        ...prev,
                        permissionCodes: toggleModuleCodes(prev.permissionCodes, group.actions),
                      }))}
                      className="text-xs text-[#0284C7] hover:underline"
                    >
                      Chọn / Bỏ nhóm
                    </button>
                  </div>
                  <div className="flex flex-wrap gap-2">
                    {group.actions.map((action) => {
                      const checked = createForm.permissionCodes.includes(action.code);
                      return (
                        <label key={action.code} className="inline-flex items-center gap-1.5 text-xs text-[#0F172A] cursor-pointer">
                          <input
                            type="checkbox"
                            checked={checked}
                            disabled={saving}
                            onChange={() => setCreateForm((prev) => ({
                              ...prev,
                              permissionCodes: toggleCode(prev.permissionCodes, action.code),
                            }))}
                            className="w-3.5 h-3.5 rounded-[3px] accent-[#0F766E]"
                          />
                          <span>{action.label}</span>
                        </label>
                      );
                    })}
                  </div>
                </div>
              ))}
            </div>
          </div>
        </form>
      </Modal>

      {/* Modal cảnh báo Hồ sơ chờ duyệt bị ảnh hưởng (UC-09 A3.1) */}
      <Modal
        isOpen={!!impactModal}
        onClose={() => { if (!saving) setImpactModal(null); }}
        title={impactModal?.title || 'Cảnh báo Hồ sơ chờ duyệt bị ảnh hưởng'}
        footer={
          <>
            <Button variant="secondary" disabled={saving} onClick={() => setImpactModal(null)}>
              Đóng
            </Button>
            {!impactModal?.blocked && (
              <Button
                disabled={saving}
                onClick={() => saveRole(impactModal.affectedDocuments.map((doc) => doc.approvalInstanceId))}
              >
                {saving ? 'Đang lưu…' : 'Xác nhận lưu thay đổi'}
              </Button>
            )}
          </>
        }
      >
        <div className="space-y-3 text-sm text-[#334155]">
          <p>
            {impactModal?.blocked
              ? 'Không thể gỡ Quyền phê duyệt vì có Hồ sơ đang chờ duyệt sẽ không còn Người duyệt hợp lệ nào khác. Vui lòng xử lý hoặc bàn giao các Hồ sơ sau trước:'
              : 'Gỡ Quyền phê duyệt sẽ ảnh hưởng đến các Hồ sơ đang chờ duyệt dưới đây (vẫn còn Người duyệt hợp lệ khác):'}
          </p>
          <ul className="divide-y divide-[#E2E8F0] border border-[#E2E8F0] rounded">
            {(impactModal?.affectedDocuments ?? []).map((doc) => (
              <li key={doc.approvalInstanceId} className="px-3 py-2 flex items-center justify-between gap-2">
                <div>
                  <p className="font-medium text-[#0F172A]">
                    {DOCUMENT_TYPE_LABELS[doc.documentType] ?? doc.documentType} · Bước: {doc.stepName}
                  </p>
                  <p className="text-xs text-[#64748B] font-mono">{doc.documentId}</p>
                </div>
                <Badge
                  status={doc.hasOtherApprover ? 'warning' : 'rejected'}
                  text={doc.hasOtherApprover ? 'Còn người duyệt khác' : 'Người duyệt cuối'}
                />
              </li>
            ))}
          </ul>
        </div>
      </Modal>
    </div>
  );
}
