import React, { useState } from 'react';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { Link, RouterProvider, createMemoryRouter, useSearchParams } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import UnsavedChangesGuard from '../../src/components/layout/UnsavedChangesGuard';
import FormDraftBanner from '../../src/components/ui/FormDraftBanner';
import useFormDraft from '../../src/hooks/useFormDraft';
import { draftStorageKey, readDraft, writeDraft } from '../../src/services/formDraftStorage';

const EMPTY = { name: '', password: '', files: [] };
let userId;
const getOwnerId = () => userId;

function DemoForm({ recordId = null, recordParam, initialValues = EMPTY }) {
  const [values, setValues] = useState(initialValues ?? EMPTY);
  const formDraft = useFormDraft('demo', recordId, {
    values,
    initialValues,
    recordParam,
    getOwnerId,
    onRestore: (draft) => setValues((current) => ({ ...current, ...draft })),
  });
  return (
    <div>
      <FormDraftBanner formDraft={formDraft} />
      <input aria-label="Tên" value={values.name} onChange={(e) => setValues({ ...values, name: e.target.value })} />
      <input aria-label="Mật khẩu" value={values.password} onChange={(e) => setValues({ ...values, password: e.target.value })} />
      <button onClick={() => setValues({ ...values, files: [new File(['x'], 'hop-dong.pdf')] })}>Chọn tệp</button>
      <button onClick={() => formDraft.clearDraft()}>Lưu</button>
      <button onClick={() => { formDraft.clearDraft(); setValues(EMPTY); }}>Lưu và nhập tiếp</button>
      <Link to="/khac">Trang khác</Link>
      <Link to="?tab=2">Đổi tab</Link>
      <Link to="?id=kh-2">Mở KH 2</Link>
    </div>
  );
}

/** Trang mở hồ sơ bằng ?id= trên cùng một đường dẫn, như trang Khách hàng. */
function QueryRecordPage() {
  const [searchParams] = useSearchParams();
  return <DemoForm recordId={searchParams.get('id')} recordParam="id" />;
}

function open(props, page = <DemoForm {...props} />) {
  const router = createMemoryRouter([{
    element: <UnsavedChangesGuard />,
    children: [
      { path: '/', element: page },
      { path: '/khac', element: <p>Nội dung trang khác</p> },
    ],
  }]);
  render(<React.StrictMode><RouterProvider router={router} /></React.StrictMode>);
  return router;
}

const type = (value, label = 'Tên') => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const wait = (ms) => act(() => vi.advanceTimersByTimeAsync(ms));
const click = (name) => act(async () => { fireEvent.click(screen.getByText(name)); });
const key = (recordId = null, owner = 'user-1') => draftStorageKey(owner, 'demo', recordId);
const closeTab = () => {
  const event = new Event('beforeunload', { cancelable: true });
  act(() => { window.dispatchEvent(event); });
  return event.defaultPrevented;
};

