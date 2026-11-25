import React from 'react';
import Card from '../ui/Card';
import { MatrixCheckMark } from './PermissionModuleChecklist';

export default function RoleMatrixTable({
  departmentGroups,
  orderedRoles,
  permissionMatrix,
  onSelectRole,
}) {
  return (
    <Card
      title="Ma trận Vai trò × Quyền theo 6 Phòng ban"
      description="Nhấn vào tiêu đề Vai trò để mở chi tiết và cấu hình quyền tương ứng."
      bodyClassName="p-0"
    >
      <div className="overflow-x-auto">
        <table className="w-full text-sm border-collapse min-w-[960px]">
          <thead>
            <tr className="bg-[#F1F5F9] border-b border-[#CBD5E1] text-xs font-semibold text-[#475569]">
              <th
                rowSpan={2}
                className="sticky left-0 z-20 bg-[#F1F5F9] px-4 py-3 text-left border-r border-[#CBD5E1] min-w-[240px]"
              >
                Phân hệ / Chức năng
              </th>
              {departmentGroups.map((dept) => (
                <th
                  key={dept.code}
                  colSpan={Math.max(dept.roles.length, 1)}
                  className="px-3 py-2 text-center border-r border-[#CBD5E1] bg-[#E2E8F0]/60 text-[#0F172A]"
                >
                  {dept.name}
                </th>
              ))}
            </tr>
            <tr className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-xs text-[#475569]">
              {departmentGroups.map((dept) => (
                dept.roles.length > 0 ? dept.roles.map((role) => (
                  <th
                    key={role.id}
                    className="px-3 py-2.5 text-center border-r border-[#E2E8F0] min-w-[128px] align-bottom"
                  >
                    <button
                      type="button"
                      onClick={() => onSelectRole(role.id)}
                      className="text-left block w-full group"
                    >
                      <span className="block font-semibold text-[#0F172A] group-hover:text-[#0284C7] leading-tight">
                        {role.name}
                      </span>
                      <span className="block text-xs text-[#64748B] font-mono mt-0.5 tabular-nums">
                        {role.code} · {role.userCount} NV
                      </span>
                    </button>
                  </th>
                )) : (
                  <th key={`${dept.code}-empty`} className="px-3 py-2 text-center text-[#64748B] border-r border-[#E2E8F0]">
                    —
                  </th>
                )
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-[#E2E8F0]">
            {permissionMatrix.map((group) => (
              <React.Fragment key={group.key}>
                <tr className="bg-[#F8FAFC]">
                  <td
                    colSpan={1 + orderedRoles.length}
                    className="sticky left-0 z-10 bg-[#F8FAFC] px-4 py-2 font-semibold text-xs uppercase tracking-wider text-[#0F766E]"
                  >
                    {group.label}
                  </td>
                </tr>
                {group.actions.map((action) => (
                  <tr key={action.code} className="hover:bg-[#F8FAFC]/80">
                    <td className="sticky left-0 z-10 bg-white px-4 py-2.5 border-r border-[#E2E8F0]">
                      <div className="font-medium text-[#0F172A]">{action.label}</div>
                      <div className="text-xs text-[#64748B] font-mono">{action.code}</div>
                    </td>
                    {orderedRoles.map((role) => (
                      <td
                        key={`${role.id}-${action.code}`}
                        className="px-3 py-2.5 text-center border-r border-[#F1F5F9]"
                      >
                        <MatrixCheckMark granted={role.permissionCodes.includes(action.code)} />
                      </td>
                    ))}
                  </tr>
                ))}
              </React.Fragment>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
