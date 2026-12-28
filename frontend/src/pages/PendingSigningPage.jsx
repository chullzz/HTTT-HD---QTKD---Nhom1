import React, { useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router';
import { PenTool, RefreshCw } from 'lucide-react';
import Button from '../components/ui/Button';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import { fetchPendingSigningSessions } from '../services/signingApi';

const formatDateTime = (value) =>
  new Date(value).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short', timeStyle: 'short' });

/** Lối vào ký của Ban Giám đốc (UC-17 bước 1): các Phiên ký đang tới Lượt ký của người đăng nhập. */
export default function PendingSigningPage() {
  const navigate = useNavigate();
  const [sessions, setSessions] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  const load = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      setSessions(await fetchPendingSigningSessions());
    } catch (err) {
      setError(err.message || 'Vui lòng thử lại.');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { load(); }, [load]);

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Hồ sơ chờ ký</h1>
          <p className="text-sm text-[#475569] mt-1">Hợp đồng, phụ lục và bảng thanh toán đang tới lượt ký của bạn.</p>
        </div>
        <Button variant="secondary" icon={RefreshCw} onClick={load} disabled={loading}>Làm mới</Button>
      </div>

      <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-x-auto">
        <table className="w-full text-left text-sm">
          <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]">
            <tr>
              {['Hồ sơ', 'Khách hàng', 'Lượt ký', 'Gửi ký lúc', 'Thao tác'].map((label) =>
                <th key={label} className={`px-4 py-3 font-semibold whitespace-nowrap ${label === 'Thao tác' ? 'text-right' : ''}`}>{label}</th>)}
            </tr>
          </thead>
          <tbody className="divide-y divide-[#E2E8F0]">
            {loading ? <LoadingState colSpan={5} message="Đang tải hồ sơ chờ ký…" />
              : error ? <ErrorState colSpan={5} title="Không tải được hồ sơ chờ ký" message={error} onRetry={load} />
              : sessions.length === 0 ? <EmptyState colSpan={5} icon={PenTool} title="Không có hồ sơ nào chờ bạn ký." />
              : sessions.map((session) => (
                <tr key={session.id} className="hover:bg-[#F8FAFC]">
                  <td className="px-4 py-3">
                    <p className="font-semibold text-[#0F172A] tabular-nums">{session.documentCode}</p>
                    <p className="mt-1 text-xs text-[#64748B]">{session.documentTypeName}</p>
                    <p className="mt-1 text-[#475569] break-words">{session.documentName}</p>
                  </td>
                  <td className="px-4 py-3 text-[#0F172A]">{session.customerName}</td>
                  <td className="px-4 py-3 whitespace-nowrap tabular-nums text-[#475569]">{session.roundOrder}/{session.roundCount}</td>
                  <td className="px-4 py-3 whitespace-nowrap tabular-nums text-[#475569]">{formatDateTime(session.createdAtUtc)}</td>
                  <td className="px-4 py-3 text-right whitespace-nowrap">
                    <Button size="sm" icon={PenTool} aria-label={`Mở để ký ${session.documentCode}`}
                      onClick={() => navigate(`/ky-dien-tu/${session.id}`)}>Mở để ký</Button>
                  </td>
                </tr>
              ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
