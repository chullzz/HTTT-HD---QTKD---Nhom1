import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useSearchParams } from 'react-router';
import {
  CheckCircle2,
  ClipboardCheck,
  Download,
  FileSpreadsheet,
  FileText,
  History,
  Lock,
  MessageSquareWarning,
  Paperclip,
  Pencil,
  RefreshCw,
  Search,
  Send,
  Trash2,
} from 'lucide-react';
import LockedVolumeAdjustmentModal from '../components/operations/LockedVolumeAdjustmentModal';
import ProductionValidationPanel, { VolumeRowWarningBadges } from '../components/operations/ProductionValidationPanel';
import AlertBanner from '../components/ui/AlertBanner';
import Badge from '../components/ui/Badge';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import DateField, { dmyToIso, isoToDmy } from '../components/ui/DateField';
import Modal from '../components/ui/Modal';
import useAuthUser from '../hooks/useAuthUser';
import { apiDownload, apiFetch } from '../services/api';
import { canAdjustLockedVolume } from '../services/lockedVolumeAdjustment';
import { PERMISSIONS } from '../services/permissions';
import { groupWarningsByVolumeId } from '../services/productionValidation';
import { RECONCILIATION_STATUS_LABELS, formatQuantity } from '../services/productionVolume';
import {
  ALLOWED_EVIDENCE_EXTENSIONS,
  MAX_RECONCILIATION_NOTE_LENGTH,
  RECONCILIATION_ACTION_LABELS,
  RECONCILIATION_STATUS_BADGES,
  buildPeriodsFilterQuery,
  buildStatementFileName,
  canExportStatement,
  canRecordManualReconciliation,
  canSendReconciliation,
  evaluateLockEligibility,
  resolveInitialSendDueDateIso,
  validateManualReconciliation,
} from '../services/productionReconciliation';

const selectClass =
  'w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0F766E] focus:ring-1 focus:ring-[#0F766E]';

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

