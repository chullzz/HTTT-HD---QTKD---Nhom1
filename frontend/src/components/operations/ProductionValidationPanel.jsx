import React, { useCallback, useEffect, useMemo, useState } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  Eye,
  ShieldCheck,
} from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Badge from '../ui/Badge';
import Button from '../ui/Button';
import Card from '../ui/Card';
import { isoToDmy } from '../ui/DateField';
import Modal from '../ui/Modal';
import TextareaField from '../ui/TextareaField';
import { apiFetch } from '../../services/api';
import { formatQuantity } from '../../services/productionVolume';
import {
  MAX_ACKNOWLEDGE_NOTE_LENGTH,
  PRODUCTION_WARNING_STATUSES,
  PRODUCTION_WARNING_STATUS_META,
  PRODUCTION_WARNING_TYPE_META,
  canAcknowledgeProductionWarning,
  canRunProductionValidation,
  countWarningsByType,
  filterProductionWarnings,
  formatDeviationPercent,
  validateAcknowledgeNote,
} from '../../services/productionValidation';

const selectClass =
  'h-9 px-3 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#0F172A] outline-none focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]';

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

export function VolumeRowWarningBadges({ warnings = [], hasValidated = false }) {
  if (!warnings || warnings.length === 0) {
    if (!hasValidated) {
      return <span className="text-xs text-[#64748B]">Chưa kiểm tra</span>;
    }
    return <Badge status="active" text="Hợp lệ" />;
  }

  return (
    <div className="flex flex-wrap gap-1">
      {warnings.map((w) => {
        const typeMeta = PRODUCTION_WARNING_TYPE_META[w.warningType] ?? {
          shortLabel: w.warningType,
          badgeStatus: 'warning',
        };
        const isAck = w.status === PRODUCTION_WARNING_STATUSES.Acknowledged;
        return (
          <Badge
            key={w.id}
            status={isAck ? 'draft' : typeMeta.badgeStatus}
            text={isAck ? `${typeMeta.shortLabel} (Đã xác nhận)` : typeMeta.shortLabel}
          />
        );
      })}
    </div>
  );
}

