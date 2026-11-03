import React, { useState, useEffect } from 'react';
import { useNavigate, useLocation, useParams } from 'react-router';
import { 
  ArrowLeft, 
  CheckCircle2, 
  AlertTriangle, 
  FileEdit, 
  Ban, 
  ShieldCheck, 
  Calendar, 
  Building2, 
  FileText, 
  Download, 
  ExternalLink,
  Clock,
  UserCheck,
  Check,
  AlertCircle
} from 'lucide-react';
import Card from '../components/ui/Card';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import AlertBanner from '../components/ui/AlertBanner';
import ReasonModal from '../components/approval/ReasonModal';
import { MOCK_APPROVAL_INBOX, MOCK_CONTRACT } from '../data/mockData';

export default function ApprovalReviewPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const { id } = useParams();

  // Tìm hồ sơ hoặc dùng mặc định
  const initialItem = location.state?.item || MOCK_APPROVAL_INBOX.find(i => i.id === id) || MOCK_APPROVAL_INBOX[0];

  // State hồ sơ đang xử lý
  const [dossier, setDossier] = useState(initialItem);
  const [activePreset, setActivePreset] = useState(initialItem.status === 'pending_director' ? 'director' : 'legal');
  const [alertInfo, setAlertInfo] = useState(null);

  // State Modal Lý do
  const [reasonModalConfig, setReasonModalConfig] = useState({
    isOpen: false,
    actionType: 'revision' // 'revision' | 'reject'
  });

  // Áp dụng các Preset để test nhanh (PB-05 và PB-06)
  const applyPreset = (presetKey) => {
    setActivePreset(presetKey);
    setAlertInfo(null);

    if (presetKey === 'legal') {
      setDossier({
        ...initialItem,
        id: 'HD-2026-0086',
        contractName: 'Vận chuyển container nội địa',
        currentStep: 1,
        currentStepName: 'Bước 1: Pháp chế kiểm tra',
        assignedRoleName: 'Nhân viên Pháp chế',
        status: 'pending_legal',
        statusBadge: { text: 'Chờ Pháp chế', type: 'warning' },
        history: [
          { step: 0, action: 'Gửi duyệt', actor: 'Nguyễn Minh Anh', role: 'Nhân viên Kinh doanh', time: '28/10/2026 · 14:15', note: 'Kính trình Pháp chế kiểm tra và chuyển Ban Giám đốc phê duyệt.' }
        ]
      });
    } else if (presetKey === 'director') {
      setDossier({
        ...initialItem,
        id: 'HD-2026-0086',
        contractName: 'Vận chuyển container nội địa',
        currentStep: 2,
        currentStepName: 'Bước 2: Ban Giám đốc phê duyệt',
        assignedRoleName: 'Giám đốc',
        status: 'pending_director',
        statusBadge: { text: 'Chờ Giám đốc duyệt', type: 'warning' },
        history: [
          { step: 0, action: 'Gửi duyệt', actor: 'Nguyễn Minh Anh', role: 'Nhân viên Kinh doanh', time: '28/10/2026 · 14:15', note: 'Kính trình Pháp chế kiểm tra.' },
          { step: 1, action: 'Đồng ý', actor: 'Phạm Quốc Minh', role: 'Nhân viên Pháp chế', time: '28/10/2026 · 16:30', note: 'Đã rà soát các điều khoản thanh toán và giới hạn trách nhiệm. Kính trình Giám đốc phê duyệt.' }
        ]
      });
    } else if (presetKey === 'approved') {
      setDossier({
        ...initialItem,
        id: 'HD-2026-0086',
        contractName: 'Vận chuyển container nội địa',
        currentStep: 2,
        currentStepName: 'Hoàn tất phê duyệt',
        assignedRoleName: 'Giám đốc',
        status: 'approved',
        statusBadge: { text: 'Đã duyệt', type: 'success' },
        history: [
          { step: 0, action: 'Gửi duyệt', actor: 'Nguyễn Minh Anh', role: 'Nhân viên Kinh doanh', time: '28/10/2026 · 14:15', note: 'Kính trình phê duyệt hợp đồng.' },
          { step: 1, action: 'Đồng ý', actor: 'Phạm Quốc Minh', role: 'Nhân viên Pháp chế', time: '28/10/2026 · 16:30', note: 'Đạt chuẩn pháp lý.' },
          { step: 2, action: 'Phê duyệt', actor: 'Hoàng Đức Hùng', role: 'Giám đốc', time: '29/10/2026 · 09:00', note: 'Đồng ý ban hành hợp đồng dịch vụ vận chuyển.' }
        ]
      });
    } else if (presetKey === 'revision') {
      setDossier({
        ...initialItem,
        id: 'HD-2026-0086',
        contractName: 'Vận chuyển container nội địa',
        currentStep: 1,
        currentStepName: 'Yêu cầu sửa đổi',
        assignedRoleName: 'Nhân viên Kinh doanh',
        status: 'revision_requested',
        statusBadge: { text: 'Yêu cầu sửa', type: 'error' },
        history: [
          { step: 0, action: 'Gửi duyệt', actor: 'Nguyễn Minh Anh', role: 'Nhân viên Kinh doanh', time: '28/10/2026 · 14:15', note: 'Kính trình phê duyệt hợp đồng.' },
          { step: 1, action: 'Yêu cầu sửa', actor: 'Phạm Quốc Minh', role: 'Nhân viên Pháp chế', time: '28/10/2026 · 15:45', note: 'Thiếu phụ lục đơn giá cho các tuyến phát sinh và thiếu điều khoản phạt chậm thanh toán.' }
        ]
      });
    }
  };

  // Hành động của Pháp chế: Đồng ý (PB-05)
  const handleLegalApprove = () => {
    setDossier(prev => ({
      ...prev,
      currentStep: 2,
      currentStepName: 'Bước 2: Ban Giám đốc phê duyệt',
      assignedRoleName: 'Giám đốc',
      status: 'pending_director',
      statusBadge: { text: 'Chờ Giám đốc duyệt', type: 'warning' },
      history: [
        ...prev.history,
        {
          step: 1,
          action: 'Đồng ý',
          actor: 'Phạm Quốc Minh (Đang đóng vai)',
          role: 'Nhân viên Pháp chế',
          time: 'Vừa xong',
          note: 'Đã hoàn tất thẩm định tính pháp lý và điều khoản hợp đồng. Đạt yêu cầu trình Ban Giám đốc.'
        }
      ]
    }));
    setActivePreset('director');
    setAlertInfo({
      type: 'success',
      title: 'Pháp chế đã đồng ý thông qua hồ sơ',
      message: 'Hồ sơ hợp đồng đã hoàn thành Bước 1 và được tự động chuyển sang Bước 2 cho Ban Giám đốc xem xét.'
    });
  };

  // Hành động của Ban Giám đốc: Phê duyệt (PB-06)
  const handleDirectorApprove = () => {
    setDossier(prev => ({
      ...prev,
      status: 'approved',
      currentStepName: 'Hoàn tất phê duyệt',
      statusBadge: { text: 'Đã duyệt', type: 'success' },
      history: [
        ...prev.history,
        {
          step: 2,
          action: 'Phê duyệt',
          actor: 'Hoàng Đức Hùng (Đang đóng vai)',
          role: 'Giám đốc',
          time: 'Vừa xong',
          note: 'Phê duyệt ban hành hợp đồng dịch vụ kinh doanh. Chúc mừng các bộ phận đã hoàn tất quy trình.'
        }
      ]
    }));
    setActivePreset('approved');
    setAlertInfo({
      type: 'success',
      title: 'Hợp đồng đã được Giám đốc phê duyệt thành công!',
      message: 'Hồ sơ đã chính thức chuyển sang trạng thái "Đã duyệt" (Approved) theo đúng quy trình nội bộ Sprint 1.'
    });
  };

  // Xử lý khi xác nhận Modal Lý do (Yêu cầu sửa hoặc Từ chối)
  const handleConfirmReason = (reasonText) => {
    const isRevision = reasonModalConfig.actionType === 'revision';
    
    if (isRevision) {
      setDossier(prev => ({
        ...prev,
        status: 'revision_requested',
        currentStepName: 'Yêu cầu sửa đổi',
        statusBadge: { text: 'Yêu cầu sửa', type: 'error' },
        history: [
          ...prev.history,
          {
            step: prev.currentStep,
            action: 'Yêu cầu sửa',
            actor: prev.currentStep === 1 ? 'Phạm Quốc Minh' : 'Hoàng Đức Hùng',
            role: prev.currentStep === 1 ? 'Nhân viên Pháp chế' : 'Giám đốc',
            time: 'Vừa xong',
            note: reasonText
          }
        ]
      }));
      setActivePreset('revision');
      setAlertInfo({
        type: 'warning',
        title: 'Đã gửi yêu cầu sửa đổi hồ sơ',
        message: 'Hồ sơ đã được hoàn trả về cho Nhân viên Kinh doanh phụ trách kèm lý do giải trình.'
      });
    } else {
      setDossier(prev => ({
        ...prev,
        status: 'rejected',
        currentStepName: 'Hồ sơ bị từ chối',
        statusBadge: { text: 'Từ chối', type: 'error' },
        history: [
          ...prev.history,
          {
            step: prev.currentStep,
            action: 'Từ chối',
            actor: prev.currentStep === 1 ? 'Phạm Quốc Minh' : 'Hoàng Đức Hùng',
            role: prev.currentStep === 1 ? 'Nhân viên Pháp chế' : 'Giám đốc',
            time: 'Vừa xong',
            note: reasonText
          }
        ]
      }));
      setAlertInfo({
        type: 'error',
        title: 'Đã từ chối phê duyệt hồ sơ',
        message: 'Theo ADR 0004, hồ sơ đã bị chấm dứt vĩnh viễn và không thể gửi duyệt lại.'
      });
    }
  };

  const isLegalStep = dossier.status === 'pending_legal';
  const isDirectorStep = dossier.status === 'pending_director';
  const isFinished = dossier.status === 'approved' || dossier.status === 'rejected';

  return (
    <div className="space-y-6">
      {/* Thanh công cụ Preset kiểm thử dữ liệu */}
      <div className="bg-[#F8FAFC] border border-[#CBD5E1] rounded-md p-3 flex flex-col md:flex-row md:items-center justify-between gap-3 shadow-xs">
        <div className="flex items-center gap-2 text-xs font-semibold text-[#0F172A]">
          <span className="text-base">🧪</span>
          <span>Kịch bản kiểm thử thẩm định (TASK-05):</span>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            onClick={() => applyPreset('legal')}
            className={`px-3 py-1 rounded text-xs font-medium transition-colors border ${
              activePreset === 'legal'
                ? 'bg-[#0F766E] text-white border-[#0F766E]'
                : 'bg-white text-[#334155] border-[#CBD5E1] hover:bg-[#F1F5F9]'
            }`}
          >
            1. Pháp chế kiểm tra (PB-05)
          </button>
          <button
            type="button"
            onClick={() => applyPreset('director')}
            className={`px-3 py-1 rounded text-xs font-medium transition-colors border ${
              activePreset === 'director'
                ? 'bg-[#0F766E] text-white border-[#0F766E]'
                : 'bg-white text-[#334155] border-[#CBD5E1] hover:bg-[#F1F5F9]'
            }`}
          >
            2. Ban Giám đốc duyệt (PB-06)
          </button>
          <button
            type="button"
            onClick={() => applyPreset('approved')}
            className={`px-3 py-1 rounded text-xs font-medium transition-colors border ${
              activePreset === 'approved'
                ? 'bg-[#15803D] text-white border-[#15803D]'
                : 'bg-white text-[#334155] border-[#CBD5E1] hover:bg-[#F1F5F9]'
            }`}
          >
            3. Đã duyệt hoàn tất
          </button>
          <button
            type="button"
            onClick={() => applyPreset('revision')}
            className={`px-3 py-1 rounded text-xs font-medium transition-colors border ${
              activePreset === 'revision'
                ? 'bg-[#B45309] text-white border-[#B45309]'
                : 'bg-white text-[#334155] border-[#CBD5E1] hover:bg-[#F1F5F9]'
            }`}
          >
            4. Yêu cầu sửa đổi
          </button>
        </div>
      </div>

      {/* Thông báo Alert Banner khi thực hiện thao tác */}
      {alertInfo && (
        <AlertBanner
          type={alertInfo.type}
          title={alertInfo.title}
          message={alertInfo.message}
        />
      )}

      {/* Header trang */}
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <button
            type="button"
            onClick={() => navigate('/ho-so-cho-duyet')}
            className="inline-flex items-center gap-1.5 text-xs font-semibold text-[#0F766E] hover:underline mb-2"
          >
            <ArrowLeft className="w-3.5 h-3.5" />
            Quay lại danh sách hồ sơ chờ duyệt
          </button>
          <div className="flex flex-wrap items-center gap-3">
            <h1 className="text-xl sm:text-2xl font-bold font-heading text-[#0F172A]">
              {dossier.contractName}
            </h1>
            <span className="text-sm font-bold text-[#64748B] font-mono">
              ({dossier.id})
            </span>
            <Badge variant={dossier.statusBadge.type}>
              {dossier.statusBadge.text}
            </Badge>
          </div>
          <p className="text-xs text-[#475569] mt-1">
            Người phụ trách: <span className="font-semibold text-[#0F172A]">{dossier.creator}</span> ({dossier.department}) · Gửi lúc: <span className="tabular-nums">{dossier.submittedAt}</span>
          </p>
        </div>
      </div>

      {/* Khung nội dung 2 cột (Layout 1440px chuẩn DESIGN.md) */}
      <div className="flex flex-col lg:flex-row items-start gap-6">
        {/* Cột trái: Chi tiết nội dung hợp đồng & Tiến trình (Main Canvas) */}
        <div className="w-full lg:flex-1 space-y-6 min-w-0">
          
          {/* Card 1: Thông tin giá trị & Pháp lý doanh nghiệp */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 shadow-sm space-y-4">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9] flex items-center justify-between">
              <span>Thông tin hợp đồng & Đối tác</span>
              <span className="text-xs font-normal text-[#64748B]">Mã hồ sơ: {dossier.id}</span>
            </h2>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md">
                <span className="text-xs text-[#64748B] block mb-1">Giá trị hợp đồng:</span>
                <span className="text-lg font-bold font-heading text-[#0F766E] tabular-nums">
                  {dossier.value}
                </span>
              </div>

              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md">
                <span className="text-xs text-[#64748B] block mb-1">Ngày bắt đầu hiệu lực:</span>
                <span className="text-sm font-semibold text-[#0F172A] tabular-nums flex items-center gap-1.5 mt-1">
                  <Calendar className="w-4 h-4 text-[#64748B]" />
                  01/11/2026
                </span>
              </div>

              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md">
                <span className="text-xs text-[#64748B] block mb-1">Ngày kết thúc hợp đồng:</span>
                <span className="text-sm font-semibold text-[#0F172A] tabular-nums flex items-center gap-1.5 mt-1">
                  <Calendar className="w-4 h-4 text-[#64748B]" />
                  31/10/2027
                </span>
              </div>
            </div>

            {/* Thông tin đối tác khách hàng */}
            <div className="border border-[#E2E8F0] rounded-md p-4 bg-white">
              <div className="flex items-start gap-3">
                <div className="w-9 h-9 rounded bg-[#E0F2FE] text-[#0284C7] flex items-center justify-center shrink-0">
                  <Building2 className="w-5 h-5" />
                </div>
                <div className="space-y-1">
                  <h3 className="text-sm font-bold text-[#0F172A]">
                    {dossier.customer.name}
                  </h3>
                  <p className="text-xs text-[#475569]">
                    Mã khách hàng: <span className="font-semibold text-[#0F172A] font-mono">{dossier.customer.id}</span> · Mã số thuế: <span className="font-semibold text-[#0F172A] font-mono">{dossier.customer.taxCode}</span>
                  </p>
                  <p className="text-xs text-[#64748B]">
                    Người đại diện: <span className="text-[#0F172A] font-medium">{dossier.customer.representative}</span> ({dossier.customer.position}) · SĐT: <span className="tabular-nums">{dossier.customer.phone}</span>
                  </p>
                </div>
              </div>
            </div>
          </div>

          {/* Card 2: Điều khoản dịch vụ & Điều khoản thanh toán */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 shadow-sm space-y-4">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
              Điều khoản hợp đồng dịch vụ
            </h2>

            <div>
              <h4 className="text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1.5">
                1. Điều khoản dịch vụ logistics:
              </h4>
              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md text-xs leading-relaxed text-[#1E293B]">
                {MOCK_CONTRACT.serviceTerms}
              </div>
            </div>

            <div>
              <h4 className="text-xs font-semibold text-[#475569] uppercase tracking-wider mb-1.5">
                2. Điều khoản thanh toán & công nợ:
              </h4>
              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md text-xs leading-relaxed text-[#1E293B]">
                {MOCK_CONTRACT.paymentTerms}
              </div>
            </div>
          </div>

          {/* Card 3: Danh sách tệp đính kèm thẩm định */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 shadow-sm space-y-3">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9] flex items-center justify-between">
              <span>Tệp đính kèm hồ sơ ({MOCK_CONTRACT.attachments?.length || 2})</span>
              <span className="text-xs text-[#0284C7] font-medium">Lưu trữ máy chủ</span>
            </h2>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {(MOCK_CONTRACT.attachments || []).map((file, idx) => (
                <div key={idx} className="flex items-center justify-between p-3 border border-[#E2E8F0] rounded-md hover:border-[#CBD5E1] transition-colors bg-[#F8FAFC]">
                  <div className="flex items-center gap-2.5 min-w-0">
                    <FileText className="w-5 h-5 text-[#0F766E] shrink-0" />
                    <div className="min-w-0">
                      <p className="text-xs font-semibold text-[#0F172A] truncate">
                        {file.name}
                      </p>
                      <p className="text-[11px] text-[#64748B] tabular-nums">
                        {file.size} · Tải lên: {file.uploadDate}
                      </p>
                    </div>
                  </div>
                  <button
                    type="button"
                    title="Tải về tệp"
                    className="w-8 h-8 rounded flex items-center justify-center text-[#64748B] hover:text-[#0F172A] hover:bg-white border border-transparent hover:border-[#E2E8F0] transition-colors shrink-0"
                  >
                    <Download className="w-4 h-4" />
                  </button>
                </div>
              ))}
            </div>
          </div>

          {/* Card 4: Tiến trình & Lịch sử phê duyệt (Timeline) */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 shadow-sm space-y-4">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
              Nhật ký tiến trình phê duyệt (Approval History)
            </h2>

            <div className="relative border-l-2 border-[#E2E8F0] ml-3.5 space-y-6 py-2">
              {dossier.history.map((log, index) => (
                <div key={index} className="relative pl-6">
                  {/* Dot chỉ báo */}
                  <div className={`absolute -left-[9px] top-0.5 w-4 h-4 rounded-full border-2 border-white flex items-center justify-center ${
                    log.action === 'Phê duyệt' || log.action === 'Đồng ý'
                      ? 'bg-[#16A34A]'
                      : log.action === 'Yêu cầu sửa' || log.action === 'Từ chối'
                      ? 'bg-[#E11D48]'
                      : 'bg-[#0284C7]'
                  }`}>
                    <Check className="w-2.5 h-2.5 text-white" />
                  </div>

                  <div className="space-y-1">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <p className="text-xs font-bold text-[#0F172A]">
                        {log.action} · {log.actor}
                      </p>
                      <span className="text-[11px] text-[#64748B] tabular-nums">
                        {log.time}
                      </span>
                    </div>
                    <p className="text-xs text-[#475569] font-medium">
                      Vai trò: {log.role}
                    </p>
                    {log.note && (
                      <div className="mt-1.5 p-2.5 rounded bg-[#F8FAFC] border border-[#E2E8F0] text-xs text-[#334155] leading-relaxed">
                        "{log.note}"
                      </div>
                    )}
                  </div>
                </div>
              ))}
            </div>
          </div>

        </div>

        {/* Cột phải: Thanh hành động phê duyệt (Sticky Action Panel 320px) */}
        <div className="w-full lg:w-[320px] shrink-0 space-y-5 lg:sticky lg:top-4">
          
          {/* Khối thông tin quyền thẩm định */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-4 shadow-sm space-y-3">
            <h3 className="text-xs font-semibold text-[#475569] uppercase tracking-wider flex items-center gap-1.5">
              <ShieldCheck className="w-4 h-4 text-[#0F766E]" />
              Thẩm quyền phê duyệt
            </h3>
            
            <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md space-y-2">
              <div className="flex items-center justify-between text-xs">
                <span className="text-[#64748B]">Bước hiện tại:</span>
                <span className="font-bold text-[#0F172A]">
                  {dossier.currentStep === 1 ? 'Bước 1 / 2' : 'Bước 2 / 2'}
                </span>
              </div>
              <div className="flex items-center justify-between text-xs">
                <span className="text-[#64748B]">Đơn vị phụ trách:</span>
                <span className="font-semibold text-[#0F766E]">
                  {dossier.assignedRoleName}
                </span>
              </div>
            </div>

            <p className="text-[11px] text-[#64748B] leading-relaxed">
              {isLegalStep && 'Nhân viên Pháp chế thẩm định các điều khoản và quyền hạn trước khi chuyển Ban Giám đốc.'}
              {isDirectorStep && 'Giám đốc có thẩm quyền cao nhất phê duyệt chính thức ban hành hợp đồng dịch vụ.'}
              {isFinished && 'Hồ sơ đã kết thúc chu trình phê duyệt của Sprint 1.'}
            </p>
          </div>

          {/* Khối nút thao tác phê duyệt */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-4 shadow-sm space-y-3">
            <h3 className="text-xs font-semibold text-[#0F172A] border-b border-[#F1F5F9] pb-2">
              Hành động xử lý hồ sơ
            </h3>

            {/* Trường hợp: Bước 1 Pháp chế kiểm tra (PB-05) */}
            {isLegalStep && (
              <div className="space-y-2.5">
                <Button
                  variant="primary"
                  onClick={handleLegalApprove}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <CheckCircle2 className="w-4 h-4" />
                  Đồng ý (Chuyển Ban Giám đốc)
                </Button>

                <Button
                  variant="secondary"
                  onClick={() => setReasonModalConfig({ isOpen: true, actionType: 'revision' })}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <FileEdit className="w-4 h-4 text-[#D97706]" />
                  Yêu cầu sửa đổi
                </Button>

                <Button
                  variant="destructive"
                  onClick={() => setReasonModalConfig({ isOpen: true, actionType: 'reject' })}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <Ban className="w-4 h-4" />
                  Từ chối hồ sơ
                </Button>
              </div>
            )}

            {/* Trường hợp: Bước 2 Ban Giám đốc duyệt (PB-06) */}
            {isDirectorStep && (
              <div className="space-y-2.5">
                <Button
                  variant="primary"
                  onClick={handleDirectorApprove}
                  className="w-full flex items-center justify-center gap-2 !bg-[#15803D] hover:!bg-[#166534]"
                >
                  <ShieldCheck className="w-4 h-4" />
                  Phê duyệt hợp đồng (Hoàn tất)
                </Button>

                <Button
                  variant="secondary"
                  onClick={() => setReasonModalConfig({ isOpen: true, actionType: 'revision' })}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <FileEdit className="w-4 h-4 text-[#D97706]" />
                  Yêu cầu sửa đổi
                </Button>

                <Button
                  variant="destructive"
                  onClick={() => setReasonModalConfig({ isOpen: true, actionType: 'reject' })}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <Ban className="w-4 h-4" />
                  Từ chối hồ sơ
                </Button>
              </div>
            )}

            {/* Trường hợp: Đã duyệt xong hoặc Từ chối */}
            {isFinished && (
              <div className="space-y-3">
                <div className={`p-3 rounded-md text-xs font-medium text-center ${
                  dossier.status === 'approved' 
                    ? 'bg-[#F0FDF4] text-[#15803D] border border-[#BBF7D0]' 
                    : 'bg-[#FFF1F2] text-[#9F1239] border border-[#FECDD3]'
                }`}>
                  {dossier.status === 'approved' 
                    ? '✓ Hợp đồng đã được phê duyệt ban hành' 
                    : '✗ Hồ sơ đã bị từ chối'}
                </div>
                <Button
                  variant="secondary"
                  onClick={() => navigate('/ho-so-cho-duyet')}
                  className="w-full text-center"
                >
                  Quay về danh sách
                </Button>
              </div>
            )}

            {/* Trường hợp: Yêu cầu sửa đổi */}
            {dossier.status === 'revision_requested' && (
              <div className="space-y-3">
                <div className="p-3 rounded-md text-xs font-medium text-center bg-[#FFFBEB] text-[#92400E] border border-[#FDE68A]">
                  Hồ sơ đang chờ Kinh doanh sửa đổi
                </div>
                <Button
                  variant="secondary"
                  onClick={() => navigate('/hop-dong')}
                  className="w-full text-center"
                >
                  Mở form hợp đồng để sửa
                </Button>
              </div>
            )}
          </div>

          {/* Ghi chú quy tắc Sprint 1 */}
          <div className="p-3 rounded-md bg-[#F8FAFC] border border-[#E2E8F0] text-[11px] text-[#64748B] space-y-1.5 leading-relaxed">
            <p className="font-semibold text-[#0F172A]">Ràng buộc hệ thống:</p>
            <p>• Từ chối hồ sơ sẽ đóng vĩnh viễn (ADR 0004).</p>
            <p>• Yêu cầu sửa bắt buộc giải trình lý do (APR-03).</p>
            <p>• Người lập hợp đồng không được tự duyệt (APR-02).</p>
          </div>
        </div>
      </div>

      {/* Modal nhập lý do (Bắt buộc tối thiểu 10 ký tự) */}
      <ReasonModal
        isOpen={reasonModalConfig.isOpen}
        actionType={reasonModalConfig.actionType}
        contractCode={dossier.id}
        onClose={() => setReasonModalConfig({ ...reasonModalConfig, isOpen: false })}
        onConfirm={handleConfirmReason}
      />
    </div>
  );
}
