import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router';
import { EsignWorkspace } from '../components/signing';
import { ESIGN_SESSION_STATUSES, SIGN_ROUND_STATUSES } from '../data/signingStatus';
import useAuthUser from '../hooks/useAuthUser';
import {
  DEMO_SIGNING_SCENARIOS,
  declineDirectorSign,
  fetchInternalSigningPdfBlobUrl,
  fetchInternalSigningSession,
  getDemoScenarioByKey,
  initiateDirectorSign,
} from '../services/signingApi';
import { createSamplePdfBlobUrl } from '../services/signingHelpers';

function cloneSession(session) {
  return session
    ? { ...session, signRounds: session.signRounds.map((round) => ({ ...round })) }
    : null;
}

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
  const [scenarioKey, setScenarioKey] = useState(DEMO_SIGNING_SCENARIOS[0].key);
  const [previewActorMode, setPreviewActorMode] = useState('director');

  const [session, setSession] = useState(() =>
    isPreview ? cloneSession(getDemoScenarioByKey(DEMO_SIGNING_SCENARIOS[0].key).session) : null,
  );
  const [pdfUrl, setPdfUrl] = useState(null);
  const [loading, setLoading] = useState(!isPreview);
  const [pdfLoading, setPdfLoading] = useState(false);
  const [error, setError] = useState(null);
  const [pdfError, setPdfError] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [refreshing, setRefreshing] = useState(false);
  const [awaitingCallback, setAwaitingCallback] = useState(false);
  const [actionFeedback, setActionFeedback] = useState(null);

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

  const loadPdfFromServer = useCallback(
    async (targetSessionId, signal) => {
      setPdfLoading(true);
      setPdfError(null);
      try {
        const nextUrl = await fetchInternalSigningPdfBlobUrl(targetSessionId, { signal });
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
    [replacePdfBlobUrl],
  );

  const loadLiveSession = useCallback(
    async ({ silent = false, signal } = {}) => {
      if (!sessionId || isPreview) return;
      if (silent) {
        setRefreshing(true);
      } else {
        setLoading(true);
      }
      setError(null);
      try {
        const loaded = await fetchInternalSigningSession(sessionId, { signal });
        if (signal?.aborted) return;
        setSession(loaded);
        if (loaded?.status && loaded.status !== ESIGN_SESSION_STATUSES.InProgress) {
          setAwaitingCallback(false);
        }
        await loadPdfFromServer(sessionId, signal);
      } catch (err) {
        if (signal?.aborted) return;
        setError(err);
        if (!silent) setSession(null);
      } finally {
        if (!signal?.aborted) {
          setLoading(false);
          setRefreshing(false);
        }
      }
    },
    [isPreview, loadPdfFromServer, sessionId],
  );

  // Chế độ xem trước: tạo PDF Blob hợp lệ tại bộ nhớ cho kịch bản đang chọn
  useEffect(() => {
    if (!isPreview) return undefined;
    const scenario = getDemoScenarioByKey(scenarioKey);
    const cloned = cloneSession(scenario.session);
    setSession(cloned);
    setPreviewActorMode(scenario.defaultActorMode === 'customer' ? 'viewer' : 'director');
    setError(null);
    setPdfError(null);
    setAwaitingCallback(false);
    setActionFeedback(null);

    const sampleUrl = createSamplePdfBlobUrl(cloned);
    replacePdfBlobUrl(sampleUrl);
    return undefined;
  }, [isPreview, replacePdfBlobUrl, scenarioKey]);

  // Chế độ thực tế: tải dữ liệu Phiên ký + tệp PDF có xác thực
  useEffect(() => {
    if (isPreview) return undefined;
    const controller = new AbortController();
    loadLiveSession({ silent: false, signal: controller.signal });
    return () => controller.abort();
  }, [isPreview, loadLiveSession]);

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
          return {
            ...prev,
            status: allSigned ? ESIGN_SESSION_STATUSES.Completed : ESIGN_SESSION_STATUSES.InProgress,
            documentStatus:
              allSigned && prev.documentType === 'PaymentSheet' ? 'SignedCompleted' : prev.documentStatus,
            completedAtUtc: allSigned ? nowIso : prev.completedAtUtc,
            signRounds: updatedRounds,
          };
        });
        setAwaitingCallback(false);
        setActionFeedback({
          type: 'success',
          title: 'Đã ghi nhận chữ ký điện tử của Ban Giám đốc',
          message: 'Lượt ký đã được xác nhận và lưu thời điểm ký. Hệ thống đã tự động mở lượt ký tiếp theo cho Khách hàng.',
        });
      }, 900);
      return;
    }

    try {
      const response = await initiateDirectorSign(sessionId, payload);
      if (response?.signingUrl && /^https?:\/\//i.test(response.signingUrl)) {
        window.open(response.signingUrl, '_blank', 'noopener,noreferrer');
      }
      setAwaitingCallback(true);
      setActionFeedback({
        type: 'info',
        title: 'Đã gửi yêu cầu ký điện tử',
        message: 'Hoàn tất xác thực tại Dịch vụ ký điện tử, sau đó nhấn "Kiểm tra lại trạng thái" để cập nhật kết quả.',
      });
    } catch (err) {
      setActionFeedback({
        type: 'error',
        title: 'Không thể khởi tạo thao tác ký',
        message: err?.message || 'Phiên ký có thể đã thay đổi trạng thái. Vui lòng tải lại để kiểm tra.',
      });
      await loadLiveSession({ silent: true });
    } finally {
      setSubmitting(false);
    }
  };

  const handleDecline = async ({ reason }) => {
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
      setSubmitting(false);
      return;
    }

    try {
      await declineDirectorSign(sessionId, { reason });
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
      setSubmitting(false);
    }
  };

  const handleRefresh = () => {
    if (isPreview) {
      setAwaitingCallback(false);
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
        actorMode={isPreview ? previewActorMode : 'director'}
        currentUserId={isPreview ? null : user?.id}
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
        actionFeedback={actionFeedback}
        onConfirmSign={handleConfirmSign}
        onDecline={handleDecline}
        onRefresh={handleRefresh}
        onBack={() => navigate(-1)}
      />
    </div>
  );
}
