import { formatDate } from '../../services/dateFormatting';
import React, { useEffect, useMemo, useState } from 'react';
import { Link, Navigate, useLocation, useNavigate, useParams } from 'react-router';
import {
  ArrowLeft,
  CalendarRange,
  Clock,
  FileText,
  History,
  Layers,
  Search,
  Tags,
} from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import AlertBanner from '../../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../../components/ui/ListState';
import Badge from '../../components/ui/Badge';
import Button from '../../components/ui/Button';
import Card from '../../components/ui/Card';
import {
  getCustomerPriceListDetail,
  getCustomerPriceLists,
  getCustomerPriceListVersions,
  isCustomerAuthenticated,
} from '../../services/customerApi';
import { formatMoney } from '../../services/priceFormatting';

const STATUS_META = {
  Approved: {
    badge: 'pending',
    shortLabel: 'Chờ áp dụng',
    detailLabel: 'Đã duyệt – chờ áp dụng',
  },
  Active: {
    badge: 'active',
    shortLabel: 'Đang áp dụng',
    detailLabel: 'Đang áp dụng',
  },
  Superseded: {
    badge: 'draft',
    shortLabel: 'Bị thay thế',
    detailLabel: 'Phiên bản cũ — Bị thay thế',
  },
  Expired: {
    badge: 'warning',
    shortLabel: 'Hết hiệu lực',
    detailLabel: 'Phiên bản cũ — Hết hiệu lực',
  },
};


function formatDateRange(from, to) {
  return `${formatDate(from, 'Không giới hạn')} – ${to ? formatDate(to) : 'Không giới hạn'}`;
}

function getStatusMeta(status) {
  return STATUS_META[status] ?? {
    badge: 'draft',
    shortLabel: status || 'Không xác định',
    detailLabel: status || 'Không xác định',
  };
}

