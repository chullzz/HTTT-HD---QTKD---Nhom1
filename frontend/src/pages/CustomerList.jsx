import React, { useEffect, useState } from 'react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import { apiFetch } from '../services/api';

export default function CustomerList({ userId, revision, disabled, onOpen }) {
  const [customers, setCustomers] = useState([]);
  const [query, setQuery] = useState('');
  const [status, setStatus] = useState('');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setCustomers([]);
    setError('');
    apiFetch('/api/v1/customers', { signal: controller.signal })
      .then(rows => { if (!controller.signal.aborted) setCustomers(rows); })
      .catch(e => {
        if (!controller.signal.aborted) setError(e.payload?.title || 'Không thể tải danh sách khách hàng.');
      })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [userId, revision, attempt]);

  const search = query.trim().toLocaleLowerCase('vi-VN');
  const rows = customers.filter(c => (!status || c.status === status)
    && `${c.code} ${c.name} ${c.taxCode}`.toLocaleLowerCase('vi-VN').includes(search));

  return <Card title="Danh sách khách hàng" subtitle="Tìm và mở hồ sơ để chỉnh sửa hoặc quản lý trạng thái.">
    <div className="flex flex-wrap items-end gap-4 mb-4">
      <InputField label="Tìm khách hàng" value={query} onChange={e => setQuery(e.target.value)}
        placeholder="Mã, tên hoặc mã số thuế" className="flex-1 min-w-56" />
      <label className="text-sm text-[#475569] flex flex-col gap-1.5">Trạng thái
        <select aria-label="Trạng thái" value={status} onChange={e => setStatus(e.target.value)} className="h-10 border border-[#CBD5E1] rounded px-3 bg-white">
          <option value="">Tất cả trạng thái</option><option value="Active">Đang hoạt động</option><option value="Suspended">Tạm ngưng</option>
        </select>
      </label>
    </div>
    {loading ? <p role="status" className="text-sm text-[#475569]">Đang tải danh sách…</p>
      : error ? <div role="alert" className="text-sm text-[#BE123C]">{error} <Button variant="ghost" onClick={() => setAttempt(n => n + 1)}>Thử lại</Button></div>
        : <div className="max-h-72 overflow-auto border border-[#E2E8F0] rounded">
          <table className="w-full text-sm text-left">
            <thead className="bg-[#F8FAFC] text-[#475569] sticky top-0"><tr>
              {['Mã khách hàng', 'Tên khách hàng', 'Mã số thuế', 'Trạng thái', 'Thao tác'].map(label => <th key={label} className="px-4 py-3 border-b-2 border-[#CBD5E1]">{label}</th>)}
            </tr></thead>
            <tbody>{rows.map(c => <tr key={c.id} className="border-b border-[#E2E8F0] hover:bg-[#F1F5F9]">
              <td className="px-4 py-3 whitespace-nowrap">{c.code}</td><td className="px-4 py-3 font-medium">{c.name}</td><td className="px-4 py-3 tabular-nums">{c.taxCode}</td>
              <td className="px-4 py-3"><Badge status={c.status === 'Suspended' ? 'warning' : 'active'} text={c.status === 'Suspended' ? 'Tạm ngưng' : 'Đang hoạt động'} /></td>
              <td className="px-4 py-3 text-right"><Button variant="secondary" size="sm" disabled={disabled} onClick={() => onOpen(c.id)} aria-label={`Mở ${c.name}`}>Mở hồ sơ</Button></td>
            </tr>)}</tbody>
          </table>
          {!rows.length && <p className="text-sm text-[#64748B] p-4">Không có khách hàng phù hợp.</p>}
        </div>}
  </Card>;
}
