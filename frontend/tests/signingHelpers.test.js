import test from 'node:test';
import assert from 'node:assert/strict';
import {
  DOCUMENT_APPROVAL_STATUS_LABELS,
  DOCUMENT_TYPE_LABELS,
  ESIGN_SESSION_STATUSES,
  ESIGN_SESSION_STATUS_BADGES,
  ESIGN_SESSION_STATUS_LABELS,
  SIGN_ROUND_STATUS_BADGES,
  SIGN_ROUND_STATUS_LABELS,
} from '../src/data/signingStatus.js';
import {
  buildPdfViewerSrc,
  buildSamplePdfBytes,
  clampZoomLevel,
  evaluateSigningCapabilities,
  formatHashPreview,
  formatSigningDateTime,
  isWorkspaceActionLocked,
  normalizeEsignSession,
  shouldClearAwaitingCallback,
  shouldResetCanvasOnValueChange,
  validateSignSubmission,
  validateSigningReason,
} from '../src/services/signingHelpers.js';
import {
  DEMO_SIGNING_SCENARIOS,
  getDemoScenarioByKey,
} from '../src/services/signingApi.js';
import { getSigningReasonModalConfig } from '../src/components/signing/signingModalConfig.js';

const BASE_SESSION = {
  id: 'sess-001',
  code: 'KS-2026-0001',
  documentType: 'Contract',
  documentId: 'doc-001',
  documentCode: 'HD-2026-0005',
  documentName: 'Hợp đồng dịch vụ khai thác container',
  documentStatus: 'Approved',
  documentVersion: 2,
  status: 'InProgress',
  pdfFileName: 'HD-2026-0005-v2.pdf',
  pdfHash: 'a3f1b8c9d0e1f2a3b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6e7f8091a2b',
  expiresAtUtc: new Date(Date.now() + 7 * 86_400_000).toISOString(),
  signRounds: [
    {
      orderNo: 2,
      party: 'Customer',
      partyLabel: 'Đại diện Khách hàng',
      signerName: 'Trần Minh Khôi',
      signerEmail: 'khoi@tancang.vn',
      status: 'Pending',
    },
    {
      orderNo: 1,
      party: 'Director',
      partyLabel: 'Ban Giám đốc',
      signerUserId: 'dir-1',
      signerName: 'Nguyễn Quốc Minh',
      signerEmail: 'quocminh@abc.local',
      status: 'Waiting',
    },
  ],
};

test('status dictionaries expose all 5 canonical EsignSession statuses and Vietnamese labels', () => {
  assert.deepEqual(Object.keys(ESIGN_SESSION_STATUSES), [
    'PendingSend',
    'InProgress',
    'Completed',
    'Failed',
    'Cancelled',
  ]);
  assert.equal(ESIGN_SESSION_STATUS_LABELS.PendingSend, 'Chờ gửi ký');
  assert.equal(ESIGN_SESSION_STATUS_LABELS.InProgress, 'Đang ký');
  assert.equal(ESIGN_SESSION_STATUS_LABELS.Completed, 'Ký thành công');
  assert.equal(ESIGN_SESSION_STATUS_LABELS.Failed, 'Ký thất bại');
  assert.equal(ESIGN_SESSION_STATUS_LABELS.Cancelled, 'Hủy ký');
  assert.equal(ESIGN_SESSION_STATUS_BADGES.Completed, 'active');
  assert.equal(ESIGN_SESSION_STATUS_BADGES.Failed, 'error');
  assert.equal(SIGN_ROUND_STATUS_LABELS.Waiting, 'Đang chờ ký');
  assert.equal(SIGN_ROUND_STATUS_BADGES.Signed, 'active');
  assert.equal(DOCUMENT_TYPE_LABELS.PaymentSheet, 'Bảng thanh toán');
  assert.equal(DOCUMENT_APPROVAL_STATUS_LABELS.SignedCompleted, 'Ký hoàn tất');
});

