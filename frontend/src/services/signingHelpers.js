import {
  DOCUMENT_TYPE_LABELS,
  ESIGN_SESSION_STATUSES,
  SIGNING_PARTY_LABELS,
  SIGN_ROUND_STATUSES,
} from '../data/signingStatus.js';

export const ZOOM_LEVELS = Object.freeze([75, 100, 125, 150]);

const MIN_ZOOM = ZOOM_LEVELS[0];
const MAX_ZOOM = ZOOM_LEVELS[ZOOM_LEVELS.length - 1];

function pick(obj, ...keys) {
  if (!obj || typeof obj !== 'object') return undefined;
  for (const key of keys) {
    if (obj[key] !== undefined && obj[key] !== null) return obj[key];
  }
  return undefined;
}

function normalizeParty(rawParty) {
  const value = String(rawParty ?? '').trim();
  if (!value) return 'Director';
  const lower = value.toLowerCase();
  if (lower === 'customer' || lower === 'khachhang' || lower === 'client') return 'Customer';
  if (lower === 'director' || lower === 'bangiamdoc' || lower === 'internal') return 'Director';
  return value;
}

function normalizeSessionStatus(rawStatus) {
  const value = String(rawStatus ?? '').trim();
  if (!value) return ESIGN_SESSION_STATUSES.PendingSend;
  if (value === 'Signing') return ESIGN_SESSION_STATUSES.InProgress;
  if (value === 'Signed') return ESIGN_SESSION_STATUSES.Completed;
  return value;
}

function normalizeRoundStatus(rawStatus) {
  const value = String(rawStatus ?? '').trim();
  if (!value) return SIGN_ROUND_STATUSES.Pending;
  if (value === 'InProgress') return SIGN_ROUND_STATUSES.Waiting;
  return value;
}

function normalizeRound(raw, index) {
  const party = normalizeParty(pick(raw, 'party', 'Party', 'signerParty', 'SignerParty'));
  const orderNo = Number(pick(raw, 'orderNo', 'OrderNo', 'order', 'Order', 'roundOrder', 'RoundOrder') ?? index + 1);
  return {
    id: pick(raw, 'id', 'Id') ?? `round-${orderNo}`,
    orderNo: Number.isFinite(orderNo) ? orderNo : index + 1,
    party,
    partyLabel: pick(raw, 'partyLabel', 'PartyLabel', 'roleName', 'RoleName')
      ?? SIGNING_PARTY_LABELS[party]
      ?? party,
    signerUserId: pick(raw, 'signerUserId', 'SignerUserId') ?? null,
    signerName: pick(raw, 'signerName', 'SignerName') ?? 'Chưa chỉ định',
    signerEmail: pick(raw, 'signerEmail', 'SignerEmail') ?? '',
    signerTitle: pick(raw, 'signerTitle', 'SignerTitle') ?? '',
    status: normalizeRoundStatus(pick(raw, 'status', 'Status')),
    signedAtUtc: pick(raw, 'signedAtUtc', 'SignedAtUtc') ?? null,
    declinedAtUtc: pick(raw, 'declinedAtUtc', 'DeclinedAtUtc') ?? null,
    reason: pick(raw, 'reason', 'Reason', 'failureReason', 'FailureReason') ?? null,
    signatureProviderRef: pick(raw, 'signatureProviderRef', 'SignatureProviderRef') ?? null,
  };
}

