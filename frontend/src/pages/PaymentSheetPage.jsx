import React, { useEffect, useMemo, useState } from 'react';
import { Link, useLocation, useNavigate, useParams } from 'react-router';
import {
  AlertCircle,
  ArrowLeft,
  Calculator,
  CheckCircle2,
  ExternalLink,
  FileCheck2,
  FilePenLine,
  FileSpreadsheet,
  Plus,
  Receipt,
  Save,
  Search,
  Send,
} from 'lucide-react';
import SendForSigningModal from '../components/contracts/SendForSigningModal';
import PaymentSheetAdjustmentModal from '../components/payment-sheets/PaymentSheetAdjustmentModal';
import PaymentSheetPublishingSection from '../components/payment-sheets/PaymentSheetPublishingSection';
import PublishPaymentSheetModal from '../components/payment-sheets/PublishPaymentSheetModal';
import AlertBanner from '../components/ui/AlertBanner';
import Button from '../components/ui/Button';
import Modal from '../components/ui/Modal';
import { getCurrentUser } from '../services/api';
import { hasPermission, PERMISSIONS } from '../services/permissions';
import { ADJUSTMENT_KIND_LABELS, getPaymentSheetActions } from '../services/paymentSheetActions';
import {
  createPaymentSheet,
  getPaymentSheet,
  getPaymentSheetLookups,
  listPaymentSheets,
  previewPaymentSheet,
  submitPaymentSheet,
} from '../services/paymentSheetApi';

const STATUS_META = {
  Draft: { label: 'Nháp', className: 'bg-slate-100 text-slate-700 border-slate-200' },
  WaitingCustomer: { label: 'Chờ khách hàng', className: 'bg-amber-50 text-amber-800 border-amber-200' },
  CustomerAgreed: { label: 'Khách hàng đồng ý', className: 'bg-sky-50 text-sky-800 border-sky-200' },
  CustomerDisputed: { label: 'Khách hàng báo sai', className: 'bg-rose-50 text-rose-800 border-rose-200' },
  Reconciled: { label: 'Đã đối soát', className: 'bg-sky-50 text-sky-800 border-sky-200' },
  PendingApproval: { label: 'Chờ duyệt', className: 'bg-amber-50 text-amber-800 border-amber-200' },
  RevisionRequested: { label: 'Yêu cầu sửa', className: 'bg-amber-50 text-amber-800 border-amber-200' },
  Rejected: { label: 'Từ chối', className: 'bg-rose-50 text-rose-800 border-rose-200' },
  Approved: { label: 'Đã duyệt', className: 'bg-emerald-50 text-emerald-800 border-emerald-200' },
  Signing: { label: 'Đang ký', className: 'bg-sky-50 text-sky-800 border-sky-200' },
  SigningComplete: { label: 'Ký hoàn tất', className: 'bg-teal-50 text-teal-800 border-teal-200' },
  Published: { label: 'Đã phát hành', className: 'bg-emerald-100 text-emerald-900 border-emerald-300' },
  Expired: { label: 'Hết hiệu lực', className: 'bg-slate-200 text-slate-700 border-slate-300' },
};

const CONTRACT_STATUS_LABELS = {
  Draft: 'Nháp',
  PendingApproval: 'Chờ duyệt',
  RevisionRequested: 'Yêu cầu sửa',
  Rejected: 'Từ chối',
  Approved: 'Đã duyệt',
  Active: 'Hiệu lực',
  Expired: 'Hết hạn',
  Cancelled: 'Đã hủy',
};

const RECONCILIATION_LABELS = {
  PendingReconciliation: 'Chưa đối soát',
  PendingCustomerReconciliation: 'Chờ khách hàng đối soát',
  Agreed: 'Đã đồng ý',
  Disputed: 'Khách hàng báo sai',
  PendingReReconciliation: 'Chờ đối soát lại',
};

function formatCurrency(value) {
  const num = Number(value ?? 0);
  return `${new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(num)} ₫`;
}

function formatNumber(value) {
  const num = Number(value ?? 0);
  return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 4 }).format(num);
}

function formatPercent(rate) {
  const num = Number(rate ?? 0) * 100;
  return `${new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(num)}%`;
}

function formatDate(value) {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  return date.toLocaleDateString('vi-VN', { timeZone: 'UTC' });
}

function generateIdempotencyKey() {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = Math.floor(Math.random() * 16);
    const v = c === 'x' ? r : (r & 0x3) | 0x8;
    return v.toString(16);
  });
}

function StatusBadge({ status }) {
  const meta = STATUS_META[status] ?? {
    label: status || 'Không rõ',
    className: 'bg-slate-100 text-slate-700 border-slate-200',
  };
  return (
    <span className={`inline-flex items-center rounded-full border px-2.5 py-0.5 text-xs font-medium ${meta.className}`}>
      {meta.label}
    </span>
  );
}