function makeIdempotencyKey() {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `recon-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
}

function StatusBadge({ status }) {
  const meta = RECONCILIATION_STATUS_BADGES[status] ?? {
    status: 'draft',
    label: RECONCILIATION_STATUS_LABELS[status] ?? status ?? '—',
  };
  return <Badge status={meta.status} text={meta.label} />;
}

export default function ProductionReconciliationPage() {
  const { can, user } = useAuthUser();
  const canImport = can(PERMISSIONS.VolumeImport);
  const canReconcile = can(PERMISSIONS.VolumeReconcile);
  const canLock = can(PERMISSIONS.VolumeLock);

  const [searchParams] = useSearchParams();
  const initialPeriodId = searchParams.get('periodId') || '';
  const initialContractId = searchParams.get('contractId') || '';

  const [lookups, setLookups] = useState({ customers: [], contracts: [] });
  const [filters, setFilters] = useState({
    customerId: '',
    contractId: initialContractId,
    reconciliationStatus: '',
    lockFilter: 'ALL',
    q: '',
  });

  const [periods, setPeriods] = useState([]);
  const [loadingList, setLoadingList] = useState(true);
  const [listError, setListError] = useState(null);

  const [selectedPeriodId, setSelectedPeriodId] = useState(initialPeriodId);
  const [statement, setStatement] = useState(null);
  const [validationState, setValidationState] = useState(null);
  const [loadingDetail, setLoadingDetail] = useState(false);
  const [detailError, setDetailError] = useState(null);

  const [notice, setNotice] = useState(null);
  const [exportingFormat, setExportingFormat] = useState(null);
  const [downloadingAttachmentId, setDownloadingAttachmentId] = useState(null);

  // Hộp thoại gửi yêu cầu đối soát qua Cổng khách hàng
  const [sendModalOpen, setSendModalOpen] = useState(false);
  const [sendDueDateDmy, setSendDueDateDmy] = useState('');
  const [sendNote, setSendNote] = useState('');
  const [sendError, setSendError] = useState(null);
  const [sendingReconcile, setSendingReconcile] = useState(false);
  const sendKeyRef = useRef(null);

  // Hộp thoại ghi nhận ý kiến khách hàng (Đồng ý / Báo sai)
  const [manualModalOpen, setManualModalOpen] = useState(false);
  const [manualDecision, setManualDecision] = useState('Agreed');
  const [manualNote, setManualNote] = useState('');
  const [manualFiles, setManualFiles] = useState([]);
  const [manualFieldErrors, setManualFieldErrors] = useState({});
  const [manualError, setManualError] = useState(null);
  const [savingManual, setSavingManual] = useState(false);
  const manualKeyRef = useRef(null);

  // Hộp thoại xác nhận khóa kỳ sản lượng
  const [lockModalOpen, setLockModalOpen] = useState(false);

  // Điều chỉnh sản lượng sau khóa kỳ (UC-46)
  const [adjustingVolumeId, setAdjustingVolumeId] = useState(null);
  const closeAdjustment = useCallback(() => setAdjustingVolumeId(null), []);
  const canAdjustLocked = canAdjustLockedVolume(user, statement?.isLocked);
  const [lockError, setLockError] = useState(null);
  const [locking, setLocking] = useState(false);
  const lockKeyRef = useRef(null);

  useEffect(() => {
    apiFetch('/api/v1/production-periods/lookups')
      .then((data) => {
        setLookups({
          customers: data?.customers ?? [],
          contracts: data?.contracts ?? [],
        });
      })
      .catch((err) => {
        setListError(
          err.status === 403
            ? 'Bạn không có quyền xem dữ liệu kỳ sản lượng.'
            : 'Không tải được danh mục khách hàng và hợp đồng.'
        );
      });
  }, []);

  const filteredContracts = useMemo(() => {
    if (!filters.customerId) return lookups.contracts;
    return lookups.contracts.filter((c) => c.customerId === filters.customerId);
  }, [lookups.contracts, filters.customerId]);

  const loadPeriods = useCallback(async (currentFilters, preferredPeriodId) => {
    setLoadingList(true);
    setListError(null);
    try {
      const qs = buildPeriodsFilterQuery(currentFilters);
      const data = await apiFetch(`/api/v1/production-periods${qs ? `?${qs}` : ''}`);
      const list = Array.isArray(data) ? data : [];
      setPeriods(list);
      setSelectedPeriodId((prev) => {
        const target = preferredPeriodId ?? prev;
        if (target && list.some((item) => item.id === target)) return target;
        return list[0]?.id ?? '';
      });
    } catch (err) {
      setListError(
        err.status === 403
          ? 'Bạn không có quyền xem danh sách kỳ sản lượng.'
          : err.message || 'Không tải được danh sách kỳ sản lượng.'
      );
      setPeriods([]);
    } finally {
      setLoadingList(false);
    }
  }, []);

  useEffect(() => {
    loadPeriods(filters);
  }, [filters, loadPeriods]);

  const loadStatementDetail = useCallback(async (periodId) => {
    if (!periodId) {
      setStatement(null);
      setDetailError(null);
      return;
    }
    setLoadingDetail(true);
    setDetailError(null);
    try {
      const detail = await apiFetch(`/api/v1/production-periods/${periodId}/statement-preview`);
      setStatement(detail);
    } catch (err) {
      setDetailError(err.message || 'Không tải được chi tiết bảng kê sản lượng.');
      setStatement(null);
    } finally {
      setLoadingDetail(false);
    }
  }, []);

  useEffect(() => {
    loadStatementDetail(selectedPeriodId);
  }, [selectedPeriodId, loadStatementDetail]);

  const updateFilter = (patch) => {
    setFilters((prev) => {
      const next = { ...prev, ...patch };
      if ('customerId' in patch && patch.customerId) {
        const stillValid = lookups.contracts.some(
          (c) => c.id === next.contractId && c.customerId === patch.customerId
        );
        if (!stillValid) next.contractId = '';
      }
      return next;
    });
  };

  const handleExport = async (format) => {
    if (!statement || exportingFormat) return;
    setExportingFormat(format);
    setNotice(null);
    try {
      const isExcel = format === 'excel';
      const ext = isExcel ? '.xlsx' : '.pdf';
      const endpoint = isExcel ? 'export-excel' : 'export-pdf';
      await apiDownload(
        `/api/v1/production-periods/${statement.periodId}/${endpoint}`,
        buildStatementFileName(statement, ext)
      );
      setNotice({
        type: 'success',
        title: isExcel ? 'Đã xuất bảng kê sản lượng ra tệp Excel' : 'Đã xuất bảng kê sản lượng ra tệp PDF',
        message: `Bảng kê của kỳ "${statement.periodName}" (${statement.customerName}) đã được tải xuống máy.`,
      });
    } catch (err) {
      setNotice({
        type: 'error',
        title: 'Không xuất được bảng kê sản lượng',
        message: err?.payload?.detail || err?.message || 'Vui lòng kiểm tra dữ liệu sản lượng và thử lại.',
      });
    } finally {
      setExportingFormat(null);
    }
  };

  const handleDownloadAttachment = async (attachment) => {
    if (!statement || !attachment || downloadingAttachmentId) return;
    setDownloadingAttachmentId(attachment.id);
    try {
      await apiDownload(
        `/api/v1/production-periods/${statement.periodId}/attachments/${attachment.id}`,
        attachment.fileName
      );
    } catch (err) {
      setNotice({
        type: 'error',
        title: 'Không tải được tệp đính kèm',
        message: err?.payload?.detail || err?.message || 'Tệp không khả dụng hoặc đã bị xóa.',
      });
    } finally {
      setDownloadingAttachmentId(null);
    }
  };

  const openSendModal = () => {
    sendKeyRef.current = makeIdempotencyKey();
    const initialDueIso = resolveInitialSendDueDateIso(statement?.reconciliationDueAt);
    setSendDueDateDmy(initialDueIso ? isoToDmy(initialDueIso) : '');
    setSendNote('');
    setSendError(null);
    setSendModalOpen(true);
  };

  const handleSendReconciliation = async (event) => {
    event.preventDefault();
    if (!statement || sendingReconcile) return;

    let dueAt = null;
    if (sendDueDateDmy.trim()) {
      const iso = dmyToIso(sendDueDateDmy.trim());
      if (!iso) {
        setSendError('Hạn đối soát không đúng định dạng DD/MM/YYYY.');
        return;
      }
      dueAt = `${iso}T23:59:59+07:00`;
    }

    if (sendNote.trim().length > MAX_RECONCILIATION_NOTE_LENGTH) {
      setSendError(`Ghi chú tối đa ${MAX_RECONCILIATION_NOTE_LENGTH} ký tự.`);
      return;
    }

    setSendingReconcile(true);
    setSendError(null);
    try {
      const key = sendKeyRef.current || makeIdempotencyKey();
      sendKeyRef.current = key;
      const result = await apiFetch(`/api/v1/production-periods/${statement.periodId}/reconcile`, {
        method: 'POST',
        headers: { 'Idempotency-Key': key },
        body: JSON.stringify({
          dueAt,
          note: sendNote.trim() || null,
        }),
      });
      if (!result) return;
      setStatement(result.statement);
      setSendModalOpen(false);
      setNotice({
        type: 'success',
        title: `Đã phát hành bản kê v${result.statement.statementVersion} và gửi đối soát`,
        message: 'Hệ thống đã lưu bản kê PDF & Excel của kỳ và gửi yêu cầu đối soát tới Khách hàng.',
      });
      loadPeriods(filters, statement.periodId);
    } catch (err) {
      setSendError(
        err?.errors?.dueAt
        || err?.errors?.note
        || err?.payload?.detail
        || err?.message
        || 'Không gửi được yêu cầu đối soát.'
      );
      if (err?.status === 409) {
        sendKeyRef.current = null;
        loadStatementDetail(statement.periodId);
      }
    } finally {
      setSendingReconcile(false);
    }
  };

  const openManualModal = () => {
    manualKeyRef.current = makeIdempotencyKey();
    setManualDecision('Agreed');
    setManualNote('');
    setManualFiles([]);
    setManualFieldErrors({});
    setManualError(null);
    setManualModalOpen(true);
  };

  const handleManualFilesChange = (event) => {
    const incoming = Array.from(event.target.files ?? []);
    if (incoming.length === 0) return;
    const nextFiles = [...manualFiles, ...incoming];
    setManualFiles(nextFiles);
    manualKeyRef.current = null;
    const validation = validateManualReconciliation({
      decision: manualDecision,
      note: manualNote,
      files: nextFiles,
    });
    setManualFieldErrors((prev) => ({ ...prev, files: validation.files }));
    event.target.value = '';
  };

  const handleRemoveManualFile = (idx) => {
    const nextFiles = manualFiles.filter((_, index) => index !== idx);
    setManualFiles(nextFiles);
    manualKeyRef.current = null;
    const validation = validateManualReconciliation({
      decision: manualDecision,
      note: manualNote,
      files: nextFiles,
    });
    setManualFieldErrors((prev) => ({ ...prev, files: validation.files }));
  };

  const handleSaveManualReconciliation = async (event) => {
    event.preventDefault();
    if (!statement || savingManual) return;

    const errors = validateManualReconciliation({
      decision: manualDecision,
      note: manualNote,
      files: manualFiles,
    });
    if (Object.keys(errors).length > 0) {
      setManualFieldErrors(errors);
      return;
    }

    setManualFieldErrors({});
    setManualError(null);
    setSavingManual(true);
    try {
      const key = manualKeyRef.current || makeIdempotencyKey();
      manualKeyRef.current = key;

      const formData = new FormData();
      formData.append('Decision', manualDecision);
      if (manualNote.trim()) {
        formData.append('Note', manualNote.trim());
      }
      for (const file of manualFiles) {
        formData.append('Files', file);
      }

      const result = await apiFetch(
        `/api/v1/production-periods/${statement.periodId}/reconcile-manual`,
        {
          method: 'POST',
          headers: { 'Idempotency-Key': key },
          body: formData,
        }
      );
      if (!result) return;
      setStatement(result.statement);
      setManualModalOpen(false);
      setNotice({
        type: manualDecision === 'Agreed' ? 'success' : 'warning',
        title:
          manualDecision === 'Agreed'
            ? 'Đã ghi nhận Khách hàng đồng ý bảng kê sản lượng'
            : 'Đã ghi nhận Khách hàng báo sai số liệu bảng kê',
        message:
          manualDecision === 'Agreed'
            ? 'Kỳ sản lượng đã đủ điều kiện để Trưởng phòng Khai thác khóa kỳ.'
            : 'Kỳ sản lượng chuyển sang trạng thái Khách hàng báo sai để kiểm tra và điều chỉnh số liệu.',
      });
      loadPeriods(filters, statement.periodId);
    } catch (err) {
      if (err?.errors && Object.keys(err.errors).length > 0) {
        setManualFieldErrors(err.errors);
      }
      setManualError(err?.payload?.detail || err?.message || 'Không ghi nhận được ý kiến khách hàng.');
      if (err?.status === 409) {
        manualKeyRef.current = null;
        loadStatementDetail(statement.periodId);
      }
    } finally {
      setSavingManual(false);
    }
  };

  const handleLockedVolumeAdjusted = (saved, adjusted) => {
    setAdjustingVolumeId(null);
    setNotice({
      type: 'success',
      title: 'Đã điều chỉnh sản lượng của kỳ đã khóa',
      message: `Số lượng đổi từ ${formatQuantity(saved.previousQuantity)} thành ${formatQuantity(saved.quantity)} ${adjusted.unit}. Kỳ chuyển sang Chờ đối soát lại.`,
    });
    loadStatementDetail(adjusted.periodId);
    loadPeriods(filters, adjusted.periodId);
  };

  const openLockModal = () => {
    lockKeyRef.current = makeIdempotencyKey();
    setLockError(null);
    setLockModalOpen(true);
  };

  const handleConfirmLockPeriod = async () => {
    if (!statement || locking) return;
    setLocking(true);
    setLockError(null);
    try {
      const key = lockKeyRef.current || makeIdempotencyKey();
      lockKeyRef.current = key;
      const result = await apiFetch(`/api/v1/production-periods/${statement.periodId}/lock`, {
        method: 'POST',
        headers: { 'Idempotency-Key': key },
      });
      if (!result) return;
      setStatement(result.statement);
      setLockModalOpen(false);
      setNotice({
        type: 'success',
        title: 'Đã khóa kỳ sản lượng và thông báo cho Kế toán',
        message: `Kỳ "${result.statement.periodName}" đã chốt số liệu bất biến. Đã gửi thông báo tới bộ phận Kế toán để lập Bảng thanh toán.`,
      });
      loadPeriods(filters, statement.periodId);
    } catch (err) {
      setLockError(err?.payload?.detail || err?.message || 'Không thể khóa kỳ sản lượng.');
      if (err?.status === 409) {
        lockKeyRef.current = null;
        loadStatementDetail(statement.periodId);
        loadPeriods(filters, statement.periodId);
      }
    } finally {
      setLocking(false);
    }
  };

  const lockEligibility = useMemo(() => evaluateLockEligibility(statement), [statement]);
  const exportAllowed = canExportStatement(statement);
  const sendAllowed = canSendReconciliation(statement);
  const manualAllowed = canRecordManualReconciliation(statement);
  const warningsByVolume = useMemo(
    () => groupWarningsByVolumeId(validationState?.warnings ?? []),
    [validationState]
  );

  const handleValidationChange = useCallback((nextValidation) => {
    setValidationState(nextValidation);
    if (!nextValidation?.periodId) return;
    setPeriods((current) =>
      current.map((item) =>
        item.id === nextValidation.periodId
          ? {
              ...item,
              openWarningCount: nextValidation.openWarnings ?? 0,
              totalWarningCount: nextValidation.totalWarnings ?? 0,
            }
          : item
      )
    );
  }, []);

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-2xl font-heading font-bold text-[#0F172A] flex items-center gap-2.5">
            <ClipboardCheck className="w-6 h-6 text-[#0F766E]" />
            Đối soát sản lượng và khóa kỳ
          </h1>
          <p className="text-sm text-[#475569] mt-1">
            Xuất bảng kê chi tiết theo khách hàng và kỳ, ghi nhận ý kiến đối soát của khách hàng và khóa kỳ sản lượng chuyển Kế toán.
          </p>
        </div>
        <Button
          type="button"
          variant="secondary"
          icon={RefreshCw}
          disabled={loadingList || loadingDetail}
          onClick={() => {
            loadPeriods(filters, selectedPeriodId);
            if (selectedPeriodId) loadStatementDetail(selectedPeriodId);
          }}
        >
          Làm mới
        </Button>
      </div>

      {notice && (
        <AlertBanner
          type={notice.type}
          title={notice.title}
          message={notice.message}
          onClose={() => setNotice(null)}
        />
      )}

      {listError && <AlertBanner type="error" title="Lỗi tải dữ liệu" message={listError} />}

      {/* Bộ lọc Kỳ sản lượng */}
      <Card title="Tra cứu kỳ sản lượng" subtitle="Lọc theo Khách hàng, Hợp đồng, trạng thái đối soát và trạng thái khóa kỳ">
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-5">
          <div>
            <label htmlFor="filter-customer" className="block text-xs font-medium text-[#475569] mb-1.5">
              Khách hàng
            </label>
            <select
              id="filter-customer"
              value={filters.customerId}
              onChange={(e) => updateFilter({ customerId: e.target.value })}
              className={selectClass}
            >
              <option value="">Tất cả khách hàng</option>
              {lookups.customers.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.code} — {c.name}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label htmlFor="filter-contract" className="block text-xs font-medium text-[#475569] mb-1.5">
              Hợp đồng
            </label>
            <select
              id="filter-contract"
              value={filters.contractId}
              onChange={(e) => updateFilter({ contractId: e.target.value })}
              className={selectClass}
            >
              <option value="">Tất cả hợp đồng</option>
              {filteredContracts.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.code} — {c.name}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label htmlFor="filter-reconcile" className="block text-xs font-medium text-[#475569] mb-1.5">
              Trạng thái đối soát
            </label>
            <select
              id="filter-reconcile"
              value={filters.reconciliationStatus}
              onChange={(e) => updateFilter({ reconciliationStatus: e.target.value })}
              className={selectClass}
            >
              <option value="">Tất cả trạng thái</option>
              {Object.entries(RECONCILIATION_STATUS_LABELS).map(([code, label]) => (
                <option key={code} value={code}>
                  {label}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label htmlFor="filter-lock" className="block text-xs font-medium text-[#475569] mb-1.5">
              Trạng thái khóa kỳ
            </label>
            <select
              id="filter-lock"
              value={filters.lockFilter}
              onChange={(e) => updateFilter({ lockFilter: e.target.value })}
              className={selectClass}
            >
              <option value="ALL">Tất cả (Đang mở & Đã khóa)</option>
              <option value="UNLOCKED">Chưa khóa (Đang mở)</option>
              <option value="LOCKED">Đã khóa kỳ</option>
            </select>
          </div>

          <div>
            <label htmlFor="filter-q" className="block text-xs font-medium text-[#475569] mb-1.5">
              Từ khóa
            </label>
            <div className="relative">
              <Search className="w-4 h-4 text-[#94A3B8] absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                id="filter-q"
                type="text"
                value={filters.q}
                onChange={(e) => updateFilter({ q: e.target.value })}
                placeholder="Tên kỳ, mã HĐ, tên KH..."
                className="w-full h-10 pl-9 pr-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0F766E] focus:ring-1 focus:ring-[#0F766E]"
              />
            </div>
          </div>
        </div>
      </Card>

      {/* Danh sách Kỳ sản lượng */}
      <Card
        title={`Danh sách kỳ sản lượng (${periods.length})`}
        subtitle="Chọn một kỳ sản lượng bên dưới để xem trước bảng kê, xuất tệp PDF/Excel, ghi nhận ý kiến khách hàng hoặc khóa kỳ"
        bodyClassName="p-0"
      >
        {loadingList ? (
          <div className="p-6 text-sm text-[#475569]">Đang tải danh sách kỳ sản lượng...</div>
        ) : periods.length === 0 ? (
          <div className="p-8 text-center text-sm text-[#64748B]">
            Không có kỳ sản lượng nào khớp với điều kiện lọc hiện tại.
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm text-left">
              <thead className="bg-[#F8FAFC] text-xs font-semibold text-[#64748B] border-b border-[#E2E8F0]">
                <tr>
                  <th className="px-4 py-3">Kỳ sản lượng</th>
                  <th className="px-4 py-3">Khách hàng</th>
                  <th className="px-4 py-3">Hợp đồng</th>
                  <th className="px-4 py-3 text-right">Dòng / Dịch vụ</th>
                  <th className="px-4 py-3 text-right">Tổng số lượng</th>
                  <th className="px-4 py-3">Đối soát</th>
                  <th className="px-4 py-3">Khóa kỳ</th>
                  <th className="px-4 py-3 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#F1F5F9]">
                {periods.map((item) => {
                  const isSelected = item.id === selectedPeriodId;
                  return (
                    <tr
                      key={item.id}
                      onClick={() => setSelectedPeriodId(item.id)}
                      className={`cursor-pointer transition-colors ${
                        isSelected ? 'bg-[#F0FDFA]' : 'hover:bg-[#F8FAFC]'
                      }`}
                    >
                      <td className="px-4 py-3">
                        <div className="font-semibold text-[#0F172A]">{item.periodName}</div>
                        <div className="text-xs text-[#64748B] tabular-nums">
                          {isoToDmy(item.periodStart)} – {isoToDmy(item.periodEnd)}
                        </div>
                      </td>
                      <td className="px-4 py-3">
                        <div className="font-medium text-[#0F172A]">{item.customerName}</div>
                        <div className="text-xs text-[#64748B]">{item.customerCode}</div>
                      </td>
                      <td className="px-4 py-3">
                        <div className="font-medium text-[#0F172A]">{item.contractCode}</div>
                        <div className="text-xs text-[#64748B] truncate max-w-[220px]">{item.contractName}</div>
                      </td>
                      <td className="px-4 py-3 text-right tabular-nums text-[#334155]">
                        <div>{item.volumeCount} dòng · {item.serviceCount} DV</div>
                        {item.openWarningCount > 0 && (
                          <div className="mt-1">
                            <Badge status="warning" text={`${item.openWarningCount} cảnh báo`} />
                          </div>
                        )}
                      </td>
                      <td className="px-4 py-3 text-right tabular-nums font-semibold text-[#0F172A]">
                        {formatQuantity(item.totalQuantity)}
                      </td>
                      <td className="px-4 py-3 whitespace-nowrap">
                        <div className="flex items-center gap-1.5">
                          <StatusBadge status={item.reconciliationStatus} />
                          {item.statementVersion > 0 && (
                            <span className="text-xs font-medium text-[#64748B] tabular-nums">
                              v{item.statementVersion}
                            </span>
                          )}
                        </div>
                      </td>
                      <td className="px-4 py-3 whitespace-nowrap">
                        {item.isLocked ? (
                          <Badge status="active" text="Đã khóa kỳ" />
                        ) : (
                          <Badge status="draft" text="Đang mở" />
                        )}
                      </td>
                      <td className="px-4 py-3 text-right whitespace-nowrap">
                        <span
                          className={`inline-flex items-center rounded px-2.5 py-1 text-xs font-semibold ${
                            isSelected
                              ? 'bg-[#0F766E] text-white'
                              : 'border border-[#CBD5E1] bg-white text-[#334155]'
                          }`}
                        >
                          {isSelected ? 'Đang xem' : 'Chọn kỳ'}
                        </span>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      {/* Chi tiết Bảng kê & Thao tác Đối soát / Khóa kỳ */}
      {detailError && <AlertBanner type="error" title="Không tải được bảng kê" message={detailError} />}

      {loadingDetail && (
        <Card>
          <p className="text-sm text-[#475569]">Đang tải bảng kê chi tiết sản lượng...</p>
        </Card>
      )}

      {!loadingDetail && statement && (
        <div className="space-y-6">
          <Card
            title={`Bảng kê sản lượng: ${statement.periodName}`}
            subtitle={`${statement.customerCode} — ${statement.customerName} · MST: ${statement.customerTaxCode}`}
            headerAction={
              <div className="flex flex-wrap items-center gap-2">
                <StatusBadge status={statement.reconciliationStatus} />
                {statement.isLocked ? (
                  <Badge status="active" text="Đã khóa kỳ" />
                ) : (
                  <Badge status="draft" text="Đang mở" />
                )}
              </div>
            }
          >
            <div className="grid grid-cols-1 gap-4 text-sm sm:grid-cols-2 lg:grid-cols-4 pb-5 border-b border-[#F1F5F9]">
              <div>
                <div className="text-xs text-[#64748B]">Hợp đồng</div>
                <div className="mt-0.5 font-semibold text-[#0F172A]">{statement.contractCode}</div>
                <div className="text-xs text-[#475569]">{statement.contractName}</div>
              </div>
              <div>
                <div className="text-xs text-[#64748B]">Khoảng thời gian kỳ</div>
                <div className="mt-0.5 font-semibold text-[#0F172A] tabular-nums">
                  {isoToDmy(statement.periodStart)} – {isoToDmy(statement.periodEnd)}
                </div>
                <div className="text-xs text-[#475569] tabular-nums">
                  {statement.totalVolumeRows} dòng chứng từ · Tổng SL: {formatQuantity(statement.totalQuantity)}
                </div>
              </div>
              <div>
                <div className="text-xs text-[#64748B]">Bản kê đối soát</div>
                <div className="mt-0.5 font-semibold text-[#0F172A] tabular-nums">
                  {statement.statementVersion > 0 ? `Phiên bản v${statement.statementVersion}` : 'Chưa gửi đối soát'}
                </div>
                <div className="text-xs text-[#475569] tabular-nums">
                  {statement.reconciliationDueAt
                    ? `Hạn phản hồi: ${formatDateTime(statement.reconciliationDueAt)}`
                    : statement.reconciliationSentAt
                      ? `Gửi lúc: ${formatDateTime(statement.reconciliationSentAt)}`
                      : 'Có thể xuất bảng kê xem trước'}
                </div>
              </div>
              <div>
                <div className="text-xs text-[#64748B]">Thông tin khóa kỳ</div>
                {statement.isLocked ? (
                  <>
                    <div className="mt-0.5 font-semibold text-[#15803D]">
                      {statement.lockedByName || 'Trưởng phòng Khai thác'}
                    </div>
                    <div className="text-xs text-[#475569] tabular-nums">
                      Khóa lúc: {formatDateTime(statement.lockedAt)}
                    </div>
                  </>
                ) : (
                  <>
                    <div className="mt-0.5 font-medium text-[#475569]">Chưa khóa kỳ</div>
                    <div className="text-xs text-[#64748B]">
                      Chỉ khóa khi khách hàng đã đồng ý
                    </div>
                  </>
                )}
              </div>
            </div>

            {/* Thanh nút nghiệp vụ theo phân quyền */}
            <div className="pt-4 flex flex-wrap items-center justify-between gap-3">
              <div className="flex flex-wrap items-center gap-2.5">
                {canReconcile && (
                  <>
                    <Button
                      type="button"
                      variant="secondary"
                      icon={Download}
                      disabled={!exportAllowed || Boolean(exportingFormat)}
                      onClick={() => handleExport('pdf')}
                    >
                      {exportingFormat === 'pdf' ? 'Đang xuất PDF...' : 'Xuất bảng kê PDF'}
                    </Button>
                    <Button
                      type="button"
                      variant="secondary"
                      icon={FileSpreadsheet}
                      disabled={!exportAllowed || Boolean(exportingFormat)}
                      onClick={() => handleExport('excel')}
                    >
                      {exportingFormat === 'excel' ? 'Đang xuất Excel...' : 'Xuất bảng kê Excel'}
                    </Button>
                    <Button
                      type="button"
                      variant="secondary"
                      icon={Send}
                      disabled={!sendAllowed}
                      onClick={openSendModal}
                    >
                      Gửi yêu cầu đối soát
                    </Button>
                    <Button
                      type="button"
                      variant="primary"
                      icon={CheckCircle2}
                      disabled={!manualAllowed}
                      onClick={openManualModal}
                    >
                      Ghi nhận ý kiến khách hàng
                    </Button>
                  </>
                )}
              </div>

              {canLock && (
                <div className="flex flex-wrap items-center gap-2.5">
                  <Button
                    type="button"
                    variant="primary"
                    icon={Lock}
                    disabled={!lockEligibility.canLock}
                    onClick={openLockModal}
                  >
                    Khóa kỳ sản lượng
                  </Button>
                </div>
              )}
            </div>

            {statement.totalVolumeRows === 0 && (
              <p className="mt-3 text-xs text-[#B45309]">
                Kỳ sản lượng này chưa có dòng sản lượng thực tế. Vui lòng nhập hoặc import sản lượng trước khi xuất bảng kê và đối soát.
              </p>
            )}

            {canLock && !statement.isLocked && !lockEligibility.canLock && statement.totalVolumeRows > 0 && (
              <p className="mt-3 text-xs text-[#475569] bg-[#F8FAFC] border border-[#E2E8F0] rounded px-3 py-2">
                <strong className="font-semibold text-[#0F172A]">Điều kiện khóa kỳ:</strong> {lockEligibility.reason}
              </p>
            )}

            {!statement.isLocked && validationState?.openWarnings > 0 && (
              <AlertBanner
                className="mt-3"
                type="warning"
                title={`Kỳ sản lượng còn ${validationState.openWarnings} cảnh báo số liệu chưa xác nhận`}
                message="Vui lòng kiểm tra danh sách cảnh báo bên dưới, điều chỉnh số liệu nếu nhập sai hoặc ghi chú xác nhận trước khi gửi đối soát và khóa kỳ."
              />
            )}
          </Card>

          {/* Kiểm tra tính hợp lệ số liệu sản lượng (UC-35, PB-37, TASK-85) */}
          <ProductionValidationPanel
            periodId={statement.periodId}
            periodName={statement.periodName}
            isLocked={statement.isLocked}
            volumeCount={statement.totalVolumeRows}
            canImport={canImport}
            canReconcile={canReconcile}
            onValidationChange={handleValidationChange}
          />

          {/* Tổng hợp sản lượng theo Dịch vụ */}
          <Card
            title="Tổng hợp sản lượng theo dịch vụ"
            subtitle="Số liệu cộng dồn theo từng dịch vụ phát sinh trong kỳ"
            bodyClassName="p-0"
          >
            {statement.summaryLines?.length > 0 ? (
              <div className="overflow-x-auto">
                <table className="w-full text-sm text-left">
                  <thead className="bg-[#F8FAFC] text-xs font-semibold text-[#64748B] border-b border-[#E2E8F0]">
                    <tr>
                      <th className="px-4 py-3 w-16">STT</th>
                      <th className="px-4 py-3">Mã dịch vụ</th>
                      <th className="px-4 py-3">Tên dịch vụ</th>
                      <th className="px-4 py-3">Đơn vị tính</th>
                      <th className="px-4 py-3 text-right">Số dòng chứng từ</th>
                      <th className="px-4 py-3 text-right">Tổng số lượng</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[#F1F5F9]">
                    {statement.summaryLines.map((line, index) => (
                      <tr key={line.serviceId} className="hover:bg-[#F8FAFC]">
                        <td className="px-4 py-2.5 tabular-nums text-[#64748B]">{index + 1}</td>
                        <td className="px-4 py-2.5 font-semibold text-[#0F172A]">{line.serviceCode}</td>
                        <td className="px-4 py-2.5 text-[#0F172A]">{line.serviceName}</td>
                        <td className="px-4 py-2.5 text-[#475569]">{line.unit}</td>
                        <td className="px-4 py-2.5 text-right tabular-nums text-[#334155]">{line.voucherCount}</td>
                        <td className="px-4 py-2.5 text-right tabular-nums font-semibold text-[#0F172A]">
                          {formatQuantity(line.totalQuantity)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ) : (
              <div className="p-6 text-sm text-[#64748B]">Chưa có dữ liệu tổng hợp sản lượng trong kỳ.</div>
            )}
          </Card>

          {/* Chi tiết các dòng chứng từ sản lượng */}
          <Card
            title={`Chi tiết chứng từ sản lượng (${statement.volumeLines?.length ?? 0})`}
            subtitle="Danh sách từng lần thực hiện dịch vụ và chứng từ gốc trong kỳ"
            bodyClassName="p-0"
          >
            {statement.volumeLines?.length > 0 ? (
              <div className="overflow-x-auto">
                <table className="w-full text-sm text-left">
                  <thead className="bg-[#F8FAFC] text-xs font-semibold text-[#64748B] border-b border-[#E2E8F0]">
                    <tr>
                      <th className="px-4 py-3">Ngày phát sinh</th>
                      <th className="px-4 py-3">Dịch vụ</th>
                      <th className="px-4 py-3">Số chứng từ</th>
                      <th className="px-4 py-3">Ngày chứng từ</th>
                      <th className="px-4 py-3 text-right">Số lượng</th>
                      <th className="px-4 py-3">ĐVT</th>
                      <th className="px-4 py-3">Kiểm tra dữ liệu</th>
                      <th className="px-4 py-3">Tệp chứng từ</th>
                      {canAdjustLocked && <th className="px-4 py-3 text-right">Thao tác</th>}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[#F1F5F9]">
                    {statement.volumeLines.map((row) => (
                      <tr key={row.id} className="hover:bg-[#F8FAFC]">
                        <td className="px-4 py-2.5 tabular-nums whitespace-nowrap">{isoToDmy(row.occurrenceDate)}</td>
                        <td className="px-4 py-2.5">
                          <span className="font-semibold text-[#0F172A]">{row.serviceCode}</span>
                          <span className="text-[#475569]"> — {row.serviceName}</span>
                        </td>
                        <td className="px-4 py-2.5 font-medium text-[#0F172A]">{row.documentNumber || '—'}</td>
                        <td className="px-4 py-2.5 tabular-nums whitespace-nowrap">
                          {row.documentDate ? isoToDmy(row.documentDate) : '—'}
                        </td>
                        <td className="px-4 py-2.5 text-right tabular-nums font-semibold text-[#0F172A]">
                          {formatQuantity(row.quantity)}
                        </td>
                        <td className="px-4 py-2.5 text-[#475569]">{row.unit}</td>
                        <td className="px-4 py-2.5">
                          <VolumeRowWarningBadges
                            warnings={warningsByVolume.get(row.id)}
                            hasValidated={Boolean(validationState?.hasValidated)}
                          />
                        </td>
                        <td className="px-4 py-2.5">
                          {row.attachments?.length > 0 ? (
                            <div className="flex flex-wrap gap-1.5">
                              {row.attachments.map((att) => (
                                <button
                                  key={att.id}
                                  type="button"
                                  disabled={downloadingAttachmentId === att.id}
                                  onClick={() => handleDownloadAttachment(att)}
                                  className="inline-flex items-center gap-1 rounded border border-[#CBD5E1] bg-[#F8FAFC] px-2 py-0.5 text-xs text-[#0F766E] hover:bg-[#F0FDFA]"
                                >
                                  <Paperclip className="w-3 h-3" />
                                  <span className="truncate max-w-[140px]">{att.fileName}</span>
                                </button>
                              ))}
                            </div>
                          ) : (
                            <span className="text-xs text-[#94A3B8]">—</span>
                          )}
                        </td>
                        {canAdjustLocked && (
                          <td className="px-4 py-2.5 text-right whitespace-nowrap">
                            <Button size="sm" variant="secondary" icon={Pencil} onClick={() => setAdjustingVolumeId(row.id)}>
                              Điều chỉnh
                            </Button>
                          </td>
                        )}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ) : (
              <div className="p-6 text-sm text-[#64748B]">Chưa có chứng từ sản lượng nào trong kỳ này.</div>
            )}
          </Card>

          {/* Tệp bản kê / Tệp xác nhận & Lịch sử đối soát */}
          <div className="grid grid-cols-1 gap-6 lg:grid-cols-2">
            <div className="space-y-6">
              <Card
                title="Tệp bản kê & biên bản xác nhận khách hàng"
                subtitle="Bản kê đã gửi đối soát và các tệp xác nhận, email, biên bản đính kèm"
              >
                <div className="space-y-4 text-sm">
                  <div>
                    <div className="text-xs font-semibold text-[#64748B] uppercase tracking-wider mb-2">
                      Bản kê đã phát hành ({statement.statementAttachments?.length ?? 0})
                    </div>
                    {statement.statementAttachments?.length > 0 ? (
                      <ul className="divide-y divide-[#F1F5F9] border border-[#E2E8F0] rounded-md">
                        {statement.statementAttachments.map((file) => (
                          <li key={file.id} className="flex items-center justify-between gap-3 px-3 py-2.5">
                            <div className="flex items-center gap-2.5 min-w-0">
                              <FileText className="w-4 h-4 text-[#0F766E] shrink-0" />
                              <div className="min-w-0">
                                <p className="text-xs font-semibold text-[#0F172A] truncate">{file.fileName}</p>
                                <p className="text-[11px] text-[#64748B] tabular-nums">
                                  {formatFileSize(file.sizeBytes)} · {formatDateTime(file.uploadedAt)}
                                </p>
                              </div>
                            </div>
                            <Button
                              type="button"
                              variant="secondary"
                              icon={Download}
                              disabled={downloadingAttachmentId === file.id}
                              onClick={() => handleDownloadAttachment(file)}
                            >
                              Tải
                            </Button>
                          </li>
                        ))}
                      </ul>
                    ) : (
                      <p className="text-xs text-[#64748B]">Chưa có tệp bản kê phát hành qua Cổng khách hàng.</p>
                    )}
                  </div>

                  <div>
                    <div className="text-xs font-semibold text-[#64748B] uppercase tracking-wider mb-2">
                      Tệp xác nhận / phản hồi của khách hàng ({statement.reconciliationAttachments?.length ?? 0})
                    </div>
                    {statement.reconciliationAttachments?.length > 0 ? (
                      <ul className="divide-y divide-[#F1F5F9] border border-[#E2E8F0] rounded-md">
                        {statement.reconciliationAttachments.map((file) => (
                          <li key={file.id} className="flex items-center justify-between gap-3 px-3 py-2.5">
                            <div className="flex items-center gap-2.5 min-w-0">
                              <Paperclip className="w-4 h-4 text-[#0F766E] shrink-0" />
                              <div className="min-w-0">
                                <p className="text-xs font-semibold text-[#0F172A] truncate">{file.fileName}</p>
                                <p className="text-[11px] text-[#64748B] tabular-nums">
                                  {formatFileSize(file.sizeBytes)} · {formatDateTime(file.uploadedAt)}
                                </p>
                              </div>
                            </div>
                            <Button
                              type="button"
                              variant="secondary"
                              icon={Download}
                              disabled={downloadingAttachmentId === file.id}
                              onClick={() => handleDownloadAttachment(file)}
                            >
                              Tải
                            </Button>
                          </li>
                        ))}
                      </ul>
                    ) : (
                      <p className="text-xs text-[#64748B]">Chưa có tệp biên bản xác nhận đính kèm.</p>
                    )}
                  </div>
                </div>
              </Card>

              {statement.customerFeedbacks?.length > 0 && (
                <Card
                  title={`Phản hồi từ Cổng khách hàng (${statement.customerFeedbacks.length})`}
                  subtitle="Ý kiến báo sai hoặc đề nghị kiểm tra số liệu khách hàng đã gửi"
                  headerAction={<MessageSquareWarning className="w-4 h-4 text-[#B45309]" />}
                >
                  <ul className="space-y-3 text-xs">
                    {statement.customerFeedbacks.map((fb) => (
                      <li key={fb.id} className="rounded-md border border-[#FDE68A] bg-[#FFFBEB] p-3 space-y-1.5">
                        <div className="flex items-center justify-between gap-2">
                          <span className="font-bold text-[#0F172A]">{fb.requestCode}</span>
                          <span className="text-[#64748B] tabular-nums">{formatDateTime(fb.createdAt)}</span>
                        </div>
                        {fb.reason && <div className="font-semibold text-[#B45309]">{fb.reason}</div>}
                        <p className="text-[#334155] whitespace-pre-line">{fb.content}</p>
                        {fb.attachments?.length > 0 && (
                          <div className="pt-1.5 flex flex-wrap gap-1.5">
                            {fb.attachments.map((att) => (
                              <button
                                key={att.id}
                                type="button"
                                disabled={downloadingAttachmentId === att.id}
                                onClick={() => handleDownloadAttachment(att)}
                                className="inline-flex items-center gap-1 rounded border border-[#CBD5E1] bg-white px-2 py-0.5 text-xs font-medium text-[#0F766E] hover:bg-[#F0FDFA]"
                              >
                                <Download className="w-3 h-3" />
                                {att.fileName}
                              </button>
                            ))}
                          </div>
                        )}
                      </li>
                    ))}
                  </ul>
                </Card>
              )}
            </div>

            <Card
              title={`Lịch sử đối soát và khóa kỳ (${statement.reconciliationHistory?.length ?? 0})`}
              subtitle="Nhật ký các lần gửi bản kê, ghi nhận ý kiến khách hàng và khóa kỳ"
              headerAction={<History className="w-4 h-4 text-[#64748B]" />}
            >
              {statement.reconciliationHistory?.length > 0 ? (
                <ol className="space-y-3 text-xs">
                  {statement.reconciliationHistory.map((entry, index) => (
                    <li
                      key={`${entry.action}-${entry.at ?? index}`}
                      className="rounded-md border border-[#E2E8F0] bg-[#F8FAFC] p-3 space-y-1"
                    >
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <span className="font-semibold text-[#0F172A]">
                          {RECONCILIATION_ACTION_LABELS[entry.action] ?? entry.action}
                        </span>
                        <span className="text-[#64748B] tabular-nums">{formatDateTime(entry.at)}</span>
                      </div>
                      <div className="text-[#475569]">
                        {entry.actorName && <span>Thực hiện bởi: <strong>{entry.actorName}</strong></span>}
                        {entry.statementVersion > 0 && (
                          <span className="ml-2 tabular-nums text-[#0F766E] font-semibold">
                            · Bản kê v{entry.statementVersion}
                          </span>
                        )}
                        {entry.requestCode && (
                          <span className="ml-2 font-semibold text-[#B45309]">· Mã phản hồi: {entry.requestCode}</span>
                        )}
                      </div>
                      {entry.newStatus && (
                        <div className="text-[#64748B]">
                          Trạng thái:{' '}
                          <span className="font-medium text-[#334155]">
                            {RECONCILIATION_STATUS_LABELS[entry.newStatus] ?? entry.newStatus}
                          </span>
                        </div>
                      )}
                      {entry.note && <p className="text-[#334155] whitespace-pre-line pt-0.5">{entry.note}</p>}
                    </li>
                  ))}
                </ol>
              ) : (
                <p className="text-xs text-[#64748B]">Chưa có lịch sử đối soát cho kỳ sản lượng này.</p>
              )}
            </Card>
          </div>
        </div>
      )}

      <LockedVolumeAdjustmentModal volumeId={adjustingVolumeId} onClose={closeAdjustment} onSaved={handleLockedVolumeAdjusted} />

      {/* Modal Gửi yêu cầu đối soát qua Cổng khách hàng */}
      <Modal
        isOpen={sendModalOpen}
        onClose={() => !sendingReconcile && setSendModalOpen(false)}
        title="Gửi bản kê yêu cầu khách hàng đối soát"
        subtitle={statement ? `${statement.periodName} · ${statement.customerName}` : ''}
        footer={
          <>
            <Button
              type="button"
              variant="secondary"
              disabled={sendingReconcile}
              onClick={() => setSendModalOpen(false)}
            >
              Hủy
            </Button>
            <Button
              type="submit"
              form="send-reconcile-form"
              variant="primary"
              icon={Send}
              disabled={sendingReconcile}
            >
              {sendingReconcile ? 'Đang gửi bản kê...' : 'Phát hành & Gửi đối soát'}
            </Button>
          </>
        }
      >
        <form id="send-reconcile-form" onSubmit={handleSendReconciliation} className="space-y-4 text-sm">
          {sendError && <AlertBanner type="error" title={sendError} />}
          <div className="rounded-md bg-[#F0FDFA] border border-[#99F6E4] p-3.5 text-xs text-[#115E59]">
            Hệ thống sẽ tự động xuất bản kê chi tiết sản lượng (PDF và Excel) phiên bản{' '}
            <strong>v{(statement?.statementVersion ?? 0) + 1}</strong>, lưu đính kèm vào kỳ sản lượng và gửi thông báo tới tài khoản Cổng khách hàng của{' '}
            <strong>{statement?.customerName}</strong>.
          </div>

          <div>
            <label className="block text-xs font-medium text-[#475569] mb-1.5">
              Hạn phản hồi đối soát (không bắt buộc — mặc định theo cấu hình hệ thống)
            </label>
            <DateField
              value={sendDueDateDmy}
              onChange={(val) => {
                setSendDueDateDmy(val);
                sendKeyRef.current = null;
              }}
              placeholder="DD/MM/YYYY"
            />
          </div>

          <div>
            <label htmlFor="send-reconcile-note" className="block text-xs font-medium text-[#475569] mb-1.5">
              Ghi chú gửi khách hàng (không bắt buộc)
            </label>
            <textarea
              id="send-reconcile-note"
              rows={3}
              maxLength={MAX_RECONCILIATION_NOTE_LENGTH}
              value={sendNote}
              onChange={(e) => {
                setSendNote(e.target.value);
                sendKeyRef.current = null;
              }}
              disabled={sendingReconcile}
              placeholder="Nhập lời nhắn hoặc lưu ý đối soát cho khách hàng..."
              className="w-full rounded border border-[#CBD5E1] px-3 py-2 text-sm text-[#0F172A] outline-none focus:border-[#0F766E] focus:ring-1 focus:ring-[#0F766E]"
            />
          </div>
        </form>
      </Modal>

      {/* Modal Ghi nhận ý kiến khách hàng (Đồng ý / Báo sai) */}
      <Modal
        isOpen={manualModalOpen}
        onClose={() => !savingManual && setManualModalOpen(false)}
        title="Ghi nhận ý kiến đối soát của khách hàng"
        subtitle={statement ? `${statement.periodName} · ${statement.contractCode} — ${statement.customerName}` : ''}
        footer={
          <>
            <Button
              type="button"
              variant="secondary"
              disabled={savingManual}
              onClick={() => setManualModalOpen(false)}
            >
              Hủy
            </Button>
            <Button
              type="submit"
              form="manual-reconcile-form"
              variant="primary"
              icon={CheckCircle2}
              disabled={savingManual}
            >
              {savingManual ? 'Đang lưu...' : 'Lưu ý kiến khách hàng'}
            </Button>
          </>
        }
      >
        <form id="manual-reconcile-form" onSubmit={handleSaveManualReconciliation} className="space-y-4 text-sm">
          {manualError && <AlertBanner type="error" title={manualError} />}

          <div>
            <span className="block text-xs font-medium text-[#475569] mb-2">
              Ý kiến phản hồi của khách hàng <span className="text-[#BE123C]">*</span>
            </span>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <label
                className={`flex items-start gap-2.5 rounded-md border p-3 cursor-pointer transition-colors ${
                  manualDecision === 'Agreed'
                    ? 'border-[#0F766E] bg-[#F0FDFA] text-[#115E59]'
                    : 'border-[#CBD5E1] bg-white text-[#334155]'
                }`}
              >
                <input
                  type="radio"
                  name="manualDecision"
                  value="Agreed"
                  checked={manualDecision === 'Agreed'}
                  onChange={() => {
                    setManualDecision('Agreed');
                    manualKeyRef.current = null;
                  }}
                  className="mt-0.5 accent-[#0F766E]"
                />
                <div>
                  <div className="font-semibold text-sm">Khách hàng đồng ý</div>
                  <div className="text-xs opacity-85">Chốt số liệu khớp đúng, sẵn sàng khóa kỳ</div>
                </div>
              </label>

              <label
                className={`flex items-start gap-2.5 rounded-md border p-3 cursor-pointer transition-colors ${
                  manualDecision === 'Disputed'
                    ? 'border-[#BE123C] bg-[#FFF1F2] text-[#9F1239]'
                    : 'border-[#CBD5E1] bg-white text-[#334155]'
                }`}
              >
                <input
                  type="radio"
                  name="manualDecision"
                  value="Disputed"
                  checked={manualDecision === 'Disputed'}
                  onChange={() => {
                    setManualDecision('Disputed');
                    manualKeyRef.current = null;
                  }}
                  className="mt-0.5 accent-[#BE123C]"
                />
                <div>
                  <div className="font-semibold text-sm">Khách hàng báo sai</div>
                  <div className="text-xs opacity-85">Ghi nhận chênh lệch để kiểm tra, điều chỉnh</div>
                </div>
              </label>
            </div>
            {manualFieldErrors.decision && (
              <p className="mt-1 text-xs text-[#BE123C]">{manualFieldErrors.decision}</p>
            )}
          </div>

          <div>
            <label htmlFor="manual-reconcile-note" className="block text-xs font-medium text-[#475569] mb-1.5">
              Nội dung ý kiến / Biên bản đối soát{' '}
              {manualDecision === 'Disputed' && <span className="text-[#BE123C]">*</span>}
            </label>
            <textarea
              id="manual-reconcile-note"
              rows={3}
              maxLength={MAX_RECONCILIATION_NOTE_LENGTH}
              value={manualNote}
              onChange={(e) => {
                setManualNote(e.target.value);
                manualKeyRef.current = null;
              }}
              disabled={savingManual}
              placeholder={
                manualDecision === 'Disputed'
                  ? 'Nêu rõ dòng chứng từ hoặc số lượng khách hàng báo sai...'
                  : 'Ghi chú biên bản, email xác nhận của khách hàng (không bắt buộc)...'
              }
              className="w-full rounded border border-[#CBD5E1] px-3 py-2 text-sm text-[#0F172A] outline-none focus:border-[#0F766E] focus:ring-1 focus:ring-[#0F766E]"
            />
            {manualFieldErrors.note && (
              <p className="mt-1 text-xs text-[#BE123C]">{manualFieldErrors.note}</p>
            )}
          </div>

          <div>
            <label htmlFor="manual-reconcile-files" className="block text-xs font-medium text-[#475569] mb-1.5">
              Tệp biên bản / Email xác nhận đính kèm (tối đa 10 tệp, 10 MB/tệp)
            </label>
            <input
              id="manual-reconcile-files"
              type="file"
              multiple
              accept={ALLOWED_EVIDENCE_EXTENSIONS.join(',')}
              disabled={savingManual}
              onChange={handleManualFilesChange}
              className="block w-full text-xs text-[#475569] file:mr-3 file:rounded file:border file:border-[#CBD5E1] file:bg-[#F8FAFC] file:px-3 file:py-1.5 file:text-xs file:font-semibold file:text-[#0F172A] hover:file:bg-[#F1F5F9]"
            />
            <p className="mt-1 text-[11px] text-[#64748B]">
              Định dạng hỗ trợ: {ALLOWED_EVIDENCE_EXTENSIONS.join(', ')}.
            </p>
            {manualFieldErrors.files && (
              <p className="mt-1 text-xs text-[#BE123C]">{manualFieldErrors.files}</p>
            )}

            {manualFiles.length > 0 && (
              <ul className="mt-2 space-y-1.5">
                {manualFiles.map((file, idx) => (
                  <li
                    key={`${file.name}-${file.size}-${idx}`}
                    className="flex items-center justify-between rounded border border-[#E2E8F0] bg-[#F8FAFC] px-3 py-1.5 text-xs"
                  >
                    <span className="truncate text-[#0F172A]">
                      {file.name} <span className="text-[#64748B]">({formatFileSize(file.size)})</span>
                    </span>
                    <button
                      type="button"
                      disabled={savingManual}
                      onClick={() => handleRemoveManualFile(idx)}
                      className="ml-2 text-[#64748B] hover:text-[#BE123C]"
                      aria-label={`Xóa tệp ${file.name}`}
                    >
                      <Trash2 className="w-3.5 h-3.5" />
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </form>
      </Modal>

      {/* Modal Xác nhận Khóa kỳ sản lượng (Trưởng phòng Khai thác) */}
      <Modal
        isOpen={lockModalOpen}
        onClose={() => !locking && setLockModalOpen(false)}
        title="Xác nhận khóa kỳ sản lượng"
        subtitle={statement ? `${statement.periodName} · ${statement.contractCode}` : ''}
        footer={
          <>
            <Button
              type="button"
              variant="secondary"
              disabled={locking}
              onClick={() => setLockModalOpen(false)}
            >
              Hủy
            </Button>
            <Button
              type="button"
              variant="primary"
              icon={Lock}
              disabled={locking}
              onClick={handleConfirmLockPeriod}
            >
              {locking ? 'Đang khóa kỳ...' : 'Xác nhận khóa kỳ'}
            </Button>
          </>
        }
      >
        {statement && (
          <div className="space-y-4 text-sm">
            {lockError && <AlertBanner type="error" title={lockError} />}

            <dl className="grid grid-cols-1 sm:grid-cols-2 gap-3 rounded-md border border-[#E2E8F0] bg-[#F8FAFC] p-4 text-xs">
              <div>
                <dt className="text-[#64748B]">Khách hàng</dt>
                <dd className="mt-0.5 font-semibold text-[#0F172A]">
                  {statement.customerCode} — {statement.customerName}
                </dd>
              </div>
              <div>
                <dt className="text-[#64748B]">Hợp đồng</dt>
                <dd className="mt-0.5 font-semibold text-[#0F172A]">{statement.contractCode}</dd>
              </div>
              <div>
                <dt className="text-[#64748B]">Kỳ sản lượng</dt>
                <dd className="mt-0.5 font-semibold text-[#0F172A] tabular-nums">
                  {statement.periodName} ({isoToDmy(statement.periodStart)} – {isoToDmy(statement.periodEnd)})
                </dd>
              </div>
              <div>
                <dt className="text-[#64748B]">Số liệu chốt</dt>
                <dd className="mt-0.5 font-semibold text-[#0F172A] tabular-nums">
                  {statement.totalVolumeRows} dòng · Tổng SL: {formatQuantity(statement.totalQuantity)}
                </dd>
              </div>
            </dl>

            <div className="rounded-md border border-[#FDE68A] bg-[#FFFBEB] p-3.5 text-xs text-[#92400E] space-y-1">
              <p className="font-semibold">Lưu ý trước khi khóa kỳ:</p>
              <p>
                Sau khi khóa kỳ, toàn bộ số liệu sản lượng và ý kiến đối soát của kỳ này sẽ không thể thêm mới, import bổ sung hoặc chỉnh sửa. Hệ thống sẽ đồng thời gửi thông báo cho bộ phận Kế toán để lập Bảng thanh toán.
              </p>
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}