test('normalizeEsignSession sorts signRounds by orderNo and supports PascalCase keys', () => {
  const normalized = normalizeEsignSession({
    Id: 'sess-pascal',
    Code: 'KS-2026-0099',
    Status: 'InProgress',
    DocumentType: 'PaymentSheet',
    DocumentStatus: 'Approved',
    DocumentVersion: 3,
    SignRounds: [
      { OrderNo: 2, Party: 'Customer', Status: 'Pending' },
      { OrderNo: 1, Party: 'Director', Status: 'Waiting' },
    ],
  });
  assert.equal(normalized.id, 'sess-pascal');
  assert.equal(normalized.code, 'KS-2026-0099');
  assert.equal(normalized.documentType, 'PaymentSheet');
  assert.equal(normalized.documentVersion, 3);
  assert.deepEqual(normalized.signRounds.map((r) => r.orderNo), [1, 2]);
  assert.equal(normalized.currentRound.orderNo, 1);
  assert.equal(normalizeEsignSession(null), null);
});

test('normalizeEsignSession maps backend canonical Signing/Signed and round InProgress statuses', () => {
  const fromBackend = normalizeEsignSession({
    id: 'sess-backend',
    status: 'Signing',
    signRounds: [
      { order: 2, party: 'Customer', status: 'Pending' },
      { order: 1, party: 'Director', status: 'InProgress' },
    ],
  });
  assert.equal(fromBackend.status, ESIGN_SESSION_STATUSES.InProgress);
  assert.equal(fromBackend.signRounds[0].status, 'Waiting');
  assert.equal(fromBackend.currentRound.orderNo, 1);

  const completedBackend = normalizeEsignSession({
    id: 'sess-backend-done',
    status: 'Signed',
    signRounds: [
      { order: 1, party: 'Director', status: 'Signed' },
    ],
  });
  assert.equal(completedBackend.status, ESIGN_SESSION_STATUSES.Completed);
});

test('evaluateSigningCapabilities grants sign and decline only to designated active signer', () => {
  const session = normalizeEsignSession(BASE_SESSION);
  const directorOwn = evaluateSigningCapabilities(session, {
    actorMode: 'director',
    currentUserId: 'dir-1',
  });
  assert.equal(directorOwn.canView, true);
  assert.equal(directorOwn.canSign, true);
  assert.equal(directorOwn.canDecline, true);
  assert.equal(directorOwn.blockReason, null);

  const wrongDirector = evaluateSigningCapabilities(session, {
    actorMode: 'director',
    currentUserId: 'dir-other',
  });
  assert.equal(wrongDirector.canView, true);
  assert.equal(wrongDirector.canSign, false);
  assert.equal(wrongDirector.canDecline, false);
  assert.equal(wrongDirector.blockReasonCode, 'not_designated_signer');

  const customerEarly = evaluateSigningCapabilities(session, {
    actorMode: 'customer',
    currentSignerEmail: 'khoi@tancang.vn',
  });
  assert.equal(customerEarly.canSign, false);
  assert.equal(customerEarly.blockReasonCode, 'waiting_previous_round');
});

