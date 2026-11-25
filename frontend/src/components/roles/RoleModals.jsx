import React from 'react';
import { AlertTriangle, Plus } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import InputField from '../ui/InputField';
import Modal from '../ui/Modal';
import PermissionModuleChecklist from './PermissionModuleChecklist';
import { hasBlockingApprovalImpact } from '../../services/roleFormHelpers';

export function CreateRoleModal({
  isOpen,
  onClose,
  form,
  onChangeForm,
  errors,
  errorMessage,
  saving,
  permissionMatrix,
  onToggleCode,
  onToggleGroup,
  onSubmit,
}) {
  return (
    <Modal
      isOpen={isOpen}
      onClose={onClose}
      title="Tạo Vai trò mới"
      maxWidth="max-w-2xl"
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={saving}>
            Hủy
          </Button>
          <Button type="submit" form="create-role-form" icon={Plus} disabled={saving}>
            {saving ? 'Đang tạo…' : 'Tạo vai trò'}
          </Button>
        </>
      }
    >
      <form id="create-role-form" onSubmit={onSubmit} className="space-y-4">
        {errorMessage && (
          <AlertBanner type="error" title="Không thể tạo vai trò" message={errorMessage} />
        )}
        <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
          <InputField
            label="Mã vai trò"
            required
            placeholder="Ví dụ: KIEM_SOAT_NOI_BO"
            value={form.code}
            onChange={(e) => onChangeForm('code', e.target.value.toUpperCase())}
            disabled={saving}
            error={errors.code}
            helperText="Chỉ gồm chữ in hoa, số và dấu gạch dưới."
          />
          <InputField
            label="Tên vai trò"
            required
            placeholder="Ví dụ: Kiểm soát nội bộ"
            value={form.name}
            onChange={(e) => onChangeForm('name', e.target.value)}
            disabled={saving}
            error={errors.name}
          />
        </div>
        <InputField
          label="Mô tả"
          placeholder="Phạm vi trách nhiệm của vai trò mới"
          value={form.description}
          onChange={(e) => onChangeForm('description', e.target.value)}
          disabled={saving}
          error={errors.description}
        />

        <div className="space-y-2">
          <div className="flex items-center justify-between">
            <span className="text-sm font-medium text-[#0F172A]">
              Chọn quyền cho vai trò <span className="text-[#BE123C]">*</span>
            </span>
            <span className="text-xs text-[#64748B] tabular-nums">
              Đã chọn {form.permissionCodes.length} quyền
            </span>
          </div>
          {errors.permissionCodes && (
            <p role="alert" className="text-xs text-[#BE123C]">{errors.permissionCodes}</p>
          )}
          <div className="max-h-72 overflow-y-auto pr-1">
            <PermissionModuleChecklist
              permissionMatrix={permissionMatrix}
              selectedCodes={form.permissionCodes}
              onToggleCode={onToggleCode}
              onToggleGroup={onToggleGroup}
              disabled={saving}
              compact
            />
          </div>
        </div>
      </form>
    </Modal>
  );
}

export function ApprovalImpactModal({
  impactConflict,
  onClose,
  onConfirm,
  saving,
}) {
  const affectedDocuments = impactConflict?.affectedDocuments ?? [];
  const hasBlockingDocuments = hasBlockingApprovalImpact(affectedDocuments);

  return (
    <Modal
      isOpen={Boolean(impactConflict)}
      onClose={onClose}
      title="Ảnh hưởng đến Hồ sơ đang chờ duyệt"
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={saving}>
            Đóng
          </Button>
          {!hasBlockingDocuments && (
            <Button
              variant="destructive"
              onClick={onConfirm}
              disabled={saving}
            >
              {saving ? 'Đang lưu…' : 'Xác nhận tiếp tục gỡ quyền'}
            </Button>
          )}
        </>
      }
    >
      <div className="space-y-4">
        <AlertBanner
          type={hasBlockingDocuments ? 'error' : 'warning'}
          title={hasBlockingDocuments ? 'Không thể gỡ quyền duyệt' : 'Cần xác nhận trước khi gỡ quyền'}
          message={impactConflict?.message}
        />
        <div className="border border-[#E2E8F0] rounded-lg overflow-hidden">
          <table className="w-full text-xs text-left">
            <thead className="bg-[#F8FAFC] text-[#475569] border-b border-[#E2E8F0]">
              <tr>
                <th className="px-3 py-2">Loại hồ sơ</th>
                <th className="px-3 py-2">Bước duyệt</th>
                <th className="px-3 py-2">Người duyệt thay thế</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E2E8F0]">
              {affectedDocuments.map((doc) => (
                <tr key={doc.approvalInstanceId}>
                  <td className="px-3 py-2 font-medium text-[#0F172A]">{doc.documentType}</td>
                  <td className="px-3 py-2 text-[#475569]">{doc.stepName}</td>
                  <td className="px-3 py-2">
                    {doc.hasOtherApprover ? (
                      <span className="text-[#15803D] font-medium">Có người duyệt khác</span>
                    ) : (
                      <span className="inline-flex items-center gap-1 text-[#BE123C] font-medium">
                        <AlertTriangle size={12} /> Không có người thay thế
                      </span>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </Modal>
  );
}
