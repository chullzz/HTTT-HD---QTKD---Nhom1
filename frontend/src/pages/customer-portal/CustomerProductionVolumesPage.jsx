import React, { useEffect, useMemo, useState } from 'react';
import { Link, Navigate, useLocation, useNavigate, useParams, useSearchParams } from 'react-router';
import {
  ArrowLeft,
  ArrowRight,
  CalendarRange,
  Download,
  FileSpreadsheet,
  FileText,
  Lock,
  LockOpen,
  PackageCheck,
  Paperclip,
} from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import AlertBanner from '../../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../../components/ui/ListState';
import { showToast } from '../../services/feedback';
import Badge from '../../components/ui/Badge';
import Button from '../../components/ui/Button';
import Card from '../../components/ui/Card';
import {
  downloadCustomerProductionStatement,
  downloadCustomerProductionVolumeAttachment,
  getCustomerProductionPeriodDetail,
  getCustomerProductionPeriods,
  isCustomerAuthenticated,
} from '../../services/customerApi';
import {
  formatQuantity,
  formatUtcDate,
  formatUtcDateRange,
  getProductionConfirmationBanner,
  getProductionReconciliationMeta,
} from '../../services/customerPortalBilling';

const RECONCILIATION_FILTER_OPTIONS = [
  { value: '', label: 'Tất cả trạng thái đối soát' },
  { value: 'PendingCustomerReconciliation', label: 'Chờ khách hàng xác nhận' },
  { value: 'Agreed', label: 'Đã xác nhận' },
  { value: 'PendingReconciliation', label: 'Chưa đối soát (Đang cập nhật)' },
  { value: 'Disputed', label: 'Đã báo sai lệch' },
  { value: 'PendingReReconciliation', label: 'Chờ đối soát lại' },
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

export default function CustomerProductionVolumesPage() {
  const { periodId } = useParams();
  const navigate = useNavigate();
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();

  const contractId = searchParams.get('contractId') ?? '';
  const selectedPeriodFilter = searchParams.get('periodId') ?? '';
  const serviceId = searchParams.get('serviceId') ?? '';
  const reconciliationStatus = searchParams.get('reconciliationStatus') ?? '';

  const [listData, setListData] = useState({ items: [], totalCount: 0, filterOptions: { contracts: [], services: [] } });
  const [allPeriods, setAllPeriods] = useState([]);
  const [detail, setDetail] = useState(null);
  const [loading, setLoading] = useState(true);
  const [notLinked, setNotLinked] = useState(false);
  const [error, setError] = useState('');
  const [reloadKey, setReloadKey] = useState(0);
  const [downloadingKey, setDownloadingKey] = useState('');

  const updateFilter = (key, value) => {
    const next = new URLSearchParams(searchParams);
    if (value) {
      next.set(key, value);
    } else {
      next.delete(key);
    }
    if (key === 'contractId') {
      next.delete('periodId');
    }
    setSearchParams(next);
  };

  const resetFilters = () => {
    setSearchParams(new URLSearchParams());
  };

  useEffect(() => {
    if (!isCustomerAuthenticated()) return;
    const hasSecondaryFilters = Boolean(selectedPeriodFilter || serviceId || reconciliationStatus);
    if (periodId || !hasSecondaryFilters) return;
    let cancelled = false;

    async function loadPeriodOptions() {
      try {
        const response = await getCustomerProductionPeriods(contractId ? { contractId } : {});
        if (!cancelled && response?.items) {
          setAllPeriods(response.items);
        }
      } catch {
        // Lỗi chính sẽ được xử lý ở luồng tải chính bên dưới.
      }
    }

    loadPeriodOptions();

    return () => {
      cancelled = true;
    };
  }, [contractId, periodId, selectedPeriodFilter, serviceId, reconciliationStatus]);

  useEffect(() => {
    if (!isCustomerAuthenticated()) return;
    let cancelled = false;

    async function load() {
      setLoading(true);
      setError('');
      setNotLinked(false);
      if (periodId) {
        setDetail((prev) => (prev?.period?.periodId === periodId ? prev : null));
      } else {
        setDetail(null);
      }

      try {
        if (periodId) {
          const response = await getCustomerProductionPeriodDetail(periodId, { serviceId });
          if (cancelled) return;
          setDetail(response);
        } else {
          const response = await getCustomerProductionPeriods({
            contractId,
            periodId: selectedPeriodFilter,
            serviceId,
            reconciliationStatus,
          });
          if (cancelled) return;
          const safeResponse = response ?? { items: [], totalCount: 0, filterOptions: { contracts: [], services: [] } };
          setListData(safeResponse);
          if (!selectedPeriodFilter && !serviceId && !reconciliationStatus) {
            setAllPeriods(safeResponse.items ?? []);
          }
        }
      } catch (loadError) {
        if (cancelled) return;
        setDetail(null);
        if (loadError?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else {
          setError(loadError?.message ?? 'Không tải được dữ liệu sản lượng dịch vụ.');
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    }

    load();
    return () => {
      cancelled = true;
    };
  }, [periodId, contractId, selectedPeriodFilter, serviceId, reconciliationStatus, reloadKey]);

  const detailServiceOptions = useMemo(() => {
    if (Array.isArray(detail?.availableServices) && detail.availableServices.length > 0) {
      return detail.availableServices;
    }
    return (detail?.summaryByService ?? []).map((item) => ({
      id: item.serviceId,
      code: item.serviceCode,
      name: item.serviceName,
    }));
  }, [detail]);

  if (!isCustomerAuthenticated()) {
    return <Navigate to="/cong-khach-hang/dang-nhap" replace />;
  }

  const handleDownloadVolumeAttachment = async (volumeId, attachment) => {
    const key = `vol-${volumeId}-${attachment.id}`;
    setDownloadingKey(key);
    try {
      const result = await downloadCustomerProductionVolumeAttachment(periodId, volumeId, attachment.id);
      if (result?.blob) {
        triggerBlobDownload(result.blob, attachment.fileName);
      }
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể tải chứng từ đính kèm', message: err?.message });
    } finally {
      setDownloadingKey('');
    }
  };

  const handleDownloadStatement = async (format) => {
    const key = `stmt-${format}`;
    setDownloadingKey(key);
    try {
      const result = await downloadCustomerProductionStatement(periodId, { format });
      if (result?.blob) {
        const ext = format === 'xlsx' ? 'xlsx' : 'pdf';
        const matchedAttachment = (detail?.period?.statementAttachments ?? []).find((att) =>
          ext === 'xlsx'
            ? att.fileName?.toLowerCase().endsWith('.xlsx')
            : att.fileName?.toLowerCase().endsWith('.pdf')
        );
        const code = detail?.period?.contractCode ?? 'san-luong';
        const fallbackName = `ban-ke-san-luong-${code}-v${detail?.period?.statementVersion ?? 1}.${ext}`;
        triggerBlobDownload(result.blob, matchedAttachment?.fileName || fallbackName);
      }
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể tải bản kê sản lượng', message: err?.message });
    } finally {
      setDownloadingKey('');
    }
  };

  const renderDetailView = () => {
    if (loading) {
      return (
        <Card>
          <LoadingState message="Đang tải chi tiết sản lượng theo kỳ…" />
        </Card>
      );
    }

    if (error) {
      return (
        <Card>
          <ErrorState title="Không tải được chi tiết sản lượng" message={error} onRetry={() => setReloadKey((key) => key + 1)} />
        </Card>
      );
    }

    if (!detail) {
      return (
        <Card>
          <p className="text-sm text-[#475569]">Không tìm thấy dữ liệu kỳ sản lượng phù hợp. Vui lòng quay lại và chọn kỳ khác.</p>
          <div className="mt-4">
            <Button variant="secondary" onClick={() => navigate(`/cong-khach-hang/san-luong${location.search}`)}>
              <ArrowLeft size={15} className="mr-1.5" />
              Quay lại danh sách kỳ
            </Button>
          </div>
        </Card>
      );
    }

    const { period, summaryByService, volumes } = detail;
    const statusMeta = getProductionReconciliationMeta(period.reconciliationStatus);
    const banner = getProductionConfirmationBanner(period);
    const statementFiles = period.statementAttachments ?? [];
    const hasPdfStatement = period.statementDownloadable && statementFiles.some((f) =>
      f.fileName?.toLowerCase().endsWith('.pdf') || f.contentType?.toLowerCase() === 'application/pdf'
    );
    const hasExcelStatement = period.statementDownloadable && statementFiles.some((f) =>
      f.fileName?.toLowerCase().endsWith('.xlsx') || f.contentType?.toLowerCase().includes('spreadsheet')
    );

    return (
      <div className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Button
            variant="secondary"
            onClick={() => navigate(`/cong-khach-hang/san-luong${location.search}`)}
          >
            <ArrowLeft size={15} className="mr-1.5" />
            Quay lại danh sách kỳ sản lượng
          </Button>

          <div className="flex flex-wrap items-center gap-2">
            {banner.showConfirmShortcut && (
              <Link
                to={`/cong-khach-hang/ho-so-cho-xu-ly/ProductionPeriod/${period.id}`}
                className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded bg-[#0F766E] text-white text-sm font-semibold hover:bg-[#115E59] transition-colors"
              >
                Xác nhận / Phản hồi bản kê
                <ArrowRight size={15} />
              </Link>
            )}
            {hasPdfStatement && (
              <Button
                variant="secondary"
                disabled={downloadingKey === 'stmt-pdf'}
                onClick={() => handleDownloadStatement('pdf')}
              >
                <FileText size={15} className="mr-1.5" />
                {downloadingKey === 'stmt-pdf' ? 'Đang tải...' : 'Tải bản kê PDF'}
              </Button>
            )}
            {hasExcelStatement && (
              <Button
                variant="secondary"
                disabled={downloadingKey === 'stmt-xlsx'}
                onClick={() => handleDownloadStatement('xlsx')}
              >
                <FileSpreadsheet size={15} className="mr-1.5" />
                {downloadingKey === 'stmt-xlsx' ? 'Đang tải...' : 'Tải bản kê Excel'}
              </Button>
            )}
          </div>
        </div>

        <AlertBanner type={banner.tone} title={banner.label} message={banner.description}>
          {period.reconciliationDueAt && period.reconciliationStatus === 'PendingCustomerReconciliation' && (
            <p className="text-xs font-medium mt-1.5">
              Hạn phản hồi đối soát: {formatUtcDate(period.reconciliationDueAt)}
            </p>
          )}
        </AlertBanner>

        <Card
          title={period.periodName}
          subtitle={`Hợp đồng ${period.contractCode} — ${period.contractName}`}
          headerAction={
            <div className="flex flex-wrap items-center gap-2">
              <Badge status={statusMeta.badge} text={statusMeta.label} />
              <Badge
                status={period.isLocked ? 'active' : 'draft'}
                text={period.isLocked ? 'Đã khóa kỳ' : 'Chưa khóa kỳ'}
              />
            </div>
          }
        >
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3 text-sm">
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-[#64748B]">Thời gian kỳ</p>
              <p className="mt-1 font-medium text-[#0F172A] tabular-nums">
                {formatUtcDateRange(period.periodStart, period.periodEnd)}
              </p>
            </div>
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-[#64748B]">Phiên bản bản kê</p>
              <p className="mt-1 font-medium text-[#0F172A] tabular-nums">
                {period.statementVersion > 0 ? `Bản kê v${period.statementVersion}` : 'Chưa phát hành bản kê'}
              </p>
            </div>
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-[#64748B]">Chế độ hiển thị</p>
              <p className="mt-1 font-medium text-[#475569] inline-flex items-center gap-1.5">
                {period.isLocked ? <Lock size={14} className="text-[#0F766E]" /> : <LockOpen size={14} className="text-[#64748B]" />}
                Chỉ đọc — Dữ liệu đối soát khách hàng
              </p>
            </div>
          </div>
        </Card>

        {detailServiceOptions.length > 0 && (
          <Card>
            <div className="flex flex-wrap items-end gap-3">
              <div className="min-w-[240px]">
                <label htmlFor="detail-service-filter" className="block text-xs font-semibold text-[#475569] mb-1">
                  Lọc theo Dịch vụ trong kỳ
                </label>
                <select
                  id="detail-service-filter"
                  value={serviceId}
                  onChange={(e) => updateFilter('serviceId', e.target.value)}
                  className="w-full h-9 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
                >
                  <option value="">Tất cả dịch vụ</option>
                  {detailServiceOptions.map((svc) => (
                    <option key={svc.id} value={svc.id}>
                      {svc.code} — {svc.name}
                    </option>
                  ))}
                </select>
              </div>
              {serviceId && (
                <Button variant="secondary" onClick={() => updateFilter('serviceId', '')}>
                  Bỏ lọc dịch vụ
                </Button>
              )}
            </div>
          </Card>
        )}

        <Card title="Tổng hợp sản lượng theo Dịch vụ" bodyClassName="p-0">
          {summaryByService.length === 0 ? (
            <p className="p-6 text-sm text-[#475569]">Không có dữ liệu sản lượng cho lựa chọn hiện tại.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569] border-b border-[#CBD5E1]">
                  <tr>
                    <th className="px-6 py-3">Mã dịch vụ</th>
                    <th className="px-6 py-3">Tên dịch vụ</th>
                    <th className="px-6 py-3">Đơn vị tính</th>
                    <th className="px-6 py-3 text-right">Số lượt ghi nhận</th>
                    <th className="px-6 py-3 text-right">Tổng sản lượng</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#F1F5F9]">
                  {summaryByService.map((row) => (
                    <tr key={`${row.serviceId}-${row.unit}`} className="hover:bg-[#F8FAFC]">
                      <td className="px-6 py-3 font-semibold text-[#0F172A]">{row.serviceCode}</td>
                      <td className="px-6 py-3 text-[#334155]">{row.serviceName}</td>
                      <td className="px-6 py-3 text-[#475569]">{row.unit}</td>
                      <td className="px-6 py-3 text-right tabular-nums text-[#475569]">{row.entryCount}</td>
                      <td className="px-6 py-3 text-right tabular-nums font-semibold text-[#0F172A]">
                        {formatQuantity(row.totalQuantity)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        <Card title="Chi tiết từng dòng sản lượng và chứng từ" bodyClassName="p-0">
          {volumes.length === 0 ? (
            <p className="p-6 text-sm text-[#475569]">Không có dòng sản lượng nào phù hợp với bộ lọc hiện tại.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569] border-b border-[#CBD5E1]">
                  <tr>
                    <th className="px-6 py-3">Ngày phát sinh</th>
                    <th className="px-6 py-3">Dịch vụ</th>
                    <th className="px-6 py-3 text-right">Số lượng</th>
                    <th className="px-6 py-3">Đơn vị tính</th>
                    <th className="px-6 py-3">Số / Ngày chứng từ</th>
                    <th className="px-6 py-3">Chứng từ được phép xem</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#F1F5F9]">
                  {volumes.map((vol) => (
                    <tr key={vol.id} className="hover:bg-[#F8FAFC]">
                      <td className="px-6 py-3 tabular-nums text-[#334155] whitespace-nowrap">
                        {formatUtcDate(vol.occurrenceDate)}
                      </td>
                      <td className="px-6 py-3">
                        <p className="font-medium text-[#0F172A]">{vol.serviceName}</p>
                        <p className="text-xs text-[#64748B]">{vol.serviceCode}</p>
                      </td>
                      <td className="px-6 py-3 text-right tabular-nums font-semibold text-[#0F172A]">
                        {formatQuantity(vol.quantity)}
                      </td>
                      <td className="px-6 py-3 text-[#475569]">{vol.unit}</td>
                      <td className="px-6 py-3 text-[#475569]">
                        {vol.documentNumber ? (
                          <div>
                            <p className="font-medium text-[#0F172A]">{vol.documentNumber}</p>
                            {vol.documentDate && (
                              <p className="text-xs text-[#64748B] tabular-nums">{formatUtcDate(vol.documentDate)}</p>
                            )}
                          </div>
                        ) : (
                          '—'
                        )}
                      </td>
                      <td className="px-6 py-3">
                        {vol.attachments && vol.attachments.length > 0 ? (
                          <div className="flex flex-wrap gap-1.5">
                            {vol.attachments.map((att) => {
                              const key = `vol-${vol.id}-${att.id}`;
                              return (
                                <button
                                  key={att.id}
                                  type="button"
                                  disabled={downloadingKey === key}
                                  onClick={() => handleDownloadVolumeAttachment(vol.id, att)}
                                  className="inline-flex items-center gap-1 px-2.5 py-1 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#0F766E] hover:bg-[#F0FDFA] disabled:opacity-50"
                                >
                                  <Paperclip size={12} />
                                  <span className="max-w-[180px] truncate">{att.fileName}</span>
                                  <Download size={12} />
                                </button>
                              );
                            })}
                          </div>
                        ) : (
                          <span className="text-xs text-[#94A3B8]">Không có tệp</span>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </div>
    );
  };

  const renderListView = () => {
    const contracts = listData.filterOptions?.contracts ?? [];
    const services = listData.filterOptions?.services ?? [];
    const hasFilter = Boolean(contractId || selectedPeriodFilter || serviceId || reconciliationStatus);

    return (
      <div className="space-y-4">
        <Card title="Bộ lọc tra cứu sản lượng" subtitle="Lọc theo Hợp đồng, Kỳ sản lượng, Dịch vụ và trạng thái đối soát.">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <div>
              <label htmlFor="filter-contract" className="block text-xs font-semibold text-[#475569] mb-1">
                Hợp đồng
              </label>
              <select
                id="filter-contract"
                value={contractId}
                onChange={(e) => updateFilter('contractId', e.target.value)}
                className="w-full h-9 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
              >
                <option value="">Tất cả hợp đồng</option>
                {contracts.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.code} — {c.name}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="filter-period" className="block text-xs font-semibold text-[#475569] mb-1">
                Kỳ sản lượng
              </label>
              <select
                id="filter-period"
                value={selectedPeriodFilter}
                onChange={(e) => updateFilter('periodId', e.target.value)}
                className="w-full h-9 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
              >
                <option value="">Tất cả kỳ sản lượng</option>
                {allPeriods.map((p) => (
                  <option key={p.periodId} value={p.periodId}>
                    {p.periodName} ({p.contractCode})
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="filter-service" className="block text-xs font-semibold text-[#475569] mb-1">
                Dịch vụ
              </label>
              <select
                id="filter-service"
                value={serviceId}
                onChange={(e) => updateFilter('serviceId', e.target.value)}
                className="w-full h-9 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
              >
                <option value="">Tất cả dịch vụ</option>
                {services.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.code} — {s.name}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="filter-status" className="block text-xs font-semibold text-[#475569] mb-1">
                Trạng thái đối soát
              </label>
              <select
                id="filter-status"
                value={reconciliationStatus}
                onChange={(e) => updateFilter('reconciliationStatus', e.target.value)}
                className="w-full h-9 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
              >
                {RECONCILIATION_FILTER_OPTIONS.map((opt) => (
                  <option key={opt.value} value={opt.value}>
                    {opt.label}
                  </option>
                ))}
              </select>
            </div>
          </div>

          {hasFilter && (
            <div className="mt-3 flex justify-end">
              <Button variant="secondary" onClick={resetFilters}>
                Xóa bộ lọc
              </Button>
            </div>
          )}
        </Card>

        <Card
          title="Danh sách Kỳ sản lượng"
          subtitle={`Hiển thị ${listData.totalCount} kỳ sản lượng thuộc doanh nghiệp của Quý khách.`}
          bodyClassName="p-0"
        >
          {loading ? (
            <LoadingState message="Đang tải danh sách kỳ sản lượng…" />
          ) : error ? (
            <ErrorState title="Không tải được danh sách kỳ sản lượng" message={error} onRetry={() => setReloadKey((key) => key + 1)} />
          ) : listData.items.length === 0 ? (
            <EmptyState
              icon={PackageCheck}
              title="Không có dữ liệu sản lượng cho lựa chọn hiện tại."
              hint="Thử thay đổi bộ lọc Hợp đồng, Kỳ sản lượng hoặc Dịch vụ để tra cứu lại."
            />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569] border-b border-[#CBD5E1]">
                  <tr>
                    <th className="px-6 py-3">Kỳ sản lượng</th>
                    <th className="px-6 py-3">Hợp đồng</th>
                    <th className="px-6 py-3">Dịch vụ &amp; Tổng số lượng</th>
                    <th className="px-6 py-3">Trạng thái đối soát</th>
                    <th className="px-6 py-3">Khóa kỳ</th>
                    <th className="px-6 py-3 text-right">Thao tác</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#F1F5F9]">
                  {listData.items.map((item) => {
                    const meta = getProductionReconciliationMeta(item.reconciliationStatus);
                    return (
                      <tr key={item.periodId} className="hover:bg-[#F8FAFC]">
                        <td className="px-6 py-3.5">
                          <Link
                            to={`/cong-khach-hang/san-luong/${item.periodId}${location.search}`}
                            className="block font-semibold text-[#0F766E] hover:underline"
                          >
                            {item.periodName}
                          </Link>
                          <div className="text-xs text-[#64748B] tabular-nums inline-flex items-center gap-1 mt-1">
                            <CalendarRange size={12} />
                            <span>{formatUtcDateRange(item.periodStart, item.periodEnd)}</span>
                          </div>
                        </td>
                        <td className="px-6 py-3.5">
                          <p className="font-medium text-[#0F172A]">{item.contractCode}</p>
                          <p className="text-xs text-[#64748B] max-w-[200px] truncate">{item.contractName}</p>
                        </td>
                        <td className="px-6 py-3.5">
                          <div className="space-y-1">
                            {(item.serviceSummaries ?? []).slice(0, 3).map((s) => (
                              <p key={`${s.serviceId}-${s.unit}`} className="text-xs text-[#334155]">
                                <span className="font-medium">{s.serviceName}:</span>{' '}
                                <span className="font-semibold tabular-nums">{formatQuantity(s.totalQuantity)}</span>{' '}
                                <span className="text-[#64748B]">{s.unit}</span>
                              </p>
                            ))}
                            {(item.serviceSummaries?.length ?? 0) > 3 && (
                              <p className="text-xs text-[#64748B]">
                                +{item.serviceSummaries.length - 3} dịch vụ khác
                              </p>
                            )}
                          </div>
                        </td>
                        <td className="px-6 py-3.5 whitespace-nowrap">
                          <Badge status={meta.badge} text={meta.label} />
                          {item.reconciliationStatus === 'PendingCustomerReconciliation' && item.reconciliationDueAt && (
                            <p className="text-xs text-[#B45309] mt-1 tabular-nums">
                              Hạn: {formatUtcDate(item.reconciliationDueAt)}
                            </p>
                          )}
                        </td>
                        <td className="px-6 py-3.5 whitespace-nowrap">
                          <Badge
                            status={item.isLocked ? 'active' : 'draft'}
                            text={item.isLocked ? 'Đã khóa' : 'Chưa khóa'}
                          />
                        </td>
                        <td className="px-6 py-3.5 text-right whitespace-nowrap">
                          <Link
                            to={`/cong-khach-hang/san-luong/${item.periodId}${location.search}`}
                            className="inline-flex items-center gap-1 text-xs font-semibold text-[#0F766E] hover:text-[#115E59]"
                          >
                            Xem chi tiết
                            <ArrowRight size={13} />
                          </Link>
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

  return (
    <CustomerPortalLayout
      title={periodId ? 'Chi tiết sản lượng dịch vụ theo kỳ' : 'Sản lượng dịch vụ theo kỳ'}
      subtitle="Tra cứu số lượng dịch vụ đã thực hiện, trạng thái đối soát và chứng từ liên quan thuộc doanh nghiệp của Quý khách."
    >
      {notLinked ? (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa thể xem dữ liệu sản lượng dịch vụ. Vui lòng liên hệ Bộ phận Kinh doanh để xác nhận liên kết tài khoản."
        />
      ) : periodId ? (
        renderDetailView()
      ) : (
        renderListView()
      )}
    </CustomerPortalLayout>
  );
}