test('evaluateSigningCapabilities handles customer turn, expired link, stale version, failed and completed states', () => {
  const customerTurn = normalizeEsignSession({
    ...BASE_SESSION,
    signRounds: [
      {
        orderNo: 1,
        party: 'Director',
        signerUserId: 'dir-1',
        signerName: 'Nguyễn Quốc Minh',
        status: 'Signed',
        signedAtUtc: '2026-12-09T02:00:00Z',
      },
      {
        orderNo: 2,
        party: 'Customer',
        signerName: 'Trần Minh Khôi',
        signerEmail: 'khoi@tancang.vn',
        status: 'Waiting',
      },
    ],
  });

  const okCustomer = evaluateSigningCapabilities(customerTurn, {
    actorMode: 'customer',
    currentSignerEmail: 'KHOI@tancang.vn',
  });
  assert.equal(okCustomer.canSign, true);
  assert.equal(okCustomer.canDecline, true);
  assert.equal(okCustomer.canRequestResend, true);

  const stale = evaluateSigningCapabilities(
    { ...customerTurn, isVersionStale: true },
    { actorMode: 'customer', currentSignerEmail: 'khoi@tancang.vn' },
  );
  assert.equal(stale.canSign, false);
  assert.equal(stale.blockReasonCode, 'version_stale');

  const invalidLink = evaluateSigningCapabilities(customerTurn, {
    actorMode: 'customer',
    linkTokenValid: false,
  });
  assert.equal(invalidLink.canSign, false);
  assert.equal(invalidLink.blockReasonCode, 'invalid_link');

  const expired = evaluateSigningCapabilities(
    { ...customerTurn, isExpired: true },
    { actorMode: 'customer', currentSignerEmail: 'khoi@tancang.vn' },
  );
  assert.equal(expired.canSign, false);
  assert.equal(expired.canRequestResend, true);
  assert.equal(expired.blockReasonCode, 'session_expired');

  const failed = evaluateSigningCapabilities(
    { ...customerTurn, status: 'Failed' },
    { actorMode: 'customer', currentSignerEmail: 'khoi@tancang.vn' },
  );
  assert.equal(failed.canSign, false);
  assert.equal(failed.canRequestResend, true);

  const completed = evaluateSigningCapabilities(
    { ...customerTurn, status: 'Completed' },
    { actorMode: 'customer', currentSignerEmail: 'khoi@tancang.vn' },
  );
  assert.equal(completed.canSign, false);
  assert.equal(completed.canRequestResend, false);
});

test('isWorkspaceActionLocked blocks interaction during submit, refresh, or awaiting callback', () => {
  assert.equal(isWorkspaceActionLocked({ submitting: false, refreshing: false, awaitingCallback: false }), false);
  assert.equal(isWorkspaceActionLocked({ submitting: true, refreshing: false, awaitingCallback: false }), true);
  assert.equal(isWorkspaceActionLocked({ submitting: false, refreshing: true, awaitingCallback: false }), true);
  assert.equal(isWorkspaceActionLocked({ submitting: false, refreshing: false, awaitingCallback: true }), true);
});

test('validateSignSubmission enforces review checkbox, hash, OTP digits, and drawn canvas data', () => {
  const missingAll = validateSignSubmission({
    hasReviewedDocument: false,
    documentHash: '',
    verificationMode: 'otp',
    otpCode: '12ab',
    signatureMethod: 'drawn',
    signatureImageDataUrl: '',
  });
  assert.equal(missingAll.valid, false);
  assert.ok(missingAll.errors.hasReviewedDocument);
  assert.ok(missingAll.errors.documentHash);
  assert.ok(missingAll.errors.otpCode);
  assert.ok(missingAll.errors.signatureImageDataUrl);

  const validOtp = validateSignSubmission({
    hasReviewedDocument: true,
    documentHash: 'abc123',
    verificationMode: 'otp',
    otpCode: '482910',
    signatureMethod: 'stamp',
  });
  assert.equal(validOtp.valid, true);
  assert.deepEqual(validOtp.errors, {});
});

test('validateSigningReason rejects blank or oversized text and trims valid input', () => {
  assert.equal(validateSigningReason('   ').valid, false);
  assert.equal(validateSigningReason('x'.repeat(1001)).valid, false);
  const ok = validateSigningReason('  Sai ngày hiệu lực phụ lục  ');
  assert.equal(ok.valid, true);
  assert.equal(ok.trimmed, 'Sai ngày hiệu lực phụ lục');
});

test('buildPdfViewerSrc whitelists safe schemes, clamps zoom, and rejects XSS vectors', () => {
  assert.equal(clampZoomLevel(40), 75);
  assert.equal(clampZoomLevel(250), 150);
  assert.equal(buildPdfViewerSrc('javascript:alert(1)', 100), null);
  assert.equal(buildPdfViewerSrc('data:text/html,<script>alert(1)</script>', 100), null);
  assert.equal(buildPdfViewerSrc('//evil.example/doc.pdf', 100), null);
  assert.equal(
    buildPdfViewerSrc('blob:http://localhost:3000/abc-123', 125),
    'blob:http://localhost:3000/abc-123#toolbar=0&navpanes=0&zoom=125',
  );
  assert.equal(
    buildPdfViewerSrc('/api/v1/signing-sessions/1/pdf', 100),
    '/api/v1/signing-sessions/1/pdf#toolbar=0&navpanes=0&zoom=100',
  );
});

