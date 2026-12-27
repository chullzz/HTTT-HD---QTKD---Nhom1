import { formatDate } from '../../services/dateFormatting';
import React, { useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router';
import { ArrowRight, BadgeCheck, Building2, FileText, Inbox, PackageCheck, Receipt, Wallet } from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import Card from '../../components/ui/Card';
import AlertBanner from '../../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../../components/ui/ListState';
import {
  customerFetch,
  getCustomerAccount,
  isCustomerAuthenticated,
} from '../../services/customerApi';

const STATUS_LABELS = {
  PendingVerification: 'Chờ xác thực',
  Active: 'Hoạt động',
  Locked: 'Bị khóa',
};

const CONTRACT_STATUS_LABELS = {
  Active: 'Hiệu lực',
  Approved: 'Đã duyệt',
  Expired: 'Hết hạn',
};


export default function CustomerDashboardPage() {
  const [account, setAccount] = useState(getCustomerAccount());
  const [contracts, setContracts] = useState(null);
  const [priceLists, setPriceLists] = useState(null);
  const [pendingCount, setPendingCount] = useState(null);
  const [notLinked, setNotLinked] = useState(false);
  const [error, setError] = useState('');
  const [listErrors, setListErrors] = useState({});
  const [reloadKey, setReloadKey] = useState(0);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    if (!isCustomerAuthenticated()) return;

    let cancelled = false;
    setLoading(true);
    setError('');
    setListErrors({});

    async function load() {
      try {
        const me = await customerFetch('/api/v1/customer-portal/me');
        if (cancelled || !me) return;
        setAccount(me);

        const [contractResult, priceListResult, pendingResult] = await Promise.allSettled([
          customerFetch('/api/v1/customer-portal/contracts'),
          customerFetch('/api/v1/customer-portal/price-lists'),
          customerFetch('/api/v1/customer-portal/pending-documents'),
        ]);
        if (cancelled) return;

        const loadErrors = {};

        if (contractResult.status === 'fulfilled') {
          setContracts(contractResult.value ?? []);
        } else if (contractResult.reason?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else {
          loadErrors.contracts = contractResult.reason?.message;
        }

        if (priceListResult.status === 'fulfilled') {
          setPriceLists(priceListResult.value ?? []);
        } else if (priceListResult.reason?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else {
          loadErrors.priceLists = priceListResult.reason?.message;
        }

        if (pendingResult.status === 'fulfilled') {
          setPendingCount(pendingResult.value?.totalCount ?? 0);
        } else if (pendingResult.reason?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        }

        setListErrors(loadErrors);
      } catch (loadError) {
        if (!cancelled) {
          setError(loadError?.message ?? 'Không tải được thông tin tài khoản.');
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    }

    load();
    return () => {
      cancelled = true;
    };
  }, [reloadKey]);

  const retry = () => setReloadKey((key) => key + 1);

  if (!isCustomerAuthenticated()) {
    return <Navigate to="/cong-khach-hang/dang-nhap" replace />;
  }

  return (
    <CustomerPortalLayout
      title="Trang của tôi"
      subtitle="Thông tin tài khoản và dữ liệu của Khách hàng đã liên kết."
    >
      {error && <AlertBanner type="error" title={error} className="mb-4" />}

      {notLinked && (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa xem được hợp đồng và bảng giá. Vui lòng liên hệ Bộ phận Kinh doanh để được xác nhận liên kết."
          className="mb-4"
        />
      )}

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-1" title="Tài khoản khách hàng" subtitle="Thông tin đăng ký">
          {loading && !account ? (
            <LoadingState />
          ) : (
            <dl className="space-y-3 text-sm">
              <div>
                <dt className="text-xs text-[#64748B]">Tên công ty</dt>
                <dd className="font-semibold text-[#0F172A]">{account?.companyName ?? '—'}</dd>
              </div>
              <div>
                <dt className="text-xs text-[#64748B]">Mã số thuế</dt>
                <dd className="text-[#0F172A] tabular-nums">{account?.taxCode ?? '—'}</dd>
              </div>
              <div>
                <dt className="text-xs text-[#64748B]">Người liên hệ</dt>
                <dd className="text-[#0F172A]">{account?.contactName ?? '—'}</dd>
              </div>
              <div>
                <dt className="text-xs text-[#64748B]">Email</dt>
                <dd className="text-[#0F172A]">{account?.email ?? '—'}</dd>
              </div>
              <div>
                <dt className="text-xs text-[#64748B]">Trạng thái</dt>
                <dd className="inline-flex items-center gap-1.5 font-semibold text-[#15803D]">
                  <BadgeCheck size={15} />
                  {STATUS_LABELS[account?.status] ?? account?.status}
                </dd>
              </div>
              <div>
                <dt className="text-xs text-[#64748B]">Khách hàng liên kết</dt>
                <dd className="text-[#0F172A]">
                  {account?.customerName ? (
                    <>
                      {account.customerName}{' '}
                      <span className="text-[#64748B]">({account.customerCode})</span>
                    </>
                  ) : (
                    <span className="text-[#B45309]">Chưa liên kết</span>
                  )}
                </dd>
              </div>
            </dl>
          )}
        </Card>

        <div className="lg:col-span-2 space-y-4">
          {!notLinked && (
            <Card
              title="Hồ sơ chờ xử lý"
              subtitle="Hợp đồng, Phụ lục, Bản kê sản lượng và Bảng thanh toán đang chờ quý khách xác nhận hoặc phản hồi."
              headerAction={
                <Link
                  to="/cong-khach-hang/ho-so-cho-xu-ly"
                  className="inline-flex items-center gap-1 text-xs font-semibold text-[#0F766E] hover:text-[#115E59]"
                >
                  Mở danh sách
                  <ArrowRight size={14} />
                </Link>
              }
            >
              <div className="flex flex-wrap items-center justify-between gap-3 text-sm">
                <div className="flex items-center gap-2.5 text-[#334155]">
                  <Inbox size={18} className="text-[#0F766E]" />
                  {loading ? (
                    <span>Đang kiểm tra hồ sơ chờ xử lý...</span>
                  ) : pendingCount === null ? (
                    <span>Chưa kiểm tra được hồ sơ chờ xử lý.</span>
                  ) : pendingCount > 0 ? (
                    <span>
                      Quý khách có <strong className="text-[#0F766E]">{pendingCount}</strong> hồ sơ đang chờ xử lý.
                    </span>
                  ) : (
                    <span>Hiện không có hồ sơ nào đang chờ quý khách xử lý.</span>
                  )}
                </div>
                <Link
                  to="/cong-khach-hang/ho-so-cho-xu-ly"
                  className="inline-flex items-center gap-1.5 rounded bg-[#0F766E] px-3 py-1.5 text-xs font-semibold text-white hover:bg-[#115E59] transition-colors"
                >
                  Xem &amp; xử lý ngay
                </Link>
              </div>
            </Card>
          )}

          <Card
            title="Hợp đồng của Khách hàng"
            subtitle="Hợp đồng và phụ lục đã duyệt, đang hiệu lực hoặc đã hết hạn."
            headerAction={
              <Link
                to="/cong-khach-hang/hop-dong"
                className="inline-flex items-center gap-1 text-xs font-semibold text-[#0F766E] hover:text-[#115E59]"
              >
                Tra cứu &amp; phụ lục
                <ArrowRight size={14} />
              </Link>
            }
            bodyClassName="p-0"
          >
            {loading ? (
              <LoadingState />
            ) : !contracts && !notLinked ? (
              <ErrorState title="Không tải được danh sách hợp đồng" message={listErrors.contracts} onRetry={retry} />
            ) : !contracts?.length ? (
              <EmptyState title="Chưa có Hợp đồng nào." />
            ) : (
              <table className="w-full text-sm">
                <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#64748B]">
                  <tr>
                    <th className="px-6 py-2.5">Mã</th>
                    <th className="px-6 py-2.5">Tên hợp đồng</th>
                    <th className="px-6 py-2.5">Hiệu lực</th>
                    <th className="px-6 py-2.5">Trạng thái</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#F1F5F9]">
                  {contracts.map((contract) => (
                    <tr key={contract.id}>
                      <td className="px-6 py-3 font-semibold text-[#0F766E]">
                        <Link to={`/cong-khach-hang/hop-dong/${contract.id}`} className="hover:underline">
                          {contract.code}
                        </Link>
                      </td>
                      <td className="px-6 py-3 text-[#334155]">{contract.name}</td>
                      <td className="px-6 py-3 text-[#475569]">
                        {formatDate(contract.effectiveDate)} – {formatDate(contract.expiryDate)}
                      </td>
                      <td className="px-6 py-3 text-[#475569]">
                        {CONTRACT_STATUS_LABELS[contract.status] ?? contract.status}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </Card>

          <Card
            title="Bảng giá đang áp dụng"
            subtitle="Xem chi tiết đơn giá dịch vụ và lịch sử phiên bản theo từng thời kỳ."
            headerAction={
              <Link
                to="/cong-khach-hang/bang-gia"
                className="inline-flex items-center gap-1 text-xs font-semibold text-[#0F766E] hover:text-[#115E59]"
              >
                Xem chi tiết &amp; lịch sử
                <ArrowRight size={14} />
              </Link>
            }
            bodyClassName="p-0"
          >
            {loading ? (
              <LoadingState />
            ) : !priceLists && !notLinked ? (
              <ErrorState title="Không tải được danh sách bảng giá" message={listErrors.priceLists} onRetry={retry} />
            ) : !priceLists?.length ? (
              <EmptyState title="Chưa có Bảng giá nào đang áp dụng." />
            ) : (
              <table className="w-full text-sm">
                <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#64748B]">
                  <tr>
                    <th className="px-6 py-2.5">Mã</th>
                    <th className="px-6 py-2.5">Phiên bản</th>
                    <th className="px-6 py-2.5">Hợp đồng</th>
                    <th className="px-6 py-2.5">Áp dụng từ</th>
                    <th className="px-6 py-2.5">Đến</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#F1F5F9]">
                  {priceLists.map((priceList) => (
                    <tr key={priceList.id} className="hover:bg-[#F8FAFC]">
                      <td className="px-6 py-3 font-semibold text-[#0F766E]">
                        <Link to={`/cong-khach-hang/bang-gia/${priceList.id}`} className="hover:underline">
                          {priceList.code}
                        </Link>
                      </td>
                      <td className="px-6 py-3 text-[#475569]">v{priceList.versionNumber}</td>
                      <td className="px-6 py-3 text-[#475569]">{priceList.contractCode ?? 'Bảng giá chung'}</td>
                      <td className="px-6 py-3 text-[#475569] tabular-nums">{formatDate(priceList.effectiveFrom)}</td>
                      <td className="px-6 py-3 text-[#475569] tabular-nums">{formatDate(priceList.effectiveTo)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </Card>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
            <Card
              title="Sản lượng dịch vụ theo kỳ"
              subtitle="Tra cứu số lượng dịch vụ, trạng thái đối soát và chứng từ liên quan."
            >
              <Link
                to="/cong-khach-hang/san-luong"
                className="inline-flex items-center gap-1.5 text-sm font-semibold text-[#0F766E] hover:text-[#115E59]"
              >
                <PackageCheck size={16} />
                Mở màn hình Sản lượng
                <ArrowRight size={14} />
              </Link>
            </Card>

            <Card
              title="Bảng thanh toán chi tiết"
              subtitle="Kiểm tra dòng dịch vụ, đơn giá tại thời điểm tính, thuế và tổng tiền."
            >
              <Link
                to="/cong-khach-hang/bang-thanh-toan"
                className="inline-flex items-center gap-1.5 text-sm font-semibold text-[#0F766E] hover:text-[#115E59]"
              >
                <Receipt size={16} />
                Mở Bảng thanh toán
                <ArrowRight size={14} />
              </Link>
            </Card>

            <Card
              title="Công nợ & thanh toán"
              subtitle="Theo dõi số phải thu, đã thanh toán, còn nợ, hạn trả và đối chiếu công nợ."
            >
              <Link
                to="/cong-khach-hang/cong-no"
                className="inline-flex items-center gap-1.5 text-sm font-semibold text-[#0F766E] hover:text-[#115E59]"
              >
                <Wallet size={16} />
                Mở Công nợ
                <ArrowRight size={14} />
              </Link>
            </Card>
          </div>

          <p className="flex items-center gap-1.5 text-xs text-[#64748B]">
            <Building2 size={14} />
            Dữ liệu lấy theo Khách hàng gắn với phiên đăng nhập, không theo tham số giao diện.
          </p>
        </div>
      </div>
    </CustomerPortalLayout>
  );
}
