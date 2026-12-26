import { CONTRACT_STATUS_BADGES, CONTRACT_STATUS_LABELS } from './contractStatus.js';

// 5 trạng thái Phiên ký chuẩn theo CONTEXT.md và ADR 0015.
export const ESIGN_SESSION_STATUSES = Object.freeze({
  PendingSend: 'PendingSend',
  InProgress: 'InProgress',
  Completed: 'Completed',
  Failed: 'Failed',
  Cancelled: 'Cancelled',
});

// Signing, Signed là mã trạng thái Phiên ký trong API của Hồ sơ; InProgress, Completed là mã của trang ký.
export const ESIGN_SESSION_STATUS_LABELS = Object.freeze({
  PendingSend: 'Chờ gửi ký',
  InProgress: 'Đang ký',
  Signing: 'Đang ký',
  Completed: 'Ký thành công',
  Signed: 'Ký thành công',
  Failed: 'Ký thất bại',
  Cancelled: 'Hủy ký',
});

export const ESIGN_SESSION_STATUS_BADGES = Object.freeze({
  PendingSend: 'warning',
  InProgress: 'warning',
  Signing: 'warning',
  Completed: 'active',
  Signed: 'active',
  Failed: 'error',
  Cancelled: 'error',
});

// Trạng thái từng Lượt ký trong Phiên ký (EsignSession.SignRounds).
export const SIGN_ROUND_STATUSES = Object.freeze({
  Pending: 'Pending',
  Waiting: 'Waiting',
  Signed: 'Signed',
  Declined: 'Declined',
  Failed: 'Failed',
  Cancelled: 'Cancelled',
});

export const SIGN_ROUND_STATUS_LABELS = Object.freeze({
  Pending: 'Chưa tới',
  Waiting: 'Đang chờ ký',
  InProgress: 'Đang chờ ký',
  Signed: 'Đã ký',
  Declined: 'Đã từ chối',
  Failed: 'Thất bại',
  Cancelled: 'Đã hủy',
});

export const SIGN_ROUND_STATUS_BADGES = Object.freeze({
  Pending: 'draft',
  Waiting: 'warning',
  InProgress: 'warning',
  Signed: 'active',
  Declined: 'error',
  Failed: 'error',
  Cancelled: 'error',
});

export const DOCUMENT_TYPE_LABELS = Object.freeze({
  Contract: 'Hợp đồng',
  Addendum: 'Phụ lục hợp đồng',
  PaymentSheet: 'Bảng thanh toán',
});

export const SIGNING_PARTY_LABELS = Object.freeze({
  Director: 'Ban Giám đốc',
  Customer: 'Đại diện Khách hàng',
});

// Tách riêng trạng thái phê duyệt/hiệu lực nội bộ của Hồ sơ (ADR 0003, ADR 0015).
export const DOCUMENT_APPROVAL_STATUS_LABELS = Object.freeze({
  ...CONTRACT_STATUS_LABELS,
  WaitingCustomer: 'Chờ khách hàng đối soát',
  CustomerAgreed: 'Khách hàng đã đồng ý',
  CustomerDisputed: 'Khách hàng báo sai',
  Reconciled: 'Đã đối soát',
  Signing: 'Đang ký',
  SigningComplete: 'Ký hoàn tất',
  SignedCompleted: 'Ký hoàn tất',
  Published: 'Đã phát hành',
});

export const DOCUMENT_APPROVAL_STATUS_BADGES = Object.freeze({
  ...CONTRACT_STATUS_BADGES,
  WaitingCustomer: 'warning',
  CustomerAgreed: 'active',
  CustomerDisputed: 'error',
  Reconciled: 'active',
  Signing: 'warning',
  SigningComplete: 'active',
  SignedCompleted: 'active',
  Published: 'active',
});