export function normalizeEsignSession(raw, options = {}) {
  if (!raw || typeof raw !== 'object') return null;

  const nowMs = Number.isFinite(options?.now) ? options.now : Date.now();
  const rawRounds = pick(raw, 'signRounds', 'SignRounds', 'rounds', 'Rounds');
  const signRounds = Array.isArray(rawRounds)
    ? rawRounds.map((item, idx) => normalizeRound(item, idx)).sort((a, b) => a.orderNo - b.orderNo)
    : [];

  const status = normalizeSessionStatus(pick(raw, 'status', 'Status'));
  const documentType = pick(raw, 'documentType', 'DocumentType') ?? 'Contract';
  const waitingRound = signRounds.find((r) => r.status === SIGN_ROUND_STATUSES.Waiting) ?? null;
  const fallbackRound = waitingRound
    ?? [...signRounds].reverse().find((r) => r.status !== SIGN_ROUND_STATUSES.Pending)
    ?? signRounds[0]
    ?? null;

  const expiresAtUtc = pick(raw, 'expiresAtUtc', 'ExpiresAtUtc') ?? null;
  const explicitExpired = Boolean(pick(raw, 'isExpired', 'IsExpired'));
  const computedExpired = Boolean(
    expiresAtUtc
    && status === ESIGN_SESSION_STATUSES.InProgress
    && Number.isFinite(Date.parse(expiresAtUtc))
    && Date.parse(expiresAtUtc) < nowMs,
  );

  return {
    id: pick(raw, 'id', 'Id') ?? '',
    code: pick(raw, 'code', 'Code', 'sessionCode', 'SessionCode') ?? '',
    providerTransactionId: pick(raw, 'providerTransactionId', 'ProviderTransactionId') ?? null,
    documentType,
    documentTypeName: pick(raw, 'documentTypeName', 'DocumentTypeName')
      ?? DOCUMENT_TYPE_LABELS[documentType]
      ?? documentType,
    documentId: pick(raw, 'documentId', 'DocumentId') ?? '',
    documentCode: pick(raw, 'documentCode', 'DocumentCode') ?? '',
    documentName: pick(raw, 'documentName', 'DocumentName') ?? '',
    documentStatus: pick(raw, 'documentStatus', 'DocumentStatus') ?? 'Approved',
    documentVersion: Number(pick(raw, 'documentVersion', 'DocumentVersion', 'contentVersion', 'ContentVersion') ?? 1),
    customerName: pick(raw, 'customerName', 'CustomerName') ?? '',
    status,
    pdfFileName: pick(raw, 'pdfFileName', 'PdfFileName', 'fileName', 'FileName') ?? 'ho-so-ky-dien-tu.pdf',
    pdfHash: pick(raw, 'pdfHash', 'PdfHash', 'documentHash', 'DocumentHash') ?? '',
    pdfUrl: pick(raw, 'pdfUrl', 'PdfUrl') ?? null,
    createdAtUtc: pick(raw, 'createdAtUtc', 'CreatedAtUtc') ?? null,
    expiresAtUtc,
    completedAtUtc: pick(raw, 'completedAtUtc', 'CompletedAtUtc') ?? null,
    failureReason: pick(raw, 'failureReason', 'FailureReason', 'cancelReason', 'CancelReason', 'reason', 'Reason') ?? null,
    isVersionStale: Boolean(pick(raw, 'isVersionStale', 'IsVersionStale')),
    isDocumentRevoked: Boolean(pick(raw, 'isDocumentRevoked', 'IsDocumentRevoked')),
    isExpired: explicitExpired || computedExpired,
    canSignOverride: pick(raw, 'canSign', 'CanSign'),
    canDeclineOverride: pick(raw, 'canDecline', 'CanDecline'),
    canRequestResendOverride: pick(raw, 'canRequestResend', 'CanRequestResend'),
    resendRequestStatus: pick(raw, 'resendRequestStatus', 'ResendRequestStatus') ?? null,
    signRounds,
    currentRound: waitingRound ?? fallbackRound,
  };
}

function normalizeEmail(value) {
  return String(value ?? '').trim().toLowerCase();
}

function isDesignatedCustomerForResend(session, activeRound, { currentSignerEmail, usingLinkToken, linkTokenValid }) {
  const currentEmail = normalizeEmail(currentSignerEmail);
  const customerRounds = (session.signRounds ?? []).filter((r) => r.party === 'Customer');
  const targetRounds =
    session.status === ESIGN_SESSION_STATUSES.InProgress && !session.isExpired && activeRound?.party === 'Customer'
      ? [activeRound]
      : customerRounds;

  if (usingLinkToken && linkTokenValid !== false) {
    if (!currentEmail) return true;
    return targetRounds.some((r) => !normalizeEmail(r.signerEmail) || normalizeEmail(r.signerEmail) === currentEmail);
  }

  if (!currentEmail) return false;
  return targetRounds.some((r) => {
    const roundEmail = normalizeEmail(r.signerEmail);
    return Boolean(roundEmail && roundEmail === currentEmail);
  });
}