test('formatHashPreview, formatSigningDateTime, and buildSamplePdfBytes produce expected outputs', () => {
  assert.equal(formatHashPreview(''), 'Chưa có mã băm');
  assert.equal(formatHashPreview('a3f1b8c9d0e1f2a3b4c5d6e7f8091a2b'), 'a3f1b8c9d0…f8091a2b');
  assert.equal(formatSigningDateTime(null), '—');
  assert.match(formatSigningDateTime('2026-12-09T02:30:00Z'), /^\d{2}\/\d{2}\/2026 · \d{2}:\d{2}$/);
  const bytes = buildSamplePdfBytes({ documentCode: 'HD-2026-0005', documentName: 'Hop dong dich vu' });
  const header = new TextDecoder().decode(bytes.slice(0, 8));
  assert.equal(header, '%PDF-1.4');
});

test('DEMO_SIGNING_SCENARIOS covers all 5 session statuses and PaymentSheet director decline case', () => {
  const statuses = new Set(DEMO_SIGNING_SCENARIOS.map((item) => item.session.status));
  assert.ok(statuses.has('PendingSend'));
  assert.ok(statuses.has('InProgress'));
  assert.ok(statuses.has('Completed'));
  assert.ok(statuses.has('Failed'));
  assert.ok(statuses.has('Cancelled'));
  assert.ok(DEMO_SIGNING_SCENARIOS.some((item) => item.session.documentType === 'PaymentSheet'));
  assert.equal(getDemoScenarioByKey('unknown_key').key, DEMO_SIGNING_SCENARIOS[0].key);
});

test('getSigningReasonModalConfig warns PaymentSheet returns to RevisionRequested only on Director decline', () => {
  const dirPay = getSigningReasonModalConfig({
    actionType: 'decline',
    actorMode: 'director',
    documentType: 'PaymentSheet',
    documentCode: 'BTT-2026-0001',
  });
  assert.match(dirPay.bannerMessage, /Yêu cầu sửa/);
  assert.doesNotMatch(dirPay.bannerMessage, /ADR|UC-|APR-|PAY-/);

  const dirContract = getSigningReasonModalConfig({
    actionType: 'decline',
    actorMode: 'director',
    documentType: 'Contract',
    documentCode: 'HD-2026-0005',
  });
  assert.match(dirContract.bannerMessage, /giữ nguyên kết quả phê duyệt nội bộ/i);
  assert.doesNotMatch(dirContract.bannerMessage, /ADR|UC-|APR-|PAY-/);

  const custPay = getSigningReasonModalConfig({
    actionType: 'decline',
    actorMode: 'customer',
    documentType: 'PaymentSheet',
    documentCode: 'BTT-2026-0001',
  });
  assert.match(custPay.bannerMessage, /giữ nguyên kết quả phê duyệt nội bộ/i);

  const resend = getSigningReasonModalConfig({
    actionType: 'request_resend',
    actorMode: 'customer',
    documentType: 'Contract',
    documentCode: 'HD-2026-0005',
  });
  assert.equal(resend.confirmLabel, 'Gửi đề nghị gửi lại');
});

test('shouldClearAwaitingCallback clears waiting state after round 1 completes even while session stays InProgress', () => {
  const afterDirectorSigned = normalizeEsignSession({
    ...BASE_SESSION,
    status: 'InProgress',
    signRounds: [
      { orderNo: 1, party: 'Director', signerUserId: 'dir-1', signerName: 'Nguyễn Quốc Minh', status: 'Signed', signedAtUtc: '2026-12-09T02:00:00Z' },
      { orderNo: 2, party: 'Customer', signerName: 'Trần Minh Khôi', signerEmail: 'khoi@tancang.vn', status: 'Waiting' },
    ],
  });
  assert.equal(
    shouldClearAwaitingCallback(afterDirectorSigned, { actorMode: 'director', currentUserId: 'dir-1' }),
    true,
  );
  // Still awaiting when director's own round is still Waiting
  assert.equal(
    shouldClearAwaitingCallback(normalizeEsignSession(BASE_SESSION), { actorMode: 'director', currentUserId: 'dir-1' }),
    false,
  );
});

