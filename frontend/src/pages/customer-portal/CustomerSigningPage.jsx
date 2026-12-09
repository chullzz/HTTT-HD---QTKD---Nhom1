import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router';
import { LogIn } from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import { EsignWorkspace } from '../../components/signing';
import AlertBanner from '../../components/ui/AlertBanner';
import Button from '../../components/ui/Button';
import { ESIGN_SESSION_STATUSES, SIGN_ROUND_STATUSES } from '../../data/signingStatus';
import { getCustomerAccount, isCustomerAuthenticated } from '../../services/customerApi';
import {
  DEMO_SIGNING_SCENARIOS,
  declineCustomerSign,
  fetchCustomerSigningPdfBlobUrl,
  fetchCustomerSigningSession,
  getDemoScenarioByKey,
  requestCustomerResend,
  requestCustomerSigningOtp,
  submitCustomerSign,
} from '../../services/signingApi';
import { createSamplePdfBlobUrl } from '../../services/signingHelpers';

const CUSTOMER_PREVIEW_KEYS = ['customer_ready', 'director_ready', 'failed', 'completed', 'cancelled'];

function cloneSession(session) {
  return session
    ? { ...session, signRounds: session.signRounds.map((round) => ({ ...round })) }
    : null;
}

/**
 * Màn hình Khách hàng xem PDF và ký điện tử từ xa trên Cổng khách hàng hoặc qua liên kết ký an toàn.
 * Dùng chung hoàn toàn component EsignWorkspace với màn hình nội bộ (TASK-65 -> TASK-68).
 */
