import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate, useParams } from 'react-router';
import { LogIn } from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import { EsignWorkspace, cloneSigningSession, useSigningPdfBlob } from '../../components/signing';
import AlertBanner from '../../components/ui/AlertBanner';
import Button from '../../components/ui/Button';
import { ESIGN_SESSION_STATUSES, SIGN_ROUND_STATUSES } from '../../data/signingStatus';
import { getCustomerAccount, isCustomerAuthenticated } from '../../services/customerApi';
import {
  DEMO_SIGNING_SCENARIOS,
  PREVIEW_CUSTOMER_EMAIL,
  declineCustomerSign,
  fetchCustomerSigningPdfBlobUrl,
  fetchCustomerSigningSession,
  getDemoScenarioByKey,
  requestCustomerResend,
  requestCustomerSigningOtp,
  submitCustomerSign,
} from '../../services/signingApi';
import {
  createSamplePdfBlobUrl,
  shouldClearAwaitingCallback,
} from '../../services/signingHelpers';

const CUSTOMER_PREVIEW_KEYS = ['customer_ready', 'director_ready', 'completed', 'failed', 'cancelled'];
const LINK_TOKEN_STORAGE_PREFIX = 'qtkd.signingLinkToken.';

function getLinkTokenStorageKey(sessionId) {
  return sessionId && sessionId !== 'xem-truoc' ? `${LINK_TOKEN_STORAGE_PREFIX}${sessionId}` : null;
}

