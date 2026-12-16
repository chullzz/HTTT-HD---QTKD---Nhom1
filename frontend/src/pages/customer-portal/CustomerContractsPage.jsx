import React, { useEffect, useState } from 'react';
import { Link, Navigate, useNavigate, useParams } from 'react-router';
import {
  ArrowLeft,
  Download,
  ExternalLink,
  FilePlus2,
  FileText,
  GitBranch,
  Search,
  Send,
} from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import Card from '../../components/ui/Card';
import AlertBanner from '../../components/ui/AlertBanner';
import { ADDENDUM_CHANGE_TYPE_LABELS } from '../../data/contractStatus';
import {
  downloadCustomerContractAttachment,
  getCustomerContractDetail,
  getCustomerContracts,
  isCustomerAuthenticated,
  submitCustomerContractChangeRequest,
} from '../../services/customerApi';

const STATUS_META = {
  Approved: { label: 'Đã duyệt', badge: 'bg-sky-50 text-sky-700 border-sky-200' },
  Active: { label: 'Hiệu lực', badge: 'bg-emerald-50 text-emerald-700 border-emerald-200' },
  Expired: { label: 'Hết hạn', badge: 'bg-slate-100 text-slate-600 border-slate-200' },
};

const REQUEST_STATUS_LABELS = {
  Submitted: 'Đã tiếp nhận',
  InProgress: 'Đang xử lý',
  Completed: 'Đã lập phụ lục',
  Rejected: 'Từ chối',
};

const CHANGE_TYPE_OPTIONS = [
  { value: 'ExtendTerm', label: 'Gia hạn thời hạn hợp đồng' },
  { value: 'AdjustValue', label: 'Điều chỉnh giá trị / phạm vi tài chính' },
  { value: 'ChangeServiceScope', label: 'Bổ sung / điều chỉnh dịch vụ' },
  { value: 'ChangePaymentTerms', label: 'Thay đổi điều khoản thanh toán' },
  { value: 'Other', label: 'Thay đổi khác' },
];

const CHANGE_TYPE_LABELS = Object.fromEntries(CHANGE_TYPE_OPTIONS.map((o) => [o.value, o.label]));

function formatDate(value) {
  if (!value) return '—';
  return new Date(value).toLocaleDateString('vi-VN');
}

function formatMoney(value, currency = 'VND') {
  if (value == null) return '—';
  return `${new Intl.NumberFormat('vi-VN').format(value)} ${currency || 'VND'}`;
}

function StatusBadge({ status }) {
  const meta = STATUS_META[status] ?? {
    label: status,
    badge: 'bg-slate-100 text-slate-700 border-slate-200',
  };
  return (
    <span className={`inline-flex items-center px-2 py-0.5 rounded border text-xs font-medium ${meta.badge}`}>
      {meta.label}
    </span>
  );
}