function evaluateCustomerResendEligibility(
  session,
  activeRound,
  { actorMode, currentSignerEmail, linkTokenValid, usingLinkToken },
) {
  if (actorMode !== 'customer') return false;
  if (!session || session.isDocumentRevoked) return false;
  if (
    session.status === ESIGN_SESSION_STATUSES.PendingSend
    || session.status === ESIGN_SESSION_STATUSES.Completed
  ) {
    return false;
  }
  // Bảng thanh toán có Phiên ký thất bại hoặc bị hủy chuyển Yêu cầu sửa, phải chỉnh sửa và duyệt lại trước khi gửi ký mới
  if (session.documentType === 'PaymentSheet' && session.documentStatus === 'RevisionRequested') {
    return false;
  }
  if (session.canRequestResendOverride === false) return false;
  if (linkTokenValid === false) return false;
  if (session.canRequestResendOverride === true) return true;

  if (!isDesignatedCustomerForResend(session, activeRound, { currentSignerEmail, usingLinkToken, linkTokenValid })) {
    return false;
  }

  if (
    session.status === ESIGN_SESSION_STATUSES.Failed
    || session.status === ESIGN_SESSION_STATUSES.Cancelled
    || session.isExpired
  ) {
    return true;
  }

  return session.status === ESIGN_SESSION_STATUSES.InProgress && activeRound?.party === 'Customer';
}

