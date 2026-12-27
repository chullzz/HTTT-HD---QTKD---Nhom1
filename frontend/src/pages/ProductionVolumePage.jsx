import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link } from 'react-router';
import { Download, Edit3, FileSpreadsheet, PackageCheck, RefreshCw, Save, Search, Upload, X } from 'lucide-react';
import LockedVolumeAdjustmentModal from '../components/operations/LockedVolumeAdjustmentModal';
import ProductionValidationPanel, { VolumeRowWarningBadges } from '../components/operations/ProductionValidationPanel';
import AlertBanner from '../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import { showToast } from '../services/feedback';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import DateField, { dmyToIso, isoToDmy } from '../components/ui/DateField';
import InputField from '../components/ui/InputField';
import AdjustVolumeModal from '../components/operations/AdjustVolumeModal';
import { apiDownload, apiFetch } from '../services/api';
import useAuthUser from '../hooks/useAuthUser';
import { canAdjustLockedVolume } from '../services/lockedVolumeAdjustment';
import { PERMISSIONS } from '../services/permissions';
import { groupWarningsByVolumeId } from '../services/productionValidation';
import {
  RECONCILIATION_STATUS_LABELS,
  buildPeriodQuery,
  describePeriodProblem,
  formatQuantity,
  parseQuantityInput,
  groupErrorsByRow,
  nextIdempotencyKey,
  toConfirmRows,
  validateImportFile,
  validatePeriodInput,
} from '../services/productionVolume';

const EMPTY_VOLUME = { serviceId: '', occurrenceDate: '', quantity: '', documentNumber: '', documentDate: '' };

const selectClass = 'w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]';

function FieldLabel({ label, required, error, children }) {
  return (
    <label className="flex flex-col gap-1.5 text-sm font-medium text-[#475569]">
      <span>{label} {required && <span className="text-red-500">*</span>}</span>
      {children}
      {error && <span className="text-xs text-[#BE123C]">{error}</span>}
    </label>
  );
}

