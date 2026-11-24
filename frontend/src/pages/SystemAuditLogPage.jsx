import React, { useCallback, useEffect, useState } from 'react';
import { Eye, History, RefreshCw, Search, RotateCcw, AlertCircle, FileCode, CheckCircle2, User, Globe, Calendar, Tag } from 'lucide-react';
import AlertBanner from '../components/ui/AlertBanner';
import Badge from '../components/ui/Badge';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import Modal from '../components/ui/Modal';
import { apiFetch, getDevUserId } from '../services/api';

const ENDPOINT = '/api/v1/audit-logs';

function formatDateTime(isoString) {
  if (!isoString) return '—';
  try {
    const d = new Date(isoString);
    if (isNaN(d.getTime())) return isoString;
    return d.toLocaleString('vi-VN', {
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      day: '2-digit',
      month: '2-digit',
      year: 'numeric'
    });
  } catch {
    return isoString;
  }
}

function parseChanges(changesJson) {
  if (!changesJson) return null;
  try {
    const parsed = typeof changesJson === 'string' ? JSON.parse(changesJson) : changesJson;
    if (typeof parsed !== 'object' || parsed === null) return null;

    // Kiểm tra cấu trúc diff: { field: { old: val, new: val } } hoặc { field: { new: val } }
    const entries = Object.entries(parsed).map(([key, val]) => {
      if (val && typeof val === 'object' && ('old' in val || 'new' in val)) {
        return {
          field: key,
          oldValue: val.old !== undefined ? JSON.stringify(val.old) : '—',
          newValue: val.new !== undefined ? JSON.stringify(val.new) : '—'
        };
      }
      return {
        field: key,
        oldValue: '—',
        newValue: JSON.stringify(val)
      };
    });
    return entries;
  } catch {
    return null;
  }
}

