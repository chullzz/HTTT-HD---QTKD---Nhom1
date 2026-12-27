import { formatMoney } from '../../services/priceFormatting';
import { formatDate } from '../../services/dateFormatting';
import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, Navigate, useLocation, useNavigate, useParams } from 'react-router';
import {
  ArrowLeft,
  CalendarClock,
  CheckCircle2,
  Download,
  ExternalLink,
  FileText,
  History,
  Inbox,
  MessageSquareWarning,
  Paperclip,
  Search,
  Send,
  Trash2,
  X,
} from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import PaymentSheetLinesTable from '../../components/customer-portal/PaymentSheetLinesTable';
import AlertBanner from '../../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../../components/ui/ListState';
import { showToast } from '../../services/feedback';
import Badge from '../../components/ui/Badge';
import Button from '../../components/ui/Button';
import Card from '../../components/ui/Card';
import {
  confirmCustomerPendingDocument,
  createIdempotencyKey,
  downloadCustomerFeedbackAttachment,
  downloadCustomerPendingAttachment,
  getCustomerFeedbacks,
  getCustomerPendingDocumentDetail,
  getCustomerPendingDocuments,
  isCustomerAuthenticated,
  submitCustomerDocumentFeedback,
} from '../../services/customerApi';

const MAX_FILES = 10;
const MAX_FILE_BYTES = 10 * 1024 * 1024;
const ALLOWED_EXTENSIONS = ['.pdf', '.doc', '.docx', '.xls', '.xlsx', '.png', '.jpg', '.jpeg'];

const DOC_TYPE_LABELS = {
  Contract: 'Hợp đồng',
  Addendum: 'Phụ lục',
  ProductionPeriod: 'Sản lượng',
  PaymentSheet: 'Bảng thanh toán',
};

const PENDING_STATUS_META = {
  PendingConfirmation: { badge: 'warning', label: 'Chờ xác nhận' },
  PendingCustomerReconciliation: { badge: 'warning', label: 'Chờ đối soát sản lượng' },
  WaitingCustomer: { badge: 'warning', label: 'Chờ đối soát bảng thanh toán' },
  WaitingCustomerSign: { badge: 'pending', label: 'Chờ ký điện tử' },
};

// Câu chữ khác nhau theo loại hồ sơ; Hợp đồng và Phụ lục dùng DEFAULT_COPY.
const DEFAULT_COPY = {
  subject: 'hồ sơ',
  versionLabel: 'Phiên bản',
  confirmAction: 'Xác nhận hồ sơ',
  confirmedTitle: (code) => `Đã xác nhận hồ sơ ${code} thành công`,
  notePlaceholder: 'Nhập ghi chú thêm cho bộ phận Kinh doanh nếu có...',
  department: 'bộ phận phụ trách',
  feedbackAction: 'Phản hồi / Đề nghị sửa',
  feedbackTitle: 'Phản hồi / Đề nghị chỉnh sửa hồ sơ',
  feedbackSubtitle: 'Phản hồi được lưu thành bản ghi riêng gửi bộ phận phụ trách và không làm thay đổi trực tiếp hồ sơ đã duyệt.',
  feedbackResult: 'Phản hồi đã được lưu riêng trong lịch sử và không làm thay đổi trực tiếp hồ sơ đã duyệt.',
  targetLabel: 'Điều khoản / Mục cần điều chỉnh (không bắt buộc)',
  targetPlaceholder: 'Ví dụ: Điều 4.2 — Điều khoản thanh toán',
};

const COPY_BY_DOC_TYPE = {
  ProductionPeriod: {
    subject: 'bảng kê sản lượng',
    versionLabel: 'Phiên bản bản kê',
    confirmAction: 'Xác nhận bảng kê',
    confirmedTitle: (code) => `Đã xác nhận bảng kê sản lượng (${code}) thành công`,
    notePlaceholder: 'Nhập ghi chú thêm cho bộ phận Khai thác nếu có...',
    department: 'bộ phận Khai thác',
    feedbackAction: 'Phản hồi / Báo sai số liệu',
    feedbackTitle: 'Phản hồi / Báo sai bảng kê sản lượng',
    feedbackSubtitle: 'Phản hồi được gửi tới bộ phận Khai thác và chuyển kỳ sản lượng sang trạng thái Khách hàng báo sai để kiểm tra, điều chỉnh số liệu.',
    feedbackResult: 'Kỳ sản lượng đã chuyển sang trạng thái Khách hàng báo sai để bộ phận Khai thác kiểm tra, điều chỉnh số liệu và gửi lại bản kê đối soát.',
    targetLabel: 'Dòng chứng từ / Dịch vụ cần kiểm tra (không bắt buộc)',
    targetPlaceholder: 'Ví dụ: Vận đơn BL-0301 — Bốc xếp container 20ft',
  },
  PaymentSheet: {
    subject: 'bảng thanh toán',
    versionLabel: 'Phiên bản',
    confirmAction: 'Xác nhận bảng thanh toán',
    confirmedTitle: (code) => `Đã xác nhận bảng thanh toán ${code} thành công`,
    notePlaceholder: 'Nhập ghi chú thêm cho bộ phận Kế toán nếu có...',
    department: 'bộ phận Kế toán',
    feedbackAction: 'Phản hồi / Báo sai số liệu',
    feedbackTitle: 'Phản hồi / Báo sai bảng thanh toán',
    feedbackSubtitle: 'Phản hồi được gửi tới bộ phận Kế toán và chuyển bảng thanh toán sang trạng thái Khách hàng báo sai để kiểm tra, chỉnh sửa.',
    feedbackResult: 'Bảng thanh toán đã chuyển sang trạng thái Khách hàng báo sai để bộ phận Kế toán kiểm tra, chỉnh sửa và gửi đối soát lại.',
    targetLabel: 'Dòng dịch vụ cần kiểm tra (không bắt buộc)',
    targetPlaceholder: 'Ví dụ: Đơn giá bốc xếp container 40ft',
  },
};

const getCopy = (documentType) => COPY_BY_DOC_TYPE[documentType] ?? DEFAULT_COPY;

const CONTRACT_STATUS_LABELS = {
  Approved: 'Đã duyệt',
  Active: 'Hiệu lực',
  Expired: 'Hết hạn',
  Cancelled: 'Đã hủy',
};

const ACTION_LABELS = {
  Confirm: 'Xác nhận',
  Feedback: 'Phản hồi / Đề nghị sửa',
  Sign: 'Ký điện tử',
};

const FEEDBACK_TYPE_OPTIONS = [
  { value: 'InfoCorrection', label: 'Đề nghị chỉnh sửa thông tin' },
  { value: 'TermsClarification', label: 'Yêu cầu làm rõ điều khoản' },
  { value: 'PriceOrValue', label: 'Đề nghị kiểm tra giá trị / thanh toán' },
  { value: 'AttachmentIssue', label: 'Vấn đề về tệp đính kèm' },
  { value: 'Other', label: 'Ý kiến khác' },
];

const FEEDBACK_TYPE_LABELS = Object.fromEntries(
  FEEDBACK_TYPE_OPTIONS.map((option) => [option.value, option.label])
);

const FEEDBACK_STATUS_META = {
  Submitted: { badge: 'pending', label: 'Đã tiếp nhận — Chờ bộ phận phụ trách xử lý' },
  InProgress: { badge: 'warning', label: 'Đang xử lý' },
  Resolved: { badge: 'active', label: 'Đã xử lý' },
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
    minute: '2-digit',
  });
}