export default function CustomerSigningPage({ previewMode = false }) {
  const navigate = useNavigate();
  const { sessionId } = useParams();
  const [searchParams] = useSearchParams();
  const linkToken = searchParams.get('token');

  const isPreview = previewMode || !sessionId || sessionId === 'xem-truoc';
  const account = getCustomerAccount();
  const authenticated = isCustomerAuthenticated();
  const requiresLogin = !isPreview && !linkToken && !authenticated;

  const [scenarioKey, setScenarioKey] = useState('customer_ready');
  const [session, setSession] = useState(() =>
    isPreview ? cloneSession(getDemoScenarioByKey('customer_ready').session) : null,
  );
  const [pdfUrl, setPdfUrl] = useState(null);
  const [loading, setLoading] = useState(!isPreview && !requiresLogin);
  const [pdfLoading, setPdfLoading] = useState(false);
  const [error, setError] = useState(null);
  const [pdfError, setPdfError] = useState(null);
  const [linkTokenValid, setLinkTokenValid] = useState(true);

  const [submitting, setSubmitting] = useState(false);
  const [refreshing, setRefreshing] = useState(false);
  const [awaitingCallback, setAwaitingCallback] = useState(false);
  const [actionFeedback, setActionFeedback] = useState(null);

  const [otpSent, setOtpSent] = useState(false);
  const [otpSending, setOtpSending] = useState(false);
  const [otpCooldownSeconds, setOtpCooldownSeconds] = useState(0);

  const blobUrlRef = useRef(null);
  const callbackTimerRef = useRef(null);

  const replacePdfBlobUrl = useCallback((nextUrl) => {
    if (blobUrlRef.current && blobUrlRef.current.startsWith('blob:')) {
      URL.revokeObjectURL(blobUrlRef.current);
    }
    blobUrlRef.current = nextUrl;
    setPdfUrl(nextUrl);
  }, []);

  useEffect(
    () => () => {
      if (callbackTimerRef.current) clearTimeout(callbackTimerRef.current);
      if (blobUrlRef.current && blobUrlRef.current.startsWith('blob:')) {
        URL.revokeObjectURL(blobUrlRef.current);
      }
    },
    [],
  );

  useEffect(() => {
    if (otpCooldownSeconds <= 0) return undefined;
    const timer = setInterval(() => {
      setOtpCooldownSeconds((prev) => (prev <= 1 ? 0 : prev - 1));
    }, 1000);
    return () => clearInterval(timer);
  }, [otpCooldownSeconds]);

  const loadPdfFromServer = useCallback(
    async (targetSessionId, signal) => {
      setPdfLoading(true);
      setPdfError(null);
      try {
        const nextUrl = await fetchCustomerSigningPdfBlobUrl(targetSessionId, { linkToken, signal });
        if (signal?.aborted) {
          URL.revokeObjectURL(nextUrl);
          return;
        }
        replacePdfBlobUrl(nextUrl);
      } catch (err) {
        if (signal?.aborted) return;
        setPdfError(err);
      } finally {
        if (!signal?.aborted) setPdfLoading(false);
      }
    },
    [linkToken, replacePdfBlobUrl],
  );

  const loadLiveSession = useCallback(
    async ({ silent = false, signal } = {}) => {
      if (!sessionId || isPreview || requiresLogin) return;
      if (silent) {
        setRefreshing(true);
      } else {
        setLoading(true);
      }
      setError(null);
      try {
        const loaded = await fetchCustomerSigningSession(sessionId, { linkToken, signal });
        if (signal?.aborted) return;
        setLinkTokenValid(true);
        setSession(loaded);
        if (loaded?.status && loaded.status !== ESIGN_SESSION_STATUSES.InProgress) {
          setAwaitingCallback(false);
        }
        await loadPdfFromServer(sessionId, signal);
      } catch (err) {
        if (signal?.aborted) return;
        if (linkToken && (err?.status === 401 || err?.status === 403 || err?.status === 410)) {
          setLinkTokenValid(false);
        }
        setError(err);
        if (!silent) setSession(null);
      } finally {
        if (!signal?.aborted) {
          setLoading(false);
          setRefreshing(false);
        }
      }
    },
    [isPreview, linkToken, loadPdfFromServer, requiresLogin, sessionId],
  );

  useEffect(() => {
    if (!isPreview) return undefined;
    const scenario = getDemoScenarioByKey(scenarioKey);
    const cloned = cloneSession(scenario.session);
    setSession(cloned);
    setError(null);
    setPdfError(null);
    setLinkTokenValid(true);
    setAwaitingCallback(false);
    setActionFeedback(null);
    setOtpSent(false);
    setOtpCooldownSeconds(0);

    const sampleUrl = createSamplePdfBlobUrl(cloned);
    replacePdfBlobUrl(sampleUrl);
    return undefined;
  }, [isPreview, replacePdfBlobUrl, scenarioKey]);

  useEffect(() => {
    if (isPreview || requiresLogin) return undefined;
    const controller = new AbortController();
    loadLiveSession({ silent: false, signal: controller.signal });
    return () => controller.abort();
  }, [isPreview, loadLiveSession, requiresLogin]);

  const handleRequestOtp = async () => {
    setOtpSending(true);
    setActionFeedback(null);
    if (isPreview) {
      setOtpSending(false);
      setOtpSent(true);
      setOtpCooldownSeconds(60);
      setActionFeedback({
        type: 'info',
        title: 'Đã gửi mã xác thực OTP (xem trước)',
        message: 'Nhập bất kỳ 6 chữ số nào (ví dụ: 123456) để kiểm tra luồng xác nhận ký phía Khách hàng.',
      });
      return;
    }

    try {
      await requestCustomerSigningOtp(sessionId, { linkToken });
      setOtpSent(true);
      setOtpCooldownSeconds(60);
    } catch (err) {
      setActionFeedback({
        type: 'error',
        title: 'Không thể gửi mã OTP',
        message: err?.message || 'Vui lòng thử lại sau ít phút.',
      });
    } finally {
      setOtpSending(false);
    }
  };

  const handleConfirmSign = async (payload) => {
    setSubmitting(true);
    setActionFeedback(null);

    if (isPreview) {
      setSubmitting(false);
      setAwaitingCallback(true);
      if (callbackTimerRef.current) clearTimeout(callbackTimerRef.current);
      callbackTimerRef.current = setTimeout(() => {
        setSession((prev) => {
          if (!prev) return prev;
          const nowIso = new Date().toISOString();
          const updatedRounds = prev.signRounds.map((round) =>
            round.status === SIGN_ROUND_STATUSES.Waiting && round.party === 'Customer'
              ? {
                  ...round,
                  status: SIGN_ROUND_STATUSES.Signed,
                  signedAtUtc: nowIso,
                  signatureProviderRef: `SIG-CUS-${String(Date.now()).slice(-6)}`,
                }
              : round,
          );
          const allSigned = updatedRounds.every((r) => r.status === SIGN_ROUND_STATUSES.Signed);
          return {
            ...prev,
            status: allSigned ? ESIGN_SESSION_STATUSES.Completed : ESIGN_SESSION_STATUSES.InProgress,
            completedAtUtc: allSigned ? nowIso : prev.completedAtUtc,
            signRounds: updatedRounds,
          };
        });
        setAwaitingCallback(false);
        setActionFeedback({
          type: 'success',
          title: 'Ký điện tử thành công',
          message: 'Chữ ký của quý khách đã được ghi nhận cùng thời điểm ký. Hồ sơ đã hoàn tất ký điện tử.',
        });
      }, 900);
      return;
    }

    try {
      await submitCustomerSign(sessionId, payload, { linkToken });
      setAwaitingCallback(true);
      setActionFeedback({
        type: 'info',
        title: 'Đã gửi xác nhận ký điện tử',
        message: 'Hệ thống đang chờ Dịch vụ ký điện tử xác nhận kết quả ký cuối cùng.',
      });
      await loadLiveSession({ silent: true });
    } catch (err) {
      setActionFeedback({
        type: 'error',
        title: 'Xác thực hoặc ký điện tử chưa thành công',
        message: err?.message || 'Vui lòng kiểm tra mã OTP và thử lại hoặc liên hệ bộ phận phụ trách.',
      });
    } finally {
      setSubmitting(false);
    }
  };

  const handleDecline = async ({ reason }) => {
    setSubmitting(true);
    setActionFeedback(null);

    if (isPreview) {
      setSession((prev) =>
        prev
          ? {
              ...prev,
              status: ESIGN_SESSION_STATUSES.Cancelled,
              failureReason: reason,
              signRounds: prev.signRounds.map((round) =>
                round.status === SIGN_ROUND_STATUSES.Waiting
                  ? { ...round, status: SIGN_ROUND_STATUSES.Declined, reason }
                  : round,
              ),
            }
          : prev,
      );
      setActionFeedback({
        type: 'warning',
        title: 'Đã ghi nhận từ chối ký',
        message: 'Lý do từ chối đã được chuyển tới bộ phận phụ trách. Kết quả phê duyệt nội bộ của hồ sơ không bị ảnh hưởng.',
      });
      setSubmitting(false);
      return;
    }

    try {
      await declineCustomerSign(sessionId, { reason }, { linkToken });
      setActionFeedback({
        type: 'warning',
        title: 'Đã ghi nhận từ chối ký',
        message: 'Phiên ký đã chuyển Hủy ký và gửi thông báo tới bộ phận phụ trách.',
      });
      await loadLiveSession({ silent: true });
    } catch (err) {
      setActionFeedback({
        type: 'error',
        title: 'Không thể gửi yêu cầu từ chối ký',
        message: err?.message || 'Đã xảy ra lỗi, vui lòng thử lại.',
      });
      throw err;
    } finally {
      setSubmitting(false);
    }
  };

  const handleRequestResend = async ({ reason }) => {
    setSubmitting(true);
    setActionFeedback(null);

    if (isPreview) {
      setSession((prev) =>
        prev
          ? {
              ...prev,
              resendRequestStatus: `Đã tiếp nhận đề nghị gửi lại với lý do: "${reason}". Bộ phận phụ trách sẽ xem xét cấp phiên ký mới.`,
            }
          : prev,
      );
      setActionFeedback({
        type: 'success',
        title: 'Đã tiếp nhận đề nghị gửi lại phiên ký',
        message: 'Bộ phận phụ trách đã nhận được yêu cầu và sẽ thông báo khi phiên ký mới sẵn sàng.',
      });
      setSubmitting(false);
      return;
    }

    try {
      await requestCustomerResend(sessionId, { reason }, { linkToken });
      setActionFeedback({
        type: 'success',
        title: 'Đã tiếp nhận đề nghị gửi lại phiên ký',
        message: 'Bộ phận phụ trách sẽ kiểm tra và gửi lại phiên ký mới cho quý khách.',
      });
      await loadLiveSession({ silent: true });
    } catch (err) {
      setActionFeedback({
        type: 'error',
        title: 'Không thể gửi đề nghị gửi lại',
        message: err?.message || 'Đã xảy ra lỗi khi gửi đề nghị.',
      });
      throw err;
    } finally {
      setSubmitting(false);
    }
  };

  const previewScenarios = DEMO_SIGNING_SCENARIOS.filter((item) =>
    CUSTOMER_PREVIEW_KEYS.includes(item.key),
  );

  return (
    <CustomerPortalLayout
      title="Ký điện tử hồ sơ"
      subtitle="Xem kỹ bản PDF đã phê duyệt và xác nhận chữ ký điện tử của quý khách"
    >
      {requiresLogin ? (
        <AlertBanner
          type="warning"
          title="Vui lòng đăng nhập Cổng khách hàng"
          message="Để xem và ký điện tử hồ sơ không kèm liên kết ký, quý khách cần đăng nhập tài khoản Cổng khách hàng đã liên kết."
        >
          <div className="mt-3">
            <Button
              variant="primary"
              size="sm"
              icon={LogIn}
              onClick={() => navigate('/cong-khach-hang/dang-nhap')}
            >
              Đăng nhập Cổng khách hàng
            </Button>
          </div>
        </AlertBanner>
      ) : (
        <div className="space-y-5">
          {isPreview && (
            <div className="bg-white border border-[#E2E8F0] rounded-lg px-4 py-3 flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
              <div>
                <p className="text-xs font-semibold text-[#0F766E] uppercase tracking-wide">
                  Chế độ xem trước Cổng khách hàng
                </p>
                <p className="text-xs text-[#475569] mt-0.5">
                  Kiểm tra giao diện xem PDF, xác thực OTP, từ chối ký và đề nghị gửi lại trên cùng component dùng chung.
                </p>
              </div>
              <select
                aria-label="Chọn kịch bản Cổng khách hàng mẫu"
                value={scenarioKey}
                onChange={(e) => setScenarioKey(e.target.value)}
                className="h-9 px-3 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
              >
                {previewScenarios.map((item) => (
                  <option key={item.key} value={item.key}>
                    {item.label}
                  </option>
                ))}
              </select>
            </div>
          )}

          <EsignWorkspace
            session={session}
            actorMode="customer"
            currentSignerEmail={isPreview ? null : account?.email}
            linkTokenValid={linkTokenValid}
            verificationMode="otp"
            pdfUrl={pdfUrl}
            pdfLoading={pdfLoading}
            pdfError={pdfError}
            onRetryPdf={isPreview ? null : () => loadPdfFromServer(sessionId)}
            loading={loading}
            error={error}
            submitting={submitting}
            refreshing={refreshing}
            awaitingCallback={awaitingCallback}
            actionFeedback={actionFeedback}
            otpSent={otpSent}
            otpCooldownSeconds={otpCooldownSeconds}
            otpSending={otpSending}
            onRequestOtp={handleRequestOtp}
            onConfirmSign={handleConfirmSign}
            onDecline={handleDecline}
            onRequestResend={handleRequestResend}
            onRefresh={
              isPreview
                ? () => setAwaitingCallback(false)
                : () => loadLiveSession({ silent: true })
            }
            onBack={authenticated ? () => navigate('/cong-khach-hang') : null}
          />
        </div>
      )}
    </CustomerPortalLayout>
  );
}