function readTokenFromLocation(search, hash) {
  const searchParams = new URLSearchParams(search || '');
  const queryToken = searchParams.get('token');
  if (queryToken) return queryToken;
  const hashParams = new URLSearchParams(String(hash || '').replace(/^#/, ''));
  return hashParams.get('token') || null;
}

function readStoredSigningToken(sessionId) {
  const key = getLinkTokenStorageKey(sessionId);
  if (!key) return null;
  try {
    return sessionStorage.getItem(key) || null;
  } catch {
    return null;
  }
}

function persistSigningToken(sessionId, token) {
  const key = getLinkTokenStorageKey(sessionId);
  if (!key) return;
  try {
    if (token) {
      sessionStorage.setItem(key, token);
    } else {
      sessionStorage.removeItem(key);
    }
  } catch {
    // Bỏ qua nếu sessionStorage bị khóa trong chế độ duyệt riêng tư nghiêm ngặt
  }
}

function resolveInitialSigningToken(sessionId, search, hash) {
  const urlToken = readTokenFromLocation(search, hash);
  if (urlToken) {
    persistSigningToken(sessionId, urlToken);
    return urlToken;
  }
  return readStoredSigningToken(sessionId);
}

/**
 * Màn hình Khách hàng xem PDF và ký điện tử từ xa trên Cổng khách hàng hoặc qua liên kết ký an toàn.
 * Dùng chung hoàn toàn component EsignWorkspace với màn hình nội bộ (TASK-65 -> TASK-68).
 */
export default function CustomerSigningPage({ previewMode = false }) {
  const navigate = useNavigate();
  const location = useLocation();
  const { sessionId } = useParams();

  const [linkToken, setLinkToken] = useState(() =>
    resolveInitialSigningToken(sessionId, location.search, location.hash),
  );

  const isPreview = previewMode || !sessionId || sessionId === 'xem-truoc';
  const account = getCustomerAccount();
  const authenticated = isCustomerAuthenticated();
  const requiresLogin = !isPreview && !linkToken && !authenticated;

  const [scenarioKey, setScenarioKey] = useState('customer_ready');
  const [session, setSession] = useState(() =>
    isPreview ? cloneSigningSession(getDemoScenarioByKey('customer_ready').session) : null,
  );
  const [loading, setLoading] = useState(!isPreview && !requiresLogin);
  const [error, setError] = useState(null);
  const [linkTokenValid, setLinkTokenValid] = useState(true);

  const [submitting, setSubmitting] = useState(false);
  const [refreshing, setRefreshing] = useState(false);
  const [awaitingCallback, setAwaitingCallback] = useState(false);
  const [pendingSigningUrl, setPendingSigningUrl] = useState(null);
  const [actionFeedback, setActionFeedback] = useState(null);

  const [otpSent, setOtpSent] = useState(false);
  const [otpSending, setOtpSending] = useState(false);
  const [otpCooldownSeconds, setOtpCooldownSeconds] = useState(0);

  const actionInFlightRef = useRef(false);
  const otpInFlightRef = useRef(false);

  const fetchPdfWithCurrentToken = useCallback(
    (targetSessionId, { signal } = {}) =>
      fetchCustomerSigningPdfBlobUrl(targetSessionId, { linkToken, signal }),
    [linkToken],
  );

  const {
    pdfUrl,
    pdfLoading,
    pdfError,
    setPdfError,
    replacePdfBlobUrl,
    loadPdfFromServer,
    abortInFlightRequests,
    clearCallbackTimer,
    callbackTimerRef,
    activeControllerRef,
    isMountedRef,
  } = useSigningPdfBlob(fetchPdfWithCurrentToken);

  // Tách token khỏi thanh địa chỉ ngay khi vào trang để tránh lộ qua lịch sử/Referer
  useEffect(() => {
    const urlToken = readTokenFromLocation(location.search, location.hash);
    if (!urlToken) {
      setLinkToken(readStoredSigningToken(sessionId));
      return;
    }

    persistSigningToken(sessionId, urlToken);
    setLinkToken(urlToken);

    const nextSearch = new URLSearchParams(location.search);
    nextSearch.delete('token');
    const nextHash = new URLSearchParams(String(location.hash || '').replace(/^#/, ''));
    nextHash.delete('token');
    const searchStr = nextSearch.toString();
    const hashStr = nextHash.toString();

    navigate(
      {
        pathname: location.pathname,
        search: searchStr ? `?${searchStr}` : '',
        hash: hashStr ? `#${hashStr}` : '',
      },
      { replace: true },
    );
  }, [location.hash, location.pathname, location.search, navigate, sessionId]);

  useEffect(() => {
    if (otpCooldownSeconds <= 0) return undefined;
    const timer = setInterval(() => {
      setOtpCooldownSeconds((prev) => (prev <= 1 ? 0 : prev - 1));
    }, 1000);
    return () => clearInterval(timer);
  }, [otpCooldownSeconds]);

  const handleLinkTokenRejection = useCallback(
    (err) => {
      if (linkToken && (err?.status === 401 || err?.status === 403 || err?.status === 410)) {
        persistSigningToken(sessionId, null);
        setLinkTokenValid(false);
        return true;
      }
      return false;
    },
    [linkToken, sessionId],
  );

  const loadLiveSession = useCallback(
    async ({ silent = false } = {}) => {
      if (!sessionId || isPreview || requiresLogin) return;
      abortInFlightRequests();
      const controller = new AbortController();
      activeControllerRef.current = controller;

      if (silent) {
        setRefreshing(true);
      } else {
        setLoading(true);
      }
      setError(null);

      try {
        const loaded = await fetchCustomerSigningSession(sessionId, {
          linkToken,
          signal: controller.signal,
        });
        if (controller.signal.aborted || !isMountedRef.current) return;
        setLinkTokenValid(true);
        setSession(loaded);
        if (
          shouldClearAwaitingCallback(loaded, {
            actorMode: 'customer',
            currentSignerEmail: account?.email,
            linkTokenValid: true,
            usingLinkToken: Boolean(linkToken),
          })
        ) {
          setAwaitingCallback(false);
          setPendingSigningUrl(null);
        }
        if (loaded.status !== ESIGN_SESSION_STATUSES.PendingSend && !loaded.isDocumentRevoked) {
          await loadPdfFromServer(sessionId, controller.signal);
        } else {
          replacePdfBlobUrl(null);
        }
      } catch (err) {
        if (controller.signal.aborted || !isMountedRef.current) return;
        handleLinkTokenRejection(err);
        setError(err);
        if (!silent) {
          setSession(null);
          replacePdfBlobUrl(null);
        }
      } finally {
        if (!controller.signal.aborted && isMountedRef.current) {
          setLoading(false);
          setRefreshing(false);
        }
      }
    },
    [
      abortInFlightRequests,
      account?.email,
      activeControllerRef,
      handleLinkTokenRejection,
      isMountedRef,
      isPreview,
      linkToken,
      loadPdfFromServer,
      replacePdfBlobUrl,
      requiresLogin,
      sessionId,
    ],
  );

  useEffect(() => {
    if (!isPreview) return undefined;
    abortInFlightRequests();
    clearCallbackTimer();

    const scenario = getDemoScenarioByKey(scenarioKey);
    const cloned = cloneSigningSession(scenario.session);
    setSession(cloned);
    setLoading(false);
    setError(null);
    setPdfError(null);
    setLinkTokenValid(true);
    setAwaitingCallback(false);
    setPendingSigningUrl(null);
    setActionFeedback(null);
    setOtpSent(false);
    setOtpCooldownSeconds(0);

    const sampleUrl = createSamplePdfBlobUrl(cloned);
    replacePdfBlobUrl(sampleUrl);

    return () => clearCallbackTimer();
  }, [abortInFlightRequests, clearCallbackTimer, isPreview, replacePdfBlobUrl, scenarioKey, setPdfError]);

  useEffect(() => {
    if (isPreview || requiresLogin) return undefined;
    setSession(null);
    replacePdfBlobUrl(null);
    setError(null);
    setPdfError(null);
    setLinkTokenValid(true);
    setAwaitingCallback(false);
    setPendingSigningUrl(null);
    setActionFeedback(null);
    setOtpSent(false);
    setOtpCooldownSeconds(0);
    loadLiveSession({ silent: false });
    return () => abortInFlightRequests();
  }, [abortInFlightRequests, isPreview, linkToken, loadLiveSession, replacePdfBlobUrl, requiresLogin, sessionId, setPdfError]);

  const handleCancelAwaiting = () => {
    clearCallbackTimer();
    setAwaitingCallback(false);
    setPendingSigningUrl(null);
  };

  const handleRequestOtp = async () => {
    if (otpInFlightRef.current) return;
    otpInFlightRef.current = true;
    setOtpSending(true);
    setActionFeedback(null);

    if (isPreview) {
      otpInFlightRef.current = false;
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
      const otpRes = await requestCustomerSigningOtp(sessionId, { linkToken });
      setOtpSent(true);
      setOtpCooldownSeconds(Number(otpRes?.cooldownSeconds) > 0 ? Number(otpRes.cooldownSeconds) : 60);
      setActionFeedback({
        type: 'info',
        title: 'Đã gửi mã xác thực OTP',
        message: otpRes?.devOtpCode
          ? `Mã OTP đã được gửi tới ${otpRes.maskedRecipient || 'người ký'}. (Môi trường phát triển — mã OTP thử nghiệm: ${otpRes.devOtpCode})`
          : `Mã OTP đã được gửi tới ${otpRes?.maskedRecipient || 'kênh xác thực đã đăng ký'}. Mã có hiệu lực trong 5 phút.`,
      });
    } catch (err) {
      handleLinkTokenRejection(err);
      setActionFeedback({
        type: 'error',
        title: 'Không thể gửi mã OTP',
        message: err?.message || 'Vui lòng thử lại sau ít phút.',
      });
    } finally {
      otpInFlightRef.current = false;
      if (isMountedRef.current) setOtpSending(false);
    }
  };

  const handleConfirmSign = async (payload) => {
    if (actionInFlightRef.current) return;
    actionInFlightRef.current = true;
    setSubmitting(true);
    setActionFeedback(null);

    if (isPreview) {
      actionInFlightRef.current = false;
      setSubmitting(false);
      setAwaitingCallback(true);
      clearCallbackTimer();
      callbackTimerRef.current = setTimeout(() => {
        if (!isMountedRef.current) return;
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
      const response = await submitCustomerSign(
        sessionId,
        { ...payload, hasReviewedDocument: true },
        { linkToken },
      );
      const safeSigningUrl =
        response?.signingUrl && /^https?:\/\//i.test(String(response.signingUrl).trim())
          ? String(response.signingUrl).trim()
          : null;
      setPendingSigningUrl(safeSigningUrl);
      if (safeSigningUrl) {
        window.open(safeSigningUrl, '_blank', 'noopener,noreferrer');
      }
      const completedImmediately =
        response?.awaitingCallback === false
        || response?.status === 'Signed'
        || response?.status === ESIGN_SESSION_STATUSES.Completed;

      if (completedImmediately) {
        setAwaitingCallback(false);
        setActionFeedback({
          type: 'success',
          title: 'Ký điện tử thành công',
          message: 'Chữ ký điện tử của quý khách đã được xác thực và ghi nhận cùng thời điểm ký.',
        });
      } else {
        setAwaitingCallback(true);
        setActionFeedback({
          type: 'info',
          title: 'Đã gửi xác nhận ký điện tử',
          message: 'Hệ thống đang chờ Dịch vụ ký điện tử xác nhận kết quả ký cuối cùng.',
        });
      }
      await loadLiveSession({ silent: true });
    } catch (err) {
      const rejected = handleLinkTokenRejection(err);
      setActionFeedback({
        type: 'error',
        title: 'Xác thực hoặc ký điện tử chưa thành công',
        message: rejected
          ? 'Liên kết ký không còn hiệu lực. Vui lòng đăng nhập Cổng khách hàng để tiếp tục.'
          : err?.message || 'Vui lòng kiểm tra mã OTP và thử lại hoặc liên hệ bộ phận phụ trách.',
      });
    } finally {
      actionInFlightRef.current = false;
      if (isMountedRef.current) setSubmitting(false);
    }
  };

  const handleDecline = async ({ reason }) => {
    if (actionInFlightRef.current) return;
    actionInFlightRef.current = true;
    setSubmitting(true);
    setActionFeedback(null);

    if (isPreview) {
      setSession((prev) =>
        prev
          ? {
              ...prev,
              status: ESIGN_SESSION_STATUSES.Cancelled,
              failureReason: reason,
              signRounds: prev.signRounds.map((round) => {
                if (round.status === SIGN_ROUND_STATUSES.Waiting) {
                  return { ...round, status: SIGN_ROUND_STATUSES.Declined, reason };
                }
                if (round.status === SIGN_ROUND_STATUSES.Pending) {
                  return { ...round, status: SIGN_ROUND_STATUSES.Cancelled };
                }
                return round;
              }),
            }
          : prev,
      );
      setActionFeedback({
        type: 'warning',
        title: 'Đã ghi nhận từ chối ký',
        message: 'Lý do từ chối đã được chuyển tới bộ phận phụ trách. Kết quả phê duyệt nội bộ của hồ sơ không bị ảnh hưởng.',
      });
      actionInFlightRef.current = false;
      setSubmitting(false);
      return;
    }

    try {
      await declineCustomerSign(sessionId, { reason }, { linkToken });
      setAwaitingCallback(false);
      setPendingSigningUrl(null);
      setActionFeedback({
        type: 'warning',
        title: 'Đã ghi nhận từ chối ký',
        message: 'Phiên ký đã chuyển Hủy ký và gửi thông báo tới bộ phận phụ trách.',
      });
      await loadLiveSession({ silent: true });
    } catch (err) {
      handleLinkTokenRejection(err);
      setActionFeedback({
        type: 'error',
        title: 'Không thể gửi yêu cầu từ chối ký',
        message: err?.message || 'Đã xảy ra lỗi, vui lòng thử lại.',
      });
      throw err;
    } finally {
      actionInFlightRef.current = false;
      if (isMountedRef.current) setSubmitting(false);
    }
  };

  const handleRequestResend = async ({ reason }) => {
    if (actionInFlightRef.current) return;
    actionInFlightRef.current = true;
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
      actionInFlightRef.current = false;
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
      handleLinkTokenRejection(err);
      setActionFeedback({
        type: 'error',
        title: 'Không thể gửi đề nghị gửi lại',
        message: err?.message || 'Đã xảy ra lỗi khi gửi đề nghị.',
      });
      throw err;
    } finally {
      actionInFlightRef.current = false;
      if (isMountedRef.current) setSubmitting(false);
    }
  };

  const previewScenarios = DEMO_SIGNING_SCENARIOS.filter((item) =>
    CUSTOMER_PREVIEW_KEYS.includes(item.key),
  );

  const hasInvalidLinkError = Boolean(!isPreview && linkToken && !linkTokenValid && !session);
  const loginRedirectTarget = encodeURIComponent(location.pathname);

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
              onClick={() => navigate(`/cong-khach-hang/dang-nhap?redirect=${loginRedirectTarget}`)}
            >
              Đăng nhập Cổng khách hàng
            </Button>
          </div>
        </AlertBanner>
      ) : hasInvalidLinkError ? (
        <AlertBanner
          type="error"
          title="Liên kết ký không hợp lệ hoặc đã hết hiệu lực"
          message="Vui lòng đăng nhập Cổng khách hàng để xác minh quyền truy cập Phiên ký hoặc gửi đề nghị gửi lại phiên ký cho bộ phận phụ trách."
        >
          <div className="mt-3">
            <Button
              variant="primary"
              size="sm"
              icon={LogIn}
              onClick={() => navigate(`/cong-khach-hang/dang-nhap?redirect=${loginRedirectTarget}`)}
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
            currentSignerEmail={isPreview ? PREVIEW_CUSTOMER_EMAIL : account?.email}
            linkTokenValid={linkTokenValid}
            usingLinkToken={Boolean(linkToken)}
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
            pendingSigningUrl={pendingSigningUrl}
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
                ? () => {
                    clearCallbackTimer();
                    setAwaitingCallback(false);
                    setPendingSigningUrl(null);
                  }
                : () => loadLiveSession({ silent: true })
            }
            onCancelAwaiting={handleCancelAwaiting}
            onBack={authenticated ? () => navigate('/cong-khach-hang') : null}
          />
        </div>
      )}
    </CustomerPortalLayout>
  );
}