test('evaluateSigningCapabilities fails closed for director when identity or designation is missing, and respects server canSign', () => {
  const sessionNoSignerId = normalizeEsignSession({
    ...BASE_SESSION,
    signRounds: [
      { orderNo: 1, party: 'Director', signerUserId: null, signerName: 'Nguyễn Quốc Minh', status: 'Waiting' },
    ],
  });
  assert.equal(
    evaluateSigningCapabilities(sessionNoSignerId, { actorMode: 'director', currentUserId: 'dir-1' }).canSign,
    false,
  );
  assert.equal(
    evaluateSigningCapabilities(normalizeEsignSession(BASE_SESSION), { actorMode: 'director', currentUserId: null }).canSign,
    false,
  );
  // Case-insensitive GUID match works
  assert.equal(
    evaluateSigningCapabilities(normalizeEsignSession(BASE_SESSION), { actorMode: 'director', currentUserId: 'DIR-1' }).canSign,
    true,
  );
  // Server-authoritative canSign=false blocks even if IDs match
  const serverDenied = normalizeEsignSession({ ...BASE_SESSION, canSign: false });
  assert.equal(
    evaluateSigningCapabilities(serverDenied, { actorMode: 'director', currentUserId: 'dir-1' }).canSign,
    false,
  );
});

test('buildPdfViewerSrc rejects blob:javascript and backslash-prefixed paths, and PaymentSheet statuses are mapped', () => {
  assert.equal(buildPdfViewerSrc('blob:javascript:alert(1)', 100), null);
  assert.equal(buildPdfViewerSrc('/\\evil.example/doc.pdf', 100), null);
  assert.equal(DOCUMENT_APPROVAL_STATUS_LABELS.SigningComplete, 'Ký hoàn tất');
  assert.equal(DOCUMENT_APPROVAL_STATUS_LABELS.Published, 'Đã phát hành');
});

test('shouldResetCanvasOnValueChange clears only on truthy-to-falsy transitions, never mid-stroke', () => {
  assert.equal(shouldResetCanvasOnValueChange(null, null), false);
  assert.equal(shouldResetCanvasOnValueChange(null, 'data:image/png;base64,abc'), false);
  assert.equal(shouldResetCanvasOnValueChange('data:image/png;base64,abc', null), true);
  assert.equal(shouldResetCanvasOnValueChange('data:image/png;base64,abc', ''), true);
});

test('evaluateSigningCapabilities fails closed for customer without linkToken when email is missing or mismatched', () => {
  const customerTurn = normalizeEsignSession({
    ...BASE_SESSION,
    signRounds: [
      { orderNo: 1, party: 'Director', signerUserId: 'dir-1', signerName: 'Nguyễn Quốc Minh', status: 'Signed' },
      { orderNo: 2, party: 'Customer', signerName: 'Trần Minh Khôi', signerEmail: 'khoi@tancang.vn', status: 'Waiting' },
    ],
  });

  // Missing currentSignerEmail without linkToken -> fail closed
  const noEmail = evaluateSigningCapabilities(customerTurn, {
    actorMode: 'customer',
    currentSignerEmail: null,
    usingLinkToken: false,
  });
  assert.equal(noEmail.canSign, false);
  assert.equal(noEmail.blockReasonCode, 'not_designated_signer');

  // Missing round signerEmail without linkToken -> fail closed
  const noRoundEmail = normalizeEsignSession({
    ...BASE_SESSION,
    signRounds: [
      { orderNo: 1, party: 'Customer', signerName: 'Trần Minh Khôi', signerEmail: null, status: 'Waiting' },
    ],
  });
  assert.equal(
    evaluateSigningCapabilities(noRoundEmail, {
      actorMode: 'customer',
      currentSignerEmail: 'khoi@tancang.vn',
    }).canSign,
    false,
  );

  // Valid linkToken allows signing even when portal account email is absent
  const viaLink = evaluateSigningCapabilities(customerTurn, {
    actorMode: 'customer',
    currentSignerEmail: null,
    usingLinkToken: true,
    linkTokenValid: true,
  });
  assert.equal(viaLink.canSign, true);
});

