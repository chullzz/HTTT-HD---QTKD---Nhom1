import React, { useState } from 'react';
import { 
  ArrowLeft, 
  AlertCircle, 
  Save, 
  ExternalLink, 
  Check, 
  CheckCircle2, 
  Edit3, 
  Plus 
} from 'lucide-react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import AlertBanner from '../components/ui/AlertBanner';
import { MOCK_CUSTOMERS } from '../data/mockData';

export default function CustomerPage({ onCreateContractForCustomer }) {
  // Page mode: 'edit' (create/update form) or 'view' (saved profile)
  const [mode, setMode] = useState('edit');

  // Customer Form Data
  const [formData, setFormData] = useState({
    id: 'KH-2026-0148',
    taxCode: '0314582796',
    name: 'Công ty TNHH Logistics Hải An',
    address: '25 Nguyễn Thị Minh Khai, Phường Sài Gòn, TP. Hồ Chí Minh',
    representative: 'Trần Minh Hải',
    position: 'Giám đốc',
    contactPerson: 'Nguyễn Thị Lan',
    phone: '0903 456 789',
    email: 'lan.nguyen@haianlogistics.vn',
    status: 'active',
    statusText: 'Đang hoạt động',
    createdDate: '27/10/2026 · 09:30',
    creator: 'Nguyễn Minh Anh',
    department: 'Kinh doanh'
  });

  // Validation & Error States (matching PDF test cases)
  const [errors, setErrors] = useState({});
  const [showMissingAlert, setShowMissingAlert] = useState(false);
  const [showTaxExistsWarning, setShowTaxExistsWarning] = useState(false);

  // Field change handler
  const handleInputChange = (field, value) => {
    setFormData(prev => ({ ...prev, [field]: value }));
    // Clear field-specific error as user types
    if (errors[field]) {
      setErrors(prev => ({ ...prev, [field]: null }));
    }
    if (field === 'taxCode' && showTaxExistsWarning) {
      setShowTaxExistsWarning(false);
    }
  };

  // Form submission & business validation
  const handleSubmit = (e) => {
    e?.preventDefault();
    const newErrors = {};

    if (!formData.taxCode?.trim()) newErrors.taxCode = 'Vui lòng nhập mã số thuế.';
    if (!formData.name?.trim()) newErrors.name = 'Vui lòng nhập tên khách hàng.';
    if (!formData.phone?.trim()) newErrors.phone = 'Vui lòng nhập số điện thoại liên hệ.';

    if (Object.keys(newErrors).length > 0) {
      setErrors(newErrors);
      setShowMissingAlert(true);
      setShowTaxExistsWarning(false);
      return;
    }

    // Check duplicate tax code simulation
    if (formData.taxCode === '0314582796' && formData.id === 'KH-2026-0149') {
      setShowTaxExistsWarning(true);
      setShowMissingAlert(false);
      setErrors({ taxCode: 'Mã số thuế này thuộc hồ sơ KH-2026-0148.' });
      return;
    }

    // Success save
    setShowMissingAlert(false);
    setShowTaxExistsWarning(false);
    setErrors({});
    setMode('view');
  };

  // Quick preset loader to test PDF states organically
  const applyPreset = (presetType) => {
    if (presetType === 'valid') {
      setMode('edit');
      setFormData({
        id: 'KH-2026-0148',
        taxCode: '0314582796',
        name: 'Công ty TNHH Logistics Hải An',
        address: '25 Nguyễn Thị Minh Khai, Phường Sài Gòn, TP. Hồ Chí Minh',
        representative: 'Trần Minh Hải',
        position: 'Giám đốc',
        contactPerson: 'Nguyễn Thị Lan',
        phone: '0903 456 789',
        email: 'lan.nguyen@haianlogistics.vn',
        status: 'active',
        statusText: 'Đang hoạt động',
        createdDate: '27/10/2026 · 09:30',
        creator: 'Nguyễn Minh Anh',
        department: 'Kinh doanh'
      });
      setErrors({});
      setShowMissingAlert(false);
      setShowTaxExistsWarning(false);
    } else if (presetType === 'missing') {
      setMode('edit');
      setFormData({
        id: 'KH-2026-0148',
        taxCode: '',
        name: '',
        address: '25 Nguyễn Thị Minh Khai, Phường Sài Gòn, TP. Hồ Chí Minh',
        representative: 'Trần Minh Hải',
        position: 'Giám đốc',
        contactPerson: 'Nguyễn Thị Lan',
        phone: '',
        email: 'lan.nguyen@haianlogistics.vn',
        status: 'active',
        statusText: 'Đang hoạt động',
        createdDate: '27/10/2026 · 09:30',
        creator: 'Nguyễn Minh Anh',
        department: 'Kinh doanh'
      });
      setErrors({
        taxCode: 'Vui lòng nhập mã số thuế.',
        name: 'Vui lòng nhập tên khách hàng.',
        phone: 'Vui lòng nhập số điện thoại liên hệ.'
      });
      setShowMissingAlert(true);
      setShowTaxExistsWarning(false);
    } else if (presetType === 'tax_exists') {
      setMode('edit');
      setFormData({
        id: 'KH-2026-0149',
        taxCode: '0314582796',
        name: 'Công ty TNHH Logistics Hải An',
        address: '25 Nguyễn Thị Minh Khai, Phường Sài Gòn, TP. Hồ Chí Minh',
        representative: 'Trần Minh Hải',
        position: 'Giám đốc',
        contactPerson: 'Nguyễn Thị Lan',
        phone: '0903 456 789',
        email: 'lan.nguyen@haianlogistics.vn',
        status: 'active',
        statusText: 'Đang hoạt động',
        createdDate: '27/10/2026 · 09:30',
        creator: 'Nguyễn Minh Anh',
        department: 'Kinh doanh'
      });
      setErrors({
        taxCode: 'Mã số thuế này thuộc hồ sơ KH-2026-0148.'
      });
      setShowMissingAlert(false);
      setShowTaxExistsWarning(true);
    } else if (presetType === 'saved') {
      setFormData(MOCK_CUSTOMERS[0]);
      setErrors({});
      setShowMissingAlert(false);
      setShowTaxExistsWarning(false);
      setMode('view');
    }
  };

  const isTaxDuplicate = showTaxExistsWarning;

  return (
    <div className="space-y-6">
      {/* Quick Test Bar for Reviewing PDF scenarios */}
      <div className="bg-white border border-[#E2E8F0] rounded-lg p-2.5 px-4 flex flex-wrap items-center justify-between gap-3 text-xs shadow-xs">
        <span className="font-semibold text-[#475569]">
          🧪 Kịch bản kiểm thử dữ liệu (PB-01 Khách hàng):
        </span>
        <div className="flex flex-wrap items-center gap-1.5">
          <button
            type="button"
            onClick={() => applyPreset('valid')}
            className={`px-2.5 py-1 rounded font-medium transition-colors ${
              mode === 'edit' && !showMissingAlert && !showTaxExistsWarning
                ? 'bg-[#0F766E] text-white'
                : 'bg-[#F1F5F9] text-[#475569] hover:bg-[#E2E8F0]'
            }`}
          >
            1. Tạo hồ sơ chuẩn
          </button>
          <button
            type="button"
            onClick={() => applyPreset('missing')}
            className={`px-2.5 py-1 rounded font-medium transition-colors ${
              showMissingAlert
                ? 'bg-[#BE123C] text-white'
                : 'bg-[#FFF1F2] text-[#BE123C] hover:bg-[#FECDD3]'
            }`}
          >
            2. Thử lỗi thiếu thông tin
          </button>
          <button
            type="button"
            onClick={() => applyPreset('tax_exists')}
            className={`px-2.5 py-1 rounded font-medium transition-colors ${
              showTaxExistsWarning
                ? 'bg-[#B45309] text-white'
                : 'bg-[#FFFBEB] text-[#B45309] hover:bg-[#FDE68A]'
            }`}
          >
            3. Thử lỗi trùng mã số thuế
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
            4. Xem hồ sơ đã lưu
          </button>
        </div>
      </div>

      {/* Page Header */}
      <div>
        <button
          type="button"
          onClick={() => {
            setMode('edit');
            setShowMissingAlert(false);
            setShowTaxExistsWarning(false);
            setErrors({});
          }}
          className="flex items-center text-sm font-medium text-[#475569] hover:text-[#0F172A] mb-3 transition-colors"
        >
          <ArrowLeft size={16} className="mr-2" />
          <span>Danh sách khách hàng</span>
        </button>

        {mode === 'edit' ? (
          <div>
            <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">
              Tạo hồ sơ khách hàng
            </h1>
            <p className="text-sm text-[#475569] mt-1">
              Thêm thông tin khách hàng để sử dụng khi lập hợp đồng.
            </p>
          </div>
        ) : (
          <div>
            <div className="flex flex-wrap items-center gap-3">
              <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">
                {formData.name}
              </h1>
              <Badge status="active" text={formData.statusText || 'Đang hoạt động'} />
            </div>
            <p className="text-sm text-[#475569] mt-1 tabular-nums">
              {formData.id} · Hồ sơ khách hàng
            </p>
          </div>
        )}
      </div>

      {/* CONDITION 1: Missing Required Information Alert Banner */}
      {mode === 'edit' && showMissingAlert && (
        <AlertBanner
          type="error"
          title="Chưa thể lưu hồ sơ khách hàng"
          message="Vui lòng bổ sung 3 thông tin bắt buộc được đánh dấu bên dưới."
        />
      )}

      {/* CONDITION 2: Duplicate Tax Code Warning Banner & Existing Profile Card */}
      {mode === 'edit' && showTaxExistsWarning && (
        <div className="space-y-4">
          <AlertBanner
            type="warning"
            title="Khách hàng đã tồn tại"
            message={`Mã số thuế ${formData.taxCode} đã được sử dụng. Mở hồ sơ hiện có để tiếp tục, không cần tạo khách hàng mới.`}
          />

          {/* Existing Customer Preview Card */}
          <div className="bg-white border border-[#E2E8F0] rounded-lg p-5 shadow-sm">
            <div className="flex items-start justify-between">
              <div>
                <div className="flex items-center gap-2 mb-1.5">
                  <span className="text-sm font-semibold text-[#0284C7]">KH-2026-0148</span>
                  <Badge status="active" text="Đang hoạt động" />
                </div>
                <h3 className="text-lg font-heading font-bold text-[#0F172A] mb-3">
                  Công ty TNHH Logistics Hải An
                </h3>
              </div>
              <Button
                variant="primary"
                size="sm"
                icon={ExternalLink}
                onClick={() => {
                  setFormData(MOCK_CUSTOMERS[0]);
                  setShowTaxExistsWarning(false);
                  setErrors({});
                  setMode('view');
                }}
              >
                Mở hồ sơ khách hàng
              </Button>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-y-2 gap-x-6 text-sm text-[#475569] pt-2 border-t border-[#F1F5F9]">
              <div>
                <span className="text-xs text-[#64748B] block">Mã số thuế</span>
                <span className="font-semibold text-[#0F172A] tabular-nums">0314582796</span>
              </div>
              <div>
                <span className="text-xs text-[#64748B] block">Người đại diện</span>
                <span className="font-semibold text-[#0F172A]">Trần Minh Hải</span>
              </div>
              <div className="md:col-span-2">
                <span className="text-xs text-[#64748B] block">Địa chỉ</span>
                <span className="text-[#0F172A]">25 Nguyễn Thị Minh Khai, Phường Sài Gòn, TP. Hồ Chí Minh</span>
              </div>
              <div className="md:col-span-2">
                <span className="text-xs text-[#64748B] block">Liên hệ</span>
                <span className="text-[#0F172A]">Nguyễn Thị Lan · <span className="tabular-nums">0903 456 789</span></span>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* CONDITION 3: Saved Customer Profile Success Banner */}
      {mode === 'view' && (
        <AlertBanner
          type="success"
          title="Đã tạo hồ sơ khách hàng"
          message="Thông tin đã được lưu. Bạn có thể tạo hợp đồng cho khách hàng này."
        />
      )}

      {/* Main Grid: Content Left, Side Cards Right */}
      <div className="flex flex-col lg:flex-row gap-6 items-start">
        {/* Left Column */}
        <div className="flex-1 w-full space-y-6">
          {mode === 'edit' ? (
            /* --- EDIT MODE FORM --- */
            <form onSubmit={handleSubmit} className="space-y-6">
              {/* Card 1: Thông tin doanh nghiệp */}
              <Card
                title="Thông tin doanh nghiệp"
                subtitle="Thông tin nhận diện và địa chỉ đăng ký của khách hàng."
              >
                <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                  <InputField
                    label="Mã khách hàng"
                    required
                    value={formData.id}
                    onChange={(e) => handleInputChange('id', e.target.value)}
                    placeholder="KH-2026-0148"
                    tabular
                  />

                  <InputField
                    label="Mã số thuế"
                    required
                    value={formData.taxCode}
                    onChange={(e) => handleInputChange('taxCode', e.target.value)}
                    placeholder="Nhập mã số thuế"
                    error={errors.taxCode}
                    tabular
                  />

                  <div className="md:col-span-2">
                    <InputField
                      label="Tên khách hàng"
                      required
                      value={formData.name}
                      onChange={(e) => handleInputChange('name', e.target.value)}
                      placeholder="Nhập tên doanh nghiệp"
                      error={errors.name}
                    />
                  </div>

                  <div className="md:col-span-2">
                    <InputField
                      label="Địa chỉ"
                      required
                      value={formData.address}
                      onChange={(e) => handleInputChange('address', e.target.value)}
                      placeholder="Nhập địa chỉ đăng ký"
                    />
                  </div>

                  <InputField
                    label="Người đại diện"
                    required
                    value={formData.representative}
                    onChange={(e) => handleInputChange('representative', e.target.value)}
                    placeholder="Họ và tên người đại diện"
                  />

                  <InputField
                    label="Chức vụ"
                    value={formData.position}
                    onChange={(e) => handleInputChange('position', e.target.value)}
                    placeholder="Ví dụ: Giám đốc"
                  />
                </div>
              </Card>

              {/* Card 2: Thông tin liên hệ */}
              <Card
                title="Thông tin liên hệ"
                subtitle="Đầu mối trao đổi nghiệp vụ và chứng từ hợp đồng."
              >
                <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                  <InputField
                    label="Người liên hệ"
                    required
                    value={formData.contactPerson}
                    onChange={(e) => handleInputChange('contactPerson', e.target.value)}
                    placeholder="Nhập tên người liên hệ"
                  />

                  <InputField
                    label="Số điện thoại"
                    required
                    value={formData.phone}
                    onChange={(e) => handleInputChange('phone', e.target.value)}
                    placeholder="Nhập số điện thoại"
                    error={errors.phone}
                    tabular
                  />

                  <div className="md:col-span-2">
                    <InputField
                      label="Email"
                      type="email"
                      value={formData.email}
                      onChange={(e) => handleInputChange('email', e.target.value)}
                      placeholder="email@example.com"
                    />
                  </div>
                </div>
              </Card>

              {/* Bottom Action Bar */}
              <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-col sm:flex-row items-center justify-between gap-4 shadow-sm">
                <div className="flex items-center text-sm text-[#475569]">
                  <AlertCircle size={16} className="mr-2 text-[#64748B] shrink-0" />
                  <span>
                    {isTaxDuplicate 
                      ? 'Mở hồ sơ hiện có để tiếp tục' 
                      : 'Kiểm tra thông tin trước khi lưu hồ sơ'}
                  </span>
                </div>

                <div className="flex items-center gap-3 w-full sm:w-auto justify-end">
                  <Button
                    variant="secondary"
                    onClick={() => applyPreset('valid')}
                  >
                    Hủy
                  </Button>
                  
                  <Button
                    type="submit"
                    variant="primary"
                    disabled={isTaxDuplicate}
                    icon={Save}
                  >
                    Lưu khách hàng
                  </Button>
                </div>
              </div>
            </form>
          ) : (
            /* --- VIEW MODE (Saved Customer Profile) --- */
            <div className="space-y-6">
              {/* Card 1: Thông tin doanh nghiệp */}
              <Card title="Thông tin doanh nghiệp">
                <div className="grid grid-cols-1 md:grid-cols-2 gap-y-5 gap-x-6 text-sm">
                  <div>
                    <p className="text-xs text-[#64748B] mb-1">Mã khách hàng</p>
                    <p className="font-semibold text-[#0F172A] tabular-nums">{formData.id}</p>
                  </div>
                  <div>
                    <p className="text-xs text-[#64748B] mb-1">Mã số thuế</p>
                    <p className="font-semibold text-[#0F172A] tabular-nums">{formData.taxCode}</p>
                  </div>
                  <div className="md:col-span-2">
                    <p className="text-xs text-[#64748B] mb-1">Tên khách hàng</p>
                    <p className="font-semibold text-[#0F172A]">{formData.name}</p>
                  </div>
                  <div className="md:col-span-2">
                    <p className="text-xs text-[#64748B] mb-1">Địa chỉ</p>
                    <p className="text-[#0F172A] leading-relaxed">{formData.address}</p>
                  </div>
                  <div>
                    <p className="text-xs text-[#64748B] mb-1">Người đại diện</p>
                    <p className="font-semibold text-[#0F172A]">{formData.representative}</p>
                  </div>
                  <div>
                    <p className="text-xs text-[#64748B] mb-1">Chức vụ</p>
                    <p className="text-[#0F172A]">{formData.position || '—'}</p>
                  </div>
                </div>
              </Card>

              {/* Card 2: Thông tin liên hệ */}
              <Card title="Thông tin liên hệ">
                <div className="grid grid-cols-1 md:grid-cols-2 gap-y-5 gap-x-6 text-sm">
                  <div>
                    <p className="text-xs text-[#64748B] mb-1">Người liên hệ</p>
                    <p className="font-semibold text-[#0F172A]">{formData.contactPerson}</p>
                  </div>
                  <div>
                    <p className="text-xs text-[#64748B] mb-1">Số điện thoại</p>
                    <p className="font-semibold text-[#0F172A] tabular-nums">{formData.phone}</p>
                  </div>
                  <div className="md:col-span-2">
                    <p className="text-xs text-[#64748B] mb-1">Email</p>
                    <a href={`mailto:${formData.email}`} className="text-[#0284C7] hover:underline">
                      {formData.email}
                    </a>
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

                  <Button
                    variant="primary"
                    icon={Plus}
                    onClick={() => onCreateContractForCustomer(formData)}
                  >
                    Tạo hợp đồng
                  </Button>
                </div>
              </div>
            </div>
          )}
        </div>

        {/* Right Column (Side Context Cards) */}
        <div className="w-full lg:w-[320px] shrink-0 space-y-6">
          {/* Card: Hồ sơ khách hàng */}
          <div className="bg-white border border-[#E2E8F0] rounded-lg p-5 shadow-sm">
            <h3 className="font-heading font-semibold text-base text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
              Hồ sơ khách hàng
            </h3>
            <div className="mt-4 space-y-3">
              <div>
                <p className="text-xs text-[#475569] mb-1.5">
                  {mode === 'edit' ? 'Trạng thái sau khi lưu' : 'Trạng thái hiện tại'}
                </p>
                <Badge status="active" text={formData.statusText || 'Đang hoạt động'} />
              </div>
              <p className="text-sm text-[#475569] leading-relaxed">
                Hồ sơ đang hoạt động có thể được sử dụng khi lập hợp đồng.
              </p>
            </div>
          </div>

          {/* Card: Thông tin cần chuẩn bị */}
          <div className="px-3 py-1 space-y-3">
            <h4 className="font-semibold text-sm text-[#0F172A] flex items-center">
              <AlertCircle size={16} className="mr-2 text-[#475569]" />
              <span>Thông tin cần chuẩn bị</span>
            </h4>
            <p className="text-sm text-[#475569] leading-relaxed">
              Mã số thuế giúp nhận diện khách hàng đã có trong hệ thống, tránh tạo hồ sơ trùng.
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
    </div>
  );
}

