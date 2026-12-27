import React, { useCallback, useEffect, useState } from 'react';
import { useSearchParams } from 'react-router';
import { CheckCircle2, Download, Paperclip, RefreshCw, Search, Send } from 'lucide-react';
import AlertBanner from '../components/ui/AlertBanner';
import Badge from '../components/ui/Badge';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import TextareaField from '../components/ui/TextareaField';
import useAuthUser from '../hooks/useAuthUser';
import { takePickedFiles } from '../services/attachmentPicker';
import { formatCurrencyAmount, formatUtcDate } from '../services/customerPortalBilling';
import {
  ALLOWED_PROOF_EXTENSIONS,
  formatDateTimeVn,
  formatFileSize,
  getReceivableStatusMeta,
  getReconciliationStatusMeta,
  validateProofFiles,
} from '../services/customerPortalReceivables';
import { showToast } from '../services/feedback';
import { hasPermission, PERMISSIONS } from '../services/permissions';
import {
  downloadReceivableReconciliationAttachment,
  getReceivableReconciliationDetail,
  listReceivableReconciliations,
  respondReceivableReconciliation,
} from '../services/receivableReconciliationApi';

const STATUS_FILTER_OPTIONS = [
  { value: '', label: 'Tất cả trạng thái' },
  { value: 'Submitted', label: 'Chờ tiếp nhận' },
  { value: 'InProgress', label: 'Đang xử lý' },
  { value: 'Resolved', label: 'Đã xử lý' },
  { value: 'Closed', label: 'Đã đóng' },
];

const NEXT_STATUS_OPTIONS = [
  { value: 'InProgress', label: 'Đang xử lý' },
  { value: 'Resolved', label: 'Đã xử lý' },
  { value: 'Closed', label: 'Đã đóng' },
];