export default function ProductionValidationPanel({
  periodId,
  periodName,
  isLocked = false,
  volumeCount = 0,
  canImport = false,
  canReconcile = false,
  refreshToken = 0,
  onValidationChange,
}) {
  const canValidate = Boolean(canImport || canReconcile);

  const [validation, setValidation] = useState(null);
  const [loading, setLoading] = useState(false);
  const [running, setRunning] = useState(false);
  const [error, setError] = useState(null);
  const [actionNotice, setActionNotice] = useState(null);

  const [typeFilter, setTypeFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState('');

  // Modal chi tiết & xác nhận cảnh báo
  const [activeWarning, setActiveWarning] = useState(null);
  const [ackNote, setAckNote] = useState('');
  const [ackError, setAckError] = useState(null);
  const [savingAck, setSavingAck] = useState(false);

  const syncValidation = useCallback(
    (next) => {
      setValidation(next);
      if (typeof onValidationChange === 'function') {
        onValidationChange(next);
      }
    },
    [onValidationChange]
  );

  const loadStoredWarnings = useCallback(async () => {
    if (!periodId) {
      syncValidation(null);
      setError(null);
      return;
    }

    setLoading(true);
    setError(null);
    try {
      const data = await apiFetch(`/api/v1/production-periods/${periodId}/warnings`);
      syncValidation(data);
    } catch (err) {
      setError(err?.payload?.detail || err?.message || 'Không tải được trạng thái kiểm tra sản lượng.');
    } finally {
      setLoading(false);
    }
  }, [periodId, syncValidation]);

  useEffect(() => {
    setActionNotice(null);
    setTypeFilter('');
    setStatusFilter('');
    loadStoredWarnings();
  }, [periodId, refreshToken, loadStoredWarnings]);

  const handleRunValidation = async () => {
    if (!periodId) {
      setActionNotice({
        type: 'info',
        title: 'Kỳ sản lượng chưa có dữ liệu',
        message: 'Kỳ sản lượng chưa có dòng sản lượng nào được lưu để chạy kiểm tra.',
      });
      return;
    }

    setRunning(true);
    setError(null);
    setActionNotice(null);
    try {
      const data = await apiFetch(`/api/v1/production-periods/${periodId}/validate`, {
        method: 'POST',
      });
      syncValidation(data);

      if (data.isEmpty) {
        setActionNotice({
          type: 'info',
          title: 'Không có dữ liệu để kiểm tra',
          message: data.summaryMessage || 'Kỳ sản lượng chưa có dòng sản lượng nào.',
        });
      } else if (data.totalWarnings === 0) {
        setActionNotice({
          type: 'success',
          title: 'Dữ liệu sản lượng hợp lệ',
          message: `Đã kiểm tra ${data.totalVolumeRows} dòng sản lượng: không phát hiện trùng chứng từ, ngoài hạn hợp đồng, dịch vụ ngoài phạm vi hay khối lượng dị thường.`,
        });
      } else {
        setActionNotice({
          type: data.openWarnings > 0 ? 'warning' : 'info',
          title: `Hoàn tất kiểm tra: phát hiện ${data.totalWarnings} cảnh báo`,
          message: data.summaryMessage,
        });
      }
    } catch (err) {
      setError(err?.payload?.detail || err?.message || 'Không thể chạy kiểm tra dữ liệu sản lượng.');
      if (err?.status === 409) {
        loadStoredWarnings();
      }
    } finally {
      setRunning(false);
    }
  };

  const openWarningModal = (warning) => {
    setActiveWarning(warning);
    setAckNote(warning.acknowledgedNote ?? '');
    setAckError(null);
  };

  const closeWarningModal = () => {
    if (savingAck) return;
    setActiveWarning(null);
    setAckNote('');
    setAckError(null);
  };

  const handleAcknowledge = async (event) => {
    event.preventDefault();
    if (!periodId || !activeWarning || savingAck) return;

    const noteProblem = validateAcknowledgeNote(ackNote);
    if (noteProblem) {
      setAckError(noteProblem);
      return;
    }

    setSavingAck(true);
    setAckError(null);
    try {
      const data = await apiFetch(
        `/api/v1/production-periods/${periodId}/warnings/${activeWarning.id}/acknowledge`,
        {
          method: 'POST',
          body: JSON.stringify({ note: ackNote.trim() }),
        }
      );
      syncValidation(data);
      setActiveWarning(null);
      setAckNote('');
      setActionNotice({
        type: 'success',
        title: 'Đã xác nhận xem xét cảnh báo',
        message: 'Hệ thống đã lưu ghi chú xác nhận và ghi nhận vào nhật ký thao tác.',
      });
    } catch (err) {
      const fieldNoteError = Array.isArray(err?.errors?.note)
        ? err.errors.note[0]
        : err?.errors?.note;
      setAckError(
        fieldNoteError
        || err?.payload?.detail
        || err?.message
        || 'Không thể lưu xác nhận cảnh báo.'
      );
      if (err?.status === 409) {
        loadStoredWarnings();
      }
    } finally {
      setSavingAck(false);
    }
  };

  const warnings = validation?.warnings ?? [];
  const effectiveIsLocked = Boolean(validation?.isLocked ?? isLocked);
  const canRunValidation = canRunProductionValidation({
    isLocked: effectiveIsLocked,
    canImport,
    canReconcile,
  });
  const typeCounts = useMemo(() => countWarningsByType(warnings), [warnings]);
  const filteredWarnings = useMemo(
    () => filterProductionWarnings(warnings, { warningType: typeFilter, status: statusFilter }),
    [warnings, typeFilter, statusFilter]
  );

  return (
    <Card
      title="Kiểm tra tính hợp lệ số liệu sản lượng"
      subtitle={
        periodName
          ? `Kỳ: ${periodName} — Phát hiện trùng chứng từ, ngoài hạn hợp đồng, dịch vụ ngoài phạm vi và khối lượng dị thường trước khi chốt đối soát`
          : 'Phát hiện trùng chứng từ, ngoài hạn hợp đồng, dịch vụ ngoài phạm vi và khối lượng dị thường trước khi chốt đối soát'
      }
      headerAction={
        canRunValidation ? (
          <Button
            type="button"
            variant="primary"
            icon={ShieldCheck}
            disabled={running || loading}
            onClick={handleRunValidation}
          >
            {running ? 'Đang kiểm tra...' : 'Kiểm tra dữ liệu sản lượng'}
          </Button>
        ) : null
      }
    >
      <div className="space-y-4">
        {error && <AlertBanner type="error" title="Không kiểm tra được dữ liệu" message={error} />}
        {actionNotice && (
          <AlertBanner
            type={actionNotice.type}
            title={actionNotice.title}
            message={actionNotice.message}
          />
        )}

        {effectiveIsLocked && (
          <AlertBanner
            type="info"
            title="Kỳ sản lượng đã khóa — Chế độ chỉ xem cảnh báo"
            message="Kỳ sản lượng này đã được khóa kỳ nên chỉ cho phép xem kết quả cảnh báo, không cho phép điều chỉnh hoặc xác nhận trực tiếp."
          />
        )}

        {!effectiveIsLocked && validation?.isStale && (
          <AlertBanner
            type="warning"
            title="Số liệu sản lượng vừa thay đổi sau lần kiểm tra gần nhất"
            message="Có dòng sản lượng mới hoặc vừa điều chỉnh sau thời điểm kiểm tra trước đó. Vui lòng bấm Kiểm tra dữ liệu sản lượng để cập nhật kết quả mới nhất."
          />
        )}

        {/* Thanh tóm lược tham số & kết quả kiểm tra (Condensed Metric Strip theo DESIGN.md) */}
        {validation && (
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 border border-[#E2E8F0] rounded-md bg-[#F8FAFC] divide-y sm:divide-y-0 sm:divide-x divide-[#E2E8F0]">
            <div className="px-4 py-3">
              <div className="text-xs font-semibold text-[#475569]">Trạng thái kiểm tra</div>
              <div className="mt-1 text-sm font-bold text-[#0F172A]">
                {validation.isEmpty
                  ? 'Kỳ chưa có dữ liệu'
                  : !validation.hasValidated
                    ? 'Chưa chạy kiểm tra'
                    : validation.totalWarnings === 0
                      ? 'Hợp lệ (0 cảnh báo)'
                      : `${validation.totalWarnings} cảnh báo`}
              </div>
              <div className="text-xs text-[#64748B] tabular-nums mt-0.5">
                {validation.lastValidatedAt
                  ? `Kiểm tra lúc: ${formatDateTime(validation.lastValidatedAt)}`
                  : `${validation.totalVolumeRows} dòng sản lượng`}
              </div>
            </div>

            <div className="px-4 py-3">
              <div className="text-xs font-semibold text-[#475569]">Tiến độ xử lý cảnh báo</div>
              <div className="mt-1 flex items-center gap-2">
                <span className="text-sm font-bold tabular-nums text-[#B45309]">
                  {validation.openWarnings} chờ kiểm tra
                </span>
                <span className="text-xs text-[#CBD5E1]">|</span>
                <span className="text-sm font-bold tabular-nums text-[#15803D]">
                  {validation.acknowledgedWarnings} đã xác nhận
                </span>
              </div>
              <div className="text-xs text-[#64748B] mt-0.5">
                Trùng CT: {typeCounts.DuplicateDocumentNumber} · Ngoài hạn: {typeCounts.OutOfContractTerm} · Ngoài DV: {typeCounts.ServiceOutOfScope} · Dị thường: {typeCounts.AbnormalQuantity}
              </div>
            </div>

            <div className="px-4 py-3">
              <div className="text-xs font-semibold text-[#475569]">Thời hạn hiệu lực Hợp đồng</div>
              <div className="mt-1 text-sm font-bold text-[#0F172A] tabular-nums">
                {isoToDmy(validation.effectiveContractStart)} – {isoToDmy(validation.effectiveContractEnd)}
              </div>
              <div className="text-xs text-[#64748B] mt-0.5 truncate" title={(validation.activeAddendumCodes ?? []).join(', ')}>
                {validation.activeAddendumCodes?.length > 0
                  ? `Gồm phụ lục hiệu lực: ${validation.activeAddendumCodes.join(', ')}`
                  : `Theo hợp đồng gốc ${validation.contractCode}`}
              </div>
            </div>

            <div className="px-4 py-3">
              <div className="text-xs font-semibold text-[#475569]">Tham chiếu dị thường kỳ trước</div>
              <div className="mt-1 text-sm font-bold text-[#0F172A] tabular-nums">
                Ngưỡng biến động: ±{formatQuantity(validation.abnormalThresholdPercent)}%
              </div>
              <div className="text-xs text-[#64748B] mt-0.5 truncate">
                {validation.previousPeriodName
                  ? `So với: ${validation.previousPeriodName}`
                  : 'Kỳ đầu tiên (chưa có kỳ trước)'}
              </div>
            </div>
          </div>
        )}

        {!periodId && volumeCount === 0 && (
          <p className="text-sm text-[#475569]">
            Kỳ sản lượng này chưa có dữ liệu sản lượng được lưu. Hãy nhập hoặc import sản lượng rồi chạy kiểm tra tính hợp lệ.
          </p>
        )}

        {loading && (
          <p className="text-sm text-[#475569]">Đang tải danh sách cảnh báo sản lượng...</p>
        )}

        {!loading && validation && !validation.hasValidated && !validation.isEmpty && (
          <div className="rounded-md border border-[#E2E8F0] bg-[#F8FAFC] px-4 py-3 text-sm text-[#475569] flex flex-wrap items-center justify-between gap-3">
            <span>
              Kỳ sản lượng hiện có <strong className="text-[#0F172A] tabular-nums">{validation.totalVolumeRows}</strong> dòng sản lượng nhưng chưa chạy kiểm tra tính hợp lệ.
            </span>
            {canRunValidation && (
              <Button size="sm" variant="secondary" icon={ShieldCheck} disabled={running} onClick={handleRunValidation}>
                Chạy kiểm tra ngay
              </Button>
            )}
          </div>
        )}

        {!loading && validation?.hasValidated && warnings.length === 0 && !validation.isEmpty && !actionNotice && (
          <AlertBanner
            type="success"
            title="Không phát hiện cảnh báo bất thường"
            message={validation.summaryMessage}
          />
        )}

        {/* Bộ lọc và bảng cảnh báo chi tiết theo dòng sản lượng */}
        {!loading && warnings.length > 0 && (
          <div className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex items-center gap-2 text-sm font-semibold text-[#0F172A]">
                <AlertTriangle className="w-4 h-4 text-[#B45309]" />
                <span>Danh sách cảnh báo theo dòng sản lượng ({filteredWarnings.length}/{warnings.length})</span>
              </div>

              <div className="flex flex-wrap items-center gap-2">
                <select
                  aria-label="Lọc theo loại cảnh báo"
                  value={typeFilter}
                  onChange={(e) => setTypeFilter(e.target.value)}
                  className={selectClass}
                >
                  <option value="">Tất cả loại cảnh báo</option>
                  {Object.entries(PRODUCTION_WARNING_TYPE_META).map(([code, meta]) => (
                    <option key={code} value={code}>
                      {meta.label} ({typeCounts[code] ?? 0})
                    </option>
                  ))}
                </select>

                <select
                  aria-label="Lọc theo trạng thái cảnh báo"
                  value={statusFilter}
                  onChange={(e) => setStatusFilter(e.target.value)}
                  className={selectClass}
                >
                  <option value="">Tất cả trạng thái</option>
                  {Object.entries(PRODUCTION_WARNING_STATUS_META).map(([code, meta]) => (
                    <option key={code} value={code}>
                      {meta.label}
                    </option>
                  ))}
                </select>
              </div>
            </div>

            <div className="border border-[#E2E8F0] rounded-md overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-xs font-semibold text-[#475569]">
                  <tr>
                    <th className="px-4 py-3">Chứng từ & Dịch vụ</th>
                    <th className="px-4 py-3">Ngày phát sinh</th>
                    <th className="px-4 py-3 text-right">Số lượng dòng</th>
                    <th className="px-4 py-3">Loại cảnh báo</th>
                    <th className="px-4 py-3">Chi tiết phát hiện</th>
                    <th className="px-4 py-3">Trạng thái</th>
                    <th className="px-4 py-3 text-right">Thao tác</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E2E8F0]">
                  {filteredWarnings.length === 0 ? (
                    <tr>
                      <td colSpan={7} className="px-4 py-6 text-center text-sm text-[#64748B]">
                        Không có cảnh báo nào khớp bộ lọc đang chọn.
                      </td>
                    </tr>
                  ) : (
                    filteredWarnings.map((item) => {
                      const typeMeta = PRODUCTION_WARNING_TYPE_META[item.warningType] ?? {
                        label: item.warningType,
                        badgeStatus: 'warning',
                      };
                      const statusMeta = PRODUCTION_WARNING_STATUS_META[item.status] ?? {
                        label: item.status,
                        badgeStatus: 'draft',
                      };
                      const ackAllowed = canAcknowledgeProductionWarning(item, {
                        isLocked: effectiveIsLocked,
                        canImport,
                        canReconcile,
                      });

                      return (
                        <tr key={item.id} className="hover:bg-[#F1F5F9] transition-colors align-top">
                          <td className="px-4 py-3">
                            <div className="font-semibold text-[#0F172A] tabular-nums">
                              {item.documentNumber || '—'}
                            </div>
                            <div className="text-xs text-[#475569] mt-0.5">
                              <span className="font-semibold text-[#0F172A]">{item.serviceCode}</span> — {item.serviceName}
                            </div>
                          </td>
                          <td className="px-4 py-3 tabular-nums whitespace-nowrap text-[#1E293B]">
                            {isoToDmy(item.occurrenceDate)}
                          </td>
                          <td className="px-4 py-3 text-right tabular-nums whitespace-nowrap font-semibold text-[#0F172A]">
                            {formatQuantity(item.quantity)} <span className="font-normal text-xs text-[#475569]">{item.unit}</span>
                          </td>
                          <td className="px-4 py-3 whitespace-nowrap">
                            <Badge status={typeMeta.badgeStatus} text={typeMeta.label} />
                          </td>
                          <td className="px-4 py-3 max-w-md">
                            <p className="text-xs font-semibold text-[#0F172A]">{item.title}</p>
                            <p className="text-xs text-[#475569] mt-0.5 leading-relaxed">{item.detail}</p>
                            {item.deviationPercent != null && (
                              <p className="text-xs text-[#0369A1] font-medium tabular-nums mt-1">
                                Biến động: {formatDeviationPercent(item.deviationPercent)} (Kỳ này: {formatQuantity(item.currentServiceTotal)} {item.unit} vs Kỳ trước: {formatQuantity(item.previousServiceTotal)} {item.unit})
                              </p>
                            )}
                            {item.status === PRODUCTION_WARNING_STATUSES.Acknowledged && item.acknowledgedNote && (
                              <div className="mt-1.5 rounded border border-[#BBF7D0] bg-[#F0FDF4] px-2.5 py-1.5 text-xs text-[#15803D]">
                                <span className="font-semibold">Ghi chú xác nhận:</span> {item.acknowledgedNote}
                                {item.acknowledgedByName && (
                                  <span className="block text-[#475569] mt-0.5 tabular-nums">
                                    Bởi {item.acknowledgedByName} · {formatDateTime(item.acknowledgedAt)}
                                  </span>
                                )}
                              </div>
                            )}
                          </td>
                          <td className="px-4 py-3 whitespace-nowrap">
                            <Badge status={statusMeta.badgeStatus} text={statusMeta.label} />
                          </td>
                          <td className="px-4 py-3 text-right whitespace-nowrap">
                            <div className="inline-flex items-center justify-end gap-1.5">
                              <Button
                                type="button"
                                size="sm"
                                variant="secondary"
                                icon={ackAllowed && item.status === PRODUCTION_WARNING_STATUSES.Open ? CheckCircle2 : Eye}
                                onClick={() => openWarningModal(item)}
                              >
                                {ackAllowed
                                  ? item.status === PRODUCTION_WARNING_STATUSES.Open
                                    ? 'Xác nhận'
                                    : 'Xem / Sửa ghi chú'
                                  : 'Chi tiết'}
                              </Button>
                            </div>
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </div>

      {/* Modal xem chi tiết & xác nhận đã xem xét cảnh báo (UC-35 bước 5–7, A6b, A6c) */}
      <Modal
        isOpen={Boolean(activeWarning)}
        onClose={closeWarningModal}
        title="Chi tiết cảnh báo số liệu sản lượng"
        subtitle={
          activeWarning
            ? `Chứng từ ${activeWarning.documentNumber || '—'} · ${activeWarning.serviceCode} — ${activeWarning.serviceName}`
            : ''
        }
        footer={
          activeWarning && (
            <>
              <Button type="button" variant="secondary" disabled={savingAck} onClick={closeWarningModal}>
                Đóng
              </Button>
              {canAcknowledgeProductionWarning(activeWarning, {
                isLocked: effectiveIsLocked,
                canImport,
                canReconcile,
              }) && (
                <Button
                  type="submit"
                  form="acknowledge-production-warning-form"
                  variant="primary"
                  icon={CheckCircle2}
                  disabled={savingAck}
                >
                  {savingAck ? 'Đang lưu...' : 'Xác nhận đã xem xét'}
                </Button>
              )}
            </>
          )
        }
      >
        {activeWarning && (
          <div className="space-y-4 text-sm">
            <div className="grid grid-cols-2 gap-3 rounded-md border border-[#E2E8F0] bg-[#F8FAFC] p-3 text-xs">
              <div>
                <span className="text-[#475569]">Số chứng từ:</span>
                <div className="font-semibold text-[#0F172A] tabular-nums mt-0.5">
                  {activeWarning.documentNumber || '—'}
                </div>
              </div>
              <div>
                <span className="text-[#475569]">Ngày phát sinh:</span>
                <div className="font-semibold text-[#0F172A] tabular-nums mt-0.5">
                  {isoToDmy(activeWarning.occurrenceDate)}
                </div>
              </div>
              <div>
                <span className="text-[#475569]">Dịch vụ:</span>
                <div className="font-semibold text-[#0F172A] mt-0.5">
                  {activeWarning.serviceCode} — {activeWarning.serviceName}
                </div>
              </div>
              <div>
                <span className="text-[#475569]">Số lượng trên dòng:</span>
                <div className="font-semibold text-[#0F172A] tabular-nums mt-0.5">
                  {formatQuantity(activeWarning.quantity)} {activeWarning.unit}
                </div>
              </div>
            </div>

            <div className="rounded-md border border-[#FDE68A] bg-[#FFFBEB] p-3.5 space-y-1">
              <div className="text-xs font-bold text-[#B45309]">{activeWarning.title}</div>
              <p className="text-xs text-[#1E293B] leading-relaxed">{activeWarning.detail}</p>
            </div>

            {effectiveIsLocked ? (
              <AlertBanner
                type="info"
                title="Kỳ sản lượng đã khóa"
                message="Kỳ sản lượng này đã khóa nên không thể cập nhật trực tiếp trạng thái cảnh báo."
              />
            ) : canValidate ? (
              <form id="acknowledge-production-warning-form" onSubmit={handleAcknowledge} className="space-y-3" noValidate>
                <p className="text-xs text-[#475569] leading-relaxed">
                  Nếu dòng sản lượng này nhập sai, hãy điều chỉnh số liệu sản lượng rồi chạy kiểm tra lại trước khi chốt đối soát.
                  Nếu số liệu thực tế hợp lệ (ví dụ tăng sản lượng đột biến có biên bản xác nhận), hãy nhập ghi chú để xác nhận đã xem xét.
                </p>
                <TextareaField
                  label="Ghi chú xác nhận xem xét"
                  required
                  rows={3}
                  maxLength={MAX_ACKNOWLEDGE_NOTE_LENGTH}
                  value={ackNote}
                  onChange={(e) => {
                    setAckNote(e.target.value);
                    if (ackError) setAckError(null);
                  }}
                  placeholder="Nhập lý do xác nhận số liệu hợp lệ hoặc căn cứ chứng từ thực tế..."
                  error={ackError}
                  helperText={`Bắt buộc nhập ghi chú khi xác nhận bỏ qua cảnh báo (tối đa ${MAX_ACKNOWLEDGE_NOTE_LENGTH} ký tự).`}
                />
              </form>
            ) : null}
          </div>
        )}
      </Modal>
    </Card>
  );
}