test('normalizeEsignSession evaluates expiration deterministically against provided now timestamp', () => {
  const raw = {
    ...BASE_SESSION,
    status: 'InProgress',
    expiresAtUtc: '2030-01-10T00:00:00Z',
  };
  const beforeExpiry = normalizeEsignSession(raw, { now: Date.parse('2030-01-09T23:59:59Z') });
  const afterExpiry = normalizeEsignSession(raw, { now: Date.parse('2030-01-10T00:00:01Z') });
  assert.equal(beforeExpiry.isExpired, false);
  assert.equal(afterExpiry.isExpired, true);
});

test('evaluateSigningCapabilities restricts customer resend for PaymentSheet RevisionRequested and non-designated accounts', () => {
  const paymentDeclined = normalizeEsignSession({
    ...BASE_SESSION,
    documentType: 'PaymentSheet',
    documentStatus: 'RevisionRequested',
    status: 'Cancelled',
  });
  assert.equal(
    evaluateSigningCapabilities(paymentDeclined, {
      actorMode: 'customer',
      currentSignerEmail: 'khoi@tancang.vn',
    }).canRequestResend,
    false,
  );

  const contractCancelled = normalizeEsignSession({
    ...BASE_SESSION,
    documentType: 'Contract',
    documentStatus: 'Approved',
    status: 'Cancelled',
  });
  assert.equal(
    evaluateSigningCapabilities(contractCancelled, {
      actorMode: 'customer',
      currentSignerEmail: 'khoi@tancang.vn',
    }).canRequestResend,
    true,
  );
  assert.equal(
    evaluateSigningCapabilities(contractCancelled, {
      actorMode: 'customer',
      currentSignerEmail: 'stranger@other.vn',
    }).canRequestResend,
    false,
  );

  const serverDeniedCustomer = normalizeEsignSession({
    ...BASE_SESSION,
    canSign: false,
    signRounds: [
      { orderNo: 1, party: 'Director', status: 'Signed' },
      { orderNo: 2, party: 'Customer', signerEmail: 'khoi@tancang.vn', status: 'Waiting' },
    ],
  });
  assert.equal(
    evaluateSigningCapabilities(serverDeniedCustomer, {
      actorMode: 'customer',
      currentSignerEmail: 'other@tancang.vn',
    }).canRequestResend,
    false,
  );
});

test('shouldClearAwaitingCallback preserves waiting state for linkToken customer until round completes', () => {
  const waitingCustomer = normalizeEsignSession({
    ...BASE_SESSION,
    signRounds: [
      { orderNo: 1, party: 'Director', status: 'Signed' },
      { orderNo: 2, party: 'Customer', signerEmail: 'khoi@tancang.vn', status: 'Waiting' },
    ],
  });
  assert.equal(
    shouldClearAwaitingCallback(waitingCustomer, {
      actorMode: 'customer',
      currentSignerEmail: null,
      usingLinkToken: true,
      linkTokenValid: true,
    }),
    false,
  );

  const completedCustomer = normalizeEsignSession({
    ...BASE_SESSION,
    status: 'Completed',
    signRounds: [
      { orderNo: 1, party: 'Director', status: 'Signed' },
      { orderNo: 2, party: 'Customer', signerEmail: 'khoi@tancang.vn', status: 'Signed' },
    ],
  });
  assert.equal(
    shouldClearAwaitingCallback(completedCustomer, {
      actorMode: 'customer',
      currentSignerEmail: null,
      usingLinkToken: true,
      linkTokenValid: true,
    }),
    true,
  );
});
