import useInvalidField from '../hooks/useInvalidField';
import { formatMoney, parseMoney } from '../services/priceFormatting';
import React, { useState, useEffect, useRef } from 'react';
import {
  ArrowLeft,
  AlertCircle,
  ChevronDown,
  Search,
  Check,
  FileText,
  Edit3,
  SendHorizontal,
  CheckCircle2,
  Paperclip,
  FilePlus2,
  PenTool,
  Ban,
  X
} from 'lucide-react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import DateField, { dmyToIso, isoToDmy } from '../components/ui/DateField';
import TextareaField from '../components/ui/TextareaField';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import AlertBanner from '../components/ui/AlertBanner';
import SubmitApprovalModal from '../components/approval/SubmitApprovalModal';
import CancelContractModal from '../components/contracts/CancelContractModal';
import SendForSigningModal from '../components/contracts/SendForSigningModal';
import { apiFetch, ApiError } from '../services/api';
import { takePickedFiles } from '../services/attachmentPicker';
import useAuthUser from '../hooks/useAuthUser';
import useDevUserId from '../hooks/useDevUserId';
import { PERMISSIONS } from '../services/permissions';
import {
  CONTRACT_STATUS_LABELS as STATUS_LABELS,
  CONTRACT_STATUS_BADGES as STATUS_BADGES,
  ADDENDUM_CHANGE_TYPE_LABELS
} from '../data/contractStatus';

// Quy định tệp đính kèm: giữ khớp với AttachmentRules ở backend (backend vẫn kiểm tra lại).
const ALLOWED_EXTENSIONS = ['.pdf', '.doc', '.docx', '.xls', '.xlsx', '.png', '.jpg', '.jpeg'];
const MAX_FILE_BYTES = 10 * 1024 * 1024;
const MAX_FILES = 10;

const EMPTY_FORM = {
  name: '',
  customerId: '',
  startDate: '',
  endDate: '',
  value: '',
  currency: 'VND',
  paymentTerms: '',
  serviceTerms: ''
};

const CURRENCY_LABELS = { VND: 'VND — Việt Nam Đồng', USD: 'USD — Đô la Mỹ' };

