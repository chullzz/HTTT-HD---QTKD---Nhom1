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
  UserCheck, 
  RotateCcw,
  Lock
} from 'lucide-react';
import Card from '../components/ui/Card';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import { useApprovalStore, resetApprovalStore, isItemInUserScope } from '../services/approvalStore';

export default function ApprovalInboxPage() {
  const navigate = useNavigate();
  const { dossiers, currentUser } = useApprovalStore();

  const [activeTab, setActiveTab] = useState('all');
  const [searchQuery, setSearchQuery] = useState('');

  const isLegal = currentUser?.roleCode === 'NV_PHAP_CHE';
  const isDirector = currentUser?.roleCode === 'GIAM_DOC';
  const isSales = currentUser?.roleCode === 'NV_KINH_DOANH' || currentUser?.roleCode === 'TP_KINH_DOANH';
  const isAdmin = currentUser?.roleCode === 'QUAN_TRI';

  // 1. Tập hồ sơ cơ sở của người dùng theo đúng PB-04 (dùng chung hàm isItemInUserScope)
  const scopedDossiers = useMemo(() => {
    return dossiers.filter(item => isItemInUserScope(item, currentUser));
  }, [dossiers, currentUser]);

  // 2. Lọc danh sách theo tab trạng thái và từ khóa tìm kiếm (bên trong phạm vi cho phép của PB-04)
  const filteredList = useMemo(() => {
    return scopedDossiers.filter((item) => {
      // Lọc theo tab
      if (activeTab === 'pending') {
        if (item.status !== 'pending_legal' && item.status !== 'pending_director') return false;
      } else if (activeTab === 'revision') {
        if (item.status !== 'revision_requested') return false;
      } else if (activeTab === 'approved') {
        if (item.status !== 'approved') return false;
      } else if (activeTab === 'rejected') {
        if (item.status !== 'rejected') return false;
      }

      // Tìm kiếm theo từ khóa
      if (searchQuery.trim()) {
        const q = searchQuery.toLowerCase();
        const matchId = item.id.toLowerCase().includes(q);
        const matchName = item.contractName.toLowerCase().includes(q);
        const matchCustomer = item.customer?.name?.toLowerCase().includes(q);
        const matchTax = item.customer?.taxCode?.includes(q);
        return matchId || matchName || matchCustomer || matchTax;
      }
      return true;
    });
  }, [scopedDossiers, activeTab, searchQuery]);

  // 3. Thống kê số liệu hiển thị trên Metric Strip (Standards #3: dùng chung logic)
  const stats = useMemo(() => {
    return {
      scopedTotal: scopedDossiers.length,
      pending: scopedDossiers.filter(i => i.status === 'pending_legal' || i.status === 'pending_director').length,
      revision: scopedDossiers.filter(i => i.status === 'revision_requested').length,
      approved: scopedDossiers.filter(i => i.status === 'approved').length,
      rejected: scopedDossiers.filter(i => i.status === 'rejected').length
    };
  }, [scopedDossiers]);

  // Cấu hình tabs tùy biến theo vai trò người dùng (PB-04)
  const availableTabs = useMemo(() => {
    if (isLegal || isDirector) {
      return [
        { id: 'all', label: 'Tất cả hồ sơ cần xử lý', count: stats.scopedTotal },
        { id: 'pending', label: 'Chờ thẩm định', count: stats.pending }
      ];
    }
    if (isSales) {
      return [
        { id: 'all', label: 'Tất cả hồ sơ của tôi', count: stats.scopedTotal },
        { id: 'pending', label: 'Đang chờ duyệt', count: stats.pending },
        { id: 'revision', label: 'Cần sửa đổi (Yêu cầu sửa)', count: stats.revision },
        { id: 'approved', label: 'Đã phê duyệt', count: stats.approved },
        { id: 'rejected', label: 'Bị từ chối', count: stats.rejected }
      ];
    }
    // Quản trị viên
    return [
      { id: 'all', label: 'Toàn bộ hồ sơ hệ thống', count: stats.scopedTotal },
      { id: 'pending', label: 'Đang chờ duyệt', count: stats.pending },
      { id: 'revision', label: 'Yêu cầu sửa', count: stats.revision },
      { id: 'approved', label: 'Đã duyệt', count: stats.approved },
      { id: 'rejected', label: 'Bị từ chối', count: stats.rejected }
    ];
  }, [isLegal, isDirector, isSales, stats]);

  // Ngoài dev chưa có đăng nhập thật (PB-07): không hiển thị dữ liệu theo danh tính giả
  if (!currentUser) {
    return (
      <div className="p-8 text-center bg-white rounded-md border border-[#E2E8F0]">
        <Lock className="w-12 h-12 text-[#CBD5E1] mx-auto mb-3" />
        <h2 className="text-base font-semibold text-[#0F172A]">Chưa đăng nhập</h2>
        <p className="text-xs text-[#64748B] mt-1">
          Đăng nhập giả chỉ bật ở môi trường dev. Đăng nhập thật sẽ có ở PB-07.
        </p>
      </div>
    );
  }

  return (
    <div className="space-y-6">
      {/* Tiêu đề trang & Thanh định danh vai trò */}
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <div className="flex items-center gap-2">
            <h1 className="text-xl sm:text-2xl font-bold font-heading text-[#0F172A]">
              Hồ sơ chờ phê duyệt
            </h1>
            <span className="px-2 py-0.5 rounded text-xs font-semibold bg-[#E0F2FE] text-[#0284C7] border border-[#BAE6FD]">
              PB-04
            </span>
          </div>
          <p className="text-xs text-[#475569] mt-1">
            {isLegal && 'Danh sách hồ sơ hợp đồng cần thẩm định pháp lý (Bước 1).'}
            {isDirector && 'Danh sách hồ sơ hợp đồng cần Ban Giám đốc xem xét phê duyệt (Bước 2).'}
            {isSales && 'Danh sách hồ sơ hợp đồng do bạn lập đang trong tiến trình phê duyệt nội bộ.'}
            {isAdmin && 'Toàn bộ hồ sơ phê duyệt hợp đồng trong hệ thống (Quyền quản trị).'}
          </p>
        </div>

        {/* Thông tin người đang đóng vai và nút reset */}
        <div className="flex flex-wrap items-center gap-2.5">
          <div className="px-3 py-1.5 rounded-md bg-white border border-[#CBD5E1] text-xs flex items-center gap-2">
            <span className="w-2 h-2 rounded-full bg-[#16A34A]"></span>
            <span className="text-[#64748B]">Đang đóng vai:</span>
            <span className="font-semibold text-[#0F172A]">{currentUser.fullName}</span>
            <span className="text-[#0F766E] font-medium">({currentUser.roleName})</span>
          </div>

          <button
            type="button"
            onClick={() => {
              if (window.confirm('Khôi phục danh sách hồ sơ về trạng thái mẫu ban đầu?')) {
                resetApprovalStore();
              }
            }}
            title="Khôi phục dữ liệu mẫu ban đầu"
            className="p-1.5 rounded-md text-[#64748B] hover:text-[#0F172A] hover:bg-white border border-transparent hover:border-[#CBD5E1] transition-colors"
          >
            <RotateCcw className="w-4 h-4" />
          </button>
        </div>
      </div>

      {/* Dải tóm lược chỉ số (Condensed Metric Strip - DESIGN.md Mục 6 - KHÔNG DÙNG SHADOW - Standards #2) */}
      <div className="bg-white border border-[#E2E8F0] rounded-md grid grid-cols-2 md:grid-cols-4 divide-x divide-y md:divide-y-0 divide-[#E2E8F0]">
        <div className="p-4 flex flex-col justify-between">
          <span className="text-xs font-semibold text-[#475569] tracking-wide">
            {isSales ? 'Hồ sơ của tôi' : 'Hồ sơ trong phạm vi duyệt'}
          </span>
          <div className="flex items-baseline gap-2 mt-2">
            <span className="text-2xl font-bold font-heading text-[#0F172A] tabular-nums">
              {stats.scopedTotal}
            </span>
            <span className="text-xs text-[#64748B]">hồ sơ</span>
          </div>
        </div>

        <div className="p-4 flex flex-col justify-between">
          <span className="text-xs font-semibold text-[#D97706] tracking-wide flex items-center gap-1.5">
            <span className="w-2 h-2 rounded-full bg-[#D97706]"></span>
            Cần xử lý
          </span>
          <div className="flex items-baseline gap-2 mt-2">
            <span className="text-2xl font-bold font-heading text-[#D97706] tabular-nums">
              {stats.pending}
            </span>
            <span className="text-xs text-[#64748B]">chờ duyệt</span>
          </div>
        </div>

        <div className="p-4 flex flex-col justify-between">
          <span className="text-xs font-semibold text-[#BE123C] tracking-wide flex items-center gap-1.5">
            <span className="w-2 h-2 rounded-full bg-[#E11D48]"></span>
            Yêu cầu sửa
          </span>
          <div className="flex items-baseline gap-2 mt-2">
            <span className="text-2xl font-bold font-heading text-[#BE123C] tabular-nums">
              {stats.revision}
            </span>
            <span className="text-xs text-[#64748B]">cần sửa</span>
          </div>
        </div>

        <div className="p-4 flex flex-col justify-between">
          <span className="text-xs font-semibold text-[#15803D] tracking-wide flex items-center gap-1.5">
            <span className="w-2 h-2 rounded-full bg-[#16A34A]"></span>
            Đã hoàn tất
          </span>
          <div className="flex items-baseline gap-2 mt-2">
            <span className="text-2xl font-bold font-heading text-[#15803D] tabular-nums">
              {stats.approved}
            </span>
            <span className="text-xs text-[#64748B]">đã duyệt</span>
          </div>
        </div>
      </div>

      {/* Bộ lọc và Tìm kiếm (KHÔNG DÙNG SHADOW - Standards #2) */}
      <div className="bg-white border border-[#E2E8F0] rounded-md p-4 space-y-3">
        <div className="flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
          {/* Tabs chuyển đổi trạng thái trong phạm vi phân quyền */}
          <div className="flex items-center gap-1.5 overflow-x-auto pb-1 md:pb-0 scrollbar-none">
            {availableTabs.map(tab => (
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
                <span className={`text-xs px-1.5 py-0.5 rounded-full tabular-nums ${
                  activeTab === tab.id
                    ? 'bg-white/20 text-white font-semibold'
                    : 'bg-[#F1F5F9] text-[#64748B]'
                }`}>
                  {tab.count}
                </span>
              </button>
            ))}
          </div>

          {/* Ô tìm kiếm */}
          <div className="relative w-full md:w-72 shrink-0">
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

      {/* Bảng dữ liệu đối soát cước & hồ sơ phê duyệt (DataGrid - DESIGN.md Mục 1 - KHÔNG DÙNG SHADOW - Standards #2) */}
      <div className="bg-white border border-[#E2E8F0] rounded-md overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left border-collapse">
            <thead>
              <tr className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569] text-xs font-semibold">
                <th className="py-3 px-4">Mã hồ sơ</th>
                <th className="py-3 px-4">Tên hợp đồng & Khách hàng</th>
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
                    <p className="font-medium text-xs">Không tìm thấy hồ sơ phù hợp</p>
                    <p className="text-xs text-[#64748B] mt-1">
                      {isLegal && 'Không có hồ sơ nào đang chờ Pháp chế thẩm định (Bước 1).'}
                      {isDirector && 'Không có hồ sơ nào đang chờ Giám đốc phê duyệt (Bước 2).'}
                      {isSales && 'Bạn hiện không có hồ sơ hợp đồng nào theo điều kiện tìm kiếm.'}
                      {isAdmin && 'Không tìm thấy hồ sơ nào.'}
                    </p>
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
                      <p className="text-xs text-[#64748B] truncate mt-0.5 flex items-center gap-1">
                        <Building2 className="w-3.5 h-3.5 text-[#94A3B8] shrink-0" />
                        {item.customer?.name} · <span className="font-mono">{item.customer?.taxCode}</span>
                      </p>
                    </td>

                    {/* Giá trị */}
                    <td className="py-3.5 px-4 text-right font-bold text-[#0F766E] tabular-nums whitespace-nowrap">
                      {item.value}
                    </td>

                    {/* Người phụ trách */}
                    <td className="py-3.5 px-4 text-[#334155] whitespace-nowrap">
                      <p className="font-medium text-[#0F172A]">{item.creator}</p>
                      <p className="text-xs text-[#64748B]">{item.department}</p>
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
                      <Badge status={item.status} text={item.statusBadge?.text} />
                    </td>

                    {/* Nút hành động */}
                    <td className="py-3.5 px-4 text-right whitespace-nowrap">
                      <Button
                        variant={item.status === 'approved' ? 'secondary' : 'primary'}
                        size="sm"
                        onClick={() => navigate('/phe-duyet-ho-so', { state: { item, dossierId: item.id } })}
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
