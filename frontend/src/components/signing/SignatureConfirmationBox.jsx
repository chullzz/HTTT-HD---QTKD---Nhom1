import React, { useEffect, useState } from 'react';
import {
  ArrowLeft,
  Ban,
  CheckCircle2,
  ExternalLink,
  KeyRound,
  PenTool,
  RefreshCw,
  Send,
  ShieldCheck,
  Stamp,
} from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import Card from '../ui/Card';
import { ESIGN_SESSION_STATUSES } from '../../data/signingStatus';
import { formatHashPreview, validateSignSubmission } from '../../services/signingHelpers';
import SignaturePadCanvas from './SignaturePadCanvas';

/**
 * Vùng chữ ký số & xác nhận ký dùng chung cho Ban Giám đốc (nội bộ) và Khách hàng (Cổng KH / link ký).
 * Quy tắc:
 * - Khi không đủ quyền hoặc sai lượt ký: ẩn hoàn toàn nút ký (chỉ hiển thị thông báo trạng thái).
 * - Khi đang chờ callback từ Dịch vụ ký điện tử: khóa toàn bộ nút thao tác và hiển thị nút kiểm tra lại.
 */
export default function SignatureConfirmationBox({
  session,
  capabilities,
  actorMode = 'director',
  verificationMode = 'redirect', // 'redirect' | 'otp'
  locked = false,
  refreshing = false,
  submitting = false,
  awaitingCallback = false,
  pendingSigningUrl = null,
  otpSent = false,
  otpCooldownSeconds = 0,
  otpSending = false,
  onRequestOtp = null,
  onConfirmSign = null,
  onOpenDeclineModal = null,
  onOpenResendModal = null,
  onRefresh = null,
  onCancelAwaiting = null,
}) {
  const [signatureMethod, setSignatureMethod] = useState('stamp'); // 'stamp' | 'drawn'
  const [signatureImageDataUrl, setSignatureImageDataUrl] = useState(null);
  const [hasReviewedDocument, setHasReviewedDocument] = useState(false);
  const [otpCode, setOtpCode] = useState('');
  const [fieldErrors, setFieldErrors] = useState({});

  const activeRound = capabilities?.activeRound ?? null;

  useEffect(() => {
    setHasReviewedDocument(false);
    setOtpCode('');
    setSignatureMethod('stamp');
    setSignatureImageDataUrl(null);
    setFieldErrors({});
  }, [session?.id, session?.documentVersion, activeRound?.id, activeRound?.orderNo]);

  if (!session || !capabilities) return null;

  const handleSubmitSign = (event) => {
    event.preventDefault();
    if (locked || !capabilities.canSign) return;

    const validation = validateSignSubmission({
      hasReviewedDocument,
      documentHash: session.pdfHash,
      verificationMode,
      otpCode,
      signatureMethod,
      signatureImageDataUrl,
    });

    if (!validation.valid) {
      setFieldErrors(validation.errors);
      return;
    }

    setFieldErrors({});
    onConfirmSign?.({
      documentHash: session.pdfHash,
      documentVersion: session.documentVersion,
      hasReviewedDocument: true,
      signatureMethod,
      signatureImageDataUrl: signatureMethod === 'drawn' ? signatureImageDataUrl : null,
      otpCode: verificationMode === 'otp' ? otpCode.trim() : null,
    });
  };

  // Trạng thái đang chờ callback bất đồng bộ từ Dịch vụ ký điện tử
  if (awaitingCallback) {
    const safePendingUrl =
      pendingSigningUrl && /^https?:\/\//i.test(String(pendingSigningUrl).trim())
        ? String(pendingSigningUrl).trim()
        : null;

    return (
      <Card title="Xác nhận ký điện tử" headerClassName="px-5 py-3.5" bodyClassName="p-5">
        <div className="space-y-4">
          <AlertBanner
            type="info"
            title="Đang chờ xác nhận từ Dịch vụ ký điện tử"
            message="Yêu cầu ký đã được gửi đi. Hệ thống chỉ ghi nhận chữ ký sau khi nhận phản hồi xác thực từ dịch vụ ký."
          />
          <div className="space-y-2">
            {safePendingUrl && (
              <a
                href={safePendingUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="w-full inline-flex items-center justify-center gap-2 px-3 py-2 rounded-md text-xs font-medium text-white bg-[#0F766E] hover:bg-[#115E59] transition-colors"
              >
                <ExternalLink size={14} />
                <span>Mở trang Dịch vụ ký điện tử</span>
              </a>
            )}
            {onRefresh && (
              <Button
                variant="secondary"
                size="sm"
                icon={RefreshCw}
                onClick={onRefresh}
                disabled={refreshing || submitting}
                className="w-full"
              >
                {refreshing ? 'Đang kiểm tra…' : 'Kiểm tra lại trạng thái'}
              </Button>
            )}
            {onCancelAwaiting && (
              <Button
                variant="ghost"
                size="sm"
                icon={ArrowLeft}
                onClick={onCancelAwaiting}
                disabled={refreshing || submitting}
                className="w-full"
              >
                Quay lại biểu mẫu ký
              </Button>
            )}
          </div>
        </div>
      </Card>
    );
  }

  // Không đủ điều kiện ký: ẩn hoàn toàn nút ký, chỉ hiển thị trạng thái và hướng dẫn phù hợp
  if (!capabilities.canSign) {
    const bannerType =
      session.status === ESIGN_SESSION_STATUSES.Completed
        ? 'success'
        : session.status === ESIGN_SESSION_STATUSES.Failed
          || session.status === ESIGN_SESSION_STATUSES.Cancelled
          || capabilities.blockReasonCode === 'invalid_link'
          || capabilities.blockReasonCode === 'document_revoked'
          ? 'error'
          : 'warning';

    const bannerTitle =
      session.status === ESIGN_SESSION_STATUSES.Completed
        ? 'Phiên ký đã hoàn tất'
        : session.status === ESIGN_SESSION_STATUSES.Failed
          ? 'Phiên ký thất bại'
          : session.status === ESIGN_SESSION_STATUSES.Cancelled
            ? 'Phiên ký đã hủy ký'
            : 'Chế độ chỉ xem văn bản';

    return (
      <Card title="Vùng ký điện tử" headerClassName="px-5 py-3.5" bodyClassName="p-5">
        <div className="space-y-4">
          <AlertBanner type={bannerType} title={bannerTitle} message={capabilities.blockReason}>
            {session.failureReason && (
              <p className="text-xs font-medium mt-2">
                Lý do ghi nhận: {session.failureReason}
              </p>
            )}
          </AlertBanner>

          {session.resendRequestStatus && (
            <AlertBanner
              type="info"
              title="Đã tiếp nhận đề nghị gửi lại"
              message={session.resendRequestStatus}
            />
          )}

          {capabilities.blockReasonCode === 'version_stale' && onRefresh && (
            <Button
              variant="primary"
              size="sm"
              icon={RefreshCw}
              onClick={onRefresh}
              disabled={locked}
              className="w-full"
            >
              {refreshing ? 'Đang tải lại…' : 'Tải lại phiên bản mới nhất'}
            </Button>
          )}

          {capabilities.canRequestResend && onOpenResendModal && (
            <Button
              variant="secondary"
              size="sm"
              icon={Send}
              onClick={onOpenResendModal}
              disabled={locked}
              className="w-full"
            >
              Đề nghị gửi lại phiên ký
            </Button>
          )}
        </div>
      </Card>
    );
  }

  return (
    <Card
      title="Ký điện tử và xác nhận"
      subtitle={`Lượt ${activeRound.orderNo} · ${activeRound.partyLabel}`}
      headerClassName="px-5 py-3.5"
      bodyClassName="p-5"
    >
      <form onSubmit={handleSubmitSign} className="space-y-4">
        {/* Thông tin người ký được chỉ định */}
        <div className="rounded-md border border-[#E2E8F0] bg-[#F8FAFC] p-3 space-y-1">
          <p className="text-xs font-medium text-[#475569]">Người ký được chỉ định</p>
          <p className="text-sm font-semibold text-[#0F172A]">{activeRound.signerName}</p>
          <p className="text-xs text-[#475569]">
            {[activeRound.signerTitle || activeRound.partyLabel, activeRound.signerEmail]
              .filter(Boolean)
              .join(' · ')}
          </p>
        </div>

        {/* Chọn hình thức hiển thị chữ ký số */}
        <div className="space-y-2.5">
          <p className="text-xs font-semibold text-[#0F172A]">Hình thức hiển thị chữ ký số</p>
          <div className="grid grid-cols-2 gap-2">
            <button
              type="button"
              disabled={locked}
              onClick={() => {
                setSignatureMethod('stamp');
                setFieldErrors((prev) => ({ ...prev, signatureImageDataUrl: undefined }));
              }}
              className={`flex items-center justify-center gap-1.5 h-9 px-3 rounded border text-xs font-semibold transition-colors ${
                signatureMethod === 'stamp'
                  ? 'bg-[#F0FDFA] border-[#0F766E] text-[#0F766E]'
                  : 'bg-white border-[#CBD5E1] text-[#475569] hover:bg-[#F8FAFC]'
              }`}
            >
              <Stamp size={14} />
              Chữ ký số chuẩn
            </button>
            <button
              type="button"
              disabled={locked}
              onClick={() => setSignatureMethod('drawn')}
              className={`flex items-center justify-center gap-1.5 h-9 px-3 rounded border text-xs font-semibold transition-colors ${
                signatureMethod === 'drawn'
                  ? 'bg-[#F0FDFA] border-[#0F766E] text-[#0F766E]'
                  : 'bg-white border-[#CBD5E1] text-[#475569] hover:bg-[#F8FAFC]'
              }`}
            >
              <PenTool size={14} />
              Vẽ chữ ký tay
            </button>
          </div>

          {signatureMethod === 'stamp' ? (
            <div className="rounded-md border border-[#BBF7D0] bg-[#F0FDF4] p-3.5 space-y-1.5">
              <div className="flex items-center gap-2 text-[#15803D]">
                <ShieldCheck size={16} className="shrink-0" />
                <span className="text-xs font-bold uppercase tracking-wide">
                  Ký điện tử hợp lệ
                </span>
              </div>
              <p className="text-sm font-bold text-[#0F172A]">{activeRound.signerName}</p>
              <p className="text-xs text-[#166534]">
                {activeRound.signerTitle || activeRound.partyLabel}
                {actorMode === 'customer' && session.customerName ? ` · ${session.customerName}` : ' · Công ty ABC'}
              </p>
              <p className="text-xs text-[#475569] tabular-nums pt-1 border-t border-[#BBF7D0]">
                Hồ sơ {session.documentCode} (v{session.documentVersion}) · Mã băm {formatHashPreview(session.pdfHash, { head: 8, tail: 6 })}
              </p>
            </div>
          ) : (
            <div className="space-y-1.5">
              <SignaturePadCanvas
                value={signatureImageDataUrl}
                onChange={(dataUrl) => {
                  setSignatureImageDataUrl(dataUrl);
                  if (dataUrl) {
                    setFieldErrors((prev) => ({ ...prev, signatureImageDataUrl: undefined }));
                  }
                }}
                disabled={locked}
                signerName={activeRound.signerName}
              />
              {fieldErrors.signatureImageDataUrl && (
                <p className="text-xs text-[#BE123C] font-medium">{fieldErrors.signatureImageDataUrl}</p>
              )}
            </div>
          )}
        </div>

        {/* Khối xác thực OTP cho Khách hàng ký từ xa */}
        {verificationMode === 'otp' && (
          <div className="rounded-md border border-[#E2E8F0] bg-[#F8FAFC] p-3.5 space-y-2.5">
            <div className="flex items-center justify-between gap-2">
              <label htmlFor="signing-otp-input" className="text-xs font-semibold text-[#0F172A] flex items-center gap-1.5">
                <KeyRound size={14} className="text-[#0284C7]" />
                Mã xác thực OTP <span className="text-[#BE123C]">*</span>
              </label>
              {onRequestOtp && (
                <button
                  type="button"
                  disabled={locked || otpSending || otpCooldownSeconds > 0}
                  onClick={onRequestOtp}
                  className="text-xs font-semibold text-[#0284C7] hover:text-[#0369A1] disabled:opacity-50 disabled:pointer-events-none tabular-nums"
                >
                  {otpSending
                    ? 'Đang gửi OTP…'
                    : otpCooldownSeconds > 0
                      ? `Gửi lại (${otpCooldownSeconds}s)`
                      : otpSent
                        ? 'Gửi lại mã OTP'
                        : 'Gửi mã OTP'}
                </button>
              )}
            </div>
            <input
              id="signing-otp-input"
              type="text"
              inputMode="numeric"
              autoComplete="one-time-code"
              maxLength={6}
              disabled={locked}
              value={otpCode}
              onChange={(e) => {
                const digits = e.target.value.replace(/\D/g, '').slice(0, 6);
                setOtpCode(digits);
                if (digits.length === 6) {
                  setFieldErrors((prev) => ({ ...prev, otpCode: undefined }));
                }
              }}
              placeholder="Nhập 6 chữ số OTP"
              className={`w-full h-10 px-3 rounded border bg-white text-sm font-semibold tracking-[0.25em] tabular-nums focus:outline-none ${
                fieldErrors.otpCode
                  ? 'border-[#BE123C] focus:ring-2 focus:ring-[#BE123C]/20'
                  : 'border-[#CBD5E1] focus:border-[#0284C7] focus:ring-[3px] focus:ring-[#0284C7]/15'
              }`}
            />
            {otpSent && (
              <p className="text-xs text-[#15803D]">
                Mã OTP đã được gửi tới kênh xác thực đã đăng ký ({activeRound.signerEmail || 'người ký'}).
              </p>
            )}
            {fieldErrors.otpCode && (
              <p className="text-xs text-[#BE123C] font-medium">{fieldErrors.otpCode}</p>
            )}
          </div>
        )}

        {/* Checkbox xác nhận đã xem tài liệu PDF */}
        <div className="space-y-1.5">
          <label className="flex items-start gap-2.5 cursor-pointer select-none">
            <input
              type="checkbox"
              checked={hasReviewedDocument}
              disabled={locked}
              onChange={(e) => {
                setHasReviewedDocument(e.target.checked);
                if (e.target.checked) {
                  setFieldErrors((prev) => ({ ...prev, hasReviewedDocument: undefined }));
                }
              }}
              className="mt-0.5 w-4 h-4 rounded-[3px] border-[#94A3B8] accent-[#0F766E] shrink-0"
            />
            <span className="text-xs text-[#1E293B] leading-relaxed">
              Tôi đã xem kỹ toàn bộ nội dung tài liệu PDF (Phiên bản v{session.documentVersion}) và đồng ý thực hiện ký điện tử.
            </span>
          </label>
          {fieldErrors.hasReviewedDocument && (
            <p className="text-xs text-[#BE123C] font-medium">{fieldErrors.hasReviewedDocument}</p>
          )}
          {fieldErrors.documentHash && (
            <p className="text-xs text-[#BE123C] font-medium">{fieldErrors.documentHash}</p>
          )}
        </div>

        {session.resendRequestStatus && (
          <AlertBanner
            type="info"
            title="Đã tiếp nhận đề nghị gửi lại"
            message={session.resendRequestStatus}
          />
        )}

        {/* Các nút hành động */}
        <div className="pt-1 space-y-2.5">
          <Button
            type="submit"
            variant="primary"
            icon={CheckCircle2}
            disabled={locked || !hasReviewedDocument}
            className="w-full"
          >
            {locked
              ? 'Đang xử lý…'
              : verificationMode === 'redirect'
                ? 'Xác nhận và chuyển sang ký điện tử'
                : 'Xác nhận ký điện tử'}
          </Button>

          <div className="flex flex-col sm:flex-row gap-2">
            {capabilities.canDecline && onOpenDeclineModal && (
              <Button
                type="button"
                variant="destructive"
                size="sm"
                icon={Ban}
                disabled={locked}
                onClick={onOpenDeclineModal}
                className="flex-1"
              >
                Từ chối ký
              </Button>
            )}

            {capabilities.canRequestResend && onOpenResendModal && (
              <Button
                type="button"
                variant="secondary"
                size="sm"
                icon={Send}
                disabled={locked}
                onClick={onOpenResendModal}
                className="flex-1"
              >
                Đề nghị gửi lại
              </Button>
            )}
          </div>
        </div>
      </form>
    </Card>
  );
}