export function evaluateSigningCapabilities(session, context = {}) {
  const {
    actorMode = 'viewer',
    currentUserId = null,
    currentSignerEmail = null,
    linkTokenValid = true,
    usingLinkToken = false,
  } = context;

  if (!session) {
    return {
      canView: false,
      canSign: false,
      canDecline: false,
      canRequestResend: false,
      activeRound: null,
      blockReasonCode: 'missing_session',
      blockReason: 'Không tìm thấy thông tin Phiên ký.',
    };
  }

  const activeRound = session.signRounds.find((r) => r.status === SIGN_ROUND_STATUSES.Waiting) ?? null;
  const canRequestResend = evaluateCustomerResendEligibility(session, activeRound, {
    actorMode,
    currentSignerEmail,
    linkTokenValid,
    usingLinkToken,
  });

  const blocked = (code, reason, { canView = true, allowResend = canRequestResend } = {}) => ({
    canView,
    canSign: false,
    canDecline: false,
    canRequestResend: allowResend,
    activeRound,
    blockReasonCode: code,
    blockReason: reason,
  });

  if (linkTokenValid === false) {
    return blocked(
      'invalid_link',
      'Liên kết ký không hợp lệ hoặc đã hết hiệu lực. Vui lòng đăng nhập Cổng khách hàng để kiểm tra phiên ký hoặc gửi đề nghị gửi lại.',
      { canView: false, allowResend: false },
    );
  }

  if (session.isDocumentRevoked) {
    return blocked(
      'document_revoked',
      'Hồ sơ đã bị thu hồi hoặc không còn hiệu lực ký. Không thể tiếp tục thao tác trên Phiên ký này.',
      { allowResend: false },
    );
  }

  if (session.isVersionStale) {
    return blocked(
      'version_stale',
      'Nội dung hồ sơ đã có phiên bản mới hơn. Vui lòng tải lại đúng phiên bản mới nhất trước khi xác nhận ký.',
    );
  }

  if (session.status === ESIGN_SESSION_STATUSES.PendingSend) {
    return blocked(
      'pending_send',
      'Phiên ký đang chờ hệ thống chuyển sang Dịch vụ ký điện tử. Vui lòng kiểm tra lại sau ít phút.',
      { allowResend: false },
    );
  }

  if (session.status === ESIGN_SESSION_STATUSES.Completed) {
    return blocked(
      'session_completed',
      'Phiên ký đã hoàn tất đầy đủ các lượt ký. Hồ sơ chỉ còn chế độ xem và lưu trữ.',
      { allowResend: false },
    );
  }

  if (session.status === ESIGN_SESSION_STATUSES.Failed) {
    return blocked(
      'session_failed',
      session.documentType === 'PaymentSheet'
        ? 'Phiên ký đã thất bại hoặc hết hạn. Bảng thanh toán cần được chỉnh sửa và phê duyệt lại trước khi gửi ký mới.'
        : actorMode === 'customer'
        ? 'Phiên ký đã thất bại hoặc hết hạn. Kết quả phê duyệt nội bộ không bị ảnh hưởng; quý khách có thể gửi đề nghị gửi lại phiên ký.'
        : 'Phiên ký đã thất bại hoặc hết hạn. Kết quả phê duyệt nội bộ vẫn được giữ nguyên; người phụ trách hồ sơ có thể tạo phiên ký mới.',
    );
  }

  if (session.status === ESIGN_SESSION_STATUSES.Cancelled) {
    return blocked(
      'session_cancelled',
      'Phiên ký đã bị hủy ký. Không thể tiếp tục ký trên phiên này.',
    );
  }

  if (session.isExpired) {
    return blocked(
      'session_expired',
      actorMode === 'customer'
        ? 'Phiên ký đã quá thời hạn thực hiện. Quý khách có thể gửi đề nghị gửi lại phiên ký để bộ phận phụ trách cấp phiên mới.'
        : 'Phiên ký đã quá thời hạn thực hiện. Người phụ trách cần xử lý gửi lại phiên ký mới.',
    );
  }

  if (actorMode === 'viewer') {
    return blocked('read_only', 'Bạn đang mở Phiên ký ở chế độ chỉ xem văn bản và tiến độ ký.', { allowResend: false });
  }

  if (!activeRound) {
    return blocked('no_active_round', 'Hiện không có Lượt ký nào đang mở để thực hiện.');
  }

  const expectedParty = actorMode === 'director' ? 'Director' : 'Customer';
  if (activeRound.party !== expectedParty) {
    return blocked(
      'waiting_previous_round',
      `Hiện đang chờ Lượt ${activeRound.orderNo} (${activeRound.partyLabel}) hoàn tất trước khi mở lượt ký của bạn.`,
    );
  }

  if (session.canSignOverride === false) {
    return blocked(
      'not_designated_signer',
      'Tài khoản hiện tại không được chỉ định ký ở lượt này. Bạn chỉ có thể xem văn bản và theo dõi tiến độ.',
      { allowResend: session.canRequestResendOverride === true ? canRequestResend : false },
    );
  }

  if (actorMode === 'director') {
    const normalizedSignerId = String(activeRound.signerUserId ?? '').trim().toLowerCase();
    const normalizedCurrentId = String(currentUserId ?? '').trim().toLowerCase();
    const serverExplicitlyAllowed = session.canSignOverride === true;
    const designatedMatch = Boolean(
      normalizedSignerId && normalizedCurrentId && normalizedSignerId === normalizedCurrentId,
    );

    if (!serverExplicitlyAllowed && !designatedMatch) {
      return blocked(
        'not_designated_signer',
        `Lượt ký hiện tại được chỉ định cho ${activeRound.signerName}. Bạn chỉ có thể xem văn bản và theo dõi tiến độ.`,
        { allowResend: false },
      );
    }
  }

  if (actorMode === 'customer' && session.canSignOverride !== true) {
    const roundEmail = normalizeEmail(activeRound.signerEmail);
    const currentEmail = normalizeEmail(currentSignerEmail);

    if (usingLinkToken && linkTokenValid !== false) {
      if (roundEmail && currentEmail && roundEmail !== currentEmail) {
        return blocked(
          'not_designated_signer',
          `Lượt ký này được gửi cho người đại diện ${activeRound.signerName} (${activeRound.signerEmail}). Tài khoản hiện tại chỉ có quyền xem.`,
          { allowResend: false },
        );
      }
    } else if (!roundEmail || !currentEmail || roundEmail !== currentEmail) {
      const targetHint = activeRound.signerEmail
        ? `Lượt ký này được gửi cho người đại diện ${activeRound.signerName} (${activeRound.signerEmail}). Tài khoản hiện tại chỉ có quyền xem.`
        : 'Không xác minh được email người ký được chỉ định ở lượt này. Bạn chỉ có thể xem văn bản và theo dõi tiến độ.';
      return blocked('not_designated_signer', targetHint, { allowResend: false });
    }
  }

  return {
    canView: true,
    canSign: true,
    canDecline: session.canDeclineOverride !== false,
    canRequestResend,
    activeRound,
    blockReasonCode: null,
    blockReason: null,
  };
}

