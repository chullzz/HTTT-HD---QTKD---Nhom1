const MAX_APPROVE_NOTE_LENGTH = 1000;

const QUICK_TEMPLATES = {
  Addendum: {
    revision: [
      'Cần làm rõ ngày hiệu lực phụ lục phù hợp với thời hạn hợp đồng gốc.',
      'Điều khoản thanh toán mới cần bổ sung mốc đối soát công nợ cụ thể.',
      'Chưa đính kèm bản dự thảo phụ lục có chữ ký xác nhận của các bên liên quan.'
    ],
    reject: [
      'Nội dung điều chỉnh vượt khung chính sách giá và hạn mức tín dụng của công ty.',
      'Điều khoản thanh toán đề xuất không đảm bảo an toàn dòng tiền.',
      'Chưa thống nhất phạm vi dịch vụ bổ sung với kế hoạch khai thác.'
    ]
  },
  Default: {
    revision: [
      'Thiếu điều khoản phạt vi phạm hợp đồng và bồi thường thiệt hại.',
      'Chưa đính kèm bản scan Giấy phép đăng ký kinh doanh có chứng thực.',
      'Thời hạn hiệu lực chưa thống nhất với phụ lục đơn giá tuyến biển.'
    ],
    reject: [
      'Khách hàng đang có tranh chấp công nợ quá hạn chưa giải quyết.',
      'Giá trị hợp đồng vượt hạn mức rủi ro quy định của công ty.',
      'Điều khoản thanh toán bất khả thi và không đảm bảo an toàn tài chính.'
    ]
  }
};

export function getReasonModalCopy(documentType, actionType = 'revision') {
  const isRevision = actionType === 'revision';
  const isPriceList = documentType === 'PriceList';
  const isAddendum = documentType === 'Addendum';

  const templates = isAddendum ? QUICK_TEMPLATES.Addendum : QUICK_TEMPLATES.Default;
  const quickTemplates = isRevision ? templates.revision : templates.reject;

  if (isPriceList) {
    return {
      title: isRevision ? 'Yêu cầu sửa bảng giá' : 'Từ chối bảng giá',
      policyTitle: isRevision ? 'Quy chế Yêu cầu sửa đổi' : 'Quy chế Từ chối bảng giá',
      policyBody: isRevision
        ? 'Bảng giá sẽ được trả về cho Người phụ trách (Nhân viên Kinh doanh) để chỉnh sửa. Sau khi sửa và gửi lại, Lượt duyệt sẽ chạy lại từ bước đầu.'
        : 'Bảng giá chuyển Từ chối. Người phụ trách có thể sửa và gửi duyệt lại; Lượt duyệt mới chạy từ bước đầu.',
      placeholder: isRevision
        ? 'Nhập chi tiết các dòng giá hoặc thời gian hiệu lực cần chỉnh sửa...'
        : 'Nhập căn cứ từ chối phê duyệt bảng giá...',
      confirmLabel: isRevision ? 'Xác nhận yêu cầu sửa' : 'Xác nhận từ chối bảng giá',
      quickTemplates
    };
  }

  if (isAddendum) {
    return {
      title: isRevision ? 'Yêu cầu sửa phụ lục hợp đồng' : 'Từ chối phê duyệt phụ lục hợp đồng',
      policyTitle: isRevision ? 'Quy chế Yêu cầu sửa phụ lục' : 'Quy chế Từ chối phụ lục',
      policyBody: isRevision
        ? 'Phụ lục sẽ được trả về cho Người phụ trách (Nhân viên Kinh doanh) để chỉnh sửa. Sau khi sửa và gửi lại, Lượt duyệt sẽ chạy lại từ bước đầu.'
        : 'Phụ lục sẽ kết thúc ở trạng thái Từ chối vĩnh viễn và không thể gửi duyệt lại. Hợp đồng gốc giữ nguyên trạng thái và hiệu lực.',
      placeholder: isRevision
        ? 'Nhập chi tiết nội dung điều chỉnh hoặc điều khoản cần sửa trên phụ lục...'
        : 'Nhập căn cứ từ chối phê duyệt phụ lục hợp đồng...',
      confirmLabel: isRevision ? 'Xác nhận yêu cầu sửa' : 'Xác nhận từ chối phụ lục',
      quickTemplates
    };
  }

  return {
    title: isRevision ? 'Yêu cầu sửa đổi hồ sơ hợp đồng' : 'Từ chối phê duyệt hồ sơ hợp đồng',
    policyTitle: isRevision ? 'Quy chế Yêu cầu sửa đổi' : 'Quy chế Từ chối hồ sơ',
    policyBody: isRevision
      ? 'Hồ sơ sẽ được trả về cho Người phụ trách (Nhân viên Kinh doanh) để chỉnh sửa. Sau khi sửa và gửi lại, Lượt duyệt sẽ phải chạy lại từ đầu.'
      : 'Hành động Từ chối sẽ kết thúc Lượt duyệt và kết thúc hồ sơ ở trạng thái Từ chối vĩnh viễn, không thể gửi duyệt lại.',
    placeholder: isRevision
      ? 'Nhập chi tiết các nội dung hoặc điều khoản cần chỉnh sửa...'
      : 'Nhập căn cứ từ chối phê duyệt hồ sơ...',
    confirmLabel: isRevision ? 'Xác nhận yêu cầu sửa' : 'Xác nhận từ chối hồ sơ',
    quickTemplates
  };
}

export function normalizeApproveNote(note) {
  if (typeof note !== 'string') return null;
  const trimmed = note.trim();
  if (!trimmed) return null;
  return trimmed.slice(0, MAX_APPROVE_NOTE_LENGTH);
}
