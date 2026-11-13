import React, { useState, useMemo } from 'react';
import { useNavigate, useLocation, useParams, useSearchParams } from 'react-router';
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
  AlertCircle,
  Lock,
  User,
  RotateCcw
} from 'lucide-react';
import Card from '../components/ui/Card';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import AlertBanner from '../components/ui/AlertBanner';
import ReasonModal from '../components/approval/ReasonModal';
import ApprovalInstanceReview from '../components/approval/ApprovalInstanceReview';
import { 
  useApprovalStore, 
  approveDossier, 
  reviewRejectOrRevision, 
  switchCurrentUser,
  MOCK_USERS,
  resetApprovalStore,
  isItemInUserScope,
  isDossierSubmitter,
  canUserApproveStep
} from '../services/approvalStore';

const GUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export default function ApprovalReviewPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const { id } = useParams();
  const [searchParams] = useSearchParams();

  const { dossiers, currentUser } = useApprovalStore();

  // Chỉ xét các hồ sơ thuộc phạm vi thẩm quyền của người dùng hiện tại (PB-04, Spec #3 review lượt 3)
  const scopedDossiers = useMemo(() => {
    return dossiers.filter(item => isItemInUserScope(item, currentUser));
  }, [dossiers, currentUser]);

  const [alertInfo, setAlertInfo] = useState(null);

  // State Modal Lý do (Yêu cầu sửa / Từ chối)
  const [reasonModalConfig, setReasonModalConfig] = useState({
    isOpen: false,
    actionType: 'revision' // 'revision' | 'reject'
  });

  // Lượt duyệt thật của backend (TASK-11): trang xem và xử lý qua API, không dùng dữ liệu mô phỏng.
  // Mở từ danh sách bằng ?instance=<guid> hoặc state { instanceId }; giữ nguyên trang mô phỏng
  // TASK-05 cho các hồ sơ demo chưa có Lượt duyệt thật (danh sách thật thuộc TASK-09).
  const instanceId =
    searchParams.get('instance') ||
    location.state?.instanceId ||
    (id && GUID_PATTERN.test(id) ? id : null);

  if (instanceId) {
    return <ApprovalInstanceReview instanceId={instanceId} />;
  }

  // Xác định hồ sơ mục tiêu: từ state route, từ params id, hoặc hồ sơ đầu tiên trong phạm vi
  const requestedId = location.state?.dossierId || location.state?.item?.id || id || null;
  const currentDossier = requestedId
    ? dossiers.find(i => i.id === requestedId)
    : scopedDossiers[0];
  const isOutOfScope = Boolean(currentDossier) && !isItemInUserScope(currentDossier, currentUser);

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

  if (!currentDossier) {
    return (
      <div className="p-8 text-center bg-white rounded-md border border-[#E2E8F0]">
        <FileText className="w-12 h-12 text-[#CBD5E1] mx-auto mb-3" />
        <h2 className="text-base font-semibold text-[#0F172A]">Không có hồ sơ trong phạm vi duyệt</h2>
        <p className="text-xs text-[#64748B] mt-1 mb-4">
          Hiện không có hồ sơ nào trong phạm vi duyệt của {currentUser.fullName} ({currentUser.roleName}).
        </p>
        <Button variant="primary" size="sm" onClick={() => navigate('/ho-so-cho-duyet')}>
          Quay lại danh sách
        </Button>
      </div>
    );
  }

  if (isOutOfScope) {
    // Vừa xử lý xong nên hồ sơ đã rời bước của mình: hiển thị xác nhận thay vì báo ngoài phạm vi
    if (alertInfo && alertInfo.dossierId === currentDossier.id) {
      return (
        <div className="space-y-4">
          <AlertBanner type={alertInfo.type} title={alertInfo.title} message={alertInfo.message} />
          <div className="p-8 text-center bg-white rounded-md border border-[#E2E8F0]">
            <CheckCircle2 className="w-12 h-12 text-[#16A34A] mx-auto mb-3" />
            <h2 className="text-base font-semibold text-[#0F172A]">Đã xử lý hồ sơ {currentDossier.id}</h2>
            <p className="text-xs text-[#64748B] mt-1 mb-4">
              Hồ sơ đã rời bước duyệt của bạn nên không còn trong danh sách chờ xử lý.
            </p>
            <Button variant="primary" size="sm" onClick={() => navigate('/ho-so-cho-duyet')}>
              Quay lại danh sách
            </Button>
          </div>
        </div>
      );
    }

    return (
      <div className="p-8 text-center bg-white rounded-md border border-[#E2E8F0]">
        <Lock className="w-12 h-12 text-[#CBD5E1] mx-auto mb-3" />
        <h2 className="text-base font-semibold text-[#0F172A]">Hồ sơ ngoài phạm vi duyệt</h2>
        <p className="text-xs text-[#64748B] mt-1 mb-4">
          {isDossierSubmitter(currentDossier, currentUser)
            ? 'Bạn là người Gửi duyệt hồ sơ này nên không được xem hoặc xử lý bước duyệt của chính mình (ADR 0006).'
            : `Hồ sơ ${currentDossier.id} không thuộc phạm vi duyệt của ${currentUser.fullName} (${currentUser.roleName}).`}
        </p>
        <Button variant="primary" size="sm" onClick={() => navigate('/ho-so-cho-duyet')}>
          Quay lại danh sách
        </Button>
      </div>
    );
  }

  // Phân quyền theo vai trò (PB-04 & FR-004)
  const isLegalStep = currentDossier.status === 'pending_legal';
  const isDirectorStep = currentDossier.status === 'pending_director';
  const isFinished = currentDossier.status === 'approved' || currentDossier.status === 'rejected';
  const isRevision = currentDossier.status === 'revision_requested';

  const userIsLegal = currentUser.roleCode === 'NV_PHAP_CHE';
  const userIsDirector = currentUser.roleCode === 'GIAM_DOC';
  const userIsAdmin = currentUser.roleCode === 'QUAN_TRI';
  const userIsSubmitter = isDossierSubmitter(currentDossier, currentUser);

  // Kiểm tra quyền thao tác ở bước hiện tại: đúng vai trò của bước và không phải người Gửi duyệt (PB-06 & ADR 0006)
  const canApproveCurrentStep = canUserApproveStep(currentDossier, currentUser);

  // Hành động của Pháp chế: Đồng ý (PB-05)
  const handleLegalApprove = () => {
    if (!canApproveCurrentStep) return;
    const updated = approveDossier(currentDossier.id, currentUser, 'Đã thẩm định các điều khoản pháp lý và giới hạn trách nhiệm. Kính trình Giám đốc phê duyệt.');
    if (updated) {
      setAlertInfo({
        dossierId: currentDossier.id,
        type: 'success',
        title: 'Pháp chế đã đồng ý thông qua hồ sơ',
        message: 'Hồ sơ đã được lưu vào hệ thống và tự động chuyển sang Bước 2 cho Ban Giám đốc phê duyệt.'
      });
    }
  };

  // Hành động của Ban Giám đốc: Phê duyệt (PB-06)
  const handleDirectorApprove = () => {
    if (!canApproveCurrentStep) return;
    const updated = approveDossier(currentDossier.id, currentUser, 'Phê duyệt ban hành hợp đồng dịch vụ logistics.');
    if (updated) {
      setAlertInfo({
        dossierId: currentDossier.id,
        type: 'success',
        title: 'Giám đốc đã phê duyệt ban hành hợp đồng thành công!',
        message: 'Hồ sơ đã hoàn tất quy trình phê duyệt nội bộ của Sprint 1 và chuyển sang trạng thái "Đã duyệt" (Approved).'
      });
    }
  };

  // Xử lý xác nhận Modal Lý do: gom logic lặp theo review comment #5
  const handleConfirmReason = (reasonText) => {
    const actionType = reasonModalConfig.actionType;
    const updated = reviewRejectOrRevision(currentDossier.id, actionType, reasonText, currentUser);
    if (updated) {
      if (actionType === 'revision') {
        setAlertInfo({
          dossierId: currentDossier.id,
          type: 'warning',
          title: 'Đã gửi yêu cầu sửa đổi hồ sơ',
          message: 'Hồ sơ đã được hoàn trả về cho Nhân viên Kinh doanh phụ trách kèm lý do giải trình chi tiết.'
        });
      } else {
        setAlertInfo({
          dossierId: currentDossier.id,
          type: 'error',
          title: 'Đã từ chối phê duyệt hồ sơ',
          message: 'Theo ADR 0004 và CONTEXT.md, hồ sơ đã kết thúc ở trạng thái Từ chối vĩnh viễn và không thể gửi duyệt lại.'
        });
      }
    }
  };

  return (
    <div className="space-y-6">
      {/* Thanh định danh người đang đóng vai & Chuyển vai trò nhanh để kiểm thử (PB-04 & FR-004) */}
      <div className="bg-[#F8FAFC] border border-[#CBD5E1] rounded-md p-3 flex flex-col md:flex-row md:items-center justify-between gap-3">
        <div className="flex items-center gap-2 text-xs">
          <User className="w-4 h-4 text-[#0F766E]" />
          <span className="text-[#64748B]">Đang đóng vai:</span>
          <span className="font-bold text-[#0F172A]">{currentUser.fullName}</span>
          <span className="px-2 py-0.5 rounded text-xs font-semibold bg-[#E0F2FE] text-[#0284C7] border border-[#BAE6FD]">
            {currentUser.roleName}
          </span>
        </div>

        {/* Chuyển nhanh vai trò chỉ dành cho môi trường dev (đăng nhập giả Sprint 1) */}
        {import.meta.env.DEV && (
          <div className="flex flex-wrap items-center gap-2 text-xs">
            <span className="text-[#64748B] font-medium hidden sm:inline">Chuyển vai trò test:</span>
            <button
              type="button"
              onClick={() => switchCurrentUser(MOCK_USERS[3].id)} // Phạm Quốc Minh - Pháp chế
              className={`px-2.5 py-1 rounded text-xs font-medium transition-colors border ${
                userIsLegal
                  ? 'bg-[#0F766E] text-white border-[#0F766E]'
                  : 'bg-white text-[#334155] border-[#CBD5E1] hover:bg-[#F1F5F9]'
              }`}
            >
              Pháp chế (Minh)
            </button>
            <button
              type="button"
              onClick={() => switchCurrentUser(MOCK_USERS[5].id)} // Hoàng Đức Hùng - Giám đốc
              className={`px-2.5 py-1 rounded text-xs font-medium transition-colors border ${
                userIsDirector
                  ? 'bg-[#0F766E] text-white border-[#0F766E]'
                  : 'bg-white text-[#334155] border-[#CBD5E1] hover:bg-[#F1F5F9]'
              }`}
            >
              Giám đốc (Hùng)
            </button>
            <button
              type="button"
              onClick={() => switchCurrentUser(MOCK_USERS[0].id)} // Nguyễn Minh Anh - Kinh doanh
              className={`px-2.5 py-1 rounded text-xs font-medium transition-colors border ${
                currentUser.roleCode === 'NV_KINH_DOANH'
                  ? 'bg-[#0F766E] text-white border-[#0F766E]'
                  : 'bg-white text-[#334155] border-[#CBD5E1] hover:bg-[#F1F5F9]'
              }`}
            >
              Kinh doanh (Anh)
            </button>
          </div>
        )}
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
              {currentDossier.contractName}
            </h1>
            <span className="text-sm font-bold text-[#64748B] font-mono">
              ({currentDossier.id})
            </span>
            {/* Review comment #7: Badge nhận status và text */}
            <Badge status={currentDossier.status} text={currentDossier.statusBadge?.text} />
          </div>
          <p className="text-xs text-[#475569] mt-1">
            Người phụ trách: <span className="font-semibold text-[#0F172A]">{currentDossier.creator}</span> ({currentDossier.department}) · Gửi lúc: <span className="tabular-nums">{currentDossier.submittedAt}</span>
          </p>
        </div>
      </div>

      {/* Khung nội dung 2 cột (Layout chuẩn DESIGN.md) */}
      <div className="flex flex-col lg:flex-row items-start gap-6">
        {/* Cột trái: Chi tiết nội dung hồ sơ theo đúng hợp đồng được chọn (Review comment #9) */}
        <div className="w-full lg:flex-1 space-y-6 min-w-0">
          
          {/* Card 1: Thông tin giá trị & Pháp lý doanh nghiệp */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 space-y-4">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9] flex items-center justify-between">
              <span>Thông tin hợp đồng & Khách hàng</span>
              <span className="text-xs font-normal text-[#64748B]">Mã hồ sơ: {currentDossier.id}</span>
            </h2>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md">
                <span className="text-xs text-[#64748B] block mb-1">Giá trị hợp đồng:</span>
                <span className="text-lg font-bold font-heading text-[#0F766E] tabular-nums">
                  {currentDossier.value}
                </span>
              </div>

              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md">
                <span className="text-xs text-[#64748B] block mb-1">Ngày bắt đầu hiệu lực:</span>
                <span className="text-sm font-semibold text-[#0F172A] tabular-nums flex items-center gap-1.5 mt-1">
                  <Calendar className="w-4 h-4 text-[#64748B]" />
                  {currentDossier.startDate || '01/11/2026'}
                </span>
              </div>

              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md">
                <span className="text-xs text-[#64748B] block mb-1">Ngày kết thúc hợp đồng:</span>
                <span className="text-sm font-semibold text-[#0F172A] tabular-nums flex items-center gap-1.5 mt-1">
                  <Calendar className="w-4 h-4 text-[#64748B]" />
                  {currentDossier.endDate || '31/10/2027'}
                </span>
              </div>
            </div>

            {/* Thông tin khách hàng */}
            <div className="border border-[#E2E8F0] rounded-md p-4 bg-white">
              <div className="flex items-start gap-3">
                <div className="w-9 h-9 rounded bg-[#E0F2FE] text-[#0284C7] flex items-center justify-center shrink-0">
                  <Building2 className="w-5 h-5" />
                </div>
                <div className="space-y-1">
                  <h3 className="text-sm font-bold text-[#0F172A]">
                    {currentDossier.customer?.name}
                  </h3>
                  <p className="text-xs text-[#475569]">
                    Mã khách hàng: <span className="font-semibold text-[#0F172A] font-mono">{currentDossier.customer?.id}</span> · Mã số thuế: <span className="font-semibold text-[#0F172A] font-mono">{currentDossier.customer?.taxCode}</span>
                  </p>
                  <p className="text-xs text-[#64748B]">
                    Người đại diện: <span className="text-[#0F172A] font-medium">{currentDossier.customer?.representative}</span> ({currentDossier.customer?.position}) · SĐT: <span className="tabular-nums">{currentDossier.customer?.phone}</span>
                  </p>
                </div>
              </div>
            </div>
          </div>

          {/* Card 2: Điều khoản dịch vụ & Điều khoản thanh toán (Render theo hồ sơ được chọn - Review comment #9) */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 space-y-4">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
              Điều khoản hợp đồng dịch vụ
            </h2>

            <div>
              <h4 className="text-xs font-semibold text-[#475569] tracking-wide mb-1.5">
                1. Điều khoản dịch vụ logistics:
              </h4>
              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md text-xs leading-relaxed text-[#1E293B]">
                {currentDossier.serviceTerms || 'Các điều khoản dịch vụ giao nhận vận tải hàng hải.'}
              </div>
            </div>

            <div>
              <h4 className="text-xs font-semibold text-[#475569] tracking-wide mb-1.5">
                2. Điều khoản thanh toán & công nợ:
              </h4>
              <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md text-xs leading-relaxed text-[#1E293B]">
                {currentDossier.paymentTerms || 'Thanh toán chuyển khoản theo thỏa thuận.'}
              </div>
            </div>
          </div>

          {/* Card 3: Danh sách tệp đính kèm theo đúng hợp đồng (Review comment #9) */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 space-y-3">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9] flex items-center justify-between">
              <span>Tệp đính kèm hồ sơ ({currentDossier.attachments?.length || 0})</span>
              <span className="text-xs text-[#0284C7] font-medium">Lưu trữ máy chủ</span>
            </h2>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {(currentDossier.attachments || []).map((file, idx) => (
                <div key={idx} className="flex items-center justify-between p-3 border border-[#E2E8F0] rounded-md hover:border-[#CBD5E1] transition-colors bg-[#F8FAFC]">
                  <div className="flex items-center gap-2.5 min-w-0">
                    <FileText className="w-5 h-5 text-[#0F766E] shrink-0" />
                    <div className="min-w-0">
                      <p className="text-xs font-semibold text-[#0F172A] truncate">
                        {file.name}
                      </p>
                      <p className="text-xs text-[#64748B] tabular-nums">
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
          <div className="bg-white border border-[#E2E8F0] rounded-md p-5 space-y-4">
            <h2 className="text-base font-semibold font-heading text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
              Nhật ký tiến trình phê duyệt (Approval History)
            </h2>

            <div className="relative border-l-2 border-[#E2E8F0] ml-3.5 space-y-6 py-2">
              {(currentDossier.history || []).map((log, index) => (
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
                      <span className="text-xs text-[#64748B] tabular-nums">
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
          
          {/* Khối thông tin quyền thẩm định & Cảnh báo quyền đóng vai (Review comment #6) */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-4 space-y-3">
            <h3 className="text-xs font-semibold text-[#475569] tracking-wide flex items-center gap-1.5">
              <ShieldCheck className="w-4 h-4 text-[#0F766E]" />
              Thẩm quyền phê duyệt
            </h3>
            
            <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-md space-y-2">
              <div className="flex items-center justify-between text-xs">
                <span className="text-[#64748B]">Bước hiện tại:</span>
                <span className="font-bold text-[#0F172A]">
                  {currentDossier.currentStep === 1 ? 'Bước 1 / 2' : 'Bước 2 / 2'}
                </span>
              </div>
              <div className="flex items-center justify-between text-xs">
                <span className="text-[#64748B]">Đơn vị phụ trách:</span>
                <span className="font-semibold text-[#0F766E]">
                  {currentDossier.assignedRoleName}
                </span>
              </div>
            </div>

            {/* Cảnh báo nếu tài khoản hiện tại không có quyền thao tác (PB-06 & ADR 0006) */}
            {!isFinished && !isRevision && !canApproveCurrentStep && (
              <div className="p-3 rounded-md bg-[#FFFBEB] border border-[#FDE68A] text-xs text-[#92400E] space-y-2">
                <div className="flex items-start gap-2">
                  <Lock className="w-4 h-4 text-[#D97706] shrink-0 mt-0.5" />
                  <div>
                    <p className="font-bold">
                      {userIsSubmitter ? 'Không được tự duyệt hồ sơ của mình' : 'Không có thẩm quyền'}
                    </p>
                    <p className="mt-0.5 text-[#B45309]">
                      {userIsSubmitter
                        ? <>Bạn là người <strong className="text-[#0F172A]">Gửi duyệt</strong> hồ sơ này nên không thuộc danh sách Người duyệt của bước (ADR 0006).</>
                        : <>Bạn đang đóng vai <strong className="text-[#0F172A]">{currentUser.roleName}</strong>. Bước này chỉ được thực hiện bởi <strong className="text-[#0F172A]">{currentDossier.assignedRoleName}</strong> (PB-04 & FR-004).</>}
                    </p>
                  </div>
                </div>
                {/* Đổi vai nhanh chỉ bật ở môi trường dev (đăng nhập giả Sprint 1) */}
                {import.meta.env.DEV && !userIsSubmitter && (
                  <button
                    type="button"
                    onClick={() => {
                      const targetUser = isLegalStep ? MOCK_USERS[3] : MOCK_USERS[5];
                      switchCurrentUser(targetUser.id);
                    }}
                    className="w-full py-1.5 px-2 bg-white text-[#0F766E] border border-[#0F766E]/30 rounded font-semibold text-xs hover:bg-[#F0FDFA] transition-colors"
                  >
                    Chuyển nhanh sang {currentDossier.assignedRoleName}
                  </button>
                )}
              </div>
            )}

            <p className="text-xs text-[#64748B] leading-relaxed">
              {isLegalStep && 'Nhân viên Pháp chế thẩm định các điều khoản và quyền hạn trước khi chuyển Ban Giám đốc.'}
              {isDirectorStep && 'Giám đốc có thẩm quyền cao nhất phê duyệt chính thức ban hành hợp đồng dịch vụ.'}
              {isFinished && 'Hồ sơ đã kết thúc chu trình phê duyệt của Sprint 1.'}
            </p>
          </div>

          {/* Khối nút thao tác phê duyệt */}
          <div className="bg-white border border-[#E2E8F0] rounded-md p-4 space-y-3">
            <h3 className="text-xs font-semibold text-[#0F172A] border-b border-[#F1F5F9] pb-2">
              Hành động xử lý hồ sơ
            </h3>

            {/* Trường hợp: Bước 1 Pháp chế kiểm tra (PB-05) hoặc Bước 2 Ban Giám đốc duyệt (PB-06) */}
            {(isLegalStep || isDirectorStep) && (
              <div className="space-y-2.5">
                {isLegalStep && (
                  <Button
                    variant="primary"
                    onClick={handleLegalApprove}
                    disabled={!canApproveCurrentStep}
                    className="w-full flex items-center justify-center gap-2"
                  >
                    <CheckCircle2 className="w-4 h-4" />
                    Đồng ý (Chuyển Ban Giám đốc)
                  </Button>
                )}

                {isDirectorStep && (
                  <Button
                    variant="primary"
                    onClick={handleDirectorApprove}
                    disabled={!canApproveCurrentStep}
                    className="w-full flex items-center justify-center gap-2"
                  >
                    <ShieldCheck className="w-4 h-4" />
                    Phê duyệt hợp đồng (Hoàn tất)
                  </Button>
                )}

                <Button
                  variant="secondary"
                  onClick={() => setReasonModalConfig({ isOpen: true, actionType: 'revision' })}
                  disabled={!canApproveCurrentStep}
                  className="w-full flex items-center justify-center gap-2"
                >
                  <FileEdit className="w-4 h-4 text-[#D97706]" />
                  Yêu cầu sửa đổi
                </Button>

                <Button
                  variant="destructive"
                  onClick={() => setReasonModalConfig({ isOpen: true, actionType: 'reject' })}
                  disabled={!canApproveCurrentStep}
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
                  currentDossier.status === 'approved' 
                    ? 'bg-[#F0FDF4] text-[#15803D] border border-[#BBF7D0]' 
                    : 'bg-[#FFF1F2] text-[#9F1239] border border-[#FECDD3]'
                }`}>
                  {currentDossier.status === 'approved' 
                    ? '✓ Hợp đồng đã được phê duyệt ban hành' 
                    : '✗ Hồ sơ đã kết thúc ở trạng thái Từ chối'}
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

            {/* Trường hợp: Yêu cầu sửa đổi (chỉ Người phụ trách được sửa và gửi lại) */}
            {isRevision && (
              <div className="space-y-3">
                <div className="p-3 rounded-md text-xs font-medium text-center bg-[#FFFBEB] text-[#92400E] border border-[#FDE68A]">
                  Hồ sơ đang chờ Người phụ trách sửa đổi
                </div>
                {userIsSubmitter ? (
                  <Button
                    variant="secondary"
                    onClick={() => navigate('/hop-dong', { state: { dossierId: currentDossier.id } })}
                    className="w-full text-center"
                  >
                    Mở form hợp đồng để sửa
                  </Button>
                ) : (
                  <p className="text-xs text-[#64748B] text-center leading-relaxed">
                    Chỉ Người phụ trách {currentDossier.creator} được sửa và gửi duyệt lại hồ sơ này (CONTEXT.md).
                  </p>
                )}
              </div>
            )}
          </div>

          {/* Ghi chú quy tắc Sprint 1 */}
          <div className="p-3 rounded-md bg-[#F8FAFC] border border-[#E2E8F0] text-xs text-[#64748B] space-y-1.5 leading-relaxed">
            <p className="font-semibold text-[#0F172A]">Ràng buộc hệ thống:</p>
            <p>• Từ chối hồ sơ sẽ kết thúc vĩnh viễn (ADR 0004).</p>
            <p>• Yêu cầu sửa bắt buộc giải trình lý do (APR-03).</p>
            <p>• Người lập hợp đồng không được tự duyệt (APR-02).</p>
          </div>
        </div>
      </div>

      {/* Modal nhập lý do (Bắt buộc tối thiểu 10 ký tự) */}
      <ReasonModal
        isOpen={reasonModalConfig.isOpen}
        actionType={reasonModalConfig.actionType}
        contractCode={currentDossier.id}
        onClose={() => setReasonModalConfig({ ...reasonModalConfig, isOpen: false })}
        onConfirm={handleConfirmReason}
      />
    </div>
  );
}