export function shouldClearAwaitingCallback(loadedSession, context = {}) {
  if (!loadedSession) return true;
  if (loadedSession.status !== ESIGN_SESSION_STATUSES.InProgress) return true;
  return !evaluateSigningCapabilities(loadedSession, context).canSign;
}

export function shouldResetCanvasOnValueChange(prevValue, nextValue) {
  return Boolean(prevValue) && !nextValue;
}

export function isWorkspaceActionLocked({ submitting = false, refreshing = false, awaitingCallback = false } = {}) {
  return Boolean(submitting || refreshing || awaitingCallback);
}

export function validateSignSubmission({
  hasReviewedDocument = false,
  documentHash = '',
  verificationMode = 'redirect',
  otpCode = '',
  signatureMethod = 'stamp',
  signatureImageDataUrl = '',
} = {}) {
  const errors = {};

  if (!hasReviewedDocument) {
    errors.hasReviewedDocument = 'Vui lòng xác nhận đã xem kỹ toàn bộ nội dung tài liệu PDF trước khi ký.';
  }

  if (!String(documentHash ?? '').trim()) {
    errors.documentHash = 'Chưa có mã băm kiểm chứng toàn vẹn tệp PDF. Vui lòng tải lại Phiên ký.';
  }

  if (verificationMode === 'otp') {
    const cleanedOtp = String(otpCode ?? '').trim();
    if (!/^\d{6}$/.test(cleanedOtp)) {
      errors.otpCode = 'Vui lòng nhập đủ 6 chữ số mã xác thực OTP.';
    }
  }

  if (signatureMethod === 'drawn') {
    const img = String(signatureImageDataUrl ?? '').trim();
    if (!img.startsWith('data:image/')) {
      errors.signatureImageDataUrl = 'Vui lòng vẽ chữ ký tay trong khung trước khi xác nhận, hoặc chọn Chữ ký số chuẩn.';
    }
  }

  return {
    valid: Object.keys(errors).length === 0,
    errors,
  };
}

export function validateSigningReason(reason, { maxLength = 1000 } = {}) {
  const trimmed = String(reason ?? '').trim();
  if (!trimmed) {
    return { valid: false, trimmed: '', error: 'Vui lòng nhập lý do cụ thể.' };
  }
  if (trimmed.length > maxLength) {
    return { valid: false, trimmed, error: `Lý do không được vượt quá ${maxLength} ký tự.` };
  }
  return { valid: true, trimmed, error: null };
}

export function formatHashPreview(hash, { head = 10, tail = 8 } = {}) {
  const value = String(hash ?? '').trim();
  if (!value) return 'Chưa có mã băm';
  if (value.length <= head + tail + 1) return value;
  return `${value.slice(0, head)}…${value.slice(-tail)}`;
}

export function formatSigningDateTime(isoString) {
  if (!isoString) return '—';
  const date = new Date(isoString);
  if (Number.isNaN(date.getTime())) return '—';
  const pad = (n) => String(n).padStart(2, '0');
  return `${pad(date.getDate())}/${pad(date.getMonth() + 1)}/${date.getFullYear()} · ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

export function clampZoomLevel(zoom) {
  const numeric = Number(zoom);
  if (!Number.isFinite(numeric)) return 100;
  return Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, Math.round(numeric)));
}

export function buildPdfViewerSrc(pdfUrl, zoom = 100) {
  const raw = String(pdfUrl ?? '').trim();
  if (!raw) return null;

  const isSafeRelative = raw.startsWith('/') && !raw.startsWith('//') && !raw.startsWith('/\\');
  const isSafeScheme = /^blob:https?:\/\/|^https?:\/\//i.test(raw);
  if (!isSafeRelative && !isSafeScheme) {
    return null;
  }

  const baseUrl = raw.split('#')[0];
  return `${baseUrl}#toolbar=0&navpanes=0&zoom=${clampZoomLevel(zoom)}`;
}

