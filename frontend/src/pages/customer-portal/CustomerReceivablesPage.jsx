import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, Navigate, useLocation, useNavigate, useParams, useSearchParams } from 'react-router';
import {
  ArrowLeft,
  CheckCircle2,
  Download,
  FileCheck2,
  FilePlus2,
  MessageSquarePlus,
  Paperclip,
  RefreshCw,
  Search,
  Send,
  Trash2,
} from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import AlertBanner from '../../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../../components/ui/ListState';
import { showToast } from '../../services/feedback';
import Badge from '../../components/ui/Badge';
import Button from '../../components/ui/Button';
import Card from '../../components/ui/Card';
import DateField, { dmyToIso, isoToDmy } from '../../components/ui/DateField';
import FormDraftBanner from '../../components/ui/FormDraftBanner';
import InputField from '../../components/ui/InputField';
import Modal from '../../components/ui/Modal';
import TextareaField from '../../components/ui/TextareaField';
import useFormDraft from '../../hooks/useFormDraft';
import { takePickedFiles } from '../../services/attachmentPicker';
import {
  addCustomerReceivableReconciliationMessage,
  createIdempotencyKey,
  downloadCustomerReceivablePaymentAttachment,
  downloadCustomerReconciliationAttachment,
  getCustomerAccount,
  getCustomerReceivableDetail,
  getCustomerReceivableReconciliationDetail,
  getCustomerReceivableReconciliations,
  getCustomerReceivables,
  isCustomerAuthenticated,
  submitCustomerReceivableReconciliation,
} from '../../services/customerApi';
import { formatCurrencyAmount, formatUtcDate, formatUtcDateRange } from '../../services/customerPortalBilling';
import {
  ALLOWED_PROOF_EXTENSIONS,
  formatDateTimeVn,
  formatFileSize,
  getPaymentMethodLabel,
  getReceivableStatusMeta,
  getReconciliationStatusMeta,
  validateProofFiles,
} from '../../services/customerPortalReceivables';

const RECEIVABLE_STATUS_OPTIONS = [
  { value: '', label: 'Tất cả trạng thái' },
  { value: 'Overdue', label: 'Quá hạn' },
  { value: 'Outstanding', label: 'Chưa thanh toán' },
  { value: 'PartiallyPaid', label: 'Thanh toán một phần' },
  { value: 'Settled', label: 'Đã thanh toán' },
];

const RECONCILIATION_STATUS_OPTIONS = [
  { value: '', label: 'Tất cả trạng thái' },
  { value: 'Submitted', label: 'Chờ tiếp nhận' },
  { value: 'InProgress', label: 'Đang xử lý' },
  { value: 'Resolved', label: 'Đã xử lý' },
  { value: 'Closed', label: 'Đã đóng' },
];

