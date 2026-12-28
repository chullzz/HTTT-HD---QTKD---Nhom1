// Cấu hình nội dung modal Từ chối ký, Hủy phiên ký và Đề nghị gửi lại phiên ký.
// Tách khỏi JSX để kiểm thử tự động các quy tắc hiển thị theo vai trò và loại hồ sơ.

export function getSigningReasonModalConfig({
  actionType = 'decline',
  actorMode = 'director',
  documentType = 'Contract',
  documentCode = '',
} = {}) {
  const subtitle = documentCode ? `Áp dụng cho hồ sơ: ${documentCode}` : 'Áp dụng cho Phiên ký hiện tại';

  if (actionType === 'request_resend') {
    return {
      title: 'Đề nghị gửi lại phiên ký',
      subtitle,
      bannerTone: 'warning',
      bannerTitle: 'Thông báo xử lý đề nghị gửi lại',
      bannerMessage:
        'Đề nghị của quý khách sẽ được lưu gắn với Phiên ký hiện tại và chuyển tới bộ phận phụ trách để xem xét gửi lại phiên mới. Kết quả phê duyệt nội bộ của hồ sơ vẫn được giữ nguyên.',
      confirmLabel: 'Gửi đề nghị gửi lại',
      confirmVariant: 'primary',
      placeholder: 'Nhập lý do cần gửi lại phiên ký (ví dụ: hết hạn xác thực, cần đổi người đại diện ký)...',
      quickTemplates: [
        'Phiên ký đã hết hạn trước khi hoàn tất xác thực OTP, đề nghị gửi lại phiên mới.',
        'Người đại diện ký thay đổi, đề nghị cập nhật thông tin người ký và gửi lại.',
        'Chưa nhận được mã xác thực từ dịch vụ ký điện tử, đề nghị cấp lại phiên ký.',
      ],
    };
  }

  if (actionType === 'cancel') {
    return {
      title: 'Hủy phiên ký điện tử',
      subtitle,
      bannerTone: 'error',
      bannerTitle: 'Lưu ý khi hủy phiên ký',
      bannerMessage:
        documentType === 'PaymentSheet'
          ? 'Người ký không ký được phiên này nữa. Bảng thanh toán chuyển sang Yêu cầu sửa, phải gửi duyệt lại trước khi gửi ký mới.'
          : 'Người ký không ký được phiên này nữa. Kết quả phê duyệt nội bộ của hồ sơ vẫn được giữ nguyên.',
      confirmLabel: 'Xác nhận hủy phiên ký',
      confirmVariant: 'destructive',
      placeholder: 'Nhập lý do hủy phiên ký...',
      quickTemplates: [
        'Cần đổi người ký phía Khách hàng.',
        'Cần đổi người ký phía Ban Giám đốc.',
        'Gửi ký nhầm hồ sơ hoặc nhầm thời điểm.',
      ],
    };
  }

  const isDirectorPaymentSheet = actorMode === 'director' && documentType === 'PaymentSheet';

  if (isDirectorPaymentSheet) {
    return {
      title: 'Từ chối ký điện tử bảng thanh toán',
      subtitle,
      bannerTone: 'error',
      bannerTitle: 'Lưu ý khi Ban Giám đốc từ chối ký Bảng thanh toán',
      bannerMessage:
        'Phiên ký sẽ chuyển sang Hủy ký. Bảng thanh toán sẽ chuyển sang trạng thái Yêu cầu sửa (giữ nguyên lịch sử Lượt duyệt) để nhân viên Kế toán điều chỉnh và gửi duyệt lại trước khi gửi ký mới.',
      confirmLabel: 'Xác nhận từ chối ký',
      confirmVariant: 'destructive',
      placeholder: 'Nhập chi tiết nội dung chưa chính xác trên Bảng thanh toán...',
      quickTemplates: [
        'Số liệu sản lượng hoặc đơn giá trên bản PDF chưa khớp với kỳ đối soát.',
        'Thiếu hoặc sai thông tin thuế suất trên dòng dịch vụ của bảng thanh toán.',
        'Thông tin kỳ thanh toán và hạn thanh toán cần được kế toán rà soát lại.',
      ],
    };
  }

  if (actorMode === 'customer') {
    return {
      title: 'Từ chối ký điện tử hồ sơ',
      subtitle,
      bannerTone: 'error',
      bannerTitle: 'Lưu ý khi từ chối ký',
      bannerMessage:
        documentType === 'PaymentSheet'
          ? 'Phiên ký sẽ chuyển sang Hủy ký và gửi thông báo kèm lý do tới bộ phận phụ trách. Bảng thanh toán sẽ được chỉnh sửa và phê duyệt lại trước khi gửi ký mới.'
          : 'Phiên ký sẽ chuyển sang Hủy ký và gửi thông báo kèm lý do tới bộ phận phụ trách. Hệ thống vẫn giữ nguyên kết quả phê duyệt nội bộ của hồ sơ.',
      confirmLabel: 'Xác nhận từ chối ký',
      confirmVariant: 'destructive',
      placeholder: 'Nhập nội dung chưa thống nhất hoặc lý do từ chối ký...',
      quickTemplates: [
        'Thông tin doanh nghiệp hoặc người đại diện trên bản PDF chưa chính xác.',
        'Điều khoản thanh toán trong bản PDF chưa khớp với nội dung đã trao đổi.',
        'Thời hạn hiệu lực hoặc phạm vi dịch vụ cần được điều chỉnh trước khi ký.',
      ],
    };
  }

  return {
    title: 'Từ chối ký điện tử hồ sơ',
    subtitle,
    bannerTone: 'error',
    bannerTitle: 'Lưu ý khi Ban Giám đốc từ chối ký',
    bannerMessage:
      'Phiên ký sẽ chuyển sang Hủy ký và thông báo tới người phụ trách hồ sơ kèm lý do. Hệ thống vẫn giữ nguyên kết quả phê duyệt nội bộ của hồ sơ.',
    confirmLabel: 'Xác nhận từ chối ký',
    confirmVariant: 'destructive',
    placeholder: 'Nhập nội dung chưa đúng hoặc lý do không đồng ý ký...',
    quickTemplates: [
      'Nội dung bản PDF gửi ký chưa khớp với bản hồ sơ đã phê duyệt.',
      'Thông tin người đại diện hoặc đơn vị ký kết trên văn bản cần rà soát lại.',
      'Cần bổ sung phụ lục hoặc làm rõ điều khoản dịch vụ trước khi ký.',
    ],
  };
}
