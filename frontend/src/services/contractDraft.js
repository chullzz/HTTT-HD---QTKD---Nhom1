// Kiểm tra thông tin bắt buộc của Hợp đồng nháp trước khi Gửi duyệt (PB-03, CTR-02)
export function validateContractDraft(contract) {
  const errors = {};
  if (!contract) {
    return { isValid: false, errors: { form: 'Dữ liệu hợp đồng không hợp lệ.' }, message: 'Dữ liệu hợp đồng không hợp lệ.' };
  }
  if (!contract.name?.trim()) {
    errors.name = 'Tên hợp đồng là bắt buộc, không được để trống.';
  }
  if (!contract.customer?.name || !contract.customer?.id) {
    errors.customer = 'Khách hàng là bắt buộc.';
  } else if (contract.customer.status === 'Suspended') {
    errors.customer = 'Khách hàng đang tạm ngưng, không thể gửi duyệt.';
  }
  const numericValue = Number(String(contract.value ?? '').replace(/[^\d.-]/g, ''));
  if (!contract.value?.toString().trim() || !Number.isFinite(numericValue) || numericValue <= 0) {
    errors.value = 'Giá trị hợp đồng phải lớn hơn 0.';
  }
  const start = contract.startDate ? new Date(contract.startDate) : null;
  const end = contract.endDate ? new Date(contract.endDate) : null;
  if (!contract.startDate?.trim() || !contract.endDate?.trim() || Number.isNaN(start?.getTime()) || Number.isNaN(end?.getTime())) {
    errors.dates = 'Thời hạn hiệu lực hợp đồng (ngày bắt đầu và kết thúc) là bắt buộc.';
  } else if (start > end) {
    errors.dates = 'Ngày bắt đầu phải trước hoặc trùng ngày kết thúc.';
  }
  if (!contract.paymentTerms?.trim()) {
    errors.paymentTerms = 'Điều khoản thanh toán là bắt buộc, không được để trống.';
  }
  if (!contract.serviceTerms?.trim()) {
    errors.serviceTerms = 'Điều khoản dịch vụ là bắt buộc, không được để trống.';
  }
  if (!contract.attachments?.length) {
    errors.files = 'Hợp đồng phải có ít nhất một tệp đính kèm để gửi duyệt.';
  }

  const invalidFields = Object.keys(errors);
  return {
    isValid: invalidFields.length === 0,
    errors,
    message: invalidFields.length > 0 ? errors[invalidFields[0]] : ''
  };
}