function triggerBlobDownload(blob, fileName) {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = fileName;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/**
 * Màn hình nội bộ Kế toán tiếp nhận và xử lý Đề nghị đối chiếu công nợ / bổ sung chứng từ
 * do Khách hàng gửi từ Cổng khách hàng (PB-64, UC-63, TASK-97).
 */
export default function ReceivableReconciliationRequestsPage() {
  const { user } = useAuthUser();
  const canRespond = hasPermission(user, PERMISSIONS.SettlementCreate);
  const [searchParams, setSearchParams] = useSearchParams();

  const statusFilter = searchParams.get('status') ?? '';
  const codeFilter = searchParams.get('requestCode') ?? '';
  const selectedId = searchParams.get('id') ?? '';

  const [codeInput, setCodeInput] = useState(codeFilter);
  const [listData, setListData] = useState({ items: [], totalCount: 0 });
  const [detail, setDetail] = useState(null);
  const [loading, setLoading] = useState(true);
  const [loadingDetail, setLoadingDetail] = useState(false);
  const [error, setError] = useState('');
  const [detailError, setDetailError] = useState('');
  const [downloadingId, setDownloadingId] = useState('');

  const [nextStatus, setNextStatus] = useState('InProgress');
  const [message, setMessage] = useState('');
  const [resolutionResult, setResolutionResult] = useState('');
  const [files, setFiles] = useState([]);
  const [formError, setFormError] = useState('');
  const [saving, setSaving] = useState(false);

  const updateParams = (updates) => {
    const next = new URLSearchParams(searchParams);
    for (const [k, v] of Object.entries(updates)) {
      if (v) next.set(k, v);
      else next.delete(k);
    }
    setSearchParams(next);
  };

  const loadList = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const response = await listReceivableReconciliations({
        status: statusFilter,
        requestCode: codeFilter,
      });
      if (response) setListData(response);
    } catch (err) {
      setError(err?.message ?? 'Không tải được danh sách đề nghị đối chiếu công nợ.');
    } finally {
      setLoading(false);
    }
  }, [statusFilter, codeFilter]);

  const loadDetail = useCallback(async (id) => {
    if (!id) {
      setDetail(null);
      setDetailError('');
      return;
    }
    setLoadingDetail(true);
    setDetailError('');
    setFormError('');
    try {
      const response = await getReceivableReconciliationDetail(id);
      if (response) {
        setDetail(response);
        setNextStatus(response.status === 'Submitted' ? 'InProgress' : response.status);
        setResolutionResult(response.resolutionResult ?? '');
      }
    } catch (err) {
      setDetail(null);
      setDetailError(err?.message ?? 'Không tải được chi tiết đề nghị đối chiếu.');
    } finally {
      setLoadingDetail(false);
    }
  }, []);

  useEffect(() => {
    loadList();
  }, [loadList]);

  useEffect(() => {
    loadDetail(selectedId);
  }, [selectedId, loadDetail]);

  const handleDownload = async (attachment) => {
    if (!detail) return;
    setDownloadingId(attachment.id);
    try {
      const res = await downloadReceivableReconciliationAttachment(detail.id, attachment.id);
      if (res?.blob) triggerBlobDownload(res.blob, attachment.fileName);
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể tải tệp chứng từ', message: err?.message });
    } finally {
      setDownloadingId('');
    }
  };

  const handleRespond = async (event) => {
    event.preventDefault();
    if (!detail || saving || !canRespond) return;

    const fileErrors = validateProofFiles(files);
    if (fileErrors.length > 0) {
      setFormError(fileErrors[0]);
      return;
    }

    if ((nextStatus === 'Resolved' || nextStatus === 'Closed') && !resolutionResult.trim()) {
      setFormError('Vui lòng ghi kết quả xử lý trước khi chuyển trạng thái sang Đã xử lý hoặc Đã đóng.');
      return;
    }

    setSaving(true);
    setFormError('');
    try {
      const formData = new FormData();
      if (nextStatus) formData.append('Status', nextStatus);
      if (message.trim()) formData.append('Message', message.trim());
      if (resolutionResult.trim()) formData.append('ResolutionResult', resolutionResult.trim());
      for (const file of files) {
        formData.append('Files', file);
      }

      const updated = await respondReceivableReconciliation(detail.id, formData);
      if (!updated) return;

      setDetail(updated);
      setMessage('');
      setFiles([]);
      showToast({ title: `Đã cập nhật xử lý cho đề nghị đối chiếu ${updated.requestCode}.` });
      await loadList();
    } catch (err) {
      showToast({ type: 'error', title: 'Không thể lưu phản hồi xử lý', message: err?.message });
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="space-y-4">
      <Card>
        <div className="flex flex-wrap items-end gap-3">
          <div className="w-64">
            <InputField
              label="Mã yêu cầu"
              placeholder="YC-2026-0001"
              value={codeInput}
              onChange={(e) => setCodeInput(e.target.value)}
              icon={Search}
            />
          </div>
          <div className="w-48">
            <label htmlFor="acc-recon-status-filter" className="block text-sm font-medium text-[#475569] mb-1.5">
              Trạng thái
            </label>
            <select
              id="acc-recon-status-filter"
              value={statusFilter}
              onChange={(e) => updateParams({ status: e.target.value })}
              className="w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] focus:border-[#0284C7] outline-none"
            >
              {STATUS_FILTER_OPTIONS.map((opt) => (
                <option key={opt.value} value={opt.value}>{opt.label}</option>
              ))}
            </select>
          </div>
          <Button variant="secondary" onClick={() => updateParams({ requestCode: codeInput.trim() })}>
            Lọc
          </Button>
          <Button variant="secondary" icon={RefreshCw} onClick={loadList}>
            Làm mới
          </Button>
        </div>
      </Card>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <div className="lg:col-span-5">
          <Card title="Đề nghị đối chiếu công nợ từ Khách hàng" subtitle={`${listData.totalCount} yêu cầu`} bodyClassName="p-0">
            {loading ? (
              <LoadingState />
            ) : error ? (
              <ErrorState title="Không tải được danh sách đề nghị" message={error} onRetry={loadList} />
            ) : listData.items.length === 0 ? (
              <EmptyState title="Chưa có đề nghị đối chiếu công nợ nào." />
            ) : (
              <div className="divide-y divide-[#E2E8F0]">
                {listData.items.map((item) => {
                  const meta = getReconciliationStatusMeta(item.status);
                  const active = item.id === selectedId;
                  return (
                    <button
                      key={item.id}
                      type="button"
                      onClick={() => updateParams({ id: item.id })}
                      className={`w-full text-left px-4 py-3.5 transition-colors ${
                        active ? 'bg-[#F0FDFA] border-l-2 border-[#0F766E]' : 'hover:bg-[#F8FAFC]'
                      }`}
                    >
                      <div className="flex items-center justify-between gap-2">
                        <span className="font-semibold text-sm text-[#0F172A] tabular-nums">{item.requestCode}</span>
                        <Badge status={meta.badge} text={meta.label} />
                      </div>
                      <p className="text-xs font-semibold text-[#334155] mt-1">
                        {item.customerName} ({item.customerCode})
                      </p>
                      <p className="text-xs text-[#0284C7] tabular-nums">
                        {item.paymentSheetCode}
                        {item.paymentRecordReference ? ` · GD: ${item.paymentRecordReference}` : ''}
                      </p>
                      <p className="text-xs text-[#475569] mt-1 line-clamp-2">{item.content}</p>
                      <p className="text-xs text-[#64748B] mt-1.5">
                        {formatDateTimeVn(item.createdAt)} · {item.attachmentCount} tệp · {item.exchangeCount} trao đổi
                      </p>
                    </button>
                  );
                })}
              </div>
            )}
          </Card>
        </div>

        <div className="lg:col-span-7">
          {loadingDetail ? (
            <Card>
              <LoadingState message="Đang tải chi tiết…" />
            </Card>
          ) : detailError ? (
            <Card>
              <ErrorState title="Không tải được chi tiết đề nghị" message={detailError} onRetry={() => loadDetail(selectedId)} />
            </Card>
          ) : !detail ? (
            <Card>
              <p className="text-sm text-[#475569]">Chọn một đề nghị bên trái để xem chi tiết, trao đổi và ghi kết quả xử lý.</p>
            </Card>
          ) : (
            <Card
              title={`${detail.requestCode} — ${detail.customerName}`}
              subtitle={`Bảng thanh toán ${detail.paymentSheetCode} · Hợp đồng ${detail.contractCode} · ${detail.periodName}`}
              headerAction={
                <Badge
                  status={getReconciliationStatusMeta(detail.status).badge}
                  text={getReconciliationStatusMeta(detail.status).label}
                />
              }
            >
              <div className="space-y-4">
                <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 p-3 rounded bg-[#F8FAFC] border border-[#E2E8F0] text-xs">
                  <div>
                    <span className="text-[#64748B] block">Phải thu</span>
                    <span className="font-semibold text-[#0F172A] tabular-nums">
                      {formatCurrencyAmount(detail.totalAmount)} VND
                    </span>
                  </div>
                  <div>
                    <span className="text-[#64748B] block">Đã thu</span>
                    <span className="font-semibold text-[#15803D] tabular-nums">
                      {formatCurrencyAmount(detail.paidAmount)} VND
                    </span>
                  </div>
                  <div>
                    <span className="text-[#64748B] block">Còn nợ</span>
                    <span className="font-semibold text-[#BE123C] tabular-nums">
                      {formatCurrencyAmount(detail.remainingAmount)} VND
                    </span>
                  </div>
                  <div>
                    <span className="text-[#64748B] block">Hạn thanh toán</span>
                    <span className="font-semibold text-[#0F172A] tabular-nums">
                      {formatUtcDate(detail.dueDate)} ({getReceivableStatusMeta(detail.receivableStatus).label})
                    </span>
                  </div>
                </div>

                <div>
                  <h3 className="text-xs font-semibold text-[#475569] mb-1">Nội dung Khách hàng gửi</h3>
                  <p className="text-sm text-[#1E293B] bg-[#F8FAFC] p-3 rounded border border-[#E2E8F0] whitespace-pre-wrap">
                    {detail.content}
                  </p>
                </div>

                {detail.attachments.length > 0 && (
                  <div>
                    <h3 className="text-xs font-semibold text-[#475569] mb-1.5">Chứng từ Khách hàng đính kèm</h3>
                    <div className="flex flex-wrap gap-2">
                      {detail.attachments.map((att) => (
                        <button
                          key={att.id}
                          type="button"
                          disabled={downloadingId === att.id}
                          onClick={() => handleDownload(att)}
                          className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#0284C7] hover:bg-[#F8FAFC]"
                        >
                          <Download size={13} />
                          {att.fileName} ({formatFileSize(att.sizeBytes)})
                        </button>
                      ))}
                    </div>
                  </div>
                )}

                {detail.resolutionResult && (
                  <div className="p-3 rounded border border-[#BBF7D0] bg-[#F0FDF4]">
                    <p className="text-xs font-semibold text-[#15803D] flex items-center gap-1.5">
                      <CheckCircle2 size={14} />
                      Kết quả xử lý đã ghi nhận
                    </p>
                    <p className="text-sm text-[#0F172A] mt-1 whitespace-pre-wrap">{detail.resolutionResult}</p>
                  </div>
                )}

                <div>
                  <h3 className="text-xs font-semibold text-[#475569] mb-2">
                    Lịch sử trao đổi ({detail.exchanges.length})
                  </h3>
                  {detail.exchanges.length === 0 ? (
                    <p className="text-xs text-[#64748B]">Chưa có phản hồi trao đổi nào.</p>
                  ) : (
                    <div className="space-y-2">
                      {detail.exchanges.map((ex) => (
                        <div
                          key={ex.id}
                          className={`p-3 rounded border text-sm ${
                            ex.authorType === 'Accountant'
                              ? 'bg-[#F0FDFA] border-[#99F6E4]'
                              : 'bg-white border-[#E2E8F0]'
                          }`}
                        >
                          <div className="flex items-center justify-between text-xs">
                            <span className="font-semibold text-[#0F172A]">
                              {ex.authorName} ({ex.authorType === 'Accountant' ? 'Kế toán' : 'Khách hàng'})
                            </span>
                            <span className="text-[#64748B]">{formatDateTimeVn(ex.createdAt)}</span>
                          </div>
                          <p className="mt-1 text-[#1E293B] whitespace-pre-wrap">{ex.message}</p>
                          {ex.attachments.length > 0 && (
                            <div className="mt-2 flex flex-wrap gap-1.5">
                              {ex.attachments.map((att) => (
                                <button
                                  key={att.id}
                                  type="button"
                                  onClick={() => handleDownload(att)}
                                  className="inline-flex items-center gap-1 px-2 py-1 rounded border border-[#CBD5E1] bg-white text-xs text-[#0284C7]"
                                >
                                  <Download size={12} />
                                  {att.fileName}
                                </button>
                              ))}
                            </div>
                          )}
                        </div>
                      ))}
                    </div>
                  )}
                </div>

                {canRespond && detail.status !== 'Closed' && (
                  <form onSubmit={handleRespond} className="pt-4 border-t border-[#E2E8F0] space-y-3">
                    <h3 className="text-sm font-semibold text-[#0F172A]">Xử lý &amp; phản hồi Khách hàng</h3>
                    <p className="text-xs text-[#64748B]">
                      Cập nhật trao đổi và kết quả đối chiếu tại đây không tự thay đổi số đã thu của Công nợ; nếu cần hạch toán giảm trừ nợ, thực hiện riêng tại chức năng Ghi nhận thanh toán.
                    </p>

                    <div className="w-56">
                      <label htmlFor="acc-next-status" className="block text-sm font-medium text-[#475569] mb-1.5">
                        Trạng thái xử lý
                      </label>
                      <select
                        id="acc-next-status"
                        value={nextStatus}
                        onChange={(e) => setNextStatus(e.target.value)}
                        className="w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] focus:border-[#0284C7] outline-none"
                      >
                        {NEXT_STATUS_OPTIONS.map((opt) => (
                          <option key={opt.value} value={opt.value}>{opt.label}</option>
                        ))}
                      </select>
                    </div>

                    <TextareaField
                      label="Nội dung trao đổi gửi Khách hàng"
                      rows={3}
                      maxLength={2000}
                      placeholder="Nhập thông tin đối chiếu hoặc yêu cầu bổ sung chứng từ gửi tới Khách hàng..."
                      value={message}
                      onChange={(e) => setMessage(e.target.value)}
                    />

                    <TextareaField
                      label="Kết quả xử lý đối chiếu"
                      required={nextStatus === 'Resolved' || nextStatus === 'Closed'}
                      rows={3}
                      maxLength={2000}
                      placeholder="Ghi rõ kết quả đối chiếu công nợ (bắt buộc khi chuyển sang Đã xử lý hoặc Đã đóng)..."
                      value={resolutionResult}
                      onChange={(e) => setResolutionResult(e.target.value)}
                    />

                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <label className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#334155] hover:bg-[#F8FAFC] cursor-pointer">
                        <Paperclip size={14} />
                        Đính kèm biên bản / sao kê
                        <input
                          type="file"
                          multiple
                          accept={ALLOWED_PROOF_EXTENSIONS.join(',')}
                          className="hidden"
                          onChange={(e) => {
                            const picked = takePickedFiles(e.target);
                            if (picked.length > 0) setFiles((prev) => [...prev, ...picked]);
                          }}
                        />
                      </label>
                      <Button type="submit" variant="primary" icon={Send} disabled={saving}>
                        {saving ? 'Đang lưu...' : 'Lưu cập nhật xử lý'}
                      </Button>
                    </div>

                    {files.length > 0 && (
                      <ul className="space-y-1 text-xs text-[#334155]">
                        {files.map((file, idx) => (
                          <li key={`${file.name}-${idx}`} className="flex items-center justify-between bg-[#F8FAFC] px-2.5 py-1.5 rounded border border-[#E2E8F0]">
                            <span>{file.name} ({formatFileSize(file.size)})</span>
                            <button
                              type="button"
                              onClick={() => setFiles((prev) => prev.filter((_, i) => i !== idx))}
                              className="text-[#BE123C] hover:underline"
                            >
                              Gỡ
                            </button>
                          </li>
                        ))}
                      </ul>
                    )}

                    {formError && <AlertBanner type="error" title={formError} />}
                  </form>
                )}
              </div>
            </Card>
          )}
        </div>
      </div>
    </div>
  );
}
