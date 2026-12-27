import React, { useEffect, useState } from 'react';
import { useNavigate } from 'react-router';
import { ExternalLink, Search, UserPlus } from 'lucide-react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import Button from '../components/ui/Button';
import AlertBanner from '../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import { apiFetch, getDevUserId } from '../services/api';
import useAuthUser from '../hooks/useAuthUser';
import { showToast } from '../services/feedback';
import { PERMISSIONS } from '../services/permissions';

// UC-51 / PB-52: nhân viên Kinh doanh xem Yêu cầu đăng ký sử dụng dịch vụ, liên hệ khách hàng
// rồi tạo hồ sơ Khách hàng (UC-01) với thông tin điền sẵn từ yêu cầu.
const ENDPOINT = '/api/v1/service-registrations';

function errorMessage(error) {
  if (error.status === 401) return 'Vui lòng đăng nhập để tiếp tục.';
  if (error.status === 403) return 'Chỉ Nhân viên Kinh doanh và Trưởng phòng Kinh doanh được xem yêu cầu đăng ký.';
  if (error.status === 404) return 'Không tìm thấy yêu cầu đăng ký.';
  return error.payload?.title ?? 'Không thể tải yêu cầu đăng ký. Vui lòng thử lại.';
}

const DETAIL_FIELDS = [
  ['taxCode', 'Mã số thuế'], ['companyName', 'Tên doanh nghiệp'], ['address', 'Địa chỉ'],
  ['representative', 'Người đại diện'], ['contactName', 'Người liên hệ'], ['contactPhone', 'Số điện thoại'],
  ['contactEmail', 'Email'], ['serviceNeeds', 'Nhu cầu dịch vụ']
];

export default function ServiceRegistrationListPage() {
  const navigate = useNavigate();
  const { can } = useAuthUser();
  const canCreateCustomer = can(PERMISSIONS.CustomerCreate);
  const [query, setQuery] = useState('');
  const [search, setSearch] = useState('');
  const [rows, setRows] = useState([]);
  const [selected, setSelected] = useState(null);
  const [error, setError] = useState('');
  const [attempt, setAttempt] = useState(0);
  const [loading, setLoading] = useState(false);
  const [devUserId, setDevUserId] = useState(getDevUserId);

  useEffect(() => {
    const userChanged = () => setDevUserId(getDevUserId());
    window.addEventListener('dev-user-changed', userChanged);
    return () => window.removeEventListener('dev-user-changed', userChanged);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError('');
    apiFetch(`${ENDPOINT}?q=${encodeURIComponent(search)}`, { signal: controller.signal })
      .then((data) => { if (!controller.signal.aborted) setRows(data); })
      .catch((err) => {
        if (!controller.signal.aborted) {
          setRows([]);
          setError(errorMessage(err));
        }
      })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [search, devUserId, attempt]);

  async function open(id) {
    try {
      setSelected(await apiFetch(`${ENDPOINT}/${encodeURIComponent(id)}`));
    } catch (err) {
      showToast({ type: 'error', title: 'Chưa mở được yêu cầu', message: errorMessage(err) });
    }
  }

  function createCustomer() {
    navigate('/khach-hang', {
      state: {
        prefill: {
          name: selected.companyName ?? '', taxCode: selected.taxCode ?? '', address: selected.address ?? '',
          representative: selected.representative ?? '', contactPerson: selected.contactName ?? '',
          phone: selected.contactPhone ?? '', email: selected.contactEmail ?? ''
        }
      }
    });
  }

  return (
    <div className="space-y-6" aria-busy={loading}>
      <div>
        <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">Yêu cầu đăng ký dịch vụ</h1>
        <p className="text-sm text-[#475569] mt-1">Yêu cầu khách hàng gửi trực tuyến, mới nhất ở trên.</p>
      </div>

      <div className="flex flex-col lg:flex-row gap-6 items-start">
        <Card className="flex-1 w-full" title="Danh sách yêu cầu" bodyClassName="p-0">
          <form className="p-4 border-b border-[#E2E8F0] flex gap-3" onSubmit={(event) => { event.preventDefault(); setSearch(query.trim()); }}>
            <InputField className="flex-1" placeholder="Tìm theo mã yêu cầu, tên doanh nghiệp, mã số thuế"
              value={query} onChange={(event) => setQuery(event.target.value)} />
            <Button type="submit" variant="secondary" icon={Search}>Tìm</Button>
          </form>
          {loading ? (
            <LoadingState message="Đang tải yêu cầu…" />
          ) : error ? (
            <ErrorState title="Không tải được danh sách yêu cầu" message={error} onRetry={() => setAttempt((n) => n + 1)} />
          ) : rows.length === 0 ? (
            <EmptyState title="Chưa có yêu cầu đăng ký nào." />
          ) : (
            <table className="w-full text-sm">
              <thead className="bg-[#F8FAFC] text-left text-xs text-[#64748B]">
                <tr><th className="px-4 py-3">Mã yêu cầu</th><th className="px-4 py-3">Doanh nghiệp</th><th className="px-4 py-3">Mã số thuế</th><th className="px-4 py-3">Ngày gửi</th></tr>
              </thead>
              <tbody>
                {rows.map((row) => (
                  <tr key={row.id} onClick={() => open(row.id)}
                    className={`border-t border-[#E2E8F0] cursor-pointer hover:bg-[#F8FAFC] ${selected?.id === row.id ? 'bg-[#F0F9FF]' : ''}`}>
                    <td className="px-4 py-3 font-semibold">{row.requestCode}</td>
                    <td className="px-4 py-3">{row.companyName}</td>
                    <td className="px-4 py-3 tabular-nums">{row.taxCode}</td>
                    <td className="px-4 py-3">{new Date(row.createdAt).toLocaleString('vi-VN')}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Card>

        <aside className="w-full lg:w-[380px] shrink-0">
          <Card title={selected ? selected.requestCode : 'Chi tiết yêu cầu'} bodyClassName="p-5 space-y-4">
            {!selected ? (
              <p className="text-sm text-[#475569]">Chọn một yêu cầu để xem chi tiết.</p>
            ) : (
              <>
                <dl className="space-y-3 text-sm">
                  {DETAIL_FIELDS.map(([name, label]) => (
                    <div key={name}><dt className="text-xs text-[#64748B]">{label}</dt><dd className="font-medium break-words whitespace-pre-line">{selected[name] || '—'}</dd></div>
                  ))}
                </dl>
                {selected.existingCustomer ? (
                  <AlertBanner type="warning" title="Khách hàng đã có trong hệ thống"
                    message={`${selected.existingCustomer.code} · ${selected.existingCustomer.name}`}>
                    <div className="mt-3">
                      <Button size="sm" icon={ExternalLink}
                        onClick={() => navigate(`/khach-hang?id=${encodeURIComponent(selected.existingCustomer.id)}`)}>Mở hồ sơ khách hàng</Button>
                    </div>
                  </AlertBanner>
                ) : canCreateCustomer ? (
                  <Button icon={UserPlus} onClick={createCustomer}>Tạo hồ sơ khách hàng</Button>
                ) : null}
              </>
            )}
          </Card>
        </aside>
      </div>
    </div>
  );
}