function PriceLinesTable({ lines, showPreviousPrice = false }) {
  if (!lines || lines.length === 0) {
    return (
      <p className="px-6 py-4 text-sm text-[#64748B]">
        Bảng giá chưa có dòng dịch vụ nào.
      </p>
    );
  }

  return (
    <div className="overflow-x-auto">
      <table className="w-full text-sm">
        <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#64748B] border-y border-[#E2E8F0]">
          <tr>
            <th className="px-6 py-2.5">Mã dịch vụ</th>
            <th className="px-6 py-2.5">Tên dịch vụ</th>
            <th className="px-6 py-2.5">Đơn vị tính</th>
            <th className="px-6 py-2.5 text-right">Đơn giá</th>
            {showPreviousPrice && (
              <th className="px-6 py-2.5 text-right">Đơn giá phiên bản trước</th>
            )}
            <th className="px-6 py-2.5">Ghi chú</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-[#F1F5F9]">
          {lines.map((line) => (
            <tr key={line.serviceId} className="hover:bg-[#F8FAFC]/70">
              <td className="px-6 py-3 font-medium text-[#0F172A] tabular-nums whitespace-nowrap">
                {line.serviceCode}
              </td>
              <td className="px-6 py-3 text-[#1E293B]">{line.serviceName}</td>
              <td className="px-6 py-3 text-[#475569] whitespace-nowrap">{line.unit}</td>
              <td className="px-6 py-3 text-right font-semibold text-[#0F172A] tabular-nums whitespace-nowrap">
                {formatMoney(line.unitPrice)}
              </td>
              {showPreviousPrice && (
                <td className="px-6 py-3 text-right text-[#64748B] tabular-nums whitespace-nowrap">
                  {line.previousUnitPrice ? formatMoney(line.previousUnitPrice) : '—'}
                </td>
              )}
              <td className="px-6 py-3 text-[#64748B]">{line.note || '—'}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function CustomerPriceListDetailView({ priceListId }) {
  const navigate = useNavigate();
  const [detail, setDetail] = useState(null);
  const [versionsData, setVersionsData] = useState(null);
  const [notLinked, setNotLinked] = useState(false);
  const [notFound, setNotFound] = useState(false);
  const [error, setError] = useState('');
  const [reloadKey, setReloadKey] = useState(0);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError('');
    setNotFound(false);
    setNotLinked(false);

    async function load() {
      try {
        const [detailPayload, versionsPayload] = await Promise.all([
          getCustomerPriceListDetail(priceListId, { signal: controller.signal }),
          getCustomerPriceListVersions(priceListId, { signal: controller.signal }),
        ]);
        if (controller.signal.aborted) return;
        setDetail(detailPayload);
        setVersionsData(versionsPayload);
      } catch (err) {
        if (err.name === 'AbortError' || controller.signal.aborted) return;
        const code = err?.payload?.code;
        if (code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else if (err.status === 404 || code === 'customer_portal.price_list_not_found') {
          setNotFound(true);
        } else {
          setError(err?.message || 'Không tải được chi tiết phiên bản bảng giá.');
        }
      } finally {
        if (!controller.signal.aborted) setLoading(false);
      }
    }

    load();
    return () => controller.abort();
  }, [priceListId, reloadKey]);

  const showPreviousColumn = useMemo(
    () => Boolean(detail?.previousVersionId && detail?.lines?.some((line) => line.previousUnitPrice)),
    [detail]
  );

  const meta = getStatusMeta(detail?.status);

  return (
    <CustomerPortalLayout
      title={detail ? `Bảng giá ${detail.code} — Phiên bản v${detail.versionNumber}` : 'Chi tiết bảng giá'}
      subtitle="Thông tin đơn giá dịch vụ và lịch sử các phiên bản theo thời kỳ (chế độ chỉ đọc)."
    >
      <div className="mb-4">
        <Link
          to="/cong-khach-hang/bang-gia"
          className="inline-flex items-center gap-1.5 text-sm font-medium text-[#0F766E] hover:text-[#115E59]"
        >
          <ArrowLeft size={16} />
          Quay lại danh sách bảng giá
        </Link>
      </div>

      {notLinked && (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa xem được bảng giá. Vui lòng liên hệ Bộ phận Kinh doanh để được xác nhận liên kết."
          className="mb-4"
        />
      )}

      {notFound && (
        <Card className="max-w-xl">
          <AlertBanner
            type="error"
            title="Phiên bản bảng giá không tồn tại hoặc bạn không có quyền xem"
            message="Phiên bản này không thuộc hồ sơ khách hàng của quý khách hoặc chưa được phát hành áp dụng."
            className="mb-4"
          />
          <Button variant="secondary" icon={ArrowLeft} onClick={() => navigate('/cong-khach-hang/bang-gia')}>
            Quay lại danh sách bảng giá
          </Button>
        </Card>
      )}

      {error && (
        <Card>
          <ErrorState title="Không tải được bảng giá" message={error} onRetry={() => setReloadKey((key) => key + 1)} />
        </Card>
      )}

      {loading && (
        <Card>
          <LoadingState message="Đang tải chi tiết phiên bản bảng giá…" />
        </Card>
      )}

      {!loading && !error && !notFound && !notLinked && detail && (
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
          <div className="lg:col-span-2 space-y-4">
            {!detail.isCurrent && (
              <AlertBanner
                type="info"
                title={`Đang xem ${meta.detailLabel}`}
                message={detail.status === 'Approved'
                  ? `Phiên bản này đã được phê duyệt, thời gian hiệu lực ${formatDateRange(detail.effectiveFrom, detail.effectiveTo)}, và chưa phải là bảng giá đang áp dụng.`
                  : `Phiên bản này có hiệu lực từ ${formatDateRange(detail.effectiveFrom, detail.effectiveTo)} và không còn là bảng giá đang áp dụng hiện hành.`}
              />
            )}

            <Card
              title={`${detail.code} · Phiên bản v${detail.versionNumber}`}
              subtitle={detail.contractCode ? `Áp dụng cho Hợp đồng ${detail.contractCode}` : 'Bảng giá áp dụng chung cho Khách hàng'}
              headerAction={<Badge status={meta.badge} text={meta.detailLabel} />}
              bodyClassName="p-0"
            >
              <div className="grid grid-cols-1 gap-4 px-6 py-4 text-sm sm:grid-cols-2">
                <div>
                  <p className="text-xs text-[#64748B]">Thời gian hiệu lực</p>
                  <p className="mt-0.5 font-semibold text-[#0F172A] tabular-nums">
                    {formatDateRange(detail.effectiveFrom, detail.effectiveTo)}
                  </p>
                </div>
                <div>
                  <p className="text-xs text-[#64748B]">Hợp đồng liên kết</p>
                  <p className="mt-0.5 text-[#0F172A]">
                    {detail.contractCode ? (
                      <>
                        <span className="font-semibold">{detail.contractCode}</span>
                        {detail.contractName ? ` — ${detail.contractName}` : ''}
                      </>
                    ) : (
                      'Không gắn riêng hợp đồng'
                    )}
                  </p>
                </div>
                <div>
                  <p className="text-xs text-[#64748B]">Nhóm dịch vụ</p>
                  <p className="mt-0.5 text-[#0F172A]">{detail.serviceGroupName || 'Tất cả nhóm dịch vụ'}</p>
                </div>
                <div>
                  <p className="text-xs text-[#64748B]">Phiên bản trước đó</p>
                  <p className="mt-0.5 text-[#0F172A]">
                    {detail.previousVersionId ? (
                      <Link
                        to={`/cong-khach-hang/bang-gia/${detail.previousVersionId}`}
                        className="font-semibold text-[#0F766E] hover:underline"
                      >
                        {detail.previousVersionCode} (v{detail.previousVersionNumber})
                      </Link>
                    ) : (
                      'Phiên bản đầu tiên'
                    )}
                  </p>
                </div>
                {detail.note && (
                  <div className="sm:col-span-2">
                    <p className="text-xs text-[#64748B]">Ghi chú</p>
                    <p className="mt-0.5 text-[#334155] whitespace-pre-line">{detail.note}</p>
                  </div>
                )}
              </div>

              <PriceLinesTable lines={detail.lines} showPreviousPrice={showPreviousColumn} />
            </Card>
          </div>

          <div className="lg:col-span-1">
            <Card
              title="Lịch sử phiên bản"
              subtitle="Chọn từng phiên bản để xem đơn giá của thời kỳ tương ứng."
              headerAction={<History size={18} className="text-[#64748B]" />}
            >
              {!versionsData?.hasHistory && (
                <AlertBanner
                  type="info"
                  title="Bảng giá này chưa có lịch sử phiên bản cũ"
                  className="mb-4"
                />
              )}

              <ol className="space-y-2.5">
                {(versionsData?.versions ?? []).map((version) => {
                  const versionMeta = getStatusMeta(version.status);
                  const isSelected = version.id === detail.id;
                  return (
                    <li key={version.id}>
                      <Link
                        to={`/cong-khach-hang/bang-gia/${version.id}`}
                        className={`block rounded-lg border p-3 transition-colors ${
                          isSelected
                            ? 'border-[#0F766E] bg-[#F0FDFA]'
                            : 'border-[#E2E8F0] bg-white hover:border-[#CBD5E1] hover:bg-[#F8FAFC]'
                        }`}
                      >
                        <div className="flex items-center justify-between gap-2">
                          <span className="text-sm font-semibold text-[#0F172A]">
                            v{version.versionNumber} · {version.code}
                          </span>
                          <Badge status={versionMeta.badge} text={versionMeta.shortLabel} />
                        </div>
                        <p className="mt-1.5 flex items-center gap-1.5 text-xs text-[#475569] tabular-nums">
                          <CalendarRange size={13} className="shrink-0 text-[#64748B]" />
                          {formatDateRange(version.effectiveFrom, version.effectiveTo)}
                        </p>
                        <p className="mt-1 text-xs text-[#64748B]">
                          {version.lineCount} dịch vụ
                          {isSelected ? ' · Đang xem' : ''}
                        </p>
                      </Link>
                    </li>
                  );
                })}
              </ol>
            </Card>
          </div>
        </div>
      )}
    </CustomerPortalLayout>
  );
}

function PriceListCard({ priceList }) {
  const { isCurrent } = priceList;
  const meta = getStatusMeta(priceList.status);
  return (
    <Card
      className={isCurrent ? 'border-[#99F6E4]' : 'border-[#FDE68A]'}
      bodyClassName="p-0"
    >
      <div className={`px-6 py-4 flex flex-wrap items-start justify-between gap-4 border-b ${
        isCurrent ? 'bg-[#F0FDFA]/60 border-[#CCFBF1]' : 'bg-[#FFFBEB]/60 border-[#FDE68A]'
      }`}>
        <div className="space-y-1">
          <div className="flex flex-wrap items-center gap-2">
            <Link
              to={`/cong-khach-hang/bang-gia/${priceList.id}`}
              className="text-base font-heading font-bold text-[#0F172A] hover:text-[#0F766E]"
            >
              {priceList.code}
            </Link>
            <span className="px-2 py-0.5 rounded bg-white border border-[#CBD5E1] text-xs font-semibold text-[#334155]">
              Phiên bản v{priceList.versionNumber}
            </span>
            <Badge status={meta.badge} text={meta.detailLabel} />
          </div>
          <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-[#475569]">
            <span className="inline-flex items-center gap-1 tabular-nums">
              <CalendarRange size={13} className="text-[#0F766E]" />
              Hiệu lực: {formatDateRange(priceList.effectiveFrom, priceList.effectiveTo)}
            </span>
            <span className="inline-flex items-center gap-1">
              <FileText size={13} className="text-[#64748B]" />
              {priceList.contractCode ? `Hợp đồng ${priceList.contractCode}` : 'Áp dụng chung theo Khách hàng'}
            </span>
            {priceList.serviceGroupName && (
              <span className="inline-flex items-center gap-1">
                <Layers size={13} className="text-[#64748B]" />
                {priceList.serviceGroupName}
              </span>
            )}
          </div>
        </div>

        <div className="flex items-center gap-2">
          <Link
            to={`/cong-khach-hang/bang-gia/${priceList.id}`}
            className="inline-flex items-center gap-1.5 px-3 py-2 rounded border border-[#CBD5E1] bg-white text-xs font-semibold text-[#0F172A] hover:bg-[#F8FAFC] transition-colors"
          >
            <History size={14} className="text-[#0F766E]" />
            {priceList.hasHistory ? 'Xem lịch sử phiên bản' : 'Xem chi tiết'}
          </Link>
        </div>
      </div>

      <PriceLinesTable lines={priceList.lines} />
    </Card>
  );
}

function CustomerPriceListOverview() {
  const [allItems, setAllItems] = useState([]);
  const [items, setItems] = useState([]);
  const [contractFilter, setContractFilter] = useState('');
  const [groupFilter, setGroupFilter] = useState('');
  const [viewMode, setViewMode] = useState('all'); // 'all' | 'active' | 'upcoming' | 'history'
  const [searchText, setSearchText] = useState('');
  const [notLinked, setNotLinked] = useState(false);
  const [error, setError] = useState('');
  const [reloadKey, setReloadKey] = useState(0);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError('');

    async function load() {
      try {
        const data = await getCustomerPriceLists(
          {
            includeHistory: true,
            contractId: contractFilter,
            serviceGroupId: groupFilter,
          },
          { signal: controller.signal }
        );
        if (controller.signal.aborted) return;
        const safeData = Array.isArray(data) ? data : [];
        setItems(safeData);
        if (!contractFilter && !groupFilter) {
          setAllItems(safeData);
        }
      } catch (err) {
        if (err.name === 'AbortError' || controller.signal.aborted) return;
        setItems([]);
        if (err?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else {
          setError(err?.message || 'Không tải được danh sách bảng giá.');
        }
      } finally {
        if (!controller.signal.aborted) setLoading(false);
      }
    }

    load();
    return () => controller.abort();
  }, [contractFilter, groupFilter, reloadKey]);

  const contractOptions = useMemo(() => {
    const map = new Map();
    for (const item of allItems) {
      if (item.contractId && item.contractCode && !map.has(item.contractId)) {
        map.set(item.contractId, {
          id: item.contractId,
          label: item.contractName ? `${item.contractCode} — ${item.contractName}` : item.contractCode,
        });
      }
    }
    return Array.from(map.values());
  }, [allItems]);

  const groupOptions = useMemo(() => {
    const map = new Map();
    for (const item of allItems) {
      if (item.serviceGroupId && item.serviceGroupName && !map.has(item.serviceGroupId)) {
        map.set(item.serviceGroupId, {
          id: item.serviceGroupId,
          label: item.serviceGroupName,
        });
      }
      for (const line of item.lines ?? []) {
        if (line.serviceGroupId && line.serviceGroupName && !map.has(line.serviceGroupId)) {
          map.set(line.serviceGroupId, {
            id: line.serviceGroupId,
            label: line.serviceGroupName,
          });
        }
      }
    }
    return Array.from(map.values());
  }, [allItems]);

  const filteredItems = useMemo(() => {
    const keyword = searchText.trim().toLowerCase();
    if (!keyword) return items;
    return items.filter((item) => {
      if (item.code?.toLowerCase().includes(keyword)) return true;
      if (item.contractCode?.toLowerCase().includes(keyword)) return true;
      if (item.serviceGroupName?.toLowerCase().includes(keyword)) return true;
      return (item.lines ?? []).some(
        (line) =>
          line.serviceCode?.toLowerCase().includes(keyword)
          || line.serviceName?.toLowerCase().includes(keyword)
      );
    });
  }, [items, searchText]);

  const activeItems = useMemo(
    () => filteredItems.filter((item) => item.isCurrent),
    [filteredItems]
  );

  const upcomingItems = useMemo(
    () => filteredItems.filter((item) => item.status === 'Approved'),
    [filteredItems]
  );

  const historyItems = useMemo(
    () => filteredItems.filter((item) => !item.isCurrent && item.status !== 'Approved'),
    [filteredItems]
  );

  const hasActiveFilters = Boolean(contractFilter || groupFilter || searchText.trim());

  return (
    <CustomerPortalLayout
      title="Bảng giá dịch vụ"
      subtitle="Tra cứu bảng giá đang áp dụng, chờ áp dụng và lịch sử phiên bản giá theo từng thời kỳ."
    >
      {notLinked && (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa xem được bảng giá. Vui lòng liên hệ Bộ phận Kinh doanh để được xác nhận liên kết."
          className="mb-4"
        />
      )}

      {!notLinked && (
        <>
          <Card className="mb-6">
            <div className="grid grid-cols-1 gap-3 md:grid-cols-4">
              <div className="md:col-span-2">
                <label className="block text-xs font-medium text-[#64748B] mb-1">
                  Tìm theo mã bảng giá hoặc dịch vụ
                </label>
                <div className="relative">
                  <Search size={15} className="absolute left-3 top-1/2 -translate-y-1/2 text-[#94A3B8]" />
                  <input
                    type="text"
                    value={searchText}
                    onChange={(event) => setSearchText(event.target.value)}
                    placeholder="Nhập mã BG, mã hoặc tên dịch vụ..."
                    className="w-full h-10 pl-9 pr-3 border border-[#CBD5E1] rounded bg-white text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20 focus:border-[#0F766E]"
                  />
                </div>
              </div>

              <div>
                <label className="block text-xs font-medium text-[#64748B] mb-1">
                  Hợp đồng
                </label>
                <select
                  value={contractFilter}
                  onChange={(event) => setContractFilter(event.target.value)}
                  className="w-full h-10 px-3 border border-[#CBD5E1] rounded bg-white text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20 focus:border-[#0F766E]"
                >
                  <option value="">Tất cả hợp đồng</option>
                  {contractOptions.map((option) => (
                    <option key={option.id} value={option.id}>
                      {option.label}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label className="block text-xs font-medium text-[#64748B] mb-1">
                  Nhóm dịch vụ
                </label>
                <select
                  value={groupFilter}
                  onChange={(event) => setGroupFilter(event.target.value)}
                  className="w-full h-10 px-3 border border-[#CBD5E1] rounded bg-white text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]/20 focus:border-[#0F766E]"
                >
                  <option value="">Tất cả nhóm dịch vụ</option>
                  {groupOptions.map((option) => (
                    <option key={option.id} value={option.id}>
                      {option.label}
                    </option>
                  ))}
                </select>
              </div>
            </div>

            <div className="mt-4 flex flex-wrap items-center justify-between gap-3 pt-3 border-t border-[#F1F5F9]">
              <div className="inline-flex items-center gap-1 rounded-lg bg-[#F1F5F9] p-1 text-xs font-medium">
                <button
                  type="button"
                  onClick={() => setViewMode('all')}
                  className={`px-3 py-1.5 rounded-md transition-colors ${
                    viewMode === 'all' ? 'bg-white text-[#0F172A] shadow-xs font-semibold' : 'text-[#475569] hover:text-[#0F172A]'
                  }`}
                >
                  Tất cả ({filteredItems.length})
                </button>
                <button
                  type="button"
                  onClick={() => setViewMode('active')}
                  className={`px-3 py-1.5 rounded-md transition-colors ${
                    viewMode === 'active' ? 'bg-white text-[#15803D] shadow-xs font-semibold' : 'text-[#475569] hover:text-[#0F172A]'
                  }`}
                >
                  Đang áp dụng ({activeItems.length})
                </button>
                <button
                  type="button"
                  onClick={() => setViewMode('upcoming')}
                  className={`px-3 py-1.5 rounded-md transition-colors ${
                    viewMode === 'upcoming' ? 'bg-white text-[#B45309] shadow-xs font-semibold' : 'text-[#475569] hover:text-[#0F172A]'
                  }`}
                >
                  Chờ áp dụng ({upcomingItems.length})
                </button>
                <button
                  type="button"
                  onClick={() => setViewMode('history')}
                  className={`px-3 py-1.5 rounded-md transition-colors ${
                    viewMode === 'history' ? 'bg-white text-[#475569] shadow-xs font-semibold' : 'text-[#475569] hover:text-[#0F172A]'
                  }`}
                >
                  Lịch sử phiên bản cũ ({historyItems.length})
                </button>
              </div>

              {hasActiveFilters && (
                <button
                  type="button"
                  onClick={() => {
                    setContractFilter('');
                    setGroupFilter('');
                    setSearchText('');
                  }}
                  className="text-xs font-semibold text-[#0F766E] hover:underline"
                >
                  Xóa bộ lọc
                </button>
              )}
            </div>
          </Card>

          {loading ? (
            <Card>
              <LoadingState message="Đang tải danh sách bảng giá…" />
            </Card>
          ) : error ? (
            <Card>
              <ErrorState title="Không tải được danh sách bảng giá" message={error} onRetry={() => setReloadKey((key) => key + 1)} />
            </Card>
          ) : filteredItems.length === 0 ? (
            <Card>
              <EmptyState
                icon={Tags}
                title={hasActiveFilters
                  ? 'Không tìm thấy bảng giá phù hợp với bộ lọc'
                  : 'Chưa có bảng giá áp dụng cho quý khách'}
                hint={hasActiveFilters
                  ? 'Hãy thử đổi điều kiện lọc hoặc xóa từ khóa tìm kiếm.'
                  : 'Khi bảng giá dịch vụ của quý khách được phê duyệt, thông tin sẽ hiển thị tại đây.'}
              />
            </Card>
          ) : (
            <div className="space-y-8">
              {(viewMode === 'all' || viewMode === 'active') && (
                <section className="space-y-4">
                  <div className="flex items-center justify-between">
                    <h2 className="text-base font-heading font-semibold text-[#0F172A] flex items-center gap-2">
                      <Tags size={18} className="text-[#0F766E]" />
                      Bảng giá đang áp dụng
                    </h2>
                    <span className="text-xs text-[#64748B]">{activeItems.length} bảng giá</span>
                  </div>

                  {activeItems.length === 0 ? (
                    <Card>
                      <p className="text-sm text-[#64748B]">
                        Hiện chưa có bảng giá nào đang áp dụng cho lựa chọn này.
                      </p>
                    </Card>
                  ) : (
                    activeItems.map((priceList) => (
                      <PriceListCard key={priceList.id} priceList={priceList} />
                    ))
                  )}
                </section>
              )}

              {(viewMode === 'upcoming' || (viewMode === 'all' && upcomingItems.length > 0)) && (
                <section className="space-y-4">
                  <div className="flex items-center justify-between">
                    <h2 className="text-base font-heading font-semibold text-[#0F172A] flex items-center gap-2">
                      <CalendarRange size={18} className="text-[#B45309]" />
                      Bảng giá đã duyệt, chờ áp dụng
                    </h2>
                    <span className="text-xs text-[#64748B]">{upcomingItems.length} bảng giá</span>
                  </div>

                  {upcomingItems.length === 0 ? (
                    <Card>
                      <p className="text-sm text-[#64748B]">
                        Hiện không có bảng giá nào chờ áp dụng.
                      </p>
                    </Card>
                  ) : (
                    upcomingItems.map((priceList) => (
                      <PriceListCard key={priceList.id} priceList={priceList} />
                    ))
                  )}
                </section>
              )}

              {(viewMode === 'all' || viewMode === 'history') && (
                <section className="space-y-4">
                  <div className="flex items-center justify-between">
                    <h2 className="text-base font-heading font-semibold text-[#0F172A] flex items-center gap-2">
                      <Clock size={18} className="text-[#64748B]" />
                      Lịch sử phiên bản cũ
                    </h2>
                    <span className="text-xs text-[#64748B]">{historyItems.length} phiên bản cũ</span>
                  </div>

                  {historyItems.length === 0 ? (
                    <Card>
                      <p className="text-sm text-[#64748B]">
                        Chưa có lịch sử phiên bản cũ (bị thay thế hoặc hết hiệu lực).
                      </p>
                    </Card>
                  ) : (
                    <Card bodyClassName="p-0">
                      <div className="overflow-x-auto">
                        <table className="w-full text-sm">
                          <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#64748B] border-b border-[#E2E8F0]">
                            <tr>
                              <th className="px-6 py-3">Mã bảng giá</th>
                              <th className="px-6 py-3">Phiên bản</th>
                              <th className="px-6 py-3">Phạm vi</th>
                              <th className="px-6 py-3">Thời gian hiệu lực</th>
                              <th className="px-6 py-3">Trạng thái</th>
                              <th className="px-6 py-3 text-right">Thao tác</th>
                            </tr>
                          </thead>
                          <tbody className="divide-y divide-[#F1F5F9]">
                            {historyItems.map((priceList) => {
                              const meta = getStatusMeta(priceList.status);
                              return (
                                <tr key={priceList.id} className="hover:bg-[#F8FAFC]">
                                  <td className="px-6 py-3 font-semibold text-[#0F172A] whitespace-nowrap">
                                    {priceList.code}
                                  </td>
                                  <td className="px-6 py-3 text-[#475569] whitespace-nowrap">
                                    v{priceList.versionNumber}
                                  </td>
                                  <td className="px-6 py-3 text-[#475569]">
                                    <div>{priceList.contractCode || 'Áp dụng chung'}</div>
                                    {priceList.serviceGroupName && (
                                      <div className="text-xs text-[#64748B]">{priceList.serviceGroupName}</div>
                                    )}
                                  </td>
                                  <td className="px-6 py-3 text-[#475569] tabular-nums whitespace-nowrap">
                                    {formatDateRange(priceList.effectiveFrom, priceList.effectiveTo)}
                                  </td>
                                  <td className="px-6 py-3 whitespace-nowrap">
                                    <Badge status={meta.badge} text={meta.detailLabel} />
                                  </td>
                                  <td className="px-6 py-3 text-right whitespace-nowrap">
                                    <Link
                                      to={`/cong-khach-hang/bang-gia/${priceList.id}`}
                                      className="text-xs font-semibold text-[#0F766E] hover:underline"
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
                  )}
                </section>
              )}
            </div>
          )}
        </>
      )}
    </CustomerPortalLayout>
  );
}

export default function CustomerPriceListsPage() {
  const { priceListId } = useParams();
  const location = useLocation();

  if (!isCustomerAuthenticated()) {
    const redirect = encodeURIComponent(`${location.pathname}${location.search}`);
    return <Navigate to={`/cong-khach-hang/dang-nhap?redirect=${redirect}`} replace />;
  }

  if (priceListId) {
    return <CustomerPriceListDetailView key={priceListId} priceListId={priceListId} />;
  }

  return <CustomerPriceListOverview />;
}
