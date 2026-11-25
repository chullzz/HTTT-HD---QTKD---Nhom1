import React from 'react';
import { Check } from 'lucide-react';

export default function PermissionModuleChecklist({
  permissionMatrix,
  selectedCodes,
  onToggleCode,
  onToggleGroup,
  readOnly = false,
  disabled = false,
  compact = false,
}) {
  const isLocked = readOnly || disabled;

  return (
    <div className={compact ? 'space-y-3' : 'space-y-4'}>
      {permissionMatrix.map((group) => {
        const groupCodes = group.actions.map((action) => action.code);
        const checkedCount = groupCodes.filter((code) => selectedCodes.includes(code)).length;
        const allChecked = checkedCount === groupCodes.length;

        return (
          <div key={group.key} className="border border-[#E2E8F0] rounded-lg overflow-hidden">
            <div className="flex items-center justify-between px-4 py-2.5 bg-[#F8FAFC] border-b border-[#E2E8F0]">
              <div className="flex items-center gap-2">
                <span className="text-sm font-semibold text-[#0F172A]">{group.label}</span>
                <span className="text-xs text-[#64748B] tabular-nums">
                  {checkedCount}/{groupCodes.length}
                </span>
              </div>
              {!readOnly && (
                <button
                  type="button"
                  disabled={disabled}
                  onClick={() => onToggleGroup(groupCodes)}
                  className="text-xs font-medium text-[#0284C7] hover:underline disabled:opacity-50"
                >
                  {allChecked ? 'Bỏ chọn nhóm' : 'Chọn cả nhóm'}
                </button>
              )}
            </div>

            <div className="p-3 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2">
              {group.actions.map((action) => {
                const checked = selectedCodes.includes(action.code);
                return (
                  <label
                    key={action.code}
                    className={`flex items-start gap-2.5 p-2 rounded border transition-colors ${
                      checked
                        ? 'bg-[#F0FDFA] border-[#99F6E4]'
                        : 'bg-white border-transparent hover:bg-[#F8FAFC]'
                    } ${isLocked ? 'cursor-default' : 'cursor-pointer'}`}
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      disabled={isLocked}
                      onChange={() => onToggleCode(action.code)}
                      className="mt-0.5 w-4 h-4 rounded border-[#CBD5E1] text-[#0F766E] focus:ring-[#0284C7] shrink-0"
                    />
                    <span className="min-w-0">
                      <span className="block text-sm text-[#0F172A] leading-tight">{action.label}</span>
                      {!compact && (
                        <span className="block text-xs text-[#64748B] font-mono mt-0.5 truncate">
                          {action.code}
                        </span>
                      )}
                    </span>
                  </label>
                );
              })}
            </div>
          </div>
        );
      })}
    </div>
  );
}

export function MatrixCheckMark({ granted }) {
  return granted ? (
    <span
      className="inline-flex items-center justify-center w-6 h-6 rounded bg-[#DCFCE7] text-[#15803D]"
      title="Có quyền"
    >
      <Check size={14} strokeWidth={2.5} />
    </span>
  ) : (
    <span className="text-[#64748B]" title="Không có quyền">—</span>
  );
}
