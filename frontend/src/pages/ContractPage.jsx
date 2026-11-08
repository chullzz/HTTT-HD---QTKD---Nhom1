import React, { useState, useEffect, useRef } from 'react';
import { 
  ArrowLeft, 
  AlertCircle, 
  Calendar, 
  ChevronDown, 
  Search, 
  Check, 
  FileText, 
  Edit3, 
  SendHorizontal, 
  CheckCircle2 
} from 'lucide-react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import TextareaField from '../components/ui/TextareaField';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import AlertBanner from '../components/ui/AlertBanner';
import SubmitApprovalModal from '../components/approval/SubmitApprovalModal';
import { submitContractToApprovalInbox, getDossierById, validateContractDraft, generateContractId, getStepsWithoutApprover, getCurrentUser, isDossierSubmitter } from '../services/approvalStore';
import { Link, useLocation, useNavigate } from 'react-router';
import { MOCK_CUSTOMERS, MOCK_CONTRACT } from '../data/mockData';

// Bản nháp mới luôn có mã riêng, không trùng hồ sơ đã có trong kho phê duyệt (Spec #2 review lượt 3)
function createNewDraft() {
  const id = generateContractId();
  return {
    ...MOCK_CONTRACT,
    id,
    attachments: (MOCK_CONTRACT.attachments || []).map((file) => ({
      ...file,
      name: file.name.replace(/HD-2026-\d{4}/, id)
    }))
  };
}

// Nạp lại hồ sơ đang bị Yêu cầu sửa để chỉnh đúng hồ sơ và giữ nguyên mã khi gửi duyệt lại
// (CONTEXT.md: chỉ Người phụ trách được sửa và nhận lại Hồ sơ khi bị Yêu cầu sửa)
function createDraftFromDossier(dossier) {
  return {
    ...MOCK_CONTRACT,
    id: dossier.id,
    name: dossier.contractName,
    customer: dossier.customer,
    startDate: dossier.startDate,
    endDate: dossier.endDate,
    value: String(dossier.value || '').replace(/\s*(VND|USD)$/i, '').trim(),
    currency: dossier.currency || 'VND',
    paymentTerms: dossier.paymentTerms || '',
    serviceTerms: dossier.serviceTerms || '',
    attachments: dossier.attachments || [],
    creator: dossier.creator,
    department: dossier.department,
    createdDate: dossier.submittedAt,
    status: 'draft',
    statusText: 'Nháp'
  };
}

