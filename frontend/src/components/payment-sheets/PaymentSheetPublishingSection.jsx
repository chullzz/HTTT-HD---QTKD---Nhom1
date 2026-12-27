import React, { useState } from 'react';
import { Download } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Badge from '../ui/Badge';
import Button from '../ui/Button';
import { isoToDmy } from '../ui/DateField';
import {
  ESIGN_SESSION_STATUS_BADGES,
  ESIGN_SESSION_STATUS_LABELS,
  SIGN_ROUND_STATUS_BADGES,
  SIGN_ROUND_STATUS_LABELS,
  SIGNING_PARTY_LABELS,
} from '../../data/signingStatus';
import { downloadSignedPaymentSheetPdf } from '../../services/paymentSheetApi';
import { RECEIVABLE_STATUS_BADGES, RECEIVABLE_STATUS_LABELS } from '../../services/receivables';

const formatSignedAt = (value) =>
  new Date(value).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short', timeStyle: 'short' });

function Figure({ label, children }) {
  return (
    <div>
      <dt className="text-xs font-medium text-slate-600">{label}</dt>
      <dd className="mt-1 text-sm font-semibold text-slate-900">{children}</dd>
    </div>
  );
}

/** Kết quả ký (UC-42 bước 2) và khoản Công nợ sau khi phát hành. */
export default function PaymentSheetPublishingSection({ sheet, formatCurrency }) {
  const [downloading, setDownloading] = useState(false);
  const [downloadError, setDownloadError] = useState('');
  const { signing, receivable } = sheet;

  async function handleDownload() {
    setDownloading(true);
    setDownloadError('');
    try {
      await downloadSignedPaymentSheetPdf(sheet);
    } catch (err) {
      setDownloadError(err.message || 'Không tải được bản PDF đã ký.');
    } finally {
      setDownloading(false);
    }
  }

  return (
    <>
      {receivable && (
        <section id="cong-no" aria-labelledby="cong-no-title" className="scroll-mt-20 rounded-lg border border-slate-200 bg-white p-6">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex flex-wrap items-center gap-2.5">
              <h2 id="cong-no-title" className="text-lg font-semibold text-slate-900">Công nợ</h2>
              <Badge
                variant={RECEIVABLE_STATUS_BADGES[receivable.status] ?? 'draft'}
                text={RECEIVABLE_STATUS_LABELS[receivable.status] ?? receivable.status}
              />
            </div>
            {sheet.status === 'Published' && (
              <Button variant="secondary" icon={Download} disabled={downloading} onClick={handleDownload}>
                {downloading ? 'Đang tải…' : 'Tải bản PDF đã ký'}
              </Button>
            )}
          </div>
          {downloadError && (
            <div role="alert" className="mt-3">
              <AlertBanner type="error" title="Không tải được bản PDF đã ký" message={downloadError} />
            </div>
          )}
          <dl className="mt-4 grid grid-cols-2 gap-4 md:grid-cols-4">
            <Figure label="Số phải thu"><span className="font-mono">{formatCurrency(receivable.totalAmount)}</span></Figure>
            <Figure label="Đã thu"><span className="font-mono">{formatCurrency(receivable.paidAmount)}</span></Figure>
            <Figure label="Còn nợ"><span className="font-mono">{formatCurrency(receivable.remainingAmount)}</span></Figure>
            <Figure label="Hạn thanh toán">{isoToDmy(receivable.dueDate)}</Figure>
          </dl>
        </section>
      )}

      {signing && (
        <section aria-labelledby="ket-qua-ky-title" className="rounded-lg border border-slate-200 bg-white p-6">
          <div className="flex flex-wrap items-center gap-2.5">
            <h2 id="ket-qua-ky-title" className="text-lg font-semibold text-slate-900">Kết quả ký điện tử</h2>
            <Badge
              variant={ESIGN_SESSION_STATUS_BADGES[signing.status] ?? 'draft'}
              text={ESIGN_SESSION_STATUS_LABELS[signing.status] ?? signing.status}
            />
          </div>
          <ul className="mt-3 divide-y divide-slate-100 text-sm">
            {signing.rounds.map((round) => (
              <li key={round.order} className="flex flex-wrap items-center gap-x-3 gap-y-1 py-3">
                <span className="font-medium text-slate-900">
                  Lượt {round.order}: {SIGNING_PARTY_LABELS[round.party] ?? round.party}
                </span>
                <span className="text-slate-700">{round.signerName}</span>
                <Badge
                  variant={SIGN_ROUND_STATUS_BADGES[round.status] ?? 'draft'}
                  text={SIGN_ROUND_STATUS_LABELS[round.status] ?? round.status}
                />
                {round.signedAt && <span className="text-xs text-slate-600">Ký lúc {formatSignedAt(round.signedAt)}</span>}
              </li>
            ))}
          </ul>
        </section>
      )}
    </>
  );
}
