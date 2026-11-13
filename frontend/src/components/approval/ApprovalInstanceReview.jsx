import React, { useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router';
import {
  ArrowLeft,
  Ban,
  CheckCircle2,
  FileEdit,
  FileText,
  Loader2,
  Lock,
  RefreshCw,
  ShieldCheck
} from 'lucide-react';
import Button from '../ui/Button';
import Badge from '../ui/Badge';
import AlertBanner from '../ui/AlertBanner';
import ReasonModal from './ReasonModal';
import {
  APPROVAL_DECISIONS,
  decideApprovalInstance,
  getApprovalInstance
} from '../../services/approvals';

// Nhãn hiển thị cho trạng thái Lượt duyệt / Bước duyệt của backend.
const INSTANCE_STATUS = {
  Running: { text: 'Đang xử lý', badge: 'warning' },
  Approved: { text: 'Đã duyệt', badge: 'active' },
  RevisionRequested: { text: 'Yêu cầu sửa', badge: 'error' },
  Rejected: { text: 'Từ chối', badge: 'error' }
};

const STEP_STATUS = {
  Pending: 'Chưa tới',
  InProgress: 'Đang xử lý',
  Completed: 'Đã xong'
};

const ACTION_LABEL = {
  Approve: 'Đồng ý',
  RequestRevision: 'Yêu cầu sửa',
  Reject: 'Từ chối'
};

function formatDateTime(value) {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  return date.toLocaleString('vi-VN', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit'
  });
}