function RowErrorTable({ groups }) {
  return (
    <div className="border border-[#FECDD3] rounded-lg overflow-hidden">
      <table className="w-full text-left text-sm">
        <thead className="bg-[#FFF1F2] text-[#BE123C]"><tr><th className="px-4 py-2 w-24">Dòng Excel</th><th className="px-4 py-2">Lỗi</th></tr></thead>
        <tbody className="divide-y divide-[#FECDD3]">
          {groups.map((group) => (
            <tr key={group.rowNumber}>
              <td className="px-4 py-2 tabular-nums font-semibold">{group.rowNumber}</td>
              <td className="px-4 py-2">
                <ul className="space-y-0.5">{group.errors.map((e) => <li key={e.field}><span className="font-medium">{e.label}:</span> {e.message}</li>)}</ul>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export default function ProductionVolumePage() {
  const { can, user } = useAuthUser();
  const canImport = can(PERMISSIONS.VolumeImport);
  const canReconcile = can(PERMISSIONS.VolumeReconcile);

  const [contracts, setContracts] = useState([]);
  const [contractPeriods, setContractPeriods] = useState([]);
  const [selectedExistingPeriodId, setSelectedExistingPeriodId] = useState('');
  const [loadError, setLoadError] = useState(null);

  const [period, setPeriod] = useState({ contractId: '', start: '', end: '', name: '' });
  const [periodErrors, setPeriodErrors] = useState({});
  const [context, setContext] = useState(null);
  const [lockedPeriodView, setLockedPeriodView] = useState(null);
  const [periodProblem, setPeriodProblem] = useState(null);
  const [checking, setChecking] = useState(false);
  const [volumes, setVolumes] = useState([]);
  const [volumesState, setVolumesState] = useState('ready'); // loading | ready | error
  const [serviceFilter, setServiceFilter] = useState('');
  const [adjustingVolumeId, setAdjustingVolumeId] = useState(null);

  const [validationState, setValidationState] = useState(null);
  const [validationRefreshToken, setValidationRefreshToken] = useState(0);

  const [tab, setTab] = useState('manual');

  // Nhập tay.
  const [form, setForm] = useState(EMPTY_VOLUME);
  const [files, setFiles] = useState([]);
  const [fileInputKey, setFileInputKey] = useState(0);
  const [formErrors, setFormErrors] = useState({});
  const [saving, setSaving] = useState(false);
  const savingRef = useRef(false);
  const saveKey = useRef(null);

  // Import Excel.
  const [excel, setExcel] = useState(null);
  const [excelInputKey, setExcelInputKey] = useState(0);
  const [excelError, setExcelError] = useState(null);
  const [previewing, setPreviewing] = useState(false);
  const [preview, setPreview] = useState(null);
  const [confirming, setConfirming] = useState(false);
  const [skippedRows, setSkippedRows] = useState([]); // dòng lỗi bị bỏ qua ở lần import vừa xong
  const confirmingRef = useRef(false);
  const confirmKey = useRef(null);
  const [editingVolume, setEditingVolume] = useState(null);

  const periodIso = { start: dmyToIso(period.start), end: dmyToIso(period.end) };

  useEffect(() => {
    apiFetch('/api/v1/production-volumes/lookups')
      .then((data) => setContracts(data.contracts))
      .catch((err) => setLoadError(err.status === 403
        ? 'Bạn không có quyền xem sản lượng.'
        : 'Không tải được danh sách hợp đồng. Vui lòng thử lại.'));
  }, []);

  const loadContractPeriods = useCallback(async (contractId) => {
    if (!contractId) {
      setContractPeriods([]);
      return [];
    }
    try {
      const list = await apiFetch(`/api/v1/production-periods?contractId=${encodeURIComponent(contractId)}`);
      const safe = Array.isArray(list) ? list : [];
      setContractPeriods(safe);
      return safe;
    } catch {
      setContractPeriods([]);
      return [];
    }
  }, []);

  useEffect(() => {
    loadContractPeriods(period.contractId);
  }, [period.contractId, loadContractPeriods]);

  const loadVolumes = useCallback(async (contractId, start, end) => {
    setVolumesState('loading');
    try {
      setVolumes(await apiFetch(`/api/v1/production-volumes?${buildPeriodQuery(contractId, start, end)}`));
      setVolumesState('ready');
    } catch {
      setVolumes([]);
      setVolumesState('error');
    }
  }, []);

  function resetWork() {
    setContext(null);
    setLockedPeriodView(null);
    setPeriodProblem(null);
    setVolumes([]);
    setValidationState(null);
    setServiceFilter('');
    setPreview(null);
    setExcel(null);
    setExcelInputKey((k) => k + 1);
    setSkippedRows([]);
    saveKey.current = null;
    confirmKey.current = null;
  }

  function changePeriod(patch) {
    setPeriod((current) => ({ ...current, ...patch }));
    if ('contractId' in patch || 'start' in patch || 'end' in patch) {
      setSelectedExistingPeriodId('');
    }
    setPeriodErrors({});
    resetWork();
  }

  async function runCheckPeriod(contractId, startIso, endIso) {
    setChecking(true);
    resetWork();
    try {
      const data = await apiFetch(`/api/v1/production-periods/context?${buildPeriodQuery(contractId, startIso, endIso)}`);
      setContext(data);
      await loadVolumes(contractId, startIso, endIso);
    } catch (err) {
      const problem = describePeriodProblem(err) ?? { title: 'Không kiểm tra được kỳ sản lượng', message: err.message };
      setPeriodProblem(problem);
      if (err?.payload?.reason === 'PeriodLocked') {
        const knownPeriods = contractPeriods.length > 0 ? contractPeriods : await loadContractPeriods(contractId);
        const exactLocked = knownPeriods.find((p) => p.periodStart === startIso && p.periodEnd === endIso && p.isLocked);
        if (exactLocked) {
          setLockedPeriodView(exactLocked);
          await loadVolumes(contractId, startIso, endIso);
        }
      }
    } finally {
      setChecking(false);
    }
  }

  async function checkPeriod() {
    const errors = validatePeriodInput({ contractId: period.contractId, periodStart: periodIso.start, periodEnd: periodIso.end });
    if (!periodIso.start && period.start) errors.periodStart = 'Ngày bắt đầu kỳ không hợp lệ (DD/MM/YYYY).';
    if (!periodIso.end && period.end) errors.periodEnd = 'Ngày kết thúc kỳ không hợp lệ (DD/MM/YYYY).';
    setPeriodErrors(errors);
    if (Object.keys(errors).length > 0) return;

    await runCheckPeriod(period.contractId, periodIso.start, periodIso.end);
  }

  async function handleSelectExistingPeriod(existingPeriodId) {
    setSelectedExistingPeriodId(existingPeriodId);
    if (!existingPeriodId) return;
    const found = contractPeriods.find((p) => p.id === existingPeriodId);
    if (!found) return;

    setPeriod((current) => ({
      ...current,
      contractId: found.contractId,
      start: isoToDmy(found.periodStart),
      end: isoToDmy(found.periodEnd),
      name: found.periodName,
    }));
    setPeriodErrors({});
    await runCheckPeriod(found.contractId, found.periodStart, found.periodEnd);
  }

  function showResult(result) {
    const text = [];
    if (result.reconciliationReset) {
      text.push(`Kết quả đối soát trước đó đã bị hủy, kỳ chuyển sang "${RECONCILIATION_STATUS_LABELS[result.reconciliationStatus]}". Hãy gửi lại đối soát cho khách hàng.`);
    }
    return text.join(' ');
  }

  async function saveVolume(event) {
    event.preventDefault();
    if (savingRef.current) return;
    setFormErrors({});
    setSkippedRows([]);

    const local = {};
    if (!form.serviceId) local.serviceId = 'Vui lòng chọn dịch vụ.';
    if (!form.occurrenceDate) local.occurrenceDate = 'Vui lòng nhập ngày phát sinh.';
    else if (!dmyToIso(form.occurrenceDate)) local.occurrenceDate = 'Ngày phát sinh không hợp lệ (DD/MM/YYYY).';
    const quantity = parseQuantityInput(form.quantity);
    if (!form.quantity.trim()) local.quantity = 'Vui lòng nhập số lượng.';
    else if (quantity.error) local.quantity = quantity.error;
    if (!form.documentNumber.trim()) local.documentNumber = 'Vui lòng nhập số chứng từ.';
    if (form.documentDate && !dmyToIso(form.documentDate)) local.documentDate = 'Ngày chứng từ không hợp lệ (DD/MM/YYYY).';
    if (Object.keys(local).length > 0) {
      setFormErrors(local);
      return;
    }

    const body = new FormData();
    body.append('ContractId', period.contractId);
    body.append('PeriodName', period.name);
    body.append('PeriodStart', periodIso.start);
    body.append('PeriodEnd', periodIso.end);
    body.append('ServiceId', form.serviceId);
    body.append('OccurrenceDate', dmyToIso(form.occurrenceDate));
    body.append('Quantity', quantity.value);
    body.append('DocumentNumber', form.documentNumber.trim());
    if (form.documentDate) body.append('DocumentDate', dmyToIso(form.documentDate));
    files.forEach((file) => body.append('Files', file));

    const signature = JSON.stringify([
      period, form, files.map((file) => [file.name, file.size, file.lastModified]),
    ]);
    saveKey.current = nextIdempotencyKey(saveKey.current, signature);

    savingRef.current = true;
    setSaving(true);
    try {
      const result = await apiFetch('/api/v1/production-volumes', {
        method: 'POST', body, headers: { 'Idempotency-Key': saveKey.current.key },
      });
      showToast({ type: result.reconciliationReset ? 'warning' : 'success', title: 'Đã ghi nhận sản lượng', message: showResult(result) });
      setForm(EMPTY_VOLUME);
      setFiles([]);
      setFileInputKey((k) => k + 1);
      saveKey.current = null;
      await loadVolumes(period.contractId, periodIso.start, periodIso.end);
      await loadContractPeriods(period.contractId);
      setContext((c) => c && {
        ...c,
        periodId: result.volume?.periodId ?? c.periodId,
        reconciliationStatus: result.reconciliationReset ? result.reconciliationStatus : c.reconciliationStatus,
      });
      setValidationRefreshToken((t) => t + 1);
    } catch (err) {
      const problem = describePeriodProblem(err);
      if (problem) {
        setContext(null);
        setPeriodProblem(problem);
      } else if (err.status === 400 && Object.keys(err.errors ?? {}).length > 0) {
        setFormErrors(err.errors);
        showToast({ type: 'error', title: 'Chưa lưu được sản lượng', message: 'Vui lòng kiểm tra lại các trường được đánh dấu.' });
      } else {
        showToast({ type: 'error', title: 'Chưa lưu được sản lượng', message: err.message });
      }
    } finally {
      savingRef.current = false;
      setSaving(false);
    }
  }

  async function checkExcel() {
    const problem = validateImportFile(excel);
    setExcelError(problem);
    if (problem) return;

    const body = new FormData();
    body.append('ContractId', period.contractId);
    body.append('PeriodStart', periodIso.start);
    body.append('PeriodEnd', periodIso.end);
    body.append('File', excel);

    setPreviewing(true);
    setPreview(null);
    setSkippedRows([]);
    confirmKey.current = null;
    try {
      setPreview(await apiFetch('/api/v1/production-volumes/import/preview', { method: 'POST', body }));
    } catch (err) {
      const periodIssue = describePeriodProblem(err);
      if (periodIssue) {
        setContext(null);
        setPeriodProblem(periodIssue);
      } else if (err.status === 422 && err.payload?.errorRows) {
        // Không có dòng hợp lệ nào: vẫn hiện toàn bộ dòng lỗi để người dùng sửa tệp.
        setPreview(err.payload);
      } else if (err.errors?.file) {
        setExcelError(err.errors.file);
      } else {
        showToast({ type: 'error', title: 'Chưa kiểm tra được tệp', message: err.message });
      }
    } finally {
      setPreviewing(false);
    }
  }

  function cancelPreview() {
    setPreview(null);
    setExcel(null);
    setExcelInputKey((k) => k + 1);
    confirmKey.current = null;
  }

  async function confirmImport() {
    if (confirmingRef.current || !preview?.validRows?.length) return;
    confirmingRef.current = true;
    setConfirming(true);
    setExcelError(null);

    const rows = toConfirmRows(preview.validRows);
    const payload = {
      contractId: period.contractId,
      periodName: period.name,
      periodStart: periodIso.start,
      periodEnd: periodIso.end,
      fileName: excel?.name ?? null,
      skippedRowCount: errorGroups.length,
      rows,
    };
    confirmKey.current = nextIdempotencyKey(confirmKey.current, JSON.stringify(payload));
    try {
      const result = await apiFetch('/api/v1/production-volumes/import', {
        method: 'POST', body: JSON.stringify(payload), headers: { 'Idempotency-Key': confirmKey.current.key },
      });
      const skipped = result.skippedErrorCount > 0 ? `, bỏ qua ${result.skippedErrorCount} dòng lỗi` : '';
      showToast({
        type: result.reconciliationReset ? 'warning' : 'success',
        title: `Đã lưu ${result.savedCount} dòng hợp lệ${skipped}`,
        message: showResult(result),
      });
      setSkippedRows(groupErrorsByRow([...(preview.errorRows ?? []), ...(result.errorRows ?? [])]));
      cancelPreview();
      await loadVolumes(period.contractId, periodIso.start, periodIso.end);
      await loadContractPeriods(period.contractId);
      setContext((c) => c && {
        ...c,
        periodId: result.periodId ?? c.periodId,
        reconciliationStatus: result.reconciliationReset ? result.reconciliationStatus : c.reconciliationStatus,
      });
      setValidationRefreshToken((t) => t + 1);
    } catch (err) {
      const problem = describePeriodProblem(err);
      if (problem) {
        setContext(null);
        setPeriodProblem(problem);
        cancelPreview();
      } else {
        showToast({ type: 'error', title: 'Chưa lưu được sản lượng', message: err.message });
      }
    } finally {
      confirmingRef.current = false;
      setConfirming(false);
    }
  }

  const services = context?.services ?? [];
  const visibleVolumes = serviceFilter ? volumes.filter((v) => v.serviceId === serviceFilter) : volumes;
  const inList = services.filter((s) => s.inPriceList);
  const others = services.filter((s) => !s.inPriceList);
  const errorGroups = groupErrorsByRow(preview?.errorRows);
  const selectedService = services.find((s) => s.id === form.serviceId);
  const activePeriodId = context?.periodId ?? lockedPeriodView?.id ?? null;
  const activePeriodName = context?.periodName ?? lockedPeriodView?.periodName ?? '';
  const activeIsLocked = Boolean(context?.isLocked ?? lockedPeriodView?.isLocked);
  // Kỳ chưa khóa sửa qua AdjustVolumeModal (UC-34), kỳ đã khóa qua LockedVolumeAdjustmentModal (UC-46).
  const canAdjustOpen = Boolean(canImport && context && !context.isLocked);
  const canAdjustLocked = canAdjustLockedVolume(user, activeIsLocked);
  const volumeColumns = canAdjustOpen || canAdjustLocked ? 8 : 7;
  const closeAdjustment = useCallback(() => setAdjustingVolumeId(null), []);

  async function handleLockedVolumeAdjusted(saved, adjusted) {
    setAdjustingVolumeId(null);
    showToast({
      type: 'success',
      title: 'Đã điều chỉnh sản lượng của kỳ đã khóa',
      message: `Số lượng đổi từ ${formatQuantity(saved.previousQuantity)} thành ${formatQuantity(saved.quantity)} ${adjusted.unit}. Kỳ chuyển sang Chờ đối soát lại.`,
    });
    await loadVolumes(period.contractId, periodIso.start, periodIso.end);
    setValidationRefreshToken((token) => token + 1);
  }

  const warningsByVolume = useMemo(
    () => groupWarningsByVolumeId(validationState?.warnings ?? []),
    [validationState]
  );

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Ghi nhận sản lượng</h1>
        <p className="text-sm text-[#475569] mt-1">
          Ghi nhận sản lượng thực tế theo hợp đồng và kỳ sản lượng, bằng biểu mẫu hoặc tệp Excel.
        </p>
      </div>

      {loadError && <AlertBanner type="error" title="Chưa thể tải dữ liệu" message={loadError} />}

      <Card title="1. Chọn hợp đồng và kỳ sản lượng" subtitle="Chỉ hợp đồng đang Hiệu lực trong kỳ mới ghi nhận được sản lượng.">
        <div className="grid grid-cols-1 md:grid-cols-4 gap-4 items-start">
          <div className="md:col-span-2">
            <FieldLabel label="Hợp đồng" required error={periodErrors.contractId}>
              <select value={period.contractId} onChange={(e) => changePeriod({ contractId: e.target.value })} className={selectClass}>
                <option value="">Chọn hợp đồng đang hiệu lực</option>
                {contracts.map((c) => (
                  <option key={c.id} value={c.id}>{c.code} — {c.customerName} ({isoToDmy(c.effectiveDate)} - {isoToDmy(c.expiryDate)})</option>
                ))}
              </select>
            </FieldLabel>
          </div>
          <DateField label="Từ ngày" required value={period.start} onChange={(value) => changePeriod({ start: value })} error={periodErrors.periodStart} />
          <DateField label="Đến ngày" required value={period.end} onChange={(value) => changePeriod({ end: value })} error={periodErrors.periodEnd} />
          {period.contractId && contractPeriods.length > 0 && (
            <div className="md:col-span-4">
              <FieldLabel label="Chọn nhanh kỳ sản lượng đã có của hợp đồng">
                <select
                  value={selectedExistingPeriodId}
                  onChange={(e) => handleSelectExistingPeriod(e.target.value)}
                  className={selectClass}
                >
                  <option value="">— Hoặc tự nhập khoảng ngày cho kỳ mới —</option>
                  {contractPeriods.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.periodName} ({isoToDmy(p.periodStart)} - {isoToDmy(p.periodEnd)}) · {p.volumeCount} dòng · {p.isLocked ? 'Đã khóa kỳ' : 'Đang mở'}
                    </option>
                  ))}
                </select>
              </FieldLabel>
            </div>
          )}
          <InputField label="Tên kỳ" className="md:col-span-2" value={period.name} maxLength={100} placeholder={context?.periodName}
            onChange={(e) => setPeriod((current) => ({ ...current, name: e.target.value }))} helperText="Không bắt buộc. Để trống thì hệ thống tự đặt theo ngày." />
          <div className="md:col-span-2 md:pt-7">
            <Button icon={Search} onClick={checkPeriod} disabled={checking}>{checking ? 'Đang kiểm tra...' : 'Kiểm tra kỳ'}</Button>
          </div>
        </div>
        {periodProblem && <AlertBanner className="mt-4" type="error" title={periodProblem.title} message={periodProblem.message} />}
        {context && (
          <p className="mt-4 text-sm text-[#475569]">
            Hợp đồng <span className="font-semibold text-[#0F172A]">{context.contractCode}</span> hiệu lực {isoToDmy(context.contractEffectiveDate)} - {isoToDmy(context.contractExpiryDate)}.
            {' '}Trạng thái đối soát của kỳ: <span className="font-semibold text-[#0F172A]">{RECONCILIATION_STATUS_LABELS[context.reconciliationStatus] ?? context.reconciliationStatus}</span>.
            {' '}
            <Link
              to={context.periodId
                ? `/doi-soat-san-luong?periodId=${encodeURIComponent(context.periodId)}`
                : `/doi-soat-san-luong?contractId=${encodeURIComponent(context.contractId)}`}
              className="font-semibold text-[#0F766E] hover:underline"
            >
              Mở Đối soát và khóa kỳ →
            </Link>
          </p>
        )}
      </Card>

      {skippedRows.length > 0 && (
        <div className="space-y-2">
          <p className="text-sm font-semibold text-[#0F172A]">Các dòng lỗi đã bỏ qua</p>
          <RowErrorTable groups={skippedRows} />
        </div>
      )}

      {context && canImport && (
        <Card title="2. Nhập sản lượng"
          headerAction={(
            <div className="flex gap-2" role="tablist">
              <Button size="sm" variant={tab === 'manual' ? 'primary' : 'secondary'} role="tab" aria-selected={tab === 'manual'} onClick={() => setTab('manual')}>Nhập tay</Button>
              <Button size="sm" variant={tab === 'import' ? 'primary' : 'secondary'} role="tab" aria-selected={tab === 'import'} icon={FileSpreadsheet} onClick={() => setTab('import')}>Import Excel</Button>
            </div>
          )}>
          {tab === 'manual' && (
            <form onSubmit={saveVolume} className="space-y-4" noValidate>
              <div className="grid grid-cols-1 md:grid-cols-3 gap-4 items-start">
                <div className="md:col-span-2">
                  <FieldLabel label="Dịch vụ" required error={formErrors.serviceId}>
                    <select value={form.serviceId} onChange={(e) => setForm({ ...form, serviceId: e.target.value })} className={selectClass}>
                      <option value="">Chọn dịch vụ</option>
                      {inList.length > 0 && (
                        <optgroup label="Thuộc bảng giá đang hiệu lực của hợp đồng">
                          {inList.map((s) => <option key={s.id} value={s.id}>{s.code} — {s.name}</option>)}
                        </optgroup>
                      )}
                      <optgroup label={inList.length > 0 ? 'Dịch vụ khác' : 'Dịch vụ'}>
                        {others.map((s) => <option key={s.id} value={s.id}>{s.code} — {s.name}</option>)}
                      </optgroup>
                    </select>
                  </FieldLabel>
                </div>
                <InputField label="Đơn vị tính" value={selectedService?.unit ?? ''} readOnly disabled helperText="Lấy theo danh mục dịch vụ." />
                <DateField label="Ngày phát sinh" required value={form.occurrenceDate} min={periodIso.start} max={periodIso.end}
                  onChange={(value) => setForm({ ...form, occurrenceDate: value })} error={formErrors.occurrenceDate} />
                <InputField label="Số lượng" required tabular value={form.quantity} placeholder="Ví dụ 12,5"
                  onChange={(e) => setForm({ ...form, quantity: e.target.value })} error={formErrors.quantity} />
                <div />
                <InputField label="Số chứng từ" required maxLength={100} value={form.documentNumber}
                  onChange={(e) => setForm({ ...form, documentNumber: e.target.value })} error={formErrors.documentNumber} />
                <DateField label="Ngày chứng từ" value={form.documentDate}
                  onChange={(value) => setForm({ ...form, documentDate: value })} error={formErrors.documentDate} />
                <FieldLabel label="Tệp chứng từ" error={formErrors.files}>
                  <input key={fileInputKey} type="file" multiple accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
                    onChange={(e) => setFiles([...e.target.files])} className="text-sm" />
                </FieldLabel>
              </div>
              <div className="flex gap-3">
                <Button type="submit" icon={Save} disabled={saving}>{saving ? 'Đang lưu...' : 'Lưu'}</Button>
                <Button variant="secondary" icon={X} disabled={saving}
                  onClick={() => { setForm(EMPTY_VOLUME); setFiles([]); setFileInputKey((k) => k + 1); setFormErrors({}); saveKey.current = null; }}>Hủy</Button>
              </div>
            </form>
          )}

          {tab === 'import' && (
            <div className="space-y-4">
              <div className="flex flex-wrap items-end gap-3">
                <FieldLabel label="Tệp Excel (.xlsx)" error={excelError}>
                  <input key={excelInputKey} type="file" accept=".xlsx"
                    onChange={(e) => { setExcel(e.target.files[0] ?? null); setExcelError(null); setPreview(null); confirmKey.current = null; }} className="text-sm" />
                </FieldLabel>
                <Button icon={Upload} onClick={checkExcel} disabled={previewing || confirming}>{previewing ? 'Đang kiểm tra...' : 'Kiểm tra tệp'}</Button>
                <Button variant="secondary" icon={Download}
                  onClick={() => apiDownload('/api/v1/production-volumes/import/template', 'mau-nhap-san-luong.xlsx').catch((err) => showToast({ type: 'error', title: 'Không tải được tệp mẫu', message: err.message }))}>Tải tệp mẫu</Button>
              </div>

              {preview && (
                <div className="space-y-4">
                  <AlertBanner type={preview.validCount > 0 ? (errorGroups.length > 0 ? 'warning' : 'success') : 'error'}
                    title={`Tệp có ${preview.totalRows} dòng: ${preview.validCount} hợp lệ, ${errorGroups.length} dòng lỗi`}
                    message={preview.validCount > 0
                      ? 'Chỉ các dòng hợp lệ được lưu. Dòng lỗi bị bỏ qua; sửa tệp và import lại nếu cần.'
                      : 'Không có dòng nào hợp lệ để lưu. Hãy sửa tệp rồi kiểm tra lại.'} />

                  {errorGroups.length > 0 && <RowErrorTable groups={errorGroups} />}

                  {preview.validRows.length > 0 && (
                    <div className="border border-[#E2E8F0] rounded-lg overflow-x-auto">
                      <table className="w-full text-left text-sm">
                        <thead className="bg-[#F8FAFC] text-[#475569]">
                          <tr>{['Dòng', 'Dịch vụ', 'Ngày phát sinh', 'Số lượng', 'Số chứng từ', 'Ngày chứng từ'].map((h) => <th key={h} className={`px-4 py-2 whitespace-nowrap ${h === 'Số lượng' ? 'text-right' : ''}`}>{h}</th>)}</tr>
                        </thead>
                        <tbody className="divide-y divide-[#E2E8F0]">
                          {preview.validRows.map((row) => (
                            <tr key={row.rowNumber}>
                              <td className="px-4 py-2 tabular-nums">{row.rowNumber}</td>
                              <td className="px-4 py-2">{row.serviceCode} — {row.serviceName}</td>
                              <td className="px-4 py-2 tabular-nums">{isoToDmy(row.occurrenceDate)}</td>
                              <td className="px-4 py-2 tabular-nums text-right">{formatQuantity(row.quantity)} {row.unit}</td>
                              <td className="px-4 py-2">{row.documentNumber}</td>
                              <td className="px-4 py-2 tabular-nums">{isoToDmy(row.documentDate)}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}

                  <div className="flex gap-3">
                    {preview.validCount > 0 && (
                      <Button icon={Save} onClick={confirmImport} disabled={confirming}>
                        {confirming ? 'Đang lưu...' : `Xác nhận lưu ${preview.validCount} dòng hợp lệ`}
                      </Button>
                    )}
                    <Button variant="secondary" icon={X} onClick={cancelPreview} disabled={confirming}>Hủy</Button>
                  </div>
                </div>
              )}
            </div>
          )}
        </Card>
      )}

      {context && !canImport && (
        <AlertBanner type="info" title="Chỉ xem" message="Bạn có quyền xem sản lượng nhưng không có quyền nhập." />
      )}

      {(context || lockedPeriodView) && (
        <ProductionValidationPanel
          periodId={activePeriodId}
          periodName={activePeriodName}
          isLocked={activeIsLocked}
          volumeCount={volumes.length}
          canImport={canImport}
          canReconcile={canReconcile}
          refreshToken={validationRefreshToken}
          onValidationChange={setValidationState}
        />
      )}

      {(context || lockedPeriodView) && (
        <Card title="Sản lượng đã ghi nhận trong kỳ" subtitle={activePeriodName}
          headerAction={
            <div className="flex flex-wrap items-center gap-2">
              <select
                aria-label="Lọc theo dịch vụ"
                value={serviceFilter}
                onChange={(e) => setServiceFilter(e.target.value)}
                className="h-8 px-2.5 rounded border border-[#CBD5E1] bg-white text-xs text-[#0F172A] outline-none focus:border-[#0284C7]"
              >
                <option value="">Tất cả dịch vụ</option>
                {(context?.services ?? []).map((svc) => (
                  <option key={svc.id} value={svc.id}>
                    {svc.code} — {svc.name}
                  </option>
                ))}
              </select>
              <Button size="sm" variant="secondary" icon={RefreshCw} onClick={() => loadVolumes(period.contractId, periodIso.start, periodIso.end)}>Làm mới</Button>
            </div>
          }
          bodyClassName="p-0">
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]">
                <tr>
                  {['Dịch vụ', 'Ngày phát sinh', 'Số lượng', 'Số chứng từ', 'Ngày chứng từ', 'Kiểm tra dữ liệu', 'Tệp'].map((h) => (
                    <th key={h} className={`px-4 py-3 font-semibold whitespace-nowrap ${h === 'Số lượng' ? 'text-right' : ''}`}>{h}</th>
                  ))}
                  {(canAdjustOpen || canAdjustLocked) && <th className="px-4 py-3 font-semibold whitespace-nowrap text-right">Thao tác</th>}
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E2E8F0]">
                {volumesState === 'loading' ? (
                  <LoadingState colSpan={volumeColumns} message="Đang tải sản lượng…" />
                ) : volumesState === 'error' ? (
                  <ErrorState colSpan={volumeColumns} title="Không tải được sản lượng của kỳ này"
                    onRetry={() => loadVolumes(period.contractId, periodIso.start, periodIso.end)} />
                ) : visibleVolumes.length === 0 ? (
                  <EmptyState colSpan={volumeColumns} icon={PackageCheck}
                    title={volumes.length === 0 ? 'Chưa có sản lượng nào trong kỳ này.' : 'Không có bản ghi nào khớp dịch vụ đã chọn.'} />
                ) : visibleVolumes.map((v) => (
                  <tr key={v.id} className="hover:bg-[#F8FAFC]">
                    <td className="px-4 py-3">
                      <div>{v.serviceCode} — {v.serviceName}</div>
                      {v.adjustmentReason && (
                        <p className="text-xs text-[#64748B] mt-0.5">Đã điều chỉnh: {v.adjustmentReason}</p>
                      )}
                    </td>
                    <td className="px-4 py-3 tabular-nums">{isoToDmy(v.occurrenceDate)}</td>
                    <td className="px-4 py-3 tabular-nums text-right">
                      <div className="font-medium text-[#0F172A]">{formatQuantity(v.quantity)} {v.unit}</div>
                      {v.previousQuantity != null && (
                        <div className="text-xs text-[#64748B] line-through">
                          {formatQuantity(v.previousQuantity)} {v.unit}
                        </div>
                      )}
                    </td>
                    <td className="px-4 py-3">{v.documentNumber}</td>
                    <td className="px-4 py-3 tabular-nums">{isoToDmy(v.documentDate)}</td>
                    <td className="px-4 py-3">
                      <VolumeRowWarningBadges
                        warnings={warningsByVolume.get(v.id)}
                        hasValidated={Boolean(validationState?.hasValidated)}
                      />
                    </td>
                    <td className="px-4 py-3 text-[#475569]">{v.attachments.length > 0 ? v.attachments.map((a) => a.fileName).join(', ') : '—'}</td>
                    {(canAdjustOpen || canAdjustLocked) && (
                      <td className="px-4 py-3 text-right whitespace-nowrap">
                        <Button
                          size="sm"
                          variant="secondary"
                          icon={Edit3}
                          onClick={() => (canAdjustLocked ? setAdjustingVolumeId(v.id) : setEditingVolume(v))}
                        >
                          Điều chỉnh
                        </Button>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}

      <AdjustVolumeModal
        isOpen={!!editingVolume}
        onClose={() => setEditingVolume(null)}
        volume={editingVolume}
        onAdjusted={async (result) => {
          setEditingVolume(null);
          setVolumes((prev) => prev.map((item) => (item.id === result.volume.id ? result.volume : item)));
          setContext((prev) => (prev ? { ...prev, reconciliationStatus: result.reconciliationStatus } : prev));
          showToast({
            type: result.reconciliationReset ? 'warning' : 'success',
            title: result.reconciliationReset ? 'Đã điều chỉnh và hủy bản kê đối soát cũ' : 'Điều chỉnh sản lượng thành công',
            message: result.message,
          });
          if (context?.periodId) {
            try {
              await apiFetch(`/api/v1/production-periods/${context.periodId}/validate`, { method: 'POST' });
            } catch {
              // Không chặn luồng chính nếu kiểm tra dữ liệu gặp lỗi tạm thời
            }
            setValidationRefreshToken((t) => t + 1);
          }
        }}
        onConflict={async (freshDetail, conflictReason) => {
          await loadVolumes(period.contractId, periodIso.start, periodIso.end);
          try {
            const refreshedContext = await apiFetch(`/api/v1/production-periods/context?${buildPeriodQuery(period.contractId, periodIso.start, periodIso.end)}`);
            setContext(refreshedContext);
          } catch {
            // Keep existing context if context reload fails
          }
          if (conflictReason === 'PeriodLocked') {
            setEditingVolume(null);
            showToast({
              type: 'warning',
              title: 'Kỳ sản lượng đã khóa',
              message: 'Kỳ sản lượng vừa bị khóa. Trạng thái kỳ và danh sách đã được làm mới.',
            });
          }
        }}
      />
      <LockedVolumeAdjustmentModal volumeId={adjustingVolumeId} onClose={closeAdjustment} onSaved={handleLockedVolumeAdjusted} />
    </div>
  );
}
