import { transferableAbortController } from 'node:util';

// Node 25 trở lên có sẵn biến localStorage (undefined nếu không cấu hình tệp) che mất bản của jsdom.
for (const name of ['localStorage', 'sessionStorage']) {
  Object.defineProperty(globalThis, name, { value: globalThis.jsdom.window[name], configurable: true, writable: true });
}

// React Router tạo Request của Node khi chuyển trang; Request đó không nhận AbortSignal của jsdom nên dùng lại bản của Node.
const nodeController = transferableAbortController();
globalThis.AbortController = nodeController.constructor;
globalThis.AbortSignal = nodeController.signal.constructor;
