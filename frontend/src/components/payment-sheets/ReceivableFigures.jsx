import React from 'react';
import Badge from '../ui/Badge';
import { formatCurrencyAmount } from '../../services/customerPortalBilling';
import { RECEIVABLE_STATUS_BADGES, RECEIVABLE_STATUS_LABELS } from '../../services/receivables';

export function ReceivableStatusBadge({ status }) {
  return <Badge variant={RECEIVABLE_STATUS_BADGES[status] ?? 'draft'} text={RECEIVABLE_STATUS_LABELS[status] ?? 'Không xác định'} />;
}

/** Dải số tóm lược (DESIGN.md, Condensed Metric Strip). figures: [{ label, amount, danger }], tối đa 4 số. */
export function ReceivableMetricStrip({ label, figures }) {
  return (
    <div
      role="group"
      aria-label={label}
      className="grid grid-cols-1 divide-y divide-[#E2E8F0] rounded-lg border border-[#E2E8F0] bg-white sm:auto-cols-fr sm:grid-flow-col sm:grid-cols-none sm:divide-x sm:divide-y-0"
    >
      {figures.map((figure) => (
        <div key={figure.label} className="p-4">
          <p className="text-xs font-semibold text-[#475569]">{figure.label}</p>
          <p className={`mt-1 text-xl font-heading font-semibold tabular-nums ${figure.danger ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
            {formatCurrencyAmount(figure.amount)} <span className="text-xs font-medium text-[#64748B]">VND</span>
          </p>
        </div>
      ))}
    </div>
  );
}