function triggerBlobDownload(blob, fileName) {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = fileName;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function getFirstError(errors, key) {
  const list = errors?.[key];
  if (Array.isArray(list) && list.length > 0) return list[0];
  if (typeof list === 'string') return list;
  return '';
}

export default function CustomerReceivablesPage() {
  const { receivableId } = useParams();
  const navigate = useNavigate();
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();

  const activeTab = searchParams.get('tab') === 'requests' ? 'requests' : 'receivables';
  const statusFilter = searchParams.get('status') ?? '';
  const paymentSheetIdFilter = searchParams.get('paymentSheetId') ?? '';
  const fromDateIso = searchParams.get('fromDate') ?? '';
  const toDateIso = searchParams.get('toDate') ?? '';
  const reqCodeFilter = searchParams.get('requestCode') ?? '';
  const reqStatusFilter = searchParams.get('requestStatus') ?? '';
  const selectedRequestId = searchParams.get('requestId') ?? '';

  const [fromDateInput, setFromDateInput] = useState(() => isoToDmy(fromDateIso));
  const [toDateInput, setToDateInput] = useState(() => isoToDmy(toDateIso));
  const [paidFromInput, setPaidFromInput] = useState('');
  const [paidToInput, setPaidToInput] = useState('');
  const [paidFromIso, setPaidFromIso] = useState('');
  const [paidToIso, setPaidToIso] = useState('');
  const [reqCodeInput, setReqCodeInput] = useState(reqCodeFilter);
  const [dateFilterError, setDateFilterError] = useState('');

  const [listData, setListData] = useState({
    summary: {
      totalReceivable: 0,
      totalPaid: 0,
      totalRemaining: 0,
      overdueAmount: 0,
      overdueCount: 0,
      dueSoonCount: 0,
      nextDueDate: null,
      totalCount: 0,
    },
    items: [],
    paymentSheetOptions: [],
  });
  const [detail, setDetail] = useState(null);
  const [requestsData, setRequestsData] = useState({ items: [], totalCount: 0 });
  const [requestDetail, setRequestDetail] = useState(null);

  const [loading, setLoading] = useState(true);
  const [loadingRequestDetail, setLoadingRequestDetail] = useState(false);
  const [notLinked, setNotLinked] = useState(false);
  const [error, setError] = useState('');
  const [requestDetailError, setRequestDetailError] = useState('');
  const [downloadingId, setDownloadingId] = useState('');

  // Modal gửi đề nghị đối chiếu công nợ / bổ sung chứng từ (UC-63)
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [modalInitialValues, setModalInitialValues] = useState(null);
  const [modalForm, setModalForm] = useState({
    receivableId: '',
    paymentRecordReference: '',
    content: '',
    files: [],
  });
  const [modalFieldErrors, setModalFieldErrors] = useState({});
  const [submitting, setSubmitting] = useState(false);
  const submitIdempotencyKeyRef = useRef('');

  // Form gửi lời nhắn bổ sung trên đề nghị đang mở
  const [replyMessage, setReplyMessage] = useState('');
  const [replyFiles, setReplyFiles] = useState([]);
  const [replyError, setReplyError] = useState('');
  const [sendingReply, setSendingReply] = useState(false);
  const replyIdempotencyKeyRef = useRef('');

  const draftRecordId = isModalOpen ? (modalForm.receivableId || 'new') : '';
  const formDraft = useFormDraft('portal-receivable-reconciliation', draftRecordId, {
    values: modalForm,
    initialValues: isModalOpen ? modalInitialValues : null,
    getOwnerId: () => getCustomerAccount()?.id,
    onRestore: (draft) => {
      setModalForm((current) => ({
        ...current,
        receivableId: draft.receivableId ?? current.receivableId,
        paymentRecordReference: draft.paymentRecordReference ?? current.paymentRecordReference,
        content: draft.content ?? current.content,
      }));
    },
  });

  useEffect(() => {
    setFromDateInput(isoToDmy(fromDateIso));
  }, [fromDateIso]);

  useEffect(() => {
    setToDateInput(isoToDmy(toDateIso));
  }, [toDateIso]);

  useEffect(() => {
    setReqCodeInput(reqCodeFilter);
  }, [reqCodeFilter]);

  const updateParams = useCallback((updates) => {
    const next = new URLSearchParams(searchParams);
    for (const [key, value] of Object.entries(updates)) {
      if (value) {
        next.set(key, value);
      } else {
        next.delete(key);
      }
    }
    setSearchParams(next);
  }, [searchParams, setSearchParams]);

  const loadReceivables = useCallback(async () => {
    setLoading(true);
    setError('');
    setNotLinked(false);
    try {
      const response = await getCustomerReceivables({
        fromDate: fromDateIso,
        toDate: toDateIso,
        paymentSheetId: paymentSheetIdFilter,
        status: statusFilter,
      });
      if (!response) return;
      setListData(response);
    } catch (err) {
      if (err?.payload?.code === 'customer_portal.not_linked') {
        setNotLinked(true);
      } else {
        setError(err?.message ?? 'Không tải được dữ liệu công nợ.');
      }
    } finally {
      setLoading(false);
    }
  }, [fromDateIso, toDateIso, paymentSheetIdFilter, statusFilter]);

  const loadReceivableDetail = useCallback(async () => {
    if (!receivableId) return;
    setLoading(true);
    setError('');
    setNotLinked(false);
    try {
      const response = await getCustomerReceivableDetail(receivableId, {
        paidFrom: paidFromIso,
        paidTo: paidToIso,
      });
      if (!response) return;
      setDetail(response);
    } catch (err) {
      setDetail(null);
      if (err?.payload?.code === 'customer_portal.not_linked') {
        setNotLinked(true);
      } else {
        setError(err?.message ?? 'Không tải được chi tiết công nợ.');
      }
    } finally {
      setLoading(false);
    }
  }, [receivableId, paidFromIso, paidToIso]);

  const loadReconciliationRequests = useCallback(async () => {
    setLoading(true);
    setError('');
    setNotLinked(false);
    try {
      const [reqResponse, recResponse] = await Promise.all([
        getCustomerReceivableReconciliations({
          requestCode: reqCodeFilter,
          status: reqStatusFilter,
        }),
        listData.paymentSheetOptions.length === 0
          ? getCustomerReceivables().catch(() => null)
          : Promise.resolve(null),
      ]);
      if (reqResponse) {
        setRequestsData(reqResponse);
      }
      if (recResponse) {
        setListData(recResponse);
      }
    } catch (err) {
      if (err?.payload?.code === 'customer_portal.not_linked') {
        setNotLinked(true);
      } else {
        setError(err?.message ?? 'Không tải được danh sách đề nghị đối chiếu công nợ.');
      }
    } finally {
      setLoading(false);
    }
  }, [reqCodeFilter, reqStatusFilter, listData.paymentSheetOptions.length]);

  const loadRequestDetail = useCallback(async (requestId) => {
    if (!requestId) {
      setRequestDetail(null);
      setRequestDetailError('');
      return;
    }
    setLoadingRequestDetail(true);
    setRequestDetailError('');
    setReplyError('');
    try {
      const response = await getCustomerReceivableReconciliationDetail(requestId);
      if (response) setRequestDetail(response);
    } catch (err) {
      setRequestDetail(null);
      setRequestDetailError(err?.message ?? 'Vui lòng thử lại.');
    } finally {
      setLoadingRequestDetail(false);
    }
  }, []);

  useEffect(() => {
    if (!isCustomerAuthenticated()) return;
    if (receivableId) {
      loadReceivableDetail();
    } else if (activeTab === 'requests') {
      loadReconciliationRequests();
    } else {
      loadReceivables();
    }
  }, [receivableId, activeTab, loadReceivableDetail, loadReconciliationRequests, loadReceivables]);

  useEffect(() => {
    if (!isCustomerAuthenticated() || receivableId || activeTab !== 'requests') return;
    if (selectedRequestId) {
      loadRequestDetail(selectedRequestId);
    } else {
      setRequestDetail(null);
    }
  }, [receivableId, activeTab, selectedRequestId, loadRequestDetail]);

  const receivableOptions = useMemo(() => {
    if (detail && !listData.paymentSheetOptions.some((o) => o.receivableId === detail.id)) {
      return [
        {
          receivableId: detail.id,
          paymentSheetId: detail.paymentSheetId,
          paymentSheetCode: detail.paymentSheetCode,
          contractCode: detail.contractCode,
          periodName: detail.periodName,
        },
        ...listData.paymentSheetOptions,
      ];
    }
    return listData.paymentSheetOptions;
  }, [detail, listData.paymentSheetOptions]);

  if (!isCustomerAuthenticated()) {
    return <Navigate to="/cong-khach-hang/dang-nhap" replace />;
  }

  const applyDateFilter = () => {
    setDateFilterError('');
    const nextFrom = fromDateInput.trim() ? dmyToIso(fromDateInput) : '';
    const nextTo = toDateInput.trim() ? dmyToIso(toDateInput) : '';

    if (fromDateInput.trim() && !nextFrom) {
      setDateFilterError('Từ ngày không đúng định dạng DD/MM/YYYY.');
      return;
    }
    if (toDateInput.trim() && !nextTo) {
      setDateFilterError('Đến ngày không đúng định dạng DD/MM/YYYY.');
      return;
    }
    if (nextFrom && nextTo && nextFrom > nextTo) {
      setDateFilterError('Từ ngày không được sau đến ngày.');
      return;
    }
    updateParams({ fromDate: nextFrom, toDate: nextTo });
  };

  const applyPaidHistoryDateFilter = () => {
    setDateFilterError('');
    const nextFrom = paidFromInput.trim() ? dmyToIso(paidFromInput) : '';
    const nextTo = paidToInput.trim() ? dmyToIso(paidToInput) : '';

    if (paidFromInput.trim() && !nextFrom) {
      setDateFilterError('Từ ngày ghi nhận không đúng định dạng DD/MM/YYYY.');
      return;
    }
    if (paidToInput.trim() && !nextTo) {
      setDateFilterError('Đến ngày ghi nhận không đúng định dạng DD/MM/YYYY.');
      return;
    }
    if (nextFrom && nextTo && nextFrom > nextTo) {
      setDateFilterError('Từ ngày ghi nhận không được sau đến ngày ghi nhận.');
      return;
    }
    setPaidFromIso(nextFrom);
    setPaidToIso(nextTo);
  };

  const openReconciliationModal = (presetReceivableId = '', presetPaymentRef = '') => {
    const initial = {
      receivableId: presetReceivableId || detail?.id || receivableOptions[0]?.receivableId || '',
      paymentRecordReference: presetPaymentRef || '',
      content: '',
      files: [],
    };
    setModalInitialValues(initial);
    setModalForm(initial);
    setModalFieldErrors({});
    submitIdempotencyKeyRef.current = createIdempotencyKey();
    setIsModalOpen(true);
  };

  const handleModalFilePick = (event) => {
    const picked = takePickedFiles(event.target);
    if (picked.length === 0) return;
    setModalForm((current) => {
      const nextFiles = [...current.files, ...picked];
      const fileErrors = validateProofFiles(nextFiles);
      setModalFieldErrors((prev) => ({
        ...prev,
        files: fileErrors.length > 0 ? fileErrors : undefined,
      }));
      return { ...current, files: nextFiles };
    });
  };

  const removeModalFile = (index) => {
    setModalForm((current) => {
      const nextFiles = current.files.filter((_, idx) => idx !== index);
      const fileErrors = validateProofFiles(nextFiles);
      setModalFieldErrors((prev) => ({
        ...prev,
        files: fileErrors.length > 0 ? fileErrors : undefined,
      }));
      return { ...current, files: nextFiles };
    });
  };

  const handleSubmitReconciliation = async (event) => {
    event.preventDefault();
    if (submitting) return;

    const fieldErrors = {};
    if (!modalForm.receivableId) {
      fieldErrors.receivableId = ['Vui lòng chọn khoản công nợ hoặc bảng thanh toán liên quan.'];
    }
    if (!modalForm.content.trim()) {
      fieldErrors.content = ['Vui lòng nhập nội dung đề nghị đối chiếu công nợ hoặc bổ sung chứng từ.'];
    }
    const fileValidationErrors = validateProofFiles(modalForm.files);
    if (fileValidationErrors.length > 0) {
      fieldErrors.files = fileValidationErrors;
    }

    if (Object.keys(fieldErrors).length > 0) {
      setModalFieldErrors(fieldErrors);
      return;
    }

    setSubmitting(true);
    setModalFieldErrors({});

    try {
      const formData = new FormData();
      formData.append('ReceivableId', modalForm.receivableId);
      if (modalForm.paymentRecordReference.trim()) {
        formData.append('PaymentRecordReference', modalForm.paymentRecordReference.trim());
      }
      formData.append('Content', modalForm.content.trim());
      for (const file of modalForm.files) {
        formData.append('Files', file);
      }

      if (!submitIdempotencyKeyRef.current) {
        submitIdempotencyKeyRef.current = createIdempotencyKey();
      }

      const created = await submitCustomerReceivableReconciliation(
        formData,
        submitIdempotencyKeyRef.current
      );
      if (!created) return;

      formDraft.clearDraft();
      submitIdempotencyKeyRef.current = '';
      setIsModalOpen(false);
      showToast({
        title: `Đã tiếp nhận đề nghị đối chiếu công nợ mã ${created.requestCode}`,
        message: 'Đề nghị đã chuyển tới Phòng Kế toán xử lý.',
      });

      if (receivableId) {
        await loadReceivableDetail();
      } else {
        updateParams({ tab: 'requests', requestId: created.id });
        setRequestDetail(created);
        await loadReconciliationRequests();
      }
    } catch (err) {
      if (err?.payload?.errors) {
        setModalFieldErrors(err.payload.errors);
      }
      showToast({
        type: 'error',
        title: 'Không thể gửi đề nghị đối chiếu công nợ',
        message: err?.message ?? 'Quý khách có thể thử gửi lại.',
      });
    } finally {
      setSubmitting(false);
    }
  };

  const handleSendFollowUpMessage = async (event) => {
    event.preventDefault();
    if (!requestDetail || sendingReply) return;

    const trimmed = replyMessage.trim();
    if (!trimmed) {
      setReplyError('Vui lòng nhập nội dung trao đổi bổ sung.');
      return;
    }

    const fileErrors = validateProofFiles(replyFiles);
    if (fileErrors.length > 0) {
      setReplyError(fileErrors[0]);
      return;
    }

    setSendingReply(true);
    setReplyError('');
    try {
      const formData = new FormData();
      formData.append('Message', trimmed);
      for (const file of replyFiles) {
        formData.append('Files', file);
      }
      if (!replyIdempotencyKeyRef.current) {
        replyIdempotencyKeyRef.current = createIdempotencyKey();
      }

      const updated = await addCustomerReceivableReconciliationMessage(
        requestDetail.id,
        formData,
        replyIdempotencyKeyRef.current
      );
      if (!updated) return;

      replyIdempotencyKeyRef.current = '';
      setReplyMessage('');
      setReplyFiles([]);
      setRequestDetail(updated);
      showToast({ title: `Đã gửi nội dung trao đổi bổ sung cho đề nghị ${updated.requestCode}.` });
      await loadReconciliationRequests();
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể gửi nội dung trao đổi', message: err?.message });
    } finally {
      setSendingReply(false);
    }
  };

  const handleDownloadPaymentAttachment = async (paymentKey, attachment) => {
    if (!detail) return;
    setDownloadingId(attachment.id);
    try {
      const res = await downloadCustomerReceivablePaymentAttachment(detail.id, paymentKey, attachment.id);
      if (res?.blob) triggerBlobDownload(res.blob, attachment.fileName);
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể tải chứng từ', message: err?.message ?? 'Chứng từ không khả dụng hoặc quý khách không có quyền xem.' });
    } finally {
      setDownloadingId('');
    }
  };

  const handleDownloadReconciliationAttachment = async (requestId, attachment) => {
    setDownloadingId(attachment.id);
    try {
      const res = await downloadCustomerReconciliationAttachment(requestId, attachment.id);
      if (res?.blob) triggerBlobDownload(res.blob, attachment.fileName);
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể tải tệp chứng từ', message: err?.message });
    } finally {
      setDownloadingId('');
    }
  };

  const renderMetricStrip = (items) => (
    <div className="bg-white border border-[#E2E8F0] rounded-md overflow-hidden">
      <div className="grid grid-cols-2 lg:grid-cols-5 divide-y lg:divide-y-0 lg:divide-x divide-[#E2E8F0]">
        {items.map((item) => (
          <div key={item.label} className="px-4 py-3.5">
            <p className="text-xs font-semibold text-[#475569]">{item.label}</p>
            <p className={`mt-1 text-lg font-heading font-semibold tabular-nums ${item.valueClass || 'text-[#0F172A]'}`}>
              {item.value}
              {item.unit && <span className="ml-1 text-xs font-medium text-[#64748B]">{item.unit}</span>}
            </p>
            {item.note && <p className="mt-0.5 text-xs text-[#64748B]">{item.note}</p>}
          </div>
        ))}
      </div>
    </div>
  );

  const renderDetailView = () => {
    if (loading) {
      return (
        <Card>
          <LoadingState message="Đang tải chi tiết công nợ và lịch sử thanh toán…" />
        </Card>
      );
    }

    if (error) {
      return (
        <Card>
          <ErrorState title="Không tải được chi tiết công nợ" message={error} onRetry={loadReceivableDetail} />
        </Card>
      );
    }

    if (!detail) {
      return (
        <Card>
          <p className="text-sm text-[#475569]">Không tìm thấy khoản công nợ phù hợp hoặc khoản này không khả dụng.</p>
          <div className="mt-4">
            <Button variant="secondary" icon={ArrowLeft} onClick={() => navigate(`/cong-khach-hang/cong-no${location.search}`)}>
              Quay lại danh sách công nợ
            </Button>
          </div>
        </Card>
      );
    }

    const statusMeta = getReceivableStatusMeta(detail.status);

    return (
      <div className="space-y-4">
        <nav aria-label="Breadcrumb" className="flex items-center gap-1.5 text-xs text-[#475569]">
          <Link to="/cong-khach-hang" className="hover:text-[#0F766E]">Trang của tôi</Link>
          <span>/</span>
          <Link to={`/cong-khach-hang/cong-no${location.search}`} className="hover:text-[#0F766E]">Công nợ</Link>
          <span>/</span>
          <span className="font-semibold text-[#0F172A]">{detail.paymentSheetCode}</span>
        </nav>

        <div className="flex flex-wrap items-center justify-between gap-3">
          <Button
            variant="secondary"
            icon={ArrowLeft}
            onClick={() => navigate(`/cong-khach-hang/cong-no${location.search}`)}
          >
            Quay lại danh sách công nợ
          </Button>
          <div className="flex flex-wrap items-center gap-2">
            <Link
              to={`/cong-khach-hang/bang-thanh-toan/${detail.paymentSheetId}`}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded border border-[#CBD5E1] bg-white text-sm font-medium text-[#0F172A] hover:bg-[#F8FAFC]"
            >
              Xem Bảng thanh toán {detail.paymentSheetCode}
            </Link>
            <Button
              variant="primary"
              icon={FilePlus2}
              onClick={() => openReconciliationModal(detail.id, '')}
            >
              Đề nghị đối chiếu / bổ sung chứng từ
            </Button>
          </div>
        </div>

        {renderMetricStrip([
          { label: 'Tổng phải thu', value: formatCurrencyAmount(detail.totalAmount), unit: 'VND' },
          { label: 'Đã thanh toán', value: formatCurrencyAmount(detail.paidAmount), unit: 'VND', valueClass: 'text-[#15803D]' },
          {
            label: 'Còn nợ',
            value: formatCurrencyAmount(detail.remainingAmount),
            unit: 'VND',
            valueClass: detail.remainingAmount > 0 ? 'text-[#BE123C]' : 'text-[#0F172A]',
          },
          {
            label: 'Hạn thanh toán',
            value: formatUtcDate(detail.dueDate),
            note: `Kỳ: ${detail.periodName}`,
          },
          {
            label: 'Trạng thái',
            value: <Badge status={statusMeta.badge} text={statusMeta.label} />,
            note: `HĐ: ${detail.contractCode}`,
          },
        ])}

        <Card
          title="Lịch sử thanh toán"
          subtitle={`Tổng ${detail.totalPaymentCount} giao dịch đã được Kế toán ghi nhận. Số phải thu, đã thu và còn nợ ở trên luôn tính trên toàn bộ giao dịch kể cả khi lọc theo ngày.`}
        >
          <div className="flex flex-wrap items-end gap-3 mb-4">
            <div className="w-44">
              <DateField
                label="Từ ngày ghi nhận"
                value={paidFromInput}
                onChange={setPaidFromInput}
              />
            </div>
            <div className="w-44">
              <DateField
                label="Đến ngày ghi nhận"
                value={paidToInput}
                onChange={setPaidToInput}
              />
            </div>
            <Button variant="secondary" onClick={applyPaidHistoryDateFilter}>
              Lọc lịch sử
            </Button>
            {(paidFromIso || paidToIso) && (
              <Button
                variant="secondary"
                onClick={() => {
                  setPaidFromInput('');
                  setPaidToInput('');
                  setPaidFromIso('');
                  setPaidToIso('');
                  setDateFilterError('');
                }}
              >
                Bỏ lọc ngày
              </Button>
            )}
          </div>

          {dateFilterError && <AlertBanner type="error" title={dateFilterError} className="mb-4" />}

          {detail.payments.length === 0 ? (
            <p className="text-sm text-[#475569] py-4">
              {detail.totalPaymentCount === 0
                ? 'Chưa phát sinh giao dịch thanh toán nào cho khoản công nợ này.'
                : 'Không có giao dịch thanh toán nào trong khoảng ngày đã chọn.'}
            </p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569] border-b-2 border-[#CBD5E1]">
                  <tr>
                    <th className="px-4 py-3">Ngày ghi nhận</th>
                    <th className="px-4 py-3 text-right">Số tiền (VND)</th>
                    <th className="px-4 py-3">Phương thức</th>
                    <th className="px-4 py-3">Số chứng từ / Ghi chú</th>
                    <th className="px-4 py-3">Chứng từ</th>
                    <th className="px-4 py-3 text-right">Thao tác</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E2E8F0]">
                  {detail.payments.map((payment) => (
                    <tr key={payment.referenceKey} className="hover:bg-[#F8FAFC]">
                      <td className="px-4 py-3 tabular-nums text-[#0F172A]">
                        {formatUtcDate(payment.paidAt)}
                      </td>
                      <td className="px-4 py-3 text-right font-semibold tabular-nums text-[#15803D]">
                        {formatCurrencyAmount(payment.amount)}
                      </td>
                      <td className="px-4 py-3 text-[#334155]">
                        {getPaymentMethodLabel(payment.method)}
                      </td>
                      <td className="px-4 py-3 text-[#334155]">
                        {payment.documentNumber && (
                          <span className="font-semibold text-[#0F172A] block tabular-nums">
                            {payment.documentNumber}
                          </span>
                        )}
                        <span className="text-xs text-[#475569]">{payment.note || '—'}</span>
                      </td>
                      <td className="px-4 py-3">
                        {payment.attachments.length === 0 ? (
                          <span className="text-xs text-[#64748B]">Không có tệp</span>
                        ) : (
                          <div className="flex flex-wrap gap-1.5">
                            {payment.attachments.map((att) => (
                              <button
                                key={att.id}
                                type="button"
                                disabled={downloadingId === att.id}
                                onClick={() => handleDownloadPaymentAttachment(payment.referenceKey, att)}
                                className="inline-flex items-center gap-1 px-2 py-1 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#0284C7] hover:bg-[#F8FAFC] disabled:opacity-50"
                              >
                                <Download size={12} />
                                {att.fileName}
                              </button>
                            ))}
                          </div>
                        )}
                      </td>
                      <td className="px-4 py-3 text-right">
                        <button
                          type="button"
                          onClick={() => openReconciliationModal(detail.id, payment.referenceKey)}
                          className="text-xs font-semibold text-[#0F766E] hover:text-[#115E59]"
                        >
                          Đối chiếu giao dịch
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        <Card
          title="Đề nghị đối chiếu của khoản công nợ này"
          subtitle="Theo dõi trạng thái xử lý và trao đổi với Phòng Kế toán."
        >
          {detail.reconciliationRequests.length === 0 ? (
            <p className="text-sm text-[#475569]">
              Chưa có đề nghị đối chiếu nào cho khoản công nợ này. Nếu phát hiện chênh lệch, quý khách có thể bấm &quot;Đề nghị đối chiếu / bổ sung chứng từ&quot; ở trên.
            </p>
          ) : (
            <div className="divide-y divide-[#E2E8F0]">
              {detail.reconciliationRequests.map((req) => {
                const reqMeta = getReconciliationStatusMeta(req.status);
                return (
                  <div key={req.id} className="py-3 flex flex-wrap items-center justify-between gap-3">
                    <div>
                      <div className="flex items-center gap-2">
                        <span className="font-semibold text-[#0F172A] tabular-nums">{req.requestCode}</span>
                        <Badge status={reqMeta.badge} text={reqMeta.label} />
                        <span className="text-xs text-[#64748B]">{formatDateTimeVn(req.createdAt)}</span>
                      </div>
                      <p className="text-sm text-[#334155] mt-1">{req.content}</p>
                      {req.resolutionResult && (
                        <p className="text-xs text-[#15803D] mt-1 font-medium">
                          Kết quả xử lý: {req.resolutionResult}
                        </p>
                      )}
                    </div>
                    <Button
                      variant="secondary"
                      onClick={() => navigate(`/cong-khach-hang/cong-no?tab=requests&requestId=${encodeURIComponent(req.id)}`)}
                    >
                      Xem tiến độ
                    </Button>
                  </div>
                );
              })}
            </div>
          )}
        </Card>
      </div>
    );
  };

  const renderReceivablesTab = () => {
    const { summary, items, paymentSheetOptions } = listData;

    return (
      <div className="space-y-4">
        {renderMetricStrip([
          { label: 'Tổng phải thu', value: formatCurrencyAmount(summary.totalReceivable), unit: 'VND' },
          { label: 'Đã thanh toán', value: formatCurrencyAmount(summary.totalPaid), unit: 'VND', valueClass: 'text-[#15803D]' },
          {
            label: 'Còn nợ',
            value: formatCurrencyAmount(summary.totalRemaining),
            unit: 'VND',
            valueClass: summary.totalRemaining > 0 ? 'text-[#0F172A]' : 'text-[#15803D]',
          },
          {
            label: 'Quá hạn',
            value: formatCurrencyAmount(summary.overdueAmount),
            unit: 'VND',
            valueClass: summary.overdueCount > 0 ? 'text-[#BE123C]' : 'text-[#475569]',
            note: `${summary.overdueCount} khoản quá hạn`,
          },
          {
            label: 'Hạn gần nhất còn nợ',
            value: summary.nextDueDate ? formatUtcDate(summary.nextDueDate) : '—',
            note: summary.dueSoonCount > 0 ? `${summary.dueSoonCount} khoản sắp đến hạn` : `${summary.totalCount} khoản công nợ`,
          },
        ])}

        <Card>
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2 lg:grid-cols-5 items-end">
            <div>
              <label className="block text-sm font-medium text-[#475569] mb-1.5" htmlFor="portal-rec-sheet-filter">
                Bảng thanh toán
              </label>
              <select
                id="portal-rec-sheet-filter"
                value={paymentSheetIdFilter}
                onChange={(e) => updateParams({ paymentSheetId: e.target.value })}
                className="w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] focus:border-[#0284C7] outline-none"
              >
                <option value="">Tất cả bảng thanh toán</option>
                {paymentSheetOptions.map((opt) => (
                  <option key={opt.paymentSheetId} value={opt.paymentSheetId}>
                    {opt.paymentSheetCode} — {opt.periodName}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label className="block text-sm font-medium text-[#475569] mb-1.5" htmlFor="portal-rec-status-filter">
                Trạng thái
              </label>
              <select
                id="portal-rec-status-filter"
                value={statusFilter}
                onChange={(e) => updateParams({ status: e.target.value })}
                className="w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] focus:border-[#0284C7] outline-none"
              >
                {RECEIVABLE_STATUS_OPTIONS.map((opt) => (
                  <option key={opt.value} value={opt.value}>{opt.label}</option>
                ))}
              </select>
            </div>

            <DateField label="Hạn từ ngày" value={fromDateInput} onChange={setFromDateInput} />
            <DateField label="Hạn đến ngày" value={toDateInput} onChange={setToDateInput} />

            <div className="flex items-center gap-2">
              <Button variant="secondary" onClick={applyDateFilter}>Áp dụng</Button>
              {(statusFilter || paymentSheetIdFilter || fromDateIso || toDateIso) && (
                <Button
                  variant="secondary"
                  onClick={() => {
                    setFromDateInput('');
                    setToDateInput('');
                    setDateFilterError('');
                    updateParams({ status: '', paymentSheetId: '', fromDate: '', toDate: '' });
                  }}
                >
                  Xóa lọc
                </Button>
              )}
              <Button variant="secondary" icon={RefreshCw} onClick={loadReceivables} title="Làm mới số liệu" />
            </div>
          </div>

          {dateFilterError && <AlertBanner type="error" title={dateFilterError} className="mt-3" />}
        </Card>

        <Card bodyClassName="p-0">
          {loading ? (
            <LoadingState message="Đang tải danh sách công nợ…" />
          ) : error ? (
            <ErrorState title="Không tải được danh sách công nợ" message={error} onRetry={loadReceivables} />
          ) : items.length === 0 ? (
            <EmptyState
              title="Chưa có công nợ trong phạm vi đã chọn."
              hint="Công nợ phát sinh ngay khi Phòng Kế toán phát hành Bảng thanh toán đã ký hoàn tất."
            />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569] border-b-2 border-[#CBD5E1]">
                  <tr>
                    <th className="px-4 py-3">Bảng thanh toán</th>
                    <th className="px-4 py-3">Hợp đồng / Kỳ</th>
                    <th className="px-4 py-3 text-right">Phải thu (VND)</th>
                    <th className="px-4 py-3 text-right">Đã thanh toán</th>
                    <th className="px-4 py-3 text-right">Còn nợ</th>
                    <th className="px-4 py-3">Hạn thanh toán</th>
                    <th className="px-4 py-3">Trạng thái</th>
                    <th className="px-4 py-3 text-right">Thao tác</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E2E8F0]">
                  {items.map((item) => {
                    const meta = getReceivableStatusMeta(item.status);
                    return (
                      <tr key={item.id} className="hover:bg-[#F1F5F9] transition-colors">
                        <td className="px-4 py-3 font-semibold text-[#0284C7] tabular-nums">
                          <Link to={`/cong-khach-hang/cong-no/${item.id}${location.search}`} className="hover:underline">
                            {item.paymentSheetCode}
                          </Link>
                          {item.openReconciliationCount > 0 && (
                            <span className="block text-xs font-normal text-[#B45309]">
                              {item.openReconciliationCount} đề nghị đối chiếu đang xử lý
                            </span>
                          )}
                        </td>
                        <td className="px-4 py-3">
                          <span className="font-medium text-[#0F172A] block tabular-nums">{item.contractCode}</span>
                          <span className="text-xs text-[#475569]">
                            {item.periodName} ({formatUtcDateRange(item.periodStart, item.periodEnd)})
                          </span>
                        </td>
                        <td className="px-4 py-3 text-right tabular-nums text-[#0F172A]">
                          {formatCurrencyAmount(item.totalAmount)}
                        </td>
                        <td className="px-4 py-3 text-right tabular-nums text-[#15803D]">
                          {formatCurrencyAmount(item.paidAmount)}
                          <span className="block text-xs text-[#64748B]">{item.paymentCount} lần trả</span>
                        </td>
                        <td className={`px-4 py-3 text-right font-semibold tabular-nums ${item.remainingAmount > 0 ? 'text-[#0F172A]' : 'text-[#15803D]'}`}>
                          {formatCurrencyAmount(item.remainingAmount)}
                        </td>
                        <td className="px-4 py-3 tabular-nums text-[#334155]">
                          {formatUtcDate(item.dueDate)}
                        </td>
                        <td className="px-4 py-3">
                          <Badge status={meta.badge} text={meta.label} />
                        </td>
                        <td className="px-4 py-3 text-right whitespace-nowrap">
                          <div className="inline-flex items-center gap-3">
                            <Link
                              to={`/cong-khach-hang/cong-no/${item.id}${location.search}`}
                              className="text-xs font-semibold text-[#0284C7] hover:underline"
                            >
                              Chi tiết
                            </Link>
                            <button
                              type="button"
                              onClick={() => openReconciliationModal(item.id, '')}
                              className="text-xs font-semibold text-[#0F766E] hover:text-[#115E59]"
                            >
                              Đối chiếu
                            </button>
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </div>
    );
  };

  const renderRequestsTab = () => {
    const { items } = requestsData;

    return (
      <div className="space-y-4">
        <Card>
          <div className="flex flex-wrap items-end gap-3">
            <div className="w-64">
              <InputField
                label="Tra cứu theo Mã yêu cầu"
                placeholder="Ví dụ: YC-2026-0001"
                value={reqCodeInput}
                onChange={(e) => setReqCodeInput(e.target.value)}
                icon={Search}
              />
            </div>
            <div className="w-48">
              <label className="block text-sm font-medium text-[#475569] mb-1.5" htmlFor="portal-recon-status-filter">
                Trạng thái xử lý
              </label>
              <select
                id="portal-recon-status-filter"
                value={reqStatusFilter}
                onChange={(e) => updateParams({ requestStatus: e.target.value })}
                className="w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] focus:border-[#0284C7] outline-none"
              >
                {RECONCILIATION_STATUS_OPTIONS.map((opt) => (
                  <option key={opt.value} value={opt.value}>{opt.label}</option>
                ))}
              </select>
            </div>
            <Button variant="secondary" onClick={() => updateParams({ requestCode: reqCodeInput.trim() })}>
              Tìm kiếm
            </Button>
            {(reqCodeFilter || reqStatusFilter) && (
              <Button
                variant="secondary"
                onClick={() => {
                  setReqCodeInput('');
                  updateParams({ requestCode: '', requestStatus: '' });
                }}
              >
                Xóa lọc
              </Button>
            )}
          </div>
        </Card>

        <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
          <div className="lg:col-span-5">
            <Card title="Danh sách đề nghị đối chiếu" subtitle={`${items.length} yêu cầu`} bodyClassName="p-0">
              {loading ? (
                <LoadingState message="Đang tải danh sách đề nghị…" />
              ) : error ? (
                <ErrorState title="Không tải được danh sách đề nghị" message={error} onRetry={loadReconciliationRequests} />
              ) : items.length === 0 ? (
                <EmptyState title="Chưa có đề nghị đối chiếu công nợ nào." />
              ) : (
                <div className="divide-y divide-[#E2E8F0]">
                  {items.map((req) => {
                    const meta = getReconciliationStatusMeta(req.status);
                    const isSelected = selectedRequestId === req.id;
                    return (
                      <button
                        key={req.id}
                        type="button"
                        onClick={() => updateParams({ tab: 'requests', requestId: req.id })}
                        className={`w-full text-left px-4 py-3.5 transition-colors ${
                          isSelected ? 'bg-[#F0FDFA] border-l-2 border-[#0F766E]' : 'hover:bg-[#F8FAFC]'
                        }`}
                      >
                        <div className="flex items-center justify-between gap-2">
                          <span className="font-semibold text-sm text-[#0F172A] tabular-nums">{req.requestCode}</span>
                          <Badge status={meta.badge} text={meta.label} />
                        </div>
                        <p className="text-xs font-medium text-[#0284C7] mt-1 tabular-nums">
                          {req.paymentSheetCode}
                          {req.paymentRecordReference ? ` · Giao dịch: ${req.paymentRecordReference}` : ''}
                        </p>
                        <p className="text-xs text-[#475569] mt-1 line-clamp-2">{req.content}</p>
                        <div className="mt-2 flex items-center justify-between text-xs text-[#64748B]">
                          <span>{formatDateTimeVn(req.createdAt)}</span>
                          <span>{req.attachmentCount} tệp · {req.exchangeCount} trao đổi</span>
                        </div>
                      </button>
                    );
                  })}
                </div>
              )}
            </Card>
          </div>

          <div className="lg:col-span-7">
            {loadingRequestDetail ? (
              <Card>
                <LoadingState message="Đang tải chi tiết đề nghị…" />
              </Card>
            ) : requestDetailError ? (
              <Card>
                <ErrorState title="Không tải được tiến độ đề nghị đối chiếu" message={requestDetailError} onRetry={() => loadRequestDetail(selectedRequestId)} />
              </Card>
            ) : !requestDetail ? (
              <Card>
                <p className="text-sm text-[#475569]">
                  Chọn một đề nghị bên trái để xem chi tiết tiến độ xử lý, lịch sử trao đổi và kết quả từ Phòng Kế toán.
                </p>
              </Card>
            ) : (
              <Card
                title={`Đề nghị ${requestDetail.requestCode}`}
                subtitle={`Bảng thanh toán ${requestDetail.paymentSheetCode} (${requestDetail.contractCode} — ${requestDetail.periodName})`}
                headerAction={
                  <Badge
                    status={getReconciliationStatusMeta(requestDetail.status).badge}
                    text={getReconciliationStatusMeta(requestDetail.status).label}
                  />
                }
              >
                <div className="space-y-4">
                  <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 p-3 rounded bg-[#F8FAFC] border border-[#E2E8F0] text-xs">
                    <div>
                      <span className="text-[#64748B] block">Phải thu</span>
                      <span className="font-semibold text-[#0F172A] tabular-nums">
                        {formatCurrencyAmount(requestDetail.totalAmount)} VND
                      </span>
                    </div>
                    <div>
                      <span className="text-[#64748B] block">Đã thanh toán</span>
                      <span className="font-semibold text-[#15803D] tabular-nums">
                        {formatCurrencyAmount(requestDetail.paidAmount)} VND
                      </span>
                    </div>
                    <div>
                      <span className="text-[#64748B] block">Còn nợ</span>
                      <span className="font-semibold text-[#0F172A] tabular-nums">
                        {formatCurrencyAmount(requestDetail.remainingAmount)} VND
                      </span>
                    </div>
                    <div>
                      <span className="text-[#64748B] block">Kế toán phụ trách</span>
                      <span className="font-semibold text-[#0F172A]">
                        {requestDetail.assignedToName || 'Đang phân công'}
                      </span>
                    </div>
                  </div>

                  <div>
                    <h3 className="text-xs font-semibold text-[#475569] mb-1">Nội dung đề nghị ban đầu</h3>
                    <p className="text-sm text-[#1E293B] whitespace-pre-wrap bg-[#F8FAFC] p-3 rounded border border-[#E2E8F0]">
                      {requestDetail.content}
                    </p>
                    {requestDetail.paymentRecordReference && (
                      <p className="text-xs text-[#475569] mt-1.5">
                        Giao dịch thanh toán tham chiếu:{' '}
                        <span className="font-semibold text-[#0F172A] tabular-nums">
                          {requestDetail.paymentRecordReference}
                        </span>
                      </p>
                    )}
                  </div>

                  {requestDetail.attachments.length > 0 && (
                    <div>
                      <h3 className="text-xs font-semibold text-[#475569] mb-1.5">Chứng từ đính kèm</h3>
                      <div className="flex flex-wrap gap-2">
                        {requestDetail.attachments.map((att) => (
                          <button
                            key={att.id}
                            type="button"
                            disabled={downloadingId === att.id}
                            onClick={() => handleDownloadReconciliationAttachment(requestDetail.id, att)}
                            className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#0284C7] hover:bg-[#F8FAFC] disabled:opacity-50"
                          >
                            <Download size={13} />
                            {att.fileName} ({formatFileSize(att.sizeBytes)})
                          </button>
                        ))}
                      </div>
                    </div>
                  )}

                  {requestDetail.resolutionResult && (
                    <div className="p-3.5 rounded border border-[#BBF7D0] bg-[#F0FDF4]">
                      <div className="flex items-center gap-1.5 text-xs font-semibold text-[#15803D]">
                        <CheckCircle2 size={14} />
                        Kết quả xử lý từ Phòng Kế toán
                        {requestDetail.resolvedAt && (
                          <span className="font-normal text-[#475569]">
                            · {formatDateTimeVn(requestDetail.resolvedAt)}
                            {requestDetail.resolvedByName ? ` (${requestDetail.resolvedByName})` : ''}
                          </span>
                        )}
                      </div>
                      <p className="mt-1.5 text-sm text-[#0F172A] whitespace-pre-wrap">
                        {requestDetail.resolutionResult}
                      </p>
                    </div>
                  )}

                  <div>
                    <h3 className="text-xs font-semibold text-[#475569] mb-2">
                      Lịch sử trao đổi ({requestDetail.exchanges.length})
                    </h3>
                    {requestDetail.exchanges.length === 0 ? (
                      <p className="text-xs text-[#64748B]">Chưa có nội dung trao đổi bổ sung.</p>
                    ) : (
                      <div className="space-y-2.5">
                        {requestDetail.exchanges.map((ex) => {
                          const isAccountant = ex.authorType === 'Accountant';
                          return (
                            <div
                              key={ex.id}
                              className={`p-3 rounded border text-sm ${
                                isAccountant
                                  ? 'bg-[#F0FDFA] border-[#99F6E4]'
                                  : 'bg-white border-[#E2E8F0]'
                              }`}
                            >
                              <div className="flex items-center justify-between gap-2 text-xs">
                                <span className="font-semibold text-[#0F172A]">
                                  {ex.authorName}{' '}
                                  <span className="font-normal text-[#475569]">
                                    ({isAccountant ? 'Phòng Kế toán' : 'Quý khách'})
                                  </span>
                                </span>
                                <span className="text-[#64748B]">{formatDateTimeVn(ex.createdAt)}</span>
                              </div>
                              <p className="mt-1 text-[#1E293B] whitespace-pre-wrap">{ex.message}</p>
                              {ex.attachments.length > 0 && (
                                <div className="mt-2 flex flex-wrap gap-1.5">
                                  {ex.attachments.map((att) => (
                                    <button
                                      key={att.id}
                                      type="button"
                                      disabled={downloadingId === att.id}
                                      onClick={() => handleDownloadReconciliationAttachment(requestDetail.id, att)}
                                      className="inline-flex items-center gap-1 px-2 py-1 rounded border border-[#CBD5E1] bg-white text-xs text-[#0284C7] hover:bg-[#F8FAFC]"
                                    >
                                      <Download size={12} />
                                      {att.fileName}
                                    </button>
                                  ))}
                                </div>
                              )}
                            </div>
                          );
                        })}
                      </div>
                    )}
                  </div>

                  {requestDetail.status !== 'Resolved' && requestDetail.status !== 'Closed' && (
                    <form onSubmit={handleSendFollowUpMessage} className="pt-3 border-t border-[#E2E8F0] space-y-3">
                      <TextareaField
                        label="Gửi trao đổi hoặc bổ sung chứng từ"
                        rows={3}
                        maxLength={2000}
                        placeholder="Nhập nội dung trao đổi thêm với Phòng Kế toán..."
                        value={replyMessage}
                        onChange={(e) => setReplyMessage(e.target.value)}
                      />

                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <label className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#334155] hover:bg-[#F8FAFC] cursor-pointer">
                          <Paperclip size={14} />
                          Đính kèm chứng từ
                          <input
                            type="file"
                            multiple
                            accept={ALLOWED_PROOF_EXTENSIONS.join(',')}
                            className="hidden"
                            onChange={(e) => {
                              const picked = takePickedFiles(e.target);
                              if (picked.length > 0) setReplyFiles((prev) => [...prev, ...picked]);
                            }}
                          />
                        </label>
                        <Button type="submit" variant="primary" icon={Send} disabled={sendingReply}>
                          {sendingReply ? 'Đang gửi...' : 'Gửi trao đổi'}
                        </Button>
                      </div>

                      {replyFiles.length > 0 && (
                        <ul className="space-y-1 text-xs text-[#334155]">
                          {replyFiles.map((file, idx) => (
                            <li key={`${file.name}-${idx}`} className="flex items-center justify-between bg-[#F8FAFC] px-2.5 py-1.5 rounded border border-[#E2E8F0]">
                              <span>{file.name} ({formatFileSize(file.size)})</span>
                              <button
                                type="button"
                                onClick={() => setReplyFiles((prev) => prev.filter((_, i) => i !== idx))}
                                className="text-[#BE123C] hover:underline"
                              >
                                Gỡ
                              </button>
                            </li>
                          ))}
                        </ul>
                      )}

                      {replyError && <AlertBanner type="error" title={replyError} />}
                    </form>
                  )}
                </div>
              </Card>
            )}
          </div>
        </div>
      </div>
    );
  };

  return (
    <CustomerPortalLayout
      title={receivableId ? 'Chi tiết công nợ & lịch sử thanh toán' : 'Công nợ và lịch sử thanh toán'}
      subtitle={
        receivableId
          ? 'Theo dõi số phải thu, các lần thanh toán Kế toán đã ghi nhận và đề nghị đối chiếu liên quan.'
          : 'Theo dõi các khoản phải thu, số đã thanh toán, số còn nợ, hạn thanh toán và gửi đề nghị đối chiếu tới Phòng Kế toán.'
      }
    >
      {notLinked ? (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa thể xem công nợ hoặc gửi đề nghị đối chiếu. Vui lòng liên hệ Bộ phận Kinh doanh để liên kết tài khoản."
        />
      ) : receivableId ? (
        renderDetailView()
      ) : (
        <div className="space-y-4">
          <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[#E2E8F0] pb-2">
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={() => updateParams({ tab: '', requestId: '' })}
                className={`inline-flex items-center gap-1.5 px-3 py-2 rounded text-sm font-semibold transition-colors ${
                  activeTab === 'receivables'
                    ? 'bg-[#0F766E] text-white'
                    : 'bg-white border border-[#CBD5E1] text-[#334155] hover:bg-[#F8FAFC]'
                }`}
              >
                <FileCheck2 size={15} />
                Công nợ &amp; lịch sử thanh toán
              </button>
              <button
                type="button"
                onClick={() => updateParams({ tab: 'requests' })}
                className={`inline-flex items-center gap-1.5 px-3 py-2 rounded text-sm font-semibold transition-colors ${
                  activeTab === 'requests'
                    ? 'bg-[#0F766E] text-white'
                    : 'bg-white border border-[#CBD5E1] text-[#334155] hover:bg-[#F8FAFC]'
                }`}
              >
                <MessageSquarePlus size={15} />
                Đề nghị đối chiếu của tôi
              </button>
            </div>

            <Button
              variant="primary"
              icon={FilePlus2}
              onClick={() => openReconciliationModal()}
              disabled={receivableOptions.length === 0}
            >
              Gửi đề nghị đối chiếu / bổ sung chứng từ
            </Button>
          </div>

          {activeTab === 'requests' ? renderRequestsTab() : renderReceivablesTab()}
        </div>
      )}

      <Modal
        isOpen={isModalOpen}
        onClose={() => !submitting && setIsModalOpen(false)}
        title="Gửi đề nghị đối chiếu công nợ / bổ sung chứng từ"
        subtitle="Yêu cầu sẽ được cấp mã tiếp nhận và chuyển trực tiếp tới Phòng Kế toán xử lý. Thao tác này không tự thay đổi số công nợ đã hạch toán."
        maxWidth="max-w-2xl"
        footer={
          <>
            <Button variant="secondary" disabled={submitting} onClick={() => setIsModalOpen(false)}>
              Hủy
            </Button>
            <Button variant="primary" icon={Send} disabled={submitting} onClick={handleSubmitReconciliation}>
              {submitting ? 'Đang gửi đề nghị...' : 'Gửi đề nghị đối chiếu'}
            </Button>
          </>
        }
      >
        <form onSubmit={handleSubmitReconciliation} className="space-y-4">
          <FormDraftBanner formDraft={formDraft} />

          <div>
            <label htmlFor="recon-receivable-select" className="block text-sm font-medium text-[#475569] mb-1.5">
              Khoản công nợ / Bảng thanh toán liên quan <span className="text-red-500">*</span>
            </label>
            <select
              id="recon-receivable-select"
              value={modalForm.receivableId}
              onChange={(e) => setModalForm((prev) => ({ ...prev, receivableId: e.target.value, paymentRecordReference: '' }))}
              className={`w-full h-10 px-3 rounded border text-sm text-[#0F172A] bg-white outline-none ${
                getFirstError(modalFieldErrors, 'receivableId')
                  ? 'border-[#BE123C]'
                  : 'border-[#CBD5E1] focus:border-[#0284C7]'
              }`}
            >
              <option value="">-- Chọn khoản công nợ / bảng thanh toán --</option>
              {receivableOptions.map((opt) => (
                <option key={opt.receivableId} value={opt.receivableId}>
                  {opt.paymentSheetCode} — {opt.contractCode} ({opt.periodName})
                </option>
              ))}
            </select>
            {getFirstError(modalFieldErrors, 'receivableId') && (
              <p className="text-xs text-[#BE123C] mt-1">{getFirstError(modalFieldErrors, 'receivableId')}</p>
            )}
          </div>

          {detail && detail.id === modalForm.receivableId && detail.payments.length > 0 && (
            <div>
              <label htmlFor="recon-payment-select" className="block text-sm font-medium text-[#475569] mb-1.5">
                Giao dịch thanh toán cụ thể (không bắt buộc)
              </label>
              <select
                id="recon-payment-select"
                value={modalForm.paymentRecordReference}
                onChange={(e) => setModalForm((prev) => ({ ...prev, paymentRecordReference: e.target.value }))}
                className="w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] focus:border-[#0284C7] outline-none"
              >
                <option value="">Áp dụng cho toàn bộ khoản công nợ</option>
                {detail.payments.map((p) => (
                  <option key={p.referenceKey} value={p.referenceKey}>
                    {formatUtcDate(p.paidAt)} — {formatCurrencyAmount(p.amount)} VND
                    {p.documentNumber ? ` (${p.documentNumber})` : ''}
                  </option>
                ))}
              </select>
            </div>
          )}

          <TextareaField
            label="Nội dung đề nghị đối chiếu / thông tin chứng từ bổ sung"
            required
            rows={4}
            maxLength={2000}
            placeholder="Mô tả rõ khoản chênh lệch, ngày chuyển khoản, số ủy nhiệm chi hoặc thông tin cần Phòng Kế toán đối chiếu..."
            value={modalForm.content}
            onChange={(e) => setModalForm((prev) => ({ ...prev, content: e.target.value }))}
            error={getFirstError(modalFieldErrors, 'content')}
          />

          <div>
            <span className="block text-sm font-medium text-[#475569] mb-1.5">
              Tệp chứng từ đính kèm (tối đa 10 tệp, mỗi tệp không quá 10 MB)
            </span>
            <label className="inline-flex items-center gap-1.5 px-3 py-2 rounded border border-[#CBD5E1] bg-white text-sm font-medium text-[#0F172A] hover:bg-[#F8FAFC] cursor-pointer">
              <Paperclip size={15} />
              Chọn tệp chứng từ (PDF, Word, Excel, ảnh)
              <input
                type="file"
                multiple
                accept={ALLOWED_PROOF_EXTENSIONS.join(',')}
                className="hidden"
                onChange={handleModalFilePick}
              />
            </label>

            {getFirstError(modalFieldErrors, 'files') && (
              <p className="text-xs text-[#BE123C] mt-1.5">{getFirstError(modalFieldErrors, 'files')}</p>
            )}

            {modalForm.files.length > 0 && (
              <ul className="mt-2.5 space-y-1.5">
                {modalForm.files.map((file, idx) => (
                  <li
                    key={`${file.name}-${idx}`}
                    className="flex items-center justify-between gap-2 px-3 py-2 rounded border border-[#E2E8F0] bg-[#F8FAFC] text-xs"
                  >
                    <span className="text-[#0F172A] truncate">
                      {file.name} <span className="text-[#64748B]">({formatFileSize(file.size)})</span>
                    </span>
                    <button
                      type="button"
                      onClick={() => removeModalFile(idx)}
                      className="inline-flex items-center gap-1 text-[#BE123C] hover:underline shrink-0"
                    >
                      <Trash2 size={12} />
                      Gỡ
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </form>
      </Modal>
    </CustomerPortalLayout>
  );
}
