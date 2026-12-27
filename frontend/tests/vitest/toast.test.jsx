import React from 'react';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import ToastHost from '../../src/components/ui/ToastHost';
import { dismissToast, showToast } from '../../src/services/feedback';

const wait = (ms) => act(() => vi.advanceTimersByTimeAsync(ms));

beforeEach(() => {
  vi.useFakeTimers();
  render(<ToastHost />);
});

afterEach(() => {
  act(dismissToast);
  cleanup();
  vi.useRealTimers();
});

it('shows a success toast and hides it after 5 seconds', async () => {
  act(() => showToast({ title: 'Đã lưu.' }));
  expect(screen.getByRole('status').textContent).toBe('Đã lưu.');
  await wait(4900);
  expect(screen.getByRole('status')).toBeTruthy();
  await wait(100);
  expect(screen.queryByRole('status')).toBeNull();
});

it.each([['error', 'alert'], ['warning', 'alert'], ['info', 'status']])('keeps the %s toast until the user closes it', async (type, role) => {
  act(() => showToast({ type, title: 'Chưa lưu được', message: 'Mất kết nối.' }));
  await wait(60000);
  expect(screen.getByRole(role).textContent).toBe('Chưa lưu đượcMất kết nối.');
  fireEvent.click(screen.getByRole('button', { name: 'Đóng thông báo' }));
  expect(screen.queryByRole(role)).toBeNull();
});

it('replaces the current toast and restarts the timer', async () => {
  act(() => showToast({ type: 'error', title: 'Lỗi' }));
  act(() => showToast({ title: 'Lần một' }));
  expect(screen.queryByRole('alert')).toBeNull();
  await wait(4000);
  act(() => showToast({ title: 'Lần hai' }));
  await wait(4000);
  expect(screen.getByRole('status').textContent).toBe('Lần hai');
  await wait(1000);
  expect(screen.queryByRole('status')).toBeNull();
});