function LinesTable({ lines, subtotal, totalTax, grandTotal }) {
  return (
    <div className="overflow-hidden rounded-xl border border-slate-200 bg-white">
      <div className="overflow-x-auto">
        <table className="min-w-full divide-y divide-slate-200 text-sm">
          <thead className="bg-slate-50 text-left text-xs font-semibold uppercase tracking-wide text-slate-600">
            <tr>
              <th className="px-4 py-3">Dịch vụ</th>
              <th className="px-4 py-3">Bảng giá áp dụng</th>
              <th className="px-4 py-3">ĐVT</th>
              <th className="px-4 py-3 text-right">Số lượng</th>
              <th className="px-4 py-3 text-right">Đơn giá</th>
              <th className="px-4 py-3 text-right">Thành tiền</th>
              <th className="px-4 py-3 text-right">Thuế suất</th>
              <th className="px-4 py-3 text-right">Tiền thuế</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {lines.map((line, index) => (
              <tr key={line.id && line.id !== '00000000-0000-0000-0000-000000000000' ? line.id : `${line.serviceId}-${line.priceListId}-${index}`}>
                <td className="px-4 py-3">
                  <div className="font-medium text-slate-900">{line.serviceName}</div>
                  <div className="text-xs text-slate-500">{line.serviceCode}</div>
                </td>
                <td className="px-4 py-3 text-slate-700">
                  <span className="font-mono text-xs font-medium text-teal-800">{line.priceListCode}</span>
                  <span className="ml-1.5 rounded bg-slate-100 px-1.5 py-0.5 text-xs text-slate-600">
                    v{line.priceListVersionNumber}
                  </span>
                </td>
                <td className="px-4 py-3 text-slate-700">{line.unit}</td>
                <td className="px-4 py-3 text-right font-mono text-slate-900">
                  {formatNumber(line.quantity)}
                  {line.previousQuantity != null && (
                    <div className="text-xs text-slate-500">Bảng gốc: {formatNumber(line.previousQuantity)}</div>
                  )}
                </td>
                <td className="px-4 py-3 text-right font-mono text-slate-900">{formatCurrency(line.unitPrice)}</td>
                <td className="px-4 py-3 text-right font-mono font-medium text-slate-900">{formatCurrency(line.lineTotal)}</td>
                <td className="px-4 py-3 text-right font-mono text-slate-700">{formatPercent(line.taxRate)}</td>
                <td className="px-4 py-3 text-right font-mono text-slate-900">{formatCurrency(line.taxAmount)}</td>
              </tr>
            ))}
            {lines.length === 0 && (
              <tr>
                <td colSpan={8} className="px-4 py-6 text-center text-slate-500">
                  Không có dòng dịch vụ
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
      <div className="border-t border-slate-200 bg-slate-50 px-6 py-4">
        <div className="ml-auto flex max-w-sm flex-col gap-1.5 text-sm">
          <div className="flex items-center justify-between text-slate-600">
            <span>Tổng thành tiền trước thuế</span>
            <span className="font-mono font-medium text-slate-900">{formatCurrency(subtotal)}</span>
          </div>
          <div className="flex items-center justify-between text-slate-600">
            <span>Tổng tiền thuế</span>
            <span className="font-mono font-medium text-slate-900">{formatCurrency(totalTax)}</span>
          </div>
          <div className="mt-1 flex items-center justify-between border-t border-slate-200 pt-2 text-base font-semibold text-teal-900">
            <span>Tổng cộng thanh toán</span>
            <span className="font-mono">{formatCurrency(grandTotal)}</span>
          </div>
        </div>
      </div>
    </div>
  );
}

export default function PaymentSheetPage() {
  const { paymentSheetId } = useParams();
  const location = useLocation();
  const navigate = useNavigate();

  const isCreateMode = location.pathname.endsWith('/lap-moi');
  const isDetailMode = Boolean(paymentSheetId) && !isCreateMode;

  const currentUser = getCurrentUser();
  const canCreate = hasPermission(currentUser, PERMISSIONS.SettlementCreate);

  // State danh sách
  const [items, setItems] = useState([]);
  const [listLoading, setListLoading] = useState(false);
  const [listError, setListError] = useState('');
  const [searchQuery, setSearchQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState('ALL');

  // State chi tiết
  const [detail, setDetail] = useState(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState('');
  const [flashMessage, setFlashMessage] = useState(location.state?.flashMessage ?? '');

  const [submitOpen, setSubmitOpen] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState('');
  const [signOpen, setSignOpen] = useState(false);
  const [adjustOpen, setAdjustOpen] = useState(false);
  const [publishOpen, setPublishOpen] = useState(false);

  // State lập mới
  const [lookups, setLookups] = useState({ customers: [], contracts: [], periods: [] });
  const [lookupsLoading, setLookupsLoading] = useState(false);
  const [customerId, setCustomerId] = useState('');
  const [contractId, setContractId] = useState('');
  const [periodId, setPeriodId] = useState('');
  const [preview, setPreview] = useState(null);
  const [calculating, setCalculating] = useState(false);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState('');
  const [missingPrices, setMissingPrices] = useState([]);
  const [conflictSheet, setConflictSheet] = useState(null);
  const [idempotencyKey, setIdempotencyKey] = useState(() => generateIdempotencyKey());

  useEffect(() => {
    setFlashMessage(location.state?.flashMessage ?? '');
  }, [location.state, paymentSheetId, isCreateMode]);

  useEffect(() => {
    if (isCreateMode || isDetailMode) return;
    let active = true;
    setListLoading(true);
    setListError('');
    listPaymentSheets()
      .then((data) => {
        if (active) setItems(Array.isArray(data) ? data : []);
      })
      .catch((err) => {
        if (active) setListError(err.message || 'Không tải được danh sách bảng thanh toán.');
      })
      .finally(() => {
        if (active) setListLoading(false);
      });
    return () => {
      active = false;
    };
  }, [isCreateMode, isDetailMode]);

  useEffect(() => {
    if (!isDetailMode) return;
    let active = true;
    setDetailLoading(true);
    setDetailError('');
    getPaymentSheet(paymentSheetId)
      .then((data) => {
        if (active) setDetail(data);
      })
      .catch((err) => {
        if (active) setDetailError(err.message || 'Không tải được chi tiết bảng thanh toán.');
      })
      .finally(() => {
        if (active) setDetailLoading(false);
      });
    return () => {
      active = false;
    };
  }, [isDetailMode, paymentSheetId]);

  const { canSubmit, canSendForSigning, canPublish, canCreateAdjustment } = getPaymentSheetActions(detail, currentUser);

  const reloadDetail = () =>
    getPaymentSheet(paymentSheetId)
      .then((data) => {
        setDetail(data);
        setDetailError('');
      })
      .catch((err) => setDetailError(`${err.message || 'Không tải lại được bảng thanh toán.'} Nội dung bên dưới có thể đã cũ, vui lòng tải lại trang.`));

  const handleSubmitForApproval = async () => {
    setSubmitting(true);
    setSubmitError('');
    try {
      setDetail(await submitPaymentSheet(paymentSheetId));
      setSubmitOpen(false);
      setFlashMessage('Đã gửi duyệt. Bảng thanh toán đang chờ Ban Giám đốc phê duyệt.');
    } catch (err) {
      setSubmitError(err.message || 'Không gửi duyệt được bảng thanh toán.');
      await reloadDetail();
    } finally {
      setSubmitting(false);
    }
  };

  useEffect(() => {
    if (!isCreateMode) return;
    let active = true;
    setLookupsLoading(true);
    setCustomerId('');
    setContractId('');
    setPeriodId('');
    setIdempotencyKey(generateIdempotencyKey());
    setFormError('');
    setMissingPrices([]);
    setConflictSheet(null);
    setPreview(null);
    getPaymentSheetLookups()
      .then((data) => {
        if (active && data) {
          setLookups({
            customers: data.customers ?? [],
            contracts: data.contracts ?? [],
            periods: data.periods ?? [],
          });
        }
      })
      .catch((err) => {
        if (active) setFormError(err.message || 'Không tải được dữ liệu danh mục lập bảng thanh toán.');
      })
      .finally(() => {
        if (active) setLookupsLoading(false);
      });
    return () => {
      active = false;
    };
  }, [isCreateMode]);

  const filteredContracts = useMemo(
    () => lookups.contracts.filter((c) => c.customerId === customerId),
    [lookups.contracts, customerId],
  );

  const filteredPeriods = useMemo(
    () => lookups.periods.filter((p) => p.contractId === contractId),
    [lookups.periods, contractId],
  );

  const selectedPeriod = useMemo(
    () => filteredPeriods.find((p) => p.id === periodId) ?? null,
    [filteredPeriods, periodId],
  );

  const filteredItems = useMemo(() => {
    const q = searchQuery.trim().toLowerCase();
    return items.filter((item) => {
      if (statusFilter !== 'ALL' && item.status !== statusFilter) return false;
      if (!q) return true;
      return (
        item.code?.toLowerCase().includes(q)
        || item.customerName?.toLowerCase().includes(q)
        || item.contractCode?.toLowerCase().includes(q)
        || item.periodName?.toLowerCase().includes(q)
      );
    });
  }, [items, searchQuery, statusFilter]);

  function resetCalculationState() {
    setPreview(null);
    setFormError('');
    setMissingPrices([]);
    setConflictSheet(null);
    setIdempotencyKey(generateIdempotencyKey());
  }

  function handleCustomerChange(nextCustomerId) {
    setCustomerId(nextCustomerId);
    setContractId('');
    setPeriodId('');
    resetCalculationState();
  }

  function handleContractChange(nextContractId) {
    setContractId(nextContractId);
    setPeriodId('');
    resetCalculationState();
  }

  function handlePeriodChange(nextPeriodId) {
    setPeriodId(nextPeriodId);
    resetCalculationState();
  }

  async function handleCalculatePreview(event) {
    event.preventDefault();
    if (!customerId || !contractId || !periodId) {
      setFormError('Vui lòng chọn đầy đủ Khách hàng, Hợp đồng và Kỳ sản lượng.');
      return;
    }

    setCalculating(true);
    setFormError('');
    setMissingPrices([]);
    setConflictSheet(null);
    setPreview(null);

    try {
      const result = await previewPaymentSheet({ customerId, contractId, periodId });
      setPreview(result);
    } catch (err) {
      setFormError(err.message || 'Không thể tính bảng thanh toán.');
      if (err.payload?.missingPrices?.length) {
        setMissingPrices(err.payload.missingPrices);
      }
      if (err.status === 409 && err.payload?.existingPaymentSheetId) {
        setConflictSheet({
          id: err.payload.existingPaymentSheetId,
          code: err.payload.existingPaymentSheetCode,
        });
      }
    } finally {
      setCalculating(false);
    }
  }

  async function handleSave() {
    if (!preview || saving) return;
    setSaving(true);
    setFormError('');
    setMissingPrices([]);
    setConflictSheet(null);

    try {
      const created = await createPaymentSheet({ customerId, contractId, periodId }, idempotencyKey);
      navigate(`/bang-thanh-toan/${created.id}`, {
        replace: true,
        state: { flashMessage: `Đã lập bảng thanh toán nháp ${created.code} thành công.` },
      });
    } catch (err) {
      setFormError(err.message || 'Lưu bảng thanh toán không thành công.');
      if (err.payload?.missingPrices?.length) {
        setMissingPrices(err.payload.missingPrices);
      }
      if (err.status === 409 && err.payload?.existingPaymentSheetId) {
        setConflictSheet({
          id: err.payload.existingPaymentSheetId,
          code: err.payload.existingPaymentSheetCode,
        });
      }
    } finally {
      setSaving(false);
    }
  }

  if (isCreateMode) {
    return (
      <div className="space-y-6">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div className="flex items-center gap-3">
            <button
              type="button"
              onClick={() => navigate('/bang-thanh-toan')}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-3 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              <ArrowLeft className="h-4 w-4" />
              Quay lại
            </button>
            <div>
              <h1 className="text-2xl font-bold text-slate-900">Lập bảng thanh toán</h1>
              <p className="text-sm text-slate-600">
                Tổng hợp tự động từ Hợp đồng hiệu lực, Bảng giá áp dụng theo ngày phát sinh và Sản lượng đã khóa kỳ.
              </p>
            </div>
          </div>
        </div>

        <form onSubmit={handleCalculatePreview} className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
            <div>
              <label htmlFor="ps-customer" className="mb-1.5 block text-sm font-medium text-slate-700">
                Khách hàng <span className="text-rose-600">*</span>
              </label>
              <select
                id="ps-customer"
                value={customerId}
                disabled={lookupsLoading}
                onChange={(e) => handleCustomerChange(e.target.value)}
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-teal-600 focus:outline-none focus:ring-2 focus:ring-teal-600/20"
              >
                <option value="">— Chọn khách hàng —</option>
                {lookups.customers.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.code} · {c.name}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="ps-contract" className="mb-1.5 block text-sm font-medium text-slate-700">
                Hợp đồng <span className="text-rose-600">*</span>
              </label>
              <select
                id="ps-contract"
                value={contractId}
                disabled={!customerId || lookupsLoading}
                onChange={(e) => handleContractChange(e.target.value)}
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 disabled:bg-slate-100 focus:border-teal-600 focus:outline-none focus:ring-2 focus:ring-teal-600/20"
              >
                <option value="">— Chọn hợp đồng —</option>
                {filteredContracts.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.code} · {c.name} ({CONTRACT_STATUS_LABELS[c.status] ?? c.status})
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="ps-period" className="mb-1.5 block text-sm font-medium text-slate-700">
                Kỳ sản lượng <span className="text-rose-600">*</span>
              </label>
              <select
                id="ps-period"
                value={periodId}
                disabled={!contractId || lookupsLoading}
                onChange={(e) => handlePeriodChange(e.target.value)}
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 disabled:bg-slate-100 focus:border-teal-600 focus:outline-none focus:ring-2 focus:ring-teal-600/20"
              >
                <option value="">— Chọn kỳ sản lượng —</option>
                {filteredPeriods.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.periodName} ({p.isLocked ? 'Đã khóa' : 'Chưa khóa'} · {RECONCILIATION_LABELS[p.reconciliationStatus] ?? p.reconciliationStatus}
                    {p.existingPaymentSheetCode ? ` · Đã có ${p.existingPaymentSheetCode}` : ''})
                  </option>
                ))}
              </select>
            </div>
          </div>

          {selectedPeriod?.existingPaymentSheetId && !conflictSheet && (
            <div className="mt-4 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
              <span>
                Kỳ sản lượng <strong>{selectedPeriod.periodName}</strong> đã có bảng thanh toán{' '}
                <strong className="font-mono">{selectedPeriod.existingPaymentSheetCode}</strong>.
              </span>
              <button
                type="button"
                onClick={() => navigate(`/bang-thanh-toan/${selectedPeriod.existingPaymentSheetId}`)}
                className="inline-flex items-center gap-1.5 rounded-lg bg-amber-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-amber-800"
              >
                <ExternalLink className="h-3.5 w-3.5" />
                Mở bảng hiện có
              </button>
            </div>
          )}

          <div className="mt-5 flex items-center justify-end gap-3">
            <button
              type="button"
              onClick={() => navigate('/bang-thanh-toan')}
              className="rounded-lg border border-slate-200 bg-white px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={calculating || !customerId || !contractId || !periodId}
              className="inline-flex items-center gap-2 rounded-lg bg-teal-700 px-4 py-2 text-sm font-semibold text-white hover:bg-teal-800 disabled:cursor-not-allowed disabled:opacity-50"
            >
              <Calculator className="h-4 w-4" />
              {calculating ? 'Đang tính toán...' : 'Tính bảng thanh toán'}
            </button>
          </div>
        </form>

        {formError && (
          <div className="rounded-xl border border-rose-200 bg-rose-50 p-4 text-sm text-rose-900" role="alert">
            <div className="flex items-start gap-2.5">
              <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-rose-600" />
              <div className="flex-1 space-y-2">
                <div className="font-medium">{formError}</div>
                {missingPrices.length > 0 && (
                  <ul className="list-disc space-y-1 pl-5 text-xs text-rose-800">
                    {missingPrices.map((item) => (
                      <li key={`${item.serviceId}-${item.occurrenceDate}`}>
                        <span className="font-mono font-semibold">{item.serviceCode}</span> — {item.serviceName} (ngày phát sinh{' '}
                        {formatDate(item.occurrenceDate)})
                      </li>
                    ))}
                  </ul>
                )}
                {conflictSheet && (
                  <div>
                    <button
                      type="button"
                      onClick={() => navigate(`/bang-thanh-toan/${conflictSheet.id}`)}
                      className="inline-flex items-center gap-1.5 rounded-lg bg-rose-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-rose-800"
                    >
                      <ExternalLink className="h-3.5 w-3.5" />
                      Mở bảng thanh toán {conflictSheet.code || 'hiện có'}
                    </button>
                  </div>
                )}
              </div>
            </div>
          </div>
        )}

        {preview && (
          <div className="space-y-4 rounded-xl border border-teal-200 bg-teal-50/30 p-6">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <h2 className="text-lg font-semibold text-slate-900">Bản xem trước bảng thanh toán (Nháp)</h2>
                <p className="text-sm text-slate-600">
                  {preview.customerName} · {preview.contractCode} · {preview.periodName} ({formatDate(preview.periodStart)} – {formatDate(preview.periodEnd)})
                </p>
              </div>
              <span className="rounded-full border border-teal-200 bg-teal-50 px-3 py-1 text-xs font-medium text-teal-800">
                Chưa lưu vào hệ thống
              </span>
            </div>

            <LinesTable
              lines={preview.lines}
              subtotal={preview.subtotal}
              totalTax={preview.totalTax}
              grandTotal={preview.grandTotal}
            />

            <div className="flex flex-wrap items-center justify-between gap-3 pt-2">
              <p className="text-xs text-slate-600">
                Đơn giá, đơn vị tính, thuế suất và mã bảng giá áp dụng sẽ được lưu cố định trên từng dòng tại thời điểm lưu.
              </p>
              <div className="flex items-center gap-3">
                <button
                  type="button"
                  onClick={() => navigate('/bang-thanh-toan')}
                  disabled={saving}
                  className="rounded-lg border border-slate-200 bg-white px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
                >
                  Hủy
                </button>
                <button
                  type="button"
                  onClick={handleSave}
                  disabled={saving}
                  className="inline-flex items-center gap-2 rounded-lg bg-teal-700 px-5 py-2 text-sm font-semibold text-white hover:bg-teal-800 disabled:cursor-not-allowed disabled:opacity-50"
                >
                  <Save className="h-4 w-4" />
                  {saving ? 'Đang lưu...' : 'Lưu bảng thanh toán'}
                </button>
              </div>
            </div>
          </div>
        )}
      </div>
    );
  }

  if (isDetailMode) {
    return (
      <div className="space-y-6">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div className="flex items-center gap-3">
            <button
              type="button"
              onClick={() => navigate('/bang-thanh-toan')}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-3 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              <ArrowLeft className="h-4 w-4" />
              Danh sách
            </button>
            <div>
              <div className="flex items-center gap-2.5">
                <h1 className="text-2xl font-bold text-slate-900">
                  {detail ? `Bảng thanh toán ${detail.code}` : 'Chi tiết bảng thanh toán'}
                </h1>
                {detail && <StatusBadge status={detail.status} />}
              </div>
              {detail && (
                <p className="text-sm text-slate-600">
                  {detail.customerCode} · {detail.customerName}
                </p>
              )}
            </div>
          </div>
          {detail && !detailLoading && (
            <div className="flex flex-wrap items-center gap-3">
              {detail.approvalInstanceId && (
                <Link className="text-sm text-sky-700 underline" to={`/ho-so-cho-duyet/${detail.approvalInstanceId}`}>
                  Xem tiến độ duyệt
                </Link>
              )}
              {canSubmit && (
                <Button
                  icon={Send}
                  onClick={() => {
                    setSubmitError('');
                    setSubmitOpen(true);
                  }}
                >
                  Gửi duyệt
                </Button>
              )}
              {canSendForSigning && (
                <Button icon={Send} onClick={() => setSignOpen(true)}>
                  Gửi ký điện tử
                </Button>
              )}
              {canPublish && (
                <Button icon={FileCheck2} onClick={() => setPublishOpen(true)}>
                  Phát hành
                </Button>
              )}
              {canCreateAdjustment && (
                <Button variant="secondary" icon={FilePenLine} onClick={() => setAdjustOpen(true)}>
                  Lập hồ sơ điều chỉnh / hủy
                </Button>
              )}
            </div>
          )}
        </div>

        {flashMessage && (
          <div className="flex items-center gap-2 rounded-xl border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-900">
            <CheckCircle2 className="h-4 w-4 shrink-0 text-emerald-600" />
            <span>{flashMessage}</span>
          </div>
        )}

        {detailLoading && (
          <div className="rounded-xl border border-slate-200 bg-white p-8 text-center text-sm text-slate-500">
            Đang tải chi tiết bảng thanh toán...
          </div>
        )}

        {detailError && (
          <div className="rounded-xl border border-rose-200 bg-rose-50 p-4 text-sm text-rose-900" role="alert">
            {detailError}
          </div>
        )}

        {detail && !detailLoading && (
          <>
            <div className="grid grid-cols-1 gap-4 rounded-xl border border-slate-200 bg-white p-6 md:grid-cols-4">
              <div>
                <div className="text-xs font-medium uppercase tracking-wide text-slate-500">Hợp đồng</div>
                <div className="mt-1 font-mono text-sm font-semibold text-slate-900">{detail.contractCode}</div>
                <div className="text-xs text-slate-600">{detail.contractName}</div>
              </div>
              <div>
                <div className="text-xs font-medium uppercase tracking-wide text-slate-500">Kỳ sản lượng</div>
                <div className="mt-1 text-sm font-semibold text-slate-900">{detail.periodName}</div>
                <div className="text-xs text-slate-600">
                  {formatDate(detail.periodStart)} – {formatDate(detail.periodEnd)}
                </div>
              </div>
              <div>
                <div className="text-xs font-medium uppercase tracking-wide text-slate-500">Người phụ trách</div>
                <div className="mt-1 text-sm font-semibold text-slate-900">{detail.createdByName || '—'}</div>
                <div className="text-xs text-slate-600">Lập ngày {formatDate(detail.createdAt)}</div>
              </div>
              <div>
                <div className="text-xs font-medium uppercase tracking-wide text-slate-500">Tổng cộng thanh toán</div>
                <div className="mt-1 font-mono text-lg font-bold text-teal-800">{formatCurrency(detail.grandTotal)}</div>
                <div className="text-xs text-slate-600">{detail.lines.length} dòng dịch vụ</div>
              </div>
            </div>

            {detail.isAdjustment && (
              <div className="rounded-xl border border-amber-200 bg-amber-50 px-6 py-4 text-sm text-amber-950">
                <div>
                  Hồ sơ <strong>{(ADJUSTMENT_KIND_LABELS[detail.adjustmentKind] ?? 'Điều chỉnh').toLowerCase()}</strong> của bảng thanh toán gốc{' '}
                  <Link className="font-mono font-semibold underline" to={`/bang-thanh-toan/${detail.originalPaymentSheetId}`}>
                    {detail.originalPaymentSheetCode}
                  </Link>
                </div>
                <div className="mt-1 whitespace-pre-wrap break-words">Lý do: {detail.adjustmentReason || '—'}</div>
              </div>
            )}

            <PaymentSheetPublishingSection key={detail.id} sheet={detail} formatCurrency={formatCurrency} />

            <LinesTable
              lines={detail.lines}
              subtotal={detail.subtotal}
              totalTax={detail.totalTax}
              grandTotal={detail.grandTotal}
            />

            {detail.adjustments.length > 0 && (
              <section className="rounded-xl border border-slate-200 bg-white p-6">
                <h2 className="text-lg font-semibold text-slate-900">Hồ sơ điều chỉnh / hủy liên quan</h2>
                <ul className="mt-3 divide-y divide-slate-100 text-sm">
                  {detail.adjustments.map((item) => (
                    <li key={item.id} className="py-3">
                      <div className="flex flex-wrap items-center gap-3">
                        <Link className="font-mono font-semibold text-teal-800 underline" to={`/bang-thanh-toan/${item.id}`}>
                          {item.code}
                        </Link>
                        <span className="text-slate-700">{ADJUSTMENT_KIND_LABELS[item.adjustmentKind] ?? 'Điều chỉnh'}</span>
                        <StatusBadge status={item.status} />
                        <span className="text-xs text-slate-500">Lập ngày {formatDate(item.createdAt)}</span>
                      </div>
                      <div className="mt-1 whitespace-pre-wrap break-words text-slate-600">Lý do: {item.adjustmentReason || '—'}</div>
                    </li>
                  ))}
                </ul>
              </section>
            )}

            <PaymentSheetAdjustmentModal
              sheet={detail}
              isOpen={adjustOpen}
              onClose={() => setAdjustOpen(false)}
              onCreated={(created) => {
                setAdjustOpen(false);
                navigate(`/bang-thanh-toan/${created.id}`, {
                  state: { flashMessage: `Đã lập hồ sơ nháp ${created.code}. Bảng gốc ${detail.code} giữ nguyên.` },
                });
              }}
              renderPreview={(preview) => (
                <div className="space-y-2">
                  <p>
                    Tổng cộng: <span className="font-mono">{formatCurrency(preview.previousGrandTotal)}</span> →{' '}
                    <strong className="font-mono text-slate-900">{formatCurrency(preview.grandTotal)}</strong>
                  </p>
                  <LinesTable
                    lines={preview.lines}
                    subtotal={preview.subtotal}
                    totalTax={preview.totalTax}
                    grandTotal={preview.grandTotal}
                  />
                </div>
              )}
            />

            <PublishPaymentSheetModal
              sheet={detail}
              isOpen={publishOpen}
              onClose={() => setPublishOpen(false)}
              onFailed={reloadDetail}
              onPublished={(published) => {
                setDetail(published);
                setPublishOpen(false);
                setFlashMessage(
                  <>
                    Đã phát hành bảng thanh toán {published.code} và tạo Công nợ.{' '}
                    <a className="font-semibold underline" href="#cong-no">Xem khoản Công nợ</a>
                  </>,
                );
              }}
              formatCurrency={formatCurrency}
            />

            <Modal
              isOpen={submitOpen}
              onClose={() => {
                if (!submitting) setSubmitOpen(false);
              }}
              title={`Gửi duyệt bảng thanh toán ${detail.code}`}
              footer={
                <>
                  <Button variant="secondary" disabled={submitting} onClick={() => setSubmitOpen(false)}>
                    Hủy bỏ
                  </Button>
                  <Button icon={Send} disabled={submitting || !canSubmit} onClick={handleSubmitForApproval}>
                    {submitting ? 'Đang gửi…' : 'Xác nhận gửi duyệt'}
                  </Button>
                </>
              }
            >
              <div className="space-y-3 text-sm text-slate-700">
                {submitError && <AlertBanner type="error" title="Không thể gửi duyệt" message={submitError} />}
                <p>
                  Gửi bảng thanh toán của <strong>{detail.customerName}</strong>, {detail.periodName}, tổng cộng{' '}
                  <strong>{formatCurrency(detail.grandTotal)}</strong> cho Ban Giám đốc phê duyệt?
                </p>
                <p>Trong lúc chờ duyệt, bảng thanh toán không chỉnh sửa được.</p>
              </div>
            </Modal>

            <SendForSigningModal
              resource="payment-sheets"
              isOpen={signOpen}
              onClose={() => setSignOpen(false)}
              contract={detail}
              onSent={(result) => {
                setFlashMessage(result.message);
                reloadDetail();
              }}
            />
          </>
        )}
      </div>
    );
  }

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold text-slate-900">Bảng thanh toán</h1>
          <p className="text-sm text-slate-600">
            Quản lý và tự động lập bảng thanh toán từ hợp đồng hiệu lực, bảng giá áp dụng và sản lượng đã khóa kỳ.
          </p>
        </div>
        {canCreate && (
          <button
            type="button"
            onClick={() => navigate('/bang-thanh-toan/lap-moi')}
            className="inline-flex items-center gap-2 rounded-lg bg-teal-700 px-4 py-2.5 text-sm font-semibold text-white shadow-sm hover:bg-teal-800"
          >
            <Plus className="h-4 w-4" />
            Lập bảng thanh toán
          </button>
        )}
      </div>

      <div className="flex flex-wrap items-center gap-3 rounded-xl border border-slate-200 bg-white p-4">
        <div className="relative flex-1 min-w-[220px]">
          <Search className="pointer-events-none absolute left-3 top-2.5 h-4 w-4 text-slate-400" />
          <input
            type="text"
            value={searchQuery}
            onChange={(e) => setSearchQuery(e.target.value)}
            placeholder="Tìm theo mã bảng, khách hàng, hợp đồng, kỳ sản lượng..."
            className="w-full rounded-lg border border-slate-300 py-2 pl-9 pr-3 text-sm text-slate-900 focus:border-teal-600 focus:outline-none focus:ring-2 focus:ring-teal-600/20"
          />
        </div>
        <select
          value={statusFilter}
          onChange={(e) => setStatusFilter(e.target.value)}
          aria-label="Lọc theo trạng thái"
          className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-teal-600 focus:outline-none"
        >
          <option value="ALL">Tất cả trạng thái</option>
          {Object.entries(STATUS_META).map(([key, meta]) => (
            <option key={key} value={key}>
              {meta.label}
            </option>
          ))}
        </select>
      </div>

      {listError && (
        <div className="rounded-xl border border-rose-200 bg-rose-50 p-4 text-sm text-rose-900" role="alert">
          {listError}
        </div>
      )}

      <div className="overflow-hidden rounded-xl border border-slate-200 bg-white shadow-sm">
        {listLoading ? (
          <div className="p-8 text-center text-sm text-slate-500">Đang tải danh sách bảng thanh toán...</div>
        ) : filteredItems.length === 0 ? (
          <div className="flex flex-col items-center justify-center gap-2 p-10 text-center">
            <FileSpreadsheet className="h-10 w-10 text-slate-300" />
            <div className="text-sm font-medium text-slate-700">Chưa có bảng thanh toán nào phù hợp</div>
            {canCreate && (
              <button
                type="button"
                onClick={() => navigate('/bang-thanh-toan/lap-moi')}
                className="mt-2 inline-flex items-center gap-1.5 rounded-lg bg-teal-700 px-3.5 py-2 text-xs font-semibold text-white hover:bg-teal-800"
              >
                <Receipt className="h-3.5 w-3.5" />
                Lập bảng thanh toán đầu tiên
              </button>
            )}
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="min-w-full divide-y divide-slate-200 text-sm">
              <thead className="bg-slate-50 text-left text-xs font-semibold uppercase tracking-wide text-slate-600">
                <tr>
                  <th className="px-4 py-3">Mã bảng</th>
                  <th className="px-4 py-3">Khách hàng</th>
                  <th className="px-4 py-3">Hợp đồng</th>
                  <th className="px-4 py-3">Kỳ sản lượng</th>
                  <th className="px-4 py-3 text-right">Tổng cộng</th>
                  <th className="px-4 py-3">Trạng thái</th>
                  <th className="px-4 py-3">Người lập</th>
                  <th className="px-4 py-3 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {filteredItems.map((item) => (
                  <tr key={item.id} className="hover:bg-slate-50/70">
                    <td className="px-4 py-3 font-mono font-semibold text-teal-800">{item.code}</td>
                    <td className="px-4 py-3">
                      <div className="font-medium text-slate-900">{item.customerName}</div>
                      <div className="text-xs text-slate-500">{item.customerCode}</div>
                    </td>
                    <td className="px-4 py-3 font-mono text-xs text-slate-700">{item.contractCode}</td>
                    <td className="px-4 py-3 text-slate-700">{item.periodName}</td>
                    <td className="px-4 py-3 text-right font-mono font-semibold text-slate-900">
                      {formatCurrency(item.grandTotal)}
                    </td>
                    <td className="px-4 py-3">
                      <StatusBadge status={item.status} />
                    </td>
                    <td className="px-4 py-3 text-slate-600">{item.createdByName || '—'}</td>
                    <td className="px-4 py-3 text-right">
                      <button
                        type="button"
                        onClick={() => navigate(`/bang-thanh-toan/${item.id}`)}
                        className="rounded-lg border border-slate-200 px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-100"
                      >
                        Chi tiết
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}
