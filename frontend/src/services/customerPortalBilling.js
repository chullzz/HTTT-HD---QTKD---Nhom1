// Hàm thuần chuẩn hóa nhãn trạng thái, query string và định dạng cho Cổng khách hàng
// (Sản lượng theo kỳ & Bảng thanh toán, TASK-96).

export const PRODUCTION_RECONCILIATION_META = {
  PendingReconciliation: {
    badge: 'draft',
    label: 'Chưa đối soát',
    shortState: 'Đang cập nhật',
  },
  PendingCustomerReconciliation: {
    badge: 'warning',
    label: 'Chờ khách hàng xác nhận',
    shortState: 'Chờ xác nhận',
  },
  Agreed: {
    badge: 'active',
    label: 'Đã xác nhận',
    shortState: 'Đã xác nhận',
  },
  Reconciled: {
    badge: 'active',
    label: 'Đã xác nhận',
    shortState: 'Đã xác nhận',
  },
  Disputed: {
    badge: 'error',
    label: 'Đã báo sai lệch',
    shortState: 'Báo sai lệch',
  },
  PendingReReconciliation: {
    badge: 'warning',
    label: 'Chờ đối soát lại',
    shortState: 'Chờ đối soát lại',
  },
};

export const PAYMENT_RECONCILIATION_META = {
  WaitingCustomer: {
    badge: 'warning',
    label: 'Chờ khách hàng đối soát',
  },
  PendingCustomerReconciliation: {
    badge: 'warning',
    label: 'Chờ khách hàng đối soát',
  },
  CustomerAgreed: {
    badge: 'active',
    label: 'Khách hàng đã đồng ý',
  },
  Agreed: {
    badge: 'active',
    label: 'Khách hàng đã đồng ý',
  },
  CustomerDisputed: {
    badge: 'error',
    label: 'Khách hàng báo sai',
  },
  Disputed: {
    badge: 'error',
    label: 'Khách hàng báo sai',
  },
};

export const PAYMENT_APPROVAL_META = {
  NotSubmitted: {
    badge: 'draft',
    label: 'Chưa trình duyệt',
  },
  PendingApproval: {
    badge: 'warning',
    label: 'Chờ phê duyệt',
  },
  Approved: {
    badge: 'active',
    label: 'Đã duyệt',
  },
  SigningComplete: {
    badge: 'active',
    label: 'Ký hoàn tất',
  },
  Published: {
    badge: 'active',
    label: 'Đã phát hành',
  },
  Expired: {
    badge: 'draft',
    label: 'Hết hiệu lực',
  },
};

export const ESIGN_STATUS_META = {
  PendingSend: {
    badge: 'warning',
    label: 'Chờ gửi ký',
  },
  Signing: {
    badge: 'warning',
    label: 'Đang ký điện tử',
  },
  Signed: {
    badge: 'active',
    label: 'Ký thành công',
  },
  Failed: {
    badge: 'error',
    label: 'Ký thất bại',
  },
  Cancelled: {
    badge: 'draft',
    label: 'Đã hủy phiên ký',
  },
};

export function buildProductionPeriodQuery({
  contractId = '',
  periodId = '',
  serviceId = '',
  reconciliationStatus = '',
} = {}) {
  const params = new URLSearchParams();
  if (contractId) params.set('contractId', contractId);
  if (periodId) params.set('periodId', periodId);
  if (serviceId) params.set('serviceId', serviceId);
  if (reconciliationStatus) params.set('reconciliationStatus', reconciliationStatus);
  return params.toString();
}

export function buildPaymentSheetQuery({
  contractId = '',
  periodId = '',
  status = '',
} = {}) {
  const params = new URLSearchParams();
  if (contractId) params.set('contractId', contractId);
  if (periodId) params.set('periodId', periodId);
  if (status) params.set('status', status);
  return params.toString();
}

export function getProductionReconciliationMeta(status) {
  return PRODUCTION_RECONCILIATION_META[status] ?? {
    badge: 'draft',
    label: status || 'Không xác định',
    shortState: status || 'Không xác định',
  };
}

export function getProductionConfirmationBanner(period) {
  const status = period?.reconciliationStatus;
  const isLocked = Boolean(period?.isLocked);

  if (status === 'PendingCustomerReconciliation') {
    return {
      tone: 'warning',
      label: 'Kỳ sản lượng đang chờ Quý khách xác nhận',
      description: 'Vui lòng kiểm tra chi tiết số lượng, chứng từ và bản kê sản lượng. Quý khách có thể chuyển sang mục Hồ sơ chờ xử lý để xác nhận đồng ý hoặc gửi phản hồi nếu phát hiện sai lệch.',
      showConfirmShortcut: true,
    };
  }

  if (status === 'Agreed' || status === 'Reconciled') {
    return {
      tone: 'success',
      label: isLocked ? 'Đã xác nhận — Đã khóa kỳ' : 'Đã xác nhận — Chưa khóa kỳ',
      description: isLocked
        ? 'Số liệu sản lượng của kỳ này đã được xác nhận và khóa làm căn cứ lập Bảng thanh toán. Nếu phát hiện sai lệch, vui lòng liên hệ Bộ phận Khai thác để kiểm tra và điều chỉnh theo quy trình.'
        : 'Quý khách đã xác nhận đồng ý bảng kê sản lượng. Bộ phận Khai thác sẽ tiến hành khóa kỳ trước khi lập Bảng thanh toán.',
      showConfirmShortcut: false,
    };
  }

  if (status === 'Disputed') {
    return {
      tone: 'error',
      label: 'Đã gửi báo sai lệch — Đang chờ xử lý',
      description: 'Bộ phận Khai thác đang kiểm tra phản hồi của Quý khách và sẽ gửi lại bản kê đối soát mới sau khi điều chỉnh.',
      showConfirmShortcut: false,
    };
  }

  if (status === 'PendingReReconciliation') {
    return {
      tone: 'warning',
      label: 'Chờ đối soát lại',
      description: 'Số liệu sản lượng của kỳ vừa được điều chỉnh; bản kê cũ không còn hiệu lực. Bộ phận Khai thác sẽ sớm phát hành bản kê mới để Quý khách đối soát lại.',
      showConfirmShortcut: false,
    };
  }

  return {
    tone: 'info',
    label: 'Đang cập nhật — Chưa gửi đối soát',
    description: 'Bộ phận Khai thác đang tiếp tục ghi nhận số liệu sản lượng cho kỳ này và chưa phát hành bản kê đối soát chính thức.',
    showConfirmShortcut: false,
  };
}

