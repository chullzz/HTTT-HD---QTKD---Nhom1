import React, { useState, useMemo } from 'react';
import { useNavigate } from 'react-router';
import { 
  ClipboardCheck, 
  Search, 
  Filter, 
  ArrowRight, 
  CheckCircle2, 
  Clock, 
  AlertCircle,
  FileText,
  ShieldCheck,
  Building2,
  UserCheck
} from 'lucide-react';
import Card from '../components/ui/Card';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import InputField from '../components/ui/InputField';
import { MOCK_APPROVAL_INBOX } from '../data/mockData';

export default function ApprovalInboxPage() {
  const navigate = useNavigate();
  const [activeTab, setActiveTab] = useState('all'); // 'all', 'legal', 'director', 'revision', 'approved'
  const [searchQuery, setSearchQuery] = useState('');

  // Lọc danh sách hồ sơ
  const filteredList = useMemo(() => {
    return MOCK_APPROVAL_INBOX.filter((item) => {
      // Lọc theo Tab
      if (activeTab === 'legal' && item.status !== 'pending_legal') return false;
      if (activeTab === 'director' && item.status !== 'pending_director') return false;
      if (activeTab === 'revision' && item.status !== 'revision_requested') return false;
      if (activeTab === 'approved' && item.status !== 'approved') return false;

      // Tìm kiếm theo từ khóa
      if (searchQuery.trim()) {
        const q = searchQuery.toLowerCase();
        const matchId = item.id.toLowerCase().includes(q);
        const matchName = item.contractName.toLowerCase().includes(q);
        const matchCustomer = item.customer.name.toLowerCase().includes(q);
        const matchTax = item.customer.taxCode.includes(q);
        return matchId || matchName || matchCustomer || matchTax;
      }
      return true;
    });
  }, [activeTab, searchQuery]);

  // Thống kê nhanh số liệu cho Metric Strip
  const stats = useMemo(() => {
    return {
      total: MOCK_APPROVAL_INBOX.length,
      legal: MOCK_APPROVAL_INBOX.filter(i => i.status === 'pending_legal').length,
      director: MOCK_APPROVAL_INBOX.filter(i => i.status === 'pending_director').length,
      approved: MOCK_APPROVAL_INBOX.filter(i => i.status === 'approved').length
    };
  }, []);

  return (
    <div className="space-y-6">
      {/* Tiêu đề trang */}
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h1 className="text-xl sm:text-2xl font-bold font-heading text-[#0F172A]">
            Hồ sơ chờ phê duyệt
          </h1>
          <p className="text-xs sm:text-sm text-[#475569] mt-1">
            Danh sách hồ sơ hợp đồng cần thẩm định pháp lý và phê duyệt ban hành (PB-04).
          </p>
        </div>
      </div>

      {/* Dải tóm lược chỉ số (Condensed Metric Strip - DESIGN.md Mục 6) */}
      <div className="bg-white border border-[#E2E8F0] rounded-md grid grid-cols-2 md:grid-cols-4 divide-x divide-y md:divide-y-0 divide-[#E2E8F0] shadow-sm">
        <div className="p-4 flex flex-col justify-between">
          <span className="text-xs font-semibold text-[#475569] uppercase tracking-wider">
            Tổng hồ sơ
          </span>
          <div className="flex items-baseline gap-2 mt-2">
            <span className="text-2xl font-bold font-heading text-[#0F172A] tabular-nums">
              {stats.total}
            </span>
            <span className="text-xs text-[#64748B]">hồ sơ</span>
          </div>
        </div>

        <div className="p-4 flex flex-col justify-between">
          <span className="text-xs font-semibold text-[#D97706] uppercase tracking-wider flex items-center gap-1.5">
            <span className="w-2 h-2 rounded-full bg-[#D97706]"></span>
            Chờ Pháp chế
          </span>
          <div className="flex items-baseline gap-2 mt-2">
            <span className="text-2xl font-bold font-heading text-[#D97706] tabular-nums">
              {stats.legal}
            </span>
            <span className="text-xs text-[#64748B]">Bước 1</span>
          </div>
        </div>

        <div className="p-4 flex flex-col justify-between">
          <span className="text-xs font-semibold text-[#0284C7] uppercase tracking-wider flex items-center gap-1.5">
            <span className="w-2 h-2 rounded-full bg-[#0284C7]"></span>
            Chờ Giám đốc
          </span>
          <div className="flex items-baseline gap-2 mt-2">
            <span className="text-2xl font-bold font-heading text-[#0284C7] tabular-nums">
              {stats.director}
            </span>
            <span className="text-xs text-[#64748B]">Bước 2</span>
          </div>
        </div>

        <div className="p-4 flex flex-col justify-between">
          <span className="text-xs font-semibold text-[#15803D] uppercase tracking-wider flex items-center gap-1.5">
            <span className="w-2 h-2 rounded-full bg-[#16A34A]"></span>
            Đã duyệt
          </span>
          <div className="flex items-baseline gap-2 mt-2">
            <span className="text-2xl font-bold font-heading text-[#15803D] tabular-nums">
              {stats.approved}
            </span>
            <span className="text-xs text-[#64748B]">hoàn tất</span>
          </div>
        </div>
      </div>

      {/* Bộ lọc và Tìm kiếm */}
      <div className="bg-white border border-[#E2E8F0] rounded-md p-4 shadow-sm space-y-3">
        <div className="flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
          {/* Tabs chuyển đổi */}
          <div className="flex items-center gap-1 overflow-x-auto pb-1 md:pb-0 scrollbar-none">
            {[
              { id: 'all', label: 'Tất cả hồ sơ', count: stats.total },
              { id: 'legal', label: 'Chờ Pháp chế', count: stats.legal },
              { id: 'director', label: 'Chờ Giám đốc', count: stats.director },
              { id: 'revision', label: 'Yêu cầu sửa', count: 1 },
              { id: 'approved', label: 'Đã duyệt', count: stats.approved },
            ].map(tab => (
              <button
                key={tab.id}
                onClick={() => setActiveTab(tab.id)}
                className={`px-3 py-1.5 rounded-md text-xs font-medium transition-colors whitespace-nowrap flex items-center gap-1.5 ${
                  activeTab === tab.id
                    ? 'bg-[#0F766E] text-white'
                    : 'text-[#475569] hover:bg-[#F1F5F9]'
                }`}
              >
                <span>{tab.label}</span>
                <span className={`text-[10px] px-1.5 py-0.2 rounded-full tabular-nums ${
                  activeTab === tab.id
                    ? 'bg-white/20 text-white'
                    : 'bg-[#F1F5F9] text-[#64748B]'
                }`}>
                  {tab.count}
                </span>
              </button>
            ))}
          </div>

          {/* Ô tìm kiếm */}
          <div className="relative w-full md:w-72">
            <Search className="w-4 h-4 text-[#94A3B8] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
            <input
              type="text"
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              placeholder="Tìm theo mã HĐ, khách hàng..."
              className="w-full h-9 pl-9 pr-3 text-xs border border-[#CBD5E1] rounded-md bg-white text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0284C7]/20 focus:border-[#0284C7]"
            />
          </div>
        </div>
      </div>

      {/* Bảng dữ liệu đối soát cước & hồ sơ phê duyệt (DataGrid - DESIGN.md Mục 1) */}
      <div className="bg-white border border-[#E2E8F0] rounded-md shadow-sm overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left border-collapse">
            <thead>
              <tr className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569] text-xs font-semibold">
                <th className="py-3 px-4">Mã hồ sơ</th>
                <th className="py-3 px-4">Tên hợp đồng & Đối tác</th>
                <th className="py-3 px-4 text-right">Giá trị hợp đồng</th>
                <th className="py-3 px-4">Người phụ trách</th>
                <th className="py-3 px-4">Thời điểm gửi</th>
                <th className="py-3 px-4">Bước duyệt</th>
                <th className="py-3 px-4">Trạng thái</th>
                <th className="py-3 px-4 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E2E8F0] text-xs">
              {filteredList.length === 0 ? (
                <tr>
                  <td colSpan={8} className="py-12 text-center text-[#64748B]">
                    <FileText className="w-8 h-8 text-[#CBD5E1] mx-auto mb-2" />
                    <p className="font-medium">Không tìm thấy hồ sơ phù hợp</p>
                    <p className="text-[11px] mt-0.5">Vui lòng thay đổi từ khóa tìm kiếm hoặc chuyển tab bộ lọc.</p>
                  </td>
                </tr>
              ) : (
                filteredList.map((item) => (
                  <tr 
                    key={item.id} 
                    className="hover:bg-[#F1F5F9] transition-colors"
                  >
                    {/* Mã HĐ */}
                    <td className="py-3.5 px-4 font-bold text-[#0F172A] font-mono">
                      {item.id}
                    </td>

                    {/* Tên HĐ & Khách hàng */}
                    <td className="py-3.5 px-4 max-w-[260px]">
                      <p className="font-semibold text-[#0F172A] truncate">
                        {item.contractName}
                      </p>
                      <p className="text-[11px] text-[#64748B] truncate mt-0.5 flex items-center gap-1">
                        <Building2 className="w-3 h-3 text-[#94A3B8] shrink-0" />
                        {item.customer.name} · <span className="font-mono">{item.customer.taxCode}</span>
                      </p>
                    </td>

                    {/* Giá trị */}
                    <td className="py-3.5 px-4 text-right font-bold text-[#0F766E] tabular-nums whitespace-nowrap">
                      {item.value}
                    </td>

                    {/* Người phụ trách */}
                    <td className="py-3.5 px-4 text-[#334155] whitespace-nowrap">
                      <p className="font-medium text-[#0F172A]">{item.creator}</p>
                      <p className="text-[11px] text-[#64748B]">{item.department}</p>
                    </td>

                    {/* Ngày gửi */}
                    <td className="py-3.5 px-4 text-[#64748B] tabular-nums whitespace-nowrap">
                      {item.submittedAt}
                    </td>

                    {/* Bước duyệt hiện tại */}
                    <td className="py-3.5 px-4 whitespace-nowrap">
                      <span className="font-medium text-[#0F172A]">
                        {item.currentStepName}
                      </span>
                    </td>

                    {/* Badge trạng thái */}
                    <td className="py-3.5 px-4 whitespace-nowrap">
                      <Badge variant={item.statusBadge.type}>
                        {item.statusBadge.text}
                      </Badge>
                    </td>

                    {/* Nút hành động */}
                    <td className="py-3.5 px-4 text-right whitespace-nowrap">
                      <Button
                        variant={item.status === 'approved' ? 'secondary' : 'primary'}
                        size="sm"
                        onClick={() => navigate('/phe-duyet-ho-so', { state: { item } })}
                        className="inline-flex items-center gap-1"
                      >
                        <span>{item.status === 'approved' ? 'Xem lại' : 'Xử lý'}</span>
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
