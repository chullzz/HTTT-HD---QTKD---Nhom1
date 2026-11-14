import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router';
import { ArrowLeft, Ban, CheckCircle2, Circle, Clock, Download, FileEdit, FileText, RefreshCw } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import Card from '../ui/Card';
import ReasonModal from './ReasonModal';
import { apiDownload } from '../../services/api';
import { APPROVAL_DECISIONS, decideApprovalInstance, getApprovalInstance } from '../../services/approvals';

const ROUND_STATUS_LABELS = {
  Running: 'Đang chạy',
  Approved: 'Đã duyệt',
  RevisionRequested: 'Yêu cầu sửa',
  Rejected: 'Từ chối',
};

const STEP_STATUS_LABELS = {
  Pending: 'Chưa tới',
  InProgress: 'Đang xử lý',
  Completed: 'Đã xong',
};

const ACTION_LABELS = {
  Approve: 'Đồng ý',
  RequestRevision: 'Yêu cầu sửa',
  Reject: 'Từ chối',
};

function formatDateTime(iso) {
  const date = new Date(iso);
  const pad = (n) => String(n).padStart(2, '0');
  return `${pad(date.getDate())}/${pad(date.getMonth() + 1)}/${date.getFullYear()} · ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

function formatSize(bytes) {
  return bytes >= 1024 * 1024 ? `${(bytes / (1024 * 1024)).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;
}

function StepIcon({ status }) {
  if (status === 'Completed') return <CheckCircle2 size={18} className="text-[#16A34A] shrink-0 mt-0.5" />;
  if (status === 'InProgress') return <Clock size={18} className="text-[#D97706] shrink-0 mt-0.5" />;
  return <Circle size={18} className="text-[#CBD5E1] shrink-0 mt-0.5" />;
}

function RoundSteps({ round }) {
  return (
    <ol className="space-y-3">
      {round.steps.map((step) => (
        <li key={step.orderNo} className="flex gap-3 text-xs">
          <StepIcon status={step.status} />
          <div className="min-w-0">
            <p className="font-semibold text-[#0F172A]">
              Bước {step.orderNo}: {step.name} · {STEP_STATUS_LABELS[step.status] ?? step.status}
            </p>
            {step.status === 'Completed' ? (
              <>
                <p className="text-[#475569] mt-0.5">
                  {step.completedByName} · {ACTION_LABELS[step.action] ?? step.action} · {formatDateTime(step.completedAtUtc)}
                </p>
                {step.reason && <p className="text-[#0F172A] mt-1 whitespace-pre-wrap">Ý kiến: {step.reason}</p>}
              </>
            ) : (
              step.approverNames.length > 0 && <p className="text-[#475569] mt-0.5">Người duyệt: {step.approverNames.join(', ')}</p>
            )}
          </div>
        </li>
      ))}
    </ol>
  );
}

export default function ApprovalInstanceReview({ instanceId }) {
  const navigate = useNavigate();
  const [loadedDetail, setDetail] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [downloadError, setDownloadError] = useState(null);
  const [actionError, setActionError] = useState(null);
  const [actionMessage, setActionMessage] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [reasonModal, setReasonModal] = useState({ isOpen: false, actionType: 'revision' });
  const loadVersion = useRef(0);
  const actionVersion = useRef(0);
  const actionPending = useRef(false);
  const detail = loadedDetail?.instanceId === instanceId ? loadedDetail : null;

  const load = useCallback(async () => {
    // Phản hồi của lần tải cũ không được thay nội dung hoặc quyền xử lý đang hiển thị.
    const version = ++loadVersion.current;
    setLoading(true);
    setError(null);
    setDetail(null);
    try {
      const result = await getApprovalInstance(instanceId);
      if (version === loadVersion.current) setDetail(result);
    } catch (err) {
      if (version === loadVersion.current) setError(err);
    } finally {
      if (version === loadVersion.current) setLoading(false);
    }
  }, [instanceId]);

  useEffect(() => {
    const resetAndLoad = () => {
      ++actionVersion.current;
      actionPending.current = false;
      setSubmitting(false);
      setActionError(null);
      setActionMessage(null);
      setDownloadError(null);
      setReasonModal({ isOpen: false, actionType: 'revision' });
      void load();
    };
    resetAndLoad();
    window.addEventListener('dev-user-changed', resetAndLoad);
    return () => {
      ++loadVersion.current;
      ++actionVersion.current;
      window.removeEventListener('dev-user-changed', resetAndLoad);
    };
  }, [load]);

  const decide = async (decision, reason = null) => {
    if (!detail?.isActionable || loading || actionPending.current) return;
    // Đổi Hồ sơ hoặc Người dùng trong khi gửi quyết định thì bỏ qua phản hồi của ngữ cảnh cũ.
    const version = ++actionVersion.current;
    actionPending.current = true;
    setSubmitting(true);
    setActionError(null);
    setActionMessage(null);
    try {
      await decideApprovalInstance(detail.instanceId, decision, reason);
      if (version !== actionVersion.current) return;
      setActionMessage(
        decision === APPROVAL_DECISIONS.approve
          ? 'Đã ghi nhận Đồng ý. Trạng thái Lượt duyệt và Hồ sơ đã cập nhật.'
          : decision === APPROVAL_DECISIONS.revision
            ? 'Đã gửi Yêu cầu sửa kèm lý do. Hồ sơ trở về Người phụ trách.'
            : 'Đã Từ chối hồ sơ. Hồ sơ kết thúc và không gửi duyệt lại được.'
      );
      await load();
    } catch (err) {
      if (version !== actionVersion.current) return;
      setActionError(err.message);
      if (err.status === 409 || err.status === 403) await load();
    } finally {
      if (version === actionVersion.current) {
        actionPending.current = false;
        setSubmitting(false);
      }
    }
  };

  const download = async (attachment) => {
    setDownloadError(null);
    try {
      await apiDownload(`/api/v1/approvals/${instanceId}/attachments/${attachment.id}`, attachment.fileName);
    } catch (err) {
      setDownloadError(`Không tải được tệp ${attachment.fileName}: ${err.message}`);
    }
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h1 className="text-xl sm:text-2xl font-bold font-heading text-[#0F172A]">
            {detail ? `${detail.documentCode} · ${detail.documentName}` : 'Chi tiết hồ sơ'}
          </h1>
          {detail && (
            <p className="text-xs text-[#475569] mt-1">
              {detail.documentTypeName} · Gửi bởi {detail.currentRound.submittedByName} · {formatDateTime(detail.currentRound.submittedAtUtc)}
            </p>
          )}
        </div>
        <div className="flex gap-2">
          <Button variant="secondary" size="sm" icon={ArrowLeft} onClick={() => navigate('/ho-so-cho-duyet')}>
            Danh sách
          </Button>
          <Button variant="secondary" size="sm" icon={RefreshCw} onClick={load} disabled={loading}>
            Làm mới
          </Button>
        </div>
      </div>

      {loading && !detail && <p className="text-xs text-[#64748B]">Đang tải hồ sơ...</p>}
      {actionError && <AlertBanner type="error" title="Không thực hiện được thao tác" message={actionError} />}
      {actionMessage && <AlertBanner type="success" title="Thao tác thành công" message={actionMessage} />}

      {error && (
        <AlertBanner
          type="error"
          title={error.status === 403 ? 'Không có quyền xem' : error.status === 404 ? 'Không tìm thấy hồ sơ' : 'Không tải được hồ sơ'}
          message={error.message}
        />
      )}

      {detail && (
        <>
          {detail.isActionable ? (
            <Card title="Hành động xử lý hồ sơ">
              <div className="flex flex-wrap gap-3">
                <Button icon={CheckCircle2} disabled={submitting || loading} onClick={() => decide(APPROVAL_DECISIONS.approve)}>
                  {detail.currentRound.steps.at(-1)?.status === 'InProgress' ? 'Phê duyệt hợp đồng (Hoàn tất)' : 'Đồng ý'}
                </Button>
                <Button variant="secondary" icon={FileEdit} disabled={submitting || loading}
                  onClick={() => setReasonModal({ isOpen: true, actionType: 'revision' })}>
                  Yêu cầu sửa
                </Button>
                <Button variant="destructive" icon={Ban} disabled={submitting || loading}
                  onClick={() => setReasonModal({ isOpen: true, actionType: 'reject' })}>
                  Từ chối
                </Button>
              </div>
            </Card>
          ) : (
            <AlertBanner type="warning" title="Chỉ xem" message={detail.statusMessage} />
          )}

          {downloadError && <AlertBanner type="error" title="Lỗi tải tệp" message={downloadError} />}

          <div className="flex flex-col lg:flex-row gap-6 items-start">
            <div className="flex-1 w-full space-y-6 min-w-0">
              <Card title="Nội dung hồ sơ">
                <dl className="space-y-3 text-xs">
                  {detail.fields.map((field) => (
                    <div key={field.label} className="grid grid-cols-1 sm:grid-cols-[180px_1fr] gap-1">
                      <dt className="font-semibold text-[#475569]">{field.label}</dt>
                      <dd className="text-[#0F172A] whitespace-pre-wrap break-words">{field.value}</dd>
                    </div>
                  ))}
                </dl>
              </Card>

              <Card title={`Tệp đính kèm (${detail.attachments.length})`}>
                {detail.attachments.length === 0 ? (
                  <p className="text-xs text-[#64748B]">Hồ sơ không có tệp đính kèm.</p>
                ) : (
                  <ul className="divide-y divide-[#E2E8F0]">
                    {detail.attachments.map((attachment) => (
                      <li key={attachment.id} className="py-2.5 flex items-center justify-between gap-3 text-xs">
                        <span className="flex items-center gap-2 min-w-0">
                          <FileText size={16} className="text-[#64748B] shrink-0" />
                          <span className="truncate font-medium text-[#0F172A]">{attachment.fileName}</span>
                          <span className="text-[#64748B] shrink-0">{formatSize(attachment.sizeBytes)}</span>
                        </span>
                        <Button variant="secondary" size="sm" icon={Download} onClick={() => download(attachment)}>
                          Tải về
                        </Button>
                      </li>
                    ))}
                  </ul>
                )}
              </Card>
            </div>

            <div className="w-full lg:w-[380px] shrink-0 space-y-6">
              <Card title="Tiến độ phê duyệt" subtitle={ROUND_STATUS_LABELS[detail.currentRound.status] ?? detail.currentRound.status}>
                <RoundSteps round={detail.currentRound} />
              </Card>

              {detail.previousRounds.length > 0 && (
                <Card title="Các lần duyệt trước">
                  <div className="space-y-5">
                    {detail.previousRounds.map((round) => (
                      <div key={round.instanceId}>
                        <p className="text-xs font-semibold text-[#475569] mb-2">
                          {formatDateTime(round.submittedAtUtc)} · {ROUND_STATUS_LABELS[round.status] ?? round.status}
                        </p>
                        <RoundSteps round={round} />
                      </div>
                    ))}
                  </div>
                </Card>
              )}
            </div>
          </div>
        </>
      )}
      <ReasonModal
        isOpen={Boolean(detail) && reasonModal.isOpen}
        actionType={reasonModal.actionType}
        contractCode={detail?.documentCode ?? ''}
        onClose={() => setReasonModal((config) => ({ ...config, isOpen: false }))}
        onConfirm={(reason) => decide(
          reasonModal.actionType === 'revision' ? APPROVAL_DECISIONS.revision : APPROVAL_DECISIONS.reject,
          reason
        )}
      />
    </div>
  );
}
