// Kho dùng chung cho toast và hộp thoại xác nhận (TASK-118). Trang gọi hàm trực tiếp; ToastHost và ConfirmHost
// ở App.jsx hiển thị. Mỗi lúc chỉ có một toast và một hộp thoại, cái mới thay cái cũ.

let state = { toast: null, confirm: null };
let nextId = 1;
const listeners = new Set();

function update(patch) {
  state = { ...state, ...patch };
  listeners.forEach((listener) => listener());
}

export function subscribeFeedback(listener) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function getFeedback() {
  return state;
}

/** `type`: success, info (tự ẩn) hoặc error, warning (ở lại tới khi đóng). `message` nhận chuỗi hoặc node React. */
export function showToast({ type = 'success', title, message }) {
  update({ toast: { id: nextId++, type, title, message } });
}

export function dismissToast() {
  if (state.toast) update({ toast: null });
}

/** Trả về Promise<boolean>: true khi người dùng xác nhận, false khi hủy hoặc đóng. */
export function confirmDialog(options) {
  settleConfirm(false);
  return new Promise((resolve) => update({ confirm: { options, resolve } }));
}

export function settleConfirm(result) {
  const { confirm } = state;
  if (!confirm) return;
  update({ confirm: null });
  confirm.resolve(result);
}
