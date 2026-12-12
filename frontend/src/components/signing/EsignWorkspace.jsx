import React, { useMemo, useState } from 'react';
import { RefreshCw } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import Card from '../ui/Card';
import { ESIGN_SESSION_STATUSES, SIGN_ROUND_STATUSES } from '../../data/signingStatus';
import {
  evaluateSigningCapabilities,
  isWorkspaceActionLocked,
  normalizeEsignSession,
} from '../../services/signingHelpers';
import PdfDocumentViewer from './PdfDocumentViewer';
import SignatureConfirmationBox from './SignatureConfirmationBox';
import SigningReasonModal from './SigningReasonModal';
import SigningRoundTimeline from './SigningRoundTimeline';
import SigningStatusHeader from './SigningStatusHeader';

/**
 * Component Trình xem PDF & Ký điện tử dùng chung cho cả Ban Giám đốc (nội bộ, TASK-67)
 * và Khách hàng (Cổng khách hàng / liên kết ký, TASK-68).
 */
export default function EsignWorkspace({
  session: rawSession = null,
  actorMode = 'director', // 'director' | 'customer' | 'viewer'
  currentUserId = null,
  currentSignerEmail = null,
  linkTokenValid = true,
  usingLinkToken = false,
  verificationMode = actorMode === 'customer' ? 'otp' : 'redirect',
  pdfUrl = undefined,
  pdfLoading = false,
  pdfError = null,
  onRetryPdf = null,
  onDownloadPdf = null,
  loading = false,
  error = null,
  submitting = false,
  refreshing = false,
  awaitingCallback = false,
  pendingSigningUrl = null,
  actionFeedback = null, // { type: 'success' | 'error' | 'warning' | 'info', title, message }
  otpSent = false,
  otpCooldownSeconds = 0,
  otpSending = false,
  onRequestOtp = null,
  onConfirmSign = null,
  onDecline = null,
  onRequestResend = null,
  onRefresh = null,
  onCancelAwaiting = null,
  onBack = null,
}) {
  const [modalAction, setModalAction] = useState(null); // 'decline' | 'request_resend' | null
  const [modalSubmitError, setModalSubmitError] = useState(null);

  const session = useMemo(() => normalizeEsignSession(rawSession), [rawSession]);

  const capabilities = useMemo(
    () =>
      evaluateSigningCapabilities(session, {
        actorMode,
        currentUserId,
        currentSignerEmail,
        linkTokenValid,
        usingLinkToken,
      }),
    [session, actorMode, currentUserId, currentSignerEmail, linkTokenValid, usingLinkToken],
  );

  const locked = isWorkspaceActionLocked({ submitting, refreshing, awaitingCallback });
  const signedRounds = useMemo(
    () => (session?.signRounds ?? []).filter((r) => r.status === SIGN_ROUND_STATUSES.Signed),
    [session],
  );

  const openModal = (action) => {
    setModalSubmitError(null);
    setModalAction(action);
  };

  const closeModal = () => {
    setModalSubmitError(null);
    setModalAction(null);
  };

  const handleModalConfirm = async (reason) => {
    setModalSubmitError(null);
    try {
      if (modalAction === 'decline') {
        await onDecline?.({ reason });
      } else if (modalAction === 'request_resend') {
        await onRequestResend?.({ reason });
      }
      setModalAction(null);
    } catch (err) {
      // Hiển thị lỗi ngay trong modal và giữ modal mở để người dùng không mất nội dung đã nhập
      setModalSubmitError(err?.message || 'Không thể gửi yêu cầu. Vui lòng thử lại.');
    }
  };

  if (loading && !session) {
    return (
      <Card>
        <div className="py-12 text-center space-y-2">
          <div className="w-8 h-8 mx-auto rounded-full border-2 border-[#CBD5E1] border-t-[#0F766E] animate-spin" />
          <p className="text-sm font-medium text-[#0F172A]">Đang tải thông tin Phiên ký điện tử…</p>
          <p className="text-xs text-[#475569]">Vui lòng đợi trong giây lát.</p>
        </div>
      </Card>
    );
  }

  if (error && !session) {
    return (
      <AlertBanner
        type="error"
        title="Không thể tải Phiên ký điện tử"
        message={typeof error === 'string' ? error : error?.message || 'Đã xảy ra lỗi khi đọc dữ liệu Phiên ký.'}
      >
        <div className="mt-3 flex flex-wrap gap-2">
          {onRefresh && (
            <Button variant="secondary" size="sm" icon={RefreshCw} onClick={onRefresh}>
              Thử lại
            </Button>
          )}
          {onBack && (
            <Button variant="ghost" size="sm" onClick={onBack}>
              Quay lại
            </Button>
          )}
        </div>
      </AlertBanner>
    );
  }

  if (!session) {
    return (
      <AlertBanner
        type="warning"
        title="Không tìm thấy Phiên ký"
        message="Phiên ký không tồn tại hoặc bạn không có quyền truy cập vào hồ sơ này."
      />
    );
  }

  return (
    <div className="space-y-6">
      <SigningStatusHeader
        session={session}
        onBack={onBack}
        onRefresh={onRefresh}
        refreshing={refreshing}
      />

      {actionFeedback && (
        <AlertBanner
          type={actionFeedback.type}
          title={actionFeedback.title}
          message={actionFeedback.message}
        />
      )}

      {!capabilities.canView ? (
        <AlertBanner
          type="error"
          title="Không thể truy cập Phiên ký"
          message={capabilities.blockReason}
        />
      ) : (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
          {/* Cột trái: Trình xem PDF cố định kèm mã băm và dấu xác thực chữ ký */}
          <div className="lg:col-span-8 min-w-0">
            <PdfDocumentViewer
              pdfUrl={
                pdfLoading
                || pdfError
                || session.status === ESIGN_SESSION_STATUSES.PendingSend
                || session.isDocumentRevoked
                  ? null
                  : (pdfUrl !== undefined ? pdfUrl : session.pdfUrl)
              }
              fileName={session.pdfFileName}
              documentVersion={session.documentVersion}
              pdfHash={session.pdfHash}
              signedRounds={signedRounds}
              loading={pdfLoading}
              error={pdfError}
              onRetryLoad={onRetryPdf}
              onDownload={onDownloadPdf}
            />
          </div>

          {/* Cột phải: Vùng ký số + xác nhận ký & Tiến độ Lượt ký */}
          <div className="lg:col-span-4 space-y-6 lg:sticky lg:top-20">
            <SignatureConfirmationBox
              session={session}
              capabilities={capabilities}
              actorMode={actorMode}
              verificationMode={verificationMode}
              locked={locked}
              refreshing={refreshing}
              submitting={submitting}
              awaitingCallback={awaitingCallback}
              pendingSigningUrl={pendingSigningUrl}
              otpSent={otpSent}
              otpCooldownSeconds={otpCooldownSeconds}
              otpSending={otpSending}
              onRequestOtp={onRequestOtp}
              onConfirmSign={onConfirmSign}
              onOpenDeclineModal={onDecline ? () => openModal('decline') : null}
              onOpenResendModal={onRequestResend ? () => openModal('request_resend') : null}
              onRefresh={onRefresh}
              onCancelAwaiting={onCancelAwaiting}
            />

            <SigningRoundTimeline
              rounds={session.signRounds}
              canSignActiveRound={capabilities.canSign}
            />
          </div>
        </div>
      )}

      <SigningReasonModal
        isOpen={Boolean(modalAction) && capabilities.canView}
        onClose={closeModal}
        onConfirm={handleModalConfirm}
        actionType={modalAction || 'decline'}
        actorMode={actorMode === 'customer' ? 'customer' : 'director'}
        documentType={session.documentType}
        documentCode={session.documentCode}
        isSubmitting={submitting}
        submitError={modalSubmitError}
      />
    </div>
  );
}