export function getPaymentSheetStatusSummary(sheet) {
  const reconKey = sheet?.reconciliationStatus || (sheet?.status === 'WaitingCustomer' ? 'WaitingCustomer' : null);
  const reconciliation = reconKey && PAYMENT_RECONCILIATION_META[reconKey]
    ? PAYMENT_RECONCILIATION_META[reconKey]
    : { badge: 'draft', label: 'Chưa đối soát' };

  const approvalKey = sheet?.approvalStatus || 'NotSubmitted';
  const approval = PAYMENT_APPROVAL_META[approvalKey] ?? {
    badge: 'draft',
    label: approvalKey,
  };

  const esignKey = sheet?.esignSessionSummary?.status ?? sheet?.esignStatus ?? null;
  const esign = esignKey && ESIGN_STATUS_META[esignKey]
    ? ESIGN_STATUS_META[esignKey]
    : { badge: 'draft', label: 'Chưa gửi ký' };

  const isEffective = typeof sheet?.isEffective === 'boolean'
    ? sheet.isEffective
    : sheet?.status !== 'CustomerDisputed' && sheet?.status !== 'Expired';

  return {
    reconciliation,
    approval,
    esign,
    isEffective,
  };
}

export function getPaymentSheetAdjustmentMeta(sheet) {
  if (!sheet?.isAdjustment) return null;

  if (sheet.adjustmentKind === 'Cancellation') {
    return {
      kind: 'Cancellation',
      shortLabel: 'Bảng hủy',
      fullLabel: 'Bảng hủy bảng thanh toán',
      badge: 'error',
      originalPrefix: 'Hủy cho Bảng thanh toán gốc:',
      reasonLabel: 'Lý do hủy',
      replacedOriginalMessage:
        'Bản thanh toán gốc đã bị hủy bởi Bảng hủy mới và không còn dùng để đối chiếu hay tải bản hiệu lực.',
      linkLabelPrefix: 'Mở Bảng hủy',
      emptyLinesMessage: 'Bảng hủy không có dòng dịch vụ (tổng tiền bằng 0).',
    };
  }

  return {
    kind: 'Adjustment',
    shortLabel: 'Điều chỉnh',
    fullLabel: 'Hồ sơ điều chỉnh',
    badge: 'warning',
    originalPrefix: 'Điều chỉnh cho Bảng thanh toán gốc:',
    reasonLabel: 'Lý do điều chỉnh',
    replacedOriginalMessage:
      'Bản thanh toán gốc đã được thay thế bởi Hồ sơ điều chỉnh mới và không còn dùng để đối chiếu hay tải bản hiệu lực.',
    linkLabelPrefix: 'Mở Hồ sơ điều chỉnh',
    emptyLinesMessage: 'Bảng thanh toán này không có dòng dịch vụ nào.',
  };
}

export function formatUtcDate(value) {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  const day = String(date.getUTCDate()).padStart(2, '0');
  const month = String(date.getUTCMonth() + 1).padStart(2, '0');
  const year = date.getUTCFullYear();
  return `${day}/${month}/${year}`;
}

export function formatUtcDateRange(start, end) {
  return `${formatUtcDate(start)} – ${formatUtcDate(end)}`;
}

export function formatCurrencyAmount(value) {
  if (value === null || value === undefined || value === '') return '—';
  const num = Number(value);
  if (!Number.isFinite(num)) return '—';
  return new Intl.NumberFormat('vi-VN', {
    minimumFractionDigits: 0,
    maximumFractionDigits: 2,
  }).format(num);
}

export function formatQuantity(value) {
  if (value === null || value === undefined || value === '') return '—';
  const num = Number(value);
  if (!Number.isFinite(num)) return '—';
  return new Intl.NumberFormat('vi-VN', {
    minimumFractionDigits: 0,
    maximumFractionDigits: 3,
  }).format(num);
}

export function formatTaxRatePercent(rate) {
  if (rate === null || rate === undefined || rate === '') return '—';
  const num = Number(rate);
  if (!Number.isFinite(num)) return '—';
  const pct = num * 100;
  return `${Number.isInteger(pct) ? pct : Number(pct.toFixed(2))}%`;
}
