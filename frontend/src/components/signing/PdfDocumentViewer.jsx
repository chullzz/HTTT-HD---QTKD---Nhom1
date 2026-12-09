import React, { useEffect, useRef, useState } from 'react';
import {
  Check,
  Copy,
  Download,
  ExternalLink,
  FileText,
  RefreshCw,
  ShieldCheck,
  ZoomIn,
  ZoomOut,
} from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import {
  ZOOM_LEVELS,
  buildPdfViewerSrc,
  clampZoomLevel,
  formatHashPreview,
  formatSigningDateTime,
} from '../../services/signingHelpers';

/**
 * Khung xem tài liệu PDF cố định của Phiên ký:
 * - Thanh công cụ: tên tệp, phiên bản, mã băm SHA-256 kèm sao chép, phóng to/thu nhỏ, mở tab mới, tải PDF.
 * - Khung hiển thị an toàn (chỉ cho phép blob:, http(s):, hoặc đường dẫn nội bộ /...).
 * - Dải xác thực các chữ ký điện tử đã ghi nhận trên tài liệu.
 */
export default function PdfDocumentViewer({
  pdfUrl = null,
  fileName = 'ho-so-ky-dien-tu.pdf',
  documentVersion = 1,
  pdfHash = '',
  signedRounds = [],
  loading = false,
  error = null,
  onRetryLoad = null,
  onDownload = null,
}) {
  const [zoom, setZoom] = useState(100);
  const [copiedHash, setCopiedHash] = useState(false);
  const copyTimerRef = useRef(null);

  useEffect(() => () => {
    if (copyTimerRef.current) clearTimeout(copyTimerRef.current);
  }, []);

  const safeViewerSrc = buildPdfViewerSrc(pdfUrl, zoom);
  const safeDirectUrl = safeViewerSrc ? safeViewerSrc.split('#')[0] : null;
  const hasUnsafeUrl = Boolean(pdfUrl && !safeViewerSrc);
  const viewerInteractive = Boolean(safeViewerSrc && !loading && !error);

  const handleStepZoom = (direction) => {
    const idx = ZOOM_LEVELS.indexOf(zoom);
    if (idx === -1) {
      setZoom(clampZoomLevel(zoom + direction * 25));
      return;
    }
    const nextIdx = Math.min(ZOOM_LEVELS.length - 1, Math.max(0, idx + direction));
    setZoom(ZOOM_LEVELS[nextIdx]);
  };

  const handleCopyHash = async () => {
    if (!pdfHash) return;
    try {
      await navigator.clipboard.writeText(pdfHash);
      setCopiedHash(true);
      if (copyTimerRef.current) clearTimeout(copyTimerRef.current);
      copyTimerRef.current = setTimeout(() => setCopiedHash(false), 2000);
    } catch {
      // Bỏ qua khi trình duyệt chặn clipboard trong ngữ cảnh không HTTPS
    }
  };

  const handleDownloadClick = () => {
    if (onDownload) {
      onDownload();
      return;
    }
    if (!safeDirectUrl) return;
    const anchor = document.createElement('a');
    anchor.href = safeDirectUrl;
    anchor.download = fileName || 'ho-so-ky-dien-tu.pdf';
    anchor.rel = 'noopener noreferrer';
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
  };

  return (
    <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-hidden flex flex-col">
      {/* Thanh công cụ PDF */}
      <div className="px-4 py-3 bg-[#F8FAFC] border-b border-[#E2E8F0] flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-2.5 min-w-0">
          <div className="w-8 h-8 rounded bg-[#F0FDFA] border border-[#CCFBF1] flex items-center justify-center text-[#0F766E] shrink-0">
            <FileText size={16} />
          </div>
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2">
              <p className="text-sm font-semibold text-[#0F172A] truncate max-w-[260px] sm:max-w-[360px]" title={fileName}>
                {fileName}
              </p>
              <span className="inline-flex items-center px-2 py-0.5 rounded border border-[#CBD5E1] bg-white text-xs font-medium text-[#475569] tabular-nums">
                Phiên bản v{documentVersion}
              </span>
            </div>
            <div className="flex items-center gap-1.5 mt-0.5 text-xs text-[#475569]">
              <span>Mã băm SHA-256:</span>
              <code className="font-mono text-xs text-[#0F172A] tabular-nums" title={pdfHash || undefined}>
                {formatHashPreview(pdfHash)}
              </code>
              {pdfHash && (
                <button
                  type="button"
                  onClick={handleCopyHash}
                  className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-xs text-[#0284C7] hover:bg-[#E0F2FE] transition-colors"
                  title="Sao chép toàn bộ mã băm SHA-256"
                >
                  {copiedHash ? <Check size={13} className="text-[#15803D]" /> : <Copy size={13} />}
                  <span>{copiedHash ? 'Đã chép' : 'Sao chép'}</span>
                </button>
              )}
            </div>
          </div>
        </div>

        {/* Bộ điều khiển Zoom / Mở tab mới / Tải về */}
        <div className="flex items-center gap-1.5 flex-wrap">
          <div className="inline-flex items-center border border-[#CBD5E1] rounded bg-white">
            <button
              type="button"
              onClick={() => handleStepZoom(-1)}
              disabled={zoom <= ZOOM_LEVELS[0] || !viewerInteractive}
              aria-label="Thu nhỏ PDF"
              className="h-8 w-8 flex items-center justify-center text-[#475569] hover:bg-[#F8FAFC] hover:text-[#0F172A] disabled:opacity-40 disabled:pointer-events-none rounded-l"
            >
              <ZoomOut size={15} />
            </button>
            <select
              aria-label="Tỷ lệ hiển thị PDF"
              value={zoom}
              onChange={(e) => setZoom(clampZoomLevel(e.target.value))}
              disabled={!viewerInteractive}
              className="h-8 px-2 text-xs font-medium text-[#0F172A] tabular-nums border-x border-[#E2E8F0] bg-white focus:outline-none disabled:opacity-50"
            >
              {ZOOM_LEVELS.map((level) => (
                <option key={level} value={level}>
                  {level}%
                </option>
              ))}
            </select>
            <button
              type="button"
              onClick={() => handleStepZoom(1)}
              disabled={zoom >= ZOOM_LEVELS[ZOOM_LEVELS.length - 1] || !viewerInteractive}
              aria-label="Phóng to PDF"
              className="h-8 w-8 flex items-center justify-center text-[#475569] hover:bg-[#F8FAFC] hover:text-[#0F172A] disabled:opacity-40 disabled:pointer-events-none rounded-r"
            >
              <ZoomIn size={15} />
            </button>
          </div>

          {viewerInteractive && safeDirectUrl && (
            <a
              href={safeDirectUrl}
              target="_blank"
              rel="noopener noreferrer"
              className="inline-flex items-center justify-center h-8 px-2.5 rounded border border-[#CBD5E1] bg-white text-xs font-semibold text-[#0F172A] hover:bg-[#F8FAFC] hover:border-[#94A3B8] transition-colors"
              title="Mở tài liệu PDF ở tab mới"
            >
              <ExternalLink size={14} className="mr-1.5" />
              Mở tab mới
            </a>
          )}

          <Button
            variant="secondary"
            size="sm"
            icon={Download}
            onClick={handleDownloadClick}
            disabled={!viewerInteractive && !(onDownload && !loading && !error)}
          >
            Tải PDF
          </Button>
        </div>
      </div>

      {/* Khung hiển thị nội dung PDF */}
      <div className="relative bg-[#F1F5F9] min-h-[600px] lg:h-[740px] flex items-center justify-center">
        {loading ? (
          <div className="text-center p-8 space-y-2">
            <div className="w-8 h-8 mx-auto rounded-full border-2 border-[#CBD5E1] border-t-[#0F766E] animate-spin" />
            <p className="text-sm font-medium text-[#0F172A]">Đang tải tệp PDF của Phiên ký…</p>
            <p className="text-xs text-[#475569]">Đang đối chiếu đúng phiên bản và mã băm tài liệu</p>
          </div>
        ) : error || hasUnsafeUrl ? (
          <div className="max-w-md w-full p-6">
            <AlertBanner
              type="error"
              title="Không thể hiển thị tài liệu PDF"
              message={
                hasUnsafeUrl
                  ? 'Đường dẫn tài liệu PDF không hợp lệ hoặc không an toàn.'
                  : (typeof error === 'string' ? error : error?.message || 'Tệp tài liệu tạm thời không truy cập được.')
              }
            >
              {onRetryLoad && (
                <div className="mt-3">
                  <Button variant="secondary" size="sm" icon={RefreshCw} onClick={onRetryLoad}>
                    Tải lại tài liệu
                  </Button>
                </div>
              )}
            </AlertBanner>
          </div>
        ) : !safeViewerSrc ? (
          <div className="text-center max-w-sm p-8 space-y-2">
            <FileText size={32} className="mx-auto text-[#64748B]" />
            <p className="text-sm font-semibold text-[#0F172A]">Chưa có bản PDF hiển thị</p>
            <p className="text-xs text-[#475569]">
              Phiên ký này chưa được gắn tệp PDF cố định hoặc hệ thống đang khởi tạo bản xem trước.
            </p>
          </div>
        ) : (
          <iframe
            key={safeViewerSrc}
            title={fileName || 'Tài liệu PDF cần ký'}
            src={safeViewerSrc}
            className="w-full h-[600px] lg:h-[740px] border-0 bg-white"
          />
        )}
      </div>

      {/* Dải xác thực chữ ký điện tử đã gắn trên tài liệu */}
      <div className="px-4 py-3 bg-[#F8FAFC] border-t border-[#E2E8F0]">
        {signedRounds.length > 0 ? (
          <div className="space-y-2">
            <p className="text-xs font-semibold text-[#0F172A]">
              Chữ ký điện tử đã xác thực trên tài liệu ({signedRounds.length})
            </p>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
              {signedRounds.map((round) => (
                <div
                  key={round.id ?? round.orderNo}
                  className="bg-[#F0FDF4] border border-[#BBF7D0] rounded px-3 py-2 flex items-start gap-2.5"
                >
                  <ShieldCheck size={18} className="text-[#15803D] shrink-0 mt-0.5" />
                  <div className="min-w-0 text-xs">
                    <p className="font-semibold text-[#15803D] truncate">
                      {round.signerName} · {round.partyLabel}
                    </p>
                    <p className="text-[#166534] tabular-nums mt-0.5">
                      Ký lúc {formatSigningDateTime(round.signedAtUtc)}
                      {round.signatureProviderRef ? ` · Mã ${round.signatureProviderRef}` : ''}
                    </p>
                  </div>
                </div>
              ))}
            </div>
          </div>
        ) : (
          <p className="text-xs text-[#475569]">
            Chưa có chữ ký điện tử nào được ghi nhận trên bản PDF này. Sau khi hoàn tất từng lượt ký, dấu xác thực và thời điểm ký sẽ hiển thị tại đây.
          </p>
        )}
      </div>
    </div>
  );
}
