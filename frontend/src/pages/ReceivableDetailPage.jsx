import React, { useEffect, useState } from 'react';
import { Link, useLocation, useParams } from 'react-router';
import { ArrowLeft, ArrowRight, Banknote, Download } from 'lucide-react';
import { ReceivableMetricStrip, ReceivableStatusBadge } from '../components/payment-sheets/ReceivableFigures';
import RecordReceivablePaymentModal from '../components/payment-sheets/RecordReceivablePaymentModal';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import { isoToDmy } from '../components/ui/DateField';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import useAuthUser from '../hooks/useAuthUser';
import { formatCurrencyAmount } from '../services/customerPortalBilling';
import { showToast } from '../services/feedback';
import { PERMISSIONS } from '../services/permissions';
import { getReceivable } from '../services/receivableApi';
import { downloadReceivablePaymentAttachment } from '../services/receivablePaymentApi';
import { PAYMENT_METHOD_LABELS } from '../services/receivables';

const formatRecordedAt = (value) =>
  new Date(value).toLocaleString('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh', hour: '2-digit', minute: '2-digit', day: '2-digit', month: '2-digit', year: 'numeric',
  });

function Info({ label, children }) {
  return (
    <div>
      <dt className="text-xs font-medium text-[#475569]">{label}</dt>
      <dd className="mt-1 text-sm font-semibold text-[#0F172A]">{children}</dd>
    </div>
  );
}

function PaymentRow({ payment, onDownload }) {
  return (
    <tr className="align-top hover:bg-[#F8FAFC]">
      <td className="whitespace-nowrap px-4 py-3 tabular-nums">{isoToDmy(payment.paidOn)}</td>
      <td className="whitespace-nowrap px-4 py-3 text-right font-semibold tabular-nums">{formatCurrencyAmount(payment.amount)}</td>
      <td className="whitespace-nowrap px-4 py-3">{payment.method ? PAYMENT_METHOD_LABELS[payment.method] ?? 'Khác' : '—'}</td>
      <td className="min-w-44 px-4 py-3">
        {payment.documentNumber || (payment.attachments.length === 0 && '—')}
        {payment.attachments.map((file) => (
          <button
            key={file.id}
            type="button"
            aria-label={`Tải tệp ${file.fileName}`}
            className="mt-1 flex items-start gap-1 break-all text-left text-xs font-semibold text-[#0F766E] hover:underline"
            onClick={() => onDownload(file)}
          >
            <Download size={13} className="mt-0.5 shrink-0" />
            {file.fileName}
          </button>
        ))}
      </td>
      <td className="min-w-48 whitespace-pre-wrap break-words px-4 py-3">{payment.note || '—'}</td>
      <td className="px-4 py-3">
        {payment.recordedByName || '—'}
        {payment.recordedAt && <p className="text-xs text-[#475569]">{formatRecordedAt(payment.recordedAt)}</p>}
      </td>
    </tr>
  );
}

