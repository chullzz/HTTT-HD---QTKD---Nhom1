import React from 'react';
import { CheckCircle2, Circle, Clock, ShieldCheck, XCircle } from 'lucide-react';
import Badge from '../ui/Badge';
import Card from '../ui/Card';
import {
  SIGN_ROUND_STATUSES,
  SIGN_ROUND_STATUS_BADGES,
  SIGN_ROUND_STATUS_LABELS,
} from '../../data/signingStatus';
import { formatSigningDateTime } from '../../services/signingHelpers';

function RoundStatusIcon({ status }) {
  if (status === SIGN_ROUND_STATUSES.Signed) {
    return <CheckCircle2 size={18} className="text-[#16A34A] shrink-0 mt-0.5" />;
  }
  if (status === SIGN_ROUND_STATUSES.Waiting) {
    return <Clock size={18} className="text-[#D97706] shrink-0 mt-0.5" />;
  }
  if (
    status === SIGN_ROUND_STATUSES.Declined
    || status === SIGN_ROUND_STATUSES.Failed
    || status === SIGN_ROUND_STATUSES.Cancelled
  ) {
    return <XCircle size={18} className="text-[#E11D48] shrink-0 mt-0.5" />;
  }
  return <Circle size={18} className="text-[#CBD5E1] shrink-0 mt-0.5" />;
}

function isCurrentActorRound(round, { actorMode, currentUserId, currentSignerEmail }) {
  if (round.status !== SIGN_ROUND_STATUSES.Waiting) return false;
  if (actorMode === 'director' && round.party === 'Director') {
    return !round.signerUserId || !currentUserId || round.signerUserId === currentUserId;
  }
  if (actorMode === 'customer' && round.party === 'Customer') {
    return !round.signerEmail
      || !currentSignerEmail
      || round.signerEmail.trim().toLowerCase() === currentSignerEmail.trim().toLowerCase();
  }
  return false;
}

/**
 * Hiển thị danh sách Lượt ký theo thứ tự (ví dụ: Lượt 1 Ban Giám đốc -> Lượt 2 Khách hàng).
 */
export default function SigningRoundTimeline({
  rounds = [],
  currentRoundOrderNo = null,
  actorMode = 'viewer',
  currentUserId = null,
  currentSignerEmail = null,
}) {
  const signedCount = rounds.filter((r) => r.status === SIGN_ROUND_STATUSES.Signed).length;

  return (
    <Card
      title="Tiến độ Lượt ký"
      subtitle={`${signedCount}/${rounds.length} lượt đã hoàn tất`}
      headerClassName="px-5 py-3.5"
      bodyClassName="p-5"
    >
      {rounds.length === 0 ? (
        <p className="text-xs text-[#475569]">Chưa có cấu hình Lượt ký cho Phiên ký này.</p>
      ) : (
        <ol className="space-y-3">
          {rounds.map((round) => {
            const isActive = round.status === SIGN_ROUND_STATUSES.Waiting
              || (currentRoundOrderNo != null && round.orderNo === currentRoundOrderNo && round.status === SIGN_ROUND_STATUSES.Waiting);
            const isMine = isCurrentActorRound(round, { actorMode, currentUserId, currentSignerEmail });
            const statusLabel = SIGN_ROUND_STATUS_LABELS[round.status] ?? round.status;
            const statusBadge = SIGN_ROUND_STATUS_BADGES[round.status] ?? 'draft';

            return (
              <li
                key={round.id ?? round.orderNo}
                className={`rounded-md border p-3 transition-colors ${
                  isActive
                    ? 'bg-[#F0FDFA] border-[#99F6E4]'
                    : 'bg-white border-[#E2E8F0]'
                }`}
              >
                <div className="flex items-start gap-2.5">
                  <RoundStatusIcon status={round.status} />
                  <div className="min-w-0 flex-1 space-y-1">
                    <div className="flex flex-wrap items-center justify-between gap-1.5">
                      <p className="text-xs font-semibold text-[#0F172A]">
                        Lượt {round.orderNo}: {round.partyLabel}
                      </p>
                      <div className="flex items-center gap-1.5">
                        {isMine && (
                          <span className="inline-flex items-center px-1.5 py-0.5 rounded bg-[#0F766E] text-white text-xs font-semibold leading-none">
                            Lượt của bạn
                          </span>
                        )}
                        <Badge status={statusBadge} text={statusLabel} />
                      </div>
                    </div>

                    <p className="text-xs font-medium text-[#1E293B]">
                      {round.signerName}
                      {round.signerTitle ? ` · ${round.signerTitle}` : ''}
                    </p>
                    {round.signerEmail && (
                      <p className="text-xs text-[#475569] truncate">{round.signerEmail}</p>
                    )}

                    {round.status === SIGN_ROUND_STATUSES.Signed && (
                      <div className="pt-1 flex items-center gap-1.5 text-xs text-[#15803D] tabular-nums">
                        <ShieldCheck size={14} className="shrink-0" />
                        <span>Đã ký lúc {formatSigningDateTime(round.signedAtUtc)}</span>
                      </div>
                    )}

                    {round.reason && (
                      <p className="pt-1 text-xs text-[#BE123C] whitespace-pre-wrap">
                        Lý do: {round.reason}
                      </p>
                    )}
                  </div>
                </div>
              </li>
            );
          })}
        </ol>
      )}
    </Card>
  );
}
