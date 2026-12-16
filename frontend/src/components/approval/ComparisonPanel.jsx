import React from 'react';
import Card from '../ui/Card';

// So sánh song song hồ sơ gốc và Hồ sơ đang duyệt (UC-27 bước 2); dòng thay đổi được tô nền.
export default function ComparisonPanel({ comparison }) {
  return (
    <Card title="So sánh với hồ sơ gốc" subtitle="Dòng tô màu là nội dung thay đổi.">
      <div className="hidden lg:grid grid-cols-[160px_1fr_1fr] gap-3 pb-2 border-b border-[#E2E8F0] text-xs font-semibold text-[#475569]">
        <span />
        <span>{comparison.originalTitle}</span>
        <span>{comparison.proposedTitle}</span>
      </div>
      <dl className="divide-y divide-[#E2E8F0] text-xs">
        {comparison.rows.map((row) => (
          <div
            key={row.label}
            className={`grid grid-cols-1 lg:grid-cols-[160px_1fr_1fr] gap-1 lg:gap-3 py-2.5 px-2 -mx-2 rounded ${row.isChanged ? 'bg-[#FEF3C7]' : ''}`}
          >
            <dt className="font-semibold text-[#475569]">
              {row.label}
              {row.isChanged && <span className="ml-2 text-[10px] font-semibold text-[#B45309]">Thay đổi</span>}
            </dt>
            <dd className="text-[#0F172A] whitespace-pre-wrap break-words">
              <span className="lg:hidden text-[#64748B]">{comparison.originalTitle}: </span>
              {row.originalValue}
            </dd>
            <dd className="text-[#0F172A] whitespace-pre-wrap break-words">
              <span className="lg:hidden text-[#64748B]">{comparison.proposedTitle}: </span>
              {row.proposedValue}
            </dd>
          </div>
        ))}
      </dl>
      {comparison.relatedItems.length > 0 && (
        <div className="mt-4 text-xs">
          <p className="font-semibold text-[#475569] mb-1">Phụ lục đã hiệu lực</p>
          <ul className="space-y-1">
            {comparison.relatedItems.map((item) => (
              <li key={item.label} className="text-[#0F172A]">
                <span className="font-medium">{item.label}</span> · {item.value}
              </li>
            ))}
          </ul>
        </div>
      )}
    </Card>
  );
}
