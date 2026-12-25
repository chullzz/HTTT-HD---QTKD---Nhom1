import React, { useCallback, useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router';
import { ArrowLeft, Ban, CheckCircle2, Circle, Clock, Download, FileEdit, FileText, RefreshCw } from 'lucide-react';
import AlertBanner from '../components/ui/AlertBanner';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import Modal from '../components/ui/Modal';
import ComparisonPanel from '../components/approval/ComparisonPanel';
import ReasonModal from '../components/approval/ReasonModal';
import { apiDownload, apiFetch } from '../services/api';
import { normalizeApproveNote } from '../services/approvalCopy';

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

const DECISION_SUCCESS = {
  Approve: 'Đã Đồng ý. Hồ sơ chuyển sang bước duyệt tiếp theo, hoặc chuyển Đã duyệt nếu đây là bước cuối.',
  RequestRevision: 'Đã Yêu cầu sửa. Hồ sơ được trả về Người phụ trách kèm lý do.',
  Reject: 'Đã Từ chối. Hồ sơ kết thúc ở trạng thái Từ chối.',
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

function DocumentTable({ table }) {
  return (
    <Card title={table.title}>
      {table.rows.length === 0 ? (
        <p className="text-xs text-[#64748B]">Chưa có dữ liệu.</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="min-w-full text-xs">
            <thead className="bg-[#F8FAFC] text-[#475569]">
              <tr>
                {table.columns.map((column, index) => (
                  <th
                    key={column}
                    scope="col"
                    className={`px-3 py-2 font-semibold whitespace-nowrap ${table.numericColumns.includes(index) ? 'text-right' : 'text-left'}`}
                  >
                    {column}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E2E8F0] text-[#0F172A]">
              {table.rows.map((row, rowIndex) => (
                <tr key={rowIndex}>
                  {row.map((cell, index) => (
                    <td
                      key={table.columns[index]}
                      className={`px-3 py-2 ${table.numericColumns.includes(index) ? 'text-right tabular-nums whitespace-nowrap' : ''}`}
                    >
                      {cell}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  );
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

export default function ApprovalDetailPage() {
  const navigate = useNavigate();
  const { instanceId } = useParams();
  const [detail, setDetail] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [downloadError, setDownloadError] = useState(null);
  const [confirmApproveOpen, setConfirmApproveOpen] = useState(false);
  const [approveNote, setApproveNote] = useState('');
  const [reasonAction, setReasonAction] = useState(null); // 'revision' | 'reject' | null
  const [submitting, setSubmitting] = useState(false);
  const [decisionResult, setDecisionResult] = useState(null); // { type, title, message }

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setDetail(await apiFetch(`/api/v1/approvals/${instanceId}`));
    } catch (err) {
      setDetail(null);
      setError(err);
    } finally {
      setLoading(false);
    }
  }, [instanceId]);

  useEffect(() => {
    load();
  }, [load]);

  // Đồng ý / Yêu cầu sửa / Từ chối ở bước hiện tại (PB-05, PB-06). Sau đó tải lại để hồ sơ chuyển sang chỉ xem.
  const decide = async (decision, reason = null) => {
    setSubmitting(true);
    setDecisionResult(null);
    try {
      await apiFetch(`/api/v1/approvals/${instanceId}/decision`, {
        method: 'POST',
        body: JSON.stringify({ decision, reason }),
      });
      setDecisionResult({ type: 'success', title: 'Đã ghi nhận quyết định', message: DECISION_SUCCESS[decision] });
    } catch (err) {
      // 403/409: hồ sơ không còn chờ người này (APR-01, APR-02); tải lại để hiện trạng thái hiện tại.
      setDecisionResult({ type: 'error', title: 'Không thực hiện được', message: err.message });
    }
    // Giữ khóa nút đến khi tải lại xong; nếu mở khóa sớm, nút từ dữ liệu cũ vẫn bấm được và gửi trùng.
    await load();
    setSubmitting(false);
  };

  // Khóa nút quyết định cả khi đang tải lại (kể cả bấm Làm mới): dữ liệu đang hiện có thể đã cũ.
  const busy = submitting || loading;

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

      {error && (
        <AlertBanner
          type="error"
          title={error.status === 403 ? 'Không có quyền xem' : error.status === 404 ? 'Không tìm thấy hồ sơ' : 'Không tải được hồ sơ'}
          message={error.message}
        />
      )}

      {/* Ngoài khối detail: tải lại sau quyết định có lỗi thì vẫn biết quyết định đã được ghi nhận hay chưa. */}
      {decisionResult && (
        <AlertBanner type={decisionResult.type} title={decisionResult.title} message={decisionResult.message} />
      )}

      {detail && (
        <>

          {detail.isActionable ? (
            <Card title="Hành động xử lý hồ sơ" subtitle="Yêu cầu sửa và Từ chối bắt buộc nhập lý do.">
              <div className="flex flex-wrap gap-3">
                <Button
                  icon={CheckCircle2}
                  disabled={busy}
                  onClick={() => {
                    setApproveNote('');
                    setConfirmApproveOpen(true);
                  }}
                >
                  Đồng ý
                </Button>
                <Button variant="secondary" icon={FileEdit} disabled={busy} onClick={() => setReasonAction('revision')}>
                  Yêu cầu sửa
                </Button>
                <Button variant="destructive" icon={Ban} disabled={busy} onClick={() => setReasonAction('reject')}>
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

              {detail.comparison && <ComparisonPanel comparison={detail.comparison} />}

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
              <Card
                title="Tiến độ phê duyệt"
                subtitle={`${ROUND_STATUS_LABELS[detail.currentRound.status] ?? detail.currentRound.status} · Quy trình v${detail.currentRound.workflowVersionNumber ?? 1}`}
              >
                <RoundSteps round={detail.currentRound} />
              </Card>

              {detail.previousRounds.length > 0 && (
                <Card title="Các lần duyệt trước">
                  <div className="space-y-5">
                    {detail.previousRounds.map((round) => (
                      <div key={round.instanceId}>
                        <p className="text-xs font-semibold text-[#475569] mb-2">
                          {formatDateTime(round.submittedAtUtc)} · {ROUND_STATUS_LABELS[round.status] ?? round.status} · Quy trình v{round.workflowVersionNumber ?? 1}
                        </p>
                        <RoundSteps round={round} />
                      </div>
                    ))}
                  </div>
                </Card>
              )}
            </div>
          </div>

          {detail.tables?.map((table) => <DocumentTable key={table.title} table={table} />)}

          <Modal
            isOpen={confirmApproveOpen}
            onClose={() => setConfirmApproveOpen(false)}
            title="Xác nhận Đồng ý"
            subtitle={`Áp dụng cho hồ sơ: ${detail.documentCode}`}
            maxWidth="max-w-md"
            footer={
              <>
                <Button variant="secondary" onClick={() => setConfirmApproveOpen(false)}>
                  Hủy bỏ
                </Button>
                <Button
                  icon={CheckCircle2}
                  disabled={busy}
                  onClick={() => {
                    setConfirmApproveOpen(false);
                    decide('Approve', normalizeApproveNote(approveNote));
                  }}
                >
                  Xác nhận Đồng ý
                </Button>
              </>
            }
          >
            <div className="space-y-3">
              <p className="text-xs text-[#334155] leading-relaxed">
                Bạn xác nhận Đồng ý ở bước hiện tại? Hồ sơ sẽ chuyển sang bước duyệt tiếp theo, hoặc chuyển Đã duyệt nếu đây là bước cuối.
              </p>
              <div className="space-y-1.5">
                <div className="flex items-center justify-between">
                  <label className="block text-xs font-semibold text-[#0F172A]">
                    Nhận xét (không bắt buộc)
                  </label>
                  <span className="text-xs font-mono text-[#64748B]">
                    {approveNote.length}/1000
                  </span>
                </div>
                <textarea
                  value={approveNote}
                  onChange={(e) => setApproveNote(e.target.value)}
                  rows={3}
                  maxLength={1000}
                  placeholder="Nhập ý kiến hoặc lưu ý cho bước tiếp theo / Người phụ trách..."
                  className="w-full text-xs p-2.5 rounded-md border border-[#CBD5E1] bg-white focus:outline-none focus:ring-2 focus:ring-[#0284C7]/15 focus:border-[#0284C7]"
                />
              </div>
            </div>
          </Modal>

          <ReasonModal
            isOpen={reasonAction !== null}
            actionType={reasonAction ?? 'revision'}
            contractCode={detail.documentCode}
            documentType={detail.documentType}
            isSubmitting={busy}
            onClose={() => setReasonAction(null)}
            onConfirm={(reason) => decide(reasonAction === 'reject' ? 'Reject' : 'RequestRevision', reason)}
          />
        </>
      )}
    </div>
  );
}
