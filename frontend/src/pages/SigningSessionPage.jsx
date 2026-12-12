import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router';
import { EsignWorkspace, cloneSigningSession, useSigningPdfBlob } from '../components/signing';
import { ESIGN_SESSION_STATUSES, SIGN_ROUND_STATUSES } from '../data/signingStatus';
import useAuthUser from '../hooks/useAuthUser';
import { PERMISSIONS, hasPermission } from '../services/permissions';
import {
  DEMO_SIGNING_SCENARIOS,
  PREVIEW_DIRECTOR_USER_ID,
  declineDirectorSign,
  fetchInternalSigningPdfBlobUrl,
  fetchInternalSigningSession,
  getDemoScenarioByKey,
  initiateDirectorSign,
} from '../services/signingApi';
import {
  createSamplePdfBlobUrl,
  shouldClearAwaitingCallback,
} from '../services/signingHelpers';

/**
 * Màn hình Trình xem & Ký điện tử PDF nội bộ dành cho Ban Giám đốc và nhân sự có quyền xem Phiên ký.
 * - Đường dẫn thực tế: /ky-dien-tu/:sessionId (kết nối API TASK-67)
 * - Đường dẫn xem trước giao diện: /ky-dien-tu/xem-truoc
 */
export default function SigningSessionPage({ previewMode = false }) {
  const navigate = useNavigate();
  const { sessionId } = useParams();
  const { user } = useAuthUser();

  const isPreview = previewMode || !sessionId || sessionId === 'xem-truoc';
  const liveActorMode = hasPermission(user, PERMISSIONS.ApprovalApprove) ? 'director' : 'viewer';

  const [scenarioKey, setScenarioKey] = useState(DEMO_SIGNING_SCENARIOS[0].key);
  const [previewActorMode, setPreviewActorMode] = useState('director');

  const [session, setSession] = useState(() =>
    isPreview ? cloneSigningSession(getDemoScenarioByKey(DEMO_SIGNING_SCENARIOS[0].key).session) : null,
  );
  const [loading, setLoading] = useState(!isPreview);
  const [error, setError] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [refreshing, setRefreshing] = useState(false);
  const [awaitingCallback, setAwaitingCallback] = useState(false);
  const [pendingSigningUrl, setPendingSigningUrl] = useState(null);
  const [actionFeedback, setActionFeedback] = useState(null);

  const actionInFlightRef = useRef(false);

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
  } = useSigningPdfBlob(fetchInternalSigningPdfBlobUrl);

  const loadLiveSession = useCallback(
    async ({ silent = false } = {}) => {
      if (!sessionId || isPreview) return;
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
        const loaded = await fetchInternalSigningSession(sessionId, { signal: controller.signal });
        if (controller.signal.aborted || !isMountedRef.current) return;
        setSession(loaded);
        if (
          shouldClearAwaitingCallback(loaded, {
            actorMode: liveActorMode,
            currentUserId: user?.id,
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
      activeControllerRef,
      isMountedRef,
      isPreview,
      liveActorMode,
      loadPdfFromServer,
      replacePdfBlobUrl,
      sessionId,
      user?.id,
    ],
  );

  // Chế độ xem trước: tạo PDF Blob hợp lệ tại bộ nhớ cho kịch bản đang chọn
  useEffect(() => {
    if (!isPreview) return undefined;
    abortInFlightRequests();
    clearCallbackTimer();

    const scenario = getDemoScenarioByKey(scenarioKey);
    const cloned = cloneSigningSession(scenario.session);
    setSession(cloned);
    setPreviewActorMode(scenario.defaultActorMode === 'customer' ? 'viewer' : 'director');
    setLoading(false);
    setError(null);
    setPdfError(null);
    setAwaitingCallback(false);
    setPendingSigningUrl(null);
    setActionFeedback(null);

    const sampleUrl = createSamplePdfBlobUrl(cloned);
    replacePdfBlobUrl(sampleUrl);

    return () => clearCallbackTimer();
  }, [abortInFlightRequests, clearCallbackTimer, isPreview, replacePdfBlobUrl, scenarioKey, setPdfError]);

  // Chế độ thực tế: xóa trạng thái phiên cũ khi đổi sessionId rồi tải Phiên ký + PDF mới
  useEffect(() => {
    if (isPreview) return undefined;
    setSession(null);
    replacePdfBlobUrl(null);
    setError(null);
    setPdfError(null);
    setAwaitingCallback(false);
    setPendingSigningUrl(null);
    setActionFeedback(null);
    loadLiveSession({ silent: false });
    return () => abortInFlightRequests();
  }, [abortInFlightRequests, isPreview, loadLiveSession, replacePdfBlobUrl, sessionId, setPdfError]);

  const handleCancelAwaiting = () => {
    clearCallbackTimer();
    setAwaitingCallback(false);
    setPendingSigningUrl(null);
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
        let completedAllRounds = false;
        setSession((prev) => {
          if (!prev) return prev;
          const nowIso = new Date().toISOString();
          const updatedRounds = prev.signRounds.map((round) => {
            if (round.status === SIGN_ROUND_STATUSES.Waiting && round.party === 'Director') {
              return {
                ...round,
                status: SIGN_ROUND_STATUSES.Signed,
                signedAtUtc: nowIso,
                signatureProviderRef: `SIG-ABC-${String(Date.now()).slice(-6)}`,
              };
            }
            return round;
          });
          const nextPendingIdx = updatedRounds.findIndex((r) => r.status === SIGN_ROUND_STATUSES.Pending);
          if (nextPendingIdx !== -1) {
            updatedRounds[nextPendingIdx] = {
              ...updatedRounds[nextPendingIdx],
              status: SIGN_ROUND_STATUSES.Waiting,
            };
          }
          const allSigned = updatedRounds.every((r) => r.status === SIGN_ROUND_STATUSES.Signed);
          completedAllRounds = allSigned;
          return {
            ...prev,
            status: allSigned ? ESIGN_SESSION_STATUSES.Completed : ESIGN_SESSION_STATUSES.InProgress,
            documentStatus:
              allSigned && prev.documentType === 'PaymentSheet' ? 'SigningComplete' : prev.documentStatus,
            completedAtUtc: allSigned ? nowIso : prev.completedAtUtc,
            signRounds: updatedRounds,
          };
        });
        setAwaitingCallback(false);
        setActionFeedback({
          type: 'success',
          title: 'Đã ghi nhận chữ ký điện tử của Ban Giám đốc',
          message: completedAllRounds
            ? 'Tất cả Lượt ký đã hoàn tất và thời điểm ký đã được lưu.'
            : 'Lượt ký đã được xác nhận và lưu thời điểm ký. Hệ thống đã tự động mở lượt ký tiếp theo cho Khách hàng.',
        });
      }, 900);
      return;
    }

    try {
      const response = await initiateDirectorSign(sessionId, payload);
      const safeSigningUrl =
        response?.signingUrl && /^https?:\/\//i.test(String(response.signingUrl).trim())
          ? String(response.signingUrl).trim()
          : null;
      setPendingSigningUrl(safeSigningUrl);

      let popupBlocked = false;
      if (safeSigningUrl) {
        const popup = window.open(safeSigningUrl, '_blank', 'noopener,noreferrer');
        popupBlocked = !popup;
      }

      setAwaitingCallback(true);
      setActionFeedback({
        type: popupBlocked ? 'warning' : 'info',
        title: 'Đã gửi yêu cầu ký điện tử',
        message: popupBlocked
          ? 'Trình duyệt vừa chặn cửa sổ bật lên. Vui lòng nhấn "Mở trang Dịch vụ ký điện tử" ở khung bên phải để hoàn tất xác thực, sau đó kiểm tra lại trạng thái.'
          : 'Hoàn tất xác thực tại Dịch vụ ký điện tử, sau đó nhấn "Kiểm tra lại trạng thái" để cập nhật kết quả.',
      });
      await loadLiveSession({ silent: true });
    } catch (err) {
      setActionFeedback({
        type: 'error',
        title: 'Không thể khởi tạo thao tác ký',
        message: err?.message || 'Phiên ký có thể đã thay đổi trạng thái. Vui lòng tải lại để kiểm tra.',
      });
      await loadLiveSession({ silent: true });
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
      setSession((prev) => {
        if (!prev) return prev;
        const isPaymentSheet = prev.documentType === 'PaymentSheet';
        return {
          ...prev,
          status: ESIGN_SESSION_STATUSES.Cancelled,
          documentStatus: isPaymentSheet ? 'RevisionRequested' : prev.documentStatus,
          failureReason: reason,
          signRounds: prev.signRounds.map((round) =>
            round.status === SIGN_ROUND_STATUSES.Waiting
              ? { ...round, status: SIGN_ROUND_STATUSES.Declined, reason }
              : round.status === SIGN_ROUND_STATUSES.Pending
                ? { ...round, status: SIGN_ROUND_STATUSES.Cancelled }
                : round,
          ),
        };
      });
      setActionFeedback({
        type: 'warning',
        title: 'Đã từ chối ký điện tử',
        message:
          session?.documentType === 'PaymentSheet'
            ? 'Phiên ký đã chuyển Hủy ký và Bảng thanh toán đã chuyển về Yêu cầu sửa để Kế toán điều chỉnh.'
            : 'Phiên ký đã chuyển Hủy ký kèm lý do. Kết quả phê duyệt nội bộ của hồ sơ vẫn được giữ nguyên.',
      });
      actionInFlightRef.current = false;
      setSubmitting(false);
      return;
    }

    try {
      await declineDirectorSign(sessionId, { reason });
      setAwaitingCallback(false);
      setPendingSigningUrl(null);
      setActionFeedback({
        type: 'warning',
        title: 'Đã ghi nhận từ chối ký',
        message: 'Phiên ký đã chuyển sang trạng thái Hủy ký và thông báo tới người phụ trách hồ sơ.',
      });
      await loadLiveSession({ silent: true });
    } catch (err) {
      setActionFeedback({
        type: 'error',
        title: 'Không thể từ chối ký',
        message: err?.message || 'Đã xảy ra lỗi khi gửi yêu cầu từ chối ký.',
      });
      throw err;
    } finally {
      actionInFlightRef.current = false;
      if (isMountedRef.current) setSubmitting(false);
    }
  };

  const handleRefresh = () => {
    if (isPreview) {
      clearCallbackTimer();
      setAwaitingCallback(false);
      setPendingSigningUrl(null);
      setActionFeedback({
        type: 'info',
        title: 'Đã cập nhật trạng thái xem trước',
        message: 'Bạn có thể chuyển đổi các kịch bản phía trên để kiểm tra đầy đủ các trạng thái Phiên ký.',
      });
      return;
    }
    loadLiveSession({ silent: true });
  };

  return (
    <div className="space-y-5">
      {isPreview && (
        <div className="bg-white border border-[#E2E8F0] rounded-lg px-4 py-3 flex flex-col lg:flex-row lg:items-center lg:justify-between gap-3">
          <div>
            <p className="text-xs font-semibold text-[#0F766E] uppercase tracking-wide">
              Chế độ xem trước giao diện ký điện tử (Nội bộ)
            </p>
            <p className="text-xs text-[#475569] mt-0.5">
              Dùng dữ liệu và tệp PDF mẫu để kiểm tra các trạng thái Phiên ký, Lượt ký và luồng xác nhận ký của Ban Giám đốc.
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <select
              aria-label="Chọn kịch bản Phiên ký mẫu"
              value={scenarioKey}
              onChange={(e) => setScenarioKey(e.target.value)}
              className="h-9 px-3 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
            >
              {DEMO_SIGNING_SCENARIOS.map((item) => (
                <option key={item.key} value={item.key}>
                  {item.label}
                </option>
              ))}
            </select>

            <select
              aria-label="Chế độ quyền xem thử"
              value={previewActorMode}
              onChange={(e) => setPreviewActorMode(e.target.value)}
              className="h-9 px-3 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
            >
              <option value="director">Góc nhìn: Ban Giám đốc được chỉ định</option>
              <option value="viewer">Góc nhìn: Người xem (không phải người ký)</option>
            </select>
          </div>
        </div>
      )}

      <EsignWorkspace
        session={session}
        actorMode={isPreview ? previewActorMode : liveActorMode}
        currentUserId={isPreview ? PREVIEW_DIRECTOR_USER_ID : user?.id}
        verificationMode="redirect"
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
        onConfirmSign={handleConfirmSign}
        onDecline={handleDecline}
        onRefresh={handleRefresh}
        onCancelAwaiting={handleCancelAwaiting}
        onBack={() => navigate(-1)}
      />
    </div>
  );
}
