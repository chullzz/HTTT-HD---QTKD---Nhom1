const ENTITY_PATHS = {
  Contract: (id) => `/hop-dong/${id}`,
  Addendum: (id) => `/hop-dong/${id}`,
  PriceList: (id) => `/bang-gia/${id}`,
  PaymentSheet: (id) => `/bang-thanh-toan/${id}`,
  EsignSession: (id) => `/ky-dien-tu/${id}`,
  ProductionPeriod: (id) => `/doi-soat-san-luong?periodId=${id}`,
};

/** Trang xử lý của một Thông báo; null khi giao diện nội bộ chưa có trang cho loại đó. */
export function getNotificationPath({ notificationType = '', relatedEntityType, relatedEntityId }) {
  // Người duyệt mở hồ sơ từ hàng chờ duyệt vì Thông báo không mang mã Lượt duyệt.
  if (notificationType === 'ApprovalPending') return '/ho-so-cho-duyet';
  if (relatedEntityType === 'CustomerRequest') {
    if (notificationType.startsWith('ServiceRegistration')) return '/yeu-cau-dang-ky';
    if (notificationType.startsWith('ReceivableReconciliation') && relatedEntityId) {
      return `/doi-chieu-cong-no?id=${encodeURIComponent(relatedEntityId)}`;
    }
    return null;
  }
  return relatedEntityId ? ENTITY_PATHS[relatedEntityType]?.(encodeURIComponent(relatedEntityId)) ?? null : null;
}