export default function SystemAuditLogPage() {
  const [logs, setLogs] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [totalPages, setTotalPages] = useState(1);
  const [page, setPage] = useState(1);
  const [pageSize] = useState(15);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(null);
  const [dateError, setDateError] = useState('');

  // Metadata options
  const [metadata, setMetadata] = useState({ actions: [], entityTypes: [], users: [] });

  // Filters state
  const [userId, setUserId] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [entityType, setEntityType] = useState('');
  const [entityCode, setEntityCode] = useState('');
  const [action, setAction] = useState('');

  // Active filter used in request
  const [activeFilter, setActiveFilter] = useState({});

  // Selected item for detail view
  const [selectedLog, setSelectedLog] = useState(null);
  const [detailLoading, setDetailLoading] = useState(false);

  // Tải metadata danh mục bộ lọc
  useEffect(() => {
    apiFetch(`${ENDPOINT}/metadata`)
      .then((data) => {
        if (data) setMetadata(data);
      })
      .catch(() => {
        // Nếu không lấy được metadata, vẫn cho phép người dùng tự lọc
      });
  }, []);

  const loadLogs = useCallback(async (filterToUse, pageToUse = 1) => {
    setLoading(true);
    setError(null);
    try {
      const params = new URLSearchParams();
      params.append('page', pageToUse.toString());
      params.append('pageSize', pageSize.toString());

      if (filterToUse.userId) params.append('userId', filterToUse.userId);
      if (filterToUse.fromDate) params.append('fromDate', new Date(filterToUse.fromDate).toISOString());
      if (filterToUse.toDate) {
        // Đặt đến cuối ngày nếu chỉ nhập date YYYY-MM-DD
        const toD = new Date(filterToUse.toDate);
        if (filterToUse.toDate.length <= 10) {
          toD.setHours(23, 59, 59, 999);
        }
        params.append('toDate', toD.toISOString());
      }
      if (filterToUse.entityType) params.append('entityType', filterToUse.entityType);
      if (filterToUse.entityCode) params.append('entityCode', filterToUse.entityCode);
      if (filterToUse.action) params.append('action', filterToUse.action);

      const res = await apiFetch(`${ENDPOINT}?${params.toString()}`);
      if (res) {
        setLogs(res.items || []);
        setTotalCount(res.totalCount || 0);
        setTotalPages(res.totalPages || 1);
        setPage(res.page || 1);
      }
    } catch (err) {
      setLogs([]);
      setTotalCount(0);
      setTotalPages(1);
      if (err.status === 403) {
        setError('Chỉ tài khoản Quản trị hệ thống (SystemAdmin) mới có quyền truy cập chức năng này (PB-49).');
      } else if (err.status === 401) {
        setError('Phiên làm việc đã hết hạn hoặc chưa đăng nhập. Vui lòng đăng nhập lại.');
      } else {
        setError(err.message || 'Không thể tải danh sách nhật ký hệ thống. Vui lòng thử lại.');
      }
    } finally {
      setLoading(false);
    }
  }, [pageSize]);

  useEffect(() => {
    loadLogs(activeFilter, page);
  }, [loadLogs, activeFilter, page]);

  const handleSearch = (e) => {
    if (e) e.preventDefault();
    setDateError('');

    // Kiểm tra tính hợp lệ của thời gian (A4): từ ngày <= đến ngày
    if (fromDate && toDate) {
      const start = new Date(fromDate);
      const end = new Date(toDate);
      if (start > end) {
        setDateError('Khoảng thời gian không hợp lệ, Từ ngày phải trước hoặc bằng Đến ngày.');
        return;
      }
    }

    const newFilter = {
      userId: userId.trim(),
      fromDate,
      toDate,
      entityType: entityType.trim(),
      entityCode: entityCode.trim(),
      action: action.trim()
    };

    setActiveFilter(newFilter);
    setPage(1);
  };

  const handleReset = () => {
    setUserId('');
    setFromDate('');
    setToDate('');
    setEntityType('');
    setEntityCode('');
    setAction('');
    setDateError('');
    setActiveFilter({});
    setPage(1);
  };

  const openDetail = async (id) => {
    setDetailLoading(true);
    setSelectedLog(null);
    try {
      const detail = await apiFetch(`${ENDPOINT}/${id}`);
      setSelectedLog(detail);
    } catch (err) {
      alert('Không thể tải chi tiết bản ghi: ' + (err.message || 'Lỗi không xác định'));
    } finally {
      setDetailLoading(false);
    }
  };

  const diffEntries = selectedLog ? parseChanges(selectedLog.changesJson) : null;

  return (
    <div className="space-y-6">
      {/* Tiêu đề trang */}
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <div className="flex items-center gap-2">
            <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Nhật ký hệ thống</h1>
            <span className="inline-flex items-center px-2 py-0.5 rounded text-xs font-medium bg-[#F1F5F9] text-[#475569] border border-[#CBD5E1]">
              Chỉ xem (Read-only)
            </span>
          </div>
          <p className="text-sm text-[#475569] mt-1">
            Tra cứu lịch sử thao tác toàn hệ thống, theo dõi người thực hiện, thời gian, trạng thái trước/sau và chi tiết thay đổi (PB-49, UC-48).
          </p>
        </div>
        <div className="flex gap-3">
          <Button
            variant="secondary"
            icon={RefreshCw}
            onClick={() => loadLogs(activeFilter, page)}
            disabled={loading}
          >
            Làm mới
          </Button>
        </div>
      </div>

      {error && <AlertBanner type="error" title="Không thể truy cập nhật ký" message={error} />}

      {/* Bộ lọc đa tiêu chí */}
      <Card className="p-4 bg-white border border-[#E2E8F0]">
        <form onSubmit={handleSearch} className="space-y-4">
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4">
            {/* Người dùng */}
            <div>
              <label className="block text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1">
                Người thực hiện
              </label>
              <select
                className="w-full h-10 px-3 bg-white border border-[#CBD5E1] rounded-md text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]"
                value={userId}
                onChange={(e) => setUserId(e.target.value)}
              >
                <option value="">Tất cả người dùng</option>
                {metadata.users.map((u) => (
                  <option key={u.id} value={u.id}>
                    {u.fullName} {u.departmentName ? `(${u.departmentName})` : ''}
                  </option>
                ))}
              </select>
            </div>

            {/* Loại đối tượng */}
            <div>
              <label className="block text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1">
                Loại đối tượng / Hồ sơ
              </label>
              <select
                className="w-full h-10 px-3 bg-white border border-[#CBD5E1] rounded-md text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]"
                value={entityType}
                onChange={(e) => setEntityType(e.target.value)}
              >
                <option value="">Tất cả loại đối tượng</option>
                {metadata.entityTypes.map((t) => (
                  <option key={t} value={t}>
                    {t}
                  </option>
                ))}
              </select>
            </div>

            {/* Hành động */}
            <div>
              <label className="block text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1">
                Hành động
              </label>
              <select
                className="w-full h-10 px-3 bg-white border border-[#CBD5E1] rounded-md text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]"
                value={action}
                onChange={(e) => setAction(e.target.value)}
              >
                <option value="">Tất cả hành động</option>
                {metadata.actions.map((a) => (
                  <option key={a} value={a}>
                    {a}
                  </option>
                ))}
              </select>
            </div>

            {/* Mã đối tượng */}
            <div>
              <label className="block text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1">
                Mã đối tượng (Hợp đồng, Bảng giá, MST...)
              </label>
              <input
                type="text"
                className="w-full h-10 px-3 bg-white border border-[#CBD5E1] rounded-md text-sm text-[#0F172A] placeholder-[#94A3B8] focus:outline-none focus:ring-2 focus:ring-[#0F766E]"
                placeholder="Nhập mã cần tra cứu..."
                value={entityCode}
                onChange={(e) => setEntityCode(e.target.value)}
              />
            </div>

            {/* Từ ngày */}
            <div>
              <label className="block text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1">
                Từ ngày
              </label>
              <input
                type="date"
                className="w-full h-10 px-3 bg-white border border-[#CBD5E1] rounded-md text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]"
                value={fromDate}
                onChange={(e) => {
                  setFromDate(e.target.value);
                  setDateError('');
                }}
              />
            </div>

            {/* Đến ngày */}
            <div>
              <label className="block text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1">
                Đến ngày
              </label>
              <input
                type="date"
                className="w-full h-10 px-3 bg-white border border-[#CBD5E1] rounded-md text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]"
                value={toDate}
                onChange={(e) => {
                  setToDate(e.target.value);
                  setDateError('');
                }}
              />
            </div>
          </div>

          {dateError && (
            <div className="flex items-center gap-2 text-sm text-[#E11D48] bg-[#FFF1F2] border border-[#FECDD3] px-3 py-2 rounded-md">
              <AlertCircle size={16} className="shrink-0" />
              <span>{dateError}</span>
            </div>
          )}

          <div className="flex items-center justify-end gap-3 pt-2 border-t border-[#F1F5F9]">
            <Button type="button" variant="secondary" icon={RotateCcw} onClick={handleReset}>
              Đặt lại bộ lọc
            </Button>
            <Button type="submit" icon={Search} disabled={loading}>
              {loading ? 'Đang tìm kiếm...' : 'Tìm kiếm'}
            </Button>
          </div>
        </form>
      </Card>

      {/* Bảng danh sách nhật ký */}
      <Card className="overflow-hidden border border-[#E2E8F0] bg-white">
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm text-[#0F172A]">
            <thead className="bg-[#F8FAFC] text-xs font-semibold text-[#475569] uppercase tracking-wider border-b border-[#E2E8F0]">
              <tr>
                <th className="px-4 py-3">Thời gian</th>
                <th className="px-4 py-3">Người thực hiện</th>
                <th className="px-4 py-3">Hành động</th>
                <th className="px-4 py-3">Đối tượng</th>
                <th className="px-4 py-3">Trạng thái thay đổi</th>
                <th className="px-4 py-3">Ghi chú</th>
                <th className="px-4 py-3 text-right">Chi tiết</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E2E8F0]">
              {loading ? (
                <tr>
                  <td colSpan={7} className="px-4 py-8 text-center text-[#64748B]">
                    <div className="flex items-center justify-center gap-2">
                      <RefreshCw size={18} className="animate-spin text-[#0F766E]" />
                      <span>Đang tải dữ liệu nhật ký...</span>
                    </div>
                  </td>
                </tr>
              ) : logs.length === 0 ? (
                <tr>
                  <td colSpan={7} className="px-4 py-12 text-center text-[#64748B]">
                    <div className="flex flex-col items-center justify-center gap-2">
                      <History size={36} className="text-[#94A3B8]" />
                      <p className="font-medium text-base text-[#334155]">
                        Không tìm thấy bản ghi nhật ký phù hợp với bộ lọc
                      </p>
                      <p className="text-xs text-[#64748B]">
                        Thử điều chỉnh lại khoảng thời gian hoặc bỏ bớt tiêu chí lọc.
                      </p>
                    </div>
                  </td>
                </tr>
              ) : (
                logs.map((log) => (
                  <tr key={log.id} className="hover:bg-[#F8FAFC] transition-colors">
                    <td className="px-4 py-3 whitespace-nowrap text-xs font-mono text-[#334155]">
                      {formatDateTime(log.createdAt)}
                    </td>
                    <td className="px-4 py-3">
                      <div className="font-medium text-[#0F172A]">{log.userFullName || 'Hệ thống'}</div>
                      {log.userEmail && <div className="text-xs text-[#64748B]">{log.userEmail}</div>}
                      {log.ipAddress && (
                        <div className="text-[11px] font-mono text-[#94A3B8] flex items-center gap-1 mt-0.5">
                          <Globe size={11} /> {log.ipAddress}
                        </div>
                      )}
                    </td>
                    <td className="px-4 py-3 whitespace-nowrap">
                      <span className="inline-flex items-center px-2 py-0.5 rounded text-xs font-medium bg-[#F0FDFA] text-[#0F766E] border border-[#99F6E4]">
                        {log.action}
                      </span>
                    </td>
                    <td className="px-4 py-3">
                      <div className="font-medium text-[#0F172A]">{log.entityType}</div>
                      {log.entityCode && (
                        <span className="inline-block mt-0.5 font-mono text-xs px-1.5 py-0.5 bg-[#F1F5F9] text-[#334155] rounded border border-[#E2E8F0]">
                          {log.entityCode}
                        </span>
                      )}
                    </td>
                    <td className="px-4 py-3 whitespace-nowrap">
                      {log.statusBefore || log.statusAfter ? (
                        <div className="flex items-center gap-1.5 text-xs">
                          {log.statusBefore ? (
                            <span className="px-1.5 py-0.5 bg-[#F1F5F9] text-[#475569] rounded border border-[#CBD5E1]">
                              {log.statusBefore}
                            </span>
                          ) : (
                            <span className="text-[#94A3B8]">—</span>
                          )}
                          <span className="text-[#94A3B8]">→</span>
                          {log.statusAfter ? (
                            <span className="px-1.5 py-0.5 bg-[#ECFDF5] text-[#047857] rounded border border-[#A7F3D0] font-semibold">
                              {log.statusAfter}
                            </span>
                          ) : (
                            <span className="text-[#94A3B8]">—</span>
                          )}
                        </div>
                      ) : (
                        <span className="text-xs text-[#94A3B8]">—</span>
                      )}
                    </td>
                    <td className="px-4 py-3 text-xs text-[#64748B] max-w-[200px] truncate" title={log.note || ''}>
                      {log.note || '—'}
                    </td>
                    <td className="px-4 py-3 text-right whitespace-nowrap">
                      <Button
                        size="sm"
                        variant="secondary"
                        icon={Eye}
                        onClick={() => openDetail(log.id)}
                      >
                        Chi tiết
                      </Button>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>

        {/* Phân trang */}
        <div className="px-4 py-3 border-t border-[#E2E8F0] flex flex-col sm:flex-row items-center justify-between gap-3 bg-[#F8FAFC]">
          <div className="text-xs text-[#64748B]">
            Hiển thị <span className="font-semibold text-[#0F172A]">{logs.length}</span> trên tổng số{' '}
            <span className="font-semibold text-[#0F172A]">{totalCount}</span> bản ghi
          </div>
          <div className="flex items-center gap-2">
            <Button
              size="sm"
              variant="secondary"
              onClick={() => setPage((p) => Math.max(1, p - 1))}
              disabled={page <= 1 || loading}
            >
              Trang trước
            </Button>
            <span className="text-xs text-[#475569] font-medium px-2">
              Trang {page} / {totalPages}
            </span>
            <Button
              size="sm"
              variant="secondary"
              onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
              disabled={page >= totalPages || loading}
            >
              Trang sau
            </Button>
          </div>
        </div>
      </Card>

      {/* Modal chi tiết bản ghi (Chỉ xem) */}
      <Modal
        isOpen={Boolean(selectedLog)}
        onClose={() => setSelectedLog(null)}
        title="Chi tiết nhật ký hệ thống"
        subtitle="Thông tin bất biến ghi nhận bởi cơ chế giám sát giao dịch (PB-13, PB-49)"
        maxWidth="max-w-2xl"
        footer={
          <div className="flex items-center justify-between w-full">
            <span className="text-xs text-[#64748B] italic">
              Chế độ chỉ xem. Hệ thống không cho phép sửa hoặc xóa dữ liệu nhật ký.
            </span>
            <Button variant="secondary" onClick={() => setSelectedLog(null)}>
              Đóng
            </Button>
          </div>
        }
      >
        {selectedLog && (
          <div className="space-y-5 text-sm">
            {/* Thẻ thông tin cơ bản */}
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 bg-[#F8FAFC] p-4 rounded-lg border border-[#E2E8F0]">
              <div>
                <span className="block text-xs font-semibold text-[#64748B] uppercase">Người thực hiện</span>
                <div className="font-semibold text-[#0F172A] mt-0.5">{selectedLog.userFullName || 'Hệ thống'}</div>
                {selectedLog.userEmail && <div className="text-xs text-[#64748B]">{selectedLog.userEmail}</div>}
                {selectedLog.userId && (
                  <div className="text-[11px] font-mono text-[#94A3B8]">ID: {selectedLog.userId}</div>
                )}
              </div>

              <div>
                <span className="block text-xs font-semibold text-[#64748B] uppercase">Thời điểm ghi nhận</span>
                <div className="font-semibold text-[#0F172A] mt-0.5">{formatDateTime(selectedLog.createdAt)}</div>
                <div className="text-xs text-[#64748B] font-mono">ISO: {selectedLog.createdAt}</div>
                {selectedLog.ipAddress && (
                  <div className="text-xs text-[#64748B] flex items-center gap-1 mt-0.5 font-mono">
                    <Globe size={12} /> IP: {selectedLog.ipAddress}
                  </div>
                )}
              </div>

              <div>
                <span className="block text-xs font-semibold text-[#64748B] uppercase">Hành động & Đối tượng</span>
                <div className="font-semibold text-[#0F766E] mt-0.5">{selectedLog.action}</div>
                <div className="text-xs text-[#475569]">
                  Thực thể: <span className="font-medium">{selectedLog.entityType}</span>
                  {selectedLog.entityCode && <span> ({selectedLog.entityCode})</span>}
                </div>
                <div className="text-[11px] font-mono text-[#94A3B8]">Entity ID: {selectedLog.entityId}</div>
              </div>

              <div>
                <span className="block text-xs font-semibold text-[#64748B] uppercase">Chuyển đổi trạng thái</span>
                <div className="mt-1 flex items-center gap-2">
                  <span className="px-2 py-0.5 bg-white border border-[#CBD5E1] rounded text-xs text-[#475569]">
                    {selectedLog.statusBefore || 'None'}
                  </span>
                  <span className="text-[#94A3B8]">→</span>
                  <span className="px-2 py-0.5 bg-[#ECFDF5] border border-[#A7F3D0] rounded text-xs font-semibold text-[#047857]">
                    {selectedLog.statusAfter || 'None'}
                  </span>
                </div>
              </div>
            </div>

            {/* Ghi chú */}
            {selectedLog.note && (
              <div>
                <h3 className="text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1">Ghi chú thao tác</h3>
                <div className="p-3 bg-white border border-[#E2E8F0] rounded-md text-sm text-[#334155]">
                  {selectedLog.note}
                </div>
              </div>
            )}

            {/* So sánh diff thay đổi */}
            <div>
              <div className="flex items-center justify-between mb-2">
                <h3 className="text-xs font-semibold text-[#475569] uppercase tracking-wider flex items-center gap-1.5">
                  <FileCode size={14} className="text-[#0F766E]" /> Chi tiết thay đổi dữ liệu (Changes Diff)
                </h3>
              </div>

              {diffEntries && diffEntries.length > 0 ? (
                <div className="border border-[#CBD5E1] rounded-md overflow-hidden">
                  <table className="w-full text-xs">
                    <thead className="bg-[#F1F5F9] text-[#475569] font-semibold border-b border-[#CBD5E1]">
                      <tr>
                        <th className="px-3 py-2 text-left w-1/3">Trường dữ liệu</th>
                        <th className="px-3 py-2 text-left w-1/3">Giá trị trước</th>
                        <th className="px-3 py-2 text-left w-1/3">Giá trị sau</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[#E2E8F0] bg-white font-mono">
                      {diffEntries.map((item, idx) => (
                        <tr key={idx} className="hover:bg-[#F8FAFC]">
                          <td className="px-3 py-2 font-medium text-[#0F172A]">{item.field}</td>
                          <td className="px-3 py-2 text-[#BE123C] bg-[#FFF1F2]/40 break-all">
                            {item.oldValue}
                          </td>
                          <td className="px-3 py-2 text-[#15803D] bg-[#F0FDF4]/40 font-semibold break-all">
                            {item.newValue}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              ) : selectedLog.changesJson ? (
                <pre className="p-3 bg-[#0F172A] text-[#E2E8F0] text-xs font-mono rounded-md overflow-x-auto max-h-60">
                  {(() => {
                    try {
                      return JSON.stringify(JSON.parse(selectedLog.changesJson), null, 2);
                    } catch {
                      return selectedLog.changesJson;
                    }
                  })()}
                </pre>
              ) : (
                <div className="p-4 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md text-xs text-[#64748B] text-center italic">
                  Bản ghi không có diff thay đổi thuộc tính cụ thể.
                </div>
              )}
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}
