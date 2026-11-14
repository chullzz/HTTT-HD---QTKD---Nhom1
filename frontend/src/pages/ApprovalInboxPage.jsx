import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useNavigate } from 'react-router';
import { ArrowRight, Building2, ClipboardCheck, RefreshCw, Search } from 'lucide-react';
import AlertBanner from '../components/ui/AlertBanner';
import Button from '../components/ui/Button';
import { apiFetch } from '../services/api';

function formatDateTime(iso) {
  const date = new Date(iso);
  const pad = (n) => String(n).padStart(2, '0');
  return `${pad(date.getDate())}/${pad(date.getMonth() + 1)}/${date.getFullYear()} · ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

// Ngày gửi theo giờ máy người dùng, cùng dạng với ô chọn ngày (yyyy-MM-dd).
function toLocalDate(iso) {
  const date = new Date(iso);
  const pad = (n) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

function formatWaiting(iso) {
  const minutes = Math.max(0, Math.floor((Date.now() - new Date(iso).getTime()) / 60000));
  if (minutes < 60) return `${minutes} phút`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} giờ`;
  return `${Math.floor(hours / 24)} ngày ${hours % 24} giờ`;
}

export default function ApprovalInboxPage() {
  const navigate = useNavigate();
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [documentType, setDocumentType] = useState('');
  const [customerQuery, setCustomerQuery] = useState('');
  const [submittedDate, setSubmittedDate] = useState('');

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setItems(await apiFetch('/api/v1/approvals/pending'));
    } catch (err) {
      setError(err.message);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    load();
  }, [load]);

  const documentTypes = useMemo(
    () => [...new Map(items.map((item) => [item.documentType, item.documentTypeName])).entries()],
    [items],
  );

  const filteredItems = useMemo(() => {
    const query = customerQuery.trim().toLowerCase();
    return items.filter(
      (item) =>
        (!documentType || item.documentType === documentType) &&
        (!submittedDate || toLocalDate(item.submittedAtUtc) === submittedDate) &&
        (!query ||
          item.customerName?.toLowerCase().includes(query) ||
          item.customerTaxCode?.includes(query) ||
          item.documentCode.toLowerCase().includes(query)),
    );
  }, [items, documentType, customerQuery, submittedDate]);

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h1 className="text-xl sm:text-2xl font-bold font-heading text-[#0F172A]">Hồ sơ chờ xử lý</h1>
          <p className="text-xs text-[#475569] mt-1">
            Các Hồ sơ đang ở bước mà bạn là Người duyệt. Người xử lý trước thì bước hoàn thành.
          </p>
        </div>
        <Button variant="secondary" size="sm" icon={RefreshCw} onClick={load} disabled={loading}>
          Làm mới
        </Button>
      </div>

      {error && <AlertBanner type="error" title="Không tải được danh sách" message={error} />}

      <div className="bg-white border border-[#E2E8F0] rounded-md p-4 grid grid-cols-1 md:grid-cols-3 gap-3">
        <label className="text-xs font-semibold text-[#475569]">
          Loại hồ sơ
          <select
            value={documentType}
            onChange={(event) => setDocumentType(event.target.value)}
            className="mt-1 w-full h-9 px-2 text-xs font-normal border border-[#CBD5E1] rounded-md bg-white text-[#0F172A]"
          >
            <option value="">Tất cả</option>
            {documentTypes.map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </label>

        <label className="text-xs font-semibold text-[#475569]">
          Khách hàng
          <span className="relative block mt-1">
            <Search className="w-4 h-4 text-[#94A3B8] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
            <input
              type="text"
              value={customerQuery}
              onChange={(event) => setCustomerQuery(event.target.value)}
              placeholder="Tên, mã số thuế hoặc mã hồ sơ"
              className="w-full h-9 pl-9 pr-3 text-xs font-normal border border-[#CBD5E1] rounded-md bg-white text-[#0F172A]"
            />
          </span>
        </label>

        <label className="text-xs font-semibold text-[#475569]">
          Ngày gửi
          <input
            type="date"
            value={submittedDate}
            onChange={(event) => setSubmittedDate(event.target.value)}
            className="mt-1 w-full h-9 px-2 text-xs font-normal border border-[#CBD5E1] rounded-md bg-white text-[#0F172A]"
          />
        </label>
      </div>

      <div className="bg-white border border-[#E2E8F0] rounded-md overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left border-collapse">
            <thead>
              <tr className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569] text-xs font-semibold">
                <th className="py-3 px-4">Mã hồ sơ</th>
                <th className="py-3 px-4">Loại hồ sơ</th>
                <th className="py-3 px-4">Hồ sơ và khách hàng</th>
                <th className="py-3 px-4">Người gửi</th>
                <th className="py-3 px-4">Ngày gửi</th>
                <th className="py-3 px-4">Bước hiện tại</th>
                <th className="py-3 px-4">Đã chờ</th>
                <th className="py-3 px-4 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E2E8F0] text-xs">
              {loading ? (
                <tr>
                  <td colSpan={8} className="py-12 text-center text-[#64748B]">
                    Đang tải danh sách...
                  </td>
                </tr>
              ) : filteredItems.length === 0 ? (
                <tr>
                  <td colSpan={8} className="py-12 text-center text-[#64748B]">
                    <ClipboardCheck className="w-8 h-8 text-[#CBD5E1] mx-auto mb-2" />
                    <p className="font-medium text-xs">
                      {items.length === 0 ? 'Không có hồ sơ cần xử lý' : 'Không có hồ sơ khớp bộ lọc'}
                    </p>
                  </td>
                </tr>
              ) : (
                filteredItems.map((item) => (
                  <tr key={item.instanceId} className="hover:bg-[#F1F5F9] transition-colors">
                    <td className="py-3.5 px-4 font-bold text-[#0F172A] font-mono whitespace-nowrap">{item.documentCode}</td>
                    <td className="py-3.5 px-4 text-[#334155] whitespace-nowrap">{item.documentTypeName}</td>
                    <td className="py-3.5 px-4 max-w-[280px]">
                      <p className="font-semibold text-[#0F172A] truncate">{item.documentName}</p>
                      {item.customerName && (
                        <p className="text-xs text-[#64748B] truncate mt-0.5 flex items-center gap-1">
                          <Building2 className="w-3.5 h-3.5 text-[#94A3B8] shrink-0" />
                          {item.customerName} · <span className="font-mono">{item.customerTaxCode}</span>
                        </p>
                      )}
                    </td>
                    <td className="py-3.5 px-4 text-[#334155] whitespace-nowrap">{item.submittedByName}</td>
                    <td className="py-3.5 px-4 text-[#64748B] tabular-nums whitespace-nowrap">{formatDateTime(item.submittedAtUtc)}</td>
                    <td className="py-3.5 px-4 font-medium text-[#0F172A] whitespace-nowrap">{item.stepName}</td>
                    <td className="py-3.5 px-4 text-[#B45309] font-medium tabular-nums whitespace-nowrap">{formatWaiting(item.waitingSinceUtc)}</td>
                    <td className="py-3.5 px-4 text-right whitespace-nowrap">
                      <Button
                        size="sm"
                        onClick={() => navigate(`/ho-so-cho-duyet/${item.instanceId}`)}
                        className="inline-flex items-center gap-1"
                      >
                        <span>Mở hồ sơ</span>
                        <ArrowRight className="w-3.5 h-3.5" />
                      </Button>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