export default function ContractPage({ preSelectedCustomer, onOpenCustomerDetail }) {
  const location = useLocation();
  const navigate = useNavigate();
  const currentUser = getCurrentUser();

  // Hồ sơ bị Yêu cầu sửa chỉ được nạp cho đúng Người phụ trách (CONTEXT.md)
  const requestedDossier = location.state?.dossierId ? getDossierById(location.state.dossierId) : null;
  const canEditRequestedDossier = Boolean(requestedDossier) && isDossierSubmitter(requestedDossier, currentUser);
  const isRequestedDossierBlocked = Boolean(requestedDossier) && !canEditRequestedDossier;

  // Page mode: 'edit' (create/modify form) or 'view' (saved draft/detail)
  const [mode, setMode] = useState('edit');

  // Contract form data state
  const [formData, setFormData] = useState(() => {
    if (requestedDossier && canEditRequestedDossier) {
      return createDraftFromDossier(requestedDossier);
    }
    return {
      ...createNewDraft(),
      customer: preSelectedCustomer || MOCK_CUSTOMERS[0]
    };
  });

  // UI state for dropdown and validation
  const [isDropdownOpen, setIsDropdownOpen] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const [hasDateError, setHasDateError] = useState(false);
  const [isSubmittedForApproval, setIsSubmittedForApproval] = useState(false);
  const [isSubmitModalOpen, setIsSubmitModalOpen] = useState(false);
  const [submitError, setSubmitError] = useState(null);

  // Kiểm tra trạng thái hiện tại trong kho phê duyệt (PB-06 & Spec #1)
  const existingDossier = getDossierById(formData.id);
  const isRejected = existingDossier?.status === 'rejected';
  const isPending = existingDossier?.status === 'pending_legal' || existingDossier?.status === 'pending_director';
  const isApproved = existingDossier?.status === 'approved';
  const isRevisionEditing = existingDossier?.status === 'revision_requested';

  // Kiểm tra tính đầy đủ thông tin bắt buộc bằng validator dùng chung với popup và store (PB-03 & Standards #3)
  const draftValidation = validateContractDraft(formData);
  const isFormComplete = draftValidation.isValid && !hasDateError;

  // Update customer if preSelectedCustomer changes
  useEffect(() => {
    if (preSelectedCustomer) {
      setFormData(prev => ({ ...prev, customer: preSelectedCustomer }));
    }
  }, [preSelectedCustomer]);

  // Date validation helper (DD/MM/YYYY)
  const parseDMY = (str) => {
    if (!str) return null;
    const parts = str.split('/');
    if (parts.length !== 3) return null;
    return new Date(parts[2], parts[1] - 1, parts[0]);
  };

  const validateDates = (startStr, endStr) => {
    const s = parseDMY(startStr);
    const e = parseDMY(endStr);
    return s && e && s > e;
  };

  const handleStartDateChange = (val) => {
    setFormData(prev => ({ ...prev, startDate: val }));
    setHasDateError(validateDates(val, formData.endDate));
  };

  const handleEndDateChange = (val) => {
    setFormData(prev => ({ ...prev, endDate: val }));
    setHasDateError(validateDates(formData.startDate, val));
  };

  const filteredCustomers = MOCK_CUSTOMERS.filter(c => {
    const q = searchQuery.toLowerCase();
    return c.name.toLowerCase().includes(q) || 
           c.id.toLowerCase().includes(q) || 
           c.taxCode.includes(q);
  });

  const handleSelectCustomer = (cust) => {
    setFormData(prev => ({ ...prev, customer: cust }));
    setIsDropdownOpen(false);
  };

  const handleSubmit = (e) => {
    e?.preventDefault();
    if (validateDates(formData.startDate, formData.endDate)) {
      setHasDateError(true);
      return;
    }
    setHasDateError(false);
    setIsDropdownOpen(false);
    setMode('view');
  };

  // Quick preset loader to test PDF states organically
  const applyPreset = (presetType) => {
    if (presetType === 'valid') {
      setMode('edit');
      setFormData({
        ...createNewDraft(),
        startDate: '01/11/2026',
        endDate: '31/10/2027',
        customer: MOCK_CUSTOMERS[0]
      });
      setHasDateError(false);
      setIsDropdownOpen(false);
      setIsSubmittedForApproval(false);
    } else if (presetType === 'date_error') {
      setMode('edit');
      setFormData({
        ...createNewDraft(),
        startDate: '01/11/2027',
        endDate: '31/10/2027',
        customer: MOCK_CUSTOMERS[0]
      });
      setHasDateError(true);
      setIsDropdownOpen(true);
      setIsSubmittedForApproval(false);
    } else if (presetType === 'saved') {
      setFormData({
        ...createNewDraft(),
        startDate: '01/11/2026',
        endDate: '31/10/2027',
        customer: MOCK_CUSTOMERS[0]
      });
      setHasDateError(false);
      setIsDropdownOpen(false);
      setIsSubmittedForApproval(false);
      setMode('view');
    }
  };

  return (
    <div className="space-y-6">
      {/* Quick Test Bar for Reviewing PDF scenarios */}
      <div className="bg-white border border-[#E2E8F0] rounded-lg p-2.5 px-4 flex flex-wrap items-center justify-between gap-3 text-xs shadow-xs">
        <span className="font-semibold text-[#475569]">
          🧪 Kịch bản kiểm thử dữ liệu (PB-02 Hợp đồng):
        </span>
        <div className="flex flex-wrap items-center gap-1.5">
          <button
            type="button"
            onClick={() => applyPreset('valid')}
            className={`px-2.5 py-1 rounded font-medium transition-colors ${
              mode === 'edit' && !hasDateError && !isDropdownOpen
                ? 'bg-[#0F766E] text-white'
                : 'bg-[#F1F5F9] text-[#475569] hover:bg-[#E2E8F0]'
            }`}
          >
            1. Tạo hợp đồng chuẩn
          </button>
          <button
            type="button"
            onClick={() => applyPreset('date_error')}
            className={`px-2.5 py-1 rounded font-medium transition-colors ${
              hasDateError
                ? 'bg-[#BE123C] text-white'
                : 'bg-[#FFF1F2] text-[#BE123C] hover:bg-[#FECDD3]'
            }`}
          >
            2. Thử lỗi hiệu lực & Mở menu chọn KH
          </button>
          <button
            type="button"
            onClick={() => applyPreset('saved')}
            className={`px-2.5 py-1 rounded font-medium transition-colors ${
              mode === 'view'
                ? 'bg-[#15803D] text-white'
                : 'bg-[#F0FDF4] text-[#15803D] hover:bg-[#BBF7D0]'
            }`}
          >
            3. Xem chi tiết hợp đồng nháp
          </button>
        </div>
      </div>

      {/* Page Header */}
      <div>
        <button
          type="button"
          onClick={() => {
            setMode('edit');
            setHasDateError(false);
            setIsDropdownOpen(false);
          }}
          className="flex items-center text-sm font-medium text-[#475569] hover:text-[#0F172A] mb-3 transition-colors"
        >
          <ArrowLeft size={16} className="mr-2" />
          <span>Danh sách hợp đồng</span>
        </button>

        {mode === 'edit' ? (
          <div>
            <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">
              {isRevisionEditing ? `Chỉnh sửa hợp đồng ${formData.id}` : 'Tạo hợp đồng'}
            </h1>
            <p className="text-sm text-[#475569] mt-1">
              {isRevisionEditing
                ? 'Cập nhật nội dung theo Yêu cầu sửa rồi gửi duyệt lại từ bước đầu.'
                : 'Lập hợp đồng mới và lưu nháp để chuẩn bị gửi duyệt.'}
            </p>
          </div>
        ) : (
          <div>
            <div className="flex flex-wrap items-center gap-3">
              <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">
                Hợp đồng {formData.id}
              </h1>
              <Badge 
                status={isSubmittedForApproval ? 'warning' : 'draft'} 
                text={isSubmittedForApproval ? 'Chờ duyệt' : (formData.statusText || 'Nháp')} 
              />
            </div>
            <p className="text-sm text-[#475569] mt-1">
              {formData.name} · Khách hàng {formData.customer?.code ?? formData.customer?.id}
            </p>
          </div>
        )}
      </div>

      {/* CONDITION 1: Date Validity Error Alert Banner */}
      {mode === 'edit' && hasDateError && (
        <AlertBanner
          type="error"
          title="Chưa thể lưu hợp đồng"
          message="Ngày bắt đầu phải trước hoặc trùng ngày kết thúc. Vui lòng kiểm tra thời gian hiệu lực."
        />
      )}

      {/* CONDITION 1b: Hồ sơ Yêu cầu sửa chỉ mở được cho đúng Người phụ trách (CONTEXT.md) */}
      {mode === 'edit' && isRequestedDossierBlocked && (
        <AlertBanner
          type="error"
          title="Không thể sửa hồ sơ này"
          message={`Chỉ Người phụ trách ${requestedDossier.creator} được sửa và Gửi duyệt lại hồ sơ ${requestedDossier.id}. Bạn đang tạo hợp đồng mới với mã riêng.`}
        />
      )}

      {/* CONDITION 2: Saved Draft Success or Pending Approval Banner */}
      {mode === 'view' && (
        !isSubmittedForApproval ? (
          <AlertBanner
            type="success"
            title="Đã lưu hợp đồng nháp"
            message="Rà soát khách hàng, thời gian hiệu lực và các điều khoản trước khi gửi duyệt."
          />
        ) : (
          <AlertBanner
            type="warning"
            title="Đã gửi Ban Giám đốc phê duyệt"
            message={`Hồ sơ hợp đồng ${formData.id} đã được chuyển sang quy trình phê duyệt (Pending Approval).`}
          />
        )
      )}

      {/* Main Grid: Left Form/Detail, Right Context */}
      <div className="flex flex-col lg:flex-row gap-6 items-start">
        {/* Left Column */}
        <div className="flex-1 w-full space-y-6">
          {mode === 'edit' ? (
            /* --- EDIT MODE FORM --- */
            <form onSubmit={handleSubmit} className="space-y-6">
              {/* Card 1: Thông tin chung */}
              <Card
                title="Thông tin chung"
                subtitle="Chọn khách hàng và nhập thông tin nhận diện hợp đồng."
              >
                <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                  <InputField
                    label="Mã hợp đồng"
                    required
                    value={formData.id}
                    onChange={(e) => setFormData({ ...formData, id: e.target.value })}
                    placeholder="HD-2026-XXXX"
                    tabular
                  />

                  <InputField
                    label="Tên hợp đồng"
                    required
                    value={formData.name}
                    onChange={(e) => setFormData({ ...formData, name: e.target.value })}
                    placeholder="Nhập tên hợp đồng"
                  />

                  {/* Searchable Customer Select Dropdown Component */}
                  <div className="md:col-span-2 relative">
                    <label className="text-sm font-medium text-[#475569] block mb-1.5">
                      Khách hàng <span className="text-red-500">*</span>
                    </label>

                    {/* Trigger Box */}
                    <div
                      onClick={() => setIsDropdownOpen(!isDropdownOpen)}
                      className={`h-10 px-3 bg-white rounded border flex items-center justify-between cursor-pointer transition-all ${
                        isDropdownOpen 
                          ? 'border-[#0284C7] ring-1 ring-[#0284C7]' 
                          : 'border-[#CBD5E1] hover:border-slate-400'
                      }`}
                    >
                      <span className="text-sm text-[#0F172A] font-medium truncate">
                        {formData.customer?.name || 'Chọn khách hàng'}
                      </span>
                      <ChevronDown 
                        size={17} 
                        className={`text-[#64748B] transition-transform ${isDropdownOpen ? 'rotate-180 text-[#0284C7]' : ''}`} 
                      />
                    </div>

                    {/* Helper text below input */}
                    <p className="text-xs text-[#475569] mt-1.5 tabular-nums">
                      {formData.customer?.code ?? formData.customer?.id} · MST {formData.customer?.taxCode} · {formData.customer?.statusText}
                    </p>

                    {/* Expanded Dropdown Panel */}
                    {isDropdownOpen && (
                      <div className="absolute top-[74px] left-0 w-full bg-white border border-[#CBD5E1] rounded-lg shadow-xl z-30 overflow-hidden animate-fadeIn">
                        {/* Search Bar */}
                        <div className="p-2.5 border-b border-[#E2E8F0] bg-white">
                          <div className="relative">
                            <Search size={16} className="absolute left-3 top-2.5 text-[#64748B]" />
                            <input
                              type="text"
                              value={searchQuery}
                              onChange={(e) => setSearchQuery(e.target.value)}
                              placeholder="Tìm theo tên, mã khách hàng hoặc mã số thuế"
                              className="w-full h-9 pl-9 pr-3 rounded border border-[#E2E8F0] text-sm text-[#0F172A] outline-none bg-[#F8FAFC] focus:bg-white focus:border-[#0284C7] transition-all"
                              autoFocus
                            />
                          </div>
                        </div>

                        {/* Customer List */}
                        <div className="max-h-60 overflow-y-auto divide-y divide-[#F1F5F9]">
                          {filteredCustomers.map((cust) => {
                            const isSelected = formData.customer?.id === cust.id;
                            return (
                              <div
                                key={cust.id}
                                onClick={() => handleSelectCustomer(cust)}
                                className={`px-4 py-3 flex items-center justify-between cursor-pointer transition-colors ${
                                  isSelected ? 'bg-[#F0FDF4]' : 'hover:bg-[#F8FAFC]'
                                }`}
                              >
                                <div className="min-w-0 pr-3">
                                  <p className={`text-sm font-semibold truncate ${isSelected ? 'text-[#0F766E]' : 'text-[#0F172A]'}`}>
                                    {cust.name}
                                  </p>
                                  <p className="text-xs text-[#64748B] mt-0.5 tabular-nums">
                                    {cust.id} · MST {cust.taxCode}
                                  </p>
                                </div>
                                <div className="flex items-center gap-3 shrink-0">
                                  <Badge status="active" text={cust.statusText} />
                                  {isSelected && (
                                    <Check size={16} className="text-[#0F766E] stroke-[2.5]" />
                                  )}
                                </div>
                              </div>
                            );
                          })}
                        </div>

                        {/* Footer guidance inside dropdown */}
                        <div className="p-2.5 border-t border-[#E2E8F0] bg-[#F8FAFC] text-xs text-[#475569] flex items-center">
                          <AlertCircle size={13} className="mr-1.5 text-[#64748B] shrink-0" />
                          <span>Chỉ hiển thị khách hàng Đang hoạt động để lập hợp đồng.</span>
                        </div>
                      </div>
                    )}
                  </div>
                </div>
              </Card>

              {/* Card 2: Hiệu lực và giá trị */}
              <Card title="Hiệu lực và giá trị">
                <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                  <InputField
                    label="Ngày bắt đầu"
                    required
                    value={formData.startDate}
                    onChange={(e) => handleStartDateChange(e.target.value)}
                    placeholder="DD/MM/YYYY"
                    icon={Calendar}
                    error={hasDateError ? `Ngày bắt đầu sau ngày kết thúc (${formData.endDate}).` : null}
                    tabular
                  />

                  <InputField
                    label="Ngày kết thúc"
                    required
                    value={formData.endDate}
                    onChange={(e) => handleEndDateChange(e.target.value)}
                    placeholder="DD/MM/YYYY"
                    icon={Calendar}
                    tabular
                  />

                  <InputField
                    label="Giá trị hợp đồng"
                    required
                    value={formData.value}
                    onChange={(e) => setFormData({ ...formData, value: e.target.value })}
                    placeholder="2.400.000.000"
                    tabular
                  />

                  <div className="flex flex-col gap-1.5">
                    <label className="text-sm font-medium text-[#475569]">
                      Đơn vị tiền tệ
                    </label>
                    <select
                      value={formData.currency}
                      onChange={(e) => setFormData({ ...formData, currency: e.target.value })}
                      className="w-full h-10 px-3 rounded border border-[#CBD5E1] text-sm text-[#0F172A] outline-none bg-white transition-all focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]"
                    >
                      <option value="VND">VND — Việt Nam Đồng</option>
                      <option value="USD">USD — Đô la Mỹ</option>
                    </select>
                  </div>
                </div>
              </Card>

              {/* Card 3: Điều khoản hợp đồng */}
              <Card title="Điều khoản hợp đồng">
                <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                  <TextareaField
                    label="Điều khoản thanh toán"
                    required
                    rows={4}
                    value={formData.paymentTerms}
                    onChange={(e) => setFormData({ ...formData, paymentTerms: e.target.value })}
                  />

                  <TextareaField
                    label="Điều khoản dịch vụ"
                    required
                    rows={4}
                    value={formData.serviceTerms}
                    onChange={(e) => setFormData({ ...formData, serviceTerms: e.target.value })}
                  />
                </div>
              </Card>

              {/* Action Footer Bar */}
              <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-col sm:flex-row items-center justify-between gap-4 shadow-sm">
                <div className="flex items-center text-sm text-[#475569]">
                  <AlertCircle size={16} className="mr-2 text-[#64748B] shrink-0" />
                  <span>Hợp đồng mới được lưu ở trạng thái Nháp</span>
                </div>

                <div className="flex items-center gap-3 w-full sm:w-auto justify-end">
                  <Button
                    variant="secondary"
                    onClick={() => {
                      if (isRevisionEditing) {
                        navigate('/ho-so-cho-duyet');
                        return;
                      }
                      applyPreset('valid');
                    }}
                  >
                    Hủy
                  </Button>
                  
                  <Button
                    type="submit"
                    variant="primary"
                    icon={FileText}
                  >
                    Lưu nháp
                  </Button>
                </div>
              </div>
            </form>
          ) : (
            /* --- VIEW MODE (Draft Contract Details) --- */
            <div className="space-y-6">
              {/* Card 1: Thông tin chung */}
              <Card title="Thông tin chung">
                <div className="space-y-5">
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-5 text-sm">
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Mã hợp đồng</p>
                      <p className="font-semibold text-[#0F172A] tabular-nums">{formData.id}</p>
                    </div>
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Tên hợp đồng</p>
                      <p className="font-semibold text-[#0F172A]">{formData.name}</p>
                    </div>
                  </div>

                  <div className="pt-2 border-t border-[#F1F5F9]">
                    <p className="text-xs text-[#64748B] mb-2">Khách hàng</p>
                    <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-lg flex items-center justify-between">
                      <div>
                        <button
                          type="button"
                          onClick={() => onOpenCustomerDetail && onOpenCustomerDetail(formData.customer)}
                          className="text-sm font-semibold text-[#0284C7] hover:underline text-left block"
                        >
                          {formData.customer?.name}
                        </button>
                        <p className="text-xs text-[#64748B] mt-1 tabular-nums">
                          {formData.customer?.code ?? formData.customer?.id} · MST {formData.customer?.taxCode}
                        </p>
                      </div>
                      <Badge status="active" text={formData.customer?.statusText || 'Đang hoạt động'} />
                    </div>
                  </div>
                </div>
              </Card>

              {/* Card 2: Hiệu lực và giá trị */}
              <Card title="Hiệu lực và giá trị">
                <div className="space-y-5">
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-5 text-sm">
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Ngày bắt đầu</p>
                      <p className="font-semibold text-[#0F172A] tabular-nums">{formData.startDate}</p>
                    </div>
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Ngày kết thúc</p>
                      <p className="font-semibold text-[#0F172A] tabular-nums">{formData.endDate}</p>
                    </div>
                  </div>

                  <div className="pt-2 border-t border-[#F1F5F9]">
                    <p className="text-xs text-[#64748B] mb-1">Giá trị hợp đồng</p>
                    <p className="text-2xl font-heading font-bold text-[#0F172A] tabular-nums tracking-tight">
                      {formData.value} <span className="text-lg font-semibold text-[#475569]">VND</span>
                    </p>
                  </div>
                </div>
              </Card>

              {/* Card 3: Điều khoản hợp đồng */}
              <Card title="Điều khoản hợp đồng">
                <div className="space-y-5 text-sm">
                  <div>
                    <p className="text-xs text-[#64748B] mb-1.5">Điều khoản thanh toán</p>
                    <p className="text-[#0F172A] leading-relaxed">{formData.paymentTerms}</p>
                  </div>
                  <div className="pt-3 border-t border-[#F1F5F9]">
                    <p className="text-xs text-[#64748B] mb-1.5">Điều khoản dịch vụ</p>
                    <p className="text-[#0F172A] leading-relaxed">{formData.serviceTerms}</p>
                  </div>
                </div>
              </Card>

              {/* Action Footer Bar */}
              <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-col sm:flex-row items-center justify-between gap-4 shadow-sm">
                <div className="flex items-center text-sm text-[#15803D]">
                  <CheckCircle2 size={16} className="mr-2 text-[#16A34A] shrink-0" />
                  <span className="font-medium">Thông tin đã được lưu</span>
                </div>

                <div className="flex items-center gap-3 w-full sm:w-auto justify-end">
                  <Button
                    variant="secondary"
                    icon={Edit3}
                    onClick={() => setMode('edit')}
                  >
                    Chỉnh sửa
                  </Button>

                  {/* Cảnh báo lỗi thẩm định nếu có */}
                  {submitError && (
                    <div className="w-full mb-2">
                      <AlertBanner
                        type="error"
                        title="Không thể gửi duyệt (PB-03 & PB-06)"
                        message={submitError}
                      />
                    </div>
                  )}

                  {isRejected && (
                    <div className="w-full mb-2">
                      <AlertBanner
                        type="error"
                        title="Hồ sơ đã bị Từ chối vĩnh viễn (ADR 0004 & PB-06)"
                        message="Hồ sơ hợp đồng này đã kết thúc ở trạng thái Từ chối và không thể gửi duyệt lại."
                      />
                    </div>
                  )}

                  <Button
                    variant="primary"
                    icon={SendHorizontal}
                    disabled={isSubmittedForApproval || isRejected || isPending || isApproved}
                    onClick={() => {
                      setSubmitError(null);
                      if (!currentUser) {
                        setSubmitError('Chưa có người dùng đăng nhập. Đăng nhập giả chỉ bật ở môi trường dev; đăng nhập thật sẽ có ở PB-07.');
                        return;
                      }
                      if (isRejected) {
                        setSubmitError('Hồ sơ hợp đồng đã bị Từ chối vĩnh viễn (ADR 0004), không thể gửi duyệt lại.');
                        return;
                      }
                      if (!isFormComplete) {
                        setSubmitError('Hồ sơ thiếu thông tin bắt buộc (PB-03). Vui lòng điền đầy đủ Tên hợp đồng, Khách hàng, Giá trị, Thời hạn hiệu lực và Điều khoản hợp đồng trước khi gửi duyệt.');
                        return;
                      }
                      const stepsWithoutApprover = getStepsWithoutApprover();
                      if (stepsWithoutApprover.length > 0) {
                        const stepNames = stepsWithoutApprover.map((step) => step.stepName).join(', ');
                        setSubmitError(`Không thể gửi duyệt: ${stepNames} không còn Người duyệt hợp lệ vì bạn là người Gửi duyệt (ADR 0006). Cần phân công người duyệt khác trước khi trình hồ sơ.`);
                        return;
                      }
                      setIsSubmitModalOpen(true);
                    }}
                  >
                    {isRejected ? 'Đã bị Từ chối' : isApproved ? 'Đã phê duyệt' : (isSubmittedForApproval || isPending) ? 'Đã gửi duyệt' : 'Gửi duyệt'}
                  </Button>
                  {isSubmittedForApproval && (
                    <Link
                      to="/ho-so-cho-duyet"
                      className="px-3 py-2 text-xs font-semibold text-[#0F766E] bg-[#F0FDFA] hover:bg-[#CCFBF1] rounded border border-[#0F766E]/20 transition-colors flex items-center gap-1.5"
                    >
                      <span>Xem danh sách chờ duyệt</span>
                      <span>→</span>
                    </Link>
                  )}
                </div>
              </div>
            </div>
          )}
        </div>

        {/* Right Column (Side Context Cards) */}
        <div className="w-full lg:w-[320px] shrink-0 space-y-6">
          {/* Card: Thông tin hợp đồng */}
          <div className="bg-white border border-[#E2E8F0] rounded-lg p-5 shadow-sm">
            <h3 className="font-heading font-semibold text-base text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
              Thông tin hợp đồng
            </h3>
            <div className="mt-4 space-y-3">
              <div>
                <p className="text-xs text-[#475569] mb-1.5">
                  {mode === 'edit' ? 'Trạng thái sau khi lưu' : 'Trạng thái hiện tại'}
                </p>
                <Badge 
                  status={isSubmittedForApproval ? 'warning' : 'draft'} 
                  text={isSubmittedForApproval ? 'Chờ duyệt' : (formData.statusText || 'Nháp')} 
                />
              </div>
              <p className="text-sm text-[#475569] leading-relaxed">
                {isSubmittedForApproval 
                  ? 'Hồ sơ đang chờ Ban Giám đốc xem xét và ra quyết định phê duyệt.' 
                  : 'Lưu nháp để rà soát nội dung trước khi gửi duyệt.'}
              </p>
            </div>
          </div>

          {/* Card: Lưu ý lập hợp đồng */}
          <div className="px-3 py-1 space-y-3">
            <h4 className="font-semibold text-sm text-[#0F172A] flex items-center">
              <AlertCircle size={16} className="mr-2 text-[#475569]" />
              <span>Lưu ý lập hợp đồng</span>
            </h4>
            <p className="text-sm text-[#475569] leading-relaxed">
              Chỉ chọn khách hàng <strong className="font-semibold text-[#0F172A]">Đang hoạt động</strong>. Thời gian hiệu lực cần được kiểm tra trước khi lưu.
            </p>
            <p className="text-xs text-[#64748B]">
              Dấu * thể hiện thông tin bắt buộc.
            </p>
          </div>

          {/* Card 3: Thông tin ghi nhận (Chỉ hiển thị khi đã lưu) */}
          {mode === 'view' && (
            <div className="bg-white border border-[#E2E8F0] rounded-lg p-5 shadow-sm space-y-4">
              <h3 className="font-heading font-semibold text-base text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
                Thông tin ghi nhận
              </h3>
              <div>
                <p className="text-xs text-[#64748B] mb-0.5">Người tạo</p>
                <p className="text-sm font-semibold text-[#0F172A]">{formData.creator || 'Nguyễn Minh Anh'}</p>
              </div>
              <div>
                <p className="text-xs text-[#64748B] mb-0.5">Ngày tạo</p>
                <p className="text-sm font-medium text-[#0F172A] tabular-nums">{formData.createdDate || '27/10/2026 · 09:30'}</p>
              </div>
              <div>
                <p className="text-xs text-[#64748B] mb-0.5">Bộ phận</p>
                <p className="text-sm font-medium text-[#0F172A]">{formData.department || 'Kinh doanh'}</p>
              </div>
            </div>
          )}
        </div>
      </div>

      {/* Modal Popup Gửi duyệt (PB-03) */}
      <SubmitApprovalModal
        isOpen={isSubmitModalOpen}
        onClose={() => setIsSubmitModalOpen(false)}
        onConfirm={() => {
          try {
            submitContractToApprovalInbox(formData);
            setIsSubmittedForApproval(true);
            setIsSubmitModalOpen(false);
            setSubmitError(null);
          } catch (err) {
            setSubmitError(err.message);
            setIsSubmitModalOpen(false);
          }
        }}
        contract={formData}
      />
    </div>
  );
}

