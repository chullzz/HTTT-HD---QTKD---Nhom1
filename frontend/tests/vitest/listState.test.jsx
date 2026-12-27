import React from 'react';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { EmptyState, ErrorState, LoadingState } from '../../src/components/ui/ListState';

afterEach(cleanup);

it('shows the loading message', () => {
  const { container } = render(<LoadingState message="Đang tải hợp đồng…" />);
  expect(screen.getByText('Đang tải hợp đồng…')).toBeTruthy();
  expect(container.querySelector('[aria-busy="true"]')).toBeTruthy();
});

it('shows the empty title, hint and action', () => {
  render(<EmptyState title="Chưa có hợp đồng" hint="Tạo hợp đồng đầu tiên." action={<button>Tạo hợp đồng</button>} />);
  expect(screen.getByText('Chưa có hợp đồng')).toBeTruthy();
  expect(screen.getByText('Tạo hợp đồng đầu tiên.')).toBeTruthy();
  expect(screen.getByRole('button', { name: 'Tạo hợp đồng' })).toBeTruthy();
});

it('shows the error and retries', () => {
  const retry = vi.fn();
  render(<ErrorState message="Mất kết nối." onRetry={retry} />);
  expect(screen.getByRole('alert').textContent).toContain('Mất kết nối.');
  fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
  expect(retry).toHaveBeenCalledOnce();
});

it.each([
  ['LoadingState', <LoadingState colSpan={6} />],
  ['EmptyState', <EmptyState title="Trống" colSpan={6} />],
  ['ErrorState', <ErrorState colSpan={6} />],
])('%s spans the table when colSpan is given', (_, state) => {
  const { container } = render(<table><tbody>{state}</tbody></table>);
  expect(container.querySelector('tbody > tr > td').colSpan).toBe(6);
});
