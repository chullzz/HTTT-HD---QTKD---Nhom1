import React, { useEffect, useState } from 'react';
import { CheckCircle2, FileText, PenTool, Send } from 'lucide-react';
import Modal from '../ui/Modal';
import Button from '../ui/Button';
import AlertBanner from '../ui/AlertBanner';
import { apiFetch } from '../../services/api';
import { DOCUMENT_APPROVAL_STATUS_LABELS } from '../../data/signingStatus';

const SESSION_STATUS_LABELS = {
  PendingSend: 'Chờ gửi ký (trong hàng đợi)',
  Signing: 'Đang ký',
  Signed: 'Ký thành công',
  Failed: 'Ký thất bại',
  Cancelled: 'Hủy ký',
};

const ROUND_STATUS_LABELS = {
  Pending: 'Chờ đến lượt',
  InProgress: 'Đang chờ ký',
  Signed: 'Đã ký',
  Declined: 'Từ chối',
  Failed: 'Thất bại',
  Cancelled: 'Đã hủy',
};

const PARTY_LABELS = {
  Director: 'Ban Giám đốc',
  Customer: 'Khách hàng',
};

// resource: đoạn đường dẫn API theo Loại hồ sơ ('contracts' cho Hợp đồng/Phụ lục, 'payment-sheets' cho Bảng thanh toán).
export default function SendForSigningModal({ isOpen, onClose, contract, onSent, resource = 'contracts' }) {
  const [loading, setLoading] = useState(false);
  const [preview, setPreview] = useState(null);
  const [loadError, setLoadError] = useState('');

  const [directorUserId, setDirectorUserId] = useState('');
  const [selectedCustomerCandidate, setSelectedCustomerCandidate] = useState('');
  const [customerSignerName, setCustomerSignerName] = useState('');
  const [customerSignerEmail, setCustomerSignerEmail] = useState('');
  const [customerAccountId, setCustomerAccountId] = useState('');

  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState('');
  const [fieldErrors, setFieldErrors] = useState({});
  const [sentResult, setSentResult] = useState(null);
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());

  useEffect(() => {
    if (!isOpen || !contract?.id) return;

    let cancelled = false;
    setLoading(true);
    setPreview(null);
    setLoadError('');
    setSubmitError('');
    setFieldErrors({});
    setSentResult(null);
    setIdempotencyKey(crypto.randomUUID());

    apiFetch(`/api/v1/signing/${resource}/${contract.id}/preview`)
      .then((data) => {
        if (cancelled) return;
        setPreview(data);
        setDirectorUserId(data.directorCandidates?.[0]?.userId ?? '');

        const firstCustomer = data.customerCandidates?.[0];
        if (firstCustomer) {
          setSelectedCustomerCandidate(firstCustomer.email);
          setCustomerSignerName(firstCustomer.fullName ?? '');
          setCustomerSignerEmail(firstCustomer.email ?? '');
          setCustomerAccountId(firstCustomer.customerAccountId ?? '');
        } else {
          setSelectedCustomerCandidate('');
          setCustomerSignerName('');
          setCustomerSignerEmail('');
          setCustomerAccountId('');
        }
      })
      .catch((err) => {
        if (!cancelled) {
          setLoadError(err?.message ?? 'Không tải được thông tin cấu hình ký điện tử.');
        }
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, [isOpen, contract?.id, resource]);

  const handleCustomerCandidateChange = (email) => {
    setSelectedCustomerCandidate(email);
    const candidate = preview?.customerCandidates?.find((c) => c.email === email);
    if (candidate) {
      setCustomerSignerName(candidate.fullName ?? '');
      setCustomerSignerEmail(candidate.email ?? '');
      setCustomerAccountId(candidate.customerAccountId ?? '');
    } else {
      setCustomerAccountId('');
    }
  };

  const handleSubmit = async (event) => {
    event.preventDefault();
    if (!contract?.id || !preview?.canSend || submitting) return;

    setSubmitting(true);
    setSubmitError('');
    setFieldErrors({});

    try {
      const result = await apiFetch(`/api/v1/signing/${resource}/${contract.id}/send`, {
        method: 'POST',
        headers: { 'Idempotency-Key': idempotencyKey },
        body: JSON.stringify({
          expectedVersion: preview.version,
          directorUserId,
          customerSignerName,
          customerSignerEmail,
          customerAccountId: customerAccountId || null,
        }),
      });
      setSentResult(result);
      setPreview((prev) => (prev ? {
        ...prev,
        // Gửi ký đổi trạng thái Bảng thanh toán, còn Hợp đồng và Phụ lục giữ Đã duyệt.
        status: resource === 'payment-sheets' ? 'Signing' : prev.status,
        canSend: false,
        activeSession: result.session,
      } : prev));
      if (onSent) onSent(result);
    } catch (err) {
      setSubmitError(err?.message ?? 'Không thể gửi hồ sơ đi ký điện tử.');
      setFieldErrors(err?.payload?.errors ?? err?.errors ?? {});
    } finally {
      setSubmitting(false);
    }
  };

  const displayedSession = sentResult?.session ?? preview?.activeSession ?? preview?.latestSession;

  return (
    <Modal
      isOpen={isOpen}
      onClose={() => {
        if (!submitting) onClose();
      }}
      title={contract ? `Gửi ký điện tử · ${contract.code}` : 'Gửi ký điện tử'}
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={submitting}>
            Đóng
          </Button>
          {preview?.canSend && !sentResult && (
            <Button
              type="submit"
              form="send-esign-form"
              icon={Send}
              disabled={submitting || loading}
            >
              {submitting ? 'Đang gửi…' : 'Xác nhận gửi ký'}
            </Button>
          )}
        </>
      }
    >
      {loading && <p className="text-sm text-[#475569]">Đang tải danh sách người ký và bản xem trước…</p>}

      {loadError && <AlertBanner type="error" title="Không tải được thông tin ký" message={loadError} />}

      {sentResult && (
        <AlertBanner
          type={sentResult.dispatchPending ? 'warning' : 'success'}
          title={sentResult.dispatchPending ? 'Đã đưa vào hàng đợi gửi lại tự động' : 'Đã gửi ký điện tử'}
          message={sentResult.message}
          className="mb-4"
        />
      )}

      {preview && (
        <div className="space-y-4 text-sm">
          <div className="rounded-lg border border-[#E2E8F0] bg-[#F8FAFC] p-3 flex items-center justify-between gap-3">
            <div className="min-w-0">
              <p className="font-semibold text-[#0F172A] truncate">
                {preview.code} — {preview.name}
              </p>
              <p className="text-xs text-[#64748B] mt-0.5 flex items-center gap-1.5">
                <FileText size={13} className="text-[#0F766E]" />
                Tệp ký PDF: {preview.pdf?.fileName ?? `${preview.code}.pdf`}
                {!preview.pdf?.fromAttachment && ' (tự động tạo từ hồ sơ)'}
              </p>
            </div>
            <span className="px-2 py-0.5 rounded bg-[#E0F2FE] text-[#0369A1] text-xs font-semibold shrink-0">
              {DOCUMENT_APPROVAL_STATUS_LABELS[preview.status] ?? preview.status}
            </span>
          </div>

          {displayedSession && (
            <div className="rounded-lg border border-[#CBD5E1] p-3 space-y-2">
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs font-semibold text-[#334155] flex items-center gap-1.5">
                  <PenTool size={13} className="text-[#0F766E]" />
                  Phiên ký điện tử
                </span>
                <span className="px-2 py-0.5 rounded bg-[#F0FDFA] text-[#0F766E] text-xs font-medium">
                  {SESSION_STATUS_LABELS[displayedSession.status] ?? displayedSession.status}
                </span>
              </div>
              {displayedSession.externalTransactionId && (
                <p className="text-xs text-[#64748B]">
                  Mã giao dịch: <span className="font-mono text-[#0F172A]">{displayedSession.externalTransactionId}</span>
                </p>
              )}
              <ol className="space-y-1 text-xs text-[#334155]">
                {displayedSession.rounds?.map((round) => (
                  <li key={round.order} className="flex items-center justify-between gap-2">
                    <span>
                      Lượt {round.order} ({PARTY_LABELS[round.party] ?? round.party}):{' '}
                      <strong>{round.signerName}</strong> ({round.signerEmail})
                    </span>
                    <span className="text-[#64748B]">{ROUND_STATUS_LABELS[round.status] ?? round.status}</span>
                  </li>
                ))}
              </ol>
            </div>
          )}

          {!preview.canSend && !sentResult && preview.cannotSendReason && (
            <AlertBanner type="info" title="Chưa thể tạo phiên ký mới" message={preview.cannotSendReason} />
          )}

          {preview.canSend && !sentResult && (
            <form id="send-esign-form" onSubmit={handleSubmit} className="space-y-4">
              {submitError && <AlertBanner type="error" title="Gửi ký thất bại" message={submitError} />}

              <div>
                <label className="block text-xs font-semibold text-[#334155] mb-1">
                  Lượt 1 · Người ký phía Ban Giám đốc (theo vai trò) *
                </label>
                <select
                  value={directorUserId}
                  onChange={(e) => setDirectorUserId(e.target.value)}
                  className="w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A]"
                  required
                >
                  {preview.directorCandidates.length === 0 && (
                    <option value="">Không có tài khoản Ban Giám đốc hoạt động</option>
                  )}
                  {preview.directorCandidates.map((d) => (
                    <option key={d.userId} value={d.userId}>
                      {d.fullName} ({d.email}) — {d.roleName}
                    </option>
                  ))}
                </select>
                {fieldErrors.directorUserId?.[0] && (
                  <p className="mt-1 text-xs text-[#BE123C]">{fieldErrors.directorUserId[0]}</p>
                )}
              </div>

              <div className="space-y-3 rounded-lg border border-[#E2E8F0] p-3">
                <p className="text-xs font-semibold text-[#334155] flex items-center gap-1.5">
                  <CheckCircle2 size={13} className="text-[#0F766E]" />
                  Lượt 2 · Người ký phía Khách hàng
                </p>

                {preview.customerCandidates?.length > 0 && (
                  <div>
                    <label className="block text-xs text-[#64748B] mb-1">Chọn nhanh từ danh sách liên hệ</label>
                    <select
                      value={selectedCustomerCandidate}
                      onChange={(e) => handleCustomerCandidateChange(e.target.value)}
                      className="w-full h-9 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A]"
                    >
                      {preview.customerCandidates.map((c) => (
                        <option key={c.email} value={c.email}>
                          {c.fullName} ({c.email}) · {c.source === 'CustomerAccount' ? 'Tài khoản Cổng KH' : 'Hồ sơ KH'}
                        </option>
                      ))}
                      <option value="">Nhập thủ công người ký khác</option>
                    </select>
                  </div>
                )}

                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <div>
                    <label className="block text-xs font-medium text-[#475569] mb-1">Họ tên người ký *</label>
                    <input
                      type="text"
                      required
                      value={customerSignerName}
                      onChange={(e) => setCustomerSignerName(e.target.value)}
                      className="w-full h-9 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A]"
                      placeholder="Nguyễn Văn Đại Diện"
                    />
                    {fieldErrors.customerSignerName?.[0] && (
                      <p className="mt-1 text-xs text-[#BE123C]">{fieldErrors.customerSignerName[0]}</p>
                    )}
                  </div>
                  <div>
                    <label className="block text-xs font-medium text-[#475569] mb-1">Email nhận ký *</label>
                    <input
                      type="email"
                      required
                      value={customerSignerEmail}
                      onChange={(e) => setCustomerSignerEmail(e.target.value)}
                      className="w-full h-9 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A]"
                      placeholder="daidien@khachhang.vn"
                    />
                    {fieldErrors.customerSignerEmail?.[0] && (
                      <p className="mt-1 text-xs text-[#BE123C]">{fieldErrors.customerSignerEmail[0]}</p>
                    )}
                  </div>
                </div>
              </div>
            </form>
          )}
        </div>
      )}
    </Modal>
  );
}