function formatFileSize(bytes) {
  if (!Number.isFinite(bytes) || bytes <= 0) return '—';
  if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/**
 * Xem một Lượt duyệt thật theo id và xử lý quyết định Đồng ý / Yêu cầu sửa / Từ chối.
 * Backend quyết định ai được duyệt (ApprovalService, ADR 0006); giao diện chỉ hiện nút khi
 * `canCurrentUserAct` trả về true và vẫn hiển thị lỗi 400/403/409 từ API nếu có.
 */
export default function ApprovalInstanceReview({ instanceId }) {
  const navigate = useNavigate();

  const [details, setDetails] = useState(null);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState(null);
  const [actionError, setActionError] = useState(null);
  const [actionMessage, setActionMessage] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [reasonModal, setReasonModal] = useState({ isOpen: false, actionType: 'revision' });

  const load = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      setDetails(await getApprovalInstance(instanceId));
    } catch (error) {
      setDetails(null);
      setLoadError(error.message);
    } finally {
      setLoading(false);
    }
  }, [instanceId]);

  useEffect(() => {
    load();
  }, [load]);

  // Đổi vai ở ô "Đang đóng vai" thì tải lại để cập nhật quyền xử lý.
  useEffect(() => {
    const handleUserChange = () => load();
    window.addEventListener('dev-user-changed', handleUserChange);
    return () => window.removeEventListener('dev-user-changed', handleUserChange);
  }, [load]);

  const decide = async (decision, reason = null) => {
    setSubmitting(true);
    setActionError(null);
    setActionMessage(null);
    try {
      await decideApprovalInstance(instanceId, decision, reason);
      setActionMessage(
        decision === APPROVAL_DECISIONS.approve
          ? 'Đã ghi nhận Đồng ý. Trạng thái Lượt duyệt và Hồ sơ đã cập nhật.'
          : decision === APPROVAL_DECISIONS.revision
            ? 'Đã gửi Yêu cầu sửa kèm lý do. Hồ sơ trở về Người phụ trách.'
            : 'Đã Từ chối hồ sơ. Hồ sơ kết thúc vĩnh viễn và không gửi duyệt lại được.'
      );
      await load();
    } catch (error) {
      setActionError(error.message);
    } finally {
      setSubmitting(false);
    }
  };

  if (loading) {
    return (
      <div className="p-8 text-center bg-white rounded-md border border-[#E2E8F0] text-[#64748B]">
        <Loader2 className="w-6 h-6 mx-auto mb-2 animate-spin" />
        Đang tải Lượt duyệt...
      </div>
    );
  }

  if (loadError) {
    return (
      <div className="space-y-4">
        <AlertBanner type="error" title="Không tải được Lượt duyệt" message={loadError} />
        <div className="flex gap-2">
          <Button variant="primary" size="sm" onClick={load} className="flex items-center gap-2">
            <RefreshCw className="w-4 h-4" />
            Thử lại
          </Button>
          <Button variant="secondary" size="sm" onClick={() => navigate('/ho-so-cho-duyet')}>
            Quay lại danh sách
          </Button>
        </div>
      </div>
    );
  }

  const status = INSTANCE_STATUS[details.status] ?? { text: details.status, badge: 'draft' };
  const currentStep = details.currentStep;
  const canAct = details.canCurrentUserAct && details.status === 'Running';
  const document = details.document;
  const attachments = document?.attachments ?? [];
  const owner = details.owner ?? details.submittedBy;

  return (
    <div className="space-y-6">
      {actionMessage && <AlertBanner type="success" title="Thao tác thành công" message={actionMessage} />}
      {actionError && <AlertBanner type="error" title="Không thực hiện được thao tác" message={actionError} />}

      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <button
            type="button"
            onClick={() => navigate('/ho-so-cho-duyet')}
            className="inline-flex items-center gap-1.5 text-xs font-semibold text-[#0F766E] hover:underline mb-2"
          >
            <ArrowLeft className="w-3.5 h-3.5" />
            Quay lại danh sách hồ sơ chờ duyệt
          </button>
          <div className="flex flex-wrap items-center gap-3">
            <h1 className="text-xl sm:text-2xl font-bold font-heading text-[#0F172A]">
              {document?.name ?? `Lượt duyệt ${details.id}`}
            </h1>
            {document?.code && (
              <span className="text-sm font-bold text-[#64748B] font-mono">({document.code})</span>
            )}
            <Badge status={status.badge} text={status.text} />
          </div>
          <p className="text-xs text-[#475569] mt-1">
            Người phụ trách: <span className="font-semibold text-[#0F172A]">{owner.fullName}</span> (
            {owner.departmentName}) · Gửi lúc:{' '}
            <span className="tabular-nums">{formatDateTime(details.submittedAtUtc)}</span>
          </p>
        </div>
      </div>

      <div className="flex flex-col lg:flex-row items-start gap-6">
        <div className="w-full lg:flex-1 space-y-6 min-w-0">
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 space-y-4">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
              Nội dung Hồ sơ
            </h2>

            {document ? (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                {document.fields.map((field) => (
                  <div
                    key={field.label}
                    className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md min-w-0"
                  >
                    <span className="text-xs text-[#64748B] block mb-1">{field.label}</span>
                    <span className="text-sm font-semibold text-[#0F172A] whitespace-pre-line break-words">
                      {field.value || '—'}
                    </span>
                  </div>
                ))}
              </div>
            ) : (
              <p className="text-xs text-[#64748B]">Không đọc được nội dung Hồ sơ của Lượt duyệt này.</p>
            )}

            <div>
              <h4 className="text-xs font-semibold text-[#475569] tracking-wide mb-1.5">
                Tệp đính kèm hồ sơ ({attachments.length})
              </h4>
              {attachments.length === 0 ? (
                <p className="text-xs text-[#64748B]">Hồ sơ chưa có tệp đính kèm.</p>
              ) : (
                <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                  {attachments.map((file) => (
                    <div
                      key={file.id}
                      className="flex items-center gap-2.5 p-3 border border-[#E2E8F0] rounded-md bg-[#F8FAFC] min-w-0"
                    >
                      <FileText className="w-5 h-5 text-[#0F766E] shrink-0" />
                      <div className="min-w-0">
                        <p className="text-xs font-semibold text-[#0F172A] truncate">{file.fileName}</p>
                        <p className="text-xs text-[#64748B] tabular-nums">
                          {formatFileSize(file.sizeBytes)} · Tải lên: {formatDateTime(file.uploadedAt)}
                        </p>
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>

          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 space-y-4">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
              Nhật ký tiến trình phê duyệt
            </h2>

            <div className="relative border-l-2 border-[#E2E8F0] ml-3.5 space-y-6 py-2">
              {details.steps.map((step) => (
                <div key={step.id} className="relative pl-6">
                  <div
                    className={`absolute -left-[9px] top-0.5 w-4 h-4 rounded-full border-2 border-white flex items-center justify-center ${
                      step.status === 'Completed'
                        ? step.action === 'Approve'
                          ? 'bg-[#16A34A]'
                          : 'bg-[#E11D48]'
                        : step.status === 'InProgress'
                          ? 'bg-[#0284C7]'
                          : 'bg-[#CBD5E1]'
                    }`}
                  />
                  <div className="space-y-1">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <p className="text-xs font-bold text-[#0F172A]">
                        Bước {step.orderNo}: {step.name}
                      </p>
                      <span className="text-xs text-[#64748B]">{STEP_STATUS[step.status] ?? step.status}</span>
                    </div>
                    {step.completedBy && (
                      <p className="text-xs text-[#475569]">
                        {step.action ? `${ACTION_LABEL[step.action] ?? step.action} · ` : ''}
                        {step.completedBy.fullName} ({step.completedBy.roleName}) ·{' '}
                        <span className="tabular-nums">{formatDateTime(step.completedAtUtc)}</span>
                      </p>
                    )}
                    {step.status === 'InProgress' && (
                      <p className="text-xs text-[#475569]">
                        Người duyệt: {step.approvers.map((approver) => approver.fullName).join(', ') || '—'}
                      </p>
                    )}
                    {step.reason && (
                      <div className="mt-1.5 p-2.5 rounded bg-[#F8FAFC] border border-[#E2E8F0] text-xs text-[#334155] leading-relaxed">
                        "{step.reason}"
                      </div>
                    )}
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>

        <div className="w-full lg:w-[320px] shrink-0 space-y-5 lg:sticky lg:top-4">
          <div className="bg-white border border-[#E2E8F0] rounded-md p-4 space-y-3">
            <h3 className="text-xs font-semibold text-[#475569] tracking-wide flex items-center gap-1.5">
              <ShieldCheck className="w-4 h-4 text-[#0F766E]" />
              Thẩm quyền phê duyệt
            </h3>

            <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md space-y-2">
              <div className="flex items-center justify-between text-xs">
                <span className="text-[#64748B]">Bước hiện tại:</span>
                <span className="font-bold text-[#0F172A]">
                  {currentStep ? `${currentStep.orderNo} / ${details.steps.length}` : '—'}
                </span>
              </div>
              <div className="flex items-center justify-between text-xs">
                <span className="text-[#64748B]">Người duyệt bước này:</span>
                <span className="font-semibold text-[#0F766E] text-right">
                  {currentStep?.approvers.map((approver) => approver.fullName).join(', ') || '—'}
                </span>
              </div>
            </div>

            {details.status === 'Running' && !canAct && (
              <div className="p-3 rounded-md bg-[#FFFBEB] border border-[#FDE68A] text-xs text-[#92400E] space-y-2">
                <div className="flex items-start gap-2">
                  <Lock className="w-4 h-4 text-[#D97706] shrink-0 mt-0.5" />
                  <div>
                    <p className="font-bold">Không có thẩm quyền xử lý</p>
                    <p className="mt-0.5 text-[#B45309]">
                      Chỉ Người duyệt đã chốt ở bước hiện tại mới được Đồng ý / Yêu cầu sửa / Từ chối (ADR 0006).
                    </p>
                  </div>
                </div>
              </div>
            )}

            {details.status !== 'Running' && (
              <div className="p-3 rounded-md bg-[#F8FAFC] border border-[#E2E8F0] text-xs text-[#475569]">
                Lượt duyệt đã kết thúc ở trạng thái <strong>{status.text}</strong>.
              </div>
            )}
          </div>

          {canAct && (
            <div className="bg-white border border-[#E2E8F0] rounded-md p-4 space-y-3">
              <h3 className="text-xs font-semibold text-[#0F172A] border-b border-[#F1F5F9] pb-2">
                Hành động xử lý hồ sơ
              </h3>

              <div className="space-y-2.5">
                <Button
                  variant="primary"
                  onClick={() => decide(APPROVAL_DECISIONS.approve)}
                  disabled={submitting}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <CheckCircle2 className="w-4 h-4" />
                  {currentStep?.orderNo === details.steps.length ? 'Phê duyệt hợp đồng (Hoàn tất)' : 'Đồng ý'}
                </Button>

                <Button
                  variant="secondary"
                  onClick={() => setReasonModal({ isOpen: true, actionType: 'revision' })}
                  disabled={submitting}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <FileEdit className="w-4 h-4 text-[#D97706]" />
                  Yêu cầu sửa đổi
                </Button>

                <Button
                  variant="destructive"
                  onClick={() => setReasonModal({ isOpen: true, actionType: 'reject' })}
                  disabled={submitting}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <Ban className="w-4 h-4" />
                  Từ chối hồ sơ
                </Button>
              </div>
            </div>
          )}

          <div className="p-3 rounded-md bg-[#F8FAFC] border border-[#E2E8F0] text-xs text-[#64748B] space-y-1.5 leading-relaxed">
            <p className="font-semibold text-[#0F172A]">Ràng buộc hệ thống:</p>
            <p>• Từ chối hồ sơ sẽ kết thúc vĩnh viễn (ADR 0004).</p>
            <p>• Yêu cầu sửa bắt buộc giải trình lý do (APR-03).</p>
            <p>• Người lập hợp đồng không được tự duyệt (APR-02).</p>
          </div>
        </div>
      </div>

      <ReasonModal
        isOpen={reasonModal.isOpen}
        actionType={reasonModal.actionType}
        contractCode={document?.code ?? details.id}
        onClose={() => setReasonModal((config) => ({ ...config, isOpen: false }))}
        onConfirm={(reason) =>
          decide(
            reasonModal.actionType === 'revision' ? APPROVAL_DECISIONS.revision : APPROVAL_DECISIONS.reject,
            reason
          )
        }
      />
    </div>
  );
}