beforeEach(() => {
  localStorage.clear();
  userId = 'user-1';
  vi.useFakeTimers({ now: new Date(2026, 11, 26, 14, 5) });
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe('saving', () => {
  it('saves between 1 and 2 seconds after typing stops and shows the time', async () => {
    open();
    type('Hợp');
    await wait(1000);
    type('Hợp đồng');
    await wait(1000);
    expect(readDraft(key())).toBeNull();
    await wait(1000);
    expect(readDraft(key()).values.name).toBe('Hợp đồng');
    expect(screen.getByText('Đã lưu nháp lúc 14:05')).toBeTruthy();
  });

  it('never writes passwords or file contents', async () => {
    open();
    type('Hợp đồng');
    type('bi-mat-123', 'Mật khẩu');
    await click('Chọn tệp');
    await wait(2000);
    const raw = localStorage.getItem(key());
    expect(raw).not.toContain('bi-mat-123');
    expect(JSON.parse(raw)).toMatchObject({ values: { name: 'Hợp đồng', files: [] }, fileNames: ['hop-dong.pdf'] });
  });

  it('does not save an untouched form, and removes the draft when changes are undone', async () => {
    open();
    await wait(2000);
    expect(readDraft(key())).toBeNull();
    type('A');
    await wait(2000);
    type('');
    await wait(2000);
    expect(readDraft(key())).toBeNull();
    expect(screen.queryByText(/Đã lưu nháp/)).toBeNull();
  });

  it('warns when the browser refuses to store the draft', async () => {
    open();
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => { throw new Error('QuotaExceededError'); });
    type('A');
    await wait(2000);
    expect(screen.getByText('Không lưu được bản nháp')).toBeTruthy();
    await click('Trang khác');
    expect(screen.getByText(/sẽ mất nếu rời trang/)).toBeTruthy();
  });

  it('does nothing while the record is still loading', async () => {
    writeDraft(key('r1'), { name: 'Nháp' });
    open({ recordId: 'r1', initialValues: null });
    type('A');
    await wait(2000);
    expect(screen.queryByText(/Có bản nháp/)).toBeNull();
    expect(readDraft(key('r1')).values.name).toBe('Nháp');
  });
});

describe('restoring', () => {
  it('restores the draft and reminds the user to pick files again', async () => {
    writeDraft(key(), { name: 'Nháp cũ', files: [] }, { now: new Date(2026, 11, 26, 9, 5).getTime() });
    const stored = JSON.parse(localStorage.getItem(key()));
    localStorage.setItem(key(), JSON.stringify({ ...stored, fileNames: ['phu-luc.pdf'] }));
    open();
    expect(screen.getByText('Có bản nháp lúc 09:05')).toBeTruthy();
    await click('Khôi phục');
    expect(screen.getByLabelText('Tên').value).toBe('Nháp cũ');
    expect(screen.getByText(/Hãy chọn lại: phu-luc.pdf/)).toBeTruthy();
    await wait(2000);
    expect(readDraft(key()).fileNames).toEqual(['phu-luc.pdf']);
    await click('Chọn tệp');
    expect(screen.queryByText(/Hãy chọn lại/)).toBeNull();
  });

  it('keeps reminding about the files that were not picked again', async () => {
    writeDraft(key(), { name: 'Nháp cũ', files: [] }, { missingFiles: ['hop-dong.pdf', 'phu-luc.pdf'] });
    open();
    await click('Khôi phục');
    await click('Chọn tệp');
    expect(screen.getByText(/Hãy chọn lại: phu-luc.pdf\./)).toBeTruthy();
    await wait(2000);
    expect(readDraft(key()).fileNames).toEqual(['hop-dong.pdf', 'phu-luc.pdf']);
  });

  it('discards the draft', async () => {
    writeDraft(key(), { name: 'Nháp cũ' });
    open();
    await click('Bỏ nháp');
    expect(readDraft(key())).toBeNull();
    expect(screen.queryByText(/Có bản nháp/)).toBeNull();
    expect(screen.getByLabelText('Tên').value).toBe('');
  });

  it('does not overwrite an old draft until the user chooses', async () => {
    writeDraft(key(), { name: 'Nháp cũ' });
    open();
    type('Mới');
    await wait(5000);
    expect(readDraft(key()).values.name).toBe('Nháp cũ');
    await click('Bỏ nháp');
    await wait(2000);
    expect(readDraft(key()).values.name).toBe('Mới');
  });

  it('hides drafts older than 7 days, of other users and of other records', () => {
    writeDraft(key(), { name: 'Quá hạn' }, { now: Date.now() - 7 * 24 * 60 * 60 * 1000 });
    writeDraft(key(null, 'user-2'), { name: 'Của người khác' });
    writeDraft(key('r1'), { name: 'Của hồ sơ khác' });
    open();
    expect(screen.queryByText(/Có bản nháp/)).toBeNull();
    expect(readDraft(key())).toBeNull();
    expect(readDraft(key(null, 'user-2')).values.name).toBe('Của người khác');
  });
});

describe('leaving', () => {
  it('asks before navigating away, and keeps the draft when leaving', async () => {
    const router = open();
    type('Hợp đồng');
    await click('Trang khác');
    expect(screen.getByRole('dialog').textContent).toContain('Rời trang khi chưa lưu?');
    await click('Ở lại');
    expect(router.state.location.pathname).toBe('/');
    expect(screen.getByLabelText('Tên').value).toBe('Hợp đồng');

    await click('Trang khác');
    await click('Rời trang');
    expect(screen.getByText('Nội dung trang khác')).toBeTruthy();
    expect(readDraft(key()).values.name).toBe('Hợp đồng');
    expect(closeTab()).toBe(false);
  });

  it('does not ask when nothing changed or only the query string changes', async () => {
    const router = open();
    expect(closeTab()).toBe(false);
    type('A');
    await click('Đổi tab');
    expect(router.state.location.search).toBe('?tab=2');
    expect(screen.queryByRole('dialog')).toBeNull();
    type('');
    await click('Trang khác');
    expect(screen.getByText('Nội dung trang khác')).toBeTruthy();
  });

  it('asks when the query parameter holding the record id changes', async () => {
    const router = open({}, <QueryRecordPage />);
    type('Khách mới');
    await click('Đổi tab');
    expect(screen.queryByRole('dialog')).toBeNull();

    await click('Mở KH 2');
    expect(screen.getByRole('dialog').textContent).toContain('Rời trang khi chưa lưu?');
    await click('Ở lại');
    expect(router.state.location.search).toBe('?tab=2');
    expect(screen.getByLabelText('Tên').value).toBe('Khách mới');

    await click('Mở KH 2');
    await click('Rời trang');
    expect(router.state.location.search).toBe('?id=kh-2');
    await wait(2000);
    expect(readDraft(key()).values.name).toBe('Khách mới');
    expect(readDraft(key('kh-2'))).toBeNull();
  });

  it('asks the browser to confirm closing the tab and saves the draft first', () => {
    open();
    type('Hợp đồng');
    expect(closeTab()).toBe(true);
    expect(readDraft(key()).values.name).toBe('Hợp đồng');
  });

  it('clears the draft after a successful save and lets the page navigate', async () => {
    open();
    type('Hợp đồng');
    await wait(2000);
    await click('Lưu');
    expect(readDraft(key())).toBeNull();
    await wait(5000);
    expect(readDraft(key())).toBeNull();
    expect(closeTab()).toBe(false);
    await click('Trang khác');
    expect(screen.getByText('Nội dung trang khác')).toBeTruthy();
    expect(readDraft(key())).toBeNull();
  });

  it('starts clean when the form is reset after saving, then saves new input', async () => {
    open();
    type('Hợp đồng');
    await click('Lưu và nhập tiếp');
    expect(closeTab()).toBe(false);
    type('Lần hai');
    await wait(2000);
    expect(readDraft(key()).values.name).toBe('Lần hai');
  });

  it('does not hold the user after the session ends, but keeps their draft', () => {
    open();
    type('Hợp đồng');
    userId = null;
    expect(closeTab()).toBe(false);
    expect(readDraft(key()).values.name).toBe('Hợp đồng');
  });

  // apiFetch trả về null khi hết phiên, nên trang vẫn chạy tiếp tới clearDraft.
  it.each(['Lưu', 'Lưu và nhập tiếp'])('keeps the draft when the session expires on "%s"', async (button) => {
    open();
    type('Hợp đồng');
    await wait(2000);
    type('Hợp đồng vận chuyển');
    userId = null;
    await click(button);
    await wait(5000);
    expect(readDraft(key()).values.name).toBe('Hợp đồng vận chuyển');
    expect(closeTab()).toBe(false);
  });
});

describe('another user signs in from another tab', () => {
  it('keeps saving under the user who opened the form', async () => {
    open();
    type('Của A');
    await wait(2000);
    userId = 'user-2';
    type('Của A, nhập thêm');
    await wait(2000);
    expect(readDraft(key()).values.name).toBe('Của A, nhập thêm');
    expect(readDraft(key(null, 'user-2'))).toBeNull();

    cleanup();
    open();
    expect(screen.queryByText(/Có bản nháp/)).toBeNull();
    type('Của B');
    await wait(2000);
    expect(readDraft(key(null, 'user-2')).values.name).toBe('Của B');
    expect(readDraft(key()).values.name).toBe('Của A, nhập thêm');
  });
});