function formatFileSize(bytes) {
  if (!bytes && bytes !== 0) return '—';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

function isOverdue(dueDate) {
  if (!dueDate) return false;
  return new Date(dueDate).getTime() < Date.now();
}

function triggerBlobAction(blob, fileName, mode = 'download') {
  const url = URL.createObjectURL(blob);
  if (mode === 'preview') {
    window.open(url, '_blank', 'noopener,noreferrer');
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
    return;
  }
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName || 'tai-lieu';
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

function validateSelectedFiles(fileList) {
  const errors = [];
  if (fileList.length > MAX_FILES) {
    errors.push(`Tối đa ${MAX_FILES} tệp đính kèm cho mỗi lần phản hồi.`);
  }
  for (const file of fileList) {
    const dotIndex = file.name.lastIndexOf('.');
    const ext = dotIndex >= 0 ? file.name.slice(dotIndex).toLowerCase() : '';
    if (!ALLOWED_EXTENSIONS.includes(ext)) {
      errors.push(`Tệp "${file.name}" không đúng định dạng cho phép (${ALLOWED_EXTENSIONS.join(', ')}).`);
      continue;
    }
    if (file.size <= 0 || file.size > MAX_FILE_BYTES) {
      errors.push(`Tệp "${file.name}" phải có dung lượng từ 1 byte đến 10 MB.`);
    }
  }
  return errors;
}

function ConfirmModal({
  documentDetail,
  submitting,
  onNoteChange,
  onCancel,
  onConfirm,
}) {
  const [note, setNote] = useState('');
  const copy = getCopy(documentDetail.documentType);
  const version = documentDetail.documentType === 'ProductionPeriod' ? documentDetail.version : documentDetail.contentVersion;

  const handleSubmit = (event) => {
    event.preventDefault();
    onConfirm(note.trim() || null);
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/50 p-4">
      <div className="w-full max-w-lg rounded-xl bg-white shadow-xl border border-[#E2E8F0]">
        <div className="flex items-center justify-between border-b border-[#E2E8F0] px-6 py-4">
          <div>
            <h2 className="text-base font-heading font-bold text-[#0F172A]">
              Xác nhận {copy.subject}
            </h2>
            <p className="text-xs text-[#64748B] mt-0.5">
              {DOC_TYPE_LABELS[documentDetail.documentType] ?? documentDetail.documentType} {documentDetail.documentCode} ·{' '}
              {copy.versionLabel} v{version}
            </p>
          </div>
          <button
            type="button"
            disabled={submitting}
            onClick={onCancel}
            className="rounded p-1.5 text-[#64748B] hover:bg-[#F1F5F9] hover:text-[#0F172A] disabled:opacity-50"
            aria-label="Đóng hộp thoại"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="p-6 space-y-4">
          <div className="rounded-lg bg-[#F0FDFA] border border-[#99F6E4] p-4 text-sm text-[#115E59]">
            Quý khách xác nhận đã kiểm tra đầy đủ nội dung và tệp đính kèm của{' '}
            {copy.subject}{' '}
            <strong className="font-semibold">
              {documentDetail.documentType === 'ProductionPeriod'
                ? `${documentDetail.title} (${documentDetail.documentCode})`
                : documentDetail.documentCode}
            </strong>{' '}
            ({copy.versionLabel.toLowerCase()}{' '}
            <strong className="font-semibold">v{version}</strong>).
            Hệ thống sẽ ghi nhận người xác nhận, thời điểm và chuyển sang bước tiếp theo cho bộ phận phụ trách.
          </div>

          <div>
            <label htmlFor="confirm-note" className="block text-xs font-medium text-[#475569] mb-1">
              Ghi chú kèm theo (không bắt buộc)
            </label>
            <textarea
              id="confirm-note"
              rows={3}
              maxLength={1000}
              value={note}
              onChange={(event) => {
                setNote(event.target.value);
                onNoteChange?.();
              }}
              disabled={submitting}
              placeholder={copy.notePlaceholder}
              className="w-full rounded border border-[#CBD5E1] px-3 py-2 text-sm text-[#0F172A] focus:border-[#0F766E] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20 disabled:bg-[#F8FAFC]"
            />
          </div>

          <div className="flex items-center justify-end gap-2 pt-2 border-t border-[#F1F5F9]">
            <Button type="button" variant="secondary" disabled={submitting} onClick={onCancel}>
              Hủy
            </Button>
            <Button type="submit" variant="primary" icon={CheckCircle2} disabled={submitting}>
              {submitting ? 'Đang ghi nhận...' : copy.confirmAction}
            </Button>
          </div>
        </form>
      </div>
    </div>
  );
}

function CustomerPendingDocumentDetailView({ documentType, documentId }) {
  const navigate = useNavigate();
  const [detail, setDetail] = useState(null);
  const [loading, setLoading] = useState(true);
  const [notLinked, setNotLinked] = useState(false);
  const [unavailableMessage, setUnavailableMessage] = useState('');
  const [error, setError] = useState('');
  const [downloadingId, setDownloadingId] = useState(null);

  // Trạng thái xác nhận (UC-53)
  const [showConfirmModal, setShowConfirmModal] = useState(false);
  const [confirmSubmitting, setConfirmSubmitting] = useState(false);
  const [confirmSuccess, setConfirmSuccess] = useState(null);
  const confirmKeyRef = useRef(null);

  // Trạng thái form phản hồi (UC-54)
  const [showFeedbackForm, setShowFeedbackForm] = useState(false);
  const [feedbackType, setFeedbackType] = useState(FEEDBACK_TYPE_OPTIONS[0].value);
  const [targetSection, setTargetSection] = useState('');
  const [feedbackContent, setFeedbackContent] = useState('');
  const [selectedFiles, setSelectedFiles] = useState([]);
  const [feedbackFieldErrors, setFeedbackFieldErrors] = useState({});
  const [feedbackSubmitting, setFeedbackSubmitting] = useState(false);
  const [feedbackSuccess, setFeedbackSuccess] = useState(null);
  const feedbackKeyRef = useRef(null);

  const loadDetail = useCallback(async (signal) => {
    setLoading(true);
    setError('');
    setUnavailableMessage('');
    setNotLinked(false);
    try {
      const payload = await getCustomerPendingDocumentDetail(documentType, documentId, { signal });
      if (signal?.aborted) return;
      setDetail(payload);
    } catch (err) {
      if (err.name === 'AbortError' || signal?.aborted) return;
      const code = err?.payload?.code;
      if (code === 'customer_portal.not_linked') {
        setNotLinked(true);
      } else if (err.status === 404 || err.status === 409) {
        setUnavailableMessage(
          err?.message || 'Hồ sơ không còn khả dụng hoặc không thuộc quyền truy cập của quý khách.'
        );
      } else {
        setError(err?.message || 'Không tải được chi tiết hồ sơ.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [documentType, documentId]);

  useEffect(() => {
    const controller = new AbortController();
    loadDetail(controller.signal);
    return () => controller.abort();
  }, [loadDetail]);

  const handleAttachmentAction = async (attachment, mode) => {
    setDownloadingId(attachment.id);
    try {
      const result = await downloadCustomerPendingAttachment(documentType, documentId, attachment.id);
      if (result) {
        triggerBlobAction(result.blob, attachment.fileName, mode);
      }
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể mở tệp đính kèm', message: err?.message });
    } finally {
      setDownloadingId(null);
    }
  };

  const handleOpenConfirmModal = () => {
    confirmKeyRef.current = createIdempotencyKey();
    setShowConfirmModal(true);
  };

  const handleConfirmSubmit = async (note) => {
    if (!detail || confirmSubmitting) return;
    setConfirmSubmitting(true);
    try {
      const key = confirmKeyRef.current || createIdempotencyKey();
      confirmKeyRef.current = key;
      const result = await confirmCustomerPendingDocument(
        detail.documentType,
        detail.documentId,
        {
          expectedVersion: detail.version,
          contentVersion: detail.contentVersion,
          note,
        },
        key
      );
      setConfirmSuccess(result);
      setShowConfirmModal(false);
    } catch (err) {
      if (err.status === 409) {
        showToast({ type: 'error', title: 'Chưa ghi nhận xác nhận', message: err?.message || 'Hồ sơ đã thay đổi phiên bản hoặc không còn chờ xác nhận.' });
        confirmKeyRef.current = null;
        loadDetail();
      } else {
        showToast({ type: 'error', title: 'Chưa ghi nhận xác nhận', message: err?.message || 'Vui lòng thử lại.' });
      }
    } finally {
      setConfirmSubmitting(false);
    }
  };

  const handleFilesChange = (event) => {
    const incoming = Array.from(event.target.files ?? []);
    if (incoming.length === 0) return;
    const merged = [...selectedFiles, ...incoming];
    const fileErrors = validateSelectedFiles(merged);
    if (fileErrors.length > 0) {
      setFeedbackFieldErrors((prev) => ({ ...prev, files: fileErrors.join(' ') }));
    } else {
      setFeedbackFieldErrors((prev) => {
        const next = { ...prev };
        delete next.files;
        return next;
      });
    }
    setSelectedFiles(merged);
    feedbackKeyRef.current = null;
    event.target.value = '';
  };

  const handleRemoveFile = (indexToRemove) => {
    const nextFiles = selectedFiles.filter((_, index) => index !== indexToRemove);
    setSelectedFiles(nextFiles);
    feedbackKeyRef.current = null;
    const fileErrors = validateSelectedFiles(nextFiles);
    setFeedbackFieldErrors((prev) => {
      const next = { ...prev };
      if (fileErrors.length > 0) next.files = fileErrors.join(' ');
      else delete next.files;
      return next;
    });
  };

  const handleFeedbackSubmit = async (event) => {
    event.preventDefault();
    if (!detail || feedbackSubmitting) return;

    const clientErrors = {};
    if (!feedbackType) {
      clientErrors.feedbackType = 'Vui lòng chọn loại phản hồi.';
    }
    if (!feedbackContent.trim()) {
      clientErrors.content = 'Vui lòng nhập nội dung phản hồi hoặc lý do đề nghị chỉnh sửa.';
    }
    const fileErrors = validateSelectedFiles(selectedFiles);
    if (fileErrors.length > 0) {
      clientErrors.files = fileErrors.join(' ');
    }

    if (Object.keys(clientErrors).length > 0) {
      setFeedbackFieldErrors(clientErrors);
      return;
    }

    setFeedbackFieldErrors({});
    setFeedbackSubmitting(true);

    try {
      const key = feedbackKeyRef.current || createIdempotencyKey();
      feedbackKeyRef.current = key;

      const formData = new FormData();
      formData.append('feedbackType', feedbackType);
      if (targetSection.trim()) {
        formData.append('targetSection', targetSection.trim());
      }
      formData.append('content', feedbackContent.trim());
      formData.append('expectedVersion', String(detail.version));
      formData.append('contentVersion', String(detail.contentVersion));
      for (const file of selectedFiles) {
        formData.append('files', file);
      }

      const result = await submitCustomerDocumentFeedback(
        detail.documentType,
        detail.documentId,
        formData,
        key
      );
      setFeedbackSuccess(result);
      setShowFeedbackForm(false);
    } catch (err) {
      if (err?.errors && Object.keys(err.errors).length > 0) {
        setFeedbackFieldErrors(err.errors);
      }
      if (err.status === 409) {
        showToast({ type: 'error', title: 'Chưa gửi được phản hồi', message: err?.message || 'Hồ sơ đã thay đổi phiên bản hoặc không còn chờ phản hồi.' });
        feedbackKeyRef.current = null;
        loadDetail();
      } else {
        showToast({ type: 'error', title: 'Chưa gửi được phản hồi', message: err?.message || 'Vui lòng thử lại.' });
      }
    } finally {
      setFeedbackSubmitting(false);
    }
  };

  const canConfirm = Boolean(detail?.allowedActions?.includes('Confirm')) && !confirmSuccess && !feedbackSuccess;
  const canSign = Boolean(detail?.allowedActions?.includes('Sign')) && !confirmSuccess && !feedbackSuccess;
  const canFeedback = Boolean(detail?.allowedActions?.includes('Feedback')) && !confirmSuccess && !feedbackSuccess;
  const activeType = detail?.documentType ?? documentType;
  const isProductionPeriod = activeType === 'ProductionPeriod';
  const isPaymentSheet = activeType === 'PaymentSheet';
  const isCancellationSheet = detail?.paymentSheet?.adjustmentKind === 'Cancellation';
  const copy = getCopy(activeType);
  const statusMeta = PENDING_STATUS_META[detail?.status] ?? { badge: 'draft', label: detail?.status ?? '—' };

  return (
    <CustomerPortalLayout
      title={detail ? `${DOC_TYPE_LABELS[detail.documentType] ?? detail.documentType} ${detail.documentCode}` : 'Chi tiết hồ sơ chờ xử lý'}
      subtitle="Kiểm tra nội dung, tệp đính kèm và thực hiện xác nhận hoặc gửi phản hồi đề nghị chỉnh sửa."
    >
      <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
        <Link
          to="/cong-khach-hang/ho-so-cho-xu-ly"
          className="inline-flex items-center gap-1.5 text-sm font-medium text-[#0F766E] hover:text-[#115E59]"
        >
          <ArrowLeft size={16} />
          Quay lại danh sách hồ sơ chờ xử lý
        </Link>
        <Link
          to="/cong-khach-hang/ho-so-cho-xu-ly?tab=feedbacks"
          className="inline-flex items-center gap-1.5 text-xs font-semibold text-[#475569] hover:text-[#0F766E]"
        >
          <History size={14} />
          Xem lịch sử phản hồi
        </Link>
      </div>

      {notLinked && (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa xem được hồ sơ chờ xử lý. Vui lòng liên hệ Bộ phận Kinh doanh để được xác nhận liên kết."
          className="mb-4"
        />
      )}

      {unavailableMessage && (
        <Card className="max-w-xl">
          <AlertBanner
            type="warning"
            title="Không thể mở hồ sơ này"
            message={unavailableMessage}
            className="mb-4"
          />
          <Button
            variant="secondary"
            icon={ArrowLeft}
            onClick={() => navigate('/cong-khach-hang/ho-so-cho-xu-ly')}
          >
            Quay lại danh sách hồ sơ chờ xử lý
          </Button>
        </Card>
      )}

      {error && (
        <Card className="mb-4">
          <ErrorState title="Không tải được chi tiết hồ sơ" message={error} onRetry={() => loadDetail()} />
        </Card>
      )}

      {confirmSuccess && (
        <Card className="mb-6 border-[#86EFAC] bg-[#F0FDF4]">
          <div className="space-y-3">
            <div className="flex items-start gap-3">
              <CheckCircle2 size={22} className="text-[#15803D] shrink-0 mt-0.5" />
              <div>
                <h2 className="text-base font-heading font-bold text-[#14532D]">
                  {copy.confirmedTitle(confirmSuccess.documentCode)}
                </h2>
                <p className="mt-1 text-sm text-[#166534]">
                  Thời điểm xác nhận: <strong>{formatDateTime(confirmSuccess.confirmedAt)}</strong> ·{' '}
                  {copy.versionLabel}:{' '}
                  <strong>v{confirmSuccess.confirmedVersion}</strong>.
                </p>
                <p className="mt-1 text-sm text-[#166534]">{confirmSuccess.nextStep}</p>
              </div>
            </div>
            <div>
              <Button
                variant="secondary"
                icon={ArrowLeft}
                onClick={() => navigate('/cong-khach-hang/ho-so-cho-xu-ly')}
              >
                Quay lại danh sách hồ sơ chờ xử lý
              </Button>
            </div>
          </div>
        </Card>
      )}

      {feedbackSuccess && (
        <Card className="mb-6 border-[#99F6E4] bg-[#F0FDFA]">
          <div className="space-y-3">
            <div className="flex items-start gap-3">
              <Send size={20} className="text-[#0F766E] shrink-0 mt-0.5" />
              <div>
                <h2 className="text-base font-heading font-bold text-[#0F172A]">
                  Đã tiếp nhận phản hồi — Mã tiếp nhận: {feedbackSuccess.requestCode}
                </h2>
                <p className="mt-1 text-sm text-[#334155]">
                  Trạng thái: <strong>Đã tiếp nhận — Chờ {copy.department} xử lý</strong>. {copy.feedbackResult}
                </p>
              </div>
            </div>
            <div className="flex flex-wrap gap-2">
              <Button
                variant="primary"
                icon={History}
                onClick={() => navigate('/cong-khach-hang/ho-so-cho-xu-ly?tab=feedbacks')}
              >
                Mở lịch sử phản hồi
              </Button>
              <Button
                variant="secondary"
                icon={ArrowLeft}
                onClick={() => navigate('/cong-khach-hang/ho-so-cho-xu-ly')}
              >
                Quay lại danh sách chờ xử lý
              </Button>
            </div>
          </div>
        </Card>
      )}

      {loading && (
        <Card>
          <LoadingState message="Đang tải chi tiết hồ sơ…" />
        </Card>
      )}

      {!loading && !notLinked && !unavailableMessage && detail && (
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
          <div className="lg:col-span-2 space-y-6">
            <Card
              title={`${detail.documentCode} — ${detail.title}`}
              subtitle={
                isProductionPeriod || isPaymentSheet
                  ? `${DOC_TYPE_LABELS[detail.documentType]} · ${copy.versionLabel} v${detail.version}`
                  : `${DOC_TYPE_LABELS[detail.documentType] ?? detail.documentType} · Phiên bản nội dung v${detail.contentVersion}`
              }
              headerAction={<Badge status={statusMeta.badge} text={statusMeta.label} />}
            >
              <dl className="grid grid-cols-1 gap-4 text-sm sm:grid-cols-2">
                <div>
                  <dt className="text-xs text-[#64748B]">Loại hồ sơ</dt>
                  <dd className="mt-0.5 font-semibold text-[#0F172A]">
                    {DOC_TYPE_LABELS[detail.documentType] ?? detail.documentType}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs text-[#64748B]">Trạng thái hợp đồng</dt>
                  <dd className="mt-0.5 font-medium text-[#0F172A]">
                    {CONTRACT_STATUS_LABELS[detail.contractStatus] ?? detail.contractStatus}
                  </dd>
                </div>
                {detail.parentContractCode && (
                  <div className="sm:col-span-2">
                    <dt className="text-xs text-[#64748B]">Hợp đồng gốc</dt>
                    <dd className="mt-0.5 font-semibold text-[#0F172A]">
                      {detail.parentContractCode}
                      {detail.parentContractName ? ` — ${detail.parentContractName}` : ''}
                    </dd>
                  </div>
                )}
                <div>
                  <dt className="text-xs text-[#64748B]">
                    {isProductionPeriod || isPaymentSheet ? 'Khoảng thời gian kỳ sản lượng' : 'Thời gian hiệu lực'}
                  </dt>
                  <dd className="mt-0.5 text-[#0F172A] tabular-nums">
                    {formatDate(detail.effectiveDate)} – {formatDate(detail.expiryDate)}
                  </dd>
                </div>
                {isProductionPeriod ? (
                  <div>
                    <dt className="text-xs text-[#64748B]">Phiên bản bản kê</dt>
                    <dd className="mt-0.5 font-semibold text-[#0F172A] tabular-nums">
                      v{detail.version} ({detail.productionVolumeLines?.length ?? 0} dòng chứng từ)
                    </dd>
                  </div>
                ) : (
                  <div>
                    <dt className="text-xs text-[#64748B]">{isPaymentSheet ? 'Tổng tiền thanh toán' : 'Giá trị hợp đồng'}</dt>
                    <dd className="mt-0.5 font-semibold text-[#0F172A] tabular-nums">
                      {formatMoney(isPaymentSheet ? detail.paymentSheet?.grandTotal : detail.contractValue, detail.currency)}
                    </dd>
                  </div>
                )}
                <div>
                  <dt className="text-xs text-[#64748B]">Ngày gửi</dt>
                  <dd className="mt-0.5 text-[#0F172A] tabular-nums">{formatDateTime(detail.sentAt)}</dd>
                </div>
                <div>
                  <dt className="text-xs text-[#64748B]">Thời hạn xử lý</dt>
                  <dd className={`mt-0.5 tabular-nums font-medium ${isOverdue(detail.dueDate) ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
                    {detail.dueDate ? formatDateTime(detail.dueDate) : 'Không giới hạn'}
                    {isOverdue(detail.dueDate) && ' (Đã quá hạn)'}
                  </dd>
                </div>
                {detail.ownerName && (
                  <div className="sm:col-span-2">
                    <dt className="text-xs text-[#64748B]">Chuyên viên phụ trách</dt>
                    <dd className="mt-0.5 text-[#0F172A]">{detail.ownerName}</dd>
                  </div>
                )}
                {!isProductionPeriod && !isPaymentSheet && (
                  <>
                    <div className="sm:col-span-2 pt-2 border-t border-[#F1F5F9]">
                      <dt className="text-xs font-medium text-[#64748B]">Điều khoản thanh toán</dt>
                      <dd className="mt-1 whitespace-pre-line text-[#334155]">
                        {detail.paymentTerms || 'Không có ghi chú.'}
                      </dd>
                    </div>
                    <div className="sm:col-span-2">
                      <dt className="text-xs font-medium text-[#64748B]">Điều khoản dịch vụ</dt>
                      <dd className="mt-1 whitespace-pre-line text-[#334155]">
                        {detail.serviceTerms || 'Không có ghi chú.'}
                      </dd>
                    </div>
                  </>
                )}
              </dl>
            </Card>

            {isPaymentSheet && detail.paymentSheet && (
              <Card
                title="Chi tiết Dòng thanh toán"
                subtitle={`Tiền trước thuế ${formatMoney(detail.paymentSheet.subtotal, detail.currency)} · Thuế ${formatMoney(detail.paymentSheet.totalTax, detail.currency)}`}
                headerAction={
                  detail.paymentSheet.isAdjustment ? (
                    <Badge status="warning" text={isCancellationSheet ? 'Bảng hủy' : 'Hồ sơ điều chỉnh'} />
                  ) : null
                }
                bodyClassName="p-0"
              >
                {detail.paymentSheet.isAdjustment && (
                  <p className="border-b border-[#CBD5E1] px-6 py-4 text-sm text-[#475569]">
                    {isCancellationSheet ? 'Hủy' : 'Điều chỉnh'} bảng thanh toán{' '}
                    <strong className="font-semibold text-[#0F172A]">{detail.paymentSheet.originalPaymentSheetCode}</strong>
                    {detail.paymentSheet.adjustmentReason && `. Lý do: ${detail.paymentSheet.adjustmentReason}`}
                  </p>
                )}
                <PaymentSheetLinesTable lines={detail.paymentSheet.lines} />
              </Card>
            )}

            {isProductionPeriod && (
              <>
                <Card
                  title="Tổng hợp sản lượng theo dịch vụ"
                  subtitle="Số liệu cộng dồn theo từng dịch vụ phát sinh trong kỳ để quý khách đối chiếu"
                  bodyClassName="p-0"
                >
                  {!detail.productionSummaryLines || detail.productionSummaryLines.length === 0 ? (
                    <p className="p-6 text-sm text-[#64748B]">Chưa có dữ liệu tổng hợp sản lượng.</p>
                  ) : (
                    <div className="overflow-x-auto">
                      <table className="w-full text-sm text-left">
                        <thead className="bg-[#F8FAFC] text-xs font-semibold text-[#64748B] border-b border-[#E2E8F0]">
                          <tr>
                            <th className="px-4 py-2.5">Mã dịch vụ</th>
                            <th className="px-4 py-2.5">Tên dịch vụ</th>
                            <th className="px-4 py-2.5">ĐVT</th>
                            <th className="px-4 py-2.5 text-right">Số dòng</th>
                            <th className="px-4 py-2.5 text-right">Tổng số lượng</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-[#F1F5F9]">
                          {detail.productionSummaryLines.map((line) => (
                            <tr key={line.serviceId}>
                              <td className="px-4 py-2.5 font-semibold text-[#0F172A]">{line.serviceCode}</td>
                              <td className="px-4 py-2.5 text-[#0F172A]">{line.serviceName}</td>
                              <td className="px-4 py-2.5 text-[#475569]">{line.unit}</td>
                              <td className="px-4 py-2.5 text-right tabular-nums text-[#334155]">{line.voucherCount}</td>
                              <td className="px-4 py-2.5 text-right tabular-nums font-semibold text-[#0F172A]">
                                {Number(line.totalQuantity).toLocaleString('vi-VN')}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </Card>

                <Card
                  title={`Chi tiết chứng từ sản lượng (${detail.productionVolumeLines?.length ?? 0})`}
                  subtitle="Danh sách chi tiết từng lần thực hiện dịch vụ trong kỳ"
                  bodyClassName="p-0"
                >
                  {!detail.productionVolumeLines || detail.productionVolumeLines.length === 0 ? (
                    <p className="p-6 text-sm text-[#64748B]">Chưa có dòng chứng từ chi tiết.</p>
                  ) : (
                    <div className="overflow-x-auto">
                      <table className="w-full text-sm text-left">
                        <thead className="bg-[#F8FAFC] text-xs font-semibold text-[#64748B] border-b border-[#E2E8F0]">
                          <tr>
                            <th className="px-4 py-2.5">Ngày phát sinh</th>
                            <th className="px-4 py-2.5">Dịch vụ</th>
                            <th className="px-4 py-2.5">Số chứng từ</th>
                            <th className="px-4 py-2.5 text-right">Số lượng</th>
                            <th className="px-4 py-2.5">ĐVT</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-[#F1F5F9]">
                          {detail.productionVolumeLines.map((row) => (
                            <tr key={row.id}>
                              <td className="px-4 py-2.5 tabular-nums whitespace-nowrap">{formatDate(row.occurrenceDate)}</td>
                              <td className="px-4 py-2.5">
                                <span className="font-semibold text-[#0F172A]">{row.serviceCode}</span>
                                <span className="text-[#475569]"> — {row.serviceName}</span>
                              </td>
                              <td className="px-4 py-2.5 text-[#0F172A]">{row.documentNumber || '—'}</td>
                              <td className="px-4 py-2.5 text-right tabular-nums font-semibold text-[#0F172A]">
                                {Number(row.quantity).toLocaleString('vi-VN')}
                              </td>
                              <td className="px-4 py-2.5 text-[#475569]">{row.unit}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </Card>
              </>
            )}

            <Card
              title="Tệp đính kèm"
              subtitle="Vui lòng rà soát đầy đủ nội dung các tệp đính kèm trước khi xác nhận."
              headerAction={<Paperclip size={18} className="text-[#64748B]" />}
            >
              {!detail.attachments || detail.attachments.length === 0 ? (
                <p className="text-sm text-[#64748B]">Hồ sơ chưa có tệp đính kèm.</p>
              ) : (
                <ul className="divide-y divide-[#F1F5F9]">
                  {detail.attachments.map((file) => {
                    const isBusy = downloadingId === file.id;
                    return (
                      <li key={file.id} className="flex flex-wrap items-center justify-between gap-3 py-3 first:pt-0 last:pb-0">
                        <div className="flex items-center gap-3 min-w-0">
                          <div className="w-9 h-9 rounded bg-[#F1F5F9] flex items-center justify-center text-[#0F766E] shrink-0">
                            <FileText size={18} />
                          </div>
                          <div className="min-w-0">
                            <p className="text-sm font-medium text-[#0F172A] truncate">{file.fileName}</p>
                            <p className="text-xs text-[#64748B]">
                              {formatFileSize(file.sizeBytes)} · Tải lên {formatDateTime(file.uploadedAt)}
                            </p>
                          </div>
                        </div>
                        <div className="flex items-center gap-2">
                          <Button
                            type="button"
                            variant="secondary"
                            icon={ExternalLink}
                            disabled={isBusy}
                            onClick={() => handleAttachmentAction(file, 'preview')}
                          >
                            Xem
                          </Button>
                          <Button
                            type="button"
                            variant="secondary"
                            icon={Download}
                            disabled={isBusy}
                            onClick={() => handleAttachmentAction(file, 'download')}
                          >
                            Tải xuống
                          </Button>
                        </div>
                      </li>
                    );
                  })}
                </ul>
              )}
            </Card>

            {showFeedbackForm && canFeedback && (
              <Card
                title={copy.feedbackTitle}
                subtitle={copy.feedbackSubtitle}
                headerAction={<MessageSquareWarning size={18} className="text-[#B45309]" />}
              >
                <form onSubmit={handleFeedbackSubmit} className="space-y-4">

                  <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                    <div>
                      <label htmlFor="feedback-type" className="block text-xs font-medium text-[#475569] mb-1">
                        Loại phản hồi <span className="text-[#BE123C]">*</span>
                      </label>
                      <select
                        id="feedback-type"
                        value={feedbackType}
                        onChange={(event) => {
                          setFeedbackType(event.target.value);
                          feedbackKeyRef.current = null;
                        }}
                        disabled={feedbackSubmitting}
                        className="w-full h-10 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:border-[#0F766E] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20"
                      >
                        {FEEDBACK_TYPE_OPTIONS.map((option) => (
                          <option key={option.value} value={option.value}>
                            {option.label}
                          </option>
                        ))}
                      </select>
                      {feedbackFieldErrors.feedbackType && (
                        <p className="mt-1 text-xs text-[#BE123C]">{feedbackFieldErrors.feedbackType}</p>
                      )}
                    </div>

                    <div>
                      <label htmlFor="target-section" className="block text-xs font-medium text-[#475569] mb-1">
                        {copy.targetLabel}
                      </label>
                      <input
                        id="target-section"
                        type="text"
                        maxLength={200}
                        value={targetSection}
                        onChange={(event) => {
                          setTargetSection(event.target.value);
                          feedbackKeyRef.current = null;
                        }}
                        disabled={feedbackSubmitting}
                        placeholder={copy.targetPlaceholder}
                        className="w-full h-10 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:border-[#0F766E] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20"
                      />
                      {feedbackFieldErrors.targetSection && (
                        <p className="mt-1 text-xs text-[#BE123C]">{feedbackFieldErrors.targetSection}</p>
                      )}
                    </div>
                  </div>

                  <div>
                    <label htmlFor="feedback-content" className="block text-xs font-medium text-[#475569] mb-1">
                      Ý kiến / Lý do đề nghị chỉnh sửa <span className="text-[#BE123C]">*</span>
                    </label>
                    <textarea
                      id="feedback-content"
                      rows={4}
                      maxLength={4000}
                      value={feedbackContent}
                      onChange={(event) => {
                        setFeedbackContent(event.target.value);
                        feedbackKeyRef.current = null;
                      }}
                      disabled={feedbackSubmitting}
                      placeholder="Nêu rõ nội dung chưa chính xác hoặc cần giải thích/chỉnh sửa..."
                      className="w-full rounded border border-[#CBD5E1] bg-white px-3 py-2 text-sm text-[#0F172A] focus:border-[#0F766E] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20"
                    />
                    {feedbackFieldErrors.content && (
                      <p className="mt-1 text-xs text-[#BE123C]">{feedbackFieldErrors.content}</p>
                    )}
                  </div>

                  <div>
                    <label htmlFor="feedback-files" className="block text-xs font-medium text-[#475569] mb-1">
                      Tài liệu minh chứng đính kèm (tùy chọn — tối đa 10 tệp, 10 MB/tệp)
                    </label>
                    <input
                      id="feedback-files"
                      type="file"
                      multiple
                      accept={ALLOWED_EXTENSIONS.join(',')}
                      onChange={handleFilesChange}
                      disabled={feedbackSubmitting}
                      className="block w-full text-sm text-[#475569] file:mr-3 file:rounded file:border file:border-[#CBD5E1] file:bg-[#F8FAFC] file:px-3 file:py-1.5 file:text-xs file:font-semibold file:text-[#0F172A] hover:file:bg-[#F1F5F9]"
                    />
                    <p className="mt-1 text-xs text-[#64748B]">
                      Định dạng hỗ trợ: {ALLOWED_EXTENSIONS.join(', ')}.
                    </p>
                    {feedbackFieldErrors.files && (
                      <p className="mt-1 text-xs text-[#BE123C]">{feedbackFieldErrors.files}</p>
                    )}

                    {selectedFiles.length > 0 && (
                      <ul className="mt-2 space-y-1.5">
                        {selectedFiles.map((file, index) => (
                          <li
                            key={`${file.name}-${file.size}-${index}`}
                            className="flex items-center justify-between rounded border border-[#E2E8F0] bg-[#F8FAFC] px-3 py-2 text-xs"
                          >
                            <span className="truncate text-[#0F172A]">
                              {file.name} <span className="text-[#64748B]">({formatFileSize(file.size)})</span>
                            </span>
                            <button
                              type="button"
                              disabled={feedbackSubmitting}
                              onClick={() => handleRemoveFile(index)}
                              className="ml-2 text-[#64748B] hover:text-[#BE123C]"
                              aria-label={`Xóa tệp ${file.name}`}
                            >
                              <Trash2 size={14} />
                            </button>
                          </li>
                        ))}
                      </ul>
                    )}
                  </div>

                  <div className="flex items-center justify-end gap-2 pt-2 border-t border-[#F1F5F9]">
                    <Button
                      type="button"
                      variant="secondary"
                      disabled={feedbackSubmitting}
                      onClick={() => setShowFeedbackForm(false)}
                    >
                      Hủy
                    </Button>
                    <Button type="submit" variant="primary" icon={Send} disabled={feedbackSubmitting}>
                      {feedbackSubmitting ? 'Đang gửi phản hồi...' : 'Gửi phản hồi'}
                    </Button>
                  </div>
                </form>
              </Card>
            )}
          </div>

          <div className="lg:col-span-1 space-y-4">
            <Card title="Hành động cần thực hiện" subtitle="Thao tác được phép trên hồ sơ này">
              <div className="space-y-3">
                {canConfirm && (
                  <Button
                    type="button"
                    variant="primary"
                    icon={CheckCircle2}
                    className="w-full justify-center"
                    onClick={handleOpenConfirmModal}
                  >
                    {copy.confirmAction}
                  </Button>
                )}

                {canSign && (
                  <div className="rounded-lg border border-[#99F6E4] bg-[#F0FDFA] p-3 text-xs text-[#115E59] space-y-2.5">
                    <div className="space-y-1">
                      <p className="font-semibold">Đang ở lượt Khách hàng ký điện tử</p>
                      <p>
                        Hồ sơ đã sẵn sàng ký điện tử. Quý khách có thể mở trực tiếp trang ký điện tử để xem bản PDF, xác thực OTP và hoàn tất chữ ký.
                      </p>
                    </div>
                    {detail?.signingSessionId && (
                      <Button
                        type="button"
                        variant="primary"
                        icon={ExternalLink}
                        className="w-full justify-center"
                        onClick={() => navigate(`/cong-khach-hang/ky-dien-tu/${encodeURIComponent(detail.signingSessionId)}`)}
                      >
                        Mở trang ký điện tử
                      </Button>
                    )}
                  </div>
                )}

                {canFeedback && (
                  <Button
                    type="button"
                    variant="secondary"
                    icon={MessageSquareWarning}
                    className="w-full justify-center"
                    onClick={() => setShowFeedbackForm((prev) => !prev)}
                  >
                    {showFeedbackForm ? 'Ẩn biểu mẫu phản hồi' : copy.feedbackAction}
                  </Button>
                )}

                {!canConfirm && !canSign && !canFeedback && (
                  <p className="text-xs text-[#64748B]">
                    Hồ sơ đã được xử lý trong phiên này.
                  </p>
                )}

                <p className="text-xs text-[#64748B] pt-2 border-t border-[#F1F5F9]">
                  Nếu phát hiện thông tin chưa chính xác, quý khách không cần xác nhận mà chọn{' '}
                  <strong>{copy.feedbackAction}</strong>{' '}
                  để gửi yêu cầu tới {copy.department}.
                </p>
              </div>
            </Card>

            {detail.feedbackHistory && detail.feedbackHistory.length > 0 && (
              <Card
                title="Phản hồi trước đó"
                subtitle={`${detail.feedbackHistory.length} phản hồi đã gửi cho hồ sơ này`}
              >
                <ul className="space-y-3 text-xs">
                  {detail.feedbackHistory.map((item) => (
                    <li key={item.id} className="rounded-lg border border-[#E2E8F0] bg-[#F8FAFC] p-3 space-y-1">
                      <div className="flex items-center justify-between gap-2">
                        <span className="font-semibold text-[#0F172A]">{item.requestCode}</span>
                        <span className="text-[#64748B]">{formatDateTime(item.createdAt)}</span>
                      </div>
                      <p className="font-medium text-[#0F766E]">
                        {FEEDBACK_TYPE_LABELS[item.feedbackType] ?? item.reason ?? item.feedbackType}
                      </p>
                      <p className="text-[#334155] whitespace-pre-line">{item.content}</p>
                    </li>
                  ))}
                </ul>
              </Card>
            )}
          </div>
        </div>
      )}

      {showConfirmModal && detail && (
        <ConfirmModal
          documentDetail={detail}
          submitting={confirmSubmitting}
          onNoteChange={() => {
            confirmKeyRef.current = null;
          }}
          onCancel={() => setShowConfirmModal(false)}
          onConfirm={handleConfirmSubmit}
        />
      )}
    </CustomerPortalLayout>
  );
}

function CustomerPendingDocumentsOverview() {
  const location = useLocation();
  const navigate = useNavigate();
  const searchParams = new URLSearchParams(location.search);
  const initialTab = searchParams.get('tab') === 'feedbacks' ? 'feedbacks' : 'pending';

  const [activeTab, setActiveTab] = useState(initialTab);
  const [docTypeFilter, setDocTypeFilter] = useState('');
  const [searchText, setSearchText] = useState('');

  const [pendingItems, setPendingItems] = useState([]);
  const [feedbackItems, setFeedbackItems] = useState([]);
  const [notLinked, setNotLinked] = useState(false);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [reloadKey, setReloadKey] = useState(0);
  const [downloadingId, setDownloadingId] = useState(null);

  useEffect(() => {
    const tabParam = new URLSearchParams(location.search).get('tab');
    setActiveTab(tabParam === 'feedbacks' ? 'feedbacks' : 'pending');
  }, [location.search]);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError('');
    setNotLinked(false);

    async function load() {
      try {
        const [pendingRes, feedbackRes] = await Promise.all([
          getCustomerPendingDocuments({ documentType: docTypeFilter }, { signal: controller.signal }),
          getCustomerFeedbacks({ documentType: docTypeFilter }, { signal: controller.signal }),
        ]);
        if (controller.signal.aborted) return;
        setPendingItems(pendingRes?.items ?? []);
        setFeedbackItems(feedbackRes?.items ?? []);
      } catch (err) {
        if (err.name === 'AbortError' || controller.signal.aborted) return;
        if (err?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else {
          setError(err?.message || 'Không tải được dữ liệu hồ sơ chờ xử lý.');
        }
      } finally {
        if (!controller.signal.aborted) setLoading(false);
      }
    }

    load();
    return () => controller.abort();
  }, [docTypeFilter, reloadKey]);

  const filteredPending = useMemo(() => {
    const keyword = searchText.trim().toLowerCase();
    if (!keyword) return pendingItems;
    return pendingItems.filter((item) =>
      item.documentCode?.toLowerCase().includes(keyword)
      || item.title?.toLowerCase().includes(keyword)
      || item.parentContractCode?.toLowerCase().includes(keyword)
    );
  }, [pendingItems, searchText]);

  const filteredFeedbacks = useMemo(() => {
    const keyword = searchText.trim().toLowerCase();
    if (!keyword) return feedbackItems;
    return feedbackItems.filter((item) =>
      item.requestCode?.toLowerCase().includes(keyword)
      || item.documentCode?.toLowerCase().includes(keyword)
      || item.content?.toLowerCase().includes(keyword)
    );
  }, [feedbackItems, searchText]);

  const switchTab = (nextTab) => {
    setActiveTab(nextTab);
    navigate(
      nextTab === 'feedbacks'
        ? '/cong-khach-hang/ho-so-cho-xu-ly?tab=feedbacks'
        : '/cong-khach-hang/ho-so-cho-xu-ly',
      { replace: true }
    );
  };

  const handleDownloadFeedbackFile = async (requestId, attachment) => {
    setDownloadingId(attachment.id);
    try {
      const result = await downloadCustomerFeedbackAttachment(requestId, attachment.id);
      if (result) {
        triggerBlobAction(result.blob, attachment.fileName, 'download');
      }
    } catch (err) {
      showToast({ type: 'error', title: 'Không tải được tệp minh chứng', message: err?.message });
    } finally {
      setDownloadingId(null);
    }
  };

  return (
    <CustomerPortalLayout
      title="Hồ sơ chờ xử lý"
      subtitle="Xem danh sách Hợp đồng, Phụ lục, Bản kê sản lượng và Bảng thanh toán đang chờ quý khách xác nhận hoặc phản hồi, cùng lịch sử phản hồi đã gửi."
    >
      {notLinked && (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa xem được danh sách hồ sơ chờ xử lý. Vui lòng liên hệ Bộ phận Kinh doanh để được xác nhận liên kết."
          className="mb-4"
        />
      )}

      {!notLinked && (
        <>
          <Card className="mb-6">
            <div className="flex flex-wrap items-center justify-between gap-3 pb-4 border-b border-[#F1F5F9]">
              <div className="inline-flex items-center gap-1 rounded-lg bg-[#F1F5F9] p-1 text-xs font-medium">
                <button
                  type="button"
                  onClick={() => switchTab('pending')}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-md transition-colors ${
                    activeTab === 'pending'
                      ? 'bg-white text-[#0F766E] shadow-xs font-semibold'
                      : 'text-[#475569] hover:text-[#0F172A]'
                  }`}
                >
                  <Inbox size={14} />
                  Hồ sơ chờ xử lý ({pendingItems.length})
                </button>
                <button
                  type="button"
                  onClick={() => switchTab('feedbacks')}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-md transition-colors ${
                    activeTab === 'feedbacks'
                      ? 'bg-white text-[#0F766E] shadow-xs font-semibold'
                      : 'text-[#475569] hover:text-[#0F172A]'
                  }`}
                >
                  <History size={14} />
                  Lịch sử phản hồi ({feedbackItems.length})
                </button>
              </div>
            </div>

            <div className="mt-4 grid grid-cols-1 gap-3 md:grid-cols-3">
              <div className="md:col-span-2">
                <label className="block text-xs font-medium text-[#64748B] mb-1">
                  Tìm kiếm
                </label>
                <div className="relative">
                  <Search size={15} className="absolute left-3 top-1/2 -translate-y-1/2 text-[#94A3B8]" />
                  <input
                    type="text"
                    value={searchText}
                    onChange={(event) => setSearchText(event.target.value)}
                    placeholder={
                      activeTab === 'pending'
                        ? 'Tìm theo mã hồ sơ, tiêu đề hoặc mã hợp đồng gốc...'
                        : 'Tìm theo mã tiếp nhận YC-..., mã hồ sơ hoặc nội dung phản hồi...'
                    }
                    className="w-full h-10 pl-9 pr-3 border border-[#CBD5E1] rounded bg-white text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20 focus:border-[#0F766E]"
                  />
                </div>
              </div>

              <div>
                <label className="block text-xs font-medium text-[#64748B] mb-1">
                  Loại hồ sơ
                </label>
                <select
                  value={docTypeFilter}
                  onChange={(event) => setDocTypeFilter(event.target.value)}
                  className="w-full h-10 px-3 border border-[#CBD5E1] rounded bg-white text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20 focus:border-[#0F766E]"
                >
                  <option value="">Tất cả loại hồ sơ</option>
                  <option value="Contract">Hợp đồng</option>
                  <option value="Addendum">Phụ lục</option>
                  <option value="ProductionPeriod">Sản lượng</option>
                  <option value="PaymentSheet">Bảng thanh toán</option>
                </select>
              </div>
            </div>
          </Card>

          {loading ? (
            <Card>
              <LoadingState message="Đang tải danh sách…" />
            </Card>
          ) : error ? (
            <Card>
              <ErrorState title="Không tải được danh sách hồ sơ" message={error} onRetry={() => setReloadKey((key) => key + 1)} />
            </Card>
          ) : activeTab === 'pending' ? (
            filteredPending.length === 0 ? (
              <Card>
                <EmptyState
                  title={searchText.trim() || docTypeFilter
                    ? 'Không tìm thấy hồ sơ chờ xử lý phù hợp với bộ lọc'
                    : 'Hiện không có hồ sơ nào đang chờ quý khách xử lý'}
                  hint={searchText.trim() || docTypeFilter
                    ? 'Hãy thử thay đổi bộ lọc hoặc xóa từ khóa tìm kiếm.'
                    : 'Khi bộ phận phụ trách gửi Hợp đồng, Phụ lục, Bản kê sản lượng hoặc Bảng thanh toán cần xác nhận, hồ sơ sẽ hiển thị tại đây.'}
                />
              </Card>
            ) : (
              <Card bodyClassName="p-0">
                <div className="overflow-x-auto">
                  <table className="w-full text-sm">
                    <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#64748B] border-b border-[#E2E8F0]">
                      <tr>
                        <th className="px-6 py-3">Loại hồ sơ</th>
                        <th className="px-6 py-3">Mã &amp; Tên hồ sơ</th>
                        <th className="px-6 py-3">Trạng thái</th>
                        <th className="px-6 py-3">Ngày gửi / Thời hạn</th>
                        <th className="px-6 py-3">Hành động cần làm</th>
                        <th className="px-6 py-3 text-right">Thao tác</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[#F1F5F9]">
                      {filteredPending.map((item) => {
                        const statusMeta = PENDING_STATUS_META[item.status] ?? { badge: 'draft', label: item.status };
                        const overdue = isOverdue(item.dueDate);
                        const detailUrl = `/cong-khach-hang/ho-so-cho-xu-ly/${encodeURIComponent(item.documentType)}/${encodeURIComponent(item.documentId)}`;
                        return (
                          <tr key={`${item.documentType}-${item.documentId}`} className="hover:bg-[#F8FAFC]">
                            <td className="px-6 py-3 whitespace-nowrap">
                              <span className="inline-flex items-center rounded bg-[#F1F5F9] px-2 py-0.5 text-xs font-semibold text-[#334155]">
                                {DOC_TYPE_LABELS[item.documentType] ?? item.documentType}
                              </span>
                            </td>
                            <td className="px-6 py-3">
                              <Link to={detailUrl} className="font-semibold text-[#0F766E] hover:underline">
                                {item.documentCode}
                              </Link>
                              <p className="text-xs text-[#334155] mt-0.5">{item.title}</p>
                              {item.parentContractCode && (
                                <p className="text-xs text-[#64748B]">Hợp đồng gốc: {item.parentContractCode}</p>
                              )}
                            </td>
                            <td className="px-6 py-3 whitespace-nowrap">
                              <Badge status={statusMeta.badge} text={statusMeta.label} />
                            </td>
                            <td className="px-6 py-3 text-xs tabular-nums whitespace-nowrap">
                              <div className="text-[#475569]">Gửi: {formatDateTime(item.sentAt)}</div>
                              <div className={`mt-0.5 inline-flex items-center gap-1 ${overdue ? 'font-semibold text-[#BE123C]' : 'text-[#64748B]'}`}>
                                <CalendarClock size={12} />
                                Hạn: {item.dueDate ? formatDateTime(item.dueDate) : 'Không giới hạn'}
                              </div>
                            </td>
                            <td className="px-6 py-3">
                              <div className="flex flex-wrap gap-1.5">
                                {(item.allowedActions ?? []).map((action) => (
                                  <span
                                    key={action}
                                    className="inline-flex items-center rounded-full bg-[#F0FDFA] border border-[#99F6E4] px-2.5 py-0.5 text-xs font-medium text-[#115E59]"
                                  >
                                    {ACTION_LABELS[action] ?? action}
                                  </span>
                                ))}
                              </div>
                            </td>
                            <td className="px-6 py-3 text-right whitespace-nowrap">
                              <Link
                                to={detailUrl}
                                className="inline-flex items-center gap-1 rounded border border-[#0F766E] px-3 py-1.5 text-xs font-semibold text-[#0F766E] hover:bg-[#F0FDFA] transition-colors"
                              >
                                Xem chi tiết
                              </Link>
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              </Card>
            )
          ) : filteredFeedbacks.length === 0 ? (
            <Card>
              <EmptyState
                icon={History}
                title="Chưa có lịch sử phản hồi nào"
                hint="Các phản hồi hoặc đề nghị chỉnh sửa hồ sơ quý khách đã gửi sẽ hiển thị tại đây."
              />
            </Card>
          ) : (
            <div className="space-y-4">
              {filteredFeedbacks.map((item) => {
                const meta = FEEDBACK_STATUS_META[item.status] ?? { badge: 'draft', label: item.status };
                return (
                  <Card key={item.id}>
                    <div className="flex flex-wrap items-start justify-between gap-3 pb-3 border-b border-[#F1F5F9]">
                      <div>
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="text-sm font-heading font-bold text-[#0F172A]">
                            {item.requestCode}
                          </span>
                          <span className="rounded bg-[#F1F5F9] px-2 py-0.5 text-xs font-semibold text-[#334155]">
                            {DOC_TYPE_LABELS[item.documentType] ?? item.documentType}
                            {item.documentCode ? ` · ${item.documentCode}` : ''}
                          </span>
                        </div>
                        <p className="mt-1 text-xs text-[#64748B]">
                          Gửi lúc {formatDateTime(item.createdAt)} ·{' '}
                          <span className="font-medium text-[#0F766E]">
                            {FEEDBACK_TYPE_LABELS[item.feedbackType] ?? item.reason ?? item.feedbackType}
                          </span>
                        </p>
                      </div>
                      <Badge status={meta.badge} text={meta.label} />
                    </div>

                    <p className="mt-3 text-sm text-[#334155] whitespace-pre-line">{item.content}</p>

                    {item.attachments && item.attachments.length > 0 && (
                      <div className="mt-3 pt-3 border-t border-[#F1F5F9]">
                        <p className="text-xs font-medium text-[#64748B] mb-2">Tệp minh chứng đã đính kèm:</p>
                        <div className="flex flex-wrap gap-2">
                          {item.attachments.map((file) => (
                            <button
                              key={file.id}
                              type="button"
                              disabled={downloadingId === file.id}
                              onClick={() => handleDownloadFeedbackFile(item.id, file)}
                              className="inline-flex items-center gap-1.5 rounded border border-[#CBD5E1] bg-[#F8FAFC] px-2.5 py-1 text-xs font-medium text-[#0F172A] hover:bg-[#F1F5F9] disabled:opacity-50"
                            >
                              <Download size={12} className="text-[#0F766E]" />
                              {file.fileName}
                              <span className="text-[#64748B]">({formatFileSize(file.sizeBytes)})</span>
                            </button>
                          ))}
                        </div>
                      </div>
                    )}
                  </Card>
                );
              })}
            </div>
          )}
        </>
      )}
    </CustomerPortalLayout>
  );
}

export default function CustomerPendingDocumentsPage() {
  const { documentType, documentId } = useParams();
  const location = useLocation();

  if (!isCustomerAuthenticated()) {
    const redirect = encodeURIComponent(`${location.pathname}${location.search}`);
    return <Navigate to={`/cong-khach-hang/dang-nhap?redirect=${redirect}`} replace />;
  }

  if (documentType && documentId) {
    return (
      <CustomerPendingDocumentDetailView
        key={`${documentType}-${documentId}`}
        documentType={documentType}
        documentId={documentId}
      />
    );
  }

  return <CustomerPendingDocumentsOverview />;
}
