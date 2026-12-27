import React, { useEffect, useMemo, useState } from 'react';
import { Link, Navigate, useLocation, useNavigate, useParams, useSearchParams } from 'react-router';
import {
  ArrowLeft,
  ArrowRight,
  Download,
  FileSignature,
  FileText,
  Lock,
  Receipt,
} from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import AlertBanner from '../../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../../components/ui/ListState';
import { showToast } from '../../services/feedback';
import Badge from '../../components/ui/Badge';
import Button from '../../components/ui/Button';
import Card from '../../components/ui/Card';
import {
  downloadCustomerPaymentSheetAttachment,
  getCustomerContracts,
  getCustomerPaymentSheetDetail,
  getCustomerPaymentSheets,
  isCustomerAuthenticated,
} from '../../services/customerApi';
import {
  formatCurrencyAmount,
  formatQuantity,
  formatTaxRatePercent,
  formatUtcDateRange,
  getPaymentSheetStatusSummary,
} from '../../services/customerPortalBilling';

const STATUS_FILTER_OPTIONS = [
  { value: '', label: 'Tất cả trạng thái' },
  { value: 'WaitingCustomer', label: 'Chờ khách hàng đối soát' },
  { value: 'CustomerAgreed', label: 'Khách hàng đã đồng ý' },
  { value: 'CustomerDisputed', label: 'Khách hàng báo sai' },
  { value: 'PendingApproval', label: 'Chờ phê duyệt' },
  { value: 'Approved', label: 'Đã duyệt' },
  { value: 'Signing', label: 'Đang ký điện tử' },
  { value: 'SigningComplete', label: 'Ký hoàn tất' },
  { value: 'Published', label: 'Đã phát hành' },
  { value: 'Expired', label: 'Hết hiệu lực' },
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

export default function CustomerPaymentSheetsPage() {
  const { paymentSheetId } = useParams();
  const navigate = useNavigate();
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();

  const contractId = searchParams.get('contractId') ?? '';
  const status = searchParams.get('status') ?? '';

  const [listData, setListData] = useState({ items: [], totalCount: 0 });
  const [contracts, setContracts] = useState([]);
  const [detail, setDetail] = useState(null);
  const [loading, setLoading] = useState(true);
  const [notLinked, setNotLinked] = useState(false);
  const [error, setError] = useState('');
  const [reloadKey, setReloadKey] = useState(0);
  const [downloadingId, setDownloadingId] = useState('');

  const updateFilter = (key, value) => {
    const next = new URLSearchParams(searchParams);
    if (value) {
      next.set(key, value);
    } else {
      next.delete(key);
    }
    setSearchParams(next);
  };

  useEffect(() => {
    if (!isCustomerAuthenticated() || paymentSheetId) return;
    let cancelled = false;

    async function loadContracts() {
      try {
        const res = await getCustomerContracts();
        if (!cancelled && Array.isArray(res)) {
          setContracts(res);
        }
      } catch {
        // Lỗi chính xử lý ở hàm load()
      }
    }

    loadContracts();
    return () => {
      cancelled = true;
    };
  }, [paymentSheetId]);

  useEffect(() => {
    if (!isCustomerAuthenticated()) return;
    let cancelled = false;

    async function load() {
      setLoading(true);
      setError('');
      setNotLinked(false);
      setDetail(null);

      try {
        if (paymentSheetId) {
          const response = await getCustomerPaymentSheetDetail(paymentSheetId);
          if (cancelled) return;
          setDetail(response);
        } else {
          const response = await getCustomerPaymentSheets({ contractId, status });
          if (cancelled) return;
          setListData(response ?? { items: [], totalCount: 0 });
        }
      } catch (loadError) {
        if (cancelled) return;
        setDetail(null);
        if (loadError?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else {
          setError(loadError?.message ?? 'Không tải được dữ liệu bảng thanh toán.');
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    }

    load();
    return () => {
      cancelled = true;
    };
  }, [paymentSheetId, contractId, status, reloadKey]);

  const contractOptions = useMemo(() => {
    const map = new Map();
    for (const c of contracts) {
      map.set(c.id, { id: c.id, code: c.code, name: c.name });
    }
    for (const item of listData.items ?? []) {
      if (!map.has(item.contractId)) {
        map.set(item.contractId, { id: item.contractId, code: item.contractCode, name: item.contractCode });
      }
    }
    return Array.from(map.values()).sort((a, b) => a.code.localeCompare(b.code));
  }, [contracts, listData.items]);

  if (!isCustomerAuthenticated()) {
    return <Navigate to="/cong-khach-hang/dang-nhap" replace />;
  }

  const handleDownloadAttachment = async (attachment) => {
    setDownloadingId(attachment.id);
    try {
      const result = await downloadCustomerPaymentSheetAttachment(paymentSheetId, attachment.id);
      if (result?.blob) {
        triggerBlobDownload(result.blob, attachment.fileName);
      }
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể tải tài liệu bảng thanh toán', message: err?.message });
    } finally {
      setDownloadingId('');
    }
  };

  const renderDetailView = () => {
    if (loading) {
      return (
        <Card>
          <LoadingState message="Đang tải chi tiết bảng thanh toán…" />
        </Card>
      );
    }

    if (error) {
      return (
        <Card>
          <ErrorState title="Không tải được bảng thanh toán" message={error} onRetry={() => setReloadKey((key) => key + 1)} />
        </Card>
      );
    }

    if (!detail) {
      return (
        <Card>
          <p className="text-sm text-[#475569]">Không tìm thấy bảng thanh toán phù hợp hoặc bản này không khả dụng.</p>
          <div className="mt-4">
            <Button variant="secondary" onClick={() => navigate(`/cong-khach-hang/bang-thanh-toan${location.search}`)}>
              <ArrowLeft size={15} className="mr-1.5" />
              Quay lại danh sách bảng thanh toán
            </Button>
          </div>
        </Card>
      );
    }

    const summary = getPaymentSheetStatusSummary(detail);
    const allowedActions = detail.allowedActions ?? [];
    const canSign = allowedActions.includes('Sign') && Boolean(detail.esignSessionSummary?.sessionId);
    const showAdjustmentGuidance = allowedActions.includes('RequestAdjustment');

    return (
      <div className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Button
            variant="secondary"
            onClick={() => navigate(`/cong-khach-hang/bang-thanh-toan${location.search}`)}
          >
            <ArrowLeft size={15} className="mr-1.5" />
            Quay lại danh sách bảng thanh toán
          </Button>

          {canSign && (
            <Link
              to={`/cong-khach-hang/ky-dien-tu/${detail.esignSessionSummary.sessionId}`}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded bg-[#0F766E] text-white text-sm font-semibold hover:bg-[#115E59] transition-colors"
            >
              <FileSignature size={15} />
              Ký điện tử bảng thanh toán
            </Link>
          )}
        </div>

        {!summary.isEffective && (
          <AlertBanner
            type="warning"
            title={
              detail.status === 'Expired'
                ? 'Bảng thanh toán này đã hết hiệu lực'
                : 'Bảng thanh toán đang chờ Bộ phận Kế toán cập nhật'
            }
            message={
              detail.status === 'Expired'
                ? 'Bản thanh toán gốc đã được thay thế bởi Hồ sơ điều chỉnh mới và không còn dùng để đối chiếu hay tải bản hiệu lực.'
                : 'Quý khách đã báo sai lệch cho bảng thanh toán này. Bản cũ tạm không cung cấp để tải xuống trong thời gian Kế toán xử lý.'
            }
          >
            {detail.adjustmentPaymentSheet && (
              <div className="mt-2">
                <Link
                  to={`/cong-khach-hang/bang-thanh-toan/${detail.adjustmentPaymentSheet.id}`}
                  className="inline-flex items-center gap-1 text-xs font-semibold text-[#0F766E] hover:underline"
                >
                  Mở Hồ sơ điều chỉnh {detail.adjustmentPaymentSheet.code}
                  <ArrowRight size={13} />
                </Link>
              </div>
            )}
          </AlertBanner>
        )}

        {showAdjustmentGuidance && (
          <AlertBanner
            type="info"
            title="Chế độ chỉ đọc đối với Bảng thanh toán đã duyệt / đã ký"
            message="Bảng thanh toán đã được phê duyệt hoặc ký điện tử không thể chỉnh sửa trực tiếp. Nếu Quý khách phát hiện sai lệch, vui lòng liên hệ Bộ phận Kế toán để lập Hồ sơ điều chỉnh theo quy trình."
          />
        )}

        {/* Condensed Metric Strip (DESIGN.md) */}
        <div className="bg-white border border-[#E2E8F0] rounded-lg grid grid-cols-1 sm:grid-cols-3 divide-y sm:divide-y-0 sm:divide-x divide-[#E2E8F0]">
          <div className="p-4">
            <p className="text-xs font-semibold text-[#64748B]">Tiền trước thuế</p>
            <p className="mt-1 text-xl font-heading font-semibold text-[#0F172A] tabular-nums">
              {formatCurrencyAmount(detail.subtotal)}{' '}
              <span className="text-xs font-medium text-[#64748B]">VND</span>
            </p>
          </div>
          <div className="p-4">
            <p className="text-xs font-semibold text-[#64748B]">Tổng thuế</p>
            <p className="mt-1 text-xl font-heading font-semibold text-[#0F172A] tabular-nums">
              {formatCurrencyAmount(detail.totalTax)}{' '}
              <span className="text-xs font-medium text-[#64748B]">VND</span>
            </p>
          </div>
          <div className="p-4 bg-[#F0FDFA]/40">
            <p className="text-xs font-semibold text-[#0F766E]">Tổng tiền thanh toán</p>
            <p className="mt-1 text-xl font-heading font-bold text-[#0F766E] tabular-nums">
              {formatCurrencyAmount(detail.grandTotal)}{' '}
              <span className="text-xs font-medium text-[#475569]">VND</span>
            </p>
          </div>
        </div>

        <Card
          title={
            <span className="inline-flex items-center gap-2">
              <span>{detail.code}</span>
              {detail.isAdjustment && <Badge status="warning" text="Hồ sơ điều chỉnh" />}
            </span>
          }
          subtitle={`Hợp đồng ${detail.contractCode} — ${detail.contractName}`}
          headerAction={
            <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[#64748B]">
              <Lock size={13} />
              Chỉ đọc
            </span>
          }
        >
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4 text-sm">
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-[#64748B]">Kỳ thanh toán</p>
              <p className="mt-1 font-medium text-[#0F172A]">{detail.periodName}</p>
              <p className="text-xs text-[#64748B] tabular-nums">
                {formatUtcDateRange(detail.periodStart, detail.periodEnd)}
              </p>
            </div>

            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-[#64748B]">Đối soát khách hàng</p>
              <div className="mt-1.5">
                <Badge status={summary.reconciliation.badge} text={summary.reconciliation.label} />
              </div>
            </div>

            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-[#64748B]">Phê duyệt nội bộ</p>
              <div className="mt-1.5">
                <Badge status={summary.approval.badge} text={summary.approval.label} />
              </div>
            </div>

            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-[#64748B]">Ký điện tử</p>
              <div className="mt-1.5">
                <Badge status={summary.esign.badge} text={summary.esign.label} />
              </div>
              {detail.esignSessionSummary?.currentRoundOrder && (
                <p className="text-xs text-[#64748B] mt-1">
                  Lượt {detail.esignSessionSummary.currentRoundOrder}:{' '}
                  {detail.esignSessionSummary.currentRoundParty === 'Customer' ? 'Khách hàng' : 'Ban Giám đốc'}
                  {detail.esignSessionSummary.currentRoundSignerName
                    ? ` (${detail.esignSessionSummary.currentRoundSignerName})`
                    : ''}
                </p>
              )}
            </div>
          </div>

          {detail.originalPaymentSheet && (
            <div className="mt-4 pt-3 border-t border-[#E2E8F0] text-xs text-[#475569]">
              Điều chỉnh cho Bảng thanh toán gốc:{' '}
              <Link
                to={`/cong-khach-hang/bang-thanh-toan/${detail.originalPaymentSheet.id}`}
                className="font-semibold text-[#0F766E] hover:underline"
              >
                {detail.originalPaymentSheet.code}
              </Link>
            </div>
          )}
        </Card>

        <Card
          title="Chi tiết Dòng thanh toán"
          subtitle="Đơn giá và thuế suất được lưu cố định tại thời điểm lập bảng thanh toán."
          bodyClassName="p-0"
        >
          {detail.lines.length === 0 ? (
            <p className="p-6 text-sm text-[#475569]">Bảng thanh toán này không có dòng dịch vụ nào.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569] border-b border-[#CBD5E1]">
                  <tr>
                    <th className="px-5 py-3">Dịch vụ</th>
                    <th className="px-5 py-3">Bảng giá áp dụng</th>
                    <th className="px-5 py-3">ĐVT</th>
                    <th className="px-5 py-3 text-right">Sản lượng tính phí</th>
                    <th className="px-5 py-3 text-right">Đơn giá tại thời điểm tính</th>
                    <th className="px-5 py-3 text-right">Thành tiền</th>
                    <th className="px-5 py-3 text-right">Thuế suất</th>
                    <th className="px-5 py-3 text-right">Tiền thuế</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#F1F5F9]">
                  {detail.lines.map((line) => (
                    <tr key={line.id} className="hover:bg-[#F8FAFC]">
                      <td className="px-5 py-3">
                        <p className="font-medium text-[#0F172A]">{line.serviceName}</p>
                        <p className="text-xs text-[#64748B]">{line.serviceCode}</p>
                      </td>
                      <td className="px-5 py-3 text-[#475569] whitespace-nowrap">
                        <span className="font-medium text-[#0F172A]">{line.priceListCode}</span>{' '}
                        <span className="text-xs text-[#64748B]">v{line.priceListVersion}</span>
                      </td>
                      <td className="px-5 py-3 text-[#475569]">{line.unit}</td>
                      <td className="px-5 py-3 text-right tabular-nums text-[#0F172A]">
                        {formatQuantity(line.quantity)}
                        {line.previousQuantity != null && (
                          <p className="text-xs text-[#64748B]">Trước: {formatQuantity(line.previousQuantity)}</p>
                        )}
                      </td>
                      <td className="px-5 py-3 text-right tabular-nums text-[#0F172A]">
                        {formatCurrencyAmount(line.unitPrice)}
                        {line.previousUnitPrice != null && line.previousUnitPrice !== line.unitPrice && (
                          <p className="text-xs text-[#64748B]">Trước: {formatCurrencyAmount(line.previousUnitPrice)}</p>
                        )}
                      </td>
                      <td className="px-5 py-3 text-right tabular-nums font-semibold text-[#0F172A]">
                        {formatCurrencyAmount(line.lineTotal)}
                      </td>
                      <td className="px-5 py-3 text-right tabular-nums text-[#475569]">
                        {formatTaxRatePercent(line.taxRate)}
                      </td>
                      <td className="px-5 py-3 text-right tabular-nums text-[#0F172A]">
                        {formatCurrencyAmount(line.taxAmount)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        {summary.isEffective && (
          <Card title="Tài liệu đính kèm được phép xem" subtitle="Chỉ hiển thị tài liệu dành cho Khách hàng và bản PDF ký điện tử.">
            {detail.attachments && detail.attachments.length > 0 ? (
              <div className="flex flex-wrap gap-2">
                {detail.attachments.map((att) => (
                  <Button
                    key={att.id}
                    variant="secondary"
                    disabled={downloadingId === att.id}
                    onClick={() => handleDownloadAttachment(att)}
                  >
                    <FileText size={14} className="mr-1.5 text-[#0F766E]" />
                    <span>{att.fileName}</span>
                    <Download size={14} className="ml-2" />
                  </Button>
                ))}
              </div>
            ) : (
              <p className="text-sm text-[#64748B]">Chưa có tài liệu đính kèm nào cho bảng thanh toán này.</p>
            )}
          </Card>
        )}
      </div>
    );
  };

  const renderListView = () => (
    <div className="space-y-4">
      <Card title="Bộ lọc Bảng thanh toán" subtitle="Tra cứu theo Hợp đồng hoặc trạng thái xử lý.">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
          <div>
            <label htmlFor="pay-filter-contract" className="block text-xs font-semibold text-[#475569] mb-1">
              Hợp đồng
            </label>
            <select
              id="pay-filter-contract"
              value={contractId}
              onChange={(e) => updateFilter('contractId', e.target.value)}
              className="w-full h-9 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
            >
              <option value="">Tất cả hợp đồng</option>
              {contractOptions.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.code}{c.name && c.name !== c.code ? ` — ${c.name}` : ''}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label htmlFor="pay-filter-status" className="block text-xs font-semibold text-[#475569] mb-1">
              Trạng thái
            </label>
            <select
              id="pay-filter-status"
              value={status}
              onChange={(e) => updateFilter('status', e.target.value)}
              className="w-full h-9 rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] focus:outline-none focus:border-[#0284C7]"
            >
              {STATUS_FILTER_OPTIONS.map((opt) => (
                <option key={opt.value} value={opt.value}>
                  {opt.label}
                </option>
              ))}
            </select>
          </div>

          {(contractId || status) && (
            <div className="flex items-end">
              <Button variant="secondary" onClick={() => setSearchParams(new URLSearchParams())}>
                Xóa bộ lọc
              </Button>
            </div>
          )}
        </div>
      </Card>

      <Card
        title="Danh sách Bảng thanh toán"
        subtitle={`Hiển thị ${listData.totalCount} bảng thanh toán thuộc doanh nghiệp của Quý khách.`}
        bodyClassName="p-0"
      >
        {loading ? (
          <LoadingState message="Đang tải danh sách bảng thanh toán…" />
        ) : error ? (
          <ErrorState title="Không tải được danh sách bảng thanh toán" message={error} onRetry={() => setReloadKey((key) => key + 1)} />
        ) : listData.items.length === 0 ? (
          <EmptyState icon={Receipt} title="Quý khách chưa có bảng thanh toán nào." />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569] border-b border-[#CBD5E1]">
                <tr>
                  <th className="px-5 py-3">Mã bảng thanh toán</th>
                  <th className="px-5 py-3">Hợp đồng &amp; Kỳ</th>
                  <th className="px-5 py-3 text-right">Tổng tiền (VND)</th>
                  <th className="px-5 py-3">Đối soát</th>
                  <th className="px-5 py-3">Phê duyệt</th>
                  <th className="px-5 py-3">Ký điện tử</th>
                  <th className="px-5 py-3 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#F1F5F9]">
                {listData.items.map((item) => {
                  const summary = getPaymentSheetStatusSummary(item);
                  return (
                    <tr key={item.id} className="hover:bg-[#F8FAFC]">
                      <td className="px-5 py-3.5 whitespace-nowrap">
                        <Link
                          to={`/cong-khach-hang/bang-thanh-toan/${item.id}${location.search}`}
                          className="font-semibold text-[#0F766E] hover:underline"
                        >
                          {item.code}
                        </Link>
                        {item.isAdjustment && (
                          <div className="mt-1">
                            <Badge status="warning" text="Điều chỉnh" />
                          </div>
                        )}
                      </td>
                      <td className="px-5 py-3.5">
                        <p className="font-medium text-[#0F172A]">{item.contractCode}</p>
                        <p className="text-xs text-[#64748B]">
                          {item.periodName} ({formatUtcDateRange(item.periodStart, item.periodEnd)})
                        </p>
                      </td>
                      <td className="px-5 py-3.5 text-right tabular-nums font-semibold text-[#0F172A]">
                        {formatCurrencyAmount(item.grandTotal)}
                      </td>
                      <td className="px-5 py-3.5 whitespace-nowrap">
                        <Badge status={summary.reconciliation.badge} text={summary.reconciliation.label} />
                      </td>
                      <td className="px-5 py-3.5 whitespace-nowrap">
                        <Badge status={summary.approval.badge} text={summary.approval.label} />
                      </td>
                      <td className="px-5 py-3.5 whitespace-nowrap">
                        <Badge status={summary.esign.badge} text={summary.esign.label} />
                      </td>
                      <td className="px-5 py-3.5 text-right whitespace-nowrap">
                        <Link
                          to={`/cong-khach-hang/bang-thanh-toan/${item.id}${location.search}`}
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

  return (
    <CustomerPortalLayout
      title={paymentSheetId ? 'Chi tiết Bảng thanh toán' : 'Bảng thanh toán'}
      subtitle="Kiểm tra chi tiết dòng dịch vụ, sản lượng tính phí, đơn giá tại thời điểm tính, thuế, tổng tiền và tiến độ đối soát, phê duyệt, ký điện tử."
    >
      {notLinked ? (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa thể xem bảng thanh toán. Vui lòng liên hệ Bộ phận Kinh doanh để xác nhận liên kết tài khoản."
        />
      ) : paymentSheetId ? (
        renderDetailView()
      ) : (
        renderListView()
      )}
    </CustomerPortalLayout>
  );
}