export default function CustomerContractsPage() {
  const { contractId } = useParams();
  const navigate = useNavigate();

  const [contracts, setContracts] = useState([]);
  const [searchInput, setSearchInput] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [listLoading, setListLoading] = useState(true);
  const [notLinked, setNotLinked] = useState(false);
  const [listError, setListError] = useState('');

  const [detail, setDetail] = useState(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState('');
  const [attachmentError, setAttachmentError] = useState('');
  const [downloadingId, setDownloadingId] = useState(null);

  const [showChangeForm, setShowChangeForm] = useState(false);
  const [changeType, setChangeType] = useState('ExtendTerm');
  const [changeContent, setChangeContent] = useState('');
  const [changeReason, setChangeReason] = useState('');
  const [submittingChange, setSubmittingChange] = useState(false);
  const [changeError, setChangeError] = useState('');
  const [fieldErrors, setFieldErrors] = useState({});
  const [submittedRequest, setSubmittedRequest] = useState(null);
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());

  useEffect(() => {
    if (!isCustomerAuthenticated()) return;

    let cancelled = false;
    setListLoading(true);
    setListError('');

    getCustomerContracts({ q: appliedSearch, status: statusFilter })
      .then((data) => {
        if (cancelled) return;
        setContracts(Array.isArray(data) ? data : []);
      })
      .catch((err) => {
        if (cancelled) return;
        if (err?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else {
          setListError(err?.message ?? 'Không tải được danh sách hợp đồng.');
        }
      })
      .finally(() => {
        if (!cancelled) setListLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, [appliedSearch, statusFilter]);

  useEffect(() => {
    if (!isCustomerAuthenticated() || !contractId) {
      setDetail(null);
      setDetailError('');
      setAttachmentError('');
      setShowChangeForm(false);
      setSubmittedRequest(null);
      return;
    }

    let cancelled = false;
    setDetailLoading(true);
    setDetailError('');
    setAttachmentError('');
    setShowChangeForm(false);
    setSubmittedRequest(null);
    setChangeError('');
    setFieldErrors({});
    setIdempotencyKey(crypto.randomUUID());

    getCustomerContractDetail(contractId)
      .then((data) => {
        if (!cancelled) setDetail(data);
      })
      .catch((err) => {
        if (cancelled) return;
        if (err?.payload?.code === 'customer_portal.not_linked') {
          setNotLinked(true);
        } else {
          setDetailError(err?.message ?? 'Không tải được chi tiết hồ sơ.');
        }
      })
      .finally(() => {
        if (!cancelled) setDetailLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, [contractId]);

  if (!isCustomerAuthenticated()) {
    return <Navigate to="/cong-khach-hang/dang-nhap" replace />;
  }

  const handleSearchSubmit = (e) => {
    e.preventDefault();
    setAppliedSearch(searchInput.trim());
  };

  const handleOpenAttachment = async (attachment, preview = false) => {
    if (!detail) return;
    setAttachmentError('');
    setDownloadingId(attachment.id);
    try {
      const file = await downloadCustomerContractAttachment(detail.id, attachment.id);
      if (!file) return;
      const url = URL.createObjectURL(file.blob);
      if (preview) {
        window.open(url, '_blank', 'noopener,noreferrer');
      } else {
        const link = document.createElement('a');
        link.href = url;
        link.download = attachment.fileName || 'tai-lieu';
        document.body.appendChild(link);
        link.click();
        link.remove();
      }
      setTimeout(() => URL.revokeObjectURL(url), 60_000);
    } catch (err) {
      setAttachmentError(err?.message ?? 'Tài liệu không còn khả dụng hoặc bạn không có quyền truy cập.');
    } finally {
      setDownloadingId(null);
    }
  };

  const handleSubmitChange = async (e) => {
    e.preventDefault();
    if (!detail || submittingChange) return;

    setSubmittingChange(true);
    setChangeError('');
    setFieldErrors({});

    try {
      const created = await submitCustomerContractChangeRequest(
        detail.id,
        {
          changeType,
          content: changeContent,
          reason: changeReason,
        },
        idempotencyKey
      );
      setSubmittedRequest(created);
      setShowChangeForm(false);
      setChangeContent('');
      setChangeReason('');
      setIdempotencyKey(crypto.randomUUID());

      const refreshed = await getCustomerContractDetail(detail.id);
      setDetail(refreshed);
    } catch (err) {
      setChangeError(err?.message ?? 'Không thể gửi đề nghị thay đổi hợp đồng.');
      setFieldErrors(err?.payload?.errors ?? {});
    } finally {
      setSubmittingChange(false);
    }
  };

  return (
    <CustomerPortalLayout
      title="Hợp đồng và phụ lục của tôi"
      subtitle="Tra cứu hợp đồng, phụ lục gắn theo và gửi đề nghị thay đổi hợp đồng để lập phụ lục."
    >
      {notLinked && (
        <AlertBanner
          type="warning"
          title="Tài khoản chưa liên kết với Hồ sơ Khách hàng"
          message="Quý khách chưa thể xem hợp đồng và phụ lục. Vui lòng liên hệ Bộ phận Kinh doanh để xác nhận liên kết."
          className="mb-4"
        />
      )}

      {listError && <AlertBanner type="error" title={listError} className="mb-4" />}

      {contractId ? (
        <div className="space-y-4">
          <div className="flex items-center justify-between gap-3">
            <button
              type="button"
              onClick={() => navigate('/cong-khach-hang/hop-dong')}
              className="inline-flex items-center gap-1.5 text-sm font-medium text-[#0F766E] hover:underline"
            >
              <ArrowLeft size={16} />
              Quay lại danh sách hợp đồng
            </button>
          </div>

          {detailError && <AlertBanner type="error" title={detailError} />}

          {detailLoading ? (
            <Card>
              <p className="text-sm text-[#475569]">Đang tải chi tiết hồ sơ...</p>
            </Card>
          ) : (
            detail && (
              <>
                <Card
                  title={`${detail.code} — ${detail.name}`}
                  subtitle={detail.isAddendum ? 'Phụ lục hợp đồng' : 'Hợp đồng gốc'}
                  headerAction={
                    <div className="flex items-center gap-2">
                      <StatusBadge status={detail.status} />
                      {detail.canRequestChange && (
                        <button
                          type="button"
                          onClick={() => {
                            setShowChangeForm((prev) => !prev);
                            setChangeError('');
                            setFieldErrors({});
                          }}
                          className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded bg-[#0F766E] text-white text-xs font-semibold hover:bg-[#115E59] transition-colors"
                        >
                          <FilePlus2 size={14} />
                          Đề nghị thay đổi
                        </button>
                      )}
                    </div>
                  }
                >
                  {detail.isAddendum && detail.parentContract && (
                    <div className="mb-4 rounded-lg border border-[#CCFBF1] bg-[#F0FDFA] p-3 text-sm flex flex-wrap items-center justify-between gap-2">
                      <div>
                        <span className="text-xs font-medium text-[#0F766E] block">Hợp đồng gốc liên quan</span>
                        <span className="font-semibold text-[#0F172A]">
                          {detail.parentContract.code} — {detail.parentContract.name}
                        </span>
                      </div>
                      <Link
                        to={`/cong-khach-hang/hop-dong/${detail.parentContract.id}`}
                        className="inline-flex items-center gap-1 text-xs font-semibold text-[#0F766E] hover:underline"
                      >
                        Xem hợp đồng gốc
                        <ExternalLink size={13} />
                      </Link>
                    </div>
                  )}

                  <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3 text-sm">
                    <div>
                      <dt className="text-xs text-[#64748B]">Hiệu lực từ ngày</dt>
                      <dd className="font-medium text-[#0F172A]">{formatDate(detail.effectiveDate)}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-[#64748B]">Ngày hết hạn</dt>
                      <dd className="font-medium text-[#0F172A]">{formatDate(detail.expiryDate)}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-[#64748B]">Giá trị</dt>
                      <dd className="font-semibold text-[#0F172A] tabular-nums">
                        {formatMoney(detail.contractValue, detail.currency)}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs text-[#64748B]">Nhân viên phụ trách</dt>
                      <dd className="text-[#0F172A]">{detail.ownerName ?? 'Bộ phận Kinh doanh'}</dd>
                    </div>
                    {detail.isAddendum && detail.changeTypes?.length > 0 && (
                      <div className="sm:col-span-2">
                        <dt className="text-xs text-[#64748B]">Nội dung điều chỉnh</dt>
                        <dd className="mt-1 flex flex-wrap gap-1.5">
                          {detail.changeTypes.map((type) => (
                            <span
                              key={type}
                              className="px-2 py-0.5 rounded bg-[#F1F5F9] text-[#334155] text-xs font-medium"
                            >
                              {ADDENDUM_CHANGE_TYPE_LABELS[type] ?? CHANGE_TYPE_LABELS[type] ?? type}
                            </span>
                          ))}
                        </dd>
                      </div>
                    )}
                  </dl>

                  {(detail.serviceTerms || detail.paymentTerms) && (
                    <div className="mt-5 pt-4 border-t border-[#E2E8F0] grid grid-cols-1 gap-4 md:grid-cols-2 text-sm">
                      <div>
                        <p className="text-xs font-medium text-[#64748B] mb-1">Phạm vi dịch vụ</p>
                        <p className="text-[#334155] whitespace-pre-line">{detail.serviceTerms || '—'}</p>
                      </div>
                      <div>
                        <p className="text-xs font-medium text-[#64748B] mb-1">Điều khoản thanh toán</p>
                        <p className="text-[#334155] whitespace-pre-line">{detail.paymentTerms || '—'}</p>
                      </div>
                    </div>
                  )}
                </Card>

                {submittedRequest && (
                  <AlertBanner
                    type="success"
                    title={`Đã tiếp nhận đề nghị thay đổi ${submittedRequest.requestCode}`}
                    message={`Trạng thái: ${REQUEST_STATUS_LABELS[submittedRequest.status] ?? submittedRequest.status}. Hợp đồng gốc giữ nguyên và đề nghị đã chuyển tới Nhân viên Kinh doanh để lập phụ lục.`}
                  />
                )}

                {showChangeForm && detail.canRequestChange && (
                  <Card
                    title="Gửi đề nghị thay đổi hợp đồng"
                    subtitle="Đề nghị sẽ được chuyển tới Nhân viên Kinh doanh để lập phụ lục; hợp đồng hiện tại không bị sửa trực tiếp."
                  >
                    {changeError && <AlertBanner type="error" title={changeError} className="mb-4" />}
                    <form onSubmit={handleSubmitChange} className="space-y-4">
                      <div>
                        <label className="block text-xs font-semibold text-[#334155] mb-1">
                          Loại nội dung đề nghị thay đổi
                        </label>
                        <select
                          value={changeType}
                          onChange={(e) => setChangeType(e.target.value)}
                          className="w-full rounded border border-[#CBD5E1] px-3 py-2 text-sm text-[#0F172A] focus:outline-none focus:border-[#0F766E]"
                        >
                          {CHANGE_TYPE_OPTIONS.map((option) => (
                            <option key={option.value} value={option.value}>
                              {option.label}
                            </option>
                          ))}
                        </select>
                      </div>

                      <div>
                        <label className="block text-xs font-semibold text-[#334155] mb-1">
                          Nội dung đề nghị thay đổi <span className="text-red-600">*</span>
                        </label>
                        <textarea
                          rows={3}
                          value={changeContent}
                          onChange={(e) => setChangeContent(e.target.value)}
                          placeholder="Ví dụ: Gia hạn hợp đồng thêm 12 tháng, bổ sung dịch vụ lưu kho..."
                          className="w-full rounded border border-[#CBD5E1] px-3 py-2 text-sm text-[#0F172A] focus:outline-none focus:border-[#0F766E]"
                        />
                        {fieldErrors.content?.[0] && (
                          <p className="mt-1 text-xs text-red-600">{fieldErrors.content[0]}</p>
                        )}
                      </div>

                      <div>
                        <label className="block text-xs font-semibold text-[#334155] mb-1">
                          Lý do đề nghị <span className="text-red-600">*</span>
                        </label>
                        <textarea
                          rows={2}
                          value={changeReason}
                          onChange={(e) => setChangeReason(e.target.value)}
                          placeholder="Nêu rõ lý do cần điều chỉnh hợp đồng..."
                          className="w-full rounded border border-[#CBD5E1] px-3 py-2 text-sm text-[#0F172A] focus:outline-none focus:border-[#0F766E]"
                        />
                        {fieldErrors.reason?.[0] && (
                          <p className="mt-1 text-xs text-red-600">{fieldErrors.reason[0]}</p>
                        )}
                      </div>

                      <div className="flex items-center justify-end gap-2">
                        <button
                          type="button"
                          onClick={() => setShowChangeForm(false)}
                          className="px-3 py-2 rounded border border-[#CBD5E1] text-sm font-medium text-[#475569] hover:bg-[#F8FAFC]"
                        >
                          Hủy
                        </button>
                        <button
                          type="submit"
                          disabled={submittingChange}
                          className="inline-flex items-center gap-1.5 px-4 py-2 rounded bg-[#0F766E] text-white text-sm font-semibold hover:bg-[#115E59] disabled:opacity-50"
                        >
                          <Send size={14} />
                          {submittingChange ? 'Đang gửi...' : 'Gửi đề nghị'}
                        </button>
                      </div>
                    </form>
                  </Card>
                )}

                <Card title="Tài liệu được phép xem" subtitle="Chỉ hiển thị tài liệu phát hành cho Khách hàng">
                  {attachmentError && <AlertBanner type="error" title={attachmentError} className="mb-3" />}
                  {!detail.attachments?.length ? (
                    <p className="text-sm text-[#64748B]">Chưa có tài liệu nào được chia sẻ cho hồ sơ này.</p>
                  ) : (
                    <ul className="divide-y divide-[#E2E8F0]">
                      {detail.attachments.map((att) => (
                        <li key={att.id} className="py-2.5 flex flex-wrap items-center justify-between gap-2 text-sm">
                          <div className="flex items-center gap-2 min-w-0">
                            <FileText size={16} className="text-[#0F766E] shrink-0" />
                            <span className="font-medium text-[#0F172A] truncate">{att.fileName}</span>
                            <span className="text-xs text-[#64748B]">
                              ({Math.max(1, Math.round((att.sizeBytes || 0) / 1024))} KB)
                            </span>
                          </div>
                          <div className="flex items-center gap-2">
                            <button
                              type="button"
                              disabled={downloadingId === att.id}
                              onClick={() => handleOpenAttachment(att, true)}
                              className="inline-flex items-center gap-1 px-2.5 py-1 rounded border border-[#CBD5E1] text-xs font-medium text-[#334155] hover:bg-[#F8FAFC] disabled:opacity-50"
                            >
                              <ExternalLink size={13} />
                              Xem
                            </button>
                            <button
                              type="button"
                              disabled={downloadingId === att.id}
                              onClick={() => handleOpenAttachment(att, false)}
                              className="inline-flex items-center gap-1 px-2.5 py-1 rounded border border-[#CBD5E1] text-xs font-medium text-[#334155] hover:bg-[#F8FAFC] disabled:opacity-50"
                            >
                              <Download size={13} />
                              Tải về
                            </button>
                          </div>
                        </li>
                      ))}
                    </ul>
                  )}
                </Card>

                {!detail.isAddendum && (
                  <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
                    <Card title="Phụ lục gắn với hợp đồng" subtitle={`${detail.addenda?.length ?? 0} phụ lục`}>
                      {!detail.addenda?.length ? (
                        <p className="text-sm text-[#64748B]">Hợp đồng này chưa có phụ lục nào.</p>
                      ) : (
                        <ul className="divide-y divide-[#E2E8F0]">
                          {detail.addenda.map((add) => (
                            <li key={add.id} className="py-2.5 flex items-center justify-between gap-2 text-sm">
                              <div className="min-w-0">
                                <Link
                                  to={`/cong-khach-hang/hop-dong/${add.id}`}
                                  className="font-semibold text-[#0F766E] hover:underline block truncate"
                                >
                                  {add.code} — {add.name}
                                </Link>
                                <p className="text-xs text-[#64748B]">
                                  Hiệu lực: {formatDate(add.effectiveDate)} → {formatDate(add.expiryDate)}
                                </p>
                              </div>
                              <StatusBadge status={add.status} />
                            </li>
                          ))}
                        </ul>
                      )}
                    </Card>

                    <Card
                      title="Đề nghị thay đổi đã gửi"
                      subtitle={`${detail.changeRequests?.length ?? 0} yêu cầu`}
                    >
                      {!detail.changeRequests?.length ? (
                        <p className="text-sm text-[#64748B]">Chưa có đề nghị thay đổi nào cho hợp đồng này.</p>
                      ) : (
                        <ul className="divide-y divide-[#E2E8F0]">
                          {detail.changeRequests.map((req) => (
                            <li key={req.id} className="py-2.5 space-y-1 text-sm">
                              <div className="flex items-center justify-between gap-2">
                                <span className="font-semibold text-[#0F172A]">{req.requestCode}</span>
                                <span className="px-2 py-0.5 rounded bg-[#F0FDFA] text-[#0F766E] text-xs font-medium">
                                  {REQUEST_STATUS_LABELS[req.status] ?? req.status}
                                </span>
                              </div>
                              <p className="text-[#334155] text-xs">{req.content}</p>
                              <p className="text-[#64748B] text-xs">
                                Lý do: {req.reason} · {formatDate(req.createdAt)}
                              </p>
                            </li>
                          ))}
                        </ul>
                      )}
                    </Card>
                  </div>
                )}
              </>
            )
          )}
        </div>
      ) : (
        <div className="space-y-4">
          <Card>
            <form onSubmit={handleSearchSubmit} className="flex flex-wrap items-center gap-3">
              <div className="relative flex-1 min-w-[220px]">
                <Search size={15} className="absolute left-3 top-1/2 -translate-y-1/2 text-[#64748B]" />
                <input
                  type="text"
                  value={searchInput}
                  onChange={(e) => setSearchInput(e.target.value)}
                  placeholder="Tìm theo mã hợp đồng, mã phụ lục hoặc tên..."
                  className="w-full rounded border border-[#CBD5E1] pl-9 pr-3 py-2 text-sm text-[#0F172A] focus:outline-none focus:border-[#0F766E]"
                />
              </div>
              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="rounded border border-[#CBD5E1] px-3 py-2 text-sm text-[#0F172A] focus:outline-none focus:border-[#0F766E]"
              >
                <option value="">Tất cả trạng thái</option>
                <option value="Active">Hiệu lực</option>
                <option value="Approved">Đã duyệt</option>
                <option value="Expired">Hết hạn</option>
              </select>
              <button
                type="submit"
                className="px-4 py-2 rounded bg-[#0F766E] text-white text-sm font-semibold hover:bg-[#115E59] transition-colors"
              >
                Tìm kiếm
              </button>
            </form>
          </Card>

          {listLoading ? (
            <Card>
              <p className="text-sm text-[#475569]">Đang tải danh sách hợp đồng...</p>
            </Card>
          ) : contracts.length === 0 ? (
            <Card>
              <p className="text-sm text-[#64748B]">
                {appliedSearch || statusFilter
                  ? 'Không tìm thấy hợp đồng hoặc phụ lục phù hợp với bộ lọc.'
                  : 'Quý khách chưa có hợp đồng hoặc phụ lục nào.'}
              </p>
            </Card>
          ) : (
            <div className="space-y-3">
              {contracts.map((contract) => (
                <Card key={contract.id}>
                  <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="space-y-1 min-w-0">
                      <div className="flex items-center gap-2 flex-wrap">
                        <Link
                          to={`/cong-khach-hang/hop-dong/${contract.id}`}
                          className="text-base font-semibold text-[#0F766E] hover:underline"
                        >
                          {contract.code} — {contract.name}
                        </Link>
                        <StatusBadge status={contract.status} />
                      </div>
                      <p className="text-xs text-[#64748B]">
                        Hiệu lực: {formatDate(contract.effectiveDate)} → {formatDate(contract.expiryDate)} · Giá trị:{' '}
                        <span className="font-medium text-[#0F172A]">
                          {formatMoney(contract.contractValue, contract.currency)}
                        </span>
                      </p>
                    </div>
                    <Link
                      to={`/cong-khach-hang/hop-dong/${contract.id}`}
                      className="inline-flex items-center gap-1 px-3 py-1.5 rounded border border-[#CBD5E1] text-xs font-semibold text-[#334155] hover:bg-[#F8FAFC]"
                    >
                      Xem chi tiết
                    </Link>
                  </div>

                  {contract.addenda?.length > 0 && (
                    <div className="mt-3 pt-3 border-t border-[#E2E8F0] space-y-2">
                      <p className="text-xs font-semibold text-[#475569] flex items-center gap-1.5">
                        <GitBranch size={13} className="text-[#0F766E]" />
                        Phụ lục gắn theo ({contract.addenda.length})
                      </p>
                      <div className="space-y-1.5 pl-4 border-l-2 border-[#CCFBF1]">
                        {contract.addenda.map((addendum) => (
                          <div
                            key={addendum.id}
                            className="flex flex-wrap items-center justify-between gap-2 text-xs py-1"
                          >
                            <div className="min-w-0">
                              <Link
                                to={`/cong-khach-hang/hop-dong/${addendum.id}`}
                                className="font-semibold text-[#0F766E] hover:underline"
                              >
                                {addendum.code} — {addendum.name}
                              </Link>
                              <span className="text-[#64748B] ml-2">
                                ({formatDate(addendum.effectiveDate)} → {formatDate(addendum.expiryDate)})
                              </span>
                            </div>
                            <StatusBadge status={addendum.status} />
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </Card>
              ))}
            </div>
          )}
        </div>
      )}
    </CustomerPortalLayout>
  );
}