function formatDateTime(iso) {
  const date = new Date(iso);
  const pad = (n) => String(n).padStart(2, '0');
  return `${pad(date.getDate())}/${pad(date.getMonth() + 1)}/${date.getFullYear()} · ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

function formatSize(bytes) {
  return bytes >= 1024 * 1024 ? `${(bytes / (1024 * 1024)).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;
}

// UC-15 A2.x: lý do không sửa được theo trạng thái (backend vẫn chặn lại).
const NOT_EDITABLE_MESSAGES = {
  PendingApproval: { type: 'info', title: 'Hợp đồng đang chờ duyệt', message: 'Hợp đồng đang trong quy trình duyệt nên chưa sửa được.' },
  Approved: { type: 'info', title: 'Hợp đồng đã duyệt', message: 'Hợp đồng đã duyệt không sửa trực tiếp được. Muốn thay đổi nội dung, hãy tạo phụ lục hợp đồng.' },
  Active: { type: 'info', title: 'Hợp đồng đang hiệu lực', message: 'Hợp đồng đã duyệt không sửa trực tiếp được. Muốn thay đổi nội dung, hãy tạo phụ lục hợp đồng.' },
  Rejected: { type: 'warning', title: 'Hợp đồng đã bị từ chối', message: 'Từ chối là trạng thái kết thúc nên hợp đồng không sửa được.' },
  Cancelled: { type: 'info', title: 'Hợp đồng đã hủy', message: 'Hợp đồng đã hủy chỉ được xem.' },
  Expired: { type: 'info', title: 'Hợp đồng đã hết hạn', message: 'Hợp đồng đã hết hạn chỉ được xem.' }
};

// UC-26 A2.x: lý do không sửa được phụ lục theo trạng thái (backend vẫn chặn lại).
const ADDENDUM_NOT_EDITABLE_MESSAGES = {
  PendingApproval: { type: 'info', title: 'Phụ lục đang chờ duyệt', message: 'Phụ lục đang trong quy trình duyệt nên chưa sửa được.' },
  Approved: { type: 'info', title: 'Phụ lục đã duyệt', message: 'Phụ lục đã duyệt không sửa trực tiếp được. Muốn điều chỉnh trước khi ký, hãy hủy phụ lục này và tạo phụ lục mới.' },
  Active: { type: 'info', title: 'Phụ lục đang hiệu lực', message: 'Phụ lục đang hiệu lực chỉ được xem.' },
  Rejected: { type: 'warning', title: 'Phụ lục đã bị từ chối', message: 'Từ chối là trạng thái kết thúc nên phụ lục không sửa trực tiếp được.' },
  Cancelled: { type: 'info', title: 'Phụ lục đã hủy', message: 'Phụ lục đã hủy chỉ được xem.' },
  Expired: { type: 'info', title: 'Phụ lục đã hết hạn', message: 'Phụ lục đã hết hạn chỉ được xem.' }
};

const isEditableStatus = (status) => status === 'Draft' || status === 'RevisionRequested';
const isCancellableStatus = (status) => ['Draft', 'PendingApproval', 'RevisionRequested', 'Approved', 'Active'].includes(status);

function checkFiles(files) {
  if (files.length > MAX_FILES) return `Tối đa ${MAX_FILES} tệp đính kèm.`;
  for (const file of files) {
    const extension = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();
    if (!ALLOWED_EXTENSIONS.includes(extension)) {
      return `Tệp "${file.name}" không đúng định dạng (chấp nhận: ${ALLOWED_EXTENSIONS.join(', ')}).`;
    }
    if (file.size > MAX_FILE_BYTES) return `Tệp "${file.name}" vượt quá ${MAX_FILE_BYTES / (1024 * 1024)} MB.`;
    if (file.size === 0) return `Tệp "${file.name}" rỗng.`;
  }
  return null;
}

export default function ContractPage({
  contractId, preSelectedCustomer, onOpenCustomerDetail, onBack, onSaved, onOpenContract, onCreateAddendum, onEditAddendum
}) {
  const userId = useDevUserId();
  const { can } = useAuthUser();
  const canViewCustomer = can(PERMISSIONS.CustomerView);
  const canUpdateContract = can(PERMISSIONS.ContractUpdate);
  const canSubmitContract = can(PERMISSIONS.ContractSubmit);
  const canCancelContract = can(PERMISSIONS.ContractCancel);
  const canCreateAddendum = can(PERMISSIONS.AmendmentCreate);
  const canUpdateAddendum = can(PERMISSIONS.AmendmentUpdate);
  const canSubmitAddendum = can(PERMISSIONS.AmendmentSubmit);
  // Hợp đồng đã lưu (dữ liệu trả về từ API). Có giá trị = trang ở chế độ xem chi tiết, chưa có = form tạo mới.
  const [contract, setContract] = useState(null);
  const [detailLoading, setDetailLoading] = useState(Boolean(contractId));
  const [detailError, setDetailError] = useState(null);
  // Đang sửa một Hợp đồng đã lưu (PB-17): dùng lại form tạo, khóa ô Khách hàng.
  const [editing, setEditing] = useState(false);
  const mode = contract && !editing ? 'view' : 'edit';
  const [notice, setNotice] = useState(null);

  const [form, setForm] = useState(EMPTY_FORM);
  const [files, setFiles] = useState([]);
  const [removedIds, setRemovedIds] = useState([]);
  const [errors, setErrors] = useState({});
  const [formError, setFormError] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [isSubmitModalOpen, setIsSubmitModalOpen] = useState(false);
  const [submitError, setSubmitError] = useState(null);
  const [isCancelModalOpen, setIsCancelModalOpen] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [cancelError, setCancelError] = useState(null);
  const [isSignModalOpen, setIsSignModalOpen] = useState(false);
  const [signSuccessMessage, setSignSuccessMessage] = useState('');

  // Danh sách khách hàng ĐANG HOẠT ĐỘNG lấy từ API (khách hàng tạm ngưng không được chọn).
  const [customers, setCustomers] = useState([]);
  const [customersState, setCustomersState] = useState('loading'); // loading | ready | error
  const [isDropdownOpen, setIsDropdownOpen] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const customerSelectRef = useRef(null);

  useEffect(() => {
    if (!contractId) return undefined;
    let cancelled = false;
    setDetailLoading(true);
    setDetailError(null);
    apiFetch(`/api/v1/contracts/${contractId}`)
      .then(detail => { if (!cancelled) setContract(detail); })
      .catch(error => {
        if (!cancelled) setDetailError(error.status === 404
          ? 'Không tìm thấy hợp đồng hoặc bạn không có quyền xem.'
          : error.status === 401 ? 'Hãy chọn người dùng để xem hợp đồng.' : 'Không tải được hợp đồng. Vui lòng thử lại.');
      })
      .finally(() => { if (!cancelled) setDetailLoading(false); });
    return () => { cancelled = true; };
  }, [contractId, userId]);

  // Khung chọn khách hàng che các ô bên dưới nên đóng khi bấm ra ngoài hoặc nhấn Esc.
  useEffect(() => {
    if (!isDropdownOpen) return undefined;
    const handlePointerDown = (event) => {
      if (!customerSelectRef.current?.contains(event.target)) setIsDropdownOpen(false);
    };
    const handleKeyDown = (event) => {
      if (event.key === 'Escape') setIsDropdownOpen(false);
    };
    document.addEventListener('mousedown', handlePointerDown);
    document.addEventListener('keydown', handleKeyDown);
    return () => {
      document.removeEventListener('mousedown', handlePointerDown);
      document.removeEventListener('keydown', handleKeyDown);
    };
  }, [isDropdownOpen]);

  useEffect(() => {
    if (contractId) return undefined;
    let cancelled = false;
    setCustomersState('loading');
    setFormError(null);
    apiFetch('/api/v1/customers?status=Active')
      .then((list) => {
        if (cancelled) return;
        setCustomers(list);
        setCustomersState('ready');
      })
      .catch((error) => {
        if (cancelled) return;
        setCustomersState('error');
        if (error instanceof ApiError && error.status === 401) {
          setFormError('Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.');
        } else if (error instanceof ApiError && error.status === 403) {
          setFormError('Vai trò hiện tại không được lập hợp đồng. Hãy đăng nhập bằng tài khoản nhân viên hoặc Trưởng phòng Kinh doanh.');
        } else {
          setFormError('Không tải được danh sách khách hàng. Vui lòng thử lại.');
        }
      });
    return () => {
      cancelled = true;
    };
  }, [contractId, userId]);

  // Đi từ trang Khách hàng sang: chọn sẵn khách hàng đó (khớp theo mã số thuế) nếu họ đang hoạt động.
  useEffect(() => {
    if (customersState !== 'ready' || !preSelectedCustomer) return;
    const match = customers.find((c) => c.id === preSelectedCustomer.id)
      ?? customers.find((c) => c.taxCode === preSelectedCustomer.taxCode);
    if (match) setForm((prev) => ({ ...prev, customerId: match.id }));
  }, [customersState, customers, preSelectedCustomer]);

  const selectedCustomer = customers.find((c) => c.id === form.customerId) ?? null;

  const filteredCustomers = customers.filter((c) => {
    const q = searchQuery.toLowerCase();
    return c.name.toLowerCase().includes(q) || c.code.toLowerCase().includes(q) || c.taxCode.includes(q);
  });

  const setField = (field, value) => {
    setForm((prev) => ({ ...prev, [field]: value }));
    // Sửa ô nào thì bỏ lỗi của ô đó; riêng hai ô ngày cùng dùng chung lỗi "ngày bắt đầu sau ngày kết thúc".
    setErrors((prev) => {
      const next = { ...prev };
      delete next[field];
      if (field === 'startDate' || field === 'endDate') delete next.startDate;
      return next;
    });
  };

  const handleSelectCustomer = (customer) => {
    setField('customerId', customer.id);
    setIsDropdownOpen(false);
  };

  const handlePickFiles = (event) => {
    const picked = takePickedFiles(event.target); // cho phép chọn lại cùng một tệp sau khi đã gỡ
    if (picked.length === 0) return;
    const merged = [...files, ...picked];
    const problem = checkFiles(merged);
    if (problem) {
      setErrors((prev) => ({ ...prev, files: problem }));
      return;
    }
    setFiles(merged);
    setErrors((prev) => {
      const next = { ...prev };
      delete next.files;
      return next;
    });
  };

  const handleRemoveFile = (index) => {
    setFiles((prev) => prev.filter((_, i) => i !== index));
    setErrors((prev) => {
      const next = { ...prev };
      delete next.files;
      return next;
    });
  };

  // Kiểm tra nhanh ở trình duyệt để báo lỗi tức thì; backend vẫn kiểm tra lại toàn bộ.
  const validate = () => {
    const found = {};
    if (!form.name.trim()) found.name = 'Vui lòng nhập tên hợp đồng.';
    if (!form.customerId) found.customerId = 'Vui lòng chọn khách hàng.';

    const startIso = dmyToIso(form.startDate);
    const endIso = dmyToIso(form.endDate);
    if (!form.startDate.trim()) found.startDate = 'Vui lòng nhập ngày bắt đầu.';
    else if (!startIso) found.startDate = 'Ngày bắt đầu không hợp lệ (định dạng DD/MM/YYYY).';
    if (!form.endDate.trim()) found.endDate = 'Vui lòng nhập ngày kết thúc.';
    else if (!endIso) found.endDate = 'Ngày kết thúc không hợp lệ (định dạng DD/MM/YYYY).';
    if (startIso && endIso && startIso > endIso) {
      found.startDate = 'Ngày bắt đầu phải trước hoặc trùng ngày kết thúc.';
    }

    const value = parseMoney(form.value);
    if (!form.value.trim()) found.value = 'Vui lòng nhập giá trị hợp đồng.';
    else if (!value) found.value = 'Nhập số tiền dương, tối đa 2 chữ số thập phân; ví dụ 1.234.567,89.';
    else if (Number(value) <= 0) found.value = 'Giá trị hợp đồng phải lớn hơn 0.';

    if (!form.paymentTerms.trim()) found.paymentTerms = 'Vui lòng nhập điều khoản thanh toán.';
    if (!form.serviceTerms.trim()) found.serviceTerms = 'Vui lòng nhập điều khoản dịch vụ.';

    const fileProblem = checkFiles(files);
    if (fileProblem) found.files = fileProblem;
    else if (keptAttachments.length + files.length > MAX_FILES) found.files = `Tối đa ${MAX_FILES} tệp đính kèm.`;
    return found;
  };

  const keptAttachments = contract ? contract.attachments.filter((a) => !removedIds.includes(a.id)) : [];

  const startEdit = () => {
    setForm({
      name: contract.name,
      customerId: contract.customer.id,
      startDate: isoToDmy(contract.startDate),
      endDate: isoToDmy(contract.endDate),
      value: String(contract.value),
      currency: contract.currency,
      paymentTerms: contract.paymentTerms ?? '',
      serviceTerms: contract.serviceTerms ?? ''
    });
    setFiles([]);
    setRemovedIds([]);
    setErrors({});
    setFormError(null);
    setNotice(null);
    setEditing(true);
  };

  const cancelEdit = () => {
    setErrors({});
    setFormError(null);
    setEditing(false);
  };

  const trackSubmit = useInvalidField(errors, submitting);

  const handleSubmit = async (event) => {
    event?.preventDefault();
    if (submitting) return; // chặn bấm "Lưu nháp" nhiều lần khi đang gửi (double submit)

    const found = validate();
    setErrors(found);
    setFormError(null);
    setIsDropdownOpen(false);
    if (Object.keys(found).length > 0) return;

    const body = new FormData();
    body.append('name', form.name.trim());
    body.append('startDate', dmyToIso(form.startDate));
    body.append('endDate', dmyToIso(form.endDate));
    body.append('value', parseMoney(form.value));
    body.append('currency', form.currency);
    body.append('paymentTerms', form.paymentTerms.trim());
    body.append('serviceTerms', form.serviceTerms.trim());
    files.forEach((file) => body.append('files', file));
    if (contract) {
      // Gửi kèm version đã đọc để backend chặn sửa đè (PB-17).
      body.append('version', contract.version);
      removedIds.forEach((id) => body.append('removedAttachmentIds', id));
    } else {
      body.append('customerId', form.customerId);
    }

    setSubmitting(true);
    try {
      if (contract) {
        const updated = await apiFetch(`/api/v1/contracts/${contract.id}`, { method: 'PUT', body });
        setContract(updated);
        setEditing(false);
        setNotice({ type: 'success', title: 'Đã lưu thay đổi', message: 'Trạng thái hợp đồng giữ nguyên. Gửi duyệt lại khi đã sẵn sàng.' });
        return;
      }
      const created = await apiFetch('/api/v1/contracts', { method: 'POST', body });
      setContract(created);
      onSaved?.(created);
    } catch (error) {
      if (contract && error instanceof ApiError && error.status === 409) {
        // Người khác đã lưu trước hoặc trạng thái đã đổi: không lưu, tải lại dữ liệu mới nhất (UC-15 A6).
        const latest = await apiFetch(`/api/v1/contracts/${contract.id}`).catch(() => null);
        if (latest) setContract(latest);
        setEditing(false);
        setNotice({ type: 'error', title: 'Chưa lưu được thay đổi', message: error.message });
      } else if (error instanceof ApiError && error.status === 400) {
        setErrors(error.errors);
        setFormError('Backend từ chối dữ liệu. Vui lòng kiểm tra các ô báo lỗi.');
      } else if (error instanceof ApiError && error.status === 401) {
        setFormError('Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.');
      } else if (error instanceof ApiError && error.status === 403) {
        setFormError(contract ? error.message : 'Vai trò hiện tại không được lập hợp đồng. Hãy đăng nhập bằng tài khoản nhân viên hoặc Trưởng phòng Kinh doanh.');
      } else {
        setFormError('Không lưu được hợp đồng. Vui lòng thử lại.');
      }
    } finally {
      setSubmitting(false);
    }
  };

  const handleSubmitForApproval = async () => {
    const subject = contract.isAddendum ? 'phụ lục' : 'hợp đồng';
    try {
      const updated = await apiFetch(`/api/v1/contracts/${contract.id}/submit`, {
        method: 'POST',
        body: JSON.stringify({})
      });
      setContract(updated);
      setIsSubmitModalOpen(false);
      setSubmitError(null);
      setFormError(null);
      if (updated.isAddendum) {
        // TASK-58.1: Phụ lục vào Quy trình phê duyệt Phụ lục; Hợp đồng gốc không đổi (ADR 0014).
        setNotice({
          type: 'success',
          title: 'Đã gửi duyệt phụ lục',
          message: 'Phụ lục đã chuyển sang Chờ duyệt và được gửi tới người duyệt bước đầu. Hợp đồng gốc giữ nguyên.'
        });
      }
    } catch (error) {
      const fieldErrors = error instanceof ApiError ? error.errors : {};
      setSubmitError({
        message: error instanceof ApiError ? error.message : `Không thể gửi duyệt ${subject}. Vui lòng thử lại.`,
        errors: fieldErrors
      });
      if (error instanceof ApiError && error.status === 400) {
        setErrors(error.errors);
        setFormError('Backend từ chối gửi duyệt. Vui lòng kiểm tra các lỗi trong cửa sổ xác nhận.');
      } else if (error instanceof ApiError && error.status === 403) {
        setFormError(`Bạn không có quyền gửi duyệt ${subject} này.`);
      } else if (error instanceof ApiError && (error.status === 409 || error.status === 422)) {
        setFormError(error.message);
      } else {
        setFormError(`Không thể gửi duyệt ${subject}. Vui lòng thử lại.`);
      }
    }
  };

  const handleCancelContract = async (reason) => {
    if (cancelling || !contract) return;
    setCancelling(true);
    setCancelError(null);
    try {
      const updated = await apiFetch(`/api/v1/contracts/${contract.id}/cancel`, {
        method: 'POST',
        body: JSON.stringify({ reason, version: contract.version })
      });
      setContract(updated);
      setIsCancelModalOpen(false);
      setNotice({
        type: 'success',
        title: contract.isAddendum ? 'Đã hủy phụ lục' : 'Đã hủy hợp đồng',
        message: contract.isAddendum
          ? 'Phụ lục đã chuyển sang trạng thái Đã hủy. Hợp đồng gốc giữ nguyên trạng thái và hiệu lực.'
          : 'Hợp đồng đã chuyển sang trạng thái Đã hủy và được ghi nhận trong nhật ký hệ thống.'
      });
    } catch (error) {
      if (error instanceof ApiError && error.status === 409) {
        const latest = await apiFetch(`/api/v1/contracts/${contract.id}`).catch(() => null);
        if (latest) setContract(latest);
        setIsCancelModalOpen(false);
        setNotice({ type: 'error', title: 'Chưa thể hủy hồ sơ', message: error.message });
      } else {
        setCancelError(error instanceof ApiError ? error.message : 'Không thể hủy hồ sơ. Vui lòng thử lại.');
      }
    } finally {
      setCancelling(false);
    }
  };

  const canCancelCurrent = Boolean(
    contract
    && contract.owner.id === userId
    && isCancellableStatus(contract.status)
    && (contract.isAddendum ? (canUpdateAddendum || canCancelContract) : canCancelContract)
  );

  const statusLabel = contract ? STATUS_LABELS[contract.status] ?? contract.status : STATUS_LABELS.Draft;
  const statusBadge = contract ? STATUS_BADGES[contract.status] ?? 'draft' : 'draft';
  const hasErrors = Object.keys(errors).length > 0 || formError;

  if (detailLoading) return <p className="text-sm text-[#64748B]">Đang tải hợp đồng...</p>;
  if (detailError) return (
    <div className="space-y-4">
      <Button variant="secondary" icon={ArrowLeft} onClick={onBack}>Danh sách hợp đồng</Button>
      <AlertBanner type="error" title="Chưa thể xem hợp đồng" message={detailError} />
    </div>
  );

  return (
    <div className="space-y-6">
      {/* Page Header */}
      <div>
        <button
          type="button"
          onClick={contract?.parentContract ? () => onOpenContract(contract.parentContract.id) : onBack}
          className="flex items-center text-sm font-medium text-[#475569] hover:text-[#0F172A] mb-3 transition-colors"
        >
          <ArrowLeft size={16} className="mr-2" />
          <span>{contract?.parentContract ? `Hợp đồng ${contract.parentContract.code}` : 'Danh sách hợp đồng'}</span>
        </button>

        {mode === 'edit' ? (
          <div>
            <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">
              {contract ? `Sửa hợp đồng ${contract.code}` : 'Tạo hợp đồng'}
            </h1>
            <p className="text-sm text-[#475569] mt-1">
              {contract
                ? 'Cập nhật nội dung hợp đồng chưa duyệt; trạng thái giữ nguyên sau khi lưu.'
                : 'Lập hợp đồng mới và lưu nháp để chuẩn bị gửi duyệt.'}
            </p>
          </div>
        ) : (
          <div>
            <div className="flex flex-wrap items-center gap-3">
              <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">
                {contract.isAddendum ? 'Phụ lục' : 'Hợp đồng'} {contract.code}
              </h1>
              <Badge status={statusBadge} text={statusLabel} />
            </div>
            <p className="text-sm text-[#475569] mt-1">
              {contract.isAddendum ? `Phụ lục của hợp đồng ${contract.parentContract.code}` : contract.name} · Khách hàng {contract.customer.code}
            </p>
          </div>
        )}
      </div>

      {/* Lỗi: hiện khi lưu thất bại hoặc khi không tải được dữ liệu */}
      {mode === 'edit' && hasErrors && (
        <AlertBanner
          type="error"
          title="Chưa thể lưu hợp đồng"
          message={formError ?? 'Vui lòng kiểm tra các ô báo lỗi bên dưới.'}
        />
      )}

      {/* Góp ý của người duyệt khi Yêu cầu sửa (UC-15 bước 3) */}
      {contract?.status === 'RevisionRequested' && contract.revisionReason && (
        <AlertBanner type="warning" title="Góp ý của người duyệt" message={contract.revisionReason} />
      )}

      {mode === 'view' && notice && <AlertBanner type={notice.type} title={notice.title} message={notice.message} />}
      {mode === 'view' && !contract.isAddendum && NOT_EDITABLE_MESSAGES[contract.status] && (
        <AlertBanner {...NOT_EDITABLE_MESSAGES[contract.status]} />
      )}
      {mode === 'view' && contract.isAddendum && ADDENDUM_NOT_EDITABLE_MESSAGES[contract.status] && (
        <AlertBanner {...ADDENDUM_NOT_EDITABLE_MESSAGES[contract.status]} />
      )}

      {/* Lưu nháp thành công */}
      {mode === 'view' && !notice && contract.status === 'Draft' && (
        <AlertBanner
          type="success"
          title={contract.isAddendum ? 'Đã lưu phụ lục nháp' : 'Đã lưu hợp đồng nháp'}
          message={contract.isAddendum
            ? 'Hợp đồng gốc giữ nguyên cho tới khi phụ lục có hiệu lực.'
            : 'Rà soát khách hàng, thời gian hiệu lực và các điều khoản trước khi gửi duyệt.'}
        />
      )}
      {mode === 'view' && formError && (
        <AlertBanner
          type="error"
          title="Chưa thể gửi duyệt hợp đồng"
          message={formError}
        />
      )}

      {/* Main Grid: Left Form/Detail, Right Context */}
      <div className="flex flex-col lg:flex-row gap-6 items-start">
        {/* Left Column */}
        <div className="flex-1 w-full space-y-6">
          {mode === 'edit' ? (
            /* --- EDIT MODE FORM --- */
            <form onSubmitCapture={trackSubmit} onSubmit={handleSubmit} className="space-y-6" noValidate>
              {/* Card 1: Thông tin chung */}
              <Card
                title="Thông tin chung"
                subtitle="Chọn khách hàng và nhập thông tin nhận diện hợp đồng."
                className="!overflow-visible"
              >
                <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                  <InputField
                    label="Mã hợp đồng"
                    value={contract?.code ?? ''}
                    placeholder="Hệ thống tự sinh khi lưu (HD-YYYY-NNNN)"
                    readOnly
                    disabled
                    tabular
                  />

                  <InputField
                    label="Tên hợp đồng"
                    required
                    value={form.name}
                    onChange={(e) => setField('name', e.target.value)}
                    placeholder="Nhập tên hợp đồng"
                    error={errors.name}
                  />

                  {contract ? (
                    <InputField
                      className="md:col-span-2"
                      label="Khách hàng"
                      value={`${contract.customer.name} · ${contract.customer.code}`}
                      helperText="Không đổi khách hàng khi sửa hợp đồng."
                      readOnly
                      disabled
                    />
                  ) : (
                  /* Searchable Customer Select Dropdown Component */
                  <div ref={customerSelectRef} className="md:col-span-2 relative">
                    <label className="text-sm font-medium text-[#475569] block mb-1.5">
                      Khách hàng <span className="text-red-500">*</span>
                    </label>

                    {/* Trigger Box */}
                    <div
                      tabIndex={0}
                      role="button"
                      aria-invalid={!!errors.customerId}
                      onKeyDown={e => {
                        if (e.key === 'Enter' || e.key === ' ') {
                          e.preventDefault();
                          setIsDropdownOpen(!isDropdownOpen);
                        }
                      }}
                      onClick={() => setIsDropdownOpen(!isDropdownOpen)}
                      className={`h-10 px-3 bg-white rounded border flex items-center justify-between cursor-pointer transition-all ${
                        isDropdownOpen
                          ? 'border-[#0284C7] ring-1 ring-[#0284C7]'
                          : errors.customerId
                            ? 'border-[#BE123C]'
                            : 'border-[#CBD5E1] hover:border-slate-400'
                      }`}
                    >
                      <span className={`text-sm font-medium truncate ${selectedCustomer ? 'text-[#0F172A]' : 'text-[#94A3B8]'}`}>
                        {selectedCustomer?.name ??
                          (customersState === 'loading' ? 'Đang tải danh sách khách hàng...' : 'Chọn khách hàng')}
                      </span>
                      <ChevronDown
                        size={17}
                        className={`text-[#64748B] transition-transform ${isDropdownOpen ? 'rotate-180 text-[#0284C7]' : ''}`}
                      />
                    </div>

                    {errors.customerId ? (
                      <p className="flex items-center text-xs text-[#BE123C] mt-1.5">
                        <AlertCircle size={13} className="mr-1 shrink-0" />
                        <span>{errors.customerId}</span>
                      </p>
                    ) : (
                      selectedCustomer && (
                        <p className="text-xs text-[#475569] mt-1.5 tabular-nums">
                          {selectedCustomer.code} · MST {selectedCustomer.taxCode} · Đang hoạt động
                        </p>
                      )
                    )}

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
                          {filteredCustomers.length === 0 && (
                            <p className="px-4 py-3 text-sm text-[#64748B]">
                              {customersState === 'ready' ? 'Không có khách hàng phù hợp.' : 'Chưa có danh sách khách hàng.'}
                            </p>
                          )}
                          {filteredCustomers.map((cust) => {
                            const isSelected = form.customerId === cust.id;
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
                                    {cust.code} · MST {cust.taxCode}
                                  </p>
                                </div>
                                <div className="flex items-center gap-3 shrink-0">
                                  <Badge status="active" text="Đang hoạt động" />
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
                  )}
                </div>
              </Card>

              {/* Card 2: Hiệu lực và giá trị */}
              <Card title="Hiệu lực và giá trị">
                <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                  <DateField
                    label="Ngày bắt đầu"
                    required
                    value={form.startDate}
                    onChange={(text) => setField('startDate', text)}
                    max={dmyToIso(form.endDate)}
                    error={errors.startDate}
                  />

                  <DateField
                    label="Ngày kết thúc"
                    required
                    value={form.endDate}
                    onChange={(text) => setField('endDate', text)}
                    min={dmyToIso(form.startDate)}
                    error={errors.endDate}
                  />

                  <InputField
                    label="Giá trị hợp đồng"
                    required
                    value={form.value}
                    onChange={(e) => setField('value', e.target.value)}
                    placeholder="1.234.567,89"
                    helperText="Tối đa 2 chữ số thập phân, dùng dấu chấm hoặc dấu phẩy; ví dụ 1.234.567,89."
                    error={errors.value}
                    tabular
                  />

                  <div className="flex flex-col gap-1.5">
                    <label className="text-sm font-medium text-[#475569]">
                      Đơn vị tiền tệ
                    </label>
                    <select
                      aria-invalid={!!errors.currency} value={form.currency}
                      onChange={(e) => setField('currency', e.target.value)}
                      className="w-full h-10 px-3 rounded border border-[#CBD5E1] text-sm text-[#0F172A] outline-none bg-white transition-all focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]"
                    >
                      {Object.entries(CURRENCY_LABELS).map(([code, label]) => (
                        <option key={code} value={code}>{label}</option>
                      ))}
                    </select>
                    {errors.currency && (
                      <p className="flex items-center text-xs text-[#BE123C] mt-0.5">
                        <AlertCircle size={13} className="mr-1 shrink-0" />
                        <span>{errors.currency}</span>
                      </p>
                    )}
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
                    value={form.paymentTerms}
                    onChange={(e) => setField('paymentTerms', e.target.value)}
                    error={errors.paymentTerms}
                  />

                  <TextareaField
                    label="Điều khoản dịch vụ"
                    required
                    rows={4}
                    value={form.serviceTerms}
                    onChange={(e) => setField('serviceTerms', e.target.value)}
                    error={errors.serviceTerms}
                  />
                </div>
              </Card>

              {/* Card 4: Tệp đính kèm */}
              <Card
                title="Tệp đính kèm"
                subtitle={`Không bắt buộc khi lưu nháp. Định dạng ${ALLOWED_EXTENSIONS.join(', ')}; tối đa ${MAX_FILES} tệp, mỗi tệp ${MAX_FILE_BYTES / (1024 * 1024)} MB.`}
              >
                <div className="space-y-3">
                  {keptAttachments.length > 0 && (
                    <ul className="divide-y divide-[#F1F5F9] border border-[#E2E8F0] rounded-lg">
                      {keptAttachments.map((file) => (
                        <li key={file.id} className="px-3 py-2 flex items-center justify-between text-sm">
                          <span className="min-w-0 truncate text-[#0F172A]">
                            {file.fileName} <span className="text-xs text-[#64748B] tabular-nums">({formatSize(file.sizeBytes)})</span>
                          </span>
                          <button
                            type="button"
                            onClick={() => setRemovedIds((prev) => [...prev, file.id])}
                            aria-label={`Bỏ tệp ${file.fileName}`}
                            className="ml-3 p-1 rounded text-[#64748B] hover:bg-[#F1F5F9] hover:text-[#BE123C]"
                          >
                            <X size={15} />
                          </button>
                        </li>
                      ))}
                    </ul>
                  )}

                  <label className="inline-flex items-center h-10 px-4 rounded border border-[#CBD5E1] bg-white text-sm font-semibold text-[#0F172A] cursor-pointer hover:bg-[#F8FAFC] hover:border-[#94A3B8] transition-colors">
                    <Paperclip size={16} className="mr-2 shrink-0" />
                    Chọn tệp
                    <input
                      type="file"
                      multiple
                      accept={ALLOWED_EXTENSIONS.join(',')}
                      onChange={handlePickFiles}
                      className="hidden"
                    />
                  </label>

                  {files.length > 0 && (
                    <ul className="divide-y divide-[#F1F5F9] border border-[#E2E8F0] rounded-lg">
                      {files.map((file, index) => (
                        <li key={`${file.name}-${index}`} className="px-3 py-2 flex items-center justify-between text-sm">
                          <span className="min-w-0 truncate text-[#0F172A]">
                            {file.name} <span className="text-xs text-[#64748B] tabular-nums">({formatSize(file.size)})</span>
                          </span>
                          <button
                            type="button"
                            onClick={() => handleRemoveFile(index)}
                            aria-label={`Gỡ tệp ${file.name}`}
                            className="ml-3 p-1 rounded text-[#64748B] hover:bg-[#F1F5F9] hover:text-[#BE123C]"
                          >
                            <X size={15} />
                          </button>
                        </li>
                      ))}
                    </ul>
                  )}

                  {errors.files && (
                    <p className="flex items-center text-xs text-[#BE123C]">
                      <AlertCircle size={13} className="mr-1 shrink-0" />
                      <span>{errors.files}</span>
                    </p>
                  )}
                </div>
              </Card>

              {/* Action Footer Bar */}
              <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-col sm:flex-row items-center justify-between gap-4 shadow-sm">
                <div className="flex items-center text-sm text-[#475569]">
                  <AlertCircle size={16} className="mr-2 text-[#64748B] shrink-0" />
                  <span>{contract ? 'Trạng thái hợp đồng giữ nguyên sau khi lưu' : 'Hợp đồng mới được lưu ở trạng thái Nháp'}</span>
                </div>

                <div className="flex items-center gap-3 w-full sm:w-auto justify-end">
                  <Button variant="secondary" onClick={contract ? cancelEdit : onBack} disabled={submitting}>
                    Hủy
                  </Button>

                  <Button type="submit" variant="primary" icon={FileText} disabled={submitting}>
                    {submitting ? 'Đang lưu...' : contract ? 'Lưu' : 'Lưu nháp'}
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
                      <p className="font-semibold text-[#0F172A] tabular-nums">{contract.code}</p>
                    </div>
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Tên hợp đồng</p>
                      <p className="font-semibold text-[#0F172A]">{contract.name}</p>
                    </div>
                  </div>

                  <div className="pt-2 border-t border-[#F1F5F9]">
                    <p className="text-xs text-[#64748B] mb-2">Khách hàng</p>
                    <div className="p-3 bg-[#F8FAFC] border border-[#E2E8F0] rounded-lg flex items-center justify-between">
                      <div>
                        {canViewCustomer ? (
                          <button
                            type="button"
                            onClick={() => onOpenCustomerDetail && onOpenCustomerDetail(contract.customer)}
                            className="text-sm font-semibold text-[#0284C7] hover:underline text-left block"
                          >
                            {contract.customer.name}
                          </button>
                        ) : (
                          <p className="text-sm font-semibold text-[#0F172A]">{contract.customer.name}</p>
                        )}
                        <p className="text-xs text-[#64748B] mt-1 tabular-nums">
                          {contract.customer.code} · MST {contract.customer.taxCode}
                        </p>
                      </div>
                      <Badge status="active" text="Đang hoạt động" />
                    </div>
                  </div>
                </div>
              </Card>

              {contract.isAddendum ? (
              <Card title="Nội dung thay đổi">
                <div className="space-y-5 text-sm">
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Loại thay đổi</p>
                      <p className="font-semibold text-[#0F172A]">
                        {contract.changeTypes.map((type) => ADDENDUM_CHANGE_TYPE_LABELS[type] ?? type).join(', ')}
                      </p>
                    </div>
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Ngày hiệu lực</p>
                      <p className="font-semibold text-[#0F172A] tabular-nums">{isoToDmy(contract.startDate)}</p>
                    </div>
                    {contract.endDate && (
                      <div>
                        <p className="text-xs text-[#64748B] mb-1">Ngày kết thúc mới</p>
                        <p className="font-semibold text-[#0F172A] tabular-nums">{isoToDmy(contract.endDate)}</p>
                      </div>
                    )}
                  </div>
                  <div className="pt-3 border-t border-[#F1F5F9]">
                    <p className="text-xs text-[#64748B] mb-1.5">Nội dung thay đổi</p>
                    <p className="text-[#0F172A] leading-relaxed whitespace-pre-wrap">{contract.serviceTerms}</p>
                  </div>
                  {contract.paymentTerms && (
                    <div className="pt-3 border-t border-[#F1F5F9]">
                      <p className="text-xs text-[#64748B] mb-1.5">Điều khoản thanh toán mới</p>
                      <p className="text-[#0F172A] leading-relaxed whitespace-pre-wrap">{contract.paymentTerms}</p>
                    </div>
                  )}
                </div>
              </Card>
              ) : (
              <>
              {/* Card 2: Hiệu lực và giá trị */}
              <Card title="Hiệu lực và giá trị">
                <div className="space-y-5">
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-5 text-sm">
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Ngày bắt đầu</p>
                      <p className="font-semibold text-[#0F172A] tabular-nums">{isoToDmy(contract.startDate)}</p>
                    </div>
                    <div>
                      <p className="text-xs text-[#64748B] mb-1">Ngày kết thúc</p>
                      <p className="font-semibold text-[#0F172A] tabular-nums">{isoToDmy(contract.endDate)}</p>
                    </div>
                  </div>

                  <div className="pt-2 border-t border-[#F1F5F9]">
                    <p className="text-xs text-[#64748B] mb-1">Giá trị hợp đồng</p>
                    <p className="text-2xl font-heading font-bold text-[#0F172A] tabular-nums tracking-tight">
                      {formatMoney(contract.value, contract.currency)}
                    </p>
                  </div>
                </div>
              </Card>

              {/* Card 3: Điều khoản hợp đồng */}
              <Card title="Điều khoản hợp đồng">
                <div className="space-y-5 text-sm">
                  <div>
                    <p className="text-xs text-[#64748B] mb-1.5">Điều khoản thanh toán</p>
                    <p className="text-[#0F172A] leading-relaxed whitespace-pre-wrap">{contract.paymentTerms}</p>
                  </div>
                  <div className="pt-3 border-t border-[#F1F5F9]">
                    <p className="text-xs text-[#64748B] mb-1.5">Điều khoản dịch vụ</p>
                    <p className="text-[#0F172A] leading-relaxed whitespace-pre-wrap">{contract.serviceTerms}</p>
                  </div>
                </div>
              </Card>
              </>
              )}

              {/* Card 4: Tệp đính kèm */}
              <Card title="Tệp đính kèm">
                {contract.attachments.length === 0 ? (
                  <p className="text-sm text-[#64748B]">Chưa có tệp đính kèm.</p>
                ) : (
                  <ul className="divide-y divide-[#F1F5F9] text-sm">
                    {contract.attachments.map((file) => (
                      <li key={file.id} className="py-2 flex items-center justify-between">
                        <span className="flex items-center min-w-0 text-[#0F172A]">
                          <Paperclip size={15} className="mr-2 shrink-0 text-[#64748B]" />
                          <span className="truncate">{file.fileName}</span>
                        </span>
                        <span className="ml-3 text-xs text-[#64748B] tabular-nums shrink-0">{formatSize(file.sizeBytes)}</span>
                      </li>
                    ))}
                  </ul>
                )}
              </Card>

              {/* Action Footer Bar */}
              <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-col sm:flex-row items-center justify-between gap-4 shadow-sm">
                <div className="flex items-center text-sm text-[#15803D]">
                  <CheckCircle2 size={16} className="mr-2 text-[#16A34A] shrink-0" />
                  <span className="font-medium">{signSuccessMessage || 'Thông tin đã được lưu'}</span>
                </div>

                <div className="flex items-center gap-3 w-full sm:w-auto justify-end">
                  {/* UC-16, PB-18, TASK-66: chỉ Người phụ trách có quyền gửi duyệt gửi ký điện tử khi Đã duyệt. */}
                  {contract.status === 'Approved' && contract.owner.id === userId && (contract.isAddendum ? canSubmitAddendum : canSubmitContract) && (
                    <Button
                      variant="primary"
                      icon={PenTool}
                      onClick={() => setIsSignModalOpen(true)}
                    >
                      Gửi ký điện tử
                    </Button>
                  )}

                  {/* PB-17: chỉ Người phụ trách có quyền Contract.Update sửa được, và chỉ ở Nháp hoặc Yêu cầu sửa. */}
                  {/* Phụ lục hợp đồng (UC-25): chỉ lập cho Hợp đồng Đã duyệt hoặc Hiệu lực. */}
                  {canCreateAddendum && !contract.isAddendum && (contract.status === 'Approved' || contract.status === 'Active') && (
                    <Button variant="primary" icon={FilePlus2} onClick={onCreateAddendum}>
                      Tạo phụ lục
                    </Button>
                  )}

                  {/* Sửa Phụ lục chưa duyệt (PB-28, UC-26): chỉ Người phụ trách khi Nháp hoặc Yêu cầu sửa. */}
                  {contract.isAddendum && canUpdateAddendum && contract.owner.id === userId && isEditableStatus(contract.status) && onEditAddendum && (
                    <Button variant="secondary" icon={Edit3} onClick={() => onEditAddendum(contract.id)}>
                      Chỉnh sửa
                    </Button>
                  )}

                  {/* Hủy Hợp đồng / Hủy Phụ lục (PB-21, PB-28, UC-19, UC-26 A1): ẩn ở trạng thái kết thúc (Expired, Cancelled, Rejected). */}
                  {canCancelCurrent && (
                    <Button
                      variant="destructive"
                      icon={Ban}
                      onClick={() => {
                        setCancelError(null);
                        setIsCancelModalOpen(true);
                      }}
                    >
                      {contract.isAddendum ? 'Hủy phụ lục' : 'Hủy hợp đồng'}
                    </Button>
                  )}

                  {!contract.isAddendum && canUpdateContract && contract.owner.id === userId && isEditableStatus(contract.status) && (
                    <Button variant="secondary" icon={Edit3} onClick={startEdit}>
                      Chỉnh sửa
                    </Button>
                  )}

                  {!contract.isAddendum && canSubmitContract && contract.owner.id === userId && <Button
                    variant="primary"
                    icon={SendHorizontal}
                    onClick={() => {
                      setSubmitError(null);
                      setIsSubmitModalOpen(true);
                    }}
                    disabled={!isEditableStatus(contract.status)}
                  >
                      Gửi duyệt
                  </Button>}

                  {/* Gửi duyệt Phụ lục (TASK-58.1, UC-25 bước 7, UC-03): chỉ Người phụ trách khi Nháp hoặc Yêu cầu sửa. */}
                  {contract.isAddendum && canSubmitAddendum && contract.owner.id === userId && isEditableStatus(contract.status) && (
                    <Button
                      variant="primary"
                      icon={SendHorizontal}
                      onClick={() => {
                        setSubmitError(null);
                        setIsSubmitModalOpen(true);
                      }}
                    >
                      Gửi duyệt
                    </Button>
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
                <Badge status={statusBadge} text={statusLabel} />
              </div>
              <p className="text-sm text-[#475569] leading-relaxed">
                Lưu nháp để rà soát nội dung trước khi gửi duyệt.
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

          {mode === 'view' && contract.addenda?.length > 0 && (
            <div className="bg-white border border-[#E2E8F0] rounded-lg p-5 shadow-sm">
              <h3 className="font-heading font-semibold text-base text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
                Phụ lục hợp đồng
              </h3>
              <ul className="mt-3 divide-y divide-[#F1F5F9]">
                {contract.addenda.map((addendum) => (
                  <li key={addendum.id} className="py-2 flex items-center justify-between gap-3">
                    <button
                      type="button"
                      onClick={() => onOpenContract(addendum.id)}
                      className="text-sm font-semibold text-[#0284C7] hover:underline tabular-nums text-left"
                    >
                      {addendum.code}
                    </button>
                    <Badge status={STATUS_BADGES[addendum.status] ?? 'draft'} text={STATUS_LABELS[addendum.status] ?? addendum.status} />
                  </li>
                ))}
              </ul>
            </div>
          )}

          {/* Card 3: Thông tin ghi nhận (Chỉ hiển thị khi đã lưu) */}
          {mode === 'view' && (
            <div className="bg-white border border-[#E2E8F0] rounded-lg p-5 shadow-sm space-y-4">
              <h3 className="font-heading font-semibold text-base text-[#0F172A] pb-3 border-b border-[#F1F5F9]">
                Thông tin ghi nhận
              </h3>
              <div>
                <p className="text-xs text-[#64748B] mb-0.5">Người tạo</p>
                <p className="text-sm font-semibold text-[#0F172A]">{contract.owner.fullName}</p>
              </div>
              <div>
                <p className="text-xs text-[#64748B] mb-0.5">Ngày tạo</p>
                <p className="text-sm font-medium text-[#0F172A] tabular-nums">{formatDateTime(contract.createdAt)}</p>
              </div>
              <div>
                <p className="text-xs text-[#64748B] mb-0.5">Bộ phận</p>
                <p className="text-sm font-medium text-[#0F172A]">{contract.owner.departmentName}</p>
              </div>
            </div>
          )}
        </div>
      </div>

      <SubmitApprovalModal
        isOpen={isSubmitModalOpen}
        onClose={() => {
          setSubmitError(null);
          setIsSubmitModalOpen(false);
        }}
        onConfirm={handleSubmitForApproval}
        contract={contract}
        submitError={submitError}
      />

      <CancelContractModal
        isOpen={isCancelModalOpen}
        onClose={() => {
          if (!cancelling) {
            setCancelError(null);
            setIsCancelModalOpen(false);
          }
        }}
        onConfirm={handleCancelContract}
        contract={contract}
        submitting={cancelling}
        serverError={cancelError}
      />

      <SendForSigningModal
        isOpen={isSignModalOpen}
        onClose={() => setIsSignModalOpen(false)}
        contract={contract}
        onSent={(result) => setSignSuccessMessage(result.message)}
      />
    </div>
  );
}
