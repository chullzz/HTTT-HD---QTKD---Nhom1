import React from 'react';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { RouterProvider, createMemoryRouter } from 'react-router';
import { afterEach, beforeEach, expect, it } from 'vitest';
import { ConfirmHost } from '../../src/components/ui/ConfirmDialog';
import { confirmDialog } from '../../src/services/feedback';

let router;

beforeEach(() => {
  router = createMemoryRouter([{ path: '*', element: <ConfirmHost /> }]);
  render(<RouterProvider router={router} />);
});

afterEach(cleanup);

function ask() {
  let answer;
  act(() => { answer = confirmDialog({ title: 'Xóa bước?', message: 'Không khôi phục được.', confirmLabel: 'Xóa', destructive: true }); });
  return answer;
}

it('focuses the confirm button and returns true when confirmed', async () => {
  const answer = ask();
  const dialog = screen.getByRole('dialog');
  expect(dialog.textContent).toContain('Xóa bước?');
  expect(dialog.textContent).toContain('Không khôi phục được.');
  const confirm = screen.getByRole('button', { name: 'Xóa' });
  expect(document.activeElement).toBe(confirm);
  fireEvent.click(confirm);
  expect(await answer).toBe(true);
  expect(screen.queryByRole('dialog')).toBeNull();
});

it.each([
  ['Hủy', () => fireEvent.click(screen.getByRole('button', { name: 'Hủy' }))],
  ['Esc', () => fireEvent.keyDown(window, { key: 'Escape' })],
  ['the backdrop', () => fireEvent.click(screen.getByRole('dialog').previousElementSibling)],
  ['leaving the page', () => act(() => router.navigate('/khac'))],
])('returns false on %s', async (_, close) => {
  const answer = ask();
  await close();
  expect(await answer).toBe(false);
  expect(screen.queryByRole('dialog')).toBeNull();
});

it('cancels the open question when another one is asked', async () => {
  const first = ask();
  const second = ask();
  expect(await first).toBe(false);
  fireEvent.click(screen.getByRole('button', { name: 'Xóa' }));
  expect(await second).toBe(true);
});
