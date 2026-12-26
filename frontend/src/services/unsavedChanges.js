// Danh sách form đang mở có thể còn thay đổi chưa lưu. React Router chỉ hỗ trợ một useBlocker tại một thời điểm,
// nên các form đăng ký vào đây và UnsavedChangesGuard ở gốc ứng dụng hỏi chung một lần.

const forms = new Set();

/** `form` gồm isDirty() và flush() (lưu nháp ngay). Trả về hàm hủy đăng ký. */
export function registerUnsavedForm(form) {
  forms.add(form);
  return () => forms.delete(form);
}

export function hasUnsavedChanges() {
  return [...forms].some((form) => form.isDirty());
}

/** Lưu nháp ngay cho mọi form; trả về true khi mọi form còn thay đổi đều đã có bản nháp. */
export function flushUnsavedDrafts() {
  return [...forms].map((form) => form.flush()).every(Boolean);
}
