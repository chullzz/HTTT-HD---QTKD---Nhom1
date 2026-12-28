import React, { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { Ban, PenTool, Send } from 'lucide-react';
import Badge from '../ui/Badge';
import Button from '../ui/Button';
import Card from '../ui/Card';
import { ErrorState } from '../ui/ListState';
import {
  ESIGN_SESSION_STATUS_BADGES,
  ESIGN_SESSION_STATUS_LABELS,
  SIGN_ROUND_STATUS_BADGES,
  SIGN_ROUND_STATUS_LABELS,
} from '../../data/signingStatus';
import { confirmDialog, showToast } from '../../services/feedback';
import { cancelSigningSession, fetchDocumentSigningSessions, resendSigningSession } from '../../services/signingApi';
import SigningReasonModal from './SigningReasonModal';

const formatDateTime = (value) =>
  new Date(value).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short', timeStyle: 'short' });

const LINK_CLASS = 'inline-flex items-center h-10 px-4 text-sm font-semibold rounded border border-[#CBD5E1] text-[#0F172A] hover:bg-[#F8FAFC]';

/**
 * Phiên ký của một Hồ sơ trên trang chi tiết nội bộ (UC-17, UC-18): lối vào phiên, lý do dừng, lịch sử,
 * và nút Hủy / Gửi lại cho Người phụ trách. Tự ẩn khi Hồ sơ chưa gửi ký hoặc người xem không có quyền.
 * `showRounds` tắt ở trang đã có sẵn bảng Lượt ký. `onChanged` gọi sau khi hủy hoặc gửi lại.
 */
export default function SigningSessionCard({ documentType, documentId, refreshKey, showRounds = true, onChanged }) {
  const [data, setData] = useState(null);
  const [error, setError] = useState('');
  const [reload, setReload] = useState(0);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let cancelled = false;
    setError('');
    fetchDocumentSigningSessions(documentType, documentId)
      .then((result) => { if (!cancelled) setData(result); })
      .catch((err) => {
        if (cancelled) return;
        setData(null);
        if (err.status !== 403 && err.status !== 404) setError(err.message || 'Vui lòng thử lại.');
      });
    return () => { cancelled = true; };
  }, [documentType, documentId, refreshKey, reload]);

  const refresh = () => setReload((n) => n + 1);

  if (error) {
    return <Card title="Phiên ký điện tử"><ErrorState title="Không tải được phiên ký" message={error} onRetry={refresh} /></Card>;
  }
  const session = data?.currentSession;
  if (!session) return null;

  const history = (data.history ?? []).filter((item) => item.id !== session.id);
  // Hồ sơ Đã duyệt gửi ký lại bằng nút "Gửi ký điện tử" để chọn lại người ký; nút này dành cho Hợp đồng đã Hiệu lực.
  const canResend = session.canResend && data.documentStatus !== 'Approved';

  const handleCancel = async (reason) => {
    setBusy(true);
    try {
      await cancelSigningSession(session.id, reason);
      setCancelOpen(false);
      showToast({
        title: `Đã hủy phiên ký ${session.code}`,
        message: documentType === 'PaymentSheet' ? 'Bảng thanh toán chuyển sang Yêu cầu sửa.' : 'Kết quả phê duyệt được giữ nguyên.',
      });
      onChanged?.();
    } catch (err) {
      showToast({ type: 'error', title: 'Chưa hủy được phiên ký', message: err.message });
    } finally {
      setBusy(false);
      refresh();
    }
  };

  const handleResend = async () => {
    const confirmed = await confirmDialog({
      title: 'Gửi lại phiên ký?',
      message: 'Hệ thống tạo phiên ký mới với cùng những người ký. Tất cả các lượt phải ký lại từ đầu.',
      confirmLabel: 'Gửi lại phiên ký',
    });
    if (!confirmed) return;
    setBusy(true);
    try {
      await resendSigningSession(session.id);
      showToast({ title: 'Đã tạo phiên ký mới' });
      onChanged?.();
    } catch (err) {
      showToast({ type: 'error', title: 'Chưa gửi lại được phiên ký', message: err.message });
    } finally {
      setBusy(false);
      refresh();
    }
  };

  return (
    <Card title="Phiên ký điện tử" subtitle={`${session.code} · tạo lúc ${formatDateTime(session.createdAtUtc)}`}
      headerAction={<Badge status={ESIGN_SESSION_STATUS_BADGES[session.status] ?? 'draft'}
        text={ESIGN_SESSION_STATUS_LABELS[session.status] ?? session.status} />}>
      <div className="space-y-4 text-sm">
        {session.failureReason && (
          <p className="text-[#BE123C] break-words"><span className="font-semibold">Lý do dừng:</span> {session.failureReason}</p>
        )}

        {showRounds && (
          <ul className="divide-y divide-[#F1F5F9]">
            {session.signRounds.map((round) => (
              <li key={round.order} className="py-2 flex flex-wrap items-center gap-x-3 gap-y-1">
                <span className="font-medium text-[#0F172A]">Lượt {round.order}: {round.partyLabel}</span>
                <span className="text-[#475569]">{round.signerName}</span>
                <Badge status={SIGN_ROUND_STATUS_BADGES[round.status] ?? 'draft'} text={SIGN_ROUND_STATUS_LABELS[round.status] ?? round.status} />
                {round.signedAtUtc && <span className="text-xs text-[#64748B]">Ký lúc {formatDateTime(round.signedAtUtc)}</span>}
              </li>
            ))}
          </ul>
        )}

        <div className="flex flex-wrap gap-3">
          <Link to={`/ky-dien-tu/${session.id}`} className={LINK_CLASS}>
            <PenTool size={16} className="mr-2" />{session.canSign ? 'Mở để ký' : 'Mở phiên ký'}
          </Link>
          {session.canCancel && <Button variant="destructive" icon={Ban} disabled={busy} onClick={() => setCancelOpen(true)}>Hủy phiên ký</Button>}
          {canResend && <Button icon={Send} disabled={busy} onClick={handleResend}>Gửi lại phiên ký</Button>}
        </div>

        {history.length > 0 && (
          <details>
            <summary className="cursor-pointer font-medium text-[#475569]">Các phiên ký trước ({history.length})</summary>
            <ul className="mt-2 divide-y divide-[#F1F5F9]">
              {history.map((item) => (
                <li key={item.id} className="py-2 flex flex-wrap items-center gap-x-3 gap-y-1">
                  <Link to={`/ky-dien-tu/${item.id}`} className="font-semibold text-[#0284C7] hover:underline">{item.code}</Link>
                  <Badge status={ESIGN_SESSION_STATUS_BADGES[item.status] ?? 'draft'} text={ESIGN_SESSION_STATUS_LABELS[item.status] ?? item.status} />
                  <span className="text-xs text-[#64748B] tabular-nums">{formatDateTime(item.createdAtUtc)}</span>
                  {item.failureReason && <span className="w-full text-[#475569] break-words">{item.failureReason}</span>}
                </li>
              ))}
            </ul>
          </details>
        )}
      </div>

      <SigningReasonModal isOpen={cancelOpen} onClose={() => setCancelOpen(false)} onConfirm={handleCancel}
        actionType="cancel" documentType={documentType} documentCode={data.documentCode} isSubmitting={busy} />
    </Card>
  );
}
