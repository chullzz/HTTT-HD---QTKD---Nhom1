import React from 'react';
import { ArrowLeft, RefreshCw } from 'lucide-react';
import Badge from '../ui/Badge';
import Button from '../ui/Button';
import {
  DOCUMENT_APPROVAL_STATUS_BADGES,
  DOCUMENT_APPROVAL_STATUS_LABELS,
  DOCUMENT_TYPE_LABELS,
  ESIGN_SESSION_STATUS_BADGES,
  ESIGN_SESSION_STATUS_LABELS,
} from '../../data/signingStatus';
import { formatSigningDateTime } from '../../services/signingHelpers';

/**
 * Thanh tiêu đề hồ sơ + dải trạng thái kép tách biệt rõ:
 * - Trạng thái hồ sơ (phê duyệt / hiệu lực nội bộ)
 * - Trạng thái Phiên ký (độc lập với kết quả duyệt nội bộ)
 */
export default function SigningStatusHeader({
  session,
  onBack = null,
  onRefresh = null,
  refreshing = false,
}) {
  if (!session) return null;

  const docTypeLabel = session.documentTypeName || DOCUMENT_TYPE_LABELS[session.documentType] || 'Hồ sơ';
  const docStatusLabel = DOCUMENT_APPROVAL_STATUS_LABELS[session.documentStatus] ?? session.documentStatus;
  const docStatusBadge = DOCUMENT_APPROVAL_STATUS_BADGES[session.documentStatus] ?? 'draft';

  const sessionStatusLabel = ESIGN_SESSION_STATUS_LABELS[session.status] ?? session.status;
  const sessionStatusBadge = ESIGN_SESSION_STATUS_BADGES[session.status] ?? 'draft';

  return (
    <div className="space-y-4">
      {/* Dòng tiêu đề chính & thao tác điều hướng */}
      <div className="flex flex-col sm:flex-row sm:items-start sm:justify-between gap-4">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2 text-xs text-[#475569]">
            <span className="font-semibold text-[#0284C7]">{docTypeLabel}</span>
            {session.documentCode && (
              <>
                <span aria-hidden="true">·</span>
                <span className="font-semibold text-[#0F172A] tabular-nums">{session.documentCode}</span>
              </>
            )}
            <span aria-hidden="true">·</span>
            <span className="tabular-nums">Phiên bản v{session.documentVersion}</span>
          </div>
          <h1 className="text-xl sm:text-2xl font-bold font-heading text-[#0F172A] mt-1 leading-tight break-words">
            {session.documentName || 'Hồ sơ ký điện tử'}
          </h1>
          {session.customerName && (
            <p className="text-xs text-[#475569] mt-1">
              Khách hàng: <span className="font-medium text-[#1E293B]">{session.customerName}</span>
            </p>
          )}
        </div>

        <div className="flex items-center gap-2 shrink-0">
          {onBack && (
            <Button variant="secondary" size="sm" icon={ArrowLeft} onClick={onBack}>
              Quay lại
            </Button>
          )}
          {onRefresh && (
            <Button
              variant="secondary"
              size="sm"
              icon={RefreshCw}
              onClick={onRefresh}
              disabled={refreshing}
            >
              {refreshing ? 'Đang làm mới…' : 'Làm mới'}
            </Button>
          )}
        </div>
      </div>

      {/* Condensed Metric Strip tách biệt trạng thái Hồ sơ nội bộ và trạng thái Phiên ký */}
      <div className="bg-white border border-[#E2E8F0] rounded-md px-4 py-3 grid grid-cols-1 md:grid-cols-3 divide-y md:divide-y-0 md:divide-x divide-[#E2E8F0]">
        <div className="pb-3 md:pb-0 md:pr-4">
          <p className="text-xs font-medium text-[#475569]">Trạng thái hồ sơ (phê duyệt nội bộ)</p>
          <div className="mt-1.5 flex items-center gap-2">
            <Badge status={docStatusBadge} text={docStatusLabel} />
            <span className="text-xs text-[#64748B]">Tách biệt với kết quả ký</span>
          </div>
        </div>

        <div className="py-3 md:py-0 md:px-4">
          <p className="text-xs font-medium text-[#475569]">Trạng thái Phiên ký</p>
          <div className="mt-1.5 flex flex-wrap items-center gap-2">
            <Badge status={sessionStatusBadge} text={sessionStatusLabel} />
            {session.code && (
              <span className="text-xs font-semibold text-[#0F172A] tabular-nums">{session.code}</span>
            )}
          </div>
        </div>

        <div className="pt-3 md:pt-0 md:pl-4">
          <p className="text-xs font-medium text-[#475569]">
            {session.completedAtUtc ? 'Thời điểm hoàn tất ký' : 'Thời hạn Phiên ký'}
          </p>
          <p className="mt-1.5 text-sm font-semibold text-[#0F172A] tabular-nums">
            {session.completedAtUtc
              ? formatSigningDateTime(session.completedAtUtc)
              : session.expiresAtUtc
                ? formatSigningDateTime(session.expiresAtUtc)
                : 'Không giới hạn'}
          </p>
        </div>
      </div>
    </div>
  );
}