function toPdfAscii(text) {
  return String(text ?? '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .replace(/[^\x20-\x7E]/g, ' ')
    .replace(/([\\()])/g, '\\$1');
}

export function buildSamplePdfBytes(documentMeta = {}) {
  const docCode = toPdfAscii(documentMeta.documentCode || 'HD-2026-0005');
  const docName = toPdfAscii(documentMeta.documentName || 'Hop dong dich vu logistics cang bien');
  const customerName = toPdfAscii(documentMeta.customerName || 'Cong ty TNHH Tan Cang Sai Gon');
  const docVersion = toPdfAscii(`v${documentMeta.documentVersion ?? 1}`);
  const sessionCode = toPdfAscii(documentMeta.code || 'KS-2026-0001');
  const hashShort = toPdfAscii(formatHashPreview(documentMeta.pdfHash || 'a3f1b8c9d0e1f2a3b4c5d6e7f8091a2b'));

  const lines = [
    'ABC LOGISTICS - MARITIME FREIGHT SETTLEMENT',
    'HO SO KY DIEN TU (BAN XEM TRUOC PDF)',
    '------------------------------------------------------------',
    `Ma ho so: ${docCode}   |   Phien ban: ${docVersion}`,
    `Ten ho so: ${docName}`,
    `Khach hang: ${customerName}`,
    `Ma phien ky: ${sessionCode}`,
    `Ma bam SHA-256: ${hashShort}`,
    '------------------------------------------------------------',
    'Dieu 1. Pham vi dich vu khai thac cang va van tai bien.',
    'Cong ty ABC cung cap dich vu boc xep container, luu kho bai',
    'va van chuyen theo bang gia da duoc phe duyet va hieu luc.',
    '',
    'Dieu 2. Thoi han thanh toan va doi soat san luong.',
    'Hai ben doi soat san luong cuoi ky, khoa ky va lap Bang thanh',
    'toan theo don gia duoc giu co dinh tai thoi diem tinh phi.',
    '',
    'Dieu 3. Hieu luc chu ky dien tu.',
    'Van ban nay duoc ky dien tu theo dung thu tu luot ky da cau',
    'hinh trong he thong va luu tru ma bam kiem chung toan ven.',
    '------------------------------------------------------------',
    'DAI DIEN CONG TY ABC (BEN A)      DAI DIEN KHACH HANG (BEN B)',
    '[Vung ky so Ban Giam doc]         [Vung ky so Khach hang]',
  ];

  const streamOps = ['BT', '/F1 11 Tf', '52 770 Td', '18 TL'];
  lines.forEach((line, idx) => {
    if (idx === 0) {
      streamOps.push(`(${line}) Tj`);
    } else {
      streamOps.push(`T* (${line}) Tj`);
    }
  });
  streamOps.push('ET');
  const streamContent = `${streamOps.join('\n')}\n`;

  const objects = [
    '1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n',
    '2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n',
    '3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n',
    '4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n',
    `5 0 obj\n<< /Length ${streamContent.length} >>\nstream\n${streamContent}endstream\nendobj\n`,
  ];

  let pdf = '%PDF-1.4\n';
  const offsets = [0];
  for (const obj of objects) {
    offsets.push(pdf.length);
    pdf += obj;
  }

  const xrefOffset = pdf.length;
  pdf += `xref\n0 ${objects.length + 1}\n`;
  pdf += '0000000000 65535 f \n';
  for (let i = 1; i <= objects.length; i += 1) {
    pdf += `${String(offsets[i]).padStart(10, '0')} 00000 n \n`;
  }
  pdf += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xrefOffset}\n%%EOF`;

  return new TextEncoder().encode(pdf);
}

export function createSamplePdfBlobUrl(documentMeta = {}) {
  const bytes = buildSamplePdfBytes(documentMeta);
  const blob = new Blob([bytes], { type: 'application/pdf' });
  return URL.createObjectURL(blob);
}
