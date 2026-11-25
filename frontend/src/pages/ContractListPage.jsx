import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useNavigate } from 'react-router';
import { ArrowRight, FileText, Plus, RefreshCw } from 'lucide-react';
import AlertBanner from '../components/ui/AlertBanner';
import Badge from '../components/ui/Badge';
import Button from '../components/ui/Button';
import { CONTRACT_STATUS_LABELS, CONTRACT_STATUS_BADGES } from '../data/contractStatus';
import { apiFetch } from '../services/api';
import useAuthUser from '../hooks/useAuthUser';
import useDevUserId from '../hooks/useDevUserId';
import { PERMISSIONS } from '../services/permissions';

export default function ContractListPage() {
  const navigate = useNavigate();
  const userId = useDevUserId();
  const { can } = useAuthUser();
  const canCreateContract = can(PERMISSIONS.ContractCreate);
  const [contracts, setContracts] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [query, setQuery] = useState('');
  const [status, setStatus] = useState('');

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setContracts(await apiFetch('/api/v1/contracts'));
    } catch (err) {
      setContracts([]);
      setError(err.status === 403
        ? 'Chỉ Nhân viên Kinh doanh và Trưởng phòng Kinh doanh được xem danh sách hợp đồng.'
        : err.status === 401 ? 'Hãy chọn người dùng để xem danh sách hợp đồng.' : 'Không tải được danh sách hợp đồng. Vui lòng thử lại.');
    } finally {
      setLoading(false);
    }
  }, [userId]);

  useEffect(() => { load(); }, [load]);

  const filtered = useMemo(() => {
    const search = query.trim().toLocaleLowerCase('vi-VN');
    return contracts.filter(contract => (!status || contract.status === status) && (!search ||
      [contract.code, contract.name, contract.customer.name, contract.customer.taxCode]
        .some(value => value.toLocaleLowerCase('vi-VN').includes(search))));
  }, [contracts, query, status]);

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Danh sách hợp đồng</h1>
          <p className="text-sm text-[#475569] mt-1">Tra cứu hợp đồng, xem nội dung và theo dõi trạng thái phê duyệt.</p>
        </div>
        <div className="flex gap-3">
          <Button variant="secondary" icon={RefreshCw} onClick={load} disabled={loading}>Làm mới</Button>
          {canCreateContract && <Button icon={Plus} onClick={() => navigate('/hop-dong/tao-moi')}>Tạo hợp đồng</Button>}
        </div>
      </div>

      {error && <AlertBanner type="error" title="Chưa thể xem danh sách hợp đồng" message={error} />}

      <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 grid grid-cols-1 md:grid-cols-3 gap-4">
        <label className="text-sm font-medium text-[#475569] md:col-span-2">
          Tìm hợp đồng
          <input value={query} onChange={event => setQuery(event.target.value)} placeholder="Mã, tên hợp đồng, khách hàng hoặc mã số thuế"
            className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] text-sm text-[#0F172A] outline-none focus:border-[#0284C7]" />
        </label>
        <label className="text-sm font-medium text-[#475569]">
          Trạng thái
          <select value={status} onChange={event => setStatus(event.target.value)}
            className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0284C7]">
            <option value="">Tất cả trạng thái</option>
            {Object.entries(CONTRACT_STATUS_LABELS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </select>
        </label>
      </div>

      <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]">
              <tr>
                {['Hợp đồng', 'Khách hàng', 'Người phụ trách', 'Giá trị', 'Trạng thái', 'Thao tác'].map(label =>
                  <th key={label} className={`px-4 py-3 font-semibold whitespace-nowrap ${label === 'Giá trị' || label === 'Thao tác' ? 'text-right' : ''}`}>{label}</th>)}
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E2E8F0]">
              {loading ? <tr><td colSpan={6} className="p-10 text-center text-[#64748B]">Đang tải danh sách hợp đồng...</td></tr>
                : !error && filtered.length === 0 ? (
                  <tr><td colSpan={6} className="p-10 text-center text-[#64748B]">
                    <FileText className="w-8 h-8 mx-auto mb-2" />
                    {contracts.length === 0 ? 'Chưa có hợp đồng nào.' : 'Không có hợp đồng khớp bộ lọc.'}
                  </td></tr>
                ) : filtered.map(contract => (
                  <tr key={contract.id} className="hover:bg-[#F8FAFC]">
                    <td className="px-4 py-3 min-w-[220px]">
                      <p className="font-semibold text-[#0F172A] tabular-nums">{contract.code}</p>
                      <p className="mt-1 text-[#475569] break-words">{contract.name}</p>
                    </td>
                    <td className="px-4 py-3 min-w-[180px] text-[#0F172A]">
                      <p>{contract.customer.name}</p><p className="mt-1 text-xs text-[#64748B] tabular-nums">MST {contract.customer.taxCode}</p>
                    </td>
                    <td className="px-4 py-3 text-[#475569]">{contract.owner.fullName}</td>
                    <td className="px-4 py-3 text-right whitespace-nowrap tabular-nums text-[#0F172A]">
                      {contract.value == null ? '—' : `${new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(contract.value)} ${contract.currency}`}
                    </td>
                    <td className="px-4 py-3 whitespace-nowrap"><Badge status={CONTRACT_STATUS_BADGES[contract.status]} text={CONTRACT_STATUS_LABELS[contract.status] ?? contract.status} /></td>
                    <td className="px-4 py-3 text-right whitespace-nowrap">
                      <Button variant="secondary" size="sm" icon={ArrowRight} aria-label={`Mở hợp đồng ${contract.code}`} onClick={() => navigate(`/hop-dong/${contract.id}`)}>Mở hợp đồng</Button>
                    </td>
                  </tr>
                ))}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