/** Chi tiết một khoản Công nợ, lịch sử thanh toán (UC-44 bước 6) và ghi nhận thanh toán (UC-45). */
export default function ReceivableDetailPage() {
  const { receivableId } = useParams();
  const { search } = useLocation();
  const [receivable, setReceivable] = useState(null);
  const [failure, setFailure] = useState(null); // null | 'missing' | 'load' (thử lại được)
  const [attempt, setAttempt] = useState(0);
  const [recording, setRecording] = useState(false);
  const canRecord = useAuthUser().can(PERMISSIONS.SettlementCreate);

  useEffect(() => {
    let cancelled = false;
    setReceivable(null);
    setFailure(null);
    getReceivable(receivableId)
      .then((response) => {
        if (!cancelled) setReceivable(response);
      })
      .catch((err) => {
        if (!cancelled) setFailure(err.status === 404 ? 'missing' : 'load');
      });
    return () => {
      cancelled = true;
    };
  }, [receivableId, attempt]);

  // Tải lại ngầm: giữ số liệu đang hiện để hộp thoại không bị gỡ và mất khóa chống gửi trùng.
  const refresh = () => getReceivable(receivableId)
    .then((response) => setReceivable((current) => (current?.id === response.id ? response : current)))
    .catch(() => showToast({ type: 'warning', title: 'Chưa tải lại được số liệu', message: 'Vui lòng tải lại trang để xem số còn nợ mới nhất.' }));

  const handleRecorded = ({ payment, receivable: figures }) => {
    setRecording(false);
    setReceivable((current) => ({ ...current, ...figures }));
    showToast({
      title: `Đã ghi nhận ${formatCurrencyAmount(payment.amount)} VND.`,
      message: figures.remainingAmount > 0 ? `Còn nợ ${formatCurrencyAmount(figures.remainingAmount)} VND.` : 'Khoản Công nợ đã thanh toán đủ.',
    });
    refresh();
  };

  const handleDownload = (file) => downloadReceivablePaymentAttachment(receivableId, file)
    .catch((err) => showToast({ type: 'error', title: 'Không tải được tệp chứng từ', message: err.message }));

  return (
    <div className="space-y-6">
      <Link to={`/cong-no${search}`} className="inline-flex items-center gap-1.5 text-sm font-semibold text-[#0F766E] hover:underline">
        <ArrowLeft size={15} />
        Quay lại danh sách công nợ
      </Link>

      {failure && (
        <Card>
          <ErrorState
            title={failure === 'missing' ? 'Không tìm thấy khoản Công nợ' : 'Không tải được khoản Công nợ'}
            onRetry={failure === 'load' ? () => setAttempt((n) => n + 1) : undefined}
          />
        </Card>
      )}
      {!failure && !receivable && <Card><LoadingState message="Đang tải khoản Công nợ…" /></Card>}

      {receivable && (
        <>
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div>
              <div className="flex flex-wrap items-center gap-2.5">
                <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Công nợ {receivable.paymentSheetCode}</h1>
                <ReceivableStatusBadge status={receivable.status} />
              </div>
              <p className="mt-1 text-sm text-[#475569]">{receivable.customerCode} · {receivable.customerName}</p>
            </div>
            {canRecord && receivable.remainingAmount > 0 && (
              <Button icon={Banknote} onClick={() => setRecording(true)}>Ghi nhận thanh toán</Button>
            )}
          </div>

          <ReceivableMetricStrip
            label="Số tiền của khoản Công nợ"
            figures={[
              { label: 'Số phải thu', amount: receivable.totalAmount },
              { label: 'Đã thu', amount: receivable.paidAmount },
              { label: 'Còn nợ', amount: receivable.remainingAmount, danger: receivable.status === 'Overdue' },
            ]}
          />

          <Card
            title="Thông tin khoản Công nợ"
            headerClassName="p-4"
            bodyClassName="p-4"
            headerAction={(
              <Link to={`/bang-thanh-toan/${receivable.paymentSheetId}`} className="inline-flex items-center gap-1 text-sm font-semibold text-[#0F766E] hover:underline">
                Mở Bảng thanh toán {receivable.paymentSheetCode}
                <ArrowRight size={14} />
              </Link>
            )}
          >
            <dl className="grid grid-cols-1 gap-4 sm:grid-cols-3">
              <Info label="Hạn thanh toán"><span className="tabular-nums">{isoToDmy(receivable.dueDate)}</span></Info>
              <Info label="Kỳ sản lượng">{receivable.periodName}</Info>
              <Info label="Hợp đồng">{receivable.contractCode} · {receivable.contractName}</Info>
            </dl>
          </Card>

          <Card title="Lịch sử thanh toán" subtitle="Lần thanh toán mới nhất ở trên cùng. Số tiền tính bằng VND." headerClassName="p-4" bodyClassName="overflow-x-auto">
            {receivable.payments.length === 0 ? (
              <EmptyState title="Chưa có lần thanh toán nào" />
            ) : (
              <table aria-label="Lịch sử thanh toán" className="w-full text-sm text-[#0F172A]">
                <thead className="whitespace-nowrap border-b border-[#CBD5E1] bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569]">
                  <tr>
                    <th className="px-4 py-3">Ngày thanh toán</th>
                    <th className="px-4 py-3 text-right">Số tiền</th>
                    <th className="px-4 py-3">Phương thức</th>
                    <th className="px-4 py-3">Chứng từ</th>
                    <th className="px-4 py-3">Ghi chú</th>
                    <th className="px-4 py-3">Người ghi nhận</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#F1F5F9]">
                  {receivable.payments.map((payment, index) => <PaymentRow key={index} payment={payment} onDownload={handleDownload} />)}
                </tbody>
              </table>
            )}
          </Card>

          {canRecord && (
            <RecordReceivablePaymentModal
              key={receivable.id}
              receivable={receivable}
              isOpen={recording}
              onClose={() => setRecording(false)}
              onRecorded={handleRecorded}
              onFailed={refresh}
            />
          )}
        </>
      )}
    </div>
  );
}
