export const CONTRACT_STATUS_LABELS = {
  Draft: 'Nháp',
  PendingApproval: 'Chờ duyệt',
  RevisionRequested: 'Yêu cầu sửa',
  Rejected: 'Từ chối',
  Approved: 'Đã duyệt',
  Active: 'Hiệu lực',
  Expired: 'Hết hạn',
  Cancelled: 'Đã hủy',
};

export const CONTRACT_STATUS_BADGES = {
  Draft: 'draft',
  PendingApproval: 'warning',
  RevisionRequested: 'warning',
  Rejected: 'error',
  Approved: 'active',
  Active: 'active',
  Expired: 'draft',
  Cancelled: 'error',
};

// Nội dung thay đổi của Phụ lục (ADR 0014); khóa khớp ContractRules.AddendumChangeTypes ở backend.
export const ADDENDUM_CHANGE_TYPE_LABELS = {
  UnitPrice: 'Đơn giá',
  Term: 'Thời hạn',
  PaymentTerms: 'Điều khoản thanh toán',
  AddService: 'Bổ sung dịch vụ',
};
